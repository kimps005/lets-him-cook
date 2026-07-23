# PRD — VLA 기반 AI 서빙 직원 (X-VLA — 대상 식별은 카메라 단일 근거, 제어는 허용 센서 기반)

- **문서 버전**: v1.6 (2026-07-23)
  - v1.2: mainproject_test의 원안(v1.1)을 본 저장소 실제 구성에 맞게 개정
  - v1.3: 서빙 대상 식별을 손님 머리 위 배지 단일 근거로 확정 (테이블 번호·랜드마크 미채택)
  - v1.4: 모델 스택 전면 확정(X-VLA·Qwen3-VL-8B·Whisper), NVIDIA 무료 API 제거, 관측·행동 스키마 확정(4차원 상태·prev_action 제거), 단일 경로 + 사다리 + oracle 진단 재편, 게이트 측정 규격 신설 (4관점 교차 검수 반영)
  - **v1.5: 코드 대조 검토 반영 — interact 통합 진입점 정의, 서빙 성공 조건에 번호 일치 추가(팀 결정), 시각 힌트를 hint dropout 학습 + 기본 unavailable + §8 활성화 카드로 재설계(팀 결정), AIExecutor 레거시 격리, 행동 단위·제어 시계 명세, 평가 규격 보강(에피소드 단위 분리·95% CI·게임 판정 기준), STT/모니터 번호 우선순위 정책, 출시 비기능 요구사항(§14) 신설**
  - **v1.6: 녹화방법 1 규격 반영 — `schema_version=2`, 5차원 상태(camera pitch 추가), 5채널 행동(a3 pitch·a4 interact), 방식 A(틱당 yaw/pitch 각도 변화량), 이동 전용 ZOH, 무손실 RGB24 원본, 명시적 홀드아웃 정책을 확정**
- **작성자**: Claude (지시: 2-70)
- **상태**: **ServeMode 1단계 구현 및 핵심 런타임 검증 완료 — 운영 데이터 수집 전 holdout 조합 승인 필요**

---

## 0. v1.6 Unity 구현 상태와 검증 경계

- ServeMode 씬에 `CookRig`와 `TeleopWorkerRig`를 분리하고, 사람 시연·향후 추론·리플레이가 `ITeleopActionSource → TeleopFixedRateClock(10Hz) → TeleopActionApplier`의 단일 경로를 사용하도록 구현했다.
- 신규 레코더는 RGB24 원본, schema v2 상태·행동, 원시 입력, 상호작용 결과, 온라인 oracle annotation, holdout 메타데이터, capture log와 SHA-256 manifest를 에피소드 단위로 원자 저장한다.
- 2026-07-23 최종 보정 후 Unity EditMode 테스트 25/25와 ServeMode PlayMode 초기화가 통과했다. 3.25초 수동중단 스모크 에피소드는 행동 30개와 terminal observation 1개, RGB 프레임 31개를 저장했고 무결성 검증 결과가 유효했다.
- 실제 정상 서빙 에피소드는 행동·terminal 포함 245 step/RGB 245장을, 동일 빈 트레이 수거·반납 에피소드는 299 step/RGB 299장을 저장했다. 두 에피소드 모두 `success=true`, `valid_for_bc=true`, `dropped_frames=0`, 무결성 검사 통과 및 모든 RGB 길이·SHA-256 일치를 확인했다. 검증용 성공 데이터는 학습 데이터 혼입을 막기 위해 `C:\tmp\ServeModeTeleopValidation_20260723`으로 격리했다.
- 정상 서빙 에피소드를 동일한 fresh ServeMode 초기 월드 베이스라인에서 리플레이했다. 최종 위치 오차 0.000000m(허용 0.250m), yaw 0°(허용 2°), pitch 0°(허용 1°), 상호작용 tick 기대/실제 `[0,254]`, action mismatch 0, gameplay mismatch 0으로 통과했다.
- 녹화 중 ESC 설정 UI 경로가 Player 입력을 재활성화하는 회귀를 검증했다. 이동·아이템·카메라·설정 UI 동작을 다음 프레임에 다시 비활성화했고, 종료 시 원래 활성 상태로 모두 복원했다.
- 현재 설정 asset에는 holdout 예약 규칙이 없으므로 모든 조합은 의도적으로 `unassigned`다. 데이터 수집 전에 팀이 승인한 train/validation/test 조합을 명시해야 한다.
- 리플레이는 `success=true && valid_for_bc=true` 에피소드만 허용하며 시작 손/트레이 상태와 계약·파일 해시를 검증한다. 전체 손님·좌석·트레이 월드 스냅샷을 복원하지 않으므로 동일한 fresh ServeMode 초기 상태에서 실행해야 한다.
- 실제 실패 경로도 운영 데이터와 분리된 `C:\tmp\ServeModeTeleopFailureValidationFinal_20260723_104107_628`에서 검증했다. runtime clone의 서빙 timeout만 0.5초로 단축한 에피소드는 0.508174초에 `termination=timeout`, `valid_for_bc=false`, 6 step/RGB로 종료됐다. 실제 오배식 에피소드는 녹화된 `interact=1`이 10Hz 공용 경로를 통해 처리되어 `interaction_serve → wrong_serve → episode_termination` 순서로 기록됐고, `termination=wrong_serve`, `valid_for_bc=false`, 2 step/RGB로 종료됐다. 두 에피소드 모두 `dropped_frames=0`, manifest 무결성 및 모든 RGB 길이·SHA-256 검사를 통과했다.
- 운영 설정 asset의 서빙 60초·수거/반납 90초 기본값은 변경하지 않았다. 동일한 단조 시간 기반 상태 머신을 가속 E2E로 검증했지만 60/90초 전체 벽시계 대기는 수행하지 않았다. LeRobot/X-VLA 변환기도 §27에 따라 원본 수집기와 분리된 후속 단계이며, Python 패키지는 추가하지 않았다.

## 1. 배경 및 문제 정의

VLM(API) 기반 파이프라인(스크린샷+명령 → 계획 JSON → `AIExecutor` 이산 액션 14종 실행)은 검증용 클론(mainproject_test)에서 동작이 확인됐다. 그러나 이 구조는 "몸을 움직이는" 판단을 전부 엔진이 대행하므로 학습 기반 제어(VLA)가 아니며, 검증에 쓰던 NVIDIA Build 무료 API는 약관상 프로덕션(실제 유저 서비스) 사용이 금지라 출시 구성이 될 수 없다.

본 계획은 **VLA 모델을 게임 텔레옵 데이터로 파인튜닝하여 저수준 제어(이동/회전/상호작용)를 모델이 카메라를 보고 직접 출력**하는 구조로 전환하고, VLM·STT까지 포함한 전 스택을 **처음부터 출시 가능한 자가 호스팅 단일 라인**으로 구축하는 것을 목표로 한다.

## 2. 목표 / 비목표

### 목표
1. X-VLA 0.9B를 텔레옵 데이터로 파인튜닝하여 AI 직원의 저수준 제어를 수행 — **대상 식별은 카메라 단일 근거, 제어는 허용 센서(카메라·언어·5차원 로컬 상태) 기반**
2. RunPod 단일 Pod에 VLA+VLM+STT 동거 배치, 검증 완료 후에만 모델·정밀도·GPU를 하나씩 축소
3. 서빙 과제(트레이 번호 ↔ 손님 배지 번호 대조 배달)를 **관측 순수성(§4.5) 유지 상태로 달성** — 미달 시 성능 미달 대응 사다리(§8)로 대응하고, 좌표 주입은 개발 진단(oracle)으로만 사용
4. 음성 명령(마이크 → STT → VLM)을 정식 파이프라인으로 포함
5. (발표·평가 스토리) VLA 파인튜닝은 필수, VLM QLoRA 파인튜닝은 게이트 통과 후 정식 카드로 실행 — "파인튜닝 모델 2종" 확보

### 비목표
- 주방 조리(햄버거 제작·트레이 번호 지정)의 자동화 — 플레이어 영역 유지
- 데모(3일차 배포) 빌드에 VLA 포함 — 별도 트랙
- Serverless 전환 — 사용자 수 증가 시 재검토 항목으로만 유지

## 3. 전제 및 게임 규칙 매핑

| 게임 규칙 | 본 저장소 구현 |
|---|---|
| 플레이어가 트레이 번호 지정 후 배선대에 올리면 스크린에 번호 표시 | `TrayOrderTag`(E키 편집) + `TrayStation`/`ServingMat`/`ServingTray` + `MonitorOrderDisplay`(SI_Prop_Monitor_02) |
| 손님은 주문 후 착석, 머리 위 주문 번호 배지 표시 | `Customer` + `Seat` + `CustomerStatusUI` — **서빙 탐색의 유일한 시각 근거** |
| ~~테이블 랜드마크 소품~~ | **미채택 확정** — 테이블 번호·랜드마크·좌표 암기 없이, AI는 배지를 보고 손님을 찾아간다. `Maps.unity`의 Table_01~06은 오브젝트 이름일 뿐 학습 지시문에 등장하지 않는다 |

## 4. 시스템 아키텍처

### 4.1 계층 구조와 역할

```
[플레이어 마이크] ──Push-to-Talk──▶ [STT: Whisper]  음성·숫자 인식 → 텍스트
                                        ▼
[System 2 — 두뇌]  Qwen3-VL (vLLM)   상황 판단 · 정규화된 서브태스크 생성 · 시각 힌트(§4.7)
                                        ▼  언어 지시문
[System 1 — 반사신경]  X-VLA (LeRobot)  카메라를 보고 행동 청크 생성 (~10Hz 소비)
                                        ▼  액션 청크
[Unity]  Active/Next 이중 버퍼 소비 · 캐릭터 제어 · 안전 정지
```

### 4.2 모델 스택 (확정)

| 계층 | 모델 | 정밀도(검증) | 라이선스 | 비고 |
|---|---|---|---|---|
| VLA | **X-VLA 0.9B** (`lerobot/xvla-base`) | BF16 | Apache 2.0 (태그 확인) | LeRobot 네이티브. 논문 기준 soft-prompt만(9M, 1%) 튜닝해도 π0 근접 — 단, 본 계획의 기본 레시피는 공식 권고대로 전체 컴포넌트 학습(FR-3), soft-prompt-only는 최적화 단계 비교 카드(§9-3) |
| VLM | **Qwen3-VL-8B-Instruct** | BF16 | Apache 2.0 (태그 확인) | 검증은 비양자화. 축소(AWQ/4B/FP8)는 게이트 통과 후 |
| STT | **Whisper large-v3-turbo** (faster-whisper) | int8_float16 | MIT | 파인튜닝 없음. `language="ko"`, `initial_prompt` 게임 어휘, VAD, 숫자 정규화 후처리 |
| GPU | **RunPod A40 48GB** (검증 단계) | — | — | Ampere: FP8 불가(AWQ는 가능). BF16 스택 합계 여유 수용 |

**선정 경위(탈락 사유 기록)**: SmolVLA 450M — 가중치 라이선스 태그 미명시. Pi0 계열 — 가중치가 gemma 라이선스(PaliGemma 상속). GR00T — NVIDIA 자체 약관. EO-1 — 라이선스 미확인. OpenVLA/MolmoAct/RDT-1B — 라이선스는 명시(MIT/Apache)이나 크기·청킹·LeRobot 미지원으로 부적합. **예비 VLA: WALL-OSS-0.5** (Apache 2.0, LeRobot 통합, 모델 규모 4B — "-0.5"는 크기가 아니라 버전 표기) — X-VLA 경로가 막힐 때만.

### 4.3 관측(Observation) 명세

| 항목 | 내용 |
|---|---|
| 카메라 | AI 1인칭 RGB 프레임 (해상도는 규격 고정 단계에서 확정, 학습·추론 동일) — `AICameraRig` 앵커 카메라 |
| 언어 | Qwen이 생성한 정규화 서브태스크 문장 (+ 시각 힌트, §4.7) |
| 상태 벡터 | **5차원 로컬 proprioception**: 로컬 전후 속도, 로컬 좌우 속도, 회전 속도(yaw rate), 손 점유 여부(0/1), 현재 camera pitch(deg) |

- X-VLA 공식 규격(`n_obs_steps=1`, `use_proprio=True`, `max_state_dim=32`)에 5차원 상태를 그대로 투입(내부 패딩).
- **prev_action(직전 행동) 채널은 채택하지 않는다** — 명령값 기준이면 충돌·감속 시 현실과 괴리, 적용값 기준이면 학습-추론 소스 불일치가 남고, 언더플로 감속 정지 후 재개 시 어느 정의로도 학습 분포 밖(OOD)이 된다. 속도 채널이 직전 운동 정보를 물리적으로 대체하므로 제거가 상위 해법이다 (copycat 편향도 함께 제거).

### 4.4 행동(Action) 명세

| 채널 | 의미 | 손실 함수 |
|---|---|---|
| a0 forward | 전진/후진 속도 | MSE |
| a1 strafe | 좌우 이동 | MSE |
| a2 yaw | 틱당 yaw 각도 변화량 | MSE |
| a3 pitch | 틱당 pitch 각도 변화량 | MSE |
| a4 interact | 상호작용(F키 상당, 이진) | **BCE** (sigmoid 후처리, 임계값 발화) |

- **Unity 전용 커스텀 action mode**를 X-VLA Action Registry `unity_serve_teleop_v2`로 등록(공식 문서의 커스텀 액션 스페이스 패턴 그대로): 실행 차원 `action_dim=5`, 내부는 사전학습 호환을 위해 `max_action_dim=20`으로 패딩, a4 interact를 gripper 채널로 등록해 기존 BCE·sigmoid 경로를 유지한다. 희소한 interact 정답에 대비해 BCE `pos_weight` 또는 양성 샘플링 정책을 규격 고정 단계에서 정한다.
- **스키마 계약**: `schema_version=2`, `state_order=[local_forward_velocity, local_strafe_velocity, yaw_angular_velocity, hand_occupied, camera_pitch]`, `action_order=[forward_action, strafe_action, yaw_action, pitch_action, interact_action]`로 고정한다. 원본 수집기·LeRobot 변환기·학습·추론·리플레이가 같은 순서를 사용하고, v1 데이터는 암묵적으로 읽지 않고 명시적 마이그레이션 또는 거부 처리한다.
- **청크**: 모델 출력은 공식 기본 `chunk_size=32` 유지 (10Hz 기준 3.2초치). **Unity 소비량 k와 재요청 시점은 p99 지연 실측 후 확정** — k가 클수록 뒷부분 행동이 낡은 관측 기반이 되므로 staleness 임계값(§7)과 같은 실험에서 함께 결정한다.
- **interact 통합 진입점 (ServeMode 전용 신규 구현 필요)**: 현재 코드에서 AI의 F키 경로(`AI_Movement.HandleDebugInput`)는 줍기/배치만 호출하고, 서빙은 플레이어 전용 경로(`ServingTray.TryServeFrom`)에만 연결되어 있다. 공용 `AI_Movement`·`InteractionSystem`은 수정하지 않고, a4 발화 시 기존 public API를 조합하는 ServeMode 전용 `AI.Teleop.TeleopInteractionExecutor` 어댑터를 둔다:
  - 빈손 → `TryPickup()` / 트레이 보유 → `ServingTray.TryServeFrom(AIActor)` / 일반 아이템 보유 → `TryPlace()`
  - 연속 청크에서 다중 발화 방지: **상승 에지(latch) 판정 + 발화 후 쿨다운** 적용. 텔레옵 레코더의 F키도 동일 함수·동일 래치를 경유해 학습-추론 경로를 일치시킨다.
- **행동 단위·제어 시계 (규격 고정 단계에서 수치 동결)**:
  - forward/strafe: `[-1,1]` 정규화 입력 (`AI_Movement.SetMoveInput` 규약과 동일)
  - yaw/pitch: **방식 A(틱당 각도)**. 각 채널 `[-1,1]`을 ±`max_yaw_delta_degrees_per_tick` / ±`max_pitch_delta_degrees_per_tick`으로 스케일하고 10Hz 틱 경계에서 한 번만 적용한다. pitch는 manifest의 최소·최대 각도로 clamp한다
  - **10Hz 고정 제어 틱**과 렌더링 FPS 분리. 틱 사이 zero-order hold는 forward/strafe에만 적용하고, yaw/pitch를 렌더 프레임에서 재적분하지 않으며 interact도 해당 틱의 이산 이벤트로만 소비한다
  - 상태 속도의 계산 방법(틱 간 위치 차분)과 좌표계(캐릭터 로컬) 명시
  - 리플레이 검증(FR-1) 허용 오차: 최종 위치·yaw·pitch 오차 상한을 함께 동결
- 점프·대쉬·인벤토리는 제외 (기존 `AI_Movement` 설계와 동일).

### 4.5 금지 정보 (관측 순수성 — 카메라·음성·로컬 상태 외 완전 차단)

다음은 X-VLA·Qwen의 어떤 입력 경로로도 주입하지 않는다:

- 절대 위치 · 절대 yaw · `Transform`
- 손님·테이블·트레이 월드 좌표, 목표 방향·거리 (엔진 상태 유래)
- `Customer.CurrentOrder.Number` 등 정답 데이터 직접 조회, 정답 객체 ID
- NavMesh · `SetDestination` 등 경로 탐색 대행
- 목표 좌표용 상태 채널 (v1.3의 목표 채널 설계는 폐기)

단, **카메라 프레임에서 유도된** 정보(Qwen의 시각 힌트 §4.7)는 출처가 카메라이므로 차단 대상이 아니다. 금지 기준은 정보의 내용이 아니라 **출처(엔진 내부 상태 vs 허용 센서)** 다.

**레거시 `AIExecutor` 경로 격리 규칙**: `AIExecutor.Do(action, objectId)`의 `move_to`는 엔진 내부 Transform 해석으로 이동하므로 위 금지 규칙과 양립할 수 없다. 따라서:
- 기존 경로는 **레거시 데모 전용**으로만 유지한다
- VLA 평가 씬과 출시 빌드에서는 해당 컴포넌트/브리지를 비활성화한다
- 서버 장애 시 `AIExecutor`로 대체하는 fallback을 금지한다 (안전 정지가 유일한 장애 거동)
- "금지된 게임 정보 입력 0건" 게이트는 관측 스키마뿐 아니라 **활성 컴포넌트와 호출 경로**까지 검사한다

### 4.6 비동기 추론 구조

- Unity는 **항상 Active/Next 이중 액션 버퍼**를 자체 구현으로 사용하며, 메인 스레드는 서버 응답을 기다리지 않는다 (동기 대기 fallback 금지).
- 서버 측 비동기(다음 청크 선계산)는 **LeRobot 기본 비동기 서버를 우선 검증**(알려진 이슈 #2619 "XVLA not supported for async inference"의 해결 여부를 구현 순서 2단계에서 확인)하고, 실패 시 **자체 WebSocket/FastAPI 비동기 어댑터**로 대체한다.
- **언더플로 시 감속 정지**하고, 충분한 버퍼가 재충전된 후 재개한다. N초 이상 무응답 시 상위층에 실패를 보고한다.
- X-VLA 요청을 Qwen/STT보다 우선 처리한다 (상주 10Hz 루프 보호).
- 구간별 타임스탬프 계측(관측 캡처 → 서버 수신 → 추론 완료 → 클라이언트 수신 → 적용)을 클라이언트에 처음부터 내장한다 — 게이트 판정과 다운사이징 실험의 판정 도구.

### 4.7 Qwen 시각 힌트 규약 (hint dropout 설계 — 팀 결정)

- 새 상태 채널을 추가하지 않고 **언어로만** 전달한다. 형식 예:
  ```
  TARGET=숫자 3 배지를 든 빨간 옷 손님
  VISUAL_HINT=left        ← left / center / right / not_visible / unavailable
  SOURCE=camera
  ```
- 어휘 구분: `not_visible` = "카메라를 봤는데 대상이 안 보임"(유효한 관찰 결과), `unavailable` = "힌트 자체가 제공되지 않음"(기본 경로·생성 실패·시간 초과). **서로 다른 토큰으로 엄격 구분**한다.
- **데이터**: 정답 힌트는 모든 텔레옵 프레임에 메타데이터로 저장한다 (카메라 지오메트리 자동 어노테이션, 개발용 oracle 좌표 활용 — 관측에는 미주입, FR-1).
- **학습**: X-VLA 학습 시 **hint dropout**을 적용해 "정답 힌트 조건"과 "`VISUAL_HINT=unavailable` 조건"을 모두 학습한다 — 정책이 힌트 유무 양쪽 분포에 조건화된다.
- **기본 출시 경로**: `unavailable` 사용 (런타임 Qwen 힌트 생성 없음 → 동기화 계약 복잡도가 기본 경로에서 제거됨).
- **활성화 카드(§8)**: 서빙 게이트 미달 시 런타임 Qwen 힌트 생성을 활성화한다. hint dropout으로 어휘가 이미 정책에 내재되어 있어 **재학습 없이 즉시 활성화 가능**. 활성화 시 동기화 계약:
  - 힌트는 `observation_id`·캡처 시각과 함께 생성 프레임에 귀속, 재사용 금지 (회전하면 left는 즉시 거짓)
  - Qwen과 X-VLA가 동일 프레임을 참조함을 보장, Qwen→X-VLA 직렬 처리의 p99 지연 기준 동결
  - 힌트 시간 초과 시 `unavailable`로 대체 (행동은 계속 — unavailable 조건도 학습되어 있음)

### 4.8 좌표 oracle (개발 진단 전용)

- 정답 좌표 주입·정답 객체 시각 강조는 **개발 진단 전용**: 출시 빌드 포함 금지, 공식 성공률 집계 제외.
- 용도: 서빙 실패 시 원인 격리 — oracle 주입으로 성공하면 실패 원인은 인지(배지 탐색), 그래도 실패하면 제어(접근·상호작용). §8 사다리의 어느 칸을 밟을지 판정하는 도구.

### 4.9 STT 구성

- 파이프라인: Unity Push-to-Talk 녹음(16kHz mono) → WebSocket → faster-whisper → 숫자 정규화("일 번/1번/삼 번" 통일) → Qwen.
- **음성 번호 vs 모니터 번호 우선순위 정책 (제안 기본값, 규격 고정 단계에서 동결)**:
  - 음성은 작업 시작 신호이며 번호를 포함할 수 있다 ("서빙해" / "3번에게 서빙해" 모두 허용)
  - 음성에 번호가 있으면 사용자 의도로서 **음성 번호 우선**. 단 배선대 스크린에 해당 번호 트레이가 없으면 **실행 보류 + 사용자 재확인** (임의 실행 금지)
  - 음성에 번호가 없으면 Qwen이 스크린을 읽어 채움 (기존 FR-6 규약)
- 설정: `language="ko"`, `initial_prompt` 게임 어휘, `vad_filter=True`, `condition_on_previous_text=False`.
- int8은 CPU 추론도 가능하므로 Pod vCPU 성능에 따라 GPU/CPU 배치 선택.
- 베이크오프 카드(선택): 팀 녹음 평가 세트에서 SenseVoice-Small과 숫자 정확도·지연 비교 — 이기는 쪽만 교체.

### 4.10 추론 인프라 운영 규정

- vLLM `gpu_memory_utilization`은 **0.58~0.60에서 시작해 실측 조정** (기본값 0.9 방치 시 48GB 중 ~43GB를 선점해 X-VLA·Whisper 로드가 OOM).
- 모델 로드 순서 규정: vLLM(상한 설정) → X-VLA(LeRobot) → Whisper 순으로 기동, 각 단계 헬스체크 후 다음 로드.
- 출시 운영: **게임 세션 단위 Pod 기동·종료** (VLA 상주 10Hz 루프 특성상 Serverless 부적합 — 콜드 스타트는 게임 로딩 화면으로 흡수).

## 5. 기능 요구사항

### FR-1. 텔레옵 레코더 (본 저장소 구현 — **VLA 전용 신규 구현**)
- 기존 `ServeMode/DatasetCapture`(5Hz 화면 PNG 캡처기)는 액션·상태를 기록하지 않으므로 **재사용 불가 — 별개의 VLA 전용 레코더를 새로 구현**한다.
- ServeMode 전용 입력 소유자가 WASD+마우스+F 원시 입력을 수집하고, 공용 `AI_Movement`의 디버그 입력은 텔레옵 중 비활성화한다. F키는 §4.4의 통합 진입점·래치를 경유해 학습-추론 경로를 일치시키며, 10Hz로 (프레임, 5차원 상태, 5채널 액션) 기록한다.
- 원본 RGB는 외부 인코더 의존성이 없는 **lossless RGB24**(`.rgb`, 기본 512×288, `bottom_left`, sRGB)로 저장하고, `image_row_origin`·`color_space`·카메라 FOV를 manifest에 함께 기록한다. mp4/parquet 변환은 원본 보존 후 별도 단계에서 수행한다.
- 에피소드 단위 저장(시작/종료 핫키), 서브태스크 문장 라벨 부여.
- **시각 힌트 자동 어노테이션**: 모든 프레임에 카메라 지오메트리로 정답 힌트(left/center/right/not_visible)를 메타데이터로 기록 (개발용 oracle 좌표 사용 — 관측에는 미주입, hint dropout 학습용 §4.7).
- 검증 기준: 액션 시퀀스 리플레이로 원 궤적 재현 — 허용 오차(최종 위치·yaw·pitch)는 규격 고정 단계에서 동결.

### FR-2. LeRobot 데이터셋 변환 (Python)
- 레코더 출력 → LeRobot 포맷(mp4+parquet). schema v2의 5차원 상태와 `forward, strafe, yaw, pitch, interact` 행동 순서를 그대로 보존하며 a4 interact만 gripper/BCE 채널로 매핑한다. 검증: `lerobot` 시각화 도구에서 프레임·액션 정합.

### FR-3. 파인튜닝 (RunPod)
- `lerobot/xvla-base`에서 시작, 공식 권고 준수: `policy.dtype=bfloat16`, VLM 인코더 프리즈 해제(학습률 1/10 자동), soft prompt·policy transformer 학습, Unity 전용 action mode.
- VLM(Qwen) QLoRA는 게이트 통과 후 정식 카드(§9) — 운용 로그 (스크린샷, 명령)→(정답 서브태스크) 쌍으로 학습, 전후 비교 지표(형식 준수율·오배달률·지연) 필수.

### FR-4. 추론 서버 배치
- A40 Pod에 3서비스 동거(§4.10 규정 준수). 검증: 로컬 클라이언트 관측 전송 → 청크 수신 왕복.

### FR-5. Unity 추론 클라이언트
- 관측 수집·전송, Active/Next 이중 버퍼, 프레임별 적용, 타임스탬프 계측(§4.6), 언더플로 감속 정지·재개, 낡은 청크 폐기(§7 임계값).

### FR-6. 서빙 과제 (단일 경로)
- 지시문: `serve customer <N>` 계열 정규화 서브태스크 (기본 경로 힌트는 `unavailable`, §4.7). N은 Qwen이 배선대 스크린(`MonitorOrderDisplay`)을 카메라로 읽거나 음성 번호로 채움(우선순위 §4.9).
- 손님이 착석하면 배지(`CustomerStatusUI`)가 뜨고, X-VLA가 배지 `<N>` 손님을 탐색(필요 시 회전)해 접근·서빙.
- **서빙 성공 판정(게임 로직 변경 — 팀 결정 확정)**: 현재 `ServingTray.TryServeFrom`은 음식 구성 일치 + 최근접 손님만 판정하므로, **`TrayOrderTag` 번호 == `Customer.CurrentOrder` 번호 일치 조건을 성공 조건에 추가**한다(§13 선행 작업). 판정 반경은 게임 값 `_serveRange=2.5m` 기준.
- 데이터 요구(조합 커버리지): 100~200 에피소드 — 번호 다양성, 자리 다양성(같은 번호가 매번 다른 테이블), 방해꾼(다른 번호 손님 2~3명 동석) 필수.
- 전제 조건: 배지의 AI 카메라 빌보드 수정·원거리 가독성(§13 선행 작업).

## 6. 구현·검증 순서

| 단계 | 내용 | 통과 기준 |
|---|---|---|
| 0 | 선행 작업(§13) | AI 카메라 프레임에서 배지 번호 판독 가능 확인 |
| 1 | **규격 고정**: schema v2의 5차원 상태·5채널 행동·카메라 해상도·서브태스크 화이트리스트·힌트 규약·staleness 임계값·도달/홀드아웃 판정 규격(§7) | 규격 문서 동결 |
| 2 | X-VLA 기본 체크포인트로 비동기 왕복 검증 (LeRobot 비동기 → 실패 시 자체 어댑터) | 끊김 없는 청크 수급 |
| 3 | 고정 지시문 + 힌트 포함 데이터로 X-VLA 단독 학습·검증 | 도달률 게이트(§7) |
| 4 | ACT 진단 기준선 비교 (동일 규격·단일 고정 과제, 게이트 아님 — 제어 성능 하한 진단) | 진단 리포트 |
| 5 | Qwen 연결 (서브태스크 화이트리스트 강제) | 서브태스크 사용률 게이트 |
| 6 | Whisper 연결 | STT 숫자 게이트 |
| 7 | 전체 식당 업무 검증 | 홀드아웃 서빙·오배달·안정성 게이트 전부 |
| 8 | 모든 게이트 통과 → 최적화(§9) 개시 | — |

## 7. 필수 게이트 및 측정 규격

| 게이트 | 기준 | 측정 규격 (규격 고정 단계에서 수치 동결, 아래는 제안 기본값) |
|---|---|---|
| VLA 도달률 | ≥ 80% | 도달 반경 1.2m(접근 게이트 — **게임 서빙 반경 `_serveRange=2.5m`와 별개 지표**임을 명시), 에피소드 타임아웃 60초, **n ≥ 100**, 시작·목표 위치 시드 고정 샘플링, **95% 신뢰구간 병기** |
| 홀드아웃 서빙 성공률 | ≥ 70% | 홀드아웃 축 = **학습에 없는 (주문 번호 × 안정적 손님 외형 ID × 좌석 ID) 조합, 녹화 전에 버전이 지정된 명시 규칙으로 예약 확정**. 정확히 일치하는 규칙만 train/validation/test에 배정하고 미예약 조합은 `unassigned`로 남긴다. 동일 조합의 중복 규칙과 평가 전용 조합의 train 배정을 거부한다. 분리는 **에피소드·세션 단위**(동일 에피소드의 유사 프레임이 학습/평가에 나뉘는 누수 금지). 성공 = interact 발화가 아니라 **실제 게임 서빙 성공(`TryServeFrom` 성공 + 번호 일치, 반경 2.5m)**, 제한 시간 내. oracle 차단 + 전체 비동기 스택 통과 상태에서 측정, 95% 신뢰구간 병기 |
| 최종 오배달률 | ≤ 10% | 오답 손님 대상 서빙 시도(게임 판정 기준) = 오배달 1건. 홀드아웃과 동일 조건 |
| STT 숫자 정확도 | ≥ 95% | 팀 녹음 평가 세트(숫자 1~9 균등, 화자 3인 이상, BGM 유/무), 숫자 정규화 규칙 적용 후 숫자 토큰 단위 채점. 최적화 단계 Whisper 축소 비교의 기준선으로 재사용 |
| VLM 허용 서브태스크 사용률 | 100% | 화이트리스트(동사 집합·TARGET 문법·힌트 어휘)를 규격 고정 단계에서 동결, 스키마 밸리데이터로 전수 자동 검사. **생성률**(재시도 전 원출력 기준)도 병행 기록 |
| 30분 연속 실행 | 언더플로·OOM·크래시 0회 | 손님 스폰 활성 상태의 실플레이 세션, 텔레메트리 자동 집계 |
| 오래된 청크 적용 | 0회 | 기준 시각 = 관측 캡처 시각(청크에 타임스탬프 동봉). 임계값·부분 소비 규칙은 소비량 k와 함께 p99 실측 후 동결(제안: 캡처 후 경과 스텝은 스킵, 잔여만 적용) |
| Unity 메인 스레드 서버 대기 | 0회 | 메인 스레드 블로킹 프로파일링 |
| 금지된 게임 정보 입력 | 0건 | §4.5 목록 기준, 관측 직렬화 코드 리뷰 + 스키마 검사 + **활성 컴포넌트·호출 경로 검사(레거시 `AIExecutor` 비활성 확인 포함)** (oracle은 진단 빌드 한정으로 집계 제외) |
| 장애 시 안전 정지 | 100% | **장애 주입 프로토콜**: 서버 프로세스 종료·WebSocket 단절·지연 스파이크·청크 순서 역전·NaN 청크 5종 × 각 반복 시행. 판정: 감지 후 0.5초 내 감속 정지 개시, 정지 중 interact 차단, 오행동 0건, 재접속 시 버퍼 재충전 후 재개 |

## 8. 성능 미달 대응 사다리 (싼 것부터, 한 칸씩)

서빙 게이트 미달 시 oracle 진단(§4.8)으로 실패 원인(인지 vs 제어)을 먼저 격리한 뒤:

1. 데이터 증량 + domain randomization 강화 (스폰·조명·손님 외형)
2. **런타임 Qwen 시각 힌트 활성화** — hint dropout 학습(§4.7)으로 어휘가 정책에 내재되어 재학습 없이 즉시 활성화, 활성화 시 §4.7 동기화 계약 적용
3. 프레임 해상도·crop 강화
4. X-VLA 학습 규모 확장 — 학습 스텝·에피소드 증량, soft prompt warm-up LR 스케줄 등 공식 최적 레시피 적용 (기본 레시피(FR-3)가 이미 전체 컴포넌트 학습이므로 "확장"은 규모·스케줄 차원)
5. 라이선스 확인된 예비 VLA(WALL-OSS-0.5)와 비교
6. 그래도 실패 시 **요구사항 변경 여부를 팀이 별도 결정** (좌표 주입을 출시 경로로 승격하지 않는다)

## 9. 최적화 단계 (모든 게이트 통과 후, 단일 변수씩·게이트 재검증 동반)

1. Qwen AWQ 또는 4B 비교 (A40에서 가능)
2. Whisper medium/small 비교 (STT 게이트 기준선 대비)
3. X-VLA soft-prompt-only 학습 비교
4. 채택 구성으로 4090 24GB 이전 + 지연 재측정 (1~3단계 채택 결과 기준 — BF16 8B 유지 시 24GB 불가하므로 이전 보류)
5. 4090에서 FP8 적용 (Ada 세대 필요 — A40 불가)
6. L4 24GB 검증 (연산 4090의 1/4~1/5 — 지연 게이트 재측정 필수, 미달 시 직전 통과 구성 유지)
7. 세션 단위 Pod 자동 기동·종료 적용 (Serverless는 사용자 수 증가 시 재검토)
- (병행 카드) **Qwen QLoRA 파인튜닝** — "파인튜닝 2종" 스토리. 전후 비교 지표 예약 필수(§FR-3)

## 10. 리스크 및 대응

| 리스크 | 대응 |
|---|---|
| 원거리 배지 판독 실패 (배지가 유일한 시각 근거) | 0단계에서 AI 카메라 기준 판독성 사전 검증, 배지 크기·대비 상향 여지(`CustomerStatusUI`는 코드 조립이라 조정 용이), §8 사다리 |
| 사전학습 도메인 불일치 (실물 로봇 → 게임 화면) | 3단계 단독 검증을 최소 파일럿으로 + ACT 기준선(4단계)으로 원인 격리 |
| LeRobot X-VLA 비동기 미지원 (#2619) | 2단계에서 조기 확인, 자체 어댑터 폴백 명시 |
| 네트워크 지연·서버 다운 | 청킹+비동기+이중 버퍼, 감속 정지, 장애 주입 5종으로 사전 검증 |
| 언어 힌트 무효화 | 힌트 어휘를 처음부터 학습 데이터에 포함(§4.7)으로 원천 차단 |
| 두 저장소 이원화 코드 발산 | 0단계 이후 본 저장소 단일 기준 |

## 11. 비용 추정 (RunPod)

| 항목 | 추정 |
|---|---|
| 검증 Pod (A40 48GB, ~$0.44/hr) | 테스트 세션 중에만 기동 |
| X-VLA 파인튜닝 | 0.9B 전체 컴포넌트 학습 기준 과제당 ~$10대 (soft-prompt-only 채택 시 추가 절감 여지) |
| (카드) Qwen QLoRA | 회당 ~$10대, 서빙은 동거로 추가 비용 0 |
| 실패 손절 | 3단계(단독 검증) 실패 시 데이터 녹화 시간 + 소액 학습비로 종료 |

## 12. 라이선스 및 출시 의무

| 구성 | 라이선스 | 확인 방법 |
|---|---|---|
| X-VLA (`lerobot/xvla-base`) | Apache 2.0 | 모델 카드 태그 직접 확인 |
| Qwen3-VL-8B-Instruct (+FP8/4B 변형) | Apache 2.0 | 모델 카드 태그 직접 확인 |
| Whisper large-v3-turbo / faster-whisper / CTranslate2 | MIT | 공식 저장소 |
| LeRobot / vLLM | Apache 2.0 | 공식 저장소 |
| WALL-OSS-0.5 (예비) | Apache 2.0 | 공식 문서 명시 |

- 출시 의무(전부 경량): 재배포 시 LICENSE 사본 제공 + 수정 파일 고지 + 기존 NOTICE 유지 + 크레딧 표기. 모델명은 출처 설명 목적의 통상적 사용은 허용되나(Apache 2.0 §6), 상표적 사용(게임 브랜딩·마케팅 전면 배치)은 별도 권리이므로 피한다.
- **NVIDIA Build 무료 API는 프로덕션 금지 약관** — 본 계획에서 제거됨. 출시 전 잔존 호출 코드 부재 확인.
- 게임 에셋(Layer Lab 등 구매 에셋) 재배포 조건은 별도 트랙에서 점검.

## 13. 선행 작업 (0단계)

1. **배지 관측 정비**: `CustomerStatusUI` 빌보드가 `Camera.main` 기준 1회 캐싱이라 AI 관측 카메라에서 배지가 비스듬히 보일 수 있음 → AI 관측 프레임 렌더 카메라 기준으로 수정 + 학습 해상도에서 홀 반대편 배지 판독성 점검.
2. **서빙 판정에 번호 일치 추가 (게임 로직 변경 — 팀 결정 확정)**: `ServingTray.TryServeFrom`의 성공 조건에 `TrayOrderTag` 번호 == `Customer.CurrentOrder` 번호 대조를 추가한다. 플레이어 서빙에도 동일 규칙이 적용됨(게임 난이도 영향)을 팀에 공지.
3. **interact 통합 진입점 구현**: §4.4의 통합 함수(빈손=줍기/트레이=서빙/아이템=배치 + 래치·쿨다운)를 ServeMode 전용 `AI.Teleop.TeleopInteractionExecutor`로 구현하고, 공용 `AI_Movement`·`InteractionSystem` 수정 없이 사람 시연·추론·리플레이가 이를 경유하도록 배선.
4. **레거시 `AIExecutor` 격리**: §4.5 격리 규칙 적용 — 데모 전용 표기, VLA 평가 씬·출시 빌드 비활성, fallback 금지.
5. **System 2 연결부 정리**: VLM 클라이언트는 vLLM(OpenAI 호환) 자가 호스팅 대상으로 구성 (mainproject_test의 AiCommandBridge는 참고 구현).
6. **클론 동기화**: mainproject_test는 참고용, VLA 트랙은 본 저장소 단일 기준(source of truth).

## 14. 출시 비기능 요구사항 (NFR)

1. **통신 보안**: WSS/TLS 필수, 세션 단위 인증 토큰. vLLM·PolicyServer 포트는 외부 직접 노출 금지 — WebSocket 프록시만 공개.
2. **요청 제한**: 이미지·음성 페이로드 크기 상한, 클라이언트당 요청 빈도 제한.
3. **데이터 보존**: 원본 음성·스크린샷은 기본 미저장. 진단 목적 저장 시 보존 기간과 삭제 절차 명시 (개인정보 고지 연동).
4. **자격증명 격리**: API 키·토큰은 환경변수/.env로 분리, 저장소 커밋 금지 (팀 규칙 3.6과 동일).
5. **버전 고정**: 모델 revision(HF commit)·LeRobot·vLLM·faster-whisper·CUDA 버전을 명시적으로 고정하고 문서화 — 재현성과 회귀 방지.
6. **스모크 테스트**: 파인튜닝 착수 전에 VLA+VLM+STT 3종 동시 로드 + p99 지연 측정을 A40에서 1회 완료 (§4.10 로드 순서·메모리 상한 검증 겸용).

## 15. 미결 사항 (팀 결정 필요)

1. 담당자 배정 (레코더 / 서버·어댑터 / Unity 클라이언트 / 데이터 라벨링)
2. RunPod 리전(지연 최소화)·계정·과금 주체
3. 서브태스크 화이트리스트의 동사 집합 초안 (규격 고정 단계 입력물)
4. 카메라 해상도 확정 (256~512px 범위 내, 배지 판독성 실측 후)
5. Qwen QLoRA 카드의 실행 시점 (최적화와 병행 vs 이후)
6. 음성 번호 vs 모니터 번호 우선순위 정책의 최종 동결 (§4.9 제안 기본값 검토)
7. hint dropout 비율(예: 정답 힌트 50% / unavailable 50%) — 규격 고정 단계에서 동결
