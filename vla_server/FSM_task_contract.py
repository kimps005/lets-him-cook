"""1인칭 VLM+FSM+VLA 작업 문자열과 레거시 녹화 재라벨링 계약.

기존 녹화 파일은 수정하지 않는다. ``convert_to_lerobot_FSM.py``가 스텝을
메모리에서 복제한 뒤 이 모듈로 재라벨링한다. 학습과 추론은 반드시 같은
``TASK_STAGE``/``VLM_RESULT`` 문자열을 사용해야 한다.

레거시 트레이 수거분은 실제로 저장된 근거만 사용한다.

* 빈 트레이: ``candidateOracle``의 visible/center/isEmpty/canCollect
* 반납 장소: ``targetVisible``과 ``hint=center``
* 상호작용: 스텝의 성공한 pickup/return_tray 결과

근거가 없는 부정 판정은 만들지 않는다. 즉 기존 데이터에서는 확정할 수 없는
화면을 ``TARGET_UNCLEAR``로 두며, ``TARGET_NOT_CONFIRMED``는 향후 실제 VLM 또는
Unity 녹화용 oracle이 기록한 경우에만 사용한다.
"""

from __future__ import annotations

import copy
import re
from collections.abc import Iterable


RESULT_CONFIRMED = "TARGET_CONFIRMED"
RESULT_NOT_CONFIRMED = "TARGET_NOT_CONFIRMED"
RESULT_UNCLEAR = "TARGET_UNCLEAR"
VLM_RESULTS = frozenset(
    {RESULT_CONFIRMED, RESULT_NOT_CONFIRMED, RESULT_UNCLEAR}
)

SERVE_STAGES = frozenset(
    {
        "ACQUIRE_SERVING_TRAY",
        "SEARCH_CUSTOMER",
        "CHECK_NUMBER",
        "TARGET_CONFIRMED",
        "APPROACH_CUSTOMER",
        "SERVE",
        "RECHECK_TARGET",
        "DONE",
    }
)

COLLECT_STAGES = frozenset(
    {
        "SEARCH_EMPTY_TRAY",
        "CHECK_EMPTY_TRAY",
        "APPROACH_EMPTY_TRAY",
        "RECHECK_EMPTY_TRAY",
        "SEARCH_TRAY_STATION",
        "CHECK_TRAY_STATION",
        "RETURN_TRAY",
        "RECHECK_TRAY_STATION",
        "DONE",
    }
)

# Unity ``FirstPersonFSMTaskStateMachine``가 실제로 만들 수 있는 조합만 허용한다.
# 단계 이름과 결과가 각각 유효하더라도 CHECK+CONFIRMED처럼 런타임에 존재하지 않는
# 조합이면 학습 문자열과 추론 문자열이 달라지므로 변환 시점에 즉시 실패시킨다.
ALLOWED_STAGE_RESULTS = {
    "ACQUIRE_SERVING_TRAY": frozenset({RESULT_UNCLEAR}),
    "SEARCH_CUSTOMER": frozenset({RESULT_UNCLEAR, RESULT_NOT_CONFIRMED}),
    "CHECK_NUMBER": frozenset({RESULT_UNCLEAR}),
    "TARGET_CONFIRMED": frozenset({RESULT_CONFIRMED}),
    "APPROACH_CUSTOMER": frozenset({RESULT_CONFIRMED}),
    "SERVE": frozenset({RESULT_CONFIRMED}),
    "RECHECK_TARGET": frozenset({RESULT_UNCLEAR}),
    # 레거시 수거 300편에는 TARGET_NOT_CONFIRMED가 없다. 실제 VLM의 부정 판정은
    # Unity FSM에서 TARGET_UNCLEAR로 정규화하므로 학습/추론 계약도 그 한 값만 허용한다.
    "SEARCH_EMPTY_TRAY": frozenset({RESULT_UNCLEAR}),
    "CHECK_EMPTY_TRAY": frozenset({RESULT_UNCLEAR}),
    "APPROACH_EMPTY_TRAY": frozenset({RESULT_CONFIRMED}),
    "RECHECK_EMPTY_TRAY": frozenset({RESULT_UNCLEAR}),
    "SEARCH_TRAY_STATION": frozenset({RESULT_UNCLEAR}),
    "CHECK_TRAY_STATION": frozenset({RESULT_UNCLEAR}),
    "RETURN_TRAY": frozenset({RESULT_CONFIRMED}),
    "RECHECK_TRAY_STATION": frozenset({RESULT_UNCLEAR}),
    "DONE": frozenset({RESULT_CONFIRMED}),
}

TASK_STAGE_PATTERN = re.compile(r"\s+TASK_STAGE=\S+")
VLM_RESULT_PATTERN = re.compile(r"\s+VLM_RESULT=\S+")


def normalize_token(value: object) -> str:
    """FSM/VLM 토큰을 모델 문자열의 대문자 snake case로 정규화한다."""
    if not isinstance(value, str):
        return ""
    return re.sub(r"[^A-Z0-9]+", "_", value.strip().upper()).strip("_")


def strip_fsm_suffix(instruction: str) -> str:
    """이미 붙은 FSM 접미사를 제거해 단계 갱신 시 중복을 막는다."""
    value = TASK_STAGE_PATTERN.sub("", instruction.strip())
    value = VLM_RESULT_PATTERN.sub("", value)
    return value.strip()


def compose_fsm_task(instruction: str, stage: str, vlm_result: str) -> str:
    """문서의 최종 X-VLA 입력 문자열을 만든다."""
    base = strip_fsm_suffix(instruction)
    normalized_stage = normalize_token(stage)
    normalized_result = normalize_token(vlm_result)
    if not base:
        raise ValueError("FSM 작업 명령은 비어 있을 수 없습니다.")
    if normalized_stage not in SERVE_STAGES | COLLECT_STAGES:
        raise ValueError(f"지원하지 않는 FSM 단계입니다: {normalized_stage or stage!r}")
    if normalized_result not in VLM_RESULTS:
        raise ValueError(
            f"지원하지 않는 VLM 결과입니다: {normalized_result or vlm_result!r}"
        )
    validate_stage_result(normalized_stage, normalized_result)
    if base.startswith("serve customer "):
        if normalized_stage not in SERVE_STAGES:
            raise ValueError(f"서빙 명령에 수거 단계가 들어갔습니다: {normalized_stage}")
    elif base == "collect and return the tray":
        if normalized_stage not in COLLECT_STAGES:
            raise ValueError(f"수거 명령에 서빙 단계가 들어갔습니다: {normalized_stage}")
    else:
        raise ValueError(f"지원하지 않는 FSM 기본 명령입니다: {base!r}")
    return (
        f"{base} TASK_STAGE={normalized_stage} "
        f"VLM_RESULT={normalized_result}"
    )


def validate_stage_result(stage: str, vlm_result: str) -> None:
    """Unity FSM이 생성 가능한 단계/판정 조합인지 검증한다."""
    normalized_stage = normalize_token(stage)
    normalized_result = normalize_token(vlm_result)
    allowed = ALLOWED_STAGE_RESULTS.get(normalized_stage)
    if allowed is None:
        raise ValueError(f"지원하지 않는 FSM 단계입니다: {normalized_stage or stage!r}")
    if normalized_result not in allowed:
        raise ValueError(
            "Unity FSM에서 만들 수 없는 단계/판정 조합입니다: "
            f"{normalized_stage}+{normalized_result or vlm_result!r} "
            f"(허용: {sorted(allowed)})"
        )


def parse_fsm_task(instruction: str) -> tuple[str, str, str]:
    """추론 요청의 FSM 계약을 검증하고 (기본 명령, 단계, 결과)를 반환한다."""
    stage_match = re.search(r"(?:^|\s)TASK_STAGE=(\S+)", instruction)
    result_match = re.search(r"(?:^|\s)VLM_RESULT=(\S+)", instruction)
    if stage_match is None or result_match is None:
        raise ValueError(
            "FSM 모델 요청에는 TASK_STAGE와 VLM_RESULT가 모두 필요합니다."
        )
    stage = normalize_token(stage_match.group(1))
    result = normalize_token(result_match.group(1))
    base = strip_fsm_suffix(instruction)
    # compose_fsm_task의 검증을 단일 출처로 사용한다.
    compose_fsm_task(base, stage, result)
    return base, stage, result


def _interaction(step: dict) -> tuple[str, bool]:
    interaction = step.get("interaction") or {}
    kind = normalize_token(interaction.get("interactionType")).lower()
    return kind, bool(interaction.get("succeeded"))


def _has_centered_collectible_tray(step: dict) -> bool:
    for candidate in step.get("candidateOracle") or []:
        if (
            candidate.get("visible") is True
            and normalize_token(candidate.get("screenDirection")) == "CENTER"
            and candidate.get("isEmpty") is True
            and candidate.get("canCollect") is True
        ):
            return True
    return False


def _has_centered_tray_station(step: dict) -> bool:
    return (
        step.get("targetVisible") is True
        and normalize_token(step.get("hint")) == "CENTER"
    )


def _successful_event_frames(events: Iterable[dict], event_type: str) -> set[int]:
    return {
        int(event["frameIndex"])
        for event in events
        if event.get("eventType") == event_type
        and event.get("succeeded") is True
        and isinstance(event.get("frameIndex"), int)
    }


def _relabel_serve(steps: list[dict], events: list[dict], success: bool) -> None:
    successful_serve_frames = _successful_event_frames(
        events, "interaction_serve"
    )
    legacy_stage_map = {
        "ACQUIRE_SERVING_TRAY": "ACQUIRE_SERVING_TRAY",
        "APPROACH_TARGET_CUSTOMER": "APPROACH_CUSTOMER",
        "AWAIT_GAMEPLAY_CONFIRMATION": "SERVE",
        "TERMINAL": "DONE",
    }

    # 일부 성공 녹화는 레코더가 마지막 상호작용 프레임까지 SEARCH/RECHECK를
    # 저장했다. 원본을 다시 찍을 수 없으므로 성공 이벤트 직전의 짧은 행동 구간만
    # Unity FSM의 실제 순서(CHECK -> TARGET_CONFIRMED -> APPROACH -> SERVE)로 복구한다.
    # 이미 APPROACH/TARGET 경로가 기록된 정상 에피소드는 전혀 바꾸지 않는다.
    repaired: dict[int, tuple[str, str]] = {}
    action_indices = [
        index for index, step in enumerate(steps) if step.get("hasAction", False)
    ]
    index_by_frame = {
        step.get("frameIndex"): index for index, step in enumerate(steps)
    }
    for event_frame in sorted(successful_serve_frames):
        event_index = index_by_frame.get(event_frame)
        if event_index is None:
            continue
        previous_actions = [index for index in action_indices if index < event_index]
        previous_stage = ""
        if previous_actions:
            previous_stage = normalize_token(steps[previous_actions[-1]].get("taskStage"))
            previous_stage = legacy_stage_map.get(previous_stage, previous_stage)
        if previous_stage in {"TARGET_CONFIRMED", "APPROACH_CUSTOMER", "SERVE"}:
            continue

        window = previous_actions[-7:]
        if window:
            check_stage = (
                "RECHECK_TARGET"
                if previous_stage == "RECHECK_TARGET"
                else "CHECK_NUMBER"
            )
            repaired[window[0]] = (check_stage, RESULT_UNCLEAR)
        if len(window) >= 2:
            repaired[window[1]] = ("TARGET_CONFIRMED", RESULT_CONFIRMED)
            for index in window[2:]:
                repaired[index] = ("APPROACH_CUSTOMER", RESULT_CONFIRMED)
        elif len(window) == 1:
            repaired[window[0]] = ("TARGET_CONFIRMED", RESULT_CONFIRMED)

    for step_index, step in enumerate(steps):
        frame_index = step.get("frameIndex")
        stage = normalize_token(step.get("taskStage"))
        stage = legacy_stage_map.get(stage, stage)
        result = normalize_token(step.get("vlmResult"))

        if step_index in repaired:
            stage, result = repaired[step_index]
        elif frame_index in successful_serve_frames:
            # 레코더는 행동 적용 직전 단계를 저장한다. 실제 성공 serve 이벤트가
            # 같은 프레임에 있으므로 이 프레임의 행동 조건은 SERVE가 맞다.
            stage = "SERVE"
            result = RESULT_CONFIRMED
        elif step.get("isTerminalObservation") and success:
            stage = "DONE"
            result = RESULT_CONFIRMED

        if stage not in SERVE_STAGES:
            raise ValueError(
                f"서빙 frame={frame_index}의 FSM 단계를 해석할 수 없습니다: {stage!r}"
            )
        if result not in VLM_RESULTS:
            result = (
                RESULT_CONFIRMED
                if stage in {"TARGET_CONFIRMED", "APPROACH_CUSTOMER", "SERVE", "DONE"}
                else RESULT_UNCLEAR
            )
        validate_stage_result(stage, result)
        step["taskStage"] = stage
        step["vlmResult"] = result


def _relabel_collect(steps: list[dict], events: list[dict], success: bool) -> None:
    successful_pickup_frames = _successful_event_frames(
        events, "interaction_pickup"
    )
    successful_return_frames = _successful_event_frames(
        events, "interaction_return_tray"
    )
    tray_confirmed = False
    tray_check_pending = False
    tray_needs_recheck = False
    station_confirmed = False
    station_check_pending = False
    station_needs_recheck = False

    for step in steps:
        frame_index = step.get("frameIndex")
        explicit_stage = normalize_token(step.get("taskStage"))
        explicit_result = normalize_token(step.get("vlmResult"))

        # 향후 새 FSM 레코더가 완전한 라벨을 저장하면 그대로 보존한다.
        if explicit_stage in COLLECT_STAGES and explicit_result in VLM_RESULTS:
            validate_stage_result(explicit_stage, explicit_result)
            continue

        interaction_kind, interaction_succeeded = _interaction(step)
        pickup_succeeded = (
            frame_index in successful_pickup_frames
            or (interaction_kind == "pickup" and interaction_succeeded)
        )
        return_succeeded = (
            frame_index in successful_return_frames
            or (interaction_kind == "return_tray" and interaction_succeeded)
        )

        if step.get("isTerminalObservation") and success:
            stage, result = "DONE", RESULT_CONFIRMED
        elif explicit_stage in {"RETURN_RESOLVED_TRAY", "TERMINAL"} or step.get(
            "targetLocked"
        ):
            centered = _has_centered_tray_station(step)
            if return_succeeded:
                stage, result = "RETURN_TRAY", RESULT_CONFIRMED
            elif centered and not station_confirmed and not station_check_pending:
                stage = (
                    "RECHECK_TRAY_STATION"
                    if station_needs_recheck
                    else "CHECK_TRAY_STATION"
                )
                result = RESULT_UNCLEAR
                station_check_pending = True
            elif centered and not station_confirmed:
                stage, result = "RETURN_TRAY", RESULT_CONFIRMED
                station_confirmed = True
                station_check_pending = False
                station_needs_recheck = False
            elif centered:
                stage, result = "RETURN_TRAY", RESULT_CONFIRMED
            elif station_confirmed:
                stage, result = "RECHECK_TRAY_STATION", RESULT_UNCLEAR
                station_confirmed = False
                station_check_pending = False
                station_needs_recheck = True
            elif station_check_pending:
                stage, result = "RECHECK_TRAY_STATION", RESULT_UNCLEAR
                station_check_pending = False
                station_needs_recheck = True
            else:
                stage, result = "SEARCH_TRAY_STATION", RESULT_UNCLEAR
        else:
            centered = _has_centered_collectible_tray(step)
            if pickup_succeeded:
                stage, result = "APPROACH_EMPTY_TRAY", RESULT_CONFIRMED
                tray_confirmed = True
            elif centered and not tray_confirmed and not tray_check_pending:
                stage = (
                    "RECHECK_EMPTY_TRAY"
                    if tray_needs_recheck
                    else "CHECK_EMPTY_TRAY"
                )
                result = RESULT_UNCLEAR
                tray_check_pending = True
            elif centered and not tray_confirmed:
                stage, result = "APPROACH_EMPTY_TRAY", RESULT_CONFIRMED
                tray_confirmed = True
                tray_check_pending = False
                tray_needs_recheck = False
            elif centered:
                stage, result = "APPROACH_EMPTY_TRAY", RESULT_CONFIRMED
            elif tray_confirmed:
                stage, result = "RECHECK_EMPTY_TRAY", RESULT_UNCLEAR
                tray_confirmed = False
                tray_check_pending = False
                tray_needs_recheck = True
            elif tray_check_pending:
                stage, result = "RECHECK_EMPTY_TRAY", RESULT_UNCLEAR
                tray_check_pending = False
                tray_needs_recheck = True
            else:
                stage, result = "SEARCH_EMPTY_TRAY", RESULT_UNCLEAR

        validate_stage_result(stage, result)
        step["taskStage"] = stage
        step["vlmResult"] = result


def relabel_fsm_steps(
    manifest: dict, steps: list[dict], events: list[dict]
) -> list[dict]:
    """원본을 건드리지 않고 FSM 학습용 스텝 복사본을 반환한다."""
    relabeled = copy.deepcopy(steps)
    task_type = normalize_token(manifest.get("taskType")).lower()
    success = manifest.get("success") is True
    if task_type == "serve":
        _relabel_serve(relabeled, events, success)
    elif task_type == "collect_and_return_tray":
        _relabel_collect(relabeled, events, success)
    else:
        raise ValueError(f"지원하지 않는 FSM taskType입니다: {task_type!r}")
    return relabeled


def compose_step_task(manifest: dict, step: dict) -> str:
    """재라벨링된 스텝 하나를 모델 입력 문자열로 변환한다."""
    return compose_fsm_task(
        manifest["normalizedInstruction"],
        step.get("taskStage", ""),
        step.get("vlmResult", ""),
    )
