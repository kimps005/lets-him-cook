# -*- coding: utf-8 -*-
"""SmolVLA 추론 서버 — X-VLA 대조 실험용 (44단계), `serve_xvla.py`와 동일 프로토콜.

Unity 추론 클라이언트(FR-5)는 수정 없이 접속 주소만 바꾸면 된다. 요청/응답 규약,
schema v3 계약(5D 상태·5D 행동), staleness 계측 필드 모두 serve_xvla와 같다.

X-VLA 서버와 다른 점 (모델 특성에서 오는 필연적 차이만):
  ① 액션 스페이스 등록이 없다 — SmolVLA는 X-VLA의 Action Registry 구조를 쓰지 않으며,
     커스텀 손실(`train_smolvla.UnitySmolVLAPolicy`)은 학습 전용이라 추론은 스톡
     `SmolVLAPolicy`로 로드한다 (config 타입이 "smolvla" 그대로라 호환).
  ② 이미지를 **float32 [0,1]**로 공급한다 — X-VLA 전처리 파이프라인에는 ImageToFloat
     단계가 있어 uint8을 넘겼지만, SmolVLA 파이프라인(Rename→AddBatchDim→NewLine→
     Tokenizer→Device→Normalizer)에는 없다. 학습 시 LeRobotDataset이 [0,1] float를
     공급했으므로 서빙도 같은 눈금이어야 한다(§1.1 학습·추론 관측 동일 원칙).
  ③ interact(a4)는 sigmoid가 아니라 **연속 회귀값**이다 — flow matching은 로짓을 만들지
     않으므로 학습 타깃(0/1)을 직접 회귀한다. 값이 [0,1]을 살짝 벗어날 수 있어 클램프만
     하고 이진화는 하지 않는다: Unity 쪽 에지 판정(0.5 상향 돌파 1회 발화) 계약이
     X-VLA의 sigmoid 출력과 동일하게 동작한다.
  ④ 청크 길이 50 (베이스 고정값, X-VLA는 30) — 10Hz 기준 5초 예측. 응답의 chunk_len
     필드로 전달되므로 클라이언트 검증(chunk_len × 5)은 그대로 통과한다.

WebSocket 서버부는 serve_xvla와 의도적으로 중복이다 — 팀원이 운용 중인 X-VLA 서버를
공용화 리팩터링으로 건드리지 않기 위함이며, 프로토콜 변경 시 두 파일을 함께 고쳐야 한다.

실행:
    python serve_smolvla.py --checkpoint TeamMechu/smolvla-unity-serve-t2 --port 8766
    # private repo이므로 HF 토큰 필요: 환경변수 HF_TOKEN 또는 `hf auth login`
    # 로컬 체크포인트 디렉터리 경로도 그대로 받는다
"""

import argparse
import asyncio
import base64
import io
import json
import os
import time

import numpy as np
import torch
import uvicorn
from fastapi import FastAPI, WebSocket, WebSocketDisconnect
from PIL import Image

# schema v3 고정 계약 — serve_xvla와 동일. Unity 클라이언트가 이 값과 다른 응답을 거부한다.
ACTION_DIM = 5
INTERACT_IDX = 4

# 관측 뷰 규약 (vla_spec §1.1.6) — 주 시점 1개.
PRIMARY_IMAGE_KEY = "observation.images.image"

# ──────────────────────────────────────────────
# 정책 로드
# ──────────────────────────────────────────────

def load_policy(checkpoint: str, device: str):
    """SmolVLA 정책과 체크포인트에 저장된 전·후처리 파이프라인을 로드한다 (§7.5).

    전처리기를 체크포인트에서 로드하는 것이 핵심이다 — 학습 때의 정규화 통계(STATE
    MEAN_STD)가 딸려 와야 서버와 모델이 같은 눈금을 쓴다. config만 보고 새로 조립하면
    통계 없는 정규화기가 만들어져 조용히 다른 입력이 들어간다.
    """
    from lerobot.policies.factory import make_pre_post_processors
    from lerobot.policies.smolvla.modeling_smolvla import SmolVLAPolicy

    print(f"[serve_smolvla] 정책 로드 중: {checkpoint} → {device}")
    policy = SmolVLAPolicy.from_pretrained(checkpoint)
    policy.to(device)
    policy.eval()

    preprocessor, postprocessor = make_pre_post_processors(
        policy.config,
        pretrained_path=checkpoint,
        preprocessor_overrides={"device_processor": {"device": device}},
    )
    print(f"[serve_smolvla] 로드 완료. 입력 피처: {getattr(policy.config, 'input_features', '(config에 없음)')}")
    return policy, preprocessor, postprocessor


def build_observation(policy, image_pil: "Image.Image", state: list, instruction: str) -> dict:
    """Unity 관측(JPG + 5차원 상태 + 지시문)을 전처리기 입력용 raw 딕셔너리로 변환한다.

    serve_xvla.build_observation과 골격이 같지만 이미지 dtype이 다르다 — 모듈 docstring ②.
    상태는 config 선언 차원(학습 config에서 5로 고정)에 맞춰 자르거나 패딩한다.
    모델 내부의 max_state_dim(32) 패딩은 정책의 prepare_state가 수행하므로 여기서 안 한다.
    """
    obs = {}
    input_features = getattr(policy.config, "input_features", {}) or {}
    image_keys = [k for k in input_features if "image" in k.lower()]
    state_keys = [k for k in input_features if "state" in k.lower()]

    if PRIMARY_IMAGE_KEY in image_keys:
        image_keys = [PRIMARY_IMAGE_KEY]
    elif image_keys:
        image_keys = image_keys[:1]

    for key in image_keys or [PRIMARY_IMAGE_KEY]:
        shape = getattr(input_features.get(key), "shape", None)  # (C, H, W) 기대
        resized = image_pil
        if shape is not None and len(shape) == 3:
            # 512x288 → 256x256 BILINEAR — 변환기(학습 데이터)와 동일한 경로여야 한다(§1.1)
            resized = image_pil.resize((int(shape[2]), int(shape[1])), Image.BILINEAR)
        array = np.asarray(resized, dtype=np.float32) / 255.0  # ② [0,1] float — 학습과 동일 눈금
        obs[key] = torch.from_numpy(array).permute(2, 0, 1)  # CHW float32

    for key in state_keys or ["observation.state"]:
        shape = getattr(input_features.get(key), "shape", None)
        state_dim = int(shape[0]) if shape else ACTION_DIM
        padded = np.zeros(state_dim, dtype=np.float32)
        copy_len = min(len(state), state_dim)
        padded[:copy_len] = np.asarray(state[:copy_len], dtype=np.float32)
        obs[key] = torch.from_numpy(padded)

    obs["task"] = instruction
    return obs


@torch.no_grad()
def infer_chunk(policy, preprocessor, postprocessor, raw_obs: dict, action_dim: int = ACTION_DIM) -> list:
    """raw 관측 1건을 전처리 → 청크 추론 → 후처리해 [[a0..a4] × 50]으로 반환한다."""
    batch = preprocessor(raw_obs)
    # bf16 autocast — 학습 정밀도(--amp bf16)와 일치시키면서 커널 시간을 줄인다.
    # 로컬 GPU는 Unity 렌더와 공유되므로 커널이 길면 Windows TDR(2초 워치독)로 드라이버가
    # 리셋되어 CUDA 컨텍스트가 영구 사망한다 (2026-07-31 nvlddmkm 153 실측).
    if str(next(policy.parameters()).device).startswith("cuda"):
        with torch.autocast(device_type="cuda", dtype=torch.bfloat16):
            chunk = policy.predict_action_chunk(batch)
    else:
        chunk = policy.predict_action_chunk(batch)  # (1, chunk_size, 5) — 정책이 실행 차원으로 잘라준다

    steps = []
    for i in range(chunk.shape[1]):
        steps.append(postprocessor(chunk[:, i, :]))
    actions = torch.stack(steps, dim=1).squeeze(0).to(torch.float32).cpu().numpy()

    # 방어: 차원 축소는 즉시 실패 — serve_xvla와 동일한 이유(밀림 해석 방지).
    if actions.shape[1] < action_dim:
        raise ValueError(
            f"모델 행동 차원({actions.shape[1]})이 schema v3 계약({action_dim})보다 작습니다. "
            "체크포인트를 확인하십시오."
        )

    actions = actions[:, :action_dim]
    # ③ interact는 회귀 출력이라 [0,1]을 벗어날 수 있다. Unity 에지 판정(0.5 돌파)이
    #    범위 밖 값에 오동작하지 않도록 클램프한다. 이진화는 클라이언트 계약대로 하지 않는다.
    actions[:, INTERACT_IDX] = np.clip(actions[:, INTERACT_IDX], 0.0, 1.0)
    return actions.tolist()


# ──────────────────────────────────────────────
# WebSocket 서버 — serve_xvla와 동일 프로토콜 (의도적 중복, 모듈 docstring 참조)
# ──────────────────────────────────────────────

def create_app(policy, preprocessor, postprocessor, device: str) -> FastAPI:
    app = FastAPI(title="SmolVLA Unity Adapter")

    # 추론 직렬화 락 — SmolVLA 정책은 내부 액션 큐가 있어 스레드 안전하지 않다.
    # 평가 러너가 롤아웃 전환마다 새 접속을 여는데, 이전 접속의 추론이 실행자 스레드에
    # 남은 채 새 요청이 겹치면 정책 상태가 오염되어 추론이 영구 정지한다
    # (2026-07-31 n=100 실측: 롤아웃 9부터 응답 두절, 42회 무동작).
    infer_lock = asyncio.Lock()
    # TDR로 CUDA가 죽으면 이 프로세스는 회복 불능이다. 2연속 타임아웃이면 즉시 종료해
    # 감시 루프(셸 while)가 재기동하게 한다 — 좀비로 남아 42회를 굶기는 것보다 낫다.
    consecutive_timeouts = {"n": 0}

    @app.get("/health")
    async def health():
        return {"status": "ok", "device": device, "model": "smolvla"}

    @app.websocket("/infer")
    async def infer_socket(ws: WebSocket):
        await ws.accept()
        print("[serve_smolvla] 클라이언트 접속")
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

                try:
                    # 락 + 상한 30초: 겹침 추론을 원천 차단하고, 그래도 추론이 멈추면
                    # 조용히 굶는 대신 로그와 에러 응답으로 드러낸다.
                    async with infer_lock:
                        actions = await asyncio.wait_for(
                            loop.run_in_executor(
                                None, infer_chunk, policy, preprocessor, postprocessor, obs
                            ),
                            timeout=30.0,
                        )
                except ValueError as contract_error:
                    print(f"[serve_smolvla] 계약 위반으로 청크 폐기: {contract_error}")
                    await ws.send_text(json.dumps({
                        "type": "error",
                        "obs_id": message["obs_id"],
                        "reason": str(contract_error),
                    }))
                    continue
                except asyncio.TimeoutError:
                    consecutive_timeouts["n"] += 1
                    print(f"[serve_smolvla] ⚠ 추론 30초 초과 (obs {message['obs_id']}, "
                          f"연속 {consecutive_timeouts['n']}회)", flush=True)
                    if consecutive_timeouts["n"] >= 2:
                        print("[serve_smolvla] ✖ CUDA 컨텍스트 사망 판정 — 프로세스 종료(감시 루프가 재기동)",
                              flush=True)
                        os._exit(3)  # 스레드가 CUDA에 붙박여 있어 정상 종료가 불가능하다
                    await ws.send_text(json.dumps({
                        "type": "error",
                        "obs_id": message["obs_id"],
                        "reason": "inference timeout",
                    }))
                    continue
                consecutive_timeouts["n"] = 0
                infer_done_time = time.monotonic()
                # 요청별 한 줄 로그 — 응답 두절이 생기면 이 로그의 공백으로 즉시 보인다
                print(f"[serve_smolvla] obs {message['obs_id']} → 청크 "
                      f"{(infer_done_time - recv_time) * 1000:.0f}ms", flush=True)

                await ws.send_text(json.dumps({
                    "type": "chunk",
                    "obs_id": message["obs_id"],
                    "capture_time": message["capture_time"],
                    "recv_time": recv_time,
                    "infer_done_time": infer_done_time,
                    "actions_flat": [value for row in actions for value in row],
                    "chunk_len": len(actions),
                    "action_dim": len(actions[0]) if actions else ACTION_DIM,
                }))
        except WebSocketDisconnect:
            print("[serve_smolvla] 클라이언트 접속 종료")

    return app


def main():
    parser = argparse.ArgumentParser(description="SmolVLA Unity WebSocket 추론 서버")
    parser.add_argument("--checkpoint", default="TeamMechu/smolvla-unity-serve-t2",
                        help="HF repo id 또는 로컬 체크포인트 디렉터리")
    parser.add_argument("--device", default="cuda" if torch.cuda.is_available() else "cpu")
    parser.add_argument("--host", default="127.0.0.1")
    # X-VLA 서버(8765)와 나란히 띄워 A/B 비교할 수 있도록 기본 포트를 비켜둔다
    parser.add_argument("--port", type=int, default=8766)
    args = parser.parse_args()

    policy, preprocessor, postprocessor = load_policy(args.checkpoint, args.device)
    app = create_app(policy, preprocessor, postprocessor, args.device)
    print(f"[serve_smolvla] ws://{args.host}:{args.port}/infer 대기 시작")
    uvicorn.run(app, host=args.host, port=args.port, log_level="warning")


if __name__ == "__main__":
    main()
