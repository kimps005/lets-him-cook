"""TTS WebSocket 서비스 (prompts_dainyeyo.md 4단계 ADR-1·ADR-2).

대사 텍스트를 문장 단위로 잘라 Supertonic-3(ONNX)로 합성하고, 문장이 완성되는
즉시 순서대로 흘려보낸다 — 첫 오디오 도달 시간을 문장 1개 합성 시간(CPU 실측
0.7~0.8초)으로 줄이는 스트리밍 파이프라이닝. `.onnx`는 서버에만 존재한다(ADR-2).

프로토콜 (JSON 텍스트):
  클라이언트 → {"type": "speak", "text": "삼 번 손님, 메뉴 나왔습니다."}
  서버      → {"type": "audio_chunk", "sample_rate": 44100, "pcm16_b64": "...",
               "sentence": "...", "index": 0, "final": false}  (문장마다 1건)
  서버      → 마지막 문장은 "final": true

숫자는 한글 표기를 권장한다("30초"→"삼십 초") — 4단계 검토에서 TTS 숫자 읽기
불안정 구간을 확인함. 변환 책임은 대사를 생성하는 호출부(Qwen 프롬프트)에 있다.

실행 (기본 포트 8768, Supertonic 저장소 경로 필요):
  python tts_service.py --supertonic-py C:/supertonic/py          (로컬 검증)
  python tts_service.py --supertonic-py /workspace/supertonic/py  (Pod)
"""

from __future__ import annotations

import argparse
import asyncio
import base64
import json
import os
import re
import sys
import time

import numpy as np
import uvicorn
from fastapi import FastAPI, WebSocket, WebSocketDisconnect


def split_sentences(text: str) -> list[str]:
    """마침 부호(다양한 문장 종결) 기준으로 문장을 나눈다. 빈 조각은 버린다."""
    pieces = re.split(r"(?<=[.!?…])\s+|\n+", text)
    return [p.strip() for p in pieces if p and p.strip()]


def create_app(text_to_speech, style, total_step: int, speed: float) -> FastAPI:
    app = FastAPI(title="Supertonic TTS Unity Adapter")

    # 추론 직렬화 잠금 — ONNX 세션 동시 호출 방지 (stt_service와 동일한 이유)
    infer_lock = asyncio.Lock()
    sample_rate = int(text_to_speech.sample_rate)

    @app.get("/health")
    async def health():
        return {"status": "ok", "service": "tts", "model": "supertonic-3",
                "voice": "F2", "sample_rate": sample_rate}

    @app.websocket("/tts")
    async def tts_socket(ws: WebSocket):
        await ws.accept()
        print("[tts_service] 클라이언트 접속")
        loop = asyncio.get_running_loop()
        try:
            while True:
                message = json.loads(await ws.receive_text())
                if message.get("type") != "speak":
                    continue

                sentences = split_sentences(message.get("text", ""))
                if not sentences:
                    # 방어: 빈 요청에도 종료 신호는 보낸다 (클라이언트 수신 루프 해제)
                    await ws.send_text(json.dumps({"type": "eos"}))
                    continue

                for index, sentence in enumerate(sentences):
                    started = time.perf_counter()
                    async with infer_lock:
                        # Supertonic 파이프라인: text_encoder → duration_predictor
                        # → vector_estimator(확산, total_step이 품질↔속도 손잡이) → vocoder
                        wav, duration = await loop.run_in_executor(
                            None,
                            lambda s=sentence: text_to_speech(
                                s, "ko", style, total_step, speed
                            ),
                        )
                    # 배치 차원 제거 + 실제 발화 길이만 절단 (example_onnx.py와 동일)
                    trimmed = wav[0, : int(sample_rate * duration[0].item())]
                    pcm16 = (np.clip(trimmed, -1.0, 1.0) * 32767).astype("<i2").tobytes()

                    latency_ms = int((time.perf_counter() - started) * 1000)
                    print(f"[tts_service] {index + 1}/{len(sentences)} "
                          f"{latency_ms}ms \"{sentence}\"")
                    await ws.send_text(json.dumps({
                        "type": "audio_chunk",
                        "sample_rate": sample_rate,
                        "pcm16_b64": base64.b64encode(pcm16).decode("ascii"),
                        "sentence": sentence,
                        "index": index,
                        "final": index == len(sentences) - 1,
                    }, ensure_ascii=False))
        except WebSocketDisconnect:
            print("[tts_service] 클라이언트 종료")

    return app


def main() -> None:
    parser = argparse.ArgumentParser(description="Supertonic TTS WebSocket 서비스")
    parser.add_argument("--supertonic-py", required=True,
                        help="Supertonic 저장소의 py 디렉토리 경로 (helper.py 위치)")
    parser.add_argument("--voice-style", default=None,
                        help="보이스 스타일 json (기본: assets/voice_styles/F2.json)")
    parser.add_argument("--total-step", type=int, default=8,
                        help="확산 스텝 수 — 품질↔속도 트레이드오프 (4단계 검토 기본값)")
    parser.add_argument("--speed", type=float, default=1.05)
    parser.add_argument("--use-gpu", action="store_true",
                        help="기본 CPU — A40에서는 X-VLA·vLLM 우선 원칙(§4.6)상 CPU 권장")
    parser.add_argument("--host", default="0.0.0.0")
    parser.add_argument("--port", type=int, default=8768)
    args = parser.parse_args()

    # Supertonic 예제 코드는 패키지가 아니라 스크립트 묶음이라 경로를 직접 주입한다.
    # 원본 저장소는 수정하지 않는다 (팀 규칙 4-2 — 외부 에셋 원본 무수정).
    supertonic_py = os.path.abspath(args.supertonic_py)
    if not os.path.isfile(os.path.join(supertonic_py, "helper.py")):
        sys.exit(f"[tts_service] helper.py를 찾을 수 없습니다: {supertonic_py}")
    sys.path.insert(0, supertonic_py)
    from helper import load_text_to_speech, load_voice_style

    onnx_dir = os.path.join(supertonic_py, "..", "assets", "onnx")
    style_path = args.voice_style or os.path.join(
        supertonic_py, "..", "assets", "voice_styles", "F2.json")

    print(f"[tts_service] 모델 로드 중: {onnx_dir} (voice={os.path.basename(style_path)})")
    text_to_speech = load_text_to_speech(onnx_dir, args.use_gpu)
    style = load_voice_style([style_path], verbose=False)
    print("[tts_service] 로드 완료")

    uvicorn.run(
        create_app(text_to_speech, style, args.total_step, args.speed),
        host=args.host, port=args.port,
    )


if __name__ == "__main__":
    main()
