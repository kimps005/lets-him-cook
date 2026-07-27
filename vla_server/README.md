# vla_server — X-VLA 추론 서버 (2단계 배관 검증용)

LeRobot 공식 비동기 서버가 X-VLA를 지원하지 않아([#2619](https://github.com/huggingface/lerobot/issues/2619) 미해결 폐쇄, 2026-07 소스 확인) **자체 WebSocket 어댑터**로 서빙한다 — ai_prd.md §4.6의 폴백 경로.

## 셋업 (팀원 로컬 공통)

```bash
# 1) 전용 가상환경 (Python 3.11 권장 — lerobot 호환 범위 안전권)
conda create -n vla python=3.11 -y
conda activate vla

# 2) torch — 50 시리즈(Blackwell) GPU는 CUDA 12.8 휠 필요
pip install torch --index-url https://download.pytorch.org/whl/cu128

# 3) 나머지
pip install -r requirements.txt
```

## 실행

```bash
python serve_xvla.py                       # 기본: lerobot/xvla-base, cuda, 127.0.0.1:8765
python serve_xvla.py --device cpu          # GPU 없는 PC (지연 비현실적 — 배관 확인만)
python serve_xvla.py --checkpoint <경로>   # 파인튜닝 체크포인트로 교체 (3단계 이후)
```

- 첫 실행 시 HuggingFace에서 체크포인트(~2GB)를 내려받는다.
- 헬스체크: `http://127.0.0.1:8765/health`
- Unity 클라이언트(`Assets/Scripts/VLA/`)가 `ws://127.0.0.1:8765/infer`로 접속한다.

## 프로토콜 (Unity ↔ 서버)

| 방향 | JSON |
|---|---|
| Unity → 서버 | `{"type":"obs","obs_id":N,"capture_time":t,"image_jpg_b64":"...","state":[5],"instruction":"..."}` |
| 서버 → Unity | `{"type":"chunk","obs_id":N,"capture_time":t,"recv_time":t,"infer_done_time":t,"actions_flat":[5×32 평탄화],"chunk_len":32,"action_dim":5}` |
| 서버 → Unity (실패) | `{"type":"error","obs_id":N,"reason":"..."}` — 계약 위반 시 접속 유지한 채 해당 관측만 건너뛴다 |

### 데이터 계약 — schema v3 (텔레옵 레코더와 동일)

`state` (5채널, **원시 물리 단위 — 클라이언트에서 정규화하지 않는다**):

| # | 채널 | 단위 |
|---|---|---|
| s0 | `local_forward_velocity` | m/s |
| s1 | `local_strafe_velocity` | m/s |
| s2 | `yaw_angular_velocity` | deg/s |
| s3 | `hand_occupied` | 0 또는 1 |
| s4 | `camera_pitch` | deg (양수 = 위쪽) |

정규화하지 않는 이유: 전처리 파이프라인 말미의 `Normalizer`가 데이터셋 통계로 정규화한다.
클라이언트가 미리 `[-1,1]`로 나누면 **이중 정규화**가 되어 학습 분포와 어긋난다.

`action` (5채널):

| # | 채널 | 범위 | Unity 적용 |
|---|---|---|---|
| a0 | `forward` | [-1, 1] | `SetMoveInput`의 y 성분 |
| a1 | `strafe` | [-1, 1] | `SetMoveInput`의 x 성분 |
| a2 | `yaw` | [-1, 1] | ×18°/틱 (`RotateBy`) |
| a3 | `pitch` | [-1, 1] | ×12°/틱 (`AICameraRig.ApplyPitchDelta`) |
| a4 | `interact` | [0, 1] | **0.5 상향 돌파에서만 1회** `TryInteract` |

`actions_flat`이 평탄화 1차원인 이유: Unity `JsonUtility`가 중첩 배열을 파싱하지 못한다.
클라이언트는 `action_dim != 5`이거나 길이가 `chunk_len × 5`가 아니면 **청크 전체를 폐기**한다 —
부분 수용을 허용하면 a3(pitch)과 a4(interact)가 밀려 해석될 수 있다.

`capture_time`은 Unity 시계를 그대로 반사한다 — 클라이언트가 낡은 청크(staleness) 판정에 사용 (§4.6·§7 게이트).

## 기대치 (중요)

기본 체크포인트는 실물 로봇 데이터로 사전학습된 모델이라 **행동값은 의미가 없다.**
이 서버의 목적은 2단계 배관 검증(왕복 지연·청크 수급·이중 버퍼)뿐이며,
의미 있는 행동은 텔레옵 데이터 파인튜닝(FR-3) + Unity action mode 등록 후에 나온다.

## RunPod 이전 시

같은 스크립트를 A40 Pod에서 실행하고 Unity 클라이언트의 접속 주소만 바꾼다.
출시 구성은 WSS/TLS + 세션 토큰 + 포트 비공개(NFR §14) 적용 필요.
