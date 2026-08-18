# -*- coding: utf-8 -*-
"""X-VLA 추론 서버 골격 — 자체 WebSocket 비동기 어댑터 (ai_prd.md §4.6 폴백 경로 확정판).

LeRobot 공식 비동기 서버(policy_server)는 xvla를 지원하지 않으므로(#2619, 2026-07 기준
SUPPORTED_POLICIES에 미포함 확인) FastAPI WebSocket으로 직접 서빙한다.

데이터 계약은 텔레옵 레코더와 동일한 schema v3(5D 상태·5D 행동)이다:
  state  [local_forward_velocity, local_strafe_velocity, yaw_angular_velocity,
          hand_occupied, camera_pitch]  — 단위 m/s, m/s, deg/s, 0|1, deg의 원시 물리값.
          정규화는 전처리 파이프라인의 Normalizer가 데이터셋 통계로 수행한다.
  action [forward, strafe, yaw, pitch, interact] — 연속 4채널 [-1,1],
          interact는 0.5 상향 돌파에서만 1회 발화(에지 판정은 Unity 쪽 담당).

프로토콜 (Unity 추론 클라이언트 FR-5와 합의된 규약):
  요청  {"type":"obs", "obs_id":int, "capture_time":float,
         "image_jpg_b64":str, "state":[5], "instruction":str}
  응답  {"type":"chunk", "obs_id":int, "capture_time":float,
         "recv_time":float, "infer_done_time":float,
         "actions_flat":[a0,a1,a2,a3,a4, a0,a1,...], "chunk_len":int, "action_dim":5}
  - actions는 평탄화 1차원 배열 — Unity JsonUtility가 중첩 배열을 파싱하지 못하는 제약.
    클라이언트는 길이가 chunk_len × 5가 아니면 청크 전체를 폐기한다.
  - 모든 시각은 초 단위. capture_time은 클라이언트 시계(Unity Time.time) 그대로 반사해
    클라이언트가 staleness를 판정한다. recv/infer_done은 서버 단조 시계 — 구간 계측용(§4.6).

골격 단계의 한계 (본 구현 전 TODO):
  - 기본 체크포인트(lerobot/xvla-base)의 사전학습 action space 그대로 — 앞 5차원만 잘라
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
import traceback

import numpy as np
import torch
import uvicorn
from fastapi import FastAPI, WebSocket, WebSocketDisconnect
from PIL import Image

# schema v3 고정 계약 — 행동 5채널 [forward, strafe, yaw, pitch, interact].
# Unity 클라이언트(TeleopActionChunk.TryValidate)가 이 값과 다른 응답을 전부 거부하므로
# 서버·클라이언트 어느 쪽도 단독으로 바꿀 수 없다.
ACTION_DIM = 5

# 관측 뷰 규약 (vla_spec §1.1.6) — 주 시점 1개만 공급한다.
# X-VLA는 image_mask로 결측 뷰를 표시하고 마스킹된 슬롯은 이미지 인코더를 건너뛰므로
# (modeling_xvla._prepare_images / forward_vlm), 카메라 1대인 우리 구성에서 같은 프레임을
# image2·image3에 복제하면 정보 이득 없이 인코딩 비용만 늘어난다(실측 586.9ms → 512.9ms).
# 0번 슬롯이 텍스트 토큰과 병합되는 주 시점이라, 단일 카메라는 이 키에 넣어야 한다.
PRIMARY_IMAGE_KEY = "observation.images.image"

# ──────────────────────────────────────────────
# 정책 로드
# ──────────────────────────────────────────────

def load_policy(checkpoint: str, device: str):
    """lerobot의 X-VLA 정책과 공식 전·후처리 파이프라인을 로드한다.

    전처리 파이프라인(lerobot 0.4.4 실측: Rename → AddBatchDim → Tokenizer →
    ImageToFloat → ImageNetNormalize → AddDomainId → Device → Normalizer)이
    언어 토큰화(observation.language.tokens)까지 담당하므로 수동 조립하지 않는다.

    로드 **전에** Unity 액션 스페이스를 등록한다 — 파인튜닝 체크포인트는 config에
    `action_mode="unity_serve5"`를 담고 있어(§2.1), 미등록 상태로 열면 정책 생성자가
    `build_action_space`에서 KeyError로 죽는다. 기본 체크포인트(`ee6d`)에는 무해하다.
    """
    from lerobot.policies.factory import make_pre_post_processors
    from lerobot.policies.xvla.modeling_xvla import XVLAPolicy

    from unity_action_space import register_unity_action_space

    register_unity_action_space()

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
    """Unity 관측(JPG + 5차원 상태 + 지시문)을 전처리기 입력용 raw 딕셔너리로 변환한다.

    전처리 파이프라인이 배치 차원 추가·토큰화·float 변환·정규화를 전부 담당하므로,
    여기서는 "배치 없음 + uint8 CHW 이미지 + float32 상태 + task 문자열"만 만든다.
    - 이미지·상태 키와 형상은 config.input_features 실측(xvla-base: image/image2 256²,
      image3 224², state 8차원)을 따르되, 관측 뷰는 주 시점 1개만 공급한다(§1.1.6).
      나머지 슬롯은 전달하지 않으며 모델이 image_mask로 결측 처리한다 — 학습 데이터도 동일 구성이어야 한다.
    - schema v3의 5차원 상태는 피처 차원(max_state_dim)까지 제로 패딩한다.
      상태를 원시 물리 단위로 받는 것은 레코더(학습)와 동일한 규약이기 때문이다(§1.2).
      주의: xvla-base는 normalization_mapping의 STATE가 IDENTITY라 상태를 정규화하지 않는다
      — 통계 정규화가 걸리는 것은 ACTION(MEAN_STD)뿐이다. 채널 간 스케일 격차 문제는
      §1.2.1 차단 항목 #11에서 파인튜닝 config로 다룬다.
    """
    obs = {}
    input_features = getattr(policy.config, "input_features", {}) or {}
    image_keys = [k for k in input_features if "image" in k.lower()]
    state_keys = [k for k in input_features if "state" in k.lower()]

    # 주 시점 키만 남긴다. 체크포인트가 키 이름을 바꿀 가능성에 대비해,
    # 규약 키가 없으면 선언 순서상 첫 이미지 키(= 0번 슬롯)로 물러선다.
    if PRIMARY_IMAGE_KEY in image_keys:
        image_keys = [PRIMARY_IMAGE_KEY]
    elif image_keys:
        image_keys = image_keys[:1]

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
def infer_chunk(policy, preprocessor, postprocessor, raw_obs: dict, action_dim: int = ACTION_DIM) -> list:
    """raw 관측 1건을 전처리 → 청크 추론 → 후처리(비정규화)해 [[a0..a4] × N]으로 반환한다.

    공식 policy_server의 처리 순서(전처리 → predict_action_chunk → 스텝별 후처리)를 따른다.
    """
    batch = preprocessor(raw_obs)
    chunk = policy.predict_action_chunk(batch)  # (1, N, D)

    steps = []
    for i in range(chunk.shape[1]):
        steps.append(postprocessor(chunk[:, i, :]))
    actions = torch.stack(steps, dim=1).squeeze(0).to(torch.float32).cpu().numpy()

    # 방어: 모델 출력 차원이 계약보다 작으면 잘라내기가 조용히 4채널 응답을 만들어
    # Unity 쪽에서 pitch/interact가 밀려 해석될 수 있다. 축소 대신 즉시 실패시킨다.
    if actions.shape[1] < action_dim:
        raise ValueError(
            f"모델 행동 차원({actions.shape[1]})이 schema v3 계약({action_dim})보다 작습니다. "
            "체크포인트 또는 Unity action mode 등록을 확인하십시오."
        )

    # 사전학습 패딩 차원(max_action_dim)에서 실행 차원만 잘라 반환.
    # 파인튜닝 체크포인트(`unity_serve5`)는 액션 스페이스의 postprocess가 이미 5채널로 자르고
    # a4에 sigmoid를 적용하므로 이 슬라이스는 무작용이다 — 기본 체크포인트(20채널)에만 걸린다.
    return actions[:, :action_dim].tolist()


# ──────────────────────────────────────────────
# WebSocket 서버
# ──────────────────────────────────────────────

def create_app(policy, preprocessor, postprocessor, device: str) -> FastAPI:
    app = FastAPI(title="X-VLA Unity Adapter")

    # 추론 직렬화 잠금 — 정책 객체는 스레드 동시 호출 안전이 아니다. 클라이언트 재접속이 겹치면
    # 살아 있는 두 접속이 같은 정책을 동시에 호출해 내부 상태가 꼬이고, 이후 **모든** 요청이
    # 무응답으로 굳는다 (2026-08-03 데모 PC 실측: 느린 GPU에서 요청이 걸린 채 끊는 재접속이
    # 반복되면 재현 — 접속 로그만 쌓이고 응답 0, 재시작 전까지 회복 불가).
    infer_lock = asyncio.Lock()
    pickup_log_count = 0

    @app.get("/health")
    async def health():
        return {"status": "ok", "device": device}

    @app.websocket("/infer")
    async def infer_socket(ws: WebSocket):
        nonlocal pickup_log_count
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

                # 추론은 스레드 실행자로 — 이벤트 루프(수신)를 막지 않는다.
                # 잠금으로 접속 간 직렬화한다 — 한 번에 한 추론만 (위 infer_lock 주석 참조).
                try:
                    async with infer_lock:
                        actions = await loop.run_in_executor(
                            None, infer_chunk, policy, preprocessor, postprocessor, obs
                        )
                except ValueError as contract_error:
                    # 계약 위반은 접속을 끊지 않고 이 관측만 건너뛴다.
                    # 클라이언트는 chunk가 아닌 메시지를 폐기하고 버퍼 보충을 계속 시도한다.
                    print(f"[serve_xvla] 계약 위반으로 청크 폐기: {contract_error}")
                    await ws.send_text(json.dumps({
                        "type": "error",
                        "obs_id": message["obs_id"],
                        "reason": str(contract_error),
                    }))
                    continue
                # 픽업 단계에서 후처리 직후의 a4(interact)를 기록해 원인 범위를 분리한다.
                # 이 로그는 행동을 수정하지 않고, 서버가 Unity로 보내기 직전의 값만 관찰한다.
                instruction = message.get("instruction", "")
                if "TASK_STAGE=PICKUP_SERVING_TRAY" in instruction and pickup_log_count < 128:
                    interact_values = [
                        float(row[4]) for row in actions if len(row) > 4
                    ]
                    if interact_values:
                        preview = ",".join(f"{value:.4f}" for value in interact_values[:8])
                        print(
                            "[serve_xvla][PickupAction] "
                            f"obs_id={message.get('obs_id')}, chunk_len={len(actions)}, "
                            f"postprocessed_a4_min={min(interact_values):.4f}, "
                            f"postprocessed_a4_max={max(interact_values):.4f}, "
                            f"first8=[{preview}]"
                        )
                    else:
                        print(
                            "[serve_xvla][PickupAction] "
                            f"obs_id={message.get('obs_id')}, chunk_len={len(actions)}, "
                            "postprocessed_a4=UNAVAILABLE"
                        )
                    pickup_log_count += 1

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
                    "action_dim": len(actions[0]) if actions else ACTION_DIM,
                }))
        except WebSocketDisconnect:
            print("[serve_xvla] 클라이언트 접속 종료")
        except Exception:
            # 예기치 못한 예외가 조용히 삼켜지면 "접속만 쌓이고 무응답"의 원인을 알 수 없다 —
            # 반드시 전체 트레이스백을 남긴다 (접속 하나가 죽어도 서버 자체는 계속 돈다).
            print("[serve_xvla] 접속 처리 중 예외:\n" + traceback.format_exc())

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
