"""최종 서빙 FSM 체크포인트(unity_serve5_final) 전용 서버 진입점.

새 체크포인트 `TeamMechu/xvla-FSM-final-1110-30k`의 config에는
``action_mode="unity_serve5_final"``이 박혀 있는데, 이 이름은 학습(Modal) 쪽에서만
등록됐고 로컬 `unity_action_space.py`에는 ``unity_serve5``만 있다. 그대로 로드하면
``build_action_space``가 KeyError로 죽는다.

config 실측 대조 결과 행동 계약은 동일하다(실행 5채널 + 패딩 20, interact 시그모이드).
이름 차이는 학습 손실 설정(pos_weight 71.7, 단계 경계 마스킹)을 구분하려는 것으로,
그 설정들은 **학습 전용**이라 추론 경로(postprocess)에는 영향이 없다. 따라서 추론에서는
기존 클래스를 새 이름의 **별칭**으로 등록하면 충분하다.

기존 `serve_xvla_FSM.py`/`unity_action_space.py`는 수정하지 않고, 별칭 등록 후
서버 main에 그대로 위임한다.
"""

from __future__ import annotations

import serve_xvla_FSM
from unity_action_space import ACTION_MODE_NAME, register_unity_action_space

FINAL_ACTION_MODE_NAME = "unity_serve5_final"


def register_final_action_space_alias() -> None:
    """`unity_serve5_final`을 기존 `unity_serve5` 클래스의 별칭으로 등록한다. 멱등."""
    from lerobot.policies.xvla.action_hub import ACTION_REGISTRY

    # 원본 등록이 선행돼야 한다 — load_policy도 내부에서 부르지만 별칭은 그 전에 필요하다.
    register_unity_action_space()
    if FINAL_ACTION_MODE_NAME not in ACTION_REGISTRY:
        # register_action 데코레이터는 cls.name을 덮어쓰므로 별칭은 dict에 직접 넣는다.
        ACTION_REGISTRY[FINAL_ACTION_MODE_NAME] = ACTION_REGISTRY[ACTION_MODE_NAME]


def patch_state_pitch_sign() -> None:
    """상태 5번 채널(camera_pitch)의 부호를 학습 규약에 맞춘다. 멱등.

    Unity 클라이언트는 구 규약(vla_spec §1.2.2, 양수=아래)으로 보내지만, 최종
    데이터셋 실측은 양수=위다(모니터 응시 +13~+44, 트레이 응시 -31). 부호가 뒤집힌
    상태로는 모델이 시선 스윙 방향을 반대로 판단한다(2026-08-14 리허설 실측:
    트레이 단계에서 하강하지 않고 상한에 고착). 클라이언트 무수정 원칙에 따라
    서버 입구(build_observation)에서 뒤집는다.
    """
    import serve_xvla as legacy

    if getattr(legacy.build_observation, "_pitch_sign_patched", False):
        return

    original = legacy.build_observation

    def build_observation_flipped(policy, image_pil, state, instruction):
        state = list(state)
        if len(state) >= 5:
            state[4] = -state[4]
        return original(policy, image_pil, state, instruction)

    build_observation_flipped._pitch_sign_patched = True
    legacy.build_observation = build_observation_flipped


if __name__ == "__main__":
    register_final_action_space_alias()
    patch_state_pitch_sign()
    serve_xvla_FSM.main()
