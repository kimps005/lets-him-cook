"""FSM 전용 Unity schema v3 → LeRobotDataset 변환기.

기존 ``convert_to_lerobot.py``와 원본 녹화분을 수정하지 않는 별도 경로다.
서빙/트레이 데이터 루트를 여러 번 받을 수 있으며, 메모리에서 FSM 라벨을
보정한 뒤 다음 언어 입력 계약으로 저장한다.

    <instruction> TASK_STAGE=<stage> VLM_RESULT=<result>

사용 예::

    python vla_server/convert_to_lerobot_FSM.py \
      --root <.../FirstPersonVlmVlaDataset_MainGameParityV3> \
      --root <.../FirstPersonVlmVlaDataset_TrayCollection_MainGameParityV1> \
      --output <.../lerobot_FSM> --repo-id TeamMechu/serve-tray-FSM
"""

from __future__ import annotations

import argparse
import json
from collections import Counter
from pathlib import Path

import numpy as np

import convert_to_lerobot as legacy
from FSM_task_contract import compose_step_task, relabel_fsm_steps


# train_xvla_FSM과 기존 액션 스페이스가 같은 단일 출처를 사용할 수 있게 재수출한다.
ACTION_CHANNELS = legacy.ACTION_CHANNELS
CONTROL_HZ = legacy.CONTROL_HZ
DEFAULT_CAMERA_STABLE_ID = legacy.DEFAULT_CAMERA_STABLE_ID
DEFAULT_MODEL_INPUT_SIZE = legacy.DEFAULT_MODEL_INPUT_SIZE
HINT_VOCABULARY = legacy.HINT_VOCABULARY
IMAGE_KEY = legacy.IMAGE_KEY
STATE_CHANNELS = legacy.STATE_CHANNELS


def iter_episode_dirs(roots: list[Path]):
    """여러 녹화 루트에서 manifest가 있는 에피소드를 중복 없이 순회한다."""
    observed: set[Path] = set()
    for root in roots:
        # --root가 곧 Serve/CollectAndReturnTray일 수도 있고, 그 부모일 수도 있다.
        if any(root.glob("session_*")):
            task_dirs = [root]
        else:
            task_dirs = sorted(p for p in root.iterdir() if p.is_dir())

        for task_dir in task_dirs:
            for session_dir in sorted(task_dir.glob("session_*")):
                for episode_dir in sorted(
                    p for p in session_dir.glob("episode_*") if p.is_dir()
                ):
                    manifest_path = episode_dir / "manifest.json"
                    resolved = episode_dir.resolve()
                    if manifest_path.is_file() and resolved not in observed:
                        observed.add(resolved)
                        yield episode_dir


def read_jsonl(path: Path) -> list[dict]:
    with path.open(encoding="utf-8") as fp:
        return [json.loads(line) for line in fp if line.strip()]


def load_fsm_episode(
    episode_dir: Path, manifest: dict, serve_pixel: bool = False
) -> tuple[list[dict], list[dict]]:
    steps = read_jsonl(episode_dir / "steps.jsonl")
    events = read_jsonl(episode_dir / "events.jsonl")
    return relabel_fsm_steps(manifest, steps, events, serve_pixel=serve_pixel), events


def validate_fsm_episode(manifest: dict, steps: list[dict]) -> Counter:
    """모델 입력 계약을 모든 행동 프레임에서 검증하고 단계 분포를 반환한다."""
    stages: Counter = Counter()
    action_frames = 0
    for step in steps:
        if not step.get("hasAction", False):
            continue
        # 문자열 합성이 성공해야 학습/추론 계약도 유효하다.
        compose_step_task(manifest, step)
        stages[step["taskStage"]] += 1
        action_frames += 1
    if action_frames == 0:
        raise ValueError("FSM 행동 프레임이 0개입니다.")
    return stages


def convert_episode(
    dataset, episode_dir: Path, manifest: dict, image_size: int,
    serve_pixel: bool = False,
) -> tuple[int, Counter]:
    steps, _ = load_fsm_episode(episode_dir, manifest, serve_pixel)
    stage_counts = validate_fsm_episode(manifest, steps)
    width = int(manifest["imageWidth"])
    height = int(manifest["imageHeight"])
    frame_count = 0

    for step in steps:
        if not step.get("hasAction", False):
            continue
        relative = step.get("rgbRelativePath")
        if not relative or step.get("rgbDropped", False):
            raise ValueError(f"프레임 유실: tick={step.get('tickIndex')}")
        image = legacy.decode_frame(episode_dir / relative, width, height)
        dataset.add_frame(
            {
                IMAGE_KEY: legacy.to_model_input(image, image_size),
                "observation.state": legacy.vector_from(
                    step["observation"], STATE_CHANNELS
                ),
                "action": legacy.vector_from(step["action"], ACTION_CHANNELS),
                # 문서의 새 FSM 경로는 방향 정답에 의존하지 않는다. 학습기에서도
                # keep_prob=0을 강제하지만, 디스크 입력도 unavailable로 고정한다.
                "visual_hint": np.array(
                    [HINT_VOCABULARY.index("unavailable")], dtype=np.int64
                ),
                "task": compose_step_task(manifest, step),
            }
        )
        frame_count += 1

    dataset.save_episode()
    return frame_count, stage_counts


def select_episodes(
    roots: list[Path], since: str | None, camera_stable_id: str,
    serve_pixel: bool = False,
):
    selected: list[tuple[Path, dict, Counter]] = []
    skipped: Counter = Counter()
    task_counts: Counter = Counter()
    stage_counts: Counter = Counter()

    for episode_dir in iter_episode_dirs(roots):
        manifest = legacy.read_manifest(episode_dir)
        reason = legacy.screen_episode(manifest, since, camera_stable_id)
        if not reason and camera_stable_id == DEFAULT_CAMERA_STABLE_ID:
            reason = legacy.screen_first_person_worker_binding(episode_dir)
        if reason:
            skipped[reason] += 1
            continue
        try:
            steps, _ = load_fsm_episode(episode_dir, manifest, serve_pixel)
            episode_stages = validate_fsm_episode(manifest, steps)
        except Exception as exc:
            skipped[f"fsm_contract:{type(exc).__name__}"] += 1
            continue
        selected.append((episode_dir, manifest, episode_stages))
        task_counts[manifest.get("taskType", "unknown")] += 1
        stage_counts.update(episode_stages)
    return selected, skipped, task_counts, stage_counts


def convert(
    roots: list[Path],
    output: Path,
    repo_id: str,
    image_size: int,
    since: str | None,
    dry_run: bool,
    camera_stable_id: str = DEFAULT_CAMERA_STABLE_ID,
    serve_pixel: bool = False,
) -> int:
    selected, skipped, task_counts, stage_counts = select_episodes(
        roots, since, camera_stable_id, serve_pixel
    )
    if serve_pixel:
        print("[FSM 모드] 서빙 픽셀 계약(A안) — 판정 축 제거, 수거는 기존 계약 유지")
    print(f"[FSM 선별] 채택 {len(selected)}편 / 제외 {sum(skipped.values())}편")
    for reason, count in skipped.most_common():
        print(f"           제외 {reason}: {count}편")
    print(f"[FSM 구성] 태스크: {dict(task_counts)}")
    print(f"[FSM 구성] 행동 프레임 단계: {dict(stage_counts)}")

    if not selected:
        print("[FSM 중단] 변환할 에피소드가 없습니다.")
        return 1
    if dry_run:
        print("[FSM dry-run] 원본을 수정하지 않고 선별·재라벨 검증만 완료했습니다.")
        return 0
    if output.exists():
        print(f"[FSM 중단] 출력 경로가 이미 있습니다: {output}")
        return 1

    from lerobot.datasets.lerobot_dataset import LeRobotDataset

    dataset = LeRobotDataset.create(
        repo_id=repo_id,
        fps=CONTROL_HZ,
        features=legacy.build_features(image_size),
        root=output,
        robot_type="unity_first_person_FSM",
        use_videos=False,
    )

    total_frames = 0
    failures: list[tuple[str, str]] = []
    converted_stages: Counter = Counter()
    for index, (episode_dir, manifest, _) in enumerate(selected, start=1):
        try:
            frames, episode_stages = convert_episode(
                dataset, episode_dir, manifest, image_size, serve_pixel
            )
        except Exception as exc:
            failures.append((episode_dir.name, f"{type(exc).__name__}: {exc}"))
            print(f"  [{index}/{len(selected)}] FSM 실패 {episode_dir.name} — {exc}")
            continue
        total_frames += frames
        converted_stages.update(episode_stages)
        print(
            f"  [{index}/{len(selected)}] {episode_dir.name} "
            f"{frames} 프레임 '{manifest['normalizedInstruction']}'"
        )

    print(
        f"\n[FSM 완료] 에피소드 {len(selected) - len(failures)}편 / "
        f"프레임 {total_frames}개 → {output}"
    )
    print(f"[FSM 완료] 단계 분포: {dict(converted_stages)}")
    if failures:
        print(f"[FSM 경고] 변환 실패 {len(failures)}편")
        for name, message in failures:
            print(f"             {name}: {message}")
        return 1
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="Unity 1인칭 녹화분 → FSM 전용 LeRobotDataset"
    )
    parser.add_argument(
        "--root",
        required=True,
        action="append",
        type=Path,
        help="녹화 루트. 서빙/트레이 루트를 각각 반복 지정할 수 있습니다.",
    )
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument(
        "--repo-id", default="local/unity_first_person_FSM"
    )
    parser.add_argument("--image-size", type=int, default=DEFAULT_MODEL_INPUT_SIZE)
    parser.add_argument("--since", default=None)
    parser.add_argument(
        "--camera-stable-id",
        default=DEFAULT_CAMERA_STABLE_ID,
        choices=["teleop_first_person_camera", "teleop_third_person_camera"],
    )
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument(
        "--serve-pixel-labels",
        action="store_true",
        help="서빙 과제를 픽셀 계약(A안)으로 재라벨한다 — 판정 축(VLM_RESULT) 제거, "
             "단계는 트레이 획득/종료 이벤트로만 구분. 배지 판독을 픽셀로 학습시키기 "
             "위한 모드이며, 기존 계약 데이터셋과 repo-id를 분리할 것.",
    )
    return parser


def main(argv=None) -> int:
    args = build_parser().parse_args(argv)
    missing = [root for root in args.root if not root.is_dir()]
    if missing:
        print(f"[FSM 중단] 녹화 루트가 없습니다: {missing}")
        return 1
    if "fsm" not in args.repo_id.lower():
        print("[FSM 중단] 새 데이터셋 repo-id에는 FSM을 포함해야 합니다.")
        return 1
    return convert(
        args.root,
        args.output,
        args.repo_id,
        args.image_size,
        args.since,
        args.dry_run,
        args.camera_stable_id,
        args.serve_pixel_labels,
    )


if __name__ == "__main__":
    raise SystemExit(main())
