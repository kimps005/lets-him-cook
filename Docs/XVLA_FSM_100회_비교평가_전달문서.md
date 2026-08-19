# X-VLA FSM 학습 전후 100회 비교 평가 전달 문서

작성 기준일: 2026-08-19 (KST)  
목적: 학습한 X-VLA와 학습하지 않은 X-VLA의 엔드투엔드 서빙 성능을 공정하게 비교하고, 발표에 사용할 수 있는 재현 가능한 근거를 남긴다.

## 1. 팀원에게 전달할 핵심 원칙

이번 비교에서 서로 달라야 하는 것은 **X-VLA 모델 가중치**뿐이다. 다음 항목은 두 실험에서 반드시 동일하게 유지한다.

- Unity 프로젝트 소스와 씬
- Unity 버전, 빌드/Play Mode 실행 방식
- FSM 평가 런처와 런타임 하네스
- VLA 서버의 입력 전처리, 출력 후처리, action schema, 추론 주기
- GPU, device, dtype, 이미지 해상도
- 외부 Qwen VLM의 모델, endpoint, 프롬프트, 환경 변수
- 고객/트레이/주문 배치, NavMesh, 상호작용 거리, 타임아웃, 청크 구조
- random seed 범위와 실행 순서
- 평가 메뉴와 평가 JSON 집계 방식

즉, `trained checkpoint`와 `untrained checkpoint`를 같은 실험 장치에 번갈아 장착하는 A/B 테스트로 진행한다. Unity 코드나 평가 파라미터를 모델별로 바꾸면 모델 학습 효과가 아니라 실험 조건 차이를 측정하게 된다.

## 2. 문서와 소스의 우선순위

평가 조건은 다음 우선순위로 해석한다.

1. 현재 실행되는 소스 코드와 실행 시 생성된 JSON/서버 로그
2. 이 문서
3. 과거 인수인계 문서와 실험 기록

`Docs/ContinuationPrompt_2026-08-19.md`는 과거 작업을 이어가기 위한 참고 문서다. 해당 문서에는 고객 핸드오프 4m, 상호작용 1.2m, 픽업/서빙 10초×3과 같은 이전 조건이 기록되어 있지만, 현재 소스의 공식 비교 조건은 아래 표와 다르다. 과거 10회 결과와 현재 100회 결과를 한 표에 섞지 않는다.

## 3. 비교할 모델과 서버 계약

### 3.1 학습 모델

- checkpoint: `TeamMechu/xvla-FSM-final-1110-30k`
- 서버: `vla_server/serve_xvla_FSM.py`
- 포트: `8766`
- 모델 계열: `X-VLA-FSM`

### 3.2 비학습 기준 모델

기준 모델은 `lerobot/xvla-base`의 **학습되지 않은 원본 가중치**를 사용한다. 현재 공통 `load_policy`가 이 모델을 로드하고 동일한 5채널 Unity 어댑터를 적용할 수 있으므로, 별도의 임의 FSM 이름을 붙인 checkpoint를 만들 필요가 없다.

현재 `serve_xvla_FSM.py`에는 학습된 FSM checkpoint 오사용을 막기 위한 이름 가드가 있다. 이 가드는 학습 모델에는 유지하되, 정확히 `lerobot/xvla-base`인 비학습 기준선은 허용하도록 수정되어야 한다. 수정된 서버에서는 다음 명령을 사용한다.

```powershell
python vla_server/serve_xvla_FSM.py `
  --checkpoint "lerobot/xvla-base" `
  --device cuda `
  --port 8766
```

`lerobot/xvla-base`를 legacy 서버 `serve_xvla.py`/8765에서 실행하지 않는다. 비학습 모델도 학습 모델과 같은 `serve_xvla_FSM.py`/8766 경로를 사용해야 한다. 서버 시작 로그에는 `checkpoint_kind=untrained_base`가 출력되어야 한다.

비학습 기준 모델의 공정성 조건은 다음과 같다.

- 원본 X-VLA base 가중치를 추가 학습하지 않았을 것
- 학습 모델과 동일한 observation processor와 action adapter를 사용할 것
- 동일한 5채널 action schema와 FSM `TASK_STAGE` instruction contract를 사용할 것
- 서버가 요구하는 모델 설정과 checkpoint 로딩 구조를 만족할 것
- 정확한 checkpoint ID `lerobot/xvla-base`와 revision을 실험 기록에 명시할 것

네트워크가 차단된 환경에서 이미 Hugging Face cache가 준비되어 있다면 다음처럼 오프라인 로딩을 사용할 수 있다. cache가 없는 컴퓨터에서 이 옵션을 켜면 실패하므로, 먼저 `lerobot/xvla-base`를 정상 다운로드해야 한다.

```powershell
$env:HF_HUB_OFFLINE = "1"
python vla_server/serve_xvla_FSM.py `
  --checkpoint "lerobot/xvla-base" `
  --device cuda `
  --port 8766
```

## 4. 현재 평가 파이프라인

### 4.1 실행 구조

평가는 Unity Play Mode에서 `TeleopEvalLauncher`가 런타임 평가 하네스를 조립한 뒤, 각 rollout을 초기화하고 VLA 정책을 연결하여 진행한다.

```text
Unity Play Mode
  └─ TeleopEvalLauncher
      └─ TeleopEvalBatch (100회, seed 900000~900099)
          └─ TeleopEvalRunner (rollout 1회)
              ├─ 씬/고객/주문 초기화
              ├─ 가장 작은 주문 번호를 타깃으로 결정
              ├─ 조리 완료 대기
              ├─ FirstPerson FSM 시작
              ├─ VLM: 주문 모니터 숫자 판독
              ├─ VLA: 서빙 트레이 탐색/픽업
              ├─ NavMesh assist: 고객 근처 접근
              ├─ VLA: 고객 접근 및 interact
              └─ 실제 게임 이벤트로 성공/실패 판정
```

런타임 하네스는 평가 시작 시 동적으로 구성되며, 평가 종료 후 Play Mode를 끄면 정리된다. 씬에 평가용 오브젝트를 영구 저장하지 않는다.

### 4.2 rollout 초기화

각 rollout은 독립적으로 다음을 수행한다.

1. 홀과 주문 상태를 reset한다.
2. `UnityEngine.Random.InitState(seed)`를 호출한다.
3. 고객 5명을 생성한다.
4. 가장 작은 주문 번호를 타깃 주문으로 정한다. 모델이 고르는 것이 아니라 평가 러너가 결정한다.
5. NavMesh assist가 직원을 서빙 매트 근처로 이동시킨다.
6. 타깃 주문의 조리 완료를 최대 45초까지 기다린다.
7. FSM과 VLA 정책을 시작한다.

주문 대기 최대 시간은 20초, 조리 대기 최대 시간은 45초다. 이 초기화/조리 대기 시간은 트레이 픽업 30초와 서빙 30초의 phase timer와 별개다.

### 4.3 현재 FSM 단계

현재 외부 Qwen VLM은 주문 모니터에서 숫자를 읽는 역할만 담당한다. 고객 접근과 최종 interact는 VLA 및 Unity FSM이 처리한다.

```text
LOOK_AT_ORDER_MONITOR
  └─ Qwen VLM이 주문 번호 1~15 판독
LOOK_AT_SERVING_TRAY
  └─ 서빙 트레이를 바라보는 단계
PICKUP_SERVING_TRAY
  └─ VLA가 트레이를 집도록 시도
SEARCH_CUSTOMER
  └─ 타깃 고객 근처로 이동하고 고객 배지/상호작용을 수행
```

주문 번호가 유효하지 않으면 Unity가 임의의 번호로 보정하지 않는다. 해당 rollout은 정상적인 성공 후보가 아니라 실패로 종료되며, JSON의 종료 사유를 확인해야 한다.

### 4.4 VLA 입력과 출력

- WebSocket 비동기 추론
- 정책 action 소비 주기: 10Hz
- 카메라 캡처 크기: 512×288 JPEG
- action 채널 수: 5
- action 순서: `strafe`, `forward`, `yaw`, `pitch`, `interact`
- `interact`는 임계값 0.5 이상이고, 직전 프레임이 비활성인 상승 에지일 때 발화한다.
- action chunk는 Active/Next 이중 버퍼로 처리한다.
- 오래된 chunk는 건너뛰며, 새 action이 없으면 이동을 멈춘다.
- 추론 요청 watchdog은 3초다.

VLA 서버가 `TASK_STAGE`를 포함한 instruction contract를 요구하므로 학습 모델과 비학습 모델 모두 동일한 FSM stage instruction을 받아야 한다. 어느 모델에서든 instruction을 생략하거나 문구를 다르게 보내지 않는다.

### 4.5 현재 거리와 보조 제어

거리 관련 값은 서로 다른 목적을 가진다.

| 값 | 현재 값 | 의미 |
|---|---:|---|
| 고객 도달 평가 반경 | 1.2m | `minDistanceToCustomer <= 1.2m`이면 reach 성공 |
| 고객 NavMesh 핸드오프 | 2.0m | NavMesh assist가 직원을 고객 주변으로 이동시킨 뒤 VLA에 넘기는 거리 |
| 고객 interact 허용 거리 | 2.5m | 이 거리 이내에서만 interact 발화가 실제 상호작용 후보가 됨 |
| 고객 배지 안정화 | 0.75초 | 고객 배지를 바라본 뒤 안정화하는 시간. 위치를 코드로 고정하는 시간이 아님 |
| 픽업 first-person 타깃팅 | 3.0m / 8.0m | 픽업 시 관측 카메라 기반 타깃팅 보조 범위 |
| 서빙 매트 접근 | 3.0m | 조리 완료 후 서빙 매트 주변으로 이동하는 초기 보조 |

고객 단계에서 NavMesh assist는 고객을 정확한 한 점에 순간이동시키지 않는다. 직원 현재 위치를 기준으로 고객 주변의 접근 가능한 NavMesh 위치를 선택해 이동 보조를 수행한다. 이후 최종 고객 접근과 interact 판단은 VLA/게임 FSM이 담당한다.

### 4.6 phase timeout과 chunk

#### 트레이 픽업

- 총 제한 시간: 30초
- chunk: `10초 + 10초 + 10초`
- 총 3개 chunk
- 현재 픽업 흐름은 과거에 픽업률 100%가 관찰되었던 baseline 흐름으로 복원되어 있다.
- chunk가 바뀌어도 주문 모니터를 다시 읽는 per-chunk retry를 수행하지 않는다.
- 주문 번호를 첫 단계에서 읽지 못하면 다음 chunk에서 숫자 판독을 자동으로 보정하지 않는다.

#### 고객 서빙

- 총 제한 시간: 30초
- chunk: `10초 + 5초 + 5초 + 5초 + 5초`
- 총 5개 chunk
- 첫 chunk는 10초, 이후 네 chunk는 각 5초다.
- 새 chunk마다 고객 주변 2m 접근 보조와 고객 배지 정렬/0.75초 안정화가 수행될 수 있다.
- 이동 action은 계속 전달되지만, interact는 현재 고객 interact 허용 거리 2.5m 안에서만 유효하다.

청크 전환은 모델에게 트레이나 고객을 코드로 강제해 주는 동작이 아니다. 제한된 시간 동안 같은 FSM stage에서 재탐색/재정렬 기회를 주는 평가 제어다.

## 5. 공식 성공/실패 지표

100회 평가에서 분모는 원칙적으로 100이다. 단, 환경 오류로 rollout 자체가 유효하게 시작되지 않은 경우에는 해당 사실을 숨기지 말고 `setup_failed` 또는 `watchdog`로 별도 보고한다. 유효 rollout이 100회가 아니면 “100회 공식 비교”로 발표하지 말고 재실행한다.

### 5.1 1차 지표

| 지표 | 판정 기준 | 발표 용도 |
|---|---|---|
| Reach rate | 타깃 고객까지 수평 최소거리가 1.2m 이하가 된 rollout 비율 | 고객 접근 능력 |
| Serving success rate | 타깃 주문의 실제 `OrderState.Completed` 이벤트가 발생한 rollout 비율 | 최종 엔드투엔드 성능 |
| Wrong serve rate | 잘못된 고객/주문에 서빙한 게임 이벤트 비율 | 안전성/오배달 |

서빙 성공은 단순히 “고객 근처에 갔다” 또는 “interact action을 발화했다”가 아니다. 올바른 트레이/주문과 고객을 대상으로 실제 게임 주문 상태가 완료되어야 한다.

### 5.2 진단 지표

다음 지표는 원인 분석용이며, 단독으로 서빙 성공으로 해석하지 않는다.

- `heldItem`: 아무 아이템이나 획득한 rollout 비율
- `heldTargetTray`: 타깃 트레이를 획득한 rollout 비율
- `firstHoldSeconds`: 최초 아이템 획득 시점
- `targetTrayHoldSeconds`: 타깃 트레이 획득 시점
- `minDistanceToServingMat`: 서빙 매트까지의 최소 거리
- `anyInteract`: interact를 한 번이라도 발화한 rollout 비율
- `firesHoldingTargetTray`: 타깃 트레이를 든 상태에서 interact한 횟수/rollout
- `minFireDistanceMeters`: interact 발화 순간 고객까지의 최소 거리
- `terminationReasons`: `success`, `timeout`, `wrong_serve`, `target_lost`, `setup_failed`, `watchdog`별 개수

특히 `heldTargetTray`가 높고 `Serving success`가 낮으면 픽업이 아니라 고객 접근/배지 정렬/interact/게임 이벤트 연결 구간이 병목일 가능성이 높다. 이것은 원인 가설이지, 지표만으로 확정하는 결론은 아니다.

### 5.3 신뢰구간과 성능 향상 계산

현재 배치 집계기는 reach rate와 serving success rate에 95% Wilson confidence interval을 계산한다. 발표 표에는 점추정치와 함께 JSON의 CI를 사용한다.

두 모델의 비교값은 다음처럼 계산한다.

```text
절대 향상도(pp) = 학습 모델 성공률 - 비학습 모델 성공률

상대 향상률(%) =
  (학습 모델 성공률 - 비학습 모델 성공률)
  / 비학습 모델 성공률 × 100
```

비학습 모델 성공률이 0이면 상대 향상률은 정의하지 않고 절대 향상도(pp)만 보고한다. 예를 들어 12/100에서 27/100이 되면 `+15.0%p`, 상대 향상률은 `125%`다.

## 6. 두 사람이 반드시 동일하게 실행할 절차

### 실행 전 공통 확인

1. Unity와 VLA 서버의 기존 프로세스를 정리한다. 같은 포트에 서버가 두 개 떠 있지 않아야 한다.
2. 두 실험 모두 같은 작업 트리/commit, 같은 씬, 같은 평가 소스를 사용한다.
3. Play Mode를 새로 시작한다. 이전 10회/1회 평가의 런타임 하네스나 상태를 재사용하지 않는다.
4. 수동 조작, oracle hint, 고객 좌표 주입, 결과 후처리 보정을 사용하지 않는다.
5. 공식 평가 중에는 진단용 VLM 프레임 덤프나 별도 디버그 모드를 켜지 않는다. 켠다면 두 모델에서 동일하게 켜야 하며, 공식 결과와 분리한다.

### 모델별 서버 시작

모델 하나당 서버를 하나만 실행한다. Python 환경은 두 모델에서 동일해야 한다.

```powershell
python vla_server/serve_xvla_FSM.py `
  --checkpoint "<CHECKPOINT_ID_OR_LOCAL_PATH>" `
  --device cuda `
  --port 8766
```

시작 직후 health를 확인한다.

```powershell
$health = Invoke-RestMethod http://127.0.0.1:8766/health
$health | ConvertTo-Json -Depth 5
```

다음을 기록한다.

- 실제 checkpoint ID와 revision 또는 로컬 경로
- 서버 시작 로그 경로와 checkpoint 로딩 한 줄
- health JSON의 `status`, `device`, `model_family`, `instruction_contract`
- Python 환경, GPU, dtype
- 서버 시작 시각

`model_family`가 `X-VLA-FSM`이 아니거나 instruction contract가 학습 모델과 다르면 실행하지 않는다.

### Unity 100회 실행

1. Unity Play Mode를 시작한다.
2. 평가 씬과 카메라가 정상 초기화될 때까지 기다린다.
3. 메뉴에서 `Tools/VLA 평가/FSM 게이트 100회 시작`을 선택한다.
4. 100회가 끝날 때까지 수동 입력을 하지 않는다.
5. Console에 출력된 JSON 경로를 저장한다.
6. Play Mode를 종료하고, 다음 모델을 실행하기 전에 서버도 중지 후 새 checkpoint로 다시 시작한다.

`FSM 스모크 10회 시작`과 `FSM 주문번호 판독 진단 1회`는 연결 확인용이다. 최종 발표 수치에는 사용하지 않는다.

### 실행 순서

권장 순서는 다음과 같다.

1. 비학습 기준 모델 100회
2. 서버 중지 및 health/로그 확인
3. 학습 모델 100회

반대 순서로 실행해도 되지만, 한 번 정한 순서를 기록한다. 두 모델 모두 seed는 동일한 `900000~900099`를 사용해야 한다.

## 7. 공식 결과 검증 체크리스트

각 JSON에서 다음을 확인한다.

- `rollouts == 100`
- `seedBase == 900000`
- seed가 `900000`부터 `900099`까지 순서대로 사용됨
- `gates.reachRate`, `gates.serveRate`, `gates.reachCI`, `gates.serveCI` 존재
- `terminationReasons` 합계가 100
- `setup_failed`와 `watchdog`가 있으면 원인과 함께 별도 기록
- `wallSeconds` 기록
- 각 rollout에 `reached`, `served`, `wrongServe`, `heldTargetTray`, `interactFires`, `reason`이 존재
- 서버 로그에 checkpoint가 의도한 모델로 기록됨
- Unity 실행 중 예외, WebSocket 연결 실패, 포트 충돌, checkpoint 재로딩 실패가 없었음

다음 상황이면 해당 배치를 발표용 결과로 채택하지 않고, 원인을 기록한 뒤 100회 전체를 다시 돌린다.

- 서버가 중간에 재시작되었거나 다른 checkpoint로 동작함
- Unity가 Play Mode에서 예외/컴파일 오류로 일부 rollout을 건너뜀
- 포트 8766에 다른 서버가 연결됨
- 비학습 모델이 FSM 호환이 아니어서 legacy 서버로 우회함
- 두 실험의 거리/타임아웃/chunk/VLM 설정이 다름
- 100회가 아닌데 성공률 분모를 임의로 100으로 맞춤

환경 장애로 발생한 실패와 모델이 정책적으로 실패한 `timeout`/`wrong_serve`는 구분한다. 환경 장애를 모델 실패로 합산하거나, 모델 실패를 환경 장애로 제외하면 안 된다.

## 8. 최종 보고 표 양식

| 지표 | 비학습 X-VLA | 학습 X-VLA | 절대 향상도 | 상대 향상률 | 95% CI / 비고 |
|---|---:|---:|---:|---:|---|
| Reach rate |  |  |  |  |  |
| Serving success rate |  |  |  |  |  |
| Wrong serve rate |  |  |  |  |  |
| Target tray pickup rate |  |  |  |  | 진단 지표 |
| Any interact rate |  |  |  |  | 진단 지표 |
| 평균 최소 고객 거리 |  |  |  |  | 낮을수록 접근 양호 |
| `timeout` |  |  |  |  | 종료 사유 |
| `setup_failed` / `watchdog` |  |  |  |  | 환경 유효성 |

표 아래에 다음 메타데이터를 붙인다.

```text
학습 모델 checkpoint:
비학습 모델 checkpoint:
모델 revision:
Unity commit 또는 작업 트리 식별자:
Unity 버전:
VLA 서버 명령/포트:
VLA health JSON:
Qwen VLM 모델/endpoint:
GPU/device/dtype:
seedBase / rollouts:
비학습 JSON 경로:
학습 JSON 경로:
서버 로그 경로:
```

## 9. 발표 때 사용할 해석 순서

발표에서는 최종 서빙 성공률을 첫 번째로 제시하고, 그 다음에 실패 지점을 funnel 형태로 설명한다.

```text
100회 rollout
  → 타깃 트레이 획득
  → 고객 1.2m 도달
  → interact 시도
  → 올바른 주문 완료
```

권장 설명 문장은 다음과 같다.

> 두 조건은 동일한 Unity FSM 평가 하네스, 동일한 seed 100개, 동일한 VLM 및 서버 계약으로 고정하고 X-VLA checkpoint만 교체했다. 따라서 두 결과의 차이는 해당 실험 범위에서 X-VLA 학습이 평가 지표에 미친 효과로 해석한다. 단, 비학습 모델의 FSM adapter/preprocessor가 학습 모델과 완전히 동일한지 먼저 검증했다.

발표 시 다음을 구분해서 말한다.

- `Reach rate` 상승: 고객에게 접근하는 능력의 개선
- `Target tray pickup rate` 상승: 트레이 인식/획득 구간의 개선
- `Serving success rate` 상승: 올바른 주문을 실제 게임 이벤트로 완료하는 엔드투엔드 개선
- `Wrong serve rate` 하락: 안전성 개선
- interact 발화 횟수 증가만으로 성공률 개선을 주장하지 않음
- 95% CI가 크게 겹치거나 표본 100회에서 차이가 작으면 “개선 경향”으로 표현하고 확정적 우월성으로 과장하지 않음

특히 픽업률은 높지만 최종 서빙 성공률이 낮은 경우, “모델이 트레이를 못 집어서 실패했다”고 단정하지 않는다. 고객 근접 거리, interact 순간 거리, 고객 배지 정렬, 실제 `OrderState.Completed` 이벤트, timeout 위치를 함께 확인한다.

## 10. 이번 비교에서 제외할 것

- `ContinuationPrompt_2026-08-19.md`에 기록된 과거 4m/1.2m/10초×3 조건
- 과거 `teleop_eval_10회_*.json` 결과를 현재 100회 표에 혼합
- legacy `serve_xvla.py`/8765와 FSM `serve_xvla_FSM.py`/8766의 결과 직접 비교
- oracle hint 또는 코드로 고객/트레이 위치를 강제한 결과
- 학습 모델과 비학습 모델에 서로 다른 Qwen VLM을 사용한 결과
- 픽업만 성공하고 실제 주문 완료가 발생하지 않은 결과를 서빙 성공으로 계산
- 환경 오류 rollout을 임의로 삭제한 뒤 성공률을 재계산한 결과

## 11. 근거가 되는 현재 소스

- `Assets/Scripts/ServeMode/TeleopEvalRunner.cs`: phase timeout, 고객 거리, 고객 접근 보조, 성공/실패 판정
- `Assets/Scripts/ServeMode/TeleopEvalBatch.cs`: 100회 배치, seed, aggregate, Wilson CI, JSON 생성
- `Assets/Editor/TeleopEvalLauncher.cs`: 공식 평가 메뉴와 runtime harness 구성
- `Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs`: FSM 단계와 주문 번호 판독 흐름
- `Assets/Scripts/VLA/VlaInferenceClient.cs`: WebSocket, 10Hz action, chunk buffer, interact edge
- `Assets/Scripts/VLA/VlaInferenceFSMInstructionBridge.cs`: FSM stage instruction 연결
- `Assets/Scripts/ServeMode/QwenVlmFsmClient.cs`: 외부 주문 번호 VLM 호출
- `vla_server/serve_xvla_FSM.py`: FSM 서버 checkpoint/health/instruction contract
- `vla_server/README_FSM.md`: FSM 서버 실행 계약

이 문서와 현재 소스가 충돌하면 실행 직전의 소스와 JSON/서버 로그를 우선하고, 변경된 조건은 두 모델 모두에 적용한 뒤 다시 비교한다.
