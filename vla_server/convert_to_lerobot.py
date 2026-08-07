"""Unity 텔레옵 녹화분(schema v3) → LeRobotDataset 변환기.

레코더 출력과 LeRobot 학습 포맷은 구조가 달라 그대로 먹일 수 없다. 이 스크립트가 그 사이의
어댑터이며, 동시에 vla_spec의 계약들이 실제 코드가 되는 지점이다.

    <루트>/{Serve|CollectAndReturnTray}/session_*/episode_*/
        manifest.json    에피소드 메타 (schema v3)
        steps.jsonl      스텝별 관측·행동
        frames/*.rgb     무손실 RGB24 (512x288, bottom_left origin, sRGB)
                              ↓
    LeRobotDataset (parquet + 이미지, meta/info.json·episodes·stats)

준수하는 규격 (vla_spec):
  §1.1.6  관측 뷰는 주 시점 1개(`observation.images.image`)만 생성한다. image2/image3는
          만들지 않는다. 기본 주 시점은 최신 파이프라인의 `teleop_first_person_camera`이며,
          다른 실험 시점은 명시적 CLI 인자로만 허용한다.
          모델이 image_mask로 결측 처리하므로 빈 슬롯을 복제하면 인코딩 비용만 는다.
  §1.1    프레임 변환은 추론 경로(serve_xvla.build_observation)와 **완전히 동일**해야 한다.
          512x288 → 256x256 BILINEAR. 학습·추론 관측이 다르면 데이터가 무효가 된다.
  §1.2    상태 5차원을 **원시 물리 단위·미정규화**로 저장한다. 패딩·정규화는 학습 파이프라인 몫.
  §2.1    행동 5채널 [forward, strafe, yaw, pitch, interact]. 채널 순서가 계약이다.
  §4      정답 시각 힌트는 **디스크에 항상 저장**한다(로더가 확률적으로 unavailable 치환).
  §7.3    schema_version 3만 받는다. 다른 버전이 섞이면 트랜치 병합이 깨진다.

사용:
    python convert_to_lerobot.py --root <녹화루트> --output <출력경로> --repo-id local/serve_t1
    python convert_to_lerobot.py ... --since 2026-07-28   # 배지 수정 이후분만
    python convert_to_lerobot.py ... --dry-run            # 선별 결과만 보고 종료
"""

import argparse
import json
import sys
from collections import Counter
from pathlib import Path

import numpy as np
from PIL import Image

# ──────────────────────────────────────────────
# 규격 상수 — vla_spec과 어긋나면 데이터가 조용히 무효가 되는 값들
# ──────────────────────────────────────────────

SCHEMA_VERSION = 3  # §7.3 트랜치 병합 불변 조건
CONTROL_HZ = 10  # §2.2 제어 틱
DEFAULT_CAMERA_STABLE_ID = "teleop_first_person_camera"

# §1.1.6 주 시점 단일 키. serve_xvla.PRIMARY_IMAGE_KEY와 같은 값이어야 한다.
IMAGE_KEY = "observation.images.image"

# §1.2 상태 채널 순서 (schema v3)
STATE_CHANNELS = [
    "localForwardVelocity",
    "localStrafeVelocity",
    "yawAngularVelocity",
    "handOccupied",
    "cameraPitch",
]

# §2.1 행동 채널 순서. 밀리면 pitch와 interact가 어긋나 해석된다.
ACTION_CHANNELS = ["forward", "strafe", "yaw", "pitch", "interact"]

# §4 시각 힌트 어휘. 정수 인코딩해 저장하고 로더가 해석한다.
HINT_VOCABULARY = ["left", "center", "right", "not_visible", "unavailable"]

# 추론 경로(serve_xvla)가 체크포인트 input_features에서 읽어 쓰는 값과 동일해야 한다.
DEFAULT_MODEL_INPUT_SIZE = 256


# ──────────────────────────────────────────────
# 에피소드 선별
# ──────────────────────────────────────────────


def iter_episode_dirs(root: Path):
    """<루트>/<태스크>/session_*/episode_* 를 정렬된 순서로 순회한다."""
    for task_dir in sorted(p for p in root.iterdir() if p.is_dir()):
        for session_dir in sorted(p for p in task_dir.iterdir() if p.is_dir()):
            for episode_dir in sorted(p for p in session_dir.iterdir() if p.is_dir()):
                if (episode_dir / "manifest.json").is_file():
                    yield episode_dir


def read_manifest(episode_dir: Path) -> dict:
    with (episode_dir / "manifest.json").open(encoding="utf-8") as fp:
        return json.load(fp)


def screen_episode(
    manifest: dict, since: str | None, expected_camera_stable_id: str
) -> str | None:
    """제외 사유를 반환한다. 통과하면 None.

    학습에 쓸 수 없는 에피소드를 조용히 섞지 않는 것이 이 함수의 유일한 책임이다.
    """
    if manifest.get("schemaVersion") != SCHEMA_VERSION:
        return f"schema_version={manifest.get('schemaVersion')}"
    if manifest.get("cameraStableId") != expected_camera_stable_id:
        return f"camera={manifest.get('cameraStableId')}"
    if not manifest.get("isComplete", False):
        return "incomplete"
    if not manifest.get("validForBc", False):
        return "not_valid_for_bc"
    if not manifest.get("success", False):
        return f"failed({manifest.get('terminationReason', 'unknown')})"

    integrity = manifest.get("integrity")
    if isinstance(integrity, dict) and integrity.get("isValid") is False:
        return "integrity_failed"

    # 배지 관측 렌더 수정(§1.1.4) 이전 녹화분을 잘라내기 위한 시각 필터.
    # 수정 여부가 manifest에 남지 않으므로 녹화 시각으로 가른다.
    if since:
        started = manifest.get("startedAtUtcIso8601", "")
        if started and started < since:
            return "before_cutoff"

    return None


def screen_first_person_worker_binding(episode_dir: Path) -> str | None:
    """Reject legacy first-person demos captured from Player instead of TeleopWorker."""
    steps_path = episode_dir / "steps.jsonl"
    if not steps_path.is_file():
        return "missing_steps"

    action_steps = 0
    with steps_path.open(encoding="utf-8") as fp:
        for line in fp:
            if not line.strip():
                continue
            step = json.loads(line)
            if not step.get("hasAction", False):
                continue
            action_steps += 1
            if not step.get("cameraIsBoundToTeleopWorker", False):
                return "camera_not_bound_to_worker"
            if not step.get("recorderTargetsTeleopWorker", False):
                return "recorder_not_targeting_worker"

    return None if action_steps > 0 else "no_action_steps"


# ──────────────────────────────────────────────
# 프레임 복원 — 추론 경로와 동일해야 한다 (§1.1)
# ──────────────────────────────────────────────


def decode_frame(path: Path, width: int, height: int) -> Image.Image:
    """무손실 RGB24 원본을 PIL 이미지로 되살린다.

    레코더는 `image_row_origin=bottom_left`로 저장하므로 상하를 뒤집어야 사람이 보던 화면이 된다.
    뒤집지 않으면 모델은 천장을 바닥으로 배우게 된다.
    """
    raw = np.fromfile(path, dtype=np.uint8)
    expected = width * height * 3
    if raw.size != expected:
        raise ValueError(f"프레임 크기 불일치: {path.name} {raw.size} != {expected}")
    array = np.flipud(raw.reshape(height, width, 3))
    return Image.fromarray(array, mode="RGB")


def to_model_input(image: Image.Image, size: int) -> np.ndarray:
    """모델 입력 해상도로 변환한다 — serve_xvla.build_observation과 같은 연산이어야 한다.

    종횡비를 보존하지 않는 직접 리사이즈다(512x288 → 256x256). 왜곡이 생기지만 추론이
    같은 왜곡을 겪으므로 분포가 일치한다. 여기만 '개선'하면 학습·추론이 어긋난다.
    """
    return np.asarray(image.resize((size, size), Image.BILINEAR), dtype=np.uint8)


# ──────────────────────────────────────────────
# 스텝 → LeRobot 프레임
# ──────────────────────────────────────────────


def vector_from(source: dict, channels: list[str]) -> np.ndarray:
    """딕셔너리를 고정 채널 순서의 float32 벡터로 편다. 누락 채널은 즉시 실패시킨다."""
    missing = [c for c in channels if c not in source]
    if missing:
        raise ValueError(f"채널 누락: {missing}")
    return np.array([source[c] for c in channels], dtype=np.float32)


def encode_hint(hint) -> int:
    """§4 힌트 어휘를 정수로 인코딩한다. 미지의 값은 unavailable로 접는다."""
    if not isinstance(hint, str) or hint not in HINT_VOCABULARY:
        return HINT_VOCABULARY.index("unavailable")
    return HINT_VOCABULARY.index(hint)


def compose_frame_task(manifest: dict, step: dict) -> str:
    """프레임별 FSM 단계와 VLM 호환 라벨을 X-VLA 언어 입력에 포함한다.

    기존 schema v3 에피소드처럼 두 필드가 없는 데이터는 원래 지시문을 그대로 유지한다.
    새 녹화분은 같은 에피소드 안에서도 단계가 바뀌므로 manifest의 고정 문장만 쓰면 안 된다.
    """
    instruction = manifest["normalizedInstruction"]
    stage = step.get("taskStage")
    vlm_result = step.get("vlmResult")
    if not isinstance(stage, str) or not stage.strip():
        return instruction
    if not isinstance(vlm_result, str) or not vlm_result.strip():
        return instruction
    return (
        f"{instruction} "
        f"TASK_STAGE={stage.strip().upper()} "
        f"VLM_RESULT={vlm_result.strip().upper()}"
    )


def build_features(image_size: int) -> dict:
    """LeRobotDataset 피처 스키마.

    상태·행동은 **네이티브 5차원**으로 저장한다. 체크포인트 패딩 차원(8/20)은 정책 쪽 관심사이며
    (§1.2·§2.1), 여기서 미리 패딩하면 데이터셋 통계가 상수 0 채널로 오염된다.
    """
    return {
        IMAGE_KEY: {
            "dtype": "image",  # 무손실 PNG. 배지 숫자가 수 픽셀이라 손실 압축을 기본으로 두지 않는다
            "shape": (image_size, image_size, 3),
            "names": ["height", "width", "channel"],
        },
        "observation.state": {
            "dtype": "float32",
            "shape": (len(STATE_CHANNELS),),
            "names": STATE_CHANNELS,
        },
        "action": {
            "dtype": "float32",
            "shape": (len(ACTION_CHANNELS),),
            "names": ACTION_CHANNELS,
        },
        # §4 — 정답 힌트는 디스크에 항상 남기고, dropout은 학습 로더가 수행한다.
        "visual_hint": {"dtype": "int64", "shape": (1,), "names": None},
    }


def convert_episode(dataset, episode_dir: Path, manifest: dict, image_size: int) -> int:
    """에피소드 하나를 데이터셋에 적재하고 프레임 수를 반환한다."""
    steps_path = episode_dir / "steps.jsonl"
    with steps_path.open(encoding="utf-8") as fp:
        steps = [json.loads(line) for line in fp if line.strip()]

    width = int(manifest["imageWidth"])
    height = int(manifest["imageHeight"])
    frame_count = 0
    for step in steps:
        # 마지막 스텝은 관측만 있고 행동이 없다(isTerminalObservation). BC는 (관측, 행동) 쌍을
        # 요구하므로 짝이 없는 관측은 버린다 — manifest의 actionCount = stepCount - 1과 일치한다.
        if not step.get("hasAction", False):
            continue

        relative = step.get("rgbRelativePath")
        if not relative or step.get("rgbDropped", False):
            raise ValueError(f"프레임 유실: tick={step.get('tickIndex')}")

        image = decode_frame(episode_dir / relative, width, height)

        dataset.add_frame(
            {
                IMAGE_KEY: to_model_input(image, image_size),
                "observation.state": vector_from(step["observation"], STATE_CHANNELS),
                "action": vector_from(step["action"], ACTION_CHANNELS),
                "visual_hint": np.array([encode_hint(step.get("hint"))], dtype=np.int64),
                "task": compose_frame_task(manifest, step),
            }
        )
        frame_count += 1

    if frame_count == 0:
        raise ValueError("유효 프레임 0개")

    dataset.save_episode()
    return frame_count


# ──────────────────────────────────────────────
# 진입점
# ──────────────────────────────────────────────


def convert(
    root: Path,
    output: Path,
    repo_id: str,
    image_size: int,
    since: str | None,
    dry_run: bool,
    camera_stable_id: str = DEFAULT_CAMERA_STABLE_ID,
):
    from lerobot.datasets.lerobot_dataset import LeRobotDataset

    selected, skipped = [], Counter()
    for episode_dir in iter_episode_dirs(root):
        manifest = read_manifest(episode_dir)
        reason = screen_episode(manifest, since, camera_stable_id)
        if not reason and camera_stable_id == "teleop_first_person_camera":
            reason = screen_first_person_worker_binding(episode_dir)
        if reason:
            skipped[reason] += 1
            continue
        selected.append((episode_dir, manifest))

    print(f"[선별] 채택 {len(selected)}편 / 제외 {sum(skipped.values())}편")
    for reason, count in skipped.most_common():
        print(f"         제외 {reason}: {count}편")

    task_counts = Counter(m.get("taskType", "unknown") for _, m in selected)
    print(f"[구성] 태스크: {dict(task_counts)}")
    dropped_ticks = sum(int(m.get("droppedTickCount", 0)) for _, m in selected)
    dropped_frames = sum(int(m.get("droppedFrameCount", 0)) for _, m in selected)
    print(f"[구성] 누락 틱 {dropped_ticks} / 누락 프레임 {dropped_frames}")

    if not selected:
        print("[중단] 변환할 에피소드가 없다.")
        return 1
    if dry_run:
        print("[dry-run] 선별만 수행하고 종료한다.")
        return 0

    if output.exists():
        print(f"[중단] 출력 경로가 이미 있다: {output}\n         LeRobot은 기존 디렉토리에 덮어쓰지 않는다. 지우거나 다른 경로를 지정하라.")
        return 1

    dataset = LeRobotDataset.create(
        repo_id=repo_id,
        fps=CONTROL_HZ,
        features=build_features(image_size),
        root=output,
        robot_type="unity_serve_teleop",
        use_videos=False,  # 무손실 PNG — 배지 숫자가 수 픽셀이라 코덱 손실을 기본으로 두지 않는다
    )

    total_frames, failures = 0, []
    for index, (episode_dir, manifest) in enumerate(selected, start=1):
        try:
            frames = convert_episode(dataset, episode_dir, manifest, image_size)
        except Exception as exc:  # 한 편이 깨져도 나머지는 살린다 — 사유는 끝에 모아 보고
            failures.append((episode_dir.name, f"{type(exc).__name__}: {exc}"))
            print(f"  [{index}/{len(selected)}] 실패 {episode_dir.name} — {exc}")
            continue
        total_frames += frames
        print(f"  [{index}/{len(selected)}] {episode_dir.name}  {frames} 프레임  '{manifest['normalizedInstruction']}'")

    print(f"\n[완료] 에피소드 {len(selected) - len(failures)}편 / 프레임 {total_frames}개 → {output}")
    if failures:
        print(f"[경고] 실패 {len(failures)}편:")
        for name, message in failures:
            print(f"         {name}: {message}")
        return 1
    return 0


def main():
    parser = argparse.ArgumentParser(description="Unity 텔레옵 녹화분 → LeRobotDataset 변환")
    parser.add_argument("--root", required=True, type=Path, help="녹화 루트 (ServeModeTeleopDataset)")
    parser.add_argument("--output", required=True, type=Path, help="LeRobotDataset 출력 경로 (없는 경로여야 함)")
    parser.add_argument("--repo-id", default="local/unity_serve_teleop", help="데이터셋 repo id")
    parser.add_argument(
        "--image-size", type=int, default=DEFAULT_MODEL_INPUT_SIZE,
        help=f"모델 입력 한 변 픽셀 (기본 {DEFAULT_MODEL_INPUT_SIZE} — 추론 경로와 같아야 한다)",
    )
    parser.add_argument("--since", default=None, help="이 UTC ISO8601 시각 이전 녹화분 제외 (예: 2026-07-28)")
    parser.add_argument(
        "--camera-stable-id",
        default=DEFAULT_CAMERA_STABLE_ID,
        choices=["teleop_first_person_camera", "teleop_third_person_camera"],
        help="허용할 단일 관측 카메라 ID (기본: 최신 1인칭 파이프라인)",
    )
    parser.add_argument("--dry-run", action="store_true", help="선별 결과만 출력하고 종료")
    args = parser.parse_args()

    if not args.root.is_dir():
        print(f"[중단] 녹화 루트가 없다: {args.root}")
        return 1
    return convert(
        args.root,
        args.output,
        args.repo_id,
        args.image_size,
        args.since,
        args.dry_run,
        args.camera_stable_id,
    )


if __name__ == "__main__":
    sys.exit(main())
