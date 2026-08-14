"""Unity 서빙 태스크 X-VLA 액션 스페이스 — 학습·추론 공유 계약 (vla_spec §2.1).

학습(`train_xvla.py`)과 추론(`serve_xvla.py`)이 **둘 다** 이 모듈을 import해야 한다.
파인튜닝 체크포인트의 config에 `action_mode="unity_serve5"`가 박히므로, 등록하지 않은
프로세스가 그 체크포인트를 로드하면 `build_action_space`가 KeyError로 죽는다.

이 모듈을 별도로 둔 이유: 추론 서버가 학습 스크립트를 import하면 의존 방향이 거꾸로가 된다.
액션 스페이스는 학습의 산출물이 아니라 **양쪽이 지켜야 하는 계약**이다.

채널 (§2.1): [forward, strafe, yaw, pitch, interact]
  - a0~a3 연속 [-1,1] → MSE
  - a4 이진 [0,1]     → BCE(pos_weight). 양성 밀도가 2.12%뿐이라 가중 없이는
                        "항상 0"이 국소 최적이 되어 상호작용이 발화하지 않는다.
"""

from __future__ import annotations

import torch
from torch import nn

# §2.1 채널 계약. `convert_to_lerobot.ACTION_CHANNELS`와 같은 순서여야 한다.
ACTION_MODE_NAME = "unity_serve5"
FINAL_CHECKPOINT_ACTION_MODE_NAME = "unity_serve5_final"
REAL_ACTION_DIM = 5
INTERACT_IDX = 4
MODEL_ACTION_DIM = 20  # 사전학습 호환 패딩 폭(`max_action_dim`). 체크포인트 교체 시 재확인

# §2.1 실측 기본값(1차 트랜치 239편). 학습기가 데이터셋에서 재계산해 덮어쓴다.
DEFAULT_POS_WEIGHT = 46.0


def register_unity_action_space() -> None:
    """`unity_serve5`를 X-VLA Action Registry에 등록한다. 여러 번 불러도 안전하다.

    `register_action`은 같은 이름이 이미 있으면 KeyError를 던지므로 멱등하게 감싼다.
    """
    from lerobot.policies.xvla.action_hub import ACTION_REGISTRY, BaseActionSpace, register_action

    if ACTION_MODE_NAME in ACTION_REGISTRY:
        # 최종 체크포인트가 사용하는 이름도 동일한 5채널 계약으로 해석한다.
        ACTION_REGISTRY.setdefault(
            FINAL_CHECKPOINT_ACTION_MODE_NAME,
            ACTION_REGISTRY[ACTION_MODE_NAME],
        )
        return

    @register_action(ACTION_MODE_NAME)
    class UnityServe5ActionSpace(BaseActionSpace):
        """Unity 서빙 5채널. interact는 upstream `EE6DActionSpace`의 gripper와 같은 취급이다.

        `preprocess`에서 노이즈 액션의 해당 채널을 0으로 지워 디노이징 대상에서 빼고,
        손실은 로짓 BCE로 걸며, `postprocess`에서 sigmoid를 적용한 뒤 실행 차원으로 자른다.
        """

        dim_action = MODEL_ACTION_DIM
        real_dim = REAL_ACTION_DIM
        gripper_idx = (INTERACT_IDX,)

        # `build_action_space(name)`이 인자를 넘기지 않으므로(비-auto 경로) 클래스 변수로 주입한다.
        # 정책 생성 **전에** `set_pos_weight()`로 갱신해야 반영된다.
        POS_WEIGHT = DEFAULT_POS_WEIGHT
        CONTINUOUS_SCALE = 1.0
        INTERACT_SCALE = 1.0

        def __init__(self):
            super().__init__()
            self.mse = nn.MSELoss()
            # BCE는 **함수형**으로 부른다. `nn.BCEWithLogitsLoss(pos_weight=...)`는 pos_weight를
            # 버퍼로 등록해 state_dict에 키를 하나 더 만드는데, 베이스 체크포인트(action_mode=ee6d)에는
            # 그 키가 없어 strict=True 로드가 "Missing key"로 실패한다.

        def _pad_to_model_dim(self, x: torch.Tensor) -> torch.Tensor:
            if x is None or x.size(-1) == self.dim_action:
                return x

            if x.size(-1) != self.real_dim:
                raise ValueError(
                    f"행동 차원이 계약과 다르다: {x.size(-1)} (기대 {self.real_dim} 또는 {self.dim_action})"
                )
            pad = x.new_zeros(list(x.shape[:-1]) + [self.dim_action - self.real_dim])
            return torch.cat([x, pad], dim=-1)

        def compute_loss(self, pred: torch.Tensor, target: torch.Tensor) -> dict[str, torch.Tensor]:
            pred = self._pad_to_model_dim(pred)
            target = self._pad_to_model_dim(target)
            assert pred.shape == target.shape, f"형상 불일치: {pred.shape} vs {target.shape}"

            # a0~a3: 전부 [-1,1] 스케일이라 채널별 가중이 필요 없다.
            continuous_loss = self.mse(
                pred[:, :, :INTERACT_IDX], target[:, :, :INTERACT_IDX]
            ) * self.CONTINUOUS_SCALE

            pos_weight = torch.as_tensor(
                float(self.POS_WEIGHT), device=pred.device, dtype=pred.dtype
            )
            interact_loss = nn.functional.binary_cross_entropy_with_logits(
                pred[:, :, INTERACT_IDX], target[:, :, INTERACT_IDX], pos_weight=pos_weight
            ) * self.INTERACT_SCALE

            return {"continuous_loss": continuous_loss, "interact_loss": interact_loss}

        def preprocess(self, proprio: torch.Tensor, action: torch.Tensor, mode: str = "train"):
            """노이즈 액션의 interact 채널을 지운다.

            proprio는 건드리지 않는다 — 우리 상태 벡터는 행동과 채널 배치가 다르며
            (s3=hand_occupied, s4=camera_pitch) 둘 다 유효한 관측이다(§1.2).
            upstream EE6D가 proprio의 같은 인덱스를 지우는 것은 그 임베디먼트에서
            상태·행동 레이아웃이 일치하기 때문이지 일반 규칙이 아니다.
            """
            action_m = self._pad_to_model_dim(action).clone()
            action_m[..., self.gripper_idx] = 0.0
            return proprio, action_m

        def postprocess(self, action: torch.Tensor) -> torch.Tensor:
            """interact 로짓에 sigmoid를 적용하고 실행 차원 5로 자른다."""
            if action.size(-1) > max(self.gripper_idx):
                action[..., self.gripper_idx] = torch.sigmoid(action[..., self.gripper_idx])
            return action[..., : self.real_dim]

    # 모델 config의 명칭만 다른 최종 체크포인트를 기존 구현에 연결한다.
    # 별도 클래스를 만들지 않아 학습·추론 양쪽의 채널 계약과 가중치 구조를 공유한다.
    ACTION_REGISTRY[FINAL_CHECKPOINT_ACTION_MODE_NAME] = ACTION_REGISTRY[ACTION_MODE_NAME]


def set_pos_weight(value: float) -> None:
    """등록된 액션 스페이스의 pos_weight를 갱신한다. 정책 생성 전에 호출해야 한다."""
    from lerobot.policies.xvla.action_hub import ACTION_REGISTRY

    ACTION_REGISTRY[ACTION_MODE_NAME].POS_WEIGHT = float(value)
