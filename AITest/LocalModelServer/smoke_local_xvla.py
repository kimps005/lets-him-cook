"""로컬 X-VLA 서버의 WebSocket 계약과 단일 추론을 확인한다."""

import asyncio
import base64
import io
import json
import time

from PIL import Image
import websockets


async def main() -> None:
    image = Image.new("RGB", (512, 288), color=(96, 112, 128))
    buffer = io.BytesIO()
    image.save(buffer, format="JPEG", quality=85)
    request = {
        "type": "obs",
        "obs_id": 1,
        "capture_time": 0.0,
        "image_jpg_b64": base64.b64encode(buffer.getvalue()).decode("ascii"),
        "state": [0.0, 0.0, 0.0, 0.0, 0.0],
        "instruction": "serve customer 1 VISUAL_HINT=unavailable",
    }

    started = time.perf_counter()
    async with websockets.connect(
        "ws://127.0.0.1:8765/infer",
        open_timeout=10,
        max_size=4 * 1024 * 1024,
    ) as socket:
        await socket.send(json.dumps(request))
        response = json.loads(await asyncio.wait_for(socket.recv(), timeout=120))

    elapsed = time.perf_counter() - started
    if response.get("type") != "chunk":
        raise RuntimeError(f"청크 대신 받은 응답: {response}")

    chunk_len = int(response.get("chunk_len", 0))
    action_dim = int(response.get("action_dim", 0))
    actions = response.get("actions_flat", [])
    if chunk_len <= 0 or action_dim != 5 or len(actions) != chunk_len * action_dim:
        raise RuntimeError(
            "행동 계약 불일치: "
            f"chunk_len={chunk_len}, action_dim={action_dim}, values={len(actions)}"
        )

    print(
        json.dumps(
            {
                "status": "ok",
                "elapsed_seconds": round(elapsed, 3),
                "chunk_len": chunk_len,
                "action_dim": action_dim,
                "first_action": [round(float(v), 5) for v in actions[:action_dim]],
            },
            ensure_ascii=False,
        )
    )


if __name__ == "__main__":
    asyncio.run(main())

