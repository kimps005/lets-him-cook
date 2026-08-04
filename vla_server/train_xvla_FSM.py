"""FSM 전용 X-VLA 학습 진입점.

기존 ``train_xvla.py``를 변경하지 않고 동일한 손실·정규화·체크포인트
구현을 재사용한다. 이 경로의 차이는 다음 세 가지다.

* 입력 데이터는 ``convert_to_lerobot_FSM.py`` 산출물이어야 한다.
* 방향 정답 힌트 유지 확률 기본값과 허용값은 0이다.
* repo-id와 출력 경로에 ``FSM`` 이름을 강제해 기존 모델과 섞이지 않게 한다.
"""

from __future__ import annotations

import argparse

import train_xvla as legacy


MODEL_FAMILY_NAME = "X-VLA-FSM"
DEFAULT_HINT_KEEP_PROB = 0.0


def build_parser() -> argparse.ArgumentParser:
    parser = legacy.build_parser()
    parser.description = "Unity 1인칭 VLM+FSM X-VLA 파인튜닝"
    parser.set_defaults(hint_keep_prob=DEFAULT_HINT_KEEP_PROB)
    return parser


def parse_args(argv=None):
    args = build_parser().parse_args(argv)
    if args.base != legacy.BASE_CHECKPOINT and not args.allow_non_base:
        raise SystemExit(
            f"FSM 이어 학습 금지: 출발 체크포인트는 {legacy.BASE_CHECKPOINT}여야 합니다."
        )
    if args.jpeg_quality is not None:
        raise SystemExit("--jpeg-quality는 아직 구현되지 않았습니다.")
    if args.hint_keep_prob != 0.0:
        raise SystemExit(
            "FSM 모델은 방향 정답 힌트를 사용하지 않습니다. --hint-keep-prob 0을 사용하세요."
        )
    if "fsm" not in args.repo_id.lower():
        raise SystemExit("FSM 모델의 --repo-id에는 FSM을 포함해야 합니다.")
    if "fsm" not in str(args.output_dir).lower():
        raise SystemExit("FSM 모델의 --output-dir에는 FSM을 포함해야 합니다.")
    return args


def main(argv=None) -> None:
    args = parse_args(argv)
    print(f"[{MODEL_FAMILY_NAME}] 방향 힌트 없이 FSM 작업 문자열로 학습합니다.")
    legacy.train(args)


if __name__ == "__main__":
    main()
