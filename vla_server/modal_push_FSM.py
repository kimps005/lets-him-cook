"""Push an X-VLA-FSM checkpoint from the isolated Modal FSM volume."""

from __future__ import annotations

import modal

from modal_train_FSM import (
    HF_SECRET_NAME,
    checkpoint_volume,
    image as training_image,
)


image = training_image.add_local_python_source("modal_train_FSM")
app = modal.App("vla-xvla-FSM-push", image=image)

REQUIRED_PATTERNS = [
    "config.json",
    "model.safetensors",
    "policy_preprocessor.json",
    "preprocessor_step",
]


def _require_fsm_name(value: str, label: str) -> None:
    if "fsm" not in value.lower():
        raise ValueError(f"{label} must contain 'FSM': {value}")


@app.function(
    volumes={"/out": checkpoint_volume},
    timeout=2 * 60 * 60,
    secrets=[modal.Secret.from_name(HF_SECRET_NAME)],
)
def push(
    hf_repo: str,
    run_name: str = "FSM_t1",
    step: int | None = None,
    revision: str | None = None,
    private: bool = True,
):
    from pathlib import Path

    from huggingface_hub import HfApi

    _require_fsm_name(hf_repo, "HF model repo")
    _require_fsm_name(run_name, "run name")
    run_dir = Path("/out") / run_name
    if not run_dir.is_dir():
        raise SystemExit(f"[FSM push failed] run directory not found: {run_dir}")

    if step is None:
        candidates = sorted(p for p in run_dir.iterdir() if p.name.startswith("step_"))
        if not candidates:
            raise SystemExit(f"[FSM push failed] no checkpoint under {run_dir}")
        checkpoint = candidates[-1]
    else:
        checkpoint = run_dir / f"step_{step:06d}"
        if not checkpoint.is_dir():
            raise SystemExit(f"[FSM push failed] checkpoint not found: {checkpoint}")

    names = [path.name for path in checkpoint.iterdir()]
    missing = [
        pattern for pattern in REQUIRED_PATTERNS if not any(pattern in name for name in names)
    ]
    if missing:
        raise SystemExit(f"[FSM push failed] missing checkpoint files: {missing}")

    api = HfApi()
    api.create_repo(repo_id=hf_repo, private=private, exist_ok=True)
    if revision:
        api.create_branch(repo_id=hf_repo, branch=revision, exist_ok=True)
    result = api.upload_folder(
        folder_path=str(checkpoint),
        repo_id=hf_repo,
        revision=revision,
        commit_message=f"{run_name} {checkpoint.name} (X-VLA-FSM)",
    )
    print(f"[FSM push] complete: {result}", flush=True)
    return str(result)


@app.local_entrypoint()
def main(
    hf_repo: str,
    run_name: str = "FSM_t1",
    step: int | None = None,
    revision: str | None = None,
    private: bool = True,
):
    push.remote(
        hf_repo=hf_repo,
        run_name=run_name,
        step=step,
        revision=revision,
        private=private,
    )
