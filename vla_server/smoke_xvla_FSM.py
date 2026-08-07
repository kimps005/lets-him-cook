"""실행 중인 X-VLA-FSM WebSocket 서버의 요청/응답 계약을 스모크한다."""

from __future__ import annotations

import argparse
import asyncio
import base64
import io
import json
import math
import time

from PIL import Image
import websockets


ACTION_DIM = 5


def _request(obs_id: int, instruction: str) -> dict:
    image = Image.new("RGB", (512, 288), color=(96, 112, 128))
    buffer = io.BytesIO()
    image.save(buffer, format="JPEG", quality=85)
    return {
        "type": "obs",
        "obs_id": obs_id,
        "capture_time": 0.0,
        "image_jpg_b64": base64.b64encode(buffer.getvalue()).decode("ascii"),
        "state": [0.0, 0.0, 0.0, 0.0, 0.0],
        "instruction": instruction,
    }


def _validate_chunk(response: dict) -> dict:
    if response.get("type") != "chunk":
        raise RuntimeError(f"청크 대신 받은 응답: {response}")
    chunk_len = int(response.get("chunk_len", 0))
    action_dim = int(response.get("action_dim", 0))
    actions = response.get("actions_flat", [])
    if chunk_len <= 0 or action_dim != ACTION_DIM:
        raise RuntimeError(
            f"행동 형상 계약 위반: chunk_len={chunk_len}, action_dim={action_dim}"
        )
    if len(actions) != chunk_len * action_dim:
        raise RuntimeError(
            f"평탄 행동 길이 계약 위반: {len(actions)} != {chunk_len * action_dim}"
        )
    values = [float(value) for value in actions]
    if not all(math.isfinite(value) for value in values):
        raise RuntimeError("행동 청크에 NaN 또는 Inf가 있습니다.")
    continuous = [
        values[offset + channel]
        for offset in range(0, len(values), action_dim)
        for channel in range(4)
    ]
    interact = values[4::action_dim]
    if min(continuous) < -1.001 or max(continuous) > 1.001:
        raise RuntimeError(
            f"연속 행동 범위 위반: [{min(continuous):.5f}, {max(continuous):.5f}]"
        )
    if min(interact) < -0.001 or max(interact) > 1.001:
        raise RuntimeError(
            f"interact 범위 위반: [{min(interact):.5f}, {max(interact):.5f}]"
        )
    return {
        "chunk_len": chunk_len,
        "action_dim": action_dim,
        "continuous_range": [round(min(continuous), 5), round(max(continuous), 5)],
        "interact_range": [round(min(interact), 5), round(max(interact), 5)],
        "first_action": [round(value, 5) for value in values[:action_dim]],
    }


async def smoke(url: str, timeout_seconds: float) -> dict:
    started = time.perf_counter()
    async with websockets.connect(
        url,
        open_timeout=10,
        max_size=4 * 1024 * 1024,
    ) as socket:
        await socket.send(json.dumps(_request(1, "serve customer 1")))
        rejected = json.loads(
            await asyncio.wait_for(socket.recv(), timeout=timeout_seconds)
        )
        if rejected.get("type") != "error" or rejected.get("obs_id") != 1:
            raise RuntimeError(f"FSM 접미사 없는 요청이 거부되지 않았습니다: {rejected}")

        instruction = (
            "serve customer 1 TASK_STAGE=ACQUIRE_SERVING_TRAY "
            "VLM_RESULT=TARGET_UNCLEAR"
        )
        await socket.send(json.dumps(_request(2, instruction)))
        response = json.loads(
            await asyncio.wait_for(socket.recv(), timeout=timeout_seconds)
        )

    result = _validate_chunk(response)
    result.update(
        {
            "status": "ok",
            "url": url,
            "elapsed_seconds": round(time.perf_counter() - started, 3),
            "missing_contract_rejected": True,
        }
    )
    return result


def parse_args(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--url", default="ws://127.0.0.1:8766/infer")
    parser.add_argument("--timeout-seconds", type=float, default=120.0)
    return parser.parse_args(argv)


def main(argv=None) -> None:
    args = parse_args(argv)
    result = asyncio.run(smoke(args.url, args.timeout_seconds))
    print(json.dumps(result, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
