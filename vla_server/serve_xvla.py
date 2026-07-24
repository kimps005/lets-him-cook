# -*- coding: utf-8 -*-
"""X-VLA 추론 서버 골격 — 자체 WebSocket 비동기 어댑터 (ai_prd.md §4.6 폴백 경로 확정판).

LeRobot 공식 비동기 서버(policy_server)는 xvla를 지원하지 않으므로(#2619, 2026-07 기준
SUPPORTED_POLICIES에 미포함 확인) FastAPI WebSocket으로 직접 서빙한다.

프로토콜 (Unity 추론 클라이언트 FR-5와 합의된 규약):
  요청  {"type":"obs", "obs_id":int, "capture_time":float,
         "image_jpg_b64":str, "state":[4], "instruction":str}
  응답  {"type":"chunk", "obs_id":int, "capture_time":float,
         "recv_time":float, "infer_done_time":float,
         "actions_flat":[a0,a1,a2,a3, a0,a1,...], "chunk_len":int, "action_dim":4}
  - actions는 평탄화 1차원 배열 — Unity JsonUtility가 중첩 배열을 파싱하지 못하는 제약.
  - 모든 시각은 초 단위. capture_time은 클라이언트 시계(Unity Time.time) 그대로 반사해
    클라이언트가 staleness를 판정한다. recv/infer_done은 서버 단조 시계 — 구간 계측용(§4.6).

골격 단계의 한계 (본 구현 전 TODO):
  - 기본 체크포인트(lerobot/xvla-base)의 사전학습 action space 그대로 — 앞 4차원만 잘라
    반환한다. 파인튜닝 후 Unity 전용 action mode(vla_spec §2.1)로 교체해야 의미가 생긴다.
  - 요청은 순차 처리(선계산 없음). 2단계 배관 검증에는 충분하고, 다음-청크 선계산은
    이중 버퍼 클라이언트가 안정화된 뒤 추가한다.
"""

import argparse
import asyncio
import base64
import io
import json
import time

import numpy as np
import torch
import uvicorn
from fastapi import FastAPI, WebSocket, WebSocketDisconnect
from PIL import Image

# ──────────────────────────────────────────────
# 정책 로드
# ──────────────────────────────────────────────

def load_policy(checkpoint: str, device: str):
    """lerobot의 X-VLA 정책과 공식 전·후처리 파이프라인을 로드한다.

    전처리 파이프라인(lerobot 0.4.4 실측: Rename → AddBatchDim → Tokenizer →
    ImageToFloat → ImageNetNormalize → AddDomainId → Device → Normalizer)이
    언어 토큰화(observation.language.tokens)까지 담당하므로 수동 조립하지 않는다.
    """
    from lerobot.policies.factory import make_pre_post_processors
    from lerobot.policies.xvla.modeling_xvla import XVLAPolicy

    print(f"[serve_xvla] 정책 로드 중: {checkpoint} → {device}")
    policy = XVLAPolicy.from_pretrained(checkpoint)
    policy.to(device)  # dtype은 체크포인트 저장 정밀도 유지 (전처리기 출력과 일치)
    policy.eval()

    preprocessor, postprocessor = make_pre_post_processors(
        policy.config,
        pretrained_path=checkpoint,
        preprocessor_overrides={"device_processor": {"device": device}},
    )
    print(f"[serve_xvla] 로드 완료. 입력 피처: {getattr(policy.config, 'input_features', '(config에 없음)')}")
    return policy, preprocessor, postprocessor


def build_observation(policy, image_pil: "Image.Image", state: list, instruction: str) -> dict:
    """Unity 관측(JPG + 4차원 상태 + 지시문)을 전처리기 입력용 raw 딕셔너리로 변환한다.

    전처리 파이프라인이 배치 차원 추가·토큰화·float 변환·정규화를 전부 담당하므로,
    여기서는 "배치 없음 + uint8 CHW 이미지 + float32 상태 + task 문자열"만 만든다.
    - 이미지·상태 키와 형상은 config.input_features 실측(xvla-base: image/image2 256²,
      image3 224², state 8차원)을 따르고, 카메라 3개 규격에는 같은 프레임을 복제 투입(배관 검증 용도).
    - 4차원 상태는 피처 차원까지 제로 패딩 (vla_spec §1.2 규약).
    """
    obs = {}
    input_features = getattr(policy.config, "input_features", {}) or {}
    image_keys = [k for k in input_features if "image" in k.lower()]
    state_keys = [k for k in input_features if "state" in k.lower()]

    for key in image_keys or ["observation.image"]:
        shape = getattr(input_features.get(key), "shape", None)  # (C, H, W) 기대
        resized = image_pil
        if shape is not None and len(shape) == 3:
            resized = image_pil.resize((int(shape[2]), int(shape[1])), Image.BILINEAR)
        array = np.asarray(resized, dtype=np.uint8)
        obs[key] = torch.from_numpy(array).permute(2, 0, 1)  # CHW uint8 (0~255)

    for key in state_keys or ["observation.state"]:
        shape = getattr(input_features.get(key), "shape", None)
        state_dim = int(shape[0]) if shape else int(getattr(policy.config, "max_state_dim", 32))
        padded = np.zeros(state_dim, dtype=np.float32)
        copy_len = min(len(state), state_dim)
        padded[:copy_len] = np.asarray(state[:copy_len], dtype=np.float32)
        obs[key] = torch.from_numpy(padded)

    obs["task"] = instruction
    return obs


@torch.no_grad()
def infer_chunk(policy, preprocessor, postprocessor, raw_obs: dict, action_dim: int = 4) -> list:
    """raw 관측 1건을 전처리 → 청크 추론 → 후처리(비정규화)해 [[a0..a3] × N]으로 반환한다.

    공식 policy_server의 처리 순서(전처리 → predict_action_chunk → 스텝별 후처리)를 따른다.
    """
    batch = preprocessor(raw_obs)
    chunk = policy.predict_action_chunk(batch)  # (1, N, D)

    steps = []
    for i in range(chunk.shape[1]):
        steps.append(postprocessor(chunk[:, i, :]))
    actions = torch.stack(steps, dim=1).squeeze(0).to(torch.float32).cpu().numpy()

    # 사전학습 패딩 차원(max_action_dim)에서 실행 차원만 잘라 반환 —
    # 기본 체크포인트 단계에서는 의미 없는 값이며 배관 검증 전용이다 (파인튜닝 후 교체).
    return actions[:, :action_dim].tolist()


# ──────────────────────────────────────────────
# WebSocket 서버
# ──────────────────────────────────────────────

def create_app(policy, preprocessor, postprocessor, device: str) -> FastAPI:
    app = FastAPI(title="X-VLA Unity Adapter")

    @app.get("/health")
    async def health():
        return {"status": "ok", "device": device}

    @app.websocket("/infer")
    async def infer_socket(ws: WebSocket):
        await ws.accept()
        print("[serve_xvla] 클라이언트 접속")
        loop = asyncio.get_running_loop()
        try:
            while True:
                message = json.loads(await ws.receive_text())
                if message.get("type") != "obs":
                    continue
                recv_time = time.monotonic()

                image_bytes = base64.b64decode(message["image_jpg_b64"])
                image_pil = Image.open(io.BytesIO(image_bytes)).convert("RGB")
                obs = build_observation(
                    policy, image_pil, message["state"], message.get("instruction", "")
                )

                # 추론은 스레드 실행자로 — 이벤트 루프(수신)를 막지 않는다
                actions = await loop.run_in_executor(
                    None, infer_chunk, policy, preprocessor, postprocessor, obs
                )
                infer_done_time = time.monotonic()

                await ws.send_text(json.dumps({
                    "type": "chunk",
                    "obs_id": message["obs_id"],
                    "capture_time": message["capture_time"],
                    "recv_time": recv_time,
                    "infer_done_time": infer_done_time,
                    # Unity JsonUtility 제약으로 평탄화해 보낸다
                    "actions_flat": [value for row in actions for value in row],
                    "chunk_len": len(actions),
                    "action_dim": len(actions[0]) if actions else 4,
                }))
        except WebSocketDisconnect:
            print("[serve_xvla] 클라이언트 접속 종료")

    return app


def main():
    parser = argparse.ArgumentParser(description="X-VLA Unity WebSocket 추론 서버 (배관 검증용)")
    parser.add_argument("--checkpoint", default="lerobot/xvla-base")
    parser.add_argument("--device", default="cuda" if torch.cuda.is_available() else "cpu")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8765)
    args = parser.parse_args()

    policy, preprocessor, postprocessor = load_policy(args.checkpoint, args.device)
    app = create_app(policy, preprocessor, postprocessor, args.device)
    print(f"[serve_xvla] ws://{args.host}:{args.port}/infer 대기 시작")
    uvicorn.run(app, host=args.host, port=args.port, log_level="warning")


if __name__ == "__main__":
    main()
