# `HANDOFF_retrain (2).md` 2차 검토

## 1. 종합 판정

이번 수정본은 이전 버전보다 훨씬 정확해졌다. 특히 다음 네 가지 정정은 타당하다.

- 수거 FSM의 가능한 `(TASK_STAGE, VLM_RESULT)` 조합을 문자열 조합 전체가 아니라 실제 전이 기준으로 다시 계산했다.
- `RETURN_TRAY` 실패를 막연히 “방향이 어긋났다”고 설명하지 않고, 거리·손 상태·대상 탐색 문제로 분리했다.
- 게임 좌표를 이용한 조준 고정은 단순한 코드 수정이 아니라 자율성 정의를 바꾸는 개입이라고 명시했다.
- 기존 체크포인트와 새 holdout을 비교할 때의 데이터 오염 문제를 지적했다.

따라서 문서의 최종 방향인 `서버 상태 확인 → 원인별 계측 → 데이터/코드 분리 → targeted 재학습`에 동의한다.

다만 아직 “바로 재학습을 실행해도 되는 계획”은 아니다. 아래 네 가지를 먼저 확정해야 한다.

1. 변환기가 실제 FSM에서 생성할 수 없는 라벨을 만들지 않는가
2. holdout을 단순히 제외하는 것이 아니라 조합 단위로 보존하는가
3. 실제 Qwen 응답을 action tick과 올바르게 시간 정렬하는가
4. A/B 실험이 서버 노화·랜덤 초기 상태·비동기 응답의 영향을 통제하는가

---

## 2. 이번 수정본에서 좋아진 점

### 2.1 병목 표현을 “최대 병목”에서 “가장 많이 막힌 게이트”로 완화한 점

VLM 확정률 48.9%는 요청 단위 비율이지 전체 과제의 조건부 성공률이 아니다.

문서가 다음처럼 분해한 것은 정확하다.

```text
P(타깃이 프레임에 있음)
P(VLM CONFIRMED | 타깃이 프레임에 있음)
오확정률
제한 시간 내 첫 확정 확률
확정까지 걸린 시간 p50/p90
VLM 응답 지연
```

타깃이 화면에 없는 상황이 대부분이라면 해상도 증가는 핵심 해결책이 아니다. 먼저 화면 내 타깃 가시성부터 측정해야 한다.

### 2.2 수거 조합을 2개 누락으로 정정한 점

현재 `FirstPersonFSMTaskStateMachine`의 전이를 기준으로 보면, 수거에서 필요한 조합은 다음과 같이 정리할 수 있다.

| 단계 | 가능한 판정 |
|---|---|
| `SEARCH_EMPTY_TRAY` | `TARGET_UNCLEAR`, `TARGET_NOT_CONFIRMED` |
| `CHECK_EMPTY_TRAY` | `TARGET_UNCLEAR` |
| `RECHECK_EMPTY_TRAY` | `TARGET_UNCLEAR` |
| `APPROACH_EMPTY_TRAY` | `TARGET_CONFIRMED` |
| `SEARCH_TRAY_STATION` | `TARGET_UNCLEAR`, `TARGET_NOT_CONFIRMED` |
| `CHECK_TRAY_STATION` | `TARGET_UNCLEAR` |
| `RECHECK_TRAY_STATION` | `TARGET_UNCLEAR` |
| `RETURN_TRAY` | `TARGET_CONFIRMED` |

따라서 정상 전이 기준으로 학습에 빠진 핵심 조합은 다음 두 개다.

```text
SEARCH_EMPTY_TRAY   + TARGET_NOT_CONFIRMED
SEARCH_TRAY_STATION + TARGET_NOT_CONFIRMED
```

`RETURN_TRAY + TARGET_UNCLEAR`나 `RECHECK_* + TARGET_CONFIRMED`를 인위적으로 만들면 실제 FSM에 존재하지 않는 상태를 모델에 학습시킬 수 있다.

### 2.3 반납 방향과 반납 판정을 분리한 점

현재 코드에서 `InteractionSystem.ReturnTray()`는 `PutDown(ID_TRAY_STATION, actor)`를 호출한다. 이후 핵심 판정은 다음이다.

- 손에 아이템이 있는가
- 트레이인가
- 등록된 반납 스테이션 ID가 존재하는가
- 스테이션과 충분히 가까운가

중앙 조준 방향은 실제 `ReturnTrayFrom()` 성공 판정의 직접 조건이 아니다. 방향은 VLM이 반납 스테이션을 찾고 확정하는 상류 문제이고, API 호출 이후에는 거리·손 상태·트레이 타입을 봐야 한다.

따라서 로그에는 반드시 `ActionResult`의 실제 실패 사유를 남겨야 한다.

```text
TOO_FAR
HAND_EMPTY
NOT_A_TRAY
NOT_FOUND
WRONG_ITEM
```

### 2.4 신뢰성 트랙과 자율성 트랙을 나눈 점

게임 내부 정답 좌표로 매 프레임 조준하는 방식은 데모 신뢰성을 높이는 데 유효하다. 그러나 그것을 화면만 보고 타깃을 찾은 결과라고 주장하면 안 된다.

| 트랙 | 구성 | 주장 가능한 것 |
|---|---|---|
| 신뢰성 트랙 | 게임 좌표 기반 조준 + VLA 정밀 행동 | 시스템이 안정적으로 동작하는가 |
| 자율성 트랙 | VLM bbox 기반 조준 + VLA 행동 | 화면 정보만으로 타깃을 찾는가 |

두 트랙의 성공률을 같은 표에 섞지 않는 것이 중요하다.

---

## 3. 반드시 보완해야 할 기술적 문제

### 3.1 변환기가 도달 불가 조합을 실제로 생성할 수 있음

문서가 이 위험을 지적한 것은 맞다. 현재 `vla_server/FSM_task_contract.py`의 `_relabel_collect()`는 시각적 근거가 있으면 다음과 같이 라벨을 만들 수 있다.

```text
CHECK_EMPTY_TRAY   + TARGET_CONFIRMED
CHECK_TRAY_STATION + TARGET_CONFIRMED
```

하지만 런타임 FSM에서는 확인 결과가 `TARGET_CONFIRMED`이면 곧바로 `APPROACH_EMPTY_TRAY` 또는 `RETURN_TRAY`로 전이한다. `CHECK_* + CONFIRMED`는 정상 런타임 상태가 아니다.

현재 변환기는 에피소드의 기존 `taskStage`와 `vlmResult`가 이미 유효한 FSM 값이면 그대로 보존하는 경로도 있다. 그러므로 변환기 마지막에 반드시 독립적인 조합 검증을 넣어야 한다.

권장 검증 규칙은 다음과 같다.

```text
허용되지 않은 (stage, result) 쌍이 하나라도 있으면 에피소드 변환 실패
변환 통계에 stage별 result 분포를 함께 출력
도달 불가 조합은 자동 보정하지 말고 원본 에피소드를 제외
```

자동으로 `UNCLEAR`로 바꾸면 원본 근거가 사라져서 데이터 오류를 숨길 수 있다.

### 3.2 holdout은 단순히 `evaluationOnlyCombination`만 제외하면 부족함

프로젝트 manifest에는 다음 필드가 있다.

```text
holdoutCombinationId
holdoutPolicyVersion
splitAssignment
evaluationOnlyCombination
orderNumber
customerAppearanceId
seatId
layoutSeed
```

현재 `convert_to_lerobot.py`와 FSM 변환기는 `screen_episode()`에서 성공 여부·스키마·무결성 등은 검사하지만 `splitAssignment`와 `evaluationOnlyCombination`을 학습 데이터 구성에 반영하지 않는다.

따라서 문서의 “평가 전용 에피소드가 학습에 섞였다”는 진단은 코드와 일치한다.

다만 해결책은 단순히 `evaluationOnlyCombination == true`인 에피소드를 제외하는 것이 아니다. 다음 규칙이 필요하다.

- `splitAssignment == train`인 조합만 train 데이터에 포함
- `splitAssignment == validation`인 조합은 validation 데이터로 별도 보관
- `splitAssignment == test`인 조합은 최종 holdout으로 별도 보관
- `unassigned`는 학습에 자동 포함하지 말고 명시적으로 처리
- 같은 `holdoutCombinationId`의 에피소드는 반드시 같은 split에 유지
- 변환 결과의 split별 에피소드 수와 프레임 수를 출력

특히 조합 단위 분할이 중요하다. 주문 번호만 다르고 손님 외형·좌석이 같은 데이터를 서로 다른 split에 나누면 모델이 장면을 사실상 재사용할 수 있다.

또한 기존 모델이 600편 전체로 학습됐다면 기존 600편 중 일부를 새 holdout으로 삼아 구 모델과 비교할 수 없다. 구 모델은 이미 그 데이터를 봤기 때문이다.

따라서 비교는 다음처럼 해야 한다.

```text
기존 모델 vs 새 모델: 동일 조건의 신규 실전 롤아웃
새 모델의 validation/test: 새 분할 정책으로 만든 데이터
기존 600편: 새 모델의 정식 holdout으로 재사용하지 않음
```

### 3.3 실제 Qwen 녹화는 저장만 추가해서 끝나지 않음

현재 `TeleopEpisodeRecorder`는 `FirstPersonPipelineAutoLabeler`의 `VlmResult`를 저장한다. 이 값은 `unity_oracle_center_verifier` 기반의 녹화용 자동 라벨이고, 실제 Qwen 응답이 아니다.

실제 Qwen 녹화를 추가하려면 다음 시각을 모두 저장해야 한다.

```text
observation_capture_time
vlm_request_sent_time
vlm_response_received_time
vlm_effective_tick
decision
confidence
bbox
task_stage_before_response
task_stage_after_response
action_requested
action_applied
interaction_result
```

가장 중요한 규칙은 다음이다.

> Qwen 응답은 응답이 도착한 이전 프레임에 소급해서 적용하면 안 된다. 응답이 도착한 이후의 다음 유효 제어 틱부터 task 문자열과 FSM 상태를 적용해야 한다.

예를 들어 응답이 0.8초 뒤에 도착했다면, 요청 시점의 8개 프레임에 `TARGET_CONFIRMED`를 미리 붙이면 안 된다. 그것은 배포 시점에는 존재하지 않는 미래 정보를 학습 데이터에 넣는 데이터 누수다.

또한 task 문자열과 action의 시간 기준을 분리해야 한다.

```text
관측 t에서 Qwen 요청
응답 t+Δ 도착
다음 제어 틱부터 새 FSM task 적용
그 틱의 실제 적용 action을 기록
```

이 계약을 지키지 않으면 모델은 실제 운용보다 더 빠르고 정확한 VLM 정보를 보고 행동한 것처럼 학습한다.

### 3.4 bbox 기반 조준은 timestamp와 좌표계를 함께 처리해야 함

문서는 자율성 트랙에서 Qwen bbox를 활용하자고 제안한다. 방향은 타당하지만 bbox만 받아서 즉시 조준하면 안 된다.

다음을 함께 정의해야 한다.

- bbox가 어느 캡처 이미지 기준인지
- 현재 화면과 응답 이미지 사이의 시간 차이
- normalized 좌표의 원점과 y축 방향
- 카메라 FOV와 화면 종횡비
- bbox 중심 오차에 대한 yaw/pitch 제어 게인
- 응답이 오래된 경우 폐기하는 staleness threshold

현재 bbox는 검증용으로만 사용되고 있으므로, 자율성 트랙을 추가할 때는 `bbox_received_at`과 `bbox_capture_at`을 반드시 별도로 기록해야 한다.

### 3.5 반납 재시도 수정은 전용 FSM 재진입점까지 포함해야 함

현재 `DemoServeDirector`의 흐름은 다음과 같다.

1. 수거 시도 시작
2. `TryBeginCollection()` 호출
3. 항상 `SEARCH_EMPTY_TRAY`부터 시작
4. 빈 트레이를 손에 들면 반납 스테이션 접근
5. timeout 또는 실패 시 `ReturnStaleHeldItem()` 실행
6. 다음 시도에서도 `TryBeginCollection()`으로 다시 시작

따라서 “실패 시 트레이를 손에 유지”만 구현하면 충분하지 않다.

트레이를 든 채 기존 `TryBeginCollection()`에 다시 들어가면 FSM은 `SEARCH_EMPTY_TRAY`이고, 실행기는 `RETURN_TRAY`가 아니므로 interact를 차단할 수 있다.

필요한 구조는 다음과 같다.

```text
BeginCollection()
  └─ 빈손에서 SEARCH_EMPTY_TRAY 시작

BeginReturnRetry()
  └─ 빈 트레이를 이미 들고 있으면 SEARCH_TRAY_STATION 시작
```

반납 실패 후에는 트레이를 유지하고 `BeginReturnRetry()`를 호출해야 한다. 이때 다음 상태를 함께 초기화해야 한다.

- VLM 요청 generation
- station check started 여부
- 현재 FSM stage
- 반납 phase timeout
- 이전 요청의 in-flight 상태

### 3.6 반납 timeout은 전체 30초가 아니라 phase timeout으로 재시작됨

현재 코드에서는 빈 트레이를 픽업한 뒤 다음 처리가 실행된다.

```text
attemptStarted = 현재 시각
phaseTimeoutSeconds = max(10초, 20초)
```

즉 반납 단계에 들어가면 attempt 시작 시간이 다시 설정되고, 원래의 전체 30초 상한과 별개로 반납 20초가 다시 주어진다.

문서가 지적한 “전체 시간 상한이 보장되지 않는다”는 내용은 맞다. 수정 시에는 다음 중 하나를 명시해야 한다.

- 전체 deadline 하나만 사용
- 수거 탐색·픽업·반납에 별도 budget을 배정하되 합계가 전체 deadline을 넘지 않도록 함

권장 방식은 monotonic한 `cycleDeadline` 하나를 두고, 모든 phase가 `remaining = deadline - now`를 공유하는 방식이다.

### 3.7 서버 고착은 중요한 운영 리스크지만 root cause로 확정하면 안 됨

서버가 약 1.5시간마다 멈춘다는 관측은 측정 오염 위험이 크므로 반드시 처리해야 한다. 다만 현재 증거는 특정 날짜에 두 번 발생한 관측이므로 “1.5시간마다 발생하는 연결 누수”라고 확정할 단계는 아니다.

현재는 다음을 운영 규칙으로 먼저 적용하는 것이 안전하다.

- 5~10판 단위 미니 배치
- 배치 전후 health check
- `RTT=0ms`, 연속 underflow, timeout 발생 판 무효 처리
- 서버 재시작 시점과 판수 기록
- 무효 판을 성공률 분모에서 제외

이후 서버 로그에서 연결 수, in-flight 요청 수, GPU 메모리, 예외, WebSocket 상태를 확인해 root cause를 좁혀야 한다.

### 3.8 paired A/B는 seed만 고정해서 해결되지 않을 수 있음

현재 데모 배치는 `UnityEngine.Random.Range()`로 주문 번호를 무작위화하고, 일부 시작 위치·yaw도 랜덤화한다. 따라서 같은 seed와 시작 자세를 고정하자는 제안은 맞다.

하지만 Qwen 응답 지연과 VLA 청크 도착 시점이 비동기이므로 seed만 같아도 실행 순서가 완전히 같아지지 않을 수 있다.

paired A/B를 제대로 하려면 최소한 다음을 고정해야 한다.

- Unity random seed
- layout seed
- 주문 번호
- 손님 외형과 좌석 조합
- 초기 위치와 yaw/pitch
- VLM 모델 revision과 prompt
- VLM timeout 및 request interval
- VLA 서버 checkpoint와 inference 설정
- 서버 상태 및 배치 순서

가능하면 동일한 초기 상태를 복원해 A 모델과 B 모델을 연속 실행하는 방식보다, 동일한 시나리오 manifest를 두 조건에 각각 적용하는 방식이 안전하다. 한 번의 실행이 씬 상태를 바꾸기 때문이다.

---

## 4. 재학습 전 반드시 통과해야 할 체크리스트

### A. 서버·실험 환경

- [ ] health check endpoint와 판 무효 규칙 정의
- [ ] 서버 재시작 시각과 무효 판 기록
- [ ] GPU 경쟁 프로세스 제거
- [ ] VLM 모델 revision과 prompt 고정
- [ ] VLA checkpoint와 inference 설정 고정

### B. FSM·실행기

- [ ] 모델 출력 interact 양성 틱과 상승 에지 분리
- [ ] staleness로 버려진 prefix의 interact 기록
- [ ] 청크 교체로 버려진 tail의 interact 기록
- [ ] 다음 청크가 같은 상승 에지를 재제안했는지 기록
- [ ] FSM 차단 사유별 카운터 추가
- [ ] `Serve()`와 `ReturnTray()`의 `ActionResult` 기록
- [ ] `TOO_FAR`, `HAND_EMPTY`, `NOT_A_TRAY`, `NOT_FOUND` 분리
- [ ] 반납 실패 후 트레이 보존·재진입 동작 정의

### C. 데이터 변환

- [ ] 도달 불가 `(stage, result)` 조합 검증
- [ ] `splitAssignment` 반영
- [ ] `evaluationOnlyCombination` 반영
- [ ] `holdoutCombinationId` 단위 split 보존
- [ ] split별 에피소드·프레임 수 출력
- [ ] 실제 Qwen 라벨과 oracle 라벨의 source 구분
- [ ] Qwen 응답을 도착 이후 tick에만 적용

### D. 평가

- [ ] 새 데이터의 train/validation/test 분리
- [ ] 에피소드·조합 단위 분할
- [ ] 기존 600편을 새 모델의 holdout으로 재사용하지 않음
- [ ] 10판은 파일럿으로만 해석
- [ ] 30~50판은 A/B 비교용
- [ ] 50판 이상에서 신뢰구간과 함께 성능 주장
- [ ] loss가 아닌 게임 성공 지표로 비교

---

## 5. 권장 실행 순서

1. 서버 고착 대응과 판 무효 규칙 확정
2. 수거 3~5판으로 계측 정상 여부 확인
3. 수거 10판으로 실패 유형 분류
4. interact 깔때기 계측
5. 반납 timeout과 재진입 상태 전이 확인
6. 변환기의 FSM 조합 검증 추가
7. holdout/split 반영 방식 확정
8. 동일 시나리오 기반 A/B 프로토콜 확정
9. 실제 Qwen 응답 로깅·시간 정렬 배선
10. 데이터 전수 분포 재계산
11. targeted 재학습
12. 신규 holdout과 실전 롤아웃에서 평가
13. 필요할 경우 DAgger 복구 데이터 수집

---

## 6. 팀원에게 보낼 최종 메시지

수정본은 이전보다 훨씬 좋아졌고, 재학습 전에 검증해야 한다는 큰 방향에는 동의합니다. 특히 수거 FSM에서 실제로 빠진 조합을 두 개로 좁힌 점, 반납 방향 판정과 거리·손 상태 판정을 분리한 점, 정답 좌표 조준을 자율성 트랙과 분리한 점은 정확합니다.

다만 재학습을 시작하기 전에 네 가지를 먼저 확정해야 합니다.

첫째, 현재 `FSM_task_contract.py` 변환기가 런타임에 존재하지 않는 `CHECK_* + TARGET_CONFIRMED` 같은 조합을 만들 수 있으므로, 변환 결과에 도달 가능 조합 검증을 추가해야 합니다.

둘째, holdout은 단순히 평가 전용 에피소드를 제외하는 문제가 아닙니다. `splitAssignment`와 `holdoutCombinationId`를 반영해 조합 단위로 train/validation/test를 나눠야 합니다. 기존 600편 전체를 학습한 모델은 그 데이터 위에서 새 holdout 평가를 할 수 없습니다.

셋째, 실제 Qwen 녹화는 응답 JSON을 저장하는 것만으로 부족합니다. 요청 시각, 응답 도착 시각, 적용 tick, 당시 FSM 문자열, 실제 적용 action을 함께 기록해야 합니다. Qwen 응답은 도착 이전 프레임에 소급하면 안 됩니다.

넷째, 반납 재시도는 트레이를 유지하는 것만으로 해결되지 않습니다. 현재 재시도 진입점은 항상 `SEARCH_EMPTY_TRAY`부터 시작하므로, 트레이를 든 상태에서 `SEARCH_TRAY_STATION`으로 재진입하는 전용 FSM 경로가 필요합니다.

이 네 가지와 서버 무효 판정 규칙을 먼저 확정한 뒤에야 targeted 재학습의 데이터 범위와 성공 기준을 정할 수 있습니다.

최종 합의 문장은 다음이 적절합니다.

> 재학습 방향은 타당하다. 하지만 지금은 데이터를 더 넣을 단계가 아니라, 실행기·FSM·VLM·데이터 변환·평가 분할의 계약을 먼저 고정할 단계다. 계약과 계측이 통과한 뒤에만 실제 Qwen 실패·복구 데이터를 이용해 targeted 재학습을 진행한다.

---

## 7. 대조한 프로젝트 구현

- `Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs`
- `Assets/_Project/Scripts/AI/Teleop/FirstPersonPipelineAutoLabeler.cs`
- `Assets/_Project/Scripts/AI/Teleop/TeleopEpisodeRecorder.cs`
- `Assets/_Project/Scripts/AI/Teleop/Core/TeleopDatasetDtos.cs`
- `Assets/_Project/Scripts/AI/Teleop/Core/TeleopHoldoutPolicy.cs`
- `Assets/Scripts/VLA/VlaInferenceClient.cs`
- `Assets/Scripts/VLA/QwenVlmFsmClient.cs`
- `Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs`
- `Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs`
- `Assets/Scripts/InteractionSystem.cs`
- `Assets/Scripts/TrayStation.cs`
- `vla_server/FSM_task_contract.py`
- `vla_server/convert_to_lerobot.py`
- `vla_server/convert_to_lerobot_FSM.py`
- `vla_server/train_xvla.py`
