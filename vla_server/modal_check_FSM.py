"""Modal의 X-VLA-FSM 체크포인트를 학습 데이터 표본으로 사후 점검한다.

이 검사는 모델 로드, (N, 5) 행동 계약, 학습 프레임의 interact 재현 여부를 본다.
학습 데이터 검사이므로 Unity 홀드아웃 롤아웃을 대신하지 않는다.
"""

from __future__ import annotations

import modal

from modal_train_FSM import (
    DATASET_PATH,
    DEFAULT_REPO_ID,
    checkpoint_volume,
    dataset_volume,
    image as training_image,
)


image = training_image.pip_install("fastapi", "uvicorn", "websockets").add_local_python_source(
    "serve_xvla",
    "serve_xvla_FSM",
    "modal_train_FSM",
    "modal_check_FSM",
)
app = modal.App("vla-xvla-FSM-check", image=image)


def _require_fsm_name(value: str, label: str) -> None:
    if "fsm" not in value.lower():
        raise ValueError(f"{label} must contain 'FSM': {value}")


@app.function(
    gpu="L40S",
    volumes={"/data": dataset_volume, "/out": checkpoint_volume},
    timeout=30 * 60,
)
def check(
    run_name: str = "FSM_t1",
    step: int = 30_000,
    samples: int = 20,
    repo_id: str = DEFAULT_REPO_ID,
    seed: int = 7,
):
    import random
    from pathlib import Path

    import numpy as np
    import torch
    from PIL import Image

    import serve_xvla as S
    import train_xvla_FSM as T
    from lerobot.datasets.lerobot_dataset import LeRobotDataset

    _require_fsm_name(run_name, "run name")
    _require_fsm_name(repo_id, "repo id")
    checkpoint = Path("/out") / run_name / f"step_{step:06d}"
    if not checkpoint.is_dir():
        raise SystemExit(f"[FSM check failed] checkpoint not found: {checkpoint}")

    policy, preprocessor, postprocessor = S.load_policy(str(checkpoint), "cuda")
    chunk_size = int(policy.config.chunk_size)
    dataset = LeRobotDataset(
        repo_id,
        root=Path(DATASET_PATH),
        delta_timestamps={
            "action": [index / T.legacy.CONTROL_HZ for index in range(chunk_size)]
        },
    )
    T.assert_fsm_dataset_contract(dataset)

    raw_actions = np.asarray(dataset.hf_dataset.with_format("numpy")["action"])
    positive = np.flatnonzero(raw_actions[:, T.legacy.INTERACT_IDX] > 0.5).tolist()
    negative = np.flatnonzero(raw_actions[:, T.legacy.INTERACT_IDX] <= 0.5).tolist()
    rng = random.Random(seed)
    picks = [
        (index, 1)
        for index in rng.sample(positive, min(samples, len(positive)))
    ] + [
        (index, 0)
        for index in rng.sample(negative, min(samples, len(negative)))
    ]

    adapter = T.FSMTrainingBatchAdapter()
    rows = []
    continuous_min = float("inf")
    continuous_max = float("-inf")
    for index, label in picks:
        item = dataset[index]
        adapted = adapter(
            {
                "task": [item["task"]],
                "observation.state": item["observation.state"].unsqueeze(0),
                "action": item["action"].unsqueeze(0),
            }
        )
        frame = (
            item[T.legacy.IMAGE_KEY]
            .clamp(0, 1)
            .mul(255)
            .to(torch.uint8)
            .permute(1, 2, 0)
            .cpu()
            .numpy()
        )
        observation = S.build_observation(
            policy,
            Image.fromarray(frame),
            item["observation.state"].tolist(),
            adapted["task"][0],
        )
        chunk = np.asarray(
            S.infer_chunk(policy, preprocessor, postprocessor, observation)
        )
        if chunk.shape != (chunk_size, T.legacy.REAL_ACTION_DIM):
            raise SystemExit(f"[FSM check failed] action shape: {chunk.shape}")
        continuous_min = min(continuous_min, float(chunk[:, :4].min()))
        continuous_max = max(continuous_max, float(chunk[:, :4].max()))
        rows.append(
            {
                "label": label,
                "first_interact": float(chunk[0, T.legacy.INTERACT_IDX]),
                "max_interact": float(chunk[:, T.legacy.INTERACT_IDX].max()),
                "task": adapted["task"][0],
            }
        )

    if continuous_min < -1.001 or continuous_max > 1.001:
        raise SystemExit(
            "[FSM check failed] continuous action range: "
            f"[{continuous_min:.4f}, {continuous_max:.4f}]"
        )

    positive_rows = [row for row in rows if row["label"] == 1]
    negative_rows = [row for row in rows if row["label"] == 0]
    recall = sum(row["first_interact"] > 0.5 for row in positive_rows)
    false_alarm = sum(row["first_interact"] > 0.5 for row in negative_rows)
    result = {
        "checkpoint": str(checkpoint),
        "samples": len(rows),
        "positive_first_tick_recall": f"{recall}/{len(positive_rows)}",
        "negative_first_tick_false_alarm": f"{false_alarm}/{len(negative_rows)}",
        "continuous_range": [round(continuous_min, 4), round(continuous_max, 4)],
        "legacy_collect_pickup_relabels": adapter.corrected_samples,
    }
    print(f"[FSM check] {result}", flush=True)
    return result


@app.local_entrypoint()
def main(
    run_name: str = "FSM_t1",
    step: int = 30_000,
    samples: int = 20,
    repo_id: str = DEFAULT_REPO_ID,
):
    check.remote(
        run_name=run_name,
        step=step,
        samples=samples,
        repo_id=repo_id,
    )
