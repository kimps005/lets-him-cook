"""FSM 전용 X-VLA WebSocket 추론 서버.

기존 ``serve_xvla.py``의 이미지·상태·행동 계약을 그대로 재사용하되 모든
관측 요청의 instruction에 다음 접미사가 있는지 검증한다.

    TASK_STAGE=<stage> VLM_RESULT=<result>

계약이 없는 요청은 일반 X-VLA 모델로 잘못 연결된 것으로 보고 해당 관측만
거부한다. 체크포인트 이름에도 ``FSM``을 강제한다.
"""

from __future__ import annotations

import argparse
import asyncio
import base64
import io
import json
import time

import torch
import uvicorn
from fastapi import FastAPI, WebSocket, WebSocketDisconnect
from PIL import Image

import serve_xvla as legacy
from FSM_task_contract import parse_fsm_task


MODEL_FAMILY_NAME = "X-VLA-FSM"
BASELINE_CHECKPOINT = "lerobot/xvla-base"


def is_supported_checkpoint(checkpoint: str) -> bool:
    """FSM 서버에서 허용할 checkpoint 이름인지 검증한다.

    학습된 FSM checkpoint는 이름에 ``FSM``을 포함해야 한다는 기존 안전장치를
    유지한다. 다만 학습 전후 비교의 비학습 기준선은 원본
    ``lerobot/xvla-base`` 자체이므로, 이 정확한 ID만 예외적으로 허용한다.
    추측성 이름이나 다른 legacy checkpoint를 허용하지 않아 실험 조건이
    조용히 바뀌는 것을 막는다.
    """
    normalized = str(checkpoint or "").strip().lower()
    return normalized == BASELINE_CHECKPOINT or "fsm" in normalized


def create_app(policy, preprocessor, postprocessor, device: str) -> FastAPI:
    app = FastAPI(title="X-VLA-FSM Unity Adapter")

    # 추론 직렬화 잠금 — serve_xvla.py의 동일 패치를 이 핸들러에도 적용한다 (2026-08-05
    # 리허설 중 재발 실측). 이 파일은 legacy의 infer_chunk만 빌려 쓰고 핸들러는 별도라
    # legacy 쪽 잠금이 여기엔 미치지 않는다. 정책 객체는 스레드 동시 호출 안전이 아니므로,
    # 클라이언트의 3초 재요청이 동시 추론을 만들면 이후 모든 요청이 무응답으로 굳는다.
    infer_lock = asyncio.Lock()

    @app.get("/health")
    async def health():
        return {
            "status": "ok",
            "device": device,
            "model_family": MODEL_FAMILY_NAME,
            # 픽셀 계약(서빙 A안, 2026-08-12)은 VLM_RESULT 없이 TASK_STAGE만 온다 —
            # parse_fsm_task가 두 형식을 모두 검증한다.
            "instruction_contract": "serve: TASK_STAGE-only / collect: TASK_STAGE + VLM_RESULT",
        }

    @app.websocket("/infer")
    async def infer_socket(ws: WebSocket):
        await ws.accept()
        print("[serve_xvla_FSM] 클라이언트 접속")
        loop = asyncio.get_running_loop()
        try:
            while True:
                message = json.loads(await ws.receive_text())
                if message.get("type") != "obs":
                    continue
                recv_time = time.monotonic()
                instruction = message.get("instruction", "")
                try:
                    parse_fsm_task(instruction)
                except ValueError as contract_error:
                    await ws.send_text(
                        json.dumps(
                            {
                                "type": "error",
                                "obs_id": message.get("obs_id", -1),
                                "reason": str(contract_error),
                            },
                            ensure_ascii=False,
                        )
                    )
                    continue

                image_bytes = base64.b64decode(message["image_jpg_b64"])
                image_pil = Image.open(io.BytesIO(image_bytes)).convert("RGB")
                obs = legacy.build_observation(
                    policy, image_pil, message["state"], instruction
                )
                try:
                    # 잠금으로 접속 간 직렬화 — 한 번에 한 추론만 (위 infer_lock 주석 참조).
                    async with infer_lock:
                        actions = await loop.run_in_executor(
                            None,
                            legacy.infer_chunk,
                            policy,
                            preprocessor,
                            postprocessor,
                            obs,
                        )
                except ValueError as contract_error:
                    await ws.send_text(
                        json.dumps(
                            {
                                "type": "error",
                                "obs_id": message["obs_id"],
                                "reason": str(contract_error),
                            },
                            ensure_ascii=False,
                        )
                    )
                    continue
                infer_done_time = time.monotonic()
                await ws.send_text(
                    json.dumps(
                        {
                            "type": "chunk",
                            "obs_id": message["obs_id"],
                            "capture_time": message["capture_time"],
                            "recv_time": recv_time,
                            "infer_done_time": infer_done_time,
                            "actions_flat": [
                                value for row in actions for value in row
                            ],
                            "chunk_len": len(actions),
                            "action_dim": (
                                len(actions[0])
                                if actions
                                else legacy.ACTION_DIM
                            ),
                        }
                    )
                )
        except WebSocketDisconnect:
            print("[serve_xvla_FSM] 클라이언트 접속 종료")

    return app


def main(argv=None) -> None:
    parser = argparse.ArgumentParser(
        description="X-VLA-FSM Unity WebSocket 추론 서버"
    )
    parser.add_argument("--checkpoint", required=True)
    parser.add_argument(
        "--device", default="cuda" if torch.cuda.is_available() else "cpu"
    )
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8766)
    args = parser.parse_args(argv)
    if not is_supported_checkpoint(args.checkpoint):
        raise SystemExit(
            "FSM 추론 체크포인트는 이름에 FSM이 포함되어야 하거나 "
            f"비학습 기준선 {BASELINE_CHECKPOINT!r}이어야 합니다."
        )

    checkpoint_kind = (
        "untrained_base"
        if args.checkpoint.strip().lower() == BASELINE_CHECKPOINT
        else "fsm_finetuned"
    )
    print(f"[serve_xvla_FSM] checkpoint_kind={checkpoint_kind}")

    policy, preprocessor, postprocessor = legacy.load_policy(
        args.checkpoint, args.device
    )
    app = create_app(policy, preprocessor, postprocessor, args.device)
    print(f"[serve_xvla_FSM] ws://{args.host}:{args.port}/infer 대기 시작")
    uvicorn.run(app, host=args.host, port=args.port, log_level="warning")


if __name__ == "__main__":
    main()
