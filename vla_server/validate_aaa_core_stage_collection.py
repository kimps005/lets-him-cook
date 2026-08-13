"""AAA 핵심 3단계 원본 에피소드를 학습 편입 전에 엄격하게 검사한다."""

from __future__ import annotations

import argparse
import hashlib
import json
from collections import Counter
from dataclasses import dataclass
from pathlib import Path


EXPECTED_TEMPLATE = "aaa_core_stage_pixel_en_v1"
EXPECTED_ANNOTATION_SOURCE = "unity_oracle_core_stage_expert"
MAX_ORDER_NUMBER = 15
EXPECTED_STAGE_COUNTS = {
    "LOOK_AT_ORDER_MONITOR": 7,
    "LOOK_AT_SERVING_TRAY": 9,
    "PICKUP_SERVING_TRAY": 3,
}
EXPECTED_STAGE_ORDER = tuple(EXPECTED_STAGE_COUNTS)
FLOAT_TOLERANCE = 1e-5


@dataclass(frozen=True)
class EpisodeValidation:
    episode_dir: Path
    order_number: int | None
    errors: tuple[str, ...]

    @property
    def is_valid(self) -> bool:
        return not self.errors


def read_json(path: Path) -> dict:
    with path.open(encoding="utf-8") as stream:
        return json.load(stream)


def read_jsonl(path: Path) -> list[dict]:
    with path.open(encoding="utf-8") as stream:
        return [json.loads(line) for line in stream if line.strip()]


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def append_if(errors: list[str], condition: bool, message: str) -> None:
    if condition:
        errors.append(message)


def parse_order_number(manifest: dict, errors: list[str]) -> int | None:
    try:
        order_number = int(manifest.get("orderNumber", ""))
    except (TypeError, ValueError):
        errors.append("orderNumber가 정수가 아닙니다.")
        return None
    if order_number < 1:
        errors.append(f"orderNumber 범위 오류: {order_number}")
        return None
    return order_number


def validate_manifest_files(
    episode_dir: Path, manifest: dict, errors: list[str]
) -> None:
    entries = manifest.get("files")
    if not isinstance(entries, list) or not entries:
        errors.append("manifest.files가 비어 있습니다.")
        return

    for entry in entries:
        relative_path = entry.get("relativePath", "")
        file_path = episode_dir / relative_path
        if not relative_path or not file_path.is_file():
            errors.append(f"manifest 파일 누락: {relative_path!r}")
            continue
        actual_size = file_path.stat().st_size
        if actual_size != int(entry.get("byteLength", -1)):
            errors.append(f"파일 크기 불일치: {relative_path}")
        if sha256_file(file_path) != entry.get("sha256"):
            errors.append(f"SHA-256 불일치: {relative_path}")


def validate_stage_actions(steps: list[dict], errors: list[str]) -> None:
    action_steps = [step for step in steps if step.get("hasAction") is True]
    observed_order: list[str] = []
    counts: Counter[str] = Counter()
    interact_frames: list[tuple[str, float]] = []

    for step in action_steps:
        stage = step.get("taskStage", "")
        if not observed_order or observed_order[-1] != stage:
            observed_order.append(stage)
        counts[stage] += 1

        append_if(
            errors,
            step.get("normalizedInstruction") != "acquire serving tray",
            f"frame {step.get('frameIndex')}: 중립 지시문이 아닙니다.",
        )
        append_if(
            errors,
            step.get("vlmResult", "") != "",
            f"frame {step.get('frameIndex')}: VLM_RESULT가 비어 있지 않습니다.",
        )
        append_if(
            errors,
            step.get("annotationSource") != EXPECTED_ANNOTATION_SOURCE,
            f"frame {step.get('frameIndex')}: annotationSource 오류",
        )

        action = step.get("action") or {}
        forward = float(action.get("forward", 999.0))
        strafe = float(action.get("strafe", 999.0))
        pitch = float(action.get("pitch", 999.0))
        interact = float(action.get("interact", 999.0))
        append_if(
            errors,
            abs(forward) > FLOAT_TOLERANCE or abs(strafe) > FLOAT_TOLERANCE,
            f"frame {step.get('frameIndex')}: a0/a1 이동이 0이 아닙니다.",
        )
        interact_frames.append((stage, interact))

        if stage == "LOOK_AT_ORDER_MONITOR":
            append_if(
                errors,
                pitch < -FLOAT_TOLERANCE,
                f"frame {step.get('frameIndex')}: 모니터 단계 a3가 음수입니다.",
            )
        elif stage == "LOOK_AT_SERVING_TRAY":
            append_if(
                errors,
                pitch > FLOAT_TOLERANCE,
                f"frame {step.get('frameIndex')}: 트레이 단계 a3가 양수입니다.",
            )
        elif stage == "PICKUP_SERVING_TRAY":
            append_if(
                errors,
                abs(pitch) > FLOAT_TOLERANCE,
                f"frame {step.get('frameIndex')}: 픽업 단계 a3가 0이 아닙니다.",
            )

    append_if(
        errors,
        tuple(observed_order) != EXPECTED_STAGE_ORDER,
        f"FSM 단계 순서 오류: {observed_order}",
    )
    append_if(
        errors,
        dict(counts) != EXPECTED_STAGE_COUNTS,
        f"FSM 단계 프레임 수 오류: {dict(counts)}",
    )
    append_if(
        errors,
        not any(
            step.get("taskStage") == "LOOK_AT_ORDER_MONITOR"
            and float((step.get("action") or {}).get("pitch", 0.0))
            > FLOAT_TOLERANCE
            for step in action_steps
        ),
        "모니터를 올려 보는 양수 a3가 없습니다.",
    )
    append_if(
        errors,
        not any(
            step.get("taskStage") == "LOOK_AT_SERVING_TRAY"
            and float((step.get("action") or {}).get("pitch", 0.0))
            < -FLOAT_TOLERANCE
            for step in action_steps
        ),
        "트레이를 내려 보는 음수 a3가 없습니다.",
    )
    positive_interacts = [
        stage for stage, value in interact_frames if value > 0.5
    ]
    append_if(
        errors,
        positive_interacts != ["PICKUP_SERVING_TRAY"],
        f"a4 발화 계약 오류: {positive_interacts}",
    )


def validate_episode(episode_dir: Path) -> EpisodeValidation:
    errors: list[str] = []
    manifest_path = episode_dir / "manifest.json"
    steps_path = episode_dir / "steps.jsonl"
    if not manifest_path.is_file() or not steps_path.is_file():
        return EpisodeValidation(
            episode_dir, None, ("manifest.json 또는 steps.jsonl 누락",)
        )

    try:
        manifest = read_json(manifest_path)
        steps = read_jsonl(steps_path)
    except (OSError, json.JSONDecodeError) as exception:
        return EpisodeValidation(
            episode_dir, None, (f"JSON 읽기 실패: {exception}",)
        )

    order_number = parse_order_number(manifest, errors)
    append_if(errors, manifest.get("schemaVersion") != 3, "schemaVersion 오류")
    append_if(errors, manifest.get("taskType") != "serve", "taskType 오류")
    append_if(
        errors,
        manifest.get("normalizedInstruction") != "acquire serving tray",
        "manifest 중립 지시문 오류",
    )
    append_if(
        errors,
        manifest.get("instructionTemplateVersion") != EXPECTED_TEMPLATE,
        "instructionTemplateVersion 오류",
    )
    append_if(errors, manifest.get("success") is not True, "success=false")
    append_if(errors, manifest.get("validForBc") is not True, "validForBc=false")
    append_if(errors, manifest.get("isComplete") is not True, "isComplete=false")
    append_if(
        errors,
        not (manifest.get("integrity") or {}).get("isValid", False),
        "integrity.isValid=false",
    )
    append_if(
        errors,
        int(manifest.get("droppedFrameCount", -1)) != 0,
        "droppedFrameCount가 0이 아닙니다.",
    )
    append_if(
        errors,
        int(manifest.get("droppedTickCount", -1)) != 0,
        "droppedTickCount가 0이 아닙니다.",
    )
    append_if(
        errors,
        manifest.get("cameraStableId") != "teleop_first_person_camera",
        "1인칭 카메라 계약 오류",
    )
    append_if(
        errors,
        len(steps) != int(manifest.get("stepCount", -1)),
        "stepCount 불일치",
    )
    append_if(
        errors,
        int(manifest.get("stepCount", -1)) != 20,
        "AAA 표준 stepCount(20) 불일치",
    )
    append_if(
        errors,
        sum(step.get("hasAction") is True for step in steps)
        != int(manifest.get("actionCount", -1)),
        "actionCount 불일치",
    )
    append_if(
        errors,
        int(manifest.get("actionCount", -1)) != 19,
        "AAA 표준 actionCount(19) 불일치",
    )
    append_if(
        errors,
        any(
            step.get("frameIndex") != index
            for index, step in enumerate(steps)
        ),
        "frameIndex가 0부터 연속적이지 않습니다.",
    )
    append_if(
        errors,
        any(int(step.get("droppedTickCountBeforeStep", 0)) != 0 for step in steps),
        "step에 droppedTickCountBeforeStep이 있습니다.",
    )
    append_if(
        errors,
        not steps or steps[-1].get("isTerminalObservation") is not True,
        "마지막 terminal observation 누락",
    )
    if steps:
        append_if(
            errors,
            float((steps[-1].get("observation") or {}).get("handOccupied", 0.0))
            < 0.5,
            "종료 시 실제 손에 트레이가 없습니다.",
        )

    validate_manifest_files(episode_dir, manifest, errors)
    validate_stage_actions(steps, errors)
    return EpisodeValidation(episode_dir, order_number, tuple(errors))


def find_session_dirs(root: Path) -> list[Path]:
    sessions = [root] if (
        root.name.startswith("session_")
        and any(root.glob("episode_*/manifest.json"))
    ) else []
    sessions.extend(
        path
        for path in root.rglob("session_*")
        if path.is_dir() and any(path.glob("episode_*/manifest.json"))
    )
    return sorted(set(sessions))


def expected_cyclic_order_distribution(expected: int) -> dict[int, int]:
    """1번부터 15번까지 순환 수집했을 때의 정확한 번호별 목표를 반환한다."""
    base_count, remainder = divmod(expected, MAX_ORDER_NUMBER)
    return {
        order: base_count + (1 if order <= remainder else 0)
        for order in range(1, MAX_ORDER_NUMBER + 1)
    }


def validate_collection(
    root: Path,
    expected: int | None,
    expected_per_order: int | None,
    latest_session: bool,
) -> int:
    sessions = find_session_dirs(root)
    if not sessions:
        print(f"[AAA 검증 실패] 세션을 찾지 못했습니다: {root}")
        return 1
    if latest_session:
        sessions = [sessions[-1]]

    episode_dirs = sorted(
        episode
        for session in sessions
        for episode in session.glob("episode_*")
        if episode.is_dir()
    )
    results = [validate_episode(episode) for episode in episode_dirs]
    valid = [result for result in results if result.is_valid]
    invalid = [result for result in results if not result.is_valid]
    order_counts = Counter(result.order_number for result in valid)
    errors: list[str] = []

    if expected is not None and len(valid) != expected:
        errors.append(f"유효 에피소드 {len(valid)} != 목표 {expected}")
    if expected_per_order is not None:
        mismatches = {
            order: order_counts.get(order, 0)
            for order in range(1, MAX_ORDER_NUMBER + 1)
            if order_counts.get(order, 0) != expected_per_order
        }
        if mismatches:
            errors.append(
                f"번호별 목표 {expected_per_order}편 불일치: {mismatches}"
            )

    if expected is not None and expected_per_order is None:
        expected_distribution = expected_cyclic_order_distribution(expected)
        if dict(sorted(order_counts.items())) != expected_distribution:
            errors.append(
                f"{expected}편 번호 분포 불일치: "
                f"실제={dict(sorted(order_counts.items()))}, "
                f"기대={expected_distribution}"
            )

    print(f"[AAA 검증] 세션: {', '.join(path.name for path in sessions)}")
    print(
        f"[AAA 검증] 전체 {len(results)}편 / 유효 {len(valid)}편 / "
        f"무효 {len(invalid)}편"
    )
    print(f"[AAA 검증] 번호별 유효 편수: {dict(sorted(order_counts.items()))}")
    for result in invalid:
        print(
            f"[AAA 무효] {result.episode_dir}: "
            + " | ".join(result.errors)
        )
    for error in errors:
        print(f"[AAA 목표 실패] {error}")

    if invalid or errors:
        return 1
    print("[AAA 검증 통과] 이 세션은 LeRobot 변환 후보로 사용할 수 있습니다.")
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="AAA 핵심 3단계 원본 수집 세션 엄격 검증"
    )
    parser.add_argument("--root", required=True, type=Path)
    parser.add_argument("--expected", type=int)
    parser.add_argument("--expected-per-order", type=int)
    parser.add_argument(
        "--latest-session",
        action="store_true",
        help="root 아래 이름이 가장 최신인 session 하나만 검사합니다.",
    )
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    if not args.root.is_dir():
        print(f"[AAA 검증 실패] 경로가 없습니다: {args.root}")
        return 1
    if args.expected is not None and args.expected <= 0:
        print("[AAA 검증 실패] --expected는 양수여야 합니다.")
        return 1
    if args.expected_per_order is not None and args.expected_per_order <= 0:
        print("[AAA 검증 실패] --expected-per-order는 양수여야 합니다.")
        return 1
    return validate_collection(
        args.root,
        args.expected,
        args.expected_per_order,
        args.latest_session,
    )


if __name__ == "__main__":
    raise SystemExit(main())
