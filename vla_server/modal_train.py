"""Modal 실행 정의 — L40S에서 `train_xvla.py`를 돌린다 (vla_spec §7.8).

로컬 8GB GPU로는 옵티마이저 상태를 못 올려서(파라미터 879.5M, fp32 기준 14.4GB) 학습이
불가능하다. L40S(48GB)에서는 여유 33GB로 돈다.

    # 0) 준비 (한 번만)
    pip install modal
    modal setup

    # 1) 데이터셋 준비 — 아래 둘 중 하나
    #    1-a) HF Hub에서 내려받기 (권장 — 로컬 변환본이 없어도 된다)
    #         시크릿 이름은 아래 HF_SECRET_NAME 상수를 따른다. 키 이름은 반드시 HF_TOKEN.
    modal run vla_server/modal_train.py::fetch_dataset
    #    1-b) 로컬 변환 출력 트리를 직접 올리기 (약 1.2GB)
    modal volume create vla-serve-dataset
    modal volume put vla-serve-dataset <로컬_변환출력> /tranche1

    # 2) 업로드 검증 — GPU를 쓰지 않는다. 계약 위반을 여기서 잡아야 L40S 시간을 안 태운다
    modal run vla_server/modal_train.py::verify

    # 3) 학습
    modal run --detach vla_server/modal_train.py --steps 30000 --batch-size 16

    # 4-a) 체크포인트를 HuggingFace private repo로 올린다 (§7.5) — 별도 앱, 토큰은 시크릿으로
    modal secret create huggingface HF_TOKEN=<본인_토큰>
    modal run vla_server/modal_push.py --hf-repo <계정>/xvla-unity-serve-t1

    # 4-b) 또는 로컬로 내려받는다 (편당 약 3.5GB)
    modal volume ls  vla-serve-checkpoints
    modal volume get vla-serve-checkpoints /t1/step_030000 ./runs/

⚠️ 재개할 수 없는 실행이다: §7.4가 이어 학습을 금지하고 스크립트도 가드로 막으므로, 중단되면
   **처음부터 다시 돌려야 한다.** 그래서 `retries=0`(자동 재시도가 조용히 처음부터 다시
   돌지 않게)이고, 체크포인트마다 Volume을 커밋한다(중간 산출물이라도 건지기 위해).
   본 실행 전 `--steps 100`으로 스텝 시간을 실측해 총 소요·비용을 먼저 확정하라.

업로드(`push`)는 **`modal_push.py`로 분리**돼 있다. Modal은 앱 로드 시 그 앱의 모든 함수의
   시크릿을 해석하므로, 업로드 함수를 여기 두면 `huggingface` 시크릿이 없는 사람은 `verify`·
   `train`조차 실행하지 못한다(2026-07-29 실제로 겪었다).
"""

import os

import modal

# ──────────────────────────────────────────────
# 컴퓨트 프로필 — 환경변수로 바꾼다
# ──────────────────────────────────────────────
# Modal 함수 데코레이터는 로컬 import 시점에 평가되므로, GPU 종류를 바꾸려면 이 값을 바꿔야 한다.
# 프로브를 여러 GPU에서 돌려 비교할 수 있도록 환경변수로 열어둔다.
#     PowerShell:  $env:VLA_GPU="RTX-PRO-6000"; modal run vla_server/modal_train.py --steps 100
#
# CPU·RAM을 명시하는 이유: 기본 예약값은 아주 작아서(0.125코어) 데이터로더가 굶을 수 있다.
# GPU가 아무리 빨라도 parquet 디코드·이미지 전처리가 못 따라가면 스텝 시간이 줄지 않는다.
# 실측 요금(2026-07-29): L40S $1.97/hr, RTX-PRO-6000 $3.05/hr (0.125코어·256MiB 기준),
# CPU 8코어 + RAM 32GiB 추가분은 양쪽 공통 $1.88/hr.
GPU = os.environ.get("VLA_GPU", "L40S")
CPU_CORES = float(os.environ.get("VLA_CPU", "8"))
MEMORY_MB = int(os.environ.get("VLA_MEMORY_MB", str(32 * 1024)))

# ──────────────────────────────────────────────
# 이미지 — 로컬 검증 환경(conda `vla`)과 같은 버전으로 고정한다
# ──────────────────────────────────────────────
# torch는 L40S(Ada, sm_89)라 기본 CUDA 휠로 충분하다.
# cu128 지정은 로컬 RTX 5060(Blackwell) 때문이었지 여기서는 불필요하다.
#
# `base_image`(로컬 소스 미포함)를 따로 둔다 — Modal은 `add_local_*` 이후에 빌드 단계를 더할 수
# 없으므로, 의존성을 추가하는 다른 앱(`modal_check.py`)이 이 지점에서 갈라져야 한다.
base_image = (
    modal.Image.debian_slim(python_version="3.11")
    .apt_install("git", "ffmpeg", "libgl1", "libglib2.0-0")  # lerobot 의존(opencv·av)
    .pip_install(
        "torch==2.10.0",
        "lerobot==0.4.4",
        "transformers==4.57.6",
        "numpy==2.2.6",
        "pillow==12.3.0",
    )
    .env({
        # 베이스 체크포인트(약 2GB)를 Volume에 캐시해 실행마다 다시 받지 않는다
        "HF_HOME": "/cache/huggingface",
        "PYTHONUNBUFFERED": "1",
    })
)

# 우리 모듈 3개를 컨테이너 sys.path에 올린다. train_xvla는 convert_to_lerobot에서
# 채널 계약 상수를, unity_action_space에서 액션 스페이스를 가져온다.
image = base_image.add_local_python_source(
    "train_xvla", "unity_action_space", "convert_to_lerobot"
)

app = modal.App("vla-xvla-train", image=image)

# ──────────────────────────────────────────────
# Volume — 데이터셋(읽기) / 체크포인트(쓰기) / HF 캐시
# ──────────────────────────────────────────────
dataset_volume = modal.Volume.from_name("vla-serve-dataset", create_if_missing=True)
checkpoint_volume = modal.Volume.from_name("vla-serve-checkpoints", create_if_missing=True)
hf_cache_volume = modal.Volume.from_name("vla-hf-cache", create_if_missing=True)

VOLUMES = {
    "/data": dataset_volume,
    "/out": checkpoint_volume,
    "/cache/huggingface": hf_cache_volume,
}

DATASET_PATH = "/data/tranche1"  # `modal volume put`의 원격 경로와 같아야 한다
DEFAULT_REPO_ID = "unity/serve_teleop_t1"

# HF Hub의 데이터셋 repo — `modal volume put`으로 직접 올리는 대신 여기서 받을 수 있다.
# 볼륨을 정리하거나 다른 사람이 학습을 재현할 때 업로드본이 없으면 파이프라인이 멈추므로,
# SmolVLA 경로(modal_train_smolvla.fetch_dataset)와 같은 수단을 X-VLA 쪽에도 둔다.
HF_DATASET_REPO = "TeamMechu/serve-teleop-dataset"

# HF 토큰을 담은 Modal 시크릿 이름. 워크스페이스에 실재하는 이름은 `huggingface-secret`이며
# (2026-07-31 생성), 파일 상단 주석과 `modal_push.py`가 쓰는 `huggingface`와 다르다.
# 이름이 어긋나면 `Secret 'huggingface' not found`로 컨테이너가 즉시 죽는다.
HF_SECRET_NAME = "huggingface-secret"

# Modal 함수 상한은 24시간이다. 이 시간을 넘길 규모라면 스텝 수를 줄이거나 배치를 키운다 —
# §7.4상 이어 학습이 불가능하므로 "이어서 돌리기"는 선택지가 아니다.
MAX_TIMEOUT_SECONDS = 24 * 60 * 60


@app.function(
    volumes=VOLUMES,
    timeout=60 * 60,
    secrets=[modal.Secret.from_name(HF_SECRET_NAME)],  # private repo 읽기용 HF_TOKEN
)
def fetch_dataset():
    """HF Hub의 데이터셋 repo를 `DATASET_PATH`에 내려받는다 (트랜치마다 1회, GPU 미사용).

    이미 받은 파일은 건너뛰므로 재실행해도 안전하다. 받은 뒤 §7.3 최소 검증(meta/info.json
    존재·에피소드 수)을 수행해 GPU 실행 전에 업로드 문제를 잡는다.

    이 함수가 없으면 볼륨이 비었을 때 `modal volume put`으로 1.2GB를 다시 올리는 것 말고는
    복구 수단이 없다 — 실제로 2026-08-02에 `/data/tranche1`이 사라져 학습이 막혔다.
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


@app.function(volumes=VOLUMES, timeout=15 * 60)
def verify(repo_id: str = DEFAULT_REPO_ID):
    """업로드된 데이터셋이 학습 계약을 만족하는지 CPU에서 확인한다 (§7.3).

    GPU 컨테이너를 띄우기 전에 돌리는 것이 요점이다 — 업로드 누락·경로 오타·스키마 불일치를
    L40S 요금 없이 잡는다.
    """
    from pathlib import Path

    import train_xvla as T
    from lerobot.datasets.lerobot_dataset import LeRobotDataset

    root = Path(DATASET_PATH)
    if not (root / "meta" / "info.json").is_file():
        raise SystemExit(f"[검증 실패] {root}/meta/info.json 이 없다 — 업로드 경로를 확인하라")

    chunk_size = int(T.load_base_config(T.BASE_CHECKPOINT).chunk_size)
    dataset = LeRobotDataset(
        repo_id,
        root=root,
        delta_timestamps={"action": [i / T.CONTROL_HZ for i in range(chunk_size)]},
    )
    T.assert_dataset_contract(dataset)
    pos_weight = T.compute_pos_weight(dataset)

    print(
        f"[검증 통과] 에피소드 {dataset.num_episodes}편 / 프레임 {dataset.num_frames} / "
        f"청크 {chunk_size} / pos_weight {pos_weight:.1f}"
    )
    return {
        "episodes": dataset.num_episodes,
        "frames": dataset.num_frames,
        "pos_weight": round(pos_weight, 2),
    }


@app.function(
    gpu=GPU,
    cpu=CPU_CORES,
    memory=MEMORY_MB,
    volumes=VOLUMES,
    timeout=MAX_TIMEOUT_SECONDS,
    # 자동 재시도 금지 — 재개가 불가능하므로(§7.4) 재시도는 "처음부터 다시"를 조용히 반복한다
    retries=0,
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
    run_name: str = "t1",
    repo_id: str = DEFAULT_REPO_ID,
    profile: str = "(로컬에서 전달되지 않음)",
):
    """파인튜닝을 수행한다. 인자는 `train_xvla`의 CLI 파서를 그대로 통과한다.

    `--steps 100` 프로브로 쓰면 마지막에 스텝 시간과 30k step 환산 소요가 출력된다 —
    GPU 등급을 고르거나 24시간 상한 대비 여유를 보는 근거다(§7.8).
    """
    import subprocess
    import time

    import train_xvla as T

    # 프로필은 **로컬에서 문자열로 받아** 찍는다. 컨테이너는 모듈을 다시 import하므로
    # 여기서 GPU/CPU_CORES를 읽으면 로컬 환경변수가 아니라 컨테이너의 기본값이 나온다
    # (2026-07-29 프로브에서 RTX 실행인데 로그에 L40S로 찍혀 발견).
    print(f"[modal] 프로필: {profile}", flush=True)
    print(subprocess.run(["nvidia-smi", "--query-gpu=name,memory.total",
                          "--format=csv,noheader"], capture_output=True, text=True).stdout.strip())
    started = time.perf_counter()

    argv = [
        "--dataset-root", DATASET_PATH,
        "--repo-id", repo_id,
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
        """체크포인트가 디스크에 떨어질 때마다 Volume에 커밋한다.

        커밋 전까지 쓰기는 컨테이너 로컬에만 있다. 커밋을 미루면 24시간 실행이 끝에서
        죽었을 때 중간 체크포인트까지 통째로 날아간다.
        """
        checkpoint_volume.commit()
        print(f"[modal] Volume 커밋 완료 (step {step}): {path}", flush=True)

    T.train(T.parse_args(argv), on_checkpoint=commit_checkpoint)
    hf_cache_volume.commit()  # 베이스 체크포인트 캐시를 다음 실행에서 재사용

    # 벽시계에는 모델 로드(첫 실행은 베이스 2GB 다운로드)·데이터셋 준비·마지막 체크포인트 저장이
    # 섞여 있다. 짧은 프로브에서는 이 고정 오버헤드가 지배적이라 **여기서 30k를 환산하면 과대 추정**이다.
    # 처리량 판단은 학습 로그의 it/s(누적 평균)에서 워밍업을 제거해 쓴다:
    #     정상 it/s = (b − a) / (b/it_b − a/it_a)     a, b = 두 로그 지점의 step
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
    run_name: str = "t1",
):
    train.remote(
        steps=steps,
        batch_size=batch_size,
        save_every=save_every,
        hint_keep_prob=hint_keep_prob,
        run_name=run_name,
        # 로컬에서 해석된 프로필을 데이터로 넘긴다 — 컨테이너 쪽 재해석과 어긋나지 않게
        profile=f"GPU {GPU} / CPU {CPU_CORES}코어 / RAM {MEMORY_MB}MiB",
    )
