# ServeMode VLA-FSM 서빙 평가 파이프라인

이 문서는 `TeamMechu/xvla-FSM-final-1110-30k` 모델을 Unity `ServeMode` 씬에서 평가할 때, 주문 모니터를 보는 순간부터 트레이를 픽업하고 고객에게 서빙하기까지의 전체 구조를 설명한다.

발표에서 기억할 핵심은 한 문장이다.

> **NavMesh가 큰 이동을 담당하고, 외부 VLM은 주문 번호만 읽으며, 마지막 트레이 조작과 고객 서빙은 VLA가 1인칭 화면을 보고 수행한다.**

---

## 1. 전체 파이프라인 한눈에 보기

```mermaid
flowchart TD
    A[롤아웃 초기화\n씬 리셋·손님 소환·주문 선택] --> B[홀 전용 NavMesh\n배식대 앞 3m 접근]
    B --> C[조리 완료 대기\n타깃 트레이가 배식대에 올라올 때까지]
    C --> D[LOOK_AT_ORDER_MONITOR]
    D --> D1[NavMesh 보조\n주문 모니터 중앙 정렬]
    D1 --> D2[VLM\n모니터에서 주문 번호 판독]
    D2 --> M[ExternalOrderMemory\n1~15 번호 저장]
    M --> E[LOOK_AT_SERVING_TRAY]
    E --> E1[트레이 중앙 정렬\n픽업 관측 준비]
    E1 --> F[PICKUP_SERVING_TRAY]
    F --> F1[VLA\n트레이 미세 접근·interact·픽업]
    F1 --> G{타깃 트레이 보유?}
    G -- 아니오 --> F
    G -- 예 --> H[홀 전용 NavMesh\n고객 좌석 앞 4m 핸드오프]
    H --> I[고객 배지 중앙 정렬\n초기 1회 + 0.75초 안정화]
    I --> J[SEARCH_CUSTOMER\nserve customer N]
    J --> J1[VLA\n배지 확인·최종 접근·interact]
    J1 --> K{주문 완료 이벤트?}
    K -- 아니오 --> J1
    K -- 예 --> L[서빙 성공]
```

### 제어권 분배

| 구간 | 주 담당 | 코드가 하는 일 | 모델이 하는 일 |
|---|---|---|---|
| 배식대 앞까지 | 홀 전용 NavMesh | 홀 경로 계산·이동 | 없음 |
| 주문 모니터 | NavMesh + 외부 VLM | 화면 중앙 정렬 | VLM이 번호 판독 |
| 트레이 관측·픽업 | FSM + VLA | 초기 정렬·안전 제약·타임아웃 | 트레이를 보고 미세 이동·interact |
| 고객 4m까지 | 홀 전용 NavMesh | 고객 좌석 앞 핸드오프 지점까지 이동 | 없음 |
| 고객 최종 서빙 | VLA | 초기 배지 정렬·interact 안전 인터록·성공 판정 | 배지 확인·최종 접근·interact |

---

## 2. 주요 컴포넌트 역할

| 컴포넌트 | 역할 |
|---|---|
| `TeleopEvalBatch` | 예약 시드 `900000~`를 사용해 여러 롤아웃을 순차 실행하고 결과 JSON을 저장한다. |
| `TeleopEvalRunner` | 한 롤아웃의 전체 오케스트레이터다. 씬 초기화, 주문 선택, NavMesh 이동, 단계별 타임아웃, 픽업·도달·서빙 판정을 담당한다. |
| `TeleopEvalVlmFsmDriver` | 최종 서빙 FSM의 런타임 드라이버다. 주문 모니터 번호 판독을 외부 VLM에 요청하고, 트레이 획득 후 고객 단계로 전환한다. |
| `FirstPersonFSMTaskStateMachine` | FSM 상태와 전이 규칙을 보관한다. 실제 모델에 전달할 태스크 문자열의 계약도 정의한다. |
| `TeleopEvalHallNavMeshAssist` | 식당 홀만 포함하는 런타임 NavMesh를 만들고, 배식대 3m·고객 4m 핸드오프 지점까지 이동한다. |
| `QwenVlmFsmClient` | Unity의 관측 카메라 프레임을 외부 VLM에 보내 주문 번호를 읽는다. |
| `VlaInferenceClient` | VLA 서버와 통신하고, VLA가 출력한 5개 행동 채널을 이동·시선·interact에 적용한다. |
| `VlaInferenceFSMInstructionBridge` | 현재 FSM 상태를 모델 입력 지시문으로 전달한다. |
| `ServingCounterManager`·게임 이벤트 | 음식이 담긴 트레이 생성, 손에 든 아이템, 주문 완료·오배달 여부를 게임 규칙으로 판정한다. |

현재 평가 서버는 다음과 같이 연결된다.

```text
Unity ServeMode
  └─ VlaInferenceClient ── WebSocket ──> ws://127.0.0.1:8766/infer
                                        serve_xvla_FSM.py
                                        checkpoint: TeamMechu/xvla-FSM-final-1110-30k
```

외부 주문 번호 판독은 현재 로그 기준 `qwen-vl-max` VLM이 담당한다.

---

## 3. 롤아웃 시작과 배식대 접근

### 3.1 롤아웃 초기화

`TeleopEvalBatch`가 시드 하나를 배정하면 `TeleopEvalRunner.RunRollout()`이 다음 순서로 시작한다.

1. 이전 롤아웃의 손님·트레이·상태를 정리한다.
2. 예약 시드를 Unity 난수에 주입한다.
3. 손님을 소환하고 주문이 발급될 때까지 기다린다.
4. 가장 작은 주문 번호를 타깃 주문으로 선택한다.
5. 해당 주문의 타깃 고객과 좌석을 평가 기준으로 기록한다.

주문 발급 대기는 기본 20초, 조리 완료 대기는 기본 45초다. 조리 대기 시간은 픽업·서빙 성능의 타이머에 포함하지 않는다.

### 3.2 홀 전용 NavMesh

주문을 선택한 뒤 로봇은 `TeleopEvalHallNavMeshAssist`를 통해 배식대(`ServingMat`) 앞 **3m 스테이징 지점**까지 이동한다.

현재 NavMesh는 씬 전체를 그대로 수집하지 않고, 홀 바닥 프록시를 사용해 다음 직사각형 범위만 베이크한다.

```text
x: 0.5 ~ 29.5
z: 0.5 ~ 13.8
```

테이블 6개에는 테이블과 주변 의자 footprint를 합친 작은 직사각형 `Not Walkable` 차단영역을 만든다. 따라서 주방·식당 외부로 빠지는 경로와 테이블 중앙을 통과하는 경로를 줄인다.

NavMesh는 목적지까지의 큰 이동을 담당하지만 트레이나 고객을 최종적으로 찾아서 interact하지는 않는다. 배식대 앞 3m에 도착하면 관측·픽업 제어권이 FSM/VLA 쪽으로 넘어간다.

---

## 4. 최종 서빙 FSM 4단계

### 4.1 `LOOK_AT_ORDER_MONITOR`

모델 지시문:

```text
look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR
```

동작 순서:

1. NavMesh 보조가 주문 모니터 방향으로 yaw와 pitch를 한 번 정렬한다.
2. 약 0.4초 동안 화면이 안정화되기를 기다린다.
3. 외부 VLM이 현재 1인칭 관측 화면을 읽어 주문 번호를 반환한다.
4. 번호가 `1~15` 범위이면 그대로 메모리에 저장하고 다음 상태로 전이한다.

중요한 점은 **Unity가 정답 주문 번호로 교정하지 않는다는 것**이다. VLM이 잘못 읽은 번호라도 유효 범위 안이면 그 번호를 그대로 사용한다. 범위를 벗어나거나 판독에 실패하면 번호를 저장하지 않고 해당 롤아웃을 중단한다.

### 4.2 `ExternalOrderMemory`

번호는 다음 두 계층에 보관된다.

```text
외부 VLM 결과
  ↓
TeleopEvalVlmFsmDriver._vlmReadOrderNumber
  ↓
TeleopEvalVlmFsmDriver._targetOrderNumber
  ↓
FirstPersonFSMTaskStateMachine.NotifyOrderNumberRead()
```

이 번호는 `LOOK_AT_ORDER_MONITOR`, `LOOK_AT_SERVING_TRAY`, `PICKUP_SERVING_TRAY` 단계에서는 모델 지시문에 노출하지 않는다. 트레이를 획득한 뒤 고객 단계에서만 지시문에 들어간다.

### 4.3 `LOOK_AT_SERVING_TRAY`

모델 지시문:

```text
acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY
```

동작 순서:

1. NavMesh 보조가 현재 배식대의 타깃 트레이가 화면 중앙에 들어오도록 시선을 정렬한다.
2. 트레이 위치를 픽업 보조 제약에 등록한다.
3. 픽업 단계로 전환하기 전 약 0.4초 기다린다.
4. 모델 지시문의 `TASK_STAGE`를 `PICKUP_SERVING_TRAY`로 변경한다.

이 단계에는 고객 번호가 없다. 모델은 트레이를 보면서 다음 단계로 준비한다.

### 4.4 `PICKUP_SERVING_TRAY`

모델 지시문:

```text
acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY
```

이제 VLA가 원본 1인칭 프레임을 보고 트레이를 화면 중앙으로 미세 조정한다. VLA의 행동 채널은 다음과 같다.

```text
a0 strafe   좌우 이동
a1 forward  전후 이동
a2 yaw      수평 회전
a3 pitch    카메라 상하 시선
a4 interact 상호작용 발화
```

픽업 성공은 단순히 `interact`를 한 번 발생시킨 것으로 보지 않는다. Unity의 손 보유 상태에서 실제 `ServingTray`가 잡혔는지를 확인한다.

정상적인 타깃 트레이를 보유한 순간:

- 픽업 단계 타이머를 종료한다.
- 서빙 단계 타이머를 새로 0초부터 시작한다.
- FSM을 `SEARCH_CUSTOMER`로 전환한다.

따라서 트레이를 실제로 들기 전에는 고객 핸드오프 단계로 넘어가지 않는다.

> 구현상 FSM 드라이버는 손에 `ServingTray`가 잡힌 사실을 먼저 감지한다. 최종 평가의 고객 이동·서빙 진행은 **타깃 주문 번호가 붙은 올바른 트레이**를 보유했을 때만 시작한다. 잘못된 트레이를 든 경우는 픽업 성공으로 집계하지 않는다.

---

## 5. 고객 핸드오프와 VLA 서빙

### 5.1 고객 4m 핸드오프

타깃 트레이를 보유하면 코드가 고객 좌석 기준으로 홀 NavMesh 경로를 계산한다.

```text
현재 위치 ── 홀 전용 NavMesh ──> 고객 좌석의 배식대 방향 4m 지점
```

이 이동은 고객을 코드로 선택하는 로직이 아니다. 고객 번호와 좌석은 평가 대상 주문에서 이미 정해진 기준점을 사용하고, NavMesh는 VLA가 처음부터 먼 거리를 탐색하지 않도록 **고정된 핸드오프 지점까지** 이동시키는 역할만 한다.

4m 지점에 도착하면 고객 배지를 한 번 화면 중앙에 맞추고 0.75초 동안 이동·interact를 멈춘다. 이후에는 카메라를 코드로 다시 조정하지 않고 VLA에 제어권을 넘긴다.

### 5.2 `SEARCH_CUSTOMER`

고객 단계에서 모델에 전달되는 지시문은 다음과 같다.

```text
serve customer N TASK_STAGE=SEARCH_CUSTOMER
```

여기서 `N`은 외부 VLM이 앞 단계에서 저장한 번호다.

현재 최종 FSM 계약에서는 고객 내부 상태가 `CHECK_NUMBER`, `TARGET_CONFIRMED`, `APPROACH_CUSTOMER`, `SERVE`, `RECHECK_TARGET`로 바뀌더라도 모델 지시문의 `TASK_STAGE`는 계속 `SEARCH_CUSTOMER`로 투영된다. 이유는 이 체크포인트가 고객 단계 전체를 하나의 학습 태스크 문자열로 학습했기 때문이다.

이 단계에서 VLA가 직접 담당하는 작업은 다음과 같다.

1. 고객 배지의 번호를 화면에서 확인한다.
2. `N`과 일치하는 고객을 찾는다.
3. 고객을 향해 이동·회전·시선 조정을 계속한다.
4. 적절한 거리에서 `interact`를 발화한다.
5. Unity의 주문 완료 이벤트가 발생하도록 서빙한다.

고객 배지를 읽기 위한 별도의 고객용 외부 VLM 호출은 현재 구조에 없다. **주문 모니터 번호는 외부 VLM, 고객 배지 확인은 VLA**라는 분리가 핵심이다.

### 5.3 interact 안전 인터록

현재 코드는 고객과의 수평거리가 `1.2m`보다 멀면 `interact`만 차단한다.

```text
거리 > 1.2m  → 이동·회전·pitch는 VLA에 계속 전달, interact만 차단
거리 ≤ 1.2m  → interact 허용
```

이 장치는 고객을 찾아주는 코드가 아니라, 4~9m 거리에서 발생하는 비정상적인 원거리 interact를 막는 안전 인터록이다.

발표 시 주의할 점은 **현재 실제 코드 값이 1.2m**라는 것이다. 고객 최종 접근 핸드오프는 4m이며, 4m에서 1.2m까지의 이동은 VLA가 담당한다.

### 5.4 10초 청크 재정렬과 타임아웃

픽업과 서빙은 각각 별도의 30초 타이머를 가진다.

```text
픽업: 30초 = 10초 × 3청크
서빙: 30초 = 10초 × 3청크
```

청크가 바뀔 때 VLA 세션·FSM·현재 위치를 리셋하지 않는다. 연속 제어를 유지하면서 다음 시점에만 목표를 한 번 다시 중앙 정렬한다.

| 시점 | 픽업 단계 | 서빙 단계 |
|---|---|---|
| 청크 1 시작 | FSM의 트레이 초기 정렬 | 고객 4m 핸드오프 후 배지 초기 정렬 |
| 청크 2 시작 | 트레이 중앙 정렬 1회 + 0.75초 안정화 | 고객 배지 중앙 정렬 1회 + 0.75초 안정화 |
| 청크 3 시작 | 트레이 중앙 정렬 1회 + 0.75초 안정화 | 고객 배지 중앙 정렬 1회 + 0.75초 안정화 |

정렬 중에는 `ActionsSuspended`와 `InteractionsSuspended`를 켠다.

- `ActionsSuspended`: VLA의 이동·yaw·pitch 행동 적용을 잠시 멈춘다.
- `InteractionsSuspended`: VLA의 `interact` 발화를 잠시 막는다.

안정화가 끝나면 두 플래그를 해제하고 VLA의 연속 제어를 재개한다.

---

## 6. FSM 상태 전이와 모델 입력

### 6.1 상태 전이

```text
BeginServe
  → LOOK_AT_ORDER_MONITOR
  → NotifyOrderNumberRead(1~15)
  → LOOK_AT_SERVING_TRAY
  → NotifyServingTrayViewReady()
  → PICKUP_SERVING_TRAY
  → NotifyServingTrayAcquired()
  → SEARCH_CUSTOMER
  → 고객 배지 확인·접근·interact
  → DONE 또는 평가 종료
```

### 6.2 모델 지시문 계약

| FSM 상태 | 실제 모델 지시문 |
|---|---|
| `LOOK_AT_ORDER_MONITOR` | `look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR` |
| `LOOK_AT_SERVING_TRAY` | `acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY` |
| `PICKUP_SERVING_TRAY` | `acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY` |
| 고객 내부 전 상태 | `serve customer N TASK_STAGE=SEARCH_CUSTOMER` |

번호 `N`은 첫 세 단계에는 숨겨져 있다. 이 구조가 학습 데이터의 태스크 분포와 맞지 않으면 안 되므로, 단계별 지시문 문자열은 임의로 바꾸면 안 된다.

---

## 7. 평가 판정 기준

`TeleopEvalRunner`는 모델 행동을 직접 성공으로 간주하지 않고 Unity 게임 상태로 판정한다.

| 지표 | 판정 기준 |
|---|---|
| 아이템 획득 | 손에 어떤 `PickupableItem`이든 잡혔는가 |
| 타깃 트레이 획득 | 타깃 주문 번호가 붙은 올바른 `ServingTray`를 잡았는가 |
| 고객 도달 | 로봇과 고객의 최소 수평거리가 `1.2m` 이하인가 |
| 서빙 성공 | 타깃 주문의 게임 상태가 `Completed`가 되었는가 |
| 오배달 | 다른 고객·다른 주문이 완료되었는가 |
| 타임아웃 | 픽업 30초 또는 타깃 트레이 획득 후 서빙 30초를 넘겼는가 |

따라서 다음 지표는 서로 다르다.

```text
고객 도달 성공 ≠ 서빙 성공
interact 발화   ≠ 실제 트레이 전달
트레이 보유     ≠ 올바른 타깃 트레이 보유
```

예를 들어 고객과 0.9m까지 가까워졌지만 올바른 주문 완료 이벤트가 발생하지 않으면 `도달=성공`, `서빙=실패`가 될 수 있다.

---

## 8. 최근 10회 스모크 결과와 해석

청크별 중앙 정렬을 적용한 최근 FSM 스모크의 결과는 다음과 같다.

| 항목 | 결과 |
|---|---:|
| 트레이 픽업 | 10/10 (100%) |
| 고객 1.2m 도달 | 4/10 (40%) |
| 최종 서빙 | 0/10 (0%) |
| 오배달 | 0/10 |
| 종료 사유 | 서빙 타임아웃 10회 |
| 평균 고객 최소거리 | 1.36m |

이 결과가 의미하는 바는 다음과 같다.

- 주문 모니터 번호 판독과 `ExternalOrderMemory` 저장은 정상 동작했다.
- 트레이 획득은 10회 모두 성공해 픽업 파이프라인은 현재 안정적이다.
- 청크 2·3 시작 시 트레이·고객 배지 중앙 정렬도 로그로 확인됐다.
- 일부 회차는 고객 0.73~0.90m까지 접근했지만 실제 서빙 완료 이벤트가 발생하지 않았다.
- 따라서 현재 병목은 주문 번호 판독이나 NavMesh의 큰 이동보다, 고객 단계에서 VLA가 배지를 유지하고 적절한 순간에 interact하는 최종 제어 구간이다.

---

## 9. 발표용 1분 설명

다음처럼 설명하면 된다.

> 평가가 시작되면 러너가 손님과 주문을 만들고, 홀 전용 NavMesh가 로봇을 배식대 앞 3m까지 이동시킵니다. 그다음 FSM의 첫 단계에서 카메라를 주문 모니터에 맞추고 외부 VLM이 번호를 읽습니다. 읽은 번호는 `ExternalOrderMemory`에 저장되지만 트레이를 집기 전까지 VLA에는 노출하지 않습니다. 이후 VLA는 트레이를 보고 직접 미세 이동과 interact를 수행합니다. 올바른 타깃 트레이를 들면 NavMesh가 고객 좌석 앞 4m까지 이동시키고, 카메라를 고객 배지에 한 번 맞춘 뒤 VLA에 제어권을 넘깁니다. 고객 배지 확인, 최종 접근, interact는 VLA가 담당하고, 실제 성공 여부는 Unity 주문 완료 이벤트로 판정합니다. 코드에는 원거리 interact 차단과 단계별 30초 타임아웃만 안전장치로 들어가 있습니다.

---

## 10. 관련 소스 파일

- [TeleopEvalRunner.cs](../Assets/Scripts/ServeMode/TeleopEvalRunner.cs) — 롤아웃 전체 제어, NavMesh 핸드오프, 타임아웃, 판정
- [TeleopEvalBatch.cs](../Assets/Scripts/ServeMode/TeleopEvalBatch.cs) — 10회 반복, 집계, JSON 저장
- [TeleopEvalVlmFsmDriver.cs](../Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs) — 외부 VLM 주문 번호 판독과 FSM 런타임 전이
- [TeleopEvalHallNavMeshAssist.cs](../Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs) — 홀 전용 NavMesh와 중앙 정렬 보조
- [FirstPersonFSMTaskStateMachine.cs](../Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs) — FSM 상태·전이·모델 지시문 계약
- [VlaInferenceClient.cs](../Assets/Scripts/VLA/VlaInferenceClient.cs) — VLA 추론 결과를 이동·시선·interact로 적용
- [FirstPersonFSMTaskStateMachineTests.cs](../Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs) — FSM·청크 정렬 계약 테스트

