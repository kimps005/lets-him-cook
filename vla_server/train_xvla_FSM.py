"""FSM 전용 X-VLA 학습 진입점.

기존 ``train_xvla.py``를 변경하지 않고 동일한 손실·정규화·체크포인트
구현을 재사용한다. 이 경로의 차이는 다음 세 가지다.

* 입력 데이터는 ``convert_to_lerobot_FSM.py`` 산출물이어야 한다.
* 방향 정답 힌트 유지 확률 기본값과 허용값은 0이다.
* repo-id와 출력 경로에 ``FSM`` 이름을 강제해 기존 모델과 섞이지 않게 한다.
"""

from __future__ import annotations

import argparse

import numpy as np

import train_xvla as legacy
from FSM_task_contract import (
    COLLECT_STAGES,
    RESULT_CONFIRMED,
    RESULT_UNCLEAR,
    SERVE_STAGES,
    compose_fsm_task,
    parse_fsm_task,
)


MODEL_FAMILY_NAME = "X-VLA-FSM"
DEFAULT_HINT_KEEP_PROB = 0.0


class FSMTrainingBatchAdapter:
    """레거시 수거 집기 프레임을 실제 추론 시점의 FSM 단계로 보정한다.

    수거 녹화는 집기 성공 틱의 관측·행동에 이미 다음 단계인
    ``SEARCH_TRAY_STATION``을 저장했다. 실제 게임은 그 행동을 결정할 때 아직
    ``APPROACH_EMPTY_TRAY``이므로, 학습 배치의 task 문자열만 되돌린다.
    원본 JSONL과 공유한 LeRobot 데이터셋은 수정하지 않는다.
    """

    def __init__(self) -> None:
        self.corrected_samples = 0

    def __call__(self, batch):
        tasks = list(batch["task"])
        actions = batch["action"]
        states = batch["observation.state"]

        # 행동 청크의 0번이 현재 관측에 대응한다. 단일 행동 배치도 진단용으로 허용한다.
        current_actions = actions[:, 0] if actions.ndim == 3 else actions
        corrected = 0
        for index, task in enumerate(tasks):
            base, stage, result = parse_fsm_task(str(task))
            if (
                base == "collect and return the tray"
                and stage == "SEARCH_TRAY_STATION"
                and result == RESULT_UNCLEAR
                and float(current_actions[index, legacy.INTERACT_IDX]) > 0.5
                and float(states[index, 3]) < 0.5  # handOccupied: 행동 전에는 손이 비어 있음
            ):
                tasks[index] = compose_fsm_task(
                    base,
                    "APPROACH_EMPTY_TRAY",
                    RESULT_CONFIRMED,
                )
                corrected += 1

        batch["task"] = tasks
        self.corrected_samples += corrected
        return batch


def build_parser() -> argparse.ArgumentParser:
    parser = legacy.build_parser()
    parser.description = "Unity 1인칭 VLM+FSM X-VLA 파인튜닝"
    parser.set_defaults(
        hint_keep_prob=DEFAULT_HINT_KEEP_PROB,
        omit_visual_hint_token=True,
    )
    return parser


def _task_values(meta) -> list[str]:
    tasks = meta.tasks
    if hasattr(tasks, "columns") and "task" in tasks.columns:
        return [str(value) for value in tasks["task"].tolist()]
    # LeRobot 0.4.x의 tasks.parquet은 task 문자열을 DataFrame index로 읽는다.
    if hasattr(tasks, "index") and "task_index" in getattr(tasks, "columns", []):
        return [str(value) for value in tasks.index.tolist()]
    if isinstance(tasks, dict) and "task" in tasks:
        return [str(value) for value in tasks["task"]]
    raise ValueError("FSM 데이터셋의 meta/tasks에 task 열이 없습니다.")


def assert_fsm_dataset_contract(dataset) -> None:
    """GPU를 쓰기 전에 변환 결과가 FSM 학습/추론 계약과 같은지 검증한다."""
    legacy.assert_dataset_contract(dataset)
    if dataset.meta.robot_type != "unity_first_person_FSM":
        raise ValueError(
            "FSM 전용 데이터셋이 아닙니다: "
            f"robot_type={dataset.meta.robot_type!r}"
        )

    hint_ids = np.asarray(
        dataset.hf_dataset.with_format("numpy")["visual_hint"]
    ).reshape(-1)
    unavailable_id = legacy.HINT_VOCABULARY.index(legacy.HINT_UNAVAILABLE)
    if hint_ids.size == 0 or np.any(hint_ids != unavailable_id):
        raise ValueError("FSM 데이터셋 visual_hint는 전부 unavailable이어야 합니다.")

    families: set[str] = set()
    for task in _task_values(dataset.meta):
        if "VISUAL_HINT=" in task:
            raise ValueError(f"FSM task에 레거시 VISUAL_HINT가 섞였습니다: {task}")
        base, stage, _ = parse_fsm_task(task)
        if base.startswith("serve customer "):
            if stage not in SERVE_STAGES:
                raise ValueError(f"서빙 명령에 수거 단계가 섞였습니다: {task}")
            families.add("serve")
        elif base == "collect and return the tray":
            if stage not in COLLECT_STAGES:
                raise ValueError(f"수거 명령에 서빙 단계가 섞였습니다: {task}")
            families.add("collect_and_return_tray")
        else:
            raise ValueError(f"지원하지 않는 FSM 기본 명령입니다: {base!r}")

    required = {"serve", "collect_and_return_tray"}
    if families != required:
        raise ValueError(
            f"600편 통합 FSM 학습에는 서빙/수거가 모두 필요합니다: {sorted(families)}"
        )


def parse_args(argv=None):
    args = build_parser().parse_args(argv)
    if args.base != legacy.BASE_CHECKPOINT:
        raise SystemExit(
            f"FSM/V2 이어 학습 금지: 출발 체크포인트는 반드시 "
            f"{legacy.BASE_CHECKPOINT}여야 합니다."
        )
    if args.jpeg_quality is not None:
        raise SystemExit("--jpeg-quality는 아직 구현되지 않았습니다.")
    if args.hint_keep_prob != 0.0:
        raise SystemExit(
            "FSM 모델은 방향 정답 힌트를 사용하지 않습니다. --hint-keep-prob 0을 사용하세요."
        )
    if not args.omit_visual_hint_token:
        raise SystemExit("FSM 학습은 task 문자열 뒤에 VISUAL_HINT를 붙이면 안 됩니다.")
    if "fsm" not in args.repo_id.lower():
        raise SystemExit("FSM 모델의 --repo-id에는 FSM을 포함해야 합니다.")
    if "fsm" not in str(args.output_dir).lower():
        raise SystemExit("FSM 모델의 --output-dir에는 FSM을 포함해야 합니다.")
    return args


def train(args, on_checkpoint=None) -> None:
    adapter = FSMTrainingBatchAdapter()
    legacy.train(
        args,
        on_checkpoint=on_checkpoint,
        dataset_validator=assert_fsm_dataset_contract,
        batch_transform=adapter,
    )
    print(
        "[X-VLA-FSM] 수거 집기 프레임 학습 라벨 보정 횟수: "
        f"{adapter.corrected_samples}",
        flush=True,
    )


def main(argv=None) -> None:
    args = parse_args(argv)
    print(f"[{MODEL_FAMILY_NAME}] 방향 힌트 없이 FSM 작업 문자열로 학습합니다.")
    train(args)


if __name__ == "__main__":
    main()
