import copy
import re
from typing import Iterable

# FSM 상태/결과 문자열 상수
RESULT_CONFIRMED = "TARGET_CONFIRMED"
RESULT_UNCLEAR = "TARGET_UNCLEAR"

VLM_RESULTS = frozenset({RESULT_CONFIRMED, RESULT_UNCLEAR, ""})

# 기존 서빙 계약의 FSM 단계 어휘
SERVE_STAGES = frozenset(
    {
        "LOOK_AT_ORDER_MONITOR",
        "LOOK_AT_SERVING_TRAY",
        "PICKUP_SERVING_TRAY",
        "SEARCH_CUSTOMER",
        "APPROACH_CUSTOMER",
        "SERVE",
        "RECHECK_TARGET",
        "DONE",
    }
)

# 기존 서빙 계약에서 단계별 기대되는 고정 지시문
SERVE_INSTRUCTION_BY_STAGE = {
    "LOOK_AT_ORDER_MONITOR": "look at order monitor",
    "LOOK_AT_SERVING_TRAY": "acquire serving tray",
    "PICKUP_SERVING_TRAY": "acquire serving tray",
    "APPROACH_CUSTOMER": "serve customer",
    "SERVE": "serve customer",
    "RECHECK_TARGET": "serve customer",
}

# 기존 수거 계약의 FSM 단계 어휘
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

TASK_STAGE_PATTERN = re.compile(r"\s+TASK_STAGE=\S+")
VLM_RESULT_PATTERN = re.compile(r"\s+VLM_RESULT=\S+")

# 픽셀 계약(2026-08-12, 서빙 재라벨링 A안)의 단계 어휘 — 판정 축(VLM_RESULT)이 없고,
# 단계 경계는 판정이 아니라 객관적 게임 이벤트(트레이 획득·서빙 성공)로만 갈린다.
# 배경: 판정 토큰이 지시문에 있으면 모델이 배지 픽셀 대신 토큰에 복종한다
# (2026-08-12 판별 불일치 실험 — 데코이 발화 25회로 실증).
PIXEL_SERVE_STAGES = frozenset(
    {
        "ACQUIRE_SERVING_TRAY",
        "LOOK_AT_ORDER_MONITOR",
        "LOOK_AT_SERVING_TRAY",
        "PICKUP_SERVING_TRAY",
        "SEARCH_CUSTOMER",
        "DONE",
    }
)

# 최종 서빙 계약의 기본 지시문. 픽업 전에는 주문 번호를 절대 노출하지 않고,
# 외부 VLM이 읽어 FSM 메모리에 저장한 번호를 SEARCH_CUSTOMER부터 주입한다.
FINAL_ROBOT_TYPE = "unity_first_person_FSM_external_order_memory_pixel"
FINAL_MONITOR_INSTRUCTION = "look at order monitor"
FINAL_TRAY_INSTRUCTION = "acquire serving tray"
FINAL_SERVE_STAGES = frozenset(
    {
        "LOOK_AT_ORDER_MONITOR",
        "LOOK_AT_SERVING_TRAY",
        "PICKUP_SERVING_TRAY",
        "SEARCH_CUSTOMER",
    }
)
SERVE_CUSTOMER_PATTERN = re.compile(r"^serve customer ([1-9][0-9]*)$")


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
    if normalized_stage in SERVE_INSTRUCTION_BY_STAGE:
        if base.lower() != SERVE_INSTRUCTION_BY_STAGE[normalized_stage]:
            raise ValueError("서빙 초기 단계의 지시문이 올바르지 않습니다.")
    elif normalized_stage == "SEARCH_CUSTOMER":
        if SERVE_CUSTOMER_PATTERN.fullmatch(base.lower()) is None:
            raise ValueError(
                "SEARCH_CUSTOMER 단계에서만 'serve customer N'(N=1~15)을 허용합니다."
            )
    return (
        f"{base} TASK_STAGE={normalized_stage} "
        f"VLM_RESULT={normalized_result}"
    )


def compose_pixel_task(instruction: str, stage: str) -> str:
    """판정 토큰이 없는 최종 서빙 픽셀 계약(판정 축 없음)의 X-VLA 입력 문자열을 만든다."""
    base = strip_fsm_suffix(instruction)
    normalized_stage = normalize_token(stage)
    if not base:
        raise ValueError("FSM 작업 명령은 비어 있을 수 없습니다.")
    if normalized_stage not in PIXEL_SERVE_STAGES:
        raise ValueError(
            f"픽셀 계약이 지원하지 않는 단계입니다: {normalized_stage or stage!r}"
        )

    if normalized_stage == "LOOK_AT_ORDER_MONITOR":
        if base.lower() != FINAL_MONITOR_INSTRUCTION:
            raise ValueError("모니터 단계의 픽셀 지시문이 올바르지 않습니다.")
    elif normalized_stage in {"LOOK_AT_SERVING_TRAY", "PICKUP_SERVING_TRAY"}:
        if base.lower() != FINAL_TRAY_INSTRUCTION:
            raise ValueError("트레이 단계의 픽셀 지시문이 올바르지 않습니다.")
    elif normalized_stage == "SEARCH_CUSTOMER":
        if SERVE_CUSTOMER_PATTERN.fullmatch(base.lower()) is None:
            raise ValueError(
                "SEARCH_CUSTOMER 단계에서는 'serve customer N'(N=1~15)만 허용합니다."
            )
    elif normalized_stage == "ACQUIRE_SERVING_TRAY":
        if base.lower() != FINAL_TRAY_INSTRUCTION:
            raise ValueError("호환 픽업 단계의 픽셀 지시문이 올바르지 않습니다.")

    return f"{base} TASK_STAGE={normalized_stage}"


def compose_final_serve_task(stage: str, order_number: int | None = None) -> str:
    """외부 주문번호 메모리를 사용하는 최종 서빙 지시문을 만든다.

    LOOK/TRAY/PICKUP 단계는 번호 없는 중립 지시문만 허용한다. 실제 트레이 픽업이
    성공한 뒤의 SEARCH_CUSTOMER에서만 FSM 메모리의 양수 주문 번호를 주입한다.
    """
    normalized_stage = normalize_token(stage)
    if normalized_stage not in FINAL_SERVE_STAGES:
        raise ValueError(f"최종 서빙 계약에 없는 단계입니다: {normalized_stage or stage!r}")

    if normalized_stage == "LOOK_AT_ORDER_MONITOR":
        if order_number is not None:
            raise ValueError("모니터 단계에는 주문 번호를 전달할 수 없습니다.")
        instruction = FINAL_MONITOR_INSTRUCTION
    elif normalized_stage in {"LOOK_AT_SERVING_TRAY", "PICKUP_SERVING_TRAY"}:
        if order_number is not None:
            raise ValueError("트레이 단계에는 주문 번호를 전달할 수 없습니다.")
        instruction = FINAL_TRAY_INSTRUCTION
    else:
        if (
            isinstance(order_number, bool)
            or not isinstance(order_number, int)
            or order_number < 1
            or order_number > 15
        ):
            raise ValueError("고객 탐색 단계에는 외부 FSM의 1~15 주문 번호가 필요합니다.")
        instruction = f"serve customer {order_number}"

    return compose_pixel_task(instruction, normalized_stage)


def parse_final_serve_task(instruction: str) -> tuple[str, int | None]:
    """최종 서빙 지시문을 검증하고 (단계, 저장된 주문 번호)를 반환한다."""
    base, stage, result = parse_fsm_task(instruction)
    if result:
        raise ValueError("최종 서빙 픽셀 계약에는 VLM_RESULT를 넣을 수 없습니다.")
    if stage not in FINAL_SERVE_STAGES:
        raise ValueError(f"최종 서빙 계약에 없는 단계입니다: {stage}")

    if stage == "LOOK_AT_ORDER_MONITOR":
        expected = compose_final_serve_task(stage)
        order_number = None
    elif stage in {"LOOK_AT_SERVING_TRAY", "PICKUP_SERVING_TRAY"}:
        expected = compose_final_serve_task(stage)
        order_number = None
    else:
        match = SERVE_CUSTOMER_PATTERN.fullmatch(base.lower())
        if match is None:
            raise ValueError("SEARCH_CUSTOMER에는 'serve customer N' 지시문이 필요합니다.")
        order_number = int(match.group(1))
        expected = compose_final_serve_task(stage, order_number)

    if instruction.strip() != expected:
        raise ValueError(f"최종 서빙 지시문 계약이 일치하지 않습니다: {instruction!r}")
    return stage, order_number


def parse_fsm_task(instruction: str) -> tuple[str, str, str]:
    """두 FSM 계약을 검증하고 (기본 명령, 단계, 결과)를 반환한다.

    두 계약을 모두 받는다: ① 기존 `TASK_STAGE + VLM_RESULT` ② 픽셀 계약
    기존 수거/서빙 계약은 TASK_STAGE와 VLM_RESULT를 모두 사용하며, 최종 서빙
    픽셀 계약은 TASK_STAGE만 사용한다. 이 경우 결과 문자열은 빈 값이다.
    """
    stage_match = re.search(r"(?:^|\s)TASK_STAGE=(\S+)", instruction)
    result_match = re.search(r"(?:^|\s)VLM_RESULT=(\S+)", instruction)
    if stage_match is None:
        raise ValueError("FSM 모델 요청에는 TASK_STAGE가 필요합니다.")
    stage = normalize_token(stage_match.group(1))
    base = strip_fsm_suffix(instruction)
    if result_match is None:
        # 최종 서빙 픽셀 계약은 VLM_RESULT가 없는 별도 언어다.
        compose_pixel_task(base, stage)
        return base, stage, ""

    result = normalize_token(result_match.group(1))
    # 기존 결과 기반 계약은 기존 검증 경로를 그대로 사용한다.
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
        "ACQUIRE_SERVING_TRAY": "LOOK_AT_SERVING_TRAY",
        "APPROACH_TARGET_CUSTOMER": "SEARCH_CUSTOMER",
        "AWAIT_GAMEPLAY_CONFIRMATION": "SEARCH_CUSTOMER",
        "TERMINAL": "DONE",
    }

    for step in steps:
        frame_index = step.get("frameIndex")
        stage = normalize_token(step.get("taskStage"))
        stage = legacy_stage_map.get(stage, stage)
        result = normalize_token(step.get("vlmResult"))

        if frame_index in successful_serve_frames:
            # 레코더는 행동 적용 직전 단계를 저장한다. 실제 성공 serve 이벤트가
            # 같은 프레임에 있으므로 이 프레임의 행동 조건은 SERVE가 맞다.
            stage = "SEARCH_CUSTOMER"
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
        step["taskStage"] = stage
        step["vlmResult"] = result


def _relabel_serve_pixel(
    steps: list[dict], events: list[dict], success: bool
) -> None:
    """서빙 픽셀 재라벨링: 판정 토큰을 제거하고 객관적 이벤트만 사용한다.

    라벨러가 게임 정답으로 채운 판정 토큰(CONFIRMED/NOT_CONFIRMED)은 정답 누수라
    모델이 배지 픽셀 대신 토큰에 복종하게 만든다. 여기서는 그 축을 통째로 제거해,
    "틀린 배지 → 지나감 / 맞는 배지 → 접근·발화"의 차이를 픽셀만이 설명하게 한다.
    단계 경계는 판정과 무관한 사건 둘뿐이다: 트레이 획득, 에피소드 종료.
    """
    pickup_frames = _successful_event_frames(events, "interaction_pickup")
    acquired = False
    for step in steps:
        frame_index = step.get("frameIndex")
        if step.get("isTerminalObservation") and success:
            stage = "DONE"
        elif acquired:
            stage = "SEARCH_CUSTOMER"
        else:
            # 레거시 픽셀 녹화에는 모니터 응시/트레이 응시가 합쳐진
            # ACQUIRE_SERVING_TRAY 단계로 남아 있을 수 있다.
            stage = "ACQUIRE_SERVING_TRAY"

        # 픽업 성공 프레임 자체는 ACQUIRE로 남긴다 — 레코더가 행동 적용 직전 단계를
        # 저장하므로, 그 프레임의 행동 조건은 아직 '집기'다 (_relabel_serve의 SERVE
        # 프레임 처리와 같은 규약). 다음 프레임부터 SEARCH_CUSTOMER.
        interaction_kind, interaction_succeeded = _interaction(step)
        if not acquired and (
            frame_index in pickup_frames
            or (interaction_kind == "pickup" and interaction_succeeded)
        ):
            acquired = True

        if stage not in PIXEL_SERVE_STAGES:
            raise ValueError(
                f"서빙 픽셀 frame={frame_index}의 단계가 계약 밖입니다: {stage!r}"
            )
        step["taskStage"] = stage
        step["vlmResult"] = ""


def _relabel_collect(steps: list[dict], events: list[dict], success: bool) -> None:
    successful_pickup_frames = _successful_event_frames(
        events, "interaction_pickup"
    )
    successful_return_frames = _successful_event_frames(
        events, "interaction_return_tray"
    )
    tray_confirmed = False
    station_confirmed = False

    for step in steps:
        frame_index = step.get("frameIndex")
        explicit_stage = normalize_token(step.get("taskStage"))
        explicit_result = normalize_token(step.get("vlmResult"))

        # 향후 새 FSM 레코더가 완전한 라벨을 저장하면 그대로 보존한다.
        if explicit_stage in COLLECT_STAGES and explicit_result in VLM_RESULTS:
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
            elif centered and not station_confirmed:
                stage, result = "CHECK_TRAY_STATION", RESULT_CONFIRMED
                station_confirmed = True
            elif centered:
                stage, result = "RETURN_TRAY", RESULT_CONFIRMED
            elif station_confirmed:
                stage, result = "RECHECK_TRAY_STATION", RESULT_UNCLEAR
                station_confirmed = False
            else:
                stage, result = "SEARCH_TRAY_STATION", RESULT_UNCLEAR
        else:
            centered = _has_centered_collectible_tray(step)
            if pickup_succeeded:
                stage, result = "APPROACH_EMPTY_TRAY", RESULT_CONFIRMED
                tray_confirmed = True
            elif centered and not tray_confirmed:
                stage, result = "CHECK_EMPTY_TRAY", RESULT_CONFIRMED
                tray_confirmed = True
            elif centered:
                stage, result = "APPROACH_EMPTY_TRAY", RESULT_CONFIRMED
            elif tray_confirmed:
                stage, result = "RECHECK_EMPTY_TRAY", RESULT_UNCLEAR
                tray_confirmed = False
            else:
                stage, result = "SEARCH_EMPTY_TRAY", RESULT_UNCLEAR

        step["taskStage"] = stage
        step["vlmResult"] = result


def relabel_fsm_steps(
    manifest: dict,
    steps: list[dict],
    events: list[dict],
    serve_pixel: bool = False,
) -> list[dict]:
    """원본을 건드리지 않고 FSM 학습용 스텝 복사본을 반환한다.

    serve_pixel=True면 서빙 과제를 픽셀 계약(A안, 판정 축 제거)으로 재라벨한다.
    수거 과제는 배지 판독과 무관하므로 어느 모드든 기존 계약을 유지한다.
    """
    relabeled = copy.deepcopy(steps)
    task_type = normalize_token(manifest.get("taskType")).lower()
    success = manifest.get("success") is True
    if task_type == "serve":
        if serve_pixel:
            _relabel_serve_pixel(relabeled, events, success)
        else:
            _relabel_serve(relabeled, events, success)
    elif task_type == "collect_and_return_tray":
        _relabel_collect(relabeled, events, success)
    else:
        raise ValueError(f"지원하지 않는 FSM taskType입니다: {task_type!r}")
    return relabeled


def compose_step_task(manifest: dict, step: dict) -> str:
    """재라벨링된 스텝 하나를 모델 입력 문자열로 변환한다.

    vlmResult가 빈 문자열이면 픽셀 계약(판정 축 없음)으로 분기한다 —
    _relabel_serve_pixel만 빈 값을 만들므로 기존 경로의 동작은 변하지 않는다.
    """
    if step.get("vlmResult", "") == "" and step.get("taskStage"):
        return compose_pixel_task(
            manifest["normalizedInstruction"],
            step["taskStage"],
        )
    return compose_fsm_task(
        manifest["normalizedInstruction"],
        step.get("taskStage", ""),
        step.get("vlmResult", ""),
    )
