"""파인튜닝 체크포인트 점검 — 추론 경로로 열어 정답 프레임을 맞히는지 본다.

학습 손실이 낮은 것과 정책이 쓸 만한 것은 다르다(§7.8). 여기서 보는 것은 그 중간 단계 —
**추론 배관이 파인튜닝 산출물에서 실제로 동작하는가**이며, 최종 판정은 §5.1 도달률이다.

확인 항목:
  1) `serve_xvla.load_policy`로 로드된다 — `unity_serve5` 등록 경로(§2.1)가 실동작하는지
  2) 청크 형상이 (30, 5)이고 a0~a3이 [-1,1] 안에 있는가 (§2.2·§2.1 계약)
  3) **a4가 정답과 맞는가** — 상호작용 정답이 있는 프레임과 없는 프레임을 각각 뽑아
     예측 a4를 대조한다. 베이스 체크포인트는 a4가 0.45 부근에 몰려 0.5를 넘지 못했다.

    modal run vla_server/modal_check.py --run-name t1 --step 30000

⚠️ 학습 데이터로 검사하므로 **일반화 성능이 아니다.** "학습한 것을 재현하는가"만 본다.
   이것도 못 하면 배관이 깨진 것이고, 통과해도 §5.1을 대신하지 못한다.
"""

import modal

from modal_train import DATASET_PATH, DEFAULT_REPO_ID, base_image, checkpoint_volume, dataset_volume

# `serve_xvla`는 FastAPI 서버라 웹 의존성이 필요하다. 학습 이미지에는 넣지 않는다 —
# 학습 컨테이너가 쓰지 않는 패키지를 지고 갈 이유가 없다.
# `modal_train`도 포함해야 한다 — 실행 파일은 Modal이 자동으로 올리지만 그 파일이 import하는
# 형제 모듈은 올려주지 않는다(빠뜨려서 컨테이너가 ModuleNotFoundError로 죽었다).
image = base_image.pip_install("fastapi", "uvicorn", "websockets").add_local_python_source(
    "train_xvla", "unity_action_space", "convert_to_lerobot", "serve_xvla", "modal_train"
)

app = modal.App("vla-xvla-check", image=image)


@app.function(
    gpu="L40S",  # CPU로도 되지만 플로우 매칭 디코더가 느려 오히려 비싸다
    volumes={"/data": dataset_volume, "/out": checkpoint_volume},
    timeout=30 * 60,
)
def check(run_name: str = "t1", step: int = 30_000, samples: int = 20,
          repo_id: str = DEFAULT_REPO_ID, seed: int = 7):
    import random
    from pathlib import Path

    import numpy as np
    import torch
    from PIL import Image

    import serve_xvla as S
    import train_xvla as T
    from convert_to_lerobot import HINT_VOCABULARY, IMAGE_KEY
    from lerobot.datasets.lerobot_dataset import LeRobotDataset

    ckpt = Path("/out") / run_name / f"step_{step:06d}"
    if not ckpt.is_dir():
        raise SystemExit(f"[중단] 체크포인트가 없다: {ckpt}")

    # ── 1) 로드 — serve_xvla가 액션 스페이스를 등록한 뒤 정책을 연다
    policy, preprocessor, postprocessor = S.load_policy(str(ckpt), "cuda")
    print(f"[check] action_mode={policy.config.action_mode} "
          f"state={policy.config.input_features['observation.state'].shape} "
          f"norm={ {k: v.value for k, v in policy.config.normalization_mapping.items()} }")

    # ── 2) 정답을 아는 프레임 뽑기 — 양성(상호작용)과 음성을 같은 수만큼
    chunk_size = int(policy.config.chunk_size)
    dataset = LeRobotDataset(
        repo_id, root=Path(DATASET_PATH),
        delta_timestamps={"action": [i / T.CONTROL_HZ for i in range(chunk_size)]},
    )
    actions = np.asarray(dataset.hf_dataset.with_format("numpy")["action"])
    positive_idx = np.flatnonzero(actions[:, T.INTERACT_IDX] > 0.5).tolist()
    negative_idx = np.flatnonzero(actions[:, T.INTERACT_IDX] <= 0.5).tolist()
    rng = random.Random(seed)
    picks = ([(i, 1) for i in rng.sample(positive_idx, min(samples, len(positive_idx)))]
             + [(i, 0) for i in rng.sample(negative_idx, min(samples, len(negative_idx)))])
    print(f"[check] 표본 {len(picks)}개 (양성 {min(samples, len(positive_idx))} / "
          f"음성 {min(samples, len(negative_idx))}), 전체 양성률 "
          f"{len(positive_idx) / len(actions) * 100:.2f}%")

    # ── 3) 추론 — 학습·배포와 같은 힌트 조건(unavailable)으로 (§4)
    hint = HINT_VOCABULARY.index("unavailable")
    rows, cont_min, cont_max = [], 1e9, -1e9
    for index, label in picks:
        item = dataset[index]
        frame = (item[IMAGE_KEY].clamp(0, 1) * 255).to(torch.uint8).permute(1, 2, 0).numpy()
        instruction = T.compose_task_strings([item["task"]], [hint], keep_prob=0.0, rng=rng)[0]
        obs = S.build_observation(
            policy, Image.fromarray(frame), item["observation.state"].tolist(), instruction
        )
        chunk = np.array(S.infer_chunk(policy, preprocessor, postprocessor, obs))
        if chunk.shape != (chunk_size, T.REAL_ACTION_DIM):
            raise SystemExit(f"[중단] 청크 형상 계약 위반: {chunk.shape}")
        cont_min = min(cont_min, float(chunk[:, :T.INTERACT_IDX].min()))
        cont_max = max(cont_max, float(chunk[:, :T.INTERACT_IDX].max()))
        rows.append((label, float(chunk[0, T.INTERACT_IDX]), float(chunk[:, T.INTERACT_IDX].max())))

    # ── 4) 집계
    pos = [r for r in rows if r[0] == 1]
    neg = [r for r in rows if r[0] == 0]
    hit = sum(1 for _, a4, _ in pos if a4 > 0.5)
    false_alarm = sum(1 for _, a4, _ in neg if a4 > 0.5)

    print(f"\n{'구분':<6} | {'표본':>4} | {'a4 평균':>8} | {'a4 최소':>8} | {'a4 최대':>8} | 0.5 초과")
    print("-" * 64)
    for name, group in (("양성", pos), ("음성", neg)):
        if not group:
            continue
        values = [a4 for _, a4, _ in group]
        over = sum(1 for v in values if v > 0.5)
        print(f"{name:<6} | {len(group):>4} | {np.mean(values):>8.4f} | {min(values):>8.4f} | "
              f"{max(values):>8.4f} | {over}/{len(group)}")

    print(f"\n[check] 상호작용 재현율 {hit}/{len(pos)} · 오발 {false_alarm}/{len(neg)}")
    print(f"[check] 연속 채널(a0~a3) 범위 [{cont_min:.3f}, {cont_max:.3f}] "
          f"— 계약 [-1, 1] {'만족' if cont_min >= -1.001 and cont_max <= 1.001 else '위반'}")
    return {
        "recall": f"{hit}/{len(pos)}",
        "false_alarm": f"{false_alarm}/{len(neg)}",
        "continuous_range": [round(cont_min, 3), round(cont_max, 3)],
    }


@app.local_entrypoint()
def main(run_name: str = "t1", step: int = 30_000, samples: int = 20):
    check.remote(run_name=run_name, step=step, samples=samples)
