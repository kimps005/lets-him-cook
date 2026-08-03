"""Modal 실행 정의 — SmolVLA(`train_smolvla.py`) 프로브·학습용 (44단계 대조 실험).

`modal_train.py`(X-VLA)와 같은 구조이되 두 가지가 다르다:
  - 데이터셋을 `modal volume put`이 아니라 **HuggingFace Hub에서 내려받는다**
    (43단계 배포 채널 전환). `fetch_dataset`을 먼저 한 번 실행해 볼륨에 캐시한다.
  - 이미지에 `num2words`가 추가된다 (SmolVLM 프로세서 의존성, 스모크에서 실측).

    # 0) 데이터셋 준비 (트랜치마다 1회) — HF private repo → 볼륨 /data/tranche2
    modal run vla_server/modal_train_smolvla.py::fetch_dataset

    # 1) 프로브 — GPU는 환경변수로 선택
    $env:VLA_GPU="RTX-PRO-6000"; modal run vla_server/modal_train_smolvla.py --steps 100 --run-name smolvla_probe_rtx
    $env:VLA_GPU="L40S";         modal run vla_server/modal_train_smolvla.py --steps 100 --run-name smolvla_probe_l40s

    # 2) 본 학습 (프로브로 GPU 확정 후)
    modal run --detach vla_server/modal_train_smolvla.py --steps 30000 --run-name smolvla_t2

`huggingface` 시크릿은 `fetch_dataset`에만 붙인다 — private 데이터셋 다운로드에만 토큰이
필요하고(smolvla_base는 공개), train까지 붙이면 시크릿 없는 팀원이 train도 못 돌린다
(modal_train.py의 2026-07-29 교훈과 동일).

⚠️ §7.4상 재개 불가 — retries=0, 체크포인트마다 Volume 커밋. modal_train.py 주의사항 동일.
"""

import os

import modal

# ──────────────────────────────────────────────
# 컴퓨트 프로필 — modal_train.py와 동일한 환경변수 규약
# ──────────────────────────────────────────────
GPU = os.environ.get("VLA_GPU", "L40S")
CPU_CORES = float(os.environ.get("VLA_CPU", "8"))
MEMORY_MB = int(os.environ.get("VLA_MEMORY_MB", str(32 * 1024)))

# ──────────────────────────────────────────────
# 이미지 — 로컬 검증 환경(conda `vla`)과 같은 버전 고정 + num2words
# ──────────────────────────────────────────────
base_image = (
    modal.Image.debian_slim(python_version="3.11")
    .apt_install("git", "ffmpeg", "libgl1", "libglib2.0-0")
    .pip_install(
        "torch==2.10.0",
        "lerobot==0.4.4",
        "transformers==4.57.6",
        "numpy==2.2.6",
        "pillow==12.3.0",
        "num2words",  # SmolVLM 프로세서 의존성 — 없으면 정책 생성 시 ImportError
    )
    .env({
        "HF_HOME": "/cache/huggingface",
        "PYTHONUNBUFFERED": "1",
    })
)

image = base_image.add_local_python_source(
    "train_xvla", "train_smolvla", "unity_action_space", "convert_to_lerobot"
)

app = modal.App("vla-smolvla-train", image=image)

dataset_volume = modal.Volume.from_name("vla-serve-dataset", create_if_missing=True)
checkpoint_volume = modal.Volume.from_name("vla-serve-checkpoints", create_if_missing=True)
hf_cache_volume = modal.Volume.from_name("vla-hf-cache", create_if_missing=True)

VOLUMES = {
    "/data": dataset_volume,
    "/out": checkpoint_volume,
    "/cache/huggingface": hf_cache_volume,
}

HF_DATASET_REPO = "TeamMechu/serve-teleop-dataset"
DATASET_PATH = "/data/tranche2"

MAX_TIMEOUT_SECONDS = 24 * 60 * 60


@app.function(
    volumes=VOLUMES,
    timeout=60 * 60,
    secrets=[modal.Secret.from_name("huggingface")],  # private repo 읽기용 HF_TOKEN
)
def fetch_dataset():
    """HF Hub의 데이터셋 repo를 볼륨에 내려받는다 (트랜치마다 1회, GPU 미사용).

    이미 받은 파일은 건너뛰므로 재실행해도 안전하다. 받은 뒤 §7.3 최소 검증
    (meta/info.json 존재·에피소드 수)을 수행해 GPU 실행 전에 업로드 문제를 잡는다.
    """
    import json
    from pathlib import Path

    from huggingface_hub import snapshot_download

    snapshot_download(HF_DATASET_REPO, repo_type="dataset", local_dir=DATASET_PATH)
    dataset_volume.commit()

    info_path = Path(DATASET_PATH) / "meta" / "info.json"
    if not info_path.is_file():
        raise SystemExit(f"[검증 실패] {info_path} 없음 — repo 루트에 meta/가 있는지 확인하라")
    info = json.loads(info_path.read_text(encoding="utf-8"))
    print(f"[fetch] 완료: 에피소드 {info['total_episodes']}편 / 프레임 {info['total_frames']}")
    return {"episodes": info["total_episodes"], "frames": info["total_frames"]}


@app.function(
    gpu=GPU,
    cpu=CPU_CORES,
    memory=MEMORY_MB,
    volumes=VOLUMES,
    timeout=MAX_TIMEOUT_SECONDS,
    retries=0,  # §7.4 재개 불가 — 자동 재시도는 "처음부터 다시"의 조용한 반복이다
)
def train(
    steps: int = 30_000,
    batch_size: int = 16,
    num_workers: int = 4,
    save_every: int = 5_000,
    log_every: int = 100,
    hint_keep_prob: float = 0.30,
    pos_weight: float | None = None,
    seed: int = 1000,
    run_name: str = "smolvla_t2",
    profile: str = "(로컬에서 전달되지 않음)",
):
    """SmolVLA 파인튜닝. 인자는 `train_smolvla`의 CLI 파서를 그대로 통과한다."""
    import subprocess
    import time

    import train_smolvla as T

    print(f"[modal] 프로필: {profile}", flush=True)
    print(subprocess.run(["nvidia-smi", "--query-gpu=name,memory.total",
                          "--format=csv,noheader"], capture_output=True, text=True).stdout.strip())
    started = time.perf_counter()

    argv = [
        "--dataset-root", DATASET_PATH,
        "--repo-id", HF_DATASET_REPO,
        "--output-dir", f"/out/{run_name}",
        "--steps", str(steps),
        "--batch-size", str(batch_size),
        "--num-workers", str(num_workers),
        "--save-every", str(save_every),
        "--log-every", str(log_every),
        "--hint-keep-prob", str(hint_keep_prob),
        "--seed", str(seed),
        "--amp", "bf16",
    ]
    if pos_weight is not None:
        argv += ["--pos-weight", str(pos_weight)]

    def commit_checkpoint(path, step):
        checkpoint_volume.commit()
        print(f"[modal] Volume 커밋 완료 (step {step}): {path}", flush=True)

    T.train(T.parse_args(argv), on_checkpoint=commit_checkpoint)
    hf_cache_volume.commit()  # smolvla_base·SmolVLM2 캐시를 다음 실행에서 재사용

    # 짧은 프로브는 고정 오버헤드(모델 로드·저장)가 지배적 — 처리량은 학습 로그 it/s로 판단
    elapsed = time.perf_counter() - started
    print(
        f"[modal] {steps} step 완료 / 벽시계 {elapsed / 60:.1f}분 (모델 로드·저장 포함). "
        "처리량은 위 학습 로그의 it/s로 판단하라.",
        flush=True,
    )


@app.local_entrypoint()
def main(
    steps: int = 30_000,
    batch_size: int = 16,
    save_every: int = 5_000,
    hint_keep_prob: float = 0.30,
    pos_weight: float = None,  # §2.1 — 생략 시 데이터셋에서 재계산(51.5). 과발화 스윕용으로 노출
    run_name: str = "smolvla_t2",
):
    train.remote(
        steps=steps,
        batch_size=batch_size,
        save_every=save_every,
        hint_keep_prob=hint_keep_prob,
        pos_weight=pos_weight,
        run_name=run_name,
        profile=f"GPU {GPU} / CPU {CPU_CORES}코어 / RAM {MEMORY_MB}MiB",
    )
