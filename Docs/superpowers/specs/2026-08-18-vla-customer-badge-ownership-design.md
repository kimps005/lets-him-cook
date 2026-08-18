# VLA 고객 배지 인식 주체 변경 설계

## 목표

트레이 획득 이후 고객 배지 번호의 시각 인식과 이동·서빙 행동을 외부 고객 판독용 VLM이 아니라 `TeamMechu/xvla-FSM-final-1110-30k` VLA가 수행하도록 변경한다.

## 현재 문제

현재 `TeleopEvalVlmFsmDriver`는 주문 모니터 번호 판독뿐 아니라 고객 배지 확인에도 `QwenVlmFsmClient`를 호출한다. 외부 VLM의 `TARGET_CONFIRMED`, `READY_TO_INTERACT`, `proposed_stage` 결과가 고객 접근·서빙 전이를 결정하므로, VLA가 동일한 1인칭 프레임을 보더라도 고객 확인의 실질적인 권한은 외부 VLM에 있다.

## 확정 계약

1. `LOOK_AT_ORDER_MONITOR`에서만 외부 VLM이 주문 모니터 번호를 읽고 `ExternalOrderMemory`에 1~15로 저장한다.
2. `LOOK_AT_SERVING_TRAY`와 `PICKUP_SERVING_TRAY`는 기존처럼 VLA가 화면과 모델 지시를 사용한다.
3. 실제 타깃 트레이를 획득하면 VLA에 다음 지시를 유지한다.

   `serve customer N TASK_STAGE=SEARCH_CUSTOMER`

4. 고객 단계에서는 외부 VLM 고객 판독 요청, `VLM_RESULT`, `TARGET_CONFIRMED`, `READY_TO_INTERACT`를 사용하지 않는다.
5. VLA는 원본 1인칭 프레임에서 고객 배지 번호를 직접 확인하고 이동·회전·접근·`interact`를 출력한다.
6. Unity 런타임은 배지 판독 결과를 추출하거나 정답 번호로 보정하지 않는다. 올바른 서빙·오배달은 실제 게임 상호작용 이벤트로만 평가한다.
7. 트레이 수거 8단계의 외부 VLM 판독 계약은 변경하지 않는다.

## 변경 범위

### 런타임

- `Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs`
  - 주문 모니터 단계의 외부 VLM 호출은 유지한다.
  - 고객 단계에서 `TryRequestServeDecision`을 호출하지 않는다.
  - 트레이 획득 이후 고객 단계는 `SEARCH_CUSTOMER` 상태와 고정 지시문으로 VLA가 계속 행동하도록 한다.
  - 수거 작업의 외부 VLM 경로는 유지한다.

### 계약 및 테스트

- `Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs`의 기존 최종 서빙 프롬프트가 모든 고객 내부 상태를 `SEARCH_CUSTOMER`로 투영하는지 회귀 검증한다.
- `Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs`에 고객 단계에서 번호와 `TASK_STAGE=SEARCH_CUSTOMER`만 전달되고 고객용 `VLM_RESULT`가 전달되지 않는 테스트를 보강한다.
- `TeleopEvalVlmFsmDriver`의 고객 단계 외부 VLM 미호출은 제어 흐름 회귀 검토와 1회 스모크 로그로 검증한다. Unity 정답 좌표를 주입하는 테스트는 만들지 않는다.

### 기록

- 구현 완료 후 `prompts_2-70.md`에 변경 목적, 파일 목록, 테스트와 스모크 결과를 append한다.

## 제어 흐름

```text
NavMesh → 배선대 앞 약 3m
  ↓
외부 VLM → 주문 모니터 번호 저장
  ↓
VLA → 트레이 시선 정렬·픽업
  ↓ 실제 타깃 트레이 보유
VLA 입력: serve customer N TASK_STAGE=SEARCH_CUSTOMER
  ↓
VLA가 프레임에서 고객 배지 확인·접근·interact
  ↓
Unity 실제 이벤트 → success 또는 wrong_serve
```

## 위험과 완화

- 고객 단계가 외부 VLM 대기 없이 연속 실행되므로 VLA가 잘못된 손님에게 접근할 수 있다. 이는 외부 판독 보정 없이 VLA 자체 인식을 평가하려는 의도된 동작이며, `wrong_serve`를 즉시 실패로 기록한다.
- VLA가 고객 배지를 읽을 수 있는지 런타임 숫자 로그만으로는 직접 증명할 수 없다. 따라서 모델에 전달되는 지시문과 원본 프레임 경로를 검증하고, 1회 스모크에서 행동 결과를 확인한다.
- 수정 범위가 서빙 고객 분기에 국한되도록 주문번호 판독과 수거 분기를 회귀 테스트한다.

## 검증 기준

1. Python FSM 계약 테스트가 모두 통과한다.
2. Unity EditMode 테스트가 모두 통과한다.
3. Unity 컴파일 오류가 없다.
4. 1회 스모크에서 트레이 획득 후 외부 고객 VLM 판독 없이 `SEARCH_CUSTOMER` 지시가 유지된다.
5. 스모크 결과에서 성공·오배달·타임아웃이 실제 게임 이벤트 기준으로 기록된다.
