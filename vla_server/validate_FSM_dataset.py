"""X-VLA-FSM LeRobot 데이터셋의 저비용 사전 학습 게이트.

GPU를 사용하기 전에 변환 산출물의 에피소드 수, FSM 문자열, 5D 상태/행동,
방향 힌트 제거 여부를 Parquet 파일에서 직접 검사한다.

예시:

    python vla_server/validate_FSM_dataset.py ^
      --root datasets/tranche_FSM ^
      --expected-serve 300 ^
      --expected-collect 300
"""

from __future__ import annotations

import argparse
from collections import Counter, defaultdict
import json
import math
from pathlib import Path
import sys

import pyarrow.parquet as pq

from FSM_task_contract import parse_fsm_task


STATE_DIM = 5
ACTION_DIM = 5
INTERACT_INDEX = 4
UNAVAILABLE_HINT_INDEX = 4


def _task_strings(path: Path) -> dict[int, str]:
    table = pq.read_table(path)
    payload = table.to_pydict()
    indices = payload.get("task_index")
    if indices is None:
        raise ValueError(f"task_index 열이 없습니다: {path}")
    string_columns = [
        name
        for name, values in payload.items()
        if name != "task_index"
        and values
        and all(value is None or isinstance(value, str) for value in values)
    ]
    if len(string_columns) != 1:
        raise ValueError(
            f"작업 문자열 열을 하나로 결정할 수 없습니다: {string_columns}"
        )
    values = payload[string_columns[0]]
    result = dict(zip((int(value) for value in indices), values))
    if len(result) != len(indices):
        raise ValueError("tasks.parquet에 중복 task_index가 있습니다.")
    return result


def _family(base_instruction: str) -> str:
    if base_instruction.startswith("serve customer "):
        return "serve"
    if base_instruction == "collect and return the tray":
        return "collect"
    return "unknown"


def _is_finite_vector(value, expected_dim: int) -> bool:
    return (
        isinstance(value, (list, tuple))
        and len(value) == expected_dim
        and all(math.isfinite(float(item)) for item in value)
    )


def validate_dataset(
    root: Path,
    expected_serve: int | None = None,
    expected_collect: int | None = None,
) -> dict:
    errors: list[str] = []
    warnings: list[str] = []
    info_path = root / "meta" / "info.json"
    tasks_path = root / "meta" / "tasks.parquet"
    if not info_path.is_file():
        raise FileNotFoundError(f"info.json이 없습니다: {info_path}")
    if not tasks_path.is_file():
        raise FileNotFoundError(f"tasks.parquet가 없습니다: {tasks_path}")

    info = json.loads(info_path.read_text(encoding="utf-8"))
    task_lookup = _task_strings(tasks_path)
    parsed_tasks: dict[int, tuple[str, str, str, str]] = {}
    for task_index, instruction in task_lookup.items():
        try:
            base, stage, result = parse_fsm_task(instruction)
        except ValueError as exc:
            errors.append(f"task_index={task_index}: {exc}")
            continue
        family = _family(base)
        if family == "unknown":
            errors.append(f"지원하지 않는 기본 명령입니다: {instruction}")
        parsed_tasks[task_index] = (family, base, stage, result)

    data_paths = sorted((root / "data").rglob("*.parquet"))
    if not data_paths:
        raise FileNotFoundError(f"데이터 Parquet 파일이 없습니다: {root / 'data'}")

    frame_count = 0
    episode_families: dict[int, set[str]] = defaultdict(set)
    stage_frames: Counter[tuple[str, str, str]] = Counter()
    stage_interactions: Counter[tuple[str, str, str]] = Counter()
    hint_counts: Counter[int] = Counter()
    legacy_collect_pickup_relabels = 0
    invalid_state_rows = 0
    invalid_action_rows = 0
    out_of_range_action_rows = 0

    columns = [
        "task_index",
        "episode_index",
        "observation.state",
        "action",
        "visual_hint",
    ]
    for path in data_paths:
        parquet = pq.ParquetFile(path)
        for batch in parquet.iter_batches(columns=columns, batch_size=4096):
            rows = batch.to_pydict()
            count = batch.num_rows
            frame_count += count
            for row in range(count):
                task_index = int(rows["task_index"][row])
                parsed = parsed_tasks.get(task_index)
                if parsed is None:
                    errors.append(
                        f"{path.name}에 정의되지 않은 task_index={task_index}가 있습니다."
                    )
                    continue
                family, _, stage, result = parsed
                episode_index = int(rows["episode_index"][row])
                episode_families[episode_index].add(family)
                key = (family, stage, result)
                stage_frames[key] += 1

                state = rows["observation.state"][row]
                action = rows["action"][row]
                if not _is_finite_vector(state, STATE_DIM):
                    invalid_state_rows += 1
                    continue
                if not _is_finite_vector(action, ACTION_DIM):
                    invalid_action_rows += 1
                    continue

                continuous = [float(value) for value in action[:INTERACT_INDEX]]
                interact = float(action[INTERACT_INDEX])
                if any(value < -1.001 or value > 1.001 for value in continuous) or not (
                    -0.001 <= interact <= 1.001
                ):
                    out_of_range_action_rows += 1
                if interact > 0.5:
                    stage_interactions[key] += 1
                    if (
                        family == "collect"
                        and stage == "SEARCH_TRAY_STATION"
                        and result == "TARGET_UNCLEAR"
                        and float(state[3]) < 0.5
                    ):
                        legacy_collect_pickup_relabels += 1

                hint_counts[int(rows["visual_hint"][row])] += 1

    mixed_episodes = {
        index: sorted(families)
        for index, families in episode_families.items()
        if len(families) != 1
    }
    if mixed_episodes:
        errors.append(f"작업 종류가 섞인 에피소드가 있습니다: {mixed_episodes}")

    episode_counts = Counter(
        next(iter(families))
        for families in episode_families.values()
        if len(families) == 1
    )
    if expected_serve is not None and episode_counts["serve"] != expected_serve:
        errors.append(
            f"서빙 에피소드 {episode_counts['serve']}편 != 기대값 {expected_serve}편"
        )
    if expected_collect is not None and episode_counts["collect"] != expected_collect:
        errors.append(
            f"수거 에피소드 {episode_counts['collect']}편 != 기대값 {expected_collect}편"
        )
    if int(info.get("total_episodes", -1)) != len(episode_families):
        errors.append(
            "info.json total_episodes와 실제 episode_index 수가 다릅니다: "
            f"{info.get('total_episodes')} != {len(episode_families)}"
        )
    if int(info.get("total_frames", -1)) != frame_count:
        errors.append(
            "info.json total_frames와 실제 행 수가 다릅니다: "
            f"{info.get('total_frames')} != {frame_count}"
        )
    if int(info.get("total_tasks", -1)) != len(task_lookup):
        errors.append(
            "info.json total_tasks와 tasks.parquet 수가 다릅니다: "
            f"{info.get('total_tasks')} != {len(task_lookup)}"
        )
    if invalid_state_rows:
        errors.append(f"5D 유한 상태 계약 위반 프레임: {invalid_state_rows}")
    if invalid_action_rows:
        errors.append(f"5D 유한 행동 계약 위반 프레임: {invalid_action_rows}")
    if out_of_range_action_rows:
        errors.append(f"행동 범위 계약 위반 프레임: {out_of_range_action_rows}")
    if set(hint_counts) != {UNAVAILABLE_HINT_INDEX}:
        errors.append(
            "방향 힌트가 unavailable(인덱스 4) 외 값을 포함합니다: "
            f"{dict(sorted(hint_counts.items()))}"
        )
    if expected_collect is not None and legacy_collect_pickup_relabels != expected_collect:
        warnings.append(
            "학습 배치 어댑터가 보정할 레거시 수거 픽업 프레임 수가 "
            f"수거 에피소드 수와 다릅니다: {legacy_collect_pickup_relabels} != "
            f"{expected_collect}"
        )

    stage_rows = []
    for key, count in sorted(stage_frames.items()):
        family, stage, result = key
        stage_rows.append(
            {
                "family": family,
                "stage": stage,
                "vlm_result": result,
                "frames": count,
                "interact_frames": stage_interactions[key],
            }
        )

    return {
        "status": "ok" if not errors else "failed",
        "root": str(root.resolve()),
        "episodes": dict(sorted(episode_counts.items())),
        "frames": frame_count,
        "tasks": len(task_lookup),
        "visual_hint_counts": dict(sorted(hint_counts.items())),
        "legacy_collect_pickup_relabels": legacy_collect_pickup_relabels,
        "stage_distribution": stage_rows,
        "warnings": warnings,
        "errors": errors,
    }


def parse_args(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--expected-serve", type=int)
    parser.add_argument("--expected-collect", type=int)
    return parser.parse_args(argv)


def main(argv=None) -> None:
    args = parse_args(argv)
    result = validate_dataset(
        args.root,
        expected_serve=args.expected_serve,
        expected_collect=args.expected_collect,
    )
    print(json.dumps(result, ensure_ascii=False, indent=2))
    if result["errors"]:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
