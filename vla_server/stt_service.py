"""STT WebSocket 서비스 (ai_prd.md §4.9).

Unity의 Push-to-Talk 녹음(16kHz mono PCM16)을 받아 faster-whisper로 인식하고,
숫자 정규화("일 번/1번/삼 번" → "1번/3번")를 적용한 텍스트를 돌려준다.

프로토콜 (JSON 텍스트, serve_xvla 계열과 동일한 스타일):
  클라이언트 → {"type": "audio", "sample_rate": 16000, "pcm16_b64": "..."}
  서버      → {"type": "transcript", "text": "원문", "normalized": "정규화", "latency_ms": 123}

실행 (기본 포트 8767):
  pip install faster-whisper
  python stt_service.py --device auto --compute-type int8_float16

§4.10 로드 순서 규정에 따라 vLLM·X-VLA 기동 후 마지막에 띄운다.
"""

from __future__ import annotations

import argparse
import asyncio
import base64
import json
import re
import time

import numpy as np
import uvicorn
from fastapi import FastAPI, WebSocket, WebSocketDisconnect


# 게임 어휘 유도 프롬프트 (§4.9 initial_prompt) — 도메인 단어의 인식 확률을 끌어올린다
GAME_INITIAL_PROMPT = (
    "서빙, 배선대, 트레이, 손님, 주문, 메뉴, "
    "1번, 2번, 3번, 4번, 5번, 6번, 7번, 8번, 9번"
)

# 한글 수사 → 아라비아 숫자 (게이트 범위인 1~9만 다룬다)
_HANGUL_DIGITS = {
    "일": "1", "이": "2", "삼": "3", "사": "4", "오": "5",
    "육": "6", "칠": "7", "팔": "8", "구": "9",
}


def normalize_numbers(text: str) -> str:
    """"일 번/1 번/삼번" 표기를 "1번/3번"으로 통일한다 (§4.9 숫자 정규화).

    주의: "이번"(this time)은 "이 번"(2번)과 표기가 겹치는 한국어 고유의 중의성이
    있다. 오변환("이번 주문"→"2번 주문")이 오인식보다 해로우므로 "이"는 띄어쓴
    "이 번"만 변환한다 — 게이트 평가 세트(§7)에서 이 예외의 손익을 재검토할 것.
    """
    # 1) 띄어쓴 한글 수사: "삼 번" → "3번" ("이 번" 포함)
    text = re.sub(
        r"(일|이|삼|사|오|육|칠|팔|구)\s+번",
        lambda m: _HANGUL_DIGITS[m.group(1)] + "번",
        text,
    )
    # 2) 붙여 쓴 한글 수사: "삼번" → "3번" — 단 "이번"은 중의성 예외로 제외
    text = re.sub(
        r"(일|삼|사|오|육|칠|팔|구)번",
        lambda m: _HANGUL_DIGITS[m.group(1)] + "번",
        text,
    )
    # 3) 아라비아 숫자 뒤 공백 제거: "3 번" → "3번"
    text = re.sub(r"(\d)\s+번", r"\1번", text)
    return text


def create_app(model) -> FastAPI:
    app = FastAPI(title="Whisper STT Unity Adapter")

    # 추론 직렬화 잠금 — serve_xvla_FSM.py와 동일한 이유: 모델 객체는 스레드
    # 동시 호출 안전이 아니므로 클라이언트가 겹쳐 보내도 한 번에 하나만 돌린다
    infer_lock = asyncio.Lock()

    @app.get("/health")
    async def health():
        return {"status": "ok", "service": "stt", "model": "whisper-large-v3-turbo"}

    @app.websocket("/stt")
    async def stt_socket(ws: WebSocket):
        await ws.accept()
        print("[stt_service] 클라이언트 접속")
        loop = asyncio.get_running_loop()
        try:
            while True:
                message = json.loads(await ws.receive_text())
                if message.get("type") != "audio":
                    continue

                started = time.perf_counter()
                pcm16 = base64.b64decode(message["pcm16_b64"])
                sample_rate = int(message.get("sample_rate", 16000))

                # PCM16 → float32 [-1,1] — faster-whisper는 16kHz float 배열을 받는다
                audio = np.frombuffer(pcm16, dtype=np.int16).astype(np.float32) / 32768.0
                if sample_rate != 16000 and len(audio) > 0:
                    # 방어: 규격 밖 샘플레이트는 선형 보간으로 16kHz로 맞춘다
                    target_len = int(len(audio) * 16000 / sample_rate)
                    audio = np.interp(
                        np.linspace(0.0, len(audio) - 1.0, target_len),
                        np.arange(len(audio)),
                        audio,
                    ).astype(np.float32)

                async with infer_lock:
                    # §4.9 확정 설정 그대로 — VAD로 무음 구간 제거, 문맥 이월 금지
                    segments, _info = await loop.run_in_executor(
                        None,
                        lambda: model.transcribe(
                            audio,
                            language="ko",
                            initial_prompt=GAME_INITIAL_PROMPT,
                            vad_filter=True,
                            condition_on_previous_text=False,
                        ),
                    )
                    text = "".join(seg.text for seg in segments).strip()

                latency_ms = int((time.perf_counter() - started) * 1000)
                normalized = normalize_numbers(text)
                print(f"[stt_service] {latency_ms}ms \"{text}\" → \"{normalized}\"")
                await ws.send_text(json.dumps({
                    "type": "transcript",
                    "text": text,
                    "normalized": normalized,
                    "latency_ms": latency_ms,
                }, ensure_ascii=False))
        except WebSocketDisconnect:
            print("[stt_service] 클라이언트 종료")

    return app


def main() -> None:
    parser = argparse.ArgumentParser(description="Whisper STT WebSocket 서비스")
    parser.add_argument("--model", default="large-v3-turbo",
                        help="faster-whisper 모델명 (최적화 단계 비교: medium/small)")
    parser.add_argument("--device", default="auto", help="cuda | cpu | auto")
    parser.add_argument("--compute-type", default="int8_float16",
                        help="§4.2 확정 정밀도. CPU 배치 시 int8")
    parser.add_argument("--host", default="0.0.0.0")
    parser.add_argument("--port", type=int, default=8767)
    args = parser.parse_args()

    # 모델 로드는 기동 시 1회 — 요청 경로에서 로드하면 첫 발화 지연이 수십 초가 된다
    from faster_whisper import WhisperModel
    print(f"[stt_service] 모델 로드 중: {args.model} ({args.device}/{args.compute_type})")
    model = WhisperModel(args.model, device=args.device, compute_type=args.compute_type)
    print("[stt_service] 로드 완료")

    uvicorn.run(create_app(model), host=args.host, port=args.port)


if __name__ == "__main__":
    main()
