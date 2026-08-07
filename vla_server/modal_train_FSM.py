"""Modal entrypoint for the isolated X-VLA-FSM training pipeline.

This module intentionally leaves ``modal_train.py`` and its dataset/checkpoint
volumes untouched. The FSM dataset, run name, repo id, and checkpoint volume
all use an explicit FSM name so a legacy checkpoint cannot be selected by
accident.
"""

from __future__ import annotations

import os

import modal

from modal_train import (
    CPU_CORES,
    GPU,
    HF_SECRET_NAME,
    MAX_TIMEOUT_SECONDS,
    MEMORY_MB,
    base_image,
)


image = base_image.add_local_python_source(
    "modal_train",
    "train_xvla",
    "train_xvla_FSM",
    "unity_action_space",
    "convert_to_lerobot",
    "convert_to_lerobot_FSM",
    "FSM_task_contract",
)

app = modal.App("vla-xvla-FSM-train", image=image)

dataset_volume = modal.Volume.from_name("vla-fsm-dataset", create_if_missing=True)
checkpoint_volume = modal.Volume.from_name("vla-fsm-checkpoints", create_if_missing=True)
hf_cache_volume = modal.Volume.from_name("vla-hf-cache", create_if_missing=True)

VOLUMES = {
    "/data": dataset_volume,
    "/out": checkpoint_volume,
    "/cache/huggingface": hf_cache_volume,
}

DATASET_PATH = "/data/tranche_FSM"
DEFAULT_REPO_ID = "TeamMechu/serve-tray-FSM"
HF_DATASET_REPO = os.environ.get(
    "VLA_FSM_HF_DATASET_REPO", "TeamMechu/serve-tray-FSM-dataset"
)


def _require_fsm_name(value: str, label: str) -> None:
    if "fsm" not in value.lower():
        raise ValueError(f"{label} must contain 'FSM': {value}")


@app.function(
    volumes=VOLUMES,
    timeout=60 * 60,
    secrets=[modal.Secret.from_name(HF_SECRET_NAME)],
)
def fetch_dataset(hf_repo: str = HF_DATASET_REPO):
    """Download an already converted LeRobot FSM dataset into its own volume."""
    import json
    from pathlib import Path

    from huggingface_hub import snapshot_download

    _require_fsm_name(hf_repo, "HF dataset repo")
    snapshot_download(hf_repo, repo_type="dataset", local_dir=DATASET_PATH)
    dataset_volume.commit()

    info_path = Path(DATASET_PATH) / "meta" / "info.json"
    if not info_path.is_file():
        raise SystemExit(f"[FSM verify failed] missing {info_path}")
    info = json.loads(info_path.read_text(encoding="utf-8"))
    result = {
        "episodes": int(info["total_episodes"]),
        "frames": int(info["total_frames"]),
    }
    print(f"[FSM fetch] {result}", flush=True)
    return result


@app.function(volumes=VOLUMES, timeout=15 * 60)
def verify(repo_id: str = DEFAULT_REPO_ID):
    """Validate the uploaded FSM LeRobot dataset before renting a GPU."""
    from pathlib import Path

    import train_xvla_FSM as T
    from lerobot.datasets.lerobot_dataset import LeRobotDataset

    _require_fsm_name(repo_id, "repo id")
    root = Path(DATASET_PATH)
    if not (root / "meta" / "info.json").is_file():
        raise SystemExit(f"[FSM verify failed] missing {root}/meta/info.json")

    chunk_size = int(T.legacy.load_base_config(T.legacy.BASE_CHECKPOINT).chunk_size)
    dataset = LeRobotDataset(
        repo_id,
        root=root,
        delta_timestamps={
            "action": [i / T.legacy.CONTROL_HZ for i in range(chunk_size)]
        },
    )
    T.assert_fsm_dataset_contract(dataset)
    pos_weight = T.legacy.compute_pos_weight(dataset)
    result = {
        "episodes": dataset.num_episodes,
        "frames": dataset.num_frames,
        "pos_weight": round(pos_weight, 2),
    }
    print(f"[FSM verify] {result}", flush=True)
    return result


@app.function(
    gpu=GPU,
    cpu=CPU_CORES,
    memory=MEMORY_MB,
    volumes=VOLUMES,
    timeout=MAX_TIMEOUT_SECONDS,
    retries=0,
)
def train(
    steps: int = 30_000,
    batch_size: int = 16,
    num_workers: int = 4,
    save_every: int = 5_000,
    log_every: int = 100,
    pos_weight: float | None = None,
    seed: int = 1000,
    run_name: str = "FSM_t1",
    repo_id: str = DEFAULT_REPO_ID,
    profile: str = "",
):
    """Train X-VLA-FSM with direction-hint retention hard-fixed to zero."""
    import subprocess

    import train_xvla_FSM as T

    _require_fsm_name(run_name, "run name")
    _require_fsm_name(repo_id, "repo id")
    print(f"[FSM modal] {profile}", flush=True)
    print(
        subprocess.run(
            [
                "nvidia-smi",
                "--query-gpu=name,memory.total",
                "--format=csv,noheader",
            ],
            capture_output=True,
            text=True,
            check=False,
        ).stdout.strip(),
        flush=True,
    )

    argv = [
        "--dataset-root",
        DATASET_PATH,
        "--repo-id",
        repo_id,
        "--output-dir",
        f"/out/{run_name}",
        "--steps",
        str(steps),
        "--batch-size",
        str(batch_size),
        "--num-workers",
        str(num_workers),
        "--save-every",
        str(save_every),
        "--auto-resume",
        "--log-every",
        str(log_every),
        "--hint-keep-prob",
        "0",
        "--seed",
        str(seed),
        "--amp",
        "bf16",
    ]
    if pos_weight is not None:
        argv += ["--pos-weight", str(pos_weight)]

    def commit_checkpoint(path, step):
        checkpoint_volume.commit()
        print(f"[FSM modal] committed step {step}: {path}", flush=True)

    args = T.parse_args(argv)
    T.train(args, on_checkpoint=commit_checkpoint)
    hf_cache_volume.commit()


@app.local_entrypoint()
def main(
    steps: int = 30_000,
    batch_size: int = 16,
    save_every: int = 5_000,
    run_name: str = "FSM_t1",
    repo_id: str = DEFAULT_REPO_ID,
):
    train.remote(
        steps=steps,
        batch_size=batch_size,
        save_every=save_every,
        run_name=run_name,
        repo_id=repo_id,
        profile=f"GPU {GPU} / CPU {CPU_CORES} cores / RAM {MEMORY_MB} MiB",
    )
