"""Unity 텔레옵 SmolVLA(0.45B) 파인튜닝 학습기 — X-VLA 대조 실험용 (vla_spec §7.4 규약 준수).

`train_xvla.py`와 같은 데이터·같은 CLI로 SmolVLA를 학습해 모델 크기 비교 실험을 성립시킨다.
공유 가능한 로직(힌트 합성·계약 검증·체크포인트 저장)은 train_xvla에서 import하고,
SmolVLA 고유 부분만 여기서 구현한다.

X-VLA 스펙 4가지의 SmolVLA 번안:
  ① §2.1  행동 손실 분리 — SmolVLA는 flow matching(속도장 회귀)이라 로짓 BCE를 걸 수 없다.
           대신 interact 채널의 원소별 MSE에 pos_weight 가중을 건다: 타깃이 1인 프레임의
           interact 손실을 pos_weight배로 키워 "항상 0" 국소최적을 막는다(BCE pos_weight의
           MSE 번안). 손실은 실행 5채널만 집계한다 — 패딩 27채널을 평균에 섞으면
           interact 신호가 1/32로 희석된다.
  ② §1.2.1 STATE는 MEAN_STD(#11 A안). ACTION은 IDENTITY로 강제한다 — SmolVLA 기본값은
           ACTION도 MEAN_STD인데, a0~a3은 이미 [-1,1]이고 a4는 0/1이어야 추론 시 0.5
           임계값이 성립한다(§2.1). 정규화하면 임계값의 의미가 사라진다.
  ③ §4    hint dropout 30/70 — train_xvla와 동일한 로더 단계 치환(compose_task_strings 공유).
  ④ §7.4  이어 학습 금지 — 출발점은 항상 `lerobot/smolvla_base`. §7.5 전처리기 동반 저장 동일.

X-VLA와 의도적으로 다른 점:
  - chunk_size 50 (베이스 고정값, X-VLA는 30). 10Hz 기준 5초 예측이다. 체크포인트 종속값이라
    바꾸지 않는다 — 비교 실험의 변인은 "모델"이지 우리가 만든 하이퍼파라미터가 아니다.
  - freeze_vision_encoder=True, train_expert_only=True (베이스 권장 파인튜닝 레시피 유지).
  - upstream 버그 우회: 스톡 forward는 패딩 마스크를 `actions_id_pad` 키로 찾는데 데이터셋이
    만드는 키는 `action_is_pad`라 마스크가 조용히 무시된다. 우리 forward는 올바른 키를 쓴다.

추론 경로 주의:
    체크포인트의 interact 출력은 sigmoid가 아니라 **연속 회귀값**이다. 서빙 시 0.5 임계값으로
    이진화해야 한다(§2.1). X-VLA용 `serve_xvla.load_policy`와 액션 스페이스 등록도 다르므로
    서빙 연결 시 SmolVLA 로더를 별도로 작성해야 한다.

실행 예 (train_xvla와 동일한 인터페이스):
    python train_smolvla.py --dataset-root <변환출력> --repo-id TeamMechu/serve-teleop-dataset \
        --output-dir runs/smolvla_t2 --steps 30000 --batch-size 16 --amp bf16
"""

from __future__ import annotations

import argparse
import random
import time
from pathlib import Path

import numpy as np
import torch

# 변환기 계약 상수 — train_xvla와 같은 단일 출처를 쓴다(§7.3).
from convert_to_lerobot import CONTROL_HZ, IMAGE_KEY, STATE_CHANNELS

# 채널 계약은 X-VLA 액션 스페이스 모듈과 공유한다 — 값이 갈라지면 비교 실험이 무효가 된다.
from unity_action_space import INTERACT_IDX, REAL_ACTION_DIM

# 학습기 공통 로직 재사용(DRY) — 힌트 합성·계약 검증·pos_weight 계산·저장은 모델 무관이다.
from train_xvla import (
    DEFAULT_HINT_KEEP_PROB,
    assert_dataset_contract,
    compose_task_strings,
    compute_pos_weight,
    format_elapsed,
    save_checkpoint,
)

# ──────────────────────────────────────────────
# 계약 상수
# ──────────────────────────────────────────────

BASE_CHECKPOINT = "lerobot/smolvla_base"  # §7.4 — 매 트랜치의 유일한 출발점

# 체크포인트 메타에 기록하는 손실 방식 식별자. X-VLA의 action_mode 역할이지만
# SmolVLA에는 액션 레지스트리가 없으므로 문서용 라벨이다.
LOSS_MODE_NAME = "smolvla_unity5_pos_weighted"


# ──────────────────────────────────────────────
# ① 가중 손실 정책 (§2.1 번안)
# ──────────────────────────────────────────────

def build_policy_class():
    """SmolVLAPolicy 서브클래스를 지연 정의한다.

    모듈 최상단에서 lerobot을 import하면 CLI --help만 봐도 torch 전체가 로드되므로,
    train_xvla와 같은 지연 import 관례를 따른다.
    """
    from lerobot.policies.smolvla.modeling_smolvla import SmolVLAPolicy
    from lerobot.utils.constants import OBS_LANGUAGE_ATTENTION_MASK, OBS_LANGUAGE_TOKENS

    class UnitySmolVLAPolicy(SmolVLAPolicy):
        """실행 5채널만 집계하고 interact 채널에 pos_weight를 거는 SmolVLA.

        스톡 forward의 flow matching 손실 (B, chunk, 32)를 받아 집계만 바꾼다.
        모델 파라미터는 추가하지 않으므로 베이스 가중치가 strict=True로 그대로 로드된다.
        """

        # 학습기가 정책 생성 후 데이터셋 실측값으로 덮어쓴다.
        pos_weight: float = 1.0

        def forward(self, batch, noise=None, time=None, reduction: str = "mean"):
            # ── 스톡 forward의 전처리 경로를 그대로 따른다 ──
            images, img_masks = self.prepare_images(batch)
            state = self.prepare_state(batch)
            lang_tokens = batch[OBS_LANGUAGE_TOKENS]
            lang_masks = batch[OBS_LANGUAGE_ATTENTION_MASK]
            actions = self.prepare_action(batch)  # (B, chunk, 32) — ACTION IDENTITY라 원시 눈금

            # 원소별 flow matching MSE: (B, chunk, 32)
            losses = self.model.forward(
                images, img_masks, lang_tokens, lang_masks, state, actions, noise, time
            )

            # 에피소드 경계 밖 패딩 프레임 제외. 스톡은 존재하지 않는 `actions_id_pad` 키를
            # 찾아 마스크가 무시되는 버그가 있어, 데이터셋이 실제로 만드는 키를 쓴다.
            actions_is_pad = batch.get("action_is_pad")
            if actions_is_pad is not None:
                losses = losses * (~actions_is_pad).unsqueeze(-1)

            # ── 우리 집계(§2.1 번안): 실행 5채널만, interact는 양성 가중 ──
            real = losses[:, :, :REAL_ACTION_DIM]
            continuous_loss = real[:, :, :INTERACT_IDX].mean()

            # 타깃이 1인 프레임의 interact 손실을 pos_weight배로 — BCE pos_weight와 같은 의도.
            interact_target = actions[:, :, INTERACT_IDX]
            weights = 1.0 + (float(self.pos_weight) - 1.0) * interact_target
            interact_loss = (real[:, :, INTERACT_IDX] * weights).mean()

            loss = continuous_loss + interact_loss
            loss_dict = {
                "loss": loss.item(),
                "continuous_loss": continuous_loss.item(),
                "interact_loss": interact_loss.item(),
            }
            return loss, loss_dict

    return UnitySmolVLAPolicy


# ──────────────────────────────────────────────
# ② 정책 config (§1.2.1)
# ──────────────────────────────────────────────

def load_base_config(base_checkpoint: str):
    """베이스 config를 레지스트리 경유로 읽는다 — train_xvla.load_base_config와 같은 이유."""
    from lerobot.configs.policies import PreTrainedConfig
    from lerobot.policies.smolvla.configuration_smolvla import SmolVLAConfig  # noqa: F401 (등록 부수효과)

    return PreTrainedConfig.from_pretrained(base_checkpoint)


def build_policy_config(base_checkpoint: str, device: str, image_shape: tuple[int, int, int]):
    """베이스 config를 읽어 우리 스펙만 덮어쓴다.

    chunk_size(50)·max_state_dim(32)·max_action_dim(32)은 건드리지 않는다 — 체크포인트
    종속값이다. 피처 선언은 베이스(SO-100 임베디먼트)의 것을 전부 우리 것으로 교체한다.
    모델 내부 투영은 max_*_dim 기준이라 선언 교체가 가중치 형상에 영향을 주지 않는다.
    """
    from lerobot.configs.types import FeatureType, NormalizationMode, PolicyFeature

    cfg = load_base_config(base_checkpoint)
    cfg.device = device

    cfg.normalization_mapping = {  # ② — ACTION IDENTITY가 핵심(기본값은 MEAN_STD)
        "VISUAL": NormalizationMode.IDENTITY,
        "STATE": NormalizationMode.MEAN_STD,
        "ACTION": NormalizationMode.IDENTITY,
    }

    height, width, channels = image_shape
    cfg.input_features = {
        IMAGE_KEY: PolicyFeature(type=FeatureType.VISUAL, shape=(channels, height, width)),
        "observation.state": PolicyFeature(type=FeatureType.STATE, shape=(len(STATE_CHANNELS),)),
    }
    cfg.output_features = {
        "action": PolicyFeature(type=FeatureType.ACTION, shape=(REAL_ACTION_DIM,)),
    }
    cfg.empty_cameras = 0  # 주 시점 하나만 공급한다(§1.1.6)
    return cfg


# ──────────────────────────────────────────────
# 학습 루프 — train_xvla.train과 같은 골격
# ──────────────────────────────────────────────

def train(args, on_checkpoint=None) -> None:
    """`on_checkpoint(path, step)`은 체크포인트 저장 시마다 호출된다(Modal Volume 커밋용)."""
    from lerobot.datasets.lerobot_dataset import LeRobotDataset
    from lerobot.policies.smolvla.processor_smolvla import make_smolvla_pre_post_processors

    torch.manual_seed(args.seed)
    np.random.seed(args.seed)
    rng = random.Random(args.seed)

    # 1) 데이터셋 — 행동 청크는 베이스 chunk_size(50)를 그대로 요청한다.
    chunk_size = int(load_base_config(args.base).chunk_size)
    delta_timestamps = {"action": [i / CONTROL_HZ for i in range(chunk_size)]}

    dataset = LeRobotDataset(
        args.repo_id,
        root=args.dataset_root,
        delta_timestamps=delta_timestamps,
    )
    assert_dataset_contract(dataset)

    pos_weight = args.pos_weight if args.pos_weight is not None else compute_pos_weight(dataset)
    print(
        f"[train] SmolVLA 에피소드 {dataset.num_episodes}편 / 프레임 {dataset.num_frames} / "
        f"청크 {chunk_size} / pos_weight {pos_weight:.1f}"
    )

    # 2) 정책 + 전후처리기 — SmolVLA 전처리기는 config에서 새로 조립한다.
    #    (X-VLA와 달리 config와 저장 전처리기의 모순이 없어 로드-후-덮어쓰기가 불필요하다.)
    image_shape = tuple(dataset.meta.features[IMAGE_KEY]["shape"])
    cfg = build_policy_config(args.base, args.device, image_shape)

    policy_cls = build_policy_class()
    policy = policy_cls.from_pretrained(args.base, config=cfg)
    policy.pos_weight = pos_weight
    policy = policy.to(args.device)

    preprocessor, postprocessor = make_smolvla_pre_post_processors(cfg, dataset.meta.stats)

    # X-VLA 프리셋과 달리 SmolVLA의 AdamWConfig.build는 파라미터 **리스트**를 받는다 —
    # named_parameters 딕셔너리를 주면 키 문자열을 파라미터로 오인해 TypeError가 난다.
    optimizer = cfg.get_optimizer_preset().build(policy.get_optim_params())
    scheduler_preset = cfg.get_scheduler_preset()
    scheduler = scheduler_preset.build(optimizer, args.steps) if scheduler_preset else None

    dataloader = torch.utils.data.DataLoader(
        dataset,
        batch_size=args.batch_size,
        shuffle=True,
        num_workers=args.num_workers,
        pin_memory=args.device.startswith("cuda"),
        drop_last=True,
        prefetch_factor=2 if args.num_workers > 0 else None,
    )

    output_dir = Path(args.output_dir)
    run_meta = {
        "base_checkpoint": args.base,
        "dataset_repo_id": args.repo_id,
        "num_episodes": dataset.num_episodes,
        "num_frames": dataset.num_frames,
        "chunk_size": chunk_size,
        "pos_weight": pos_weight,
        "hint_keep_prob": args.hint_keep_prob,
        "normalization_mapping": {k: str(v) for k, v in cfg.normalization_mapping.items()},
        "loss_mode": LOSS_MODE_NAME,
        "seed": args.seed,
    }

    autocast_dtype = {"off": None, "bf16": torch.bfloat16}[args.amp]
    policy.train()

    # 진행 표 — 구간 평균(train_xvla와 동일한 형식·CSV 스키마라 두 실험을 그대로 겹쳐 볼 수 있다).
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

    step = 0
    started = time.perf_counter()
    window_started = started
    while step < args.steps:
        for batch in dataloader:
            if step >= args.steps:
                break

            # ③ 힌트 합성 — 토큰화 전에 task 문자열을 바꾼다(train_xvla와 동일).
            batch["task"] = compose_task_strings(
                batch["task"], batch["visual_hint"].flatten().tolist(), args.hint_keep_prob, rng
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
                path = save_checkpoint(output_dir, step, policy, preprocessor, postprocessor, run_meta)
                print(f"[train] 체크포인트 저장: {path}", flush=True)
                if on_checkpoint is not None:
                    on_checkpoint(path, step)

    path = save_checkpoint(output_dir, step, policy, preprocessor, postprocessor, run_meta)
    total = time.perf_counter() - started
    print(
        f"\n[train] 학습 종료 — {step} step / {format_elapsed(total)} / "
        f"평균 {step / total:.2f} it/s\n"
        f"[train] 최종 체크포인트: {path}\n"
        f"[train] 지표 이력: {metrics_path}",
        flush=True,
    )
    if on_checkpoint is not None:
        on_checkpoint(path, step)


# ──────────────────────────────────────────────
# 진입점 — train_xvla와 같은 CLI라 노트북·Modal 셀을 그대로 재사용한다
# ──────────────────────────────────────────────

def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Unity 텔레옵 SmolVLA 파인튜닝 (vla_spec §7.4)")
    parser.add_argument("--dataset-root", type=Path, required=True, help="convert_to_lerobot 출력 경로")
    parser.add_argument("--repo-id", required=True, help="변환 시 사용한 repo_id")
    parser.add_argument("--output-dir", required=True, help="체크포인트 저장 경로")
    parser.add_argument("--base", default=BASE_CHECKPOINT, help="출발 체크포인트 (§7.4: 항상 smolvla_base)")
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
        "--hint-keep-prob", type=float, default=DEFAULT_HINT_KEEP_PROB,
        help="§4 정답 힌트 유지 비율 (나머지는 unavailable)",
    )
    parser.add_argument(
        "--pos-weight", type=float, default=None,
        help="§2.1 interact 가중. 생략하면 데이터셋에서 재계산한다",
    )
    return parser


def parse_args(argv=None):
    args = build_parser().parse_args(argv)

    # §7.4 가드 — train_xvla와 같은 이유. 베이스만 SmolVLA로 다르다.
    if args.base != BASE_CHECKPOINT and not args.allow_non_base:
        raise SystemExit(
            f"§7.4 이어 학습 금지: 출발 체크포인트는 {BASE_CHECKPOINT}여야 한다. "
            "의도한 실험이면 --allow-non-base를 붙여라."
        )
    return args


def main(argv=None) -> None:
    train(parse_args(argv))


if __name__ == "__main__":
    main()
