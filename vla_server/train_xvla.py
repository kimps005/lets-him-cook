"""Unity 텔레옵 X-VLA 파인튜닝 학습기 (골격) — vla_spec §7.4 재학습 규약 구현.

lerobot 0.4.4의 X-VLA 학습 스택을 그대로 쓰되, 스톡 파이프라인이 제공하지 않는
프로젝트 스펙 네 가지를 삽입한다.

  ① §2.1  행동 손실 분리 — a0~a3 MSE + a4(interact) BCE(pos_weight)
           스톡 `AutoActionSpace`는 전 채널 MSE 단일이라 양성 2.12%인 interact가 묻힌다.
           `unity_action_space` 모듈의 커스텀 액션 스페이스를 등록해 해결한다(추론과 공유).
  ② §1.2.1 STATE 정규화를 MEAN_STD로 전환(차단 항목 #11 A안).
           s2(yaw rate) std가 s3의 145배라 미정규화 투입 시 순전파를 압도한다.
           ACTION은 IDENTITY로 둔다 — a0~a3은 레코더가 이미 [-1,1]로 클램프하고,
           a4는 0/1이어야 BCE 타깃이 성립하기 때문이다(MEAN_STD면 0/1이 -0.147/6.8이 된다).
  ③ §4    hint dropout 30/70 — 정답 힌트는 디스크에 항상 있고(변환기), 매 샘플 확률적으로
           `unavailable`로 치환한다. 에폭마다 다른 샘플이 드롭돼야 정규화 효과가 나오므로
           디스크에 두 벌을 만들지 않고 로더 단계에서 수행한다.
  ④ §7.4  이어 학습 금지 — 매 트랜치를 `lerobot/xvla-base`에서 전체 데이터로 다시 학습한다.
           §7.5  체크포인트 저장 시 전처리기를 반드시 동반 저장한다(정규화 통계 동행).

실행 예:
    python train_xvla.py --dataset-root <변환출력> --repo-id unity/serve_teleop_t1 \
        --output-dir runs/t1 --steps 30000 --batch-size 16 --amp bf16

주의 — 추론 경로와의 결합 지점:
    학습된 체크포인트의 `action_mode`가 "unity_serve5"로 저장되므로, 그 체크포인트를 로드하는
    쪽은 반드시 `unity_action_space.register_unity_action_space()`를 먼저 호출해야 한다.
    `serve_xvla.load_policy`에 이미 들어가 있다. 등록 없이 로드하면 `build_action_space`가
    KeyError로 죽는다(조용히 깨지지는 않는다).
"""

from __future__ import annotations

import argparse
import json
import os
import random
import time
import warnings
from pathlib import Path

import numpy as np
import torch

# 변환기와 계약 상수를 공유한다 — 채널 순서·이미지 키·제어 주파수가 어긋나면
# 학습·변환·추론 셋 중 하나만 바꿔도 조용히 깨진다(§7.3 불변 조건).
from convert_to_lerobot import (
    ACTION_CHANNELS,
    CONTROL_HZ,
    HINT_VOCABULARY,
    IMAGE_KEY,
    STATE_CHANNELS,
)

# 액션 스페이스는 추론 서버와 공유한다 — 학습만의 산출물이 아니라 양쪽이 지켜야 하는 계약이다.
from unity_action_space import (  # noqa: E402
    ACTION_MODE_NAME,
    DEFAULT_POS_WEIGHT,
    INTERACT_IDX,
    REAL_ACTION_DIM,
    register_unity_action_space,
    set_pos_weight,
)

# ──────────────────────────────────────────────
# 계약 상수
# ──────────────────────────────────────────────

BASE_CHECKPOINT = "lerobot/xvla-base"  # §7.4 — 매 트랜치의 유일한 출발점

# 액션 스페이스 계약이 변환기와 어긋나지 않는지 import 시점에 확인한다 —
# 채널 순서가 밀리면 pitch와 interact가 어긋나 해석된다(§2.1).
assert INTERACT_IDX == ACTION_CHANNELS.index("interact"), "interact 채널 인덱스 불일치"
assert REAL_ACTION_DIM == len(ACTION_CHANNELS), "행동 차원 불일치"

# §4 힌트 문자열 규약. Qwen 연결 시(§3) 추론 경로가 만드는 문자열과 **같아야** 한다.
HINT_TEMPLATE = "{task} VISUAL_HINT={hint}"
HINT_UNAVAILABLE = "unavailable"
DEFAULT_HINT_KEEP_PROB = 0.30  # 정답 힌트 30% / unavailable 70% (§4)

# 베이스 체크포인트의 저장된 전처리기 실측값. config.json의 tokenizer_max_length(1024)와 다르며,
# 실제 파이프라인이 쓰는 것은 이쪽이다(1024로 토큰화하면 max_len_seq=512를 넘겨 죽는다).
TOKENIZER_MAX_LENGTH = 50
TRAINING_STATE_FILENAME = "training_state_latest.pt"
TRAINING_STATE_META_FILENAME = "training_state_latest.json"


# ──────────────────────────────────────────────
# ① 행동 손실 (§2.1) — 액션 스페이스 정의는 unity_action_space 모듈에 있다
# ──────────────────────────────────────────────

def format_elapsed(seconds: float) -> str:
    """경과 시간을 h:mm:ss로. 장시간 실행에서 초 단위 숫자는 읽기 어렵다."""
    total = int(seconds)
    return f"{total // 3600}:{total % 3600 // 60:02d}:{total % 60:02d}"


def compute_pos_weight(dataset) -> float:
    """§2.1 재계산 규약 — 음성/양성 비율. 트랜치 구성이 바뀌면 값이 바뀐다."""
    actions = dataset.hf_dataset.with_format("numpy")["action"]
    positives = int((np.asarray(actions)[:, INTERACT_IDX] > 0.5).sum())
    total = len(actions)
    if positives == 0:
        raise ValueError("interact 양성 프레임이 0이다 — 데이터셋 또는 채널 순서를 확인하라(§2.1)")
    return (total - positives) / positives


# ──────────────────────────────────────────────
# ③ 힌트 dropout (§4)
# ──────────────────────────────────────────────

def compose_task_strings(tasks, hint_ids, keep_prob: float, rng: random.Random) -> list[str]:
    """지시문에 힌트 어휘를 합성한다. `keep_prob` 확률로 정답 힌트, 나머지는 unavailable.

    §4 어휘를 문자열 그대로 쓴다 — 밸리데이터·Qwen 출력과 단일 출처를 유지하기 위함이다.
    """
    composed = []
    for task, hint_id in zip(tasks, hint_ids, strict=True):
        idx = int(hint_id)
        hint = HINT_VOCABULARY[idx] if 0 <= idx < len(HINT_VOCABULARY) else HINT_UNAVAILABLE
        if rng.random() >= keep_prob:
            hint = HINT_UNAVAILABLE
        composed.append(HINT_TEMPLATE.format(task=task, hint=hint))
    return composed


# ──────────────────────────────────────────────
# ② 정책 config (§1.2.1)
# ──────────────────────────────────────────────

def load_base_config(base_checkpoint: str):
    """베이스 체크포인트의 정책 config를 읽는다.

    `XVLAConfig.from_pretrained`를 직접 부르면 config.json의 `type` 필드 때문에 죽는다 —
    선택지 레지스트리를 아는 `PreTrainedConfig.from_pretrained`를 써야 한다.
    `configuration_xvla` import는 그 레지스트리에 'xvla'를 등록하는 부수효과가 목적이다.
    """
    from lerobot.configs.policies import PreTrainedConfig
    from lerobot.policies.xvla.configuration_xvla import XVLAConfig  # noqa: F401 (등록 부수효과)

    return PreTrainedConfig.from_pretrained(base_checkpoint)


def build_policy_config(base_checkpoint: str, device: str, pos_weight: float):
    """베이스 체크포인트 config를 읽어 우리 스펙만 덮어쓴다.

    chunk_size(30)·max_state_dim(20)·max_action_dim(20)은 **건드리지 않는다** — 체크포인트에
    종속된 값이며, 바꾸면 사전학습 가중치 형상과 어긋나거나 Unity 청크 계약(§2.2)이 깨진다.
    베이스의 `action_mode`는 `ee6d`이지만 실행 차원(20)이 같으므로 교체해도 형상은 그대로다.
    """
    from lerobot.configs.types import FeatureType, NormalizationMode, PolicyFeature

    cfg = load_base_config(base_checkpoint)
    cfg.pretrained_path = base_checkpoint  # make_policy가 이 값을 보고 가중치를 읽는다
    cfg.device = device

    cfg.action_mode = ACTION_MODE_NAME  # ① 커스텀 손실
    cfg.normalization_mapping = {  # ② #11 A안
        "VISUAL": NormalizationMode.IDENTITY,
        "STATE": NormalizationMode.MEAN_STD,
        "ACTION": NormalizationMode.IDENTITY,
    }

    # 상태 피처를 5차원으로 정정한다. 베이스는 8로 선언돼 있고 make_policy는 pretrained config의
    # input_features를 덮어쓰지 않으므로(`if not cfg.input_features:`) 그대로 남는다.
    # STATE를 MEAN_STD로 돌리는 순간 이 선언이 문제가 된다 — 정규화 통계는 5차원인데
    # 추론 클라이언트(serve_xvla)는 이 선언을 읽고 8차원을 보내므로 눈금이 어긋난다.
    # 5로 맞추면 학습·추론이 같은 차원을 쓰고, 모델 내부 패딩(→ max_state_dim)은 그대로 동작한다.
    cfg.input_features["observation.state"] = PolicyFeature(
        type=FeatureType.STATE, shape=(len(STATE_CHANNELS),)
    )

    # 베이스는 config(1024)와 저장된 전처리기(50)의 토큰 길이가 서로 다르다. 실제로 쓰이는 값은
    # 50이며, 1024로 토큰화하면 시퀀스가 1204가 되어 max_len_seq=512를 넘겨 죽는다.
    # 우리 체크포인트에 그 모순을 물려주지 않도록 config 쪽을 실제값으로 맞춘다.
    cfg.tokenizer_max_length = TOKENIZER_MAX_LENGTH

    set_pos_weight(pos_weight)
    return cfg


def build_processor_features(dataset) -> dict:
    """정규화기에 넘길 피처 선언 — 데이터셋에 실제로 있는 키만 담는다.

    베이스 전처리기는 `image2`·`empty_camera_0`까지 선언하지만 우리는 주 시점 하나만
    공급하므로(§1.1.6), 통계가 없는 키를 남겨두면 정규화기가 없는 통계를 찾게 된다.
    """
    from lerobot.configs.types import FeatureType, PolicyFeature

    height, width, channels = tuple(dataset.meta.features[IMAGE_KEY]["shape"])
    return {
        IMAGE_KEY: PolicyFeature(type=FeatureType.VISUAL, shape=(channels, height, width)),
        "observation.state": PolicyFeature(type=FeatureType.STATE, shape=(len(STATE_CHANNELS),)),
        "action": PolicyFeature(type=FeatureType.ACTION, shape=(REAL_ACTION_DIM,)),
    }


# ──────────────────────────────────────────────
# 데이터셋 계약 검증
# ──────────────────────────────────────────────

def assert_dataset_contract(dataset) -> None:
    """변환기 출력이 학습 계약과 맞는지 착수 전에 확인한다(§7.3).

    조용히 어긋나면 학습이 끝난 뒤에야 드러나므로, 값싼 검사를 앞에 둔다.
    """
    meta = dataset.meta
    if meta.fps != CONTROL_HZ:
        raise ValueError(f"fps 불일치: {meta.fps} (기대 {CONTROL_HZ}, §2.2)")
    if IMAGE_KEY not in meta.features:
        raise ValueError(f"주 시점 키 없음: {IMAGE_KEY} (§1.1.6)")

    state_shape = tuple(meta.features["observation.state"]["shape"])
    action_shape = tuple(meta.features["action"]["shape"])
    if state_shape != (len(STATE_CHANNELS),):
        raise ValueError(f"상태 차원 불일치: {state_shape} (기대 {(len(STATE_CHANNELS),)}, §1.2)")
    if action_shape != (REAL_ACTION_DIM,):
        raise ValueError(f"행동 차원 불일치: {action_shape} (기대 {(REAL_ACTION_DIM,)}, §2.1)")
    if "visual_hint" not in meta.features:
        raise ValueError("visual_hint 열이 없다 — 힌트 dropout(§4)을 수행할 수 없다")


# ──────────────────────────────────────────────
# 체크포인트 저장·재개 (§7.5)
# ──────────────────────────────────────────────

def checkpoint_step(checkpoint_dir: Path) -> int:
    """검증된 ``step_XXXXXX`` 디렉터리에서 전역 step을 읽는다."""
    name = checkpoint_dir.name
    if not name.startswith("step_") or not name[5:].isdigit():
        raise ValueError(f"체크포인트 디렉터리 이름이 잘못됐다: {checkpoint_dir}")
    step = int(name[5:])

    meta_path = checkpoint_dir / "train_meta.json"
    if not meta_path.is_file() or not (checkpoint_dir / "model.safetensors").is_file():
        raise ValueError(f"불완전한 체크포인트다: {checkpoint_dir}")
    meta_step = int(json.loads(meta_path.read_text(encoding="utf-8"))["step"])
    if meta_step != step:
        raise ValueError(
            f"체크포인트 step 불일치: directory={step}, train_meta={meta_step}"
        )
    return step


def find_latest_checkpoint(output_dir: Path, max_step: int | None = None) -> Path | None:
    """완전히 저장된 checkpoint 중 목표 step을 넘지 않는 최신 항목을 찾는다."""
    if not output_dir.is_dir():
        return None

    candidates: list[tuple[int, Path]] = []
    for path in output_dir.glob("step_*"):
        if not path.is_dir():
            continue
        try:
            step = checkpoint_step(path)
        except (KeyError, TypeError, ValueError, json.JSONDecodeError):
            continue
        if max_step is None or step <= max_step:
            candidates.append((step, path))
    return max(candidates, default=(0, None), key=lambda item: item[0])[1]


def resolve_resume_checkpoint(args, output_dir: Path) -> Path | None:
    if args.resume_from is not None:
        checkpoint = Path(args.resume_from)
        checkpoint_step(checkpoint)
        return checkpoint
    if args.auto_resume:
        return find_latest_checkpoint(output_dir, max_step=args.steps)
    return None


def save_training_state(
    output_dir: Path,
    step: int,
    optimizer,
    scheduler,
    rng: random.Random,
) -> None:
    """재개에 필요한 큰 optimizer 상태는 checkpoint마다 복제하지 않고 최신본 하나만 둔다.

    임시 파일을 먼저 쓴 뒤 교체하므로 Modal Volume commit 도중 선점돼도 직전 커밋이 남는다.
    """
    state = {
        "step": step,
        "optimizer": optimizer.state_dict(),
        "scheduler": scheduler.state_dict() if scheduler is not None else None,
        "torch_rng_state": torch.get_rng_state(),
        "cuda_rng_state_all": torch.cuda.get_rng_state_all() if torch.cuda.is_available() else None,
        "numpy_rng_state": np.random.get_state(),
        "python_rng_state": rng.getstate(),
    }
    state_path = output_dir / TRAINING_STATE_FILENAME
    state_tmp = output_dir / f".{TRAINING_STATE_FILENAME}.tmp"
    torch.save(state, state_tmp)
    os.replace(state_tmp, state_path)

    meta_path = output_dir / TRAINING_STATE_META_FILENAME
    meta_tmp = output_dir / f".{TRAINING_STATE_META_FILENAME}.tmp"
    meta_tmp.write_text(json.dumps({"step": step}, indent=2), encoding="utf-8")
    os.replace(meta_tmp, meta_path)


def restore_training_state(
    output_dir: Path,
    expected_step: int,
    optimizer,
    scheduler,
    rng: random.Random,
) -> bool:
    """최신 전체 학습 상태가 모델 checkpoint와 같은 step일 때만 복원한다."""
    state_path = output_dir / TRAINING_STATE_FILENAME
    meta_path = output_dir / TRAINING_STATE_META_FILENAME
    if not state_path.is_file() or not meta_path.is_file():
        return False
    try:
        saved_step = int(json.loads(meta_path.read_text(encoding="utf-8"))["step"])
    except (KeyError, TypeError, ValueError, json.JSONDecodeError):
        return False
    if saved_step != expected_step:
        return False

    state = torch.load(state_path, map_location="cpu", weights_only=False)
    if int(state.get("step", -1)) != expected_step:
        return False
    optimizer.load_state_dict(state["optimizer"])
    if scheduler is not None and state.get("scheduler") is not None:
        scheduler.load_state_dict(state["scheduler"])
    torch.set_rng_state(state["torch_rng_state"])
    if torch.cuda.is_available() and state.get("cuda_rng_state_all") is not None:
        torch.cuda.set_rng_state_all(state["cuda_rng_state_all"])
    if state.get("numpy_rng_state") is not None:
        np.random.set_state(state["numpy_rng_state"])
    if state.get("python_rng_state") is not None:
        rng.setstate(state["python_rng_state"])
    return True


def fast_forward_scheduler(scheduler, step: int) -> None:
    """구형 모델-only checkpoint를 재개할 때 LR만 기존 전역 step에 맞춘다."""
    if scheduler is None or step <= 0:
        return
    with warnings.catch_warnings():
        warnings.simplefilter("ignore")
        scheduler.step(step)


def save_checkpoint(
    output_dir: Path,
    step: int,
    policy,
    preprocessor,
    postprocessor,
    run_meta: dict,
    optimizer=None,
    scheduler=None,
    rng: random.Random | None = None,
) -> Path:
    """정책과 전·후처리기를 **함께** 저장한다.

    가중치만 올리면 `serve_xvla.load_policy`가 같은 경로에서 읽는 정규화 통계가 딸려오지
    않아, 서버는 정상 기동하는데 모델만 다른 눈금으로 보게 된다(§7.5).
    """
    ckpt_dir = output_dir / f"step_{step:06d}"
    ckpt_dir.mkdir(parents=True, exist_ok=True)

    policy.save_pretrained(ckpt_dir)
    preprocessor.save_pretrained(ckpt_dir)
    postprocessor.save_pretrained(ckpt_dir)
    (ckpt_dir / "train_meta.json").write_text(
        json.dumps({**run_meta, "step": step}, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    if optimizer is not None and rng is not None:
        save_training_state(output_dir, step, optimizer, scheduler, rng)
    return ckpt_dir


# ──────────────────────────────────────────────
# 학습 루프
# ──────────────────────────────────────────────

def train(
    args,
    on_checkpoint=None,
    dataset_validator=None,
    batch_transform=None,
) -> None:
    """`on_checkpoint(path, step)`은 체크포인트가 저장될 때마다 호출된다.

    Modal 실행에서 Volume을 커밋하는 용도다 — 커밋하지 않으면 컨테이너가 중간에 죽었을 때
    그때까지의 체크포인트가 함께 사라진다(§7.4상 재개가 불가능하므로 손실이 곧 전량 재실행이다).
    """
    from lerobot.datasets.lerobot_dataset import LeRobotDataset
    from lerobot.policies.factory import make_policy, make_pre_post_processors

    torch.manual_seed(args.seed)
    np.random.seed(args.seed)
    rng = random.Random(args.seed)

    register_unity_action_space()

    # 1) 데이터셋 — 행동 청크는 delta_timestamps로 요청한다.
    #    chunk_size는 체크포인트 값을 그대로 쓰므로 config를 먼저 읽어야 한다.
    chunk_size = int(load_base_config(args.base).chunk_size)
    delta_timestamps = {"action": [i / CONTROL_HZ for i in range(chunk_size)]}

    dataset = LeRobotDataset(
        args.repo_id,
        root=args.dataset_root,
        delta_timestamps=delta_timestamps,
    )
    validator = dataset_validator or assert_dataset_contract
    validator(dataset)

    pos_weight = args.pos_weight if args.pos_weight is not None else compute_pos_weight(dataset)
    print(
        f"[train] 에피소드 {dataset.num_episodes}편 / 프레임 {dataset.num_frames} / "
        f"청크 {chunk_size} / pos_weight {pos_weight:.1f}"
    )

    output_dir = Path(args.output_dir)
    resume_checkpoint = resolve_resume_checkpoint(args, output_dir)
    start_step = checkpoint_step(resume_checkpoint) if resume_checkpoint is not None else 0
    if start_step > args.steps:
        raise ValueError(f"재개 step {start_step}이 목표 step {args.steps}보다 크다")
    if resume_checkpoint is not None:
        print(
            f"[train] RESUME checkpoint={resume_checkpoint} / "
            f"start_step={start_step} / target_step={args.steps}",
            flush=True,
        )

    # 2) 정책 + 전후처리기.
    #    전처리기는 **베이스에 저장된 파이프라인을 로드**하고 정규화기만 우리 것으로 덮어쓴다.
    #    config만 보고 새로 조립하면 안 된다 — 베이스는 config(1024)와 저장된 토크나이저(50)의
    #    길이가 달라서, 새로 조립하면 시퀀스가 max_len_seq를 넘겨 죽는다.
    #    정규화기는 반드시 갈아끼운다 — 베이스 통계를 물려받으면 ②의 MEAN_STD가 남의 눈금이 된다.
    cfg = build_policy_config(args.base, args.device, pos_weight)
    processor_pretrained_path = args.base
    if resume_checkpoint is not None:
        cfg.pretrained_path = str(resume_checkpoint)
        processor_pretrained_path = str(resume_checkpoint)
    policy = make_policy(cfg, ds_meta=dataset.meta)

    processor_features = build_processor_features(dataset)
    preprocessor, postprocessor = make_pre_post_processors(
        policy_cfg=policy.config,
        pretrained_path=processor_pretrained_path,
        preprocessor_overrides={
            "device_processor": {"device": args.device},
            "normalizer_processor": {
                "stats": dataset.meta.stats,
                "features": processor_features,
                "norm_map": policy.config.normalization_mapping,
            },
        },
        postprocessor_overrides={
            "unnormalizer_processor": {
                "stats": dataset.meta.stats,
                "features": {"action": processor_features["action"]},
                "norm_map": policy.config.normalization_mapping,
            },
        },
    )

    optimizer = cfg.get_optimizer_preset().build(dict(policy.named_parameters()))
    scheduler_preset = cfg.get_scheduler_preset()
    scheduler = scheduler_preset.build(optimizer, args.steps) if scheduler_preset else None

    restored_full_state = False
    if resume_checkpoint is not None:
        restored_full_state = restore_training_state(
            output_dir, start_step, optimizer, scheduler, rng
        )
        if restored_full_state:
            print(
                f"[train] optimizer/scheduler/RNG 상태를 {start_step} step에서 복원했습니다.",
                flush=True,
            )
        else:
            # 2026-08-05 이전 checkpoint에는 optimizer 상태가 없다. 모델은 그대로 이어 쓰되
            # warmup을 다시 시작하지 않도록 scheduler를 전역 step에 맞춘다.
            fast_forward_scheduler(scheduler, start_step)
            print(
                f"[train] 구형 checkpoint: 모델은 {start_step} step부터 이어 쓰고 "
                "optimizer는 새로 시작하며 LR scheduler만 해당 step으로 맞췄습니다.",
                flush=True,
            )

    dataloader = torch.utils.data.DataLoader(
        dataset,
        batch_size=args.batch_size,
        shuffle=True,
        num_workers=args.num_workers,
        pin_memory=args.device.startswith("cuda"),
        drop_last=True,
        prefetch_factor=2 if args.num_workers > 0 else None,
    )

    run_meta = {
        "base_checkpoint": args.base,
        "dataset_repo_id": args.repo_id,
        "num_episodes": dataset.num_episodes,
        "num_frames": dataset.num_frames,
        "chunk_size": chunk_size,
        "pos_weight": pos_weight,
        "hint_keep_prob": args.hint_keep_prob,
        "visual_hint_token_omitted": args.omit_visual_hint_token,
        "normalization_mapping": {k: str(v) for k, v in cfg.normalization_mapping.items()},
        "action_mode": ACTION_MODE_NAME,
        "seed": args.seed,
        "resumed_from": str(resume_checkpoint) if resume_checkpoint is not None else None,
        "full_training_state_restored": restored_full_state,
    }

    autocast_dtype = {"off": None, "bf16": torch.bfloat16}[args.amp]
    policy.train()

    # 진행 표 — 구간 평균으로 찍는다. 마지막 배치 하나의 값은 배치마다 크게 튀어서
    # 추세를 읽을 수 없다. 처리량도 누적이 아니라 **구간** 기준이라 초반 워밍업이 섞이지 않는다.
    output_dir.mkdir(parents=True, exist_ok=True)
    metrics_path = output_dir / "metrics.csv"
    if not metrics_path.exists():
        metrics_path.write_text(
            "step,loss,continuous_loss,interact_loss,grad_norm,lr,it_s,elapsed_s\n", encoding="utf-8"
        )
    print(
        f"\n{'step':>7} | {'loss':>7} | {'cont':>7} | {'inter':>7} | "
        f"{'grad':>6} | {'lr':>9} | {'it/s':>5} | 경과",
        flush=True,
    )
    print("-" * 72, flush=True)

    accum = {"loss": 0.0, "continuous_loss": 0.0, "interact_loss": 0.0, "grad_norm": 0.0, "n": 0}

    step = start_step
    started = time.perf_counter()
    window_started = started
    while step < args.steps:
        for batch in dataloader:
            if step >= args.steps:
                break

            # 프로젝트별 레거시 라벨 보정은 원본/변환 데이터셋을 수정하지 않고,
            # 전처리 직전의 학습 배치에만 적용한다.
            if batch_transform is not None:
                batch = batch_transform(batch)

            # 일반 모델만 방향 힌트를 합성한다. FSM 데이터셋의 task에는 이미
            # TASK_STAGE/VLM_RESULT가 완성되어 있으므로 한 글자도 덧붙이지 않는다.
            if not args.omit_visual_hint_token:
                batch["task"] = compose_task_strings(
                    batch["task"],
                    batch["visual_hint"].flatten().tolist(),
                    args.hint_keep_prob,
                    rng,
                )
            batch = preprocessor(batch)

            if autocast_dtype is not None:
                with torch.autocast(device_type="cuda", dtype=autocast_dtype):
                    loss, output = policy.forward(batch)
            else:
                loss, output = policy.forward(batch)

            loss.backward()
            grad_norm = torch.nn.utils.clip_grad_norm_(policy.parameters(), cfg.optimizer_grad_clip_norm)
            optimizer.step()
            optimizer.zero_grad(set_to_none=True)
            if scheduler is not None:
                scheduler.step()

            step += 1

            # 구간 누적 — 로그 주기마다 평균 내고 비운다.
            accum["loss"] += float(loss.item())
            accum["continuous_loss"] += float(output.get("continuous_loss", float("nan")))
            accum["interact_loss"] += float(output.get("interact_loss", float("nan")))
            accum["grad_norm"] += float(grad_norm)
            accum["n"] += 1

            if step % args.log_every == 0:
                now = time.perf_counter()
                elapsed, window = now - started, now - window_started
                n = max(accum["n"], 1)
                row = {
                    "loss": accum["loss"] / n,
                    "continuous_loss": accum["continuous_loss"] / n,
                    "interact_loss": accum["interact_loss"] / n,
                    "grad_norm": accum["grad_norm"] / n,
                    "lr": optimizer.param_groups[0]["lr"],
                    "it_s": n / window if window > 0 else float("nan"),
                }
                print(
                    f"{step:>7} | {row['loss']:>7.4f} | {row['continuous_loss']:>7.4f} | "
                    f"{row['interact_loss']:>7.4f} | {row['grad_norm']:>6.2f} | "
                    f"{row['lr']:>9.2e} | {row['it_s']:>5.2f} | {format_elapsed(elapsed)}",
                    flush=True,
                )
                with metrics_path.open("a", encoding="utf-8") as fp:
                    fp.write(
                        f"{step},{row['loss']:.6f},{row['continuous_loss']:.6f},"
                        f"{row['interact_loss']:.6f},{row['grad_norm']:.4f},"
                        f"{row['lr']:.6e},{row['it_s']:.4f},{elapsed:.1f}\n"
                    )
                accum = {k: 0.0 for k in accum}
                window_started = now
            if step % args.save_every == 0:
                path = save_checkpoint(
                    output_dir,
                    step,
                    policy,
                    preprocessor,
                    postprocessor,
                    run_meta,
                    optimizer=optimizer,
                    scheduler=scheduler,
                    rng=rng,
                )
                print(f"[train] 체크포인트 저장: {path}", flush=True)
                if on_checkpoint is not None:
                    on_checkpoint(path, step)

    path = save_checkpoint(
        output_dir,
        step,
        policy,
        preprocessor,
        postprocessor,
        run_meta,
        optimizer=optimizer,
        scheduler=scheduler,
        rng=rng,
    )
    total = time.perf_counter() - started
    trained_steps = step - start_step
    print(
        f"\n[train] 학습 종료 — {step} step / {format_elapsed(total)} / "
        f"이번 실행 평균 {trained_steps / total:.2f} it/s\n"
        f"[train] 최종 체크포인트: {path}\n"
        f"[train] 지표 이력: {metrics_path}",
        flush=True,
    )
    if on_checkpoint is not None:
        on_checkpoint(path, step)


# ──────────────────────────────────────────────
# 진입점
# ──────────────────────────────────────────────

def build_parser() -> argparse.ArgumentParser:
    """CLI 정의. Modal 실행(`modal_train.py`)도 같은 파서를 통과시켜 기본값·가드를 공유한다."""
    parser = argparse.ArgumentParser(description="Unity 텔레옵 X-VLA 파인튜닝 (vla_spec §7.4)")
    parser.add_argument("--dataset-root", type=Path, required=True, help="convert_to_lerobot 출력 경로")
    parser.add_argument("--repo-id", required=True, help="변환 시 사용한 repo_id")
    parser.add_argument("--output-dir", required=True, help="체크포인트 저장 경로")
    parser.add_argument("--base", default=BASE_CHECKPOINT, help="출발 체크포인트 (§7.4: 항상 xvla-base)")
    parser.add_argument("--allow-non-base", action="store_true", help="§7.4 이어 학습 금지 가드 해제")
    parser.add_argument("--steps", type=int, default=30_000)
    parser.add_argument("--batch-size", type=int, default=16)
    parser.add_argument("--num-workers", type=int, default=4)
    parser.add_argument("--device", default="cuda")
    parser.add_argument("--amp", choices=["off", "bf16"], default="bf16")
    parser.add_argument("--seed", type=int, default=1000)
    parser.add_argument("--log-every", type=int, default=100)
    parser.add_argument("--save-every", type=int, default=5_000)
    parser.add_argument(
        "--resume-from",
        type=Path,
        default=None,
        help="지정한 step_XXXXXX checkpoint에서 모델과 가능한 학습 상태를 재개한다",
    )
    parser.add_argument(
        "--auto-resume",
        action="store_true",
        help="output-dir의 최신 완전한 checkpoint를 자동 선택한다",
    )
    parser.add_argument(
        "--hint-keep-prob", type=float, default=DEFAULT_HINT_KEEP_PROB,
        help="§4 정답 힌트 유지 비율 (나머지는 unavailable)",
    )
    parser.add_argument(
        "--pos-weight", type=float, default=None,
        help="§2.1 BCE pos_weight. 생략하면 데이터셋에서 재계산한다",
    )
    parser.add_argument(
        "--omit-visual-hint-token",
        action="store_true",
        help="task 문자열을 그대로 사용한다(FSM 전용 진입점이 자동 설정)",
    )
    # TODO(§7.7 미결): 녹화는 무손실 RGB24, 추론은 JPEG b64라 압축 아티팩트 유무가 다르다.
    #   학습 로더에서 JPEG 왕복을 넣어 정합시켜야 하나 품질 계수가 미확정이다.
    #   결정되면 배치 이미지에 왕복을 적용하는 단계를 preprocessor 호출 앞에 추가한다.
    parser.add_argument("--jpeg-quality", type=int, default=None, help="(미구현 — §7.7 결정 대기)")
    return parser


def parse_args(argv=None):
    """인자를 파싱하고 규약 가드를 적용한다. 로컬 CLI와 Modal이 공유하는 단일 관문이다."""
    args = build_parser().parse_args(argv)

    # §7.4 가드 — 이전 트랜치 체크포인트를 초기값으로 삼으면 도달률 곡선의 해석이 깨진다
    # (향상이 데이터 증가 때문인지 학습 횟수 때문인지 분리되지 않는다).
    if args.base != BASE_CHECKPOINT and not args.allow_non_base:
        raise SystemExit(
            f"§7.4 이어 학습 금지: 출발 체크포인트는 {BASE_CHECKPOINT}여야 한다. "
            "의도한 실험이면 --allow-non-base를 붙여라."
        )
    if args.jpeg_quality is not None:
        raise SystemExit("--jpeg-quality는 미구현이다 (§7.7 품질 계수 미결).")
    return args


def main(argv=None) -> None:
    train(parse_args(argv))


if __name__ == "__main__":
    main()
