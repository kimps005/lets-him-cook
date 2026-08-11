# 재학습 방향 검토 및 팀 전달안

## 1. 결론

재학습 방향 자체는 타당하다. 특히 다음 문제에 대한 진단은 중요하다.

- 학습 데이터에서 `RECHECK` 상태와 실패 후 복구 시퀀스가 부족하다.
- `TARGET_NOT_CONFIRMED` 사례가 수거 데이터에 사실상 없다.
- 실전에서는 모델이 `UNCLEAR`와 `RECHECK` 상태에 오래 머물 가능성이 있다.
- 픽업 데이터의 양이 많아도 타깃이 화면 밖에 있을 때의 복구 행동은 학습되지 않았을 수 있다.

다만 지금 바로 재학습을 시작해서는 안 된다. 현재 실패는 다음 세 계층으로 분리해서 확인해야 한다.

1. VLA 정책이 `interact=1`을 출력하지 않은 경우
2. `interact=1`을 출력했지만 staleness, 청크 교체, 상승 에지 처리 때문에 실행되지 않은 경우
3. interact가 실행됐지만 FSM 차단, 조준, 거리 또는 게임 판정 때문에 실패한 경우

따라서 우선순위는 `측정 → 코드/FSM 확인 → 데이터 재구성 → targeted 재학습`이다.

---

## 2. 팀원에게 전달할 메시지

재학습 방향 문서 확인했습니다.

전체적인 진단 방향에는 동의합니다. 특히 학습 데이터에 `RECHECK`, `TARGET_NOT_CONFIRMED`, 실패 후 복구 시퀀스가 부족하고, 실전에서 모델이 해당 상태에 오래 머문다는 문제 제기는 타당해 보입니다.

다만 지금 바로 재학습에 들어가는 것은 보류했으면 합니다. 현재는 데이터 문제와 실행기/FSM 문제를 완전히 분리하지 못한 상태입니다.

현재 실패 원인은 최소한 다음 세 가지로 나눠서 확인해야 합니다.

1. 모델이 `interact=1`을 출력하지 않은 경우
2. 모델은 `interact=1`을 출력했지만 staleness 또는 청크 교체 때문에 실행되지 않은 경우
3. interact가 실행됐지만 FSM 차단, 조준, 거리, 게임 판정 때문에 실패한 경우

현재 `VlaInferenceClient.cs`에서는 FSM 단계가 맞지 않으면 interact를 차단하고 있고, staleness가 발생하면 청크 앞부분을 건너뜁니다. 따라서 단순히 “발화가 없었다”는 로그만으로는 재학습 문제라고 결론 내리기 어렵습니다.

먼저 아래 측정을 부탁드립니다.

### 2.1 트레이 수거 기준선 측정

최소 10판을 동일한 조건에서 실행하고 다음을 기록해야 합니다.

- 전체 성공률
- 첫 번째 시도 성공률
- 단계별 체류 시간
- `SEARCH_EMPTY_TRAY`
- `CHECK_EMPTY_TRAY`
- `APPROACH_EMPTY_TRAY`
- `RECHECK_EMPTY_TRAY`
- `SEARCH_TRAY_STATION`
- `CHECK_TRAY_STATION`
- `RECHECK_TRAY_STATION`
- `RETURN_TRAY`

특히 반납 단계에서 timeout이 발생했을 때 다음을 확인해야 합니다.

- 트레이를 계속 손에 들고 있는가
- 트레이가 바닥이나 다른 위치로 정리되는가
- 다음 시도가 `RETURN_TRAY`부터 시작하는가
- 아니면 `SEARCH_EMPTY_TRAY`부터 다시 시작하는가

문서에 “3회 재시도가 실질적으로 1회가 된다”는 내용이 있으므로, 이 부분은 실제 상태 전이 로그로 확정해야 합니다.

### 2.2 interact 원인 분리 계측

서빙과 수거를 각각 측정해서 다음 카운터를 분리해야 합니다.

- 모델 출력 청크에 포함된 `interact=1` 개수
- staleness로 스킵된 틱 안의 `interact=1` 개수
- 실제 `ApplyAction`까지 도달한 `interact=1` 개수
- FSM에서 차단된 횟수
- 차단 사유별 횟수
- `InteractionSystem.Serve()` 호출 횟수
- `InteractionSystem.ReturnTray()` 호출 횟수
- 실제 게임 성공 횟수
- 쿨다운 또는 상승 에지 처리로 무시된 횟수

현재 `InteractFireCount`는 실제 성공 횟수라기보다 상호작용 시도 횟수에 가까우므로, 이 값을 성공률 계산에 그대로 사용하면 안 됩니다.

최종적으로는 다음 표를 만들 필요가 있습니다.

| 구분 | 횟수 |
|---|---:|
| 모델이 interact 출력 | |
| staleness로 스킵 | |
| FSM 차단 | |
| 게임 API 호출 | |
| API 실패 | |
| 실제 성공 | |

staleness나 FSM 차단 비율이 높으면 재학습보다 실행기나 FSM을 먼저 수정해야 합니다.

### 2.3 데이터셋 수치 전수 재검증

문서의 서빙 프레임 분포는 일부 파일을 기반으로 한 표본이므로, 서빙 전체 파일에 대해 다시 계산해야 합니다.

확인할 항목은 다음과 같습니다.

- 서빙 전체 에피소드 수
- 수거 전체 에피소드 수
- 단계별 에피소드 수
- 단계별 프레임 수
- `TARGET_NOT_CONFIRMED`의 에피소드 비율과 프레임 비율
- `RECHECK_TARGET`, `RECHECK_TRAY_STATION`의 실제 프레임 비율
- 동일 에피소드가 train/test에 섞이지 않는지

에피소드에 한 번 등장했다는 것과 프레임의 0.1%를 차지한다는 것은 의미가 다르므로, 두 분모를 계속 구분해야 합니다.

### 2.4 기존 라벨과 실제 Qwen 라벨 구분

현재 FSM 변환기는 기존 녹화의 `candidateOracle`, `targetVisible`, 성공 이벤트를 이용해 보수적으로 라벨을 재구성합니다.

이 방식은 기존 데이터 정리에는 유용하지만, 실제 Qwen이 실패하면서 만든 `UNCLEAR`나 `NOT_CONFIRMED`를 그대로 재현하는 것은 아닙니다.

새 데이터를 수집할 때는 실제 Qwen 응답을 함께 저장해야 합니다.

- 원본 이미지
- Qwen 응답 JSON
- decision
- confidence
- proposed stage
- bbox
- VLM 응답 시간
- 당시 FSM stage
- 모델에 전달된 최종 task 문자열
- 실제 action
- 상호작용 성공 여부

이 정보가 있어야 나중에 VLM 문제인지, VLA 문제인지, 실행기 차단 문제인지 구분할 수 있습니다.

### 2.5 재학습 데이터 구성

재학습을 하더라도 기존 데이터에 에피소드 수만 추가하는 방식은 피해야 합니다. 다음 상황을 의도적으로 포함해야 합니다.

- 타깃이 화면 밖에 있는 상태
- 타깃을 찾기 위해 회전하는 상태
- 타깃을 잠깐 찾았다가 다시 잃는 상태
- 잘못된 트레이를 바라보는 상태
- 음식이 든 트레이를 빈 트레이로 오인하는 상태
- 반납대를 찾았지만 중앙에서 벗어난 상태
- `TARGET_UNCLEAR` 이후 재탐색하는 상태
- `TARGET_NOT_CONFIRMED` 이후 다른 대상을 찾는 상태
- 반납 직전 interact가 실패한 뒤 다시 시도하는 상태

특히 수거 데이터에는 다음 조합이 필요합니다.

```text
RETURN_TRAY + TARGET_UNCLEAR
RETURN_TRAY + TARGET_NOT_CONFIRMED
SEARCH_TRAY_STATION + TARGET_NOT_CONFIRMED
RECHECK_TRAY_STATION + TARGET_UNCLEAR
```

단순히 문자열만 인위적으로 조합하면 안 됩니다. 해당 프레임의 시각, 행동, FSM 상태가 실제로 그 조합을 설명해야 합니다.

### 2.6 학습 결과 평가

현재 학습 스크립트는 전체 데이터셋을 학습하고 loss를 기록하지만 별도의 에피소드 단위 validation/holdout 평가가 없습니다.

따라서 최소한 에피소드 단위로 다음을 분리해야 합니다.

- train 70%
- validation 15%
- holdout test 15%

프레임 단위 분할은 금지해야 합니다. 같은 에피소드의 인접 프레임이 train/test에 섞이면 데이터 누수가 발생합니다.

새 모델은 loss가 아니라 다음 게임 지표로 비교해야 합니다.

- 서빙 첫 시도 성공률
- 수거 첫 시도 성공률
- 전체 성공률
- `RECHECK` 체류 시간
- 타깃 화면 이탈률
- interact 출력 recall
- 실제 상호작용 성공률
- timeout 비율
- 평균 RTT
- 서버 underflow/staleness 횟수

재학습 후에도 interact 출력 자체가 늘지 않거나 발화 0회 비율이 그대로라면, 데이터를 더 넣지 말고 진단 방향을 다시 봐야 합니다.

---

## 3. 기술적으로 확인된 주의점

### 3.1 staleness 분석은 계측 후 확정

RTT 800ms, 10Hz이면 청크 앞부분 약 8틱이 스킵될 수 있다는 산술은 맞습니다.

하지만 실제 코드에는 사용 가능한 틱이 없는 청크를 교체하지 않는 방어 로직이 있으므로, 청크 꼬리 손실량은 로그로 확인해야 합니다.

확인해야 할 값은 다음과 같습니다.

```text
capture_time
arrival_time
skip
activeCursor
chunk replacement
discarded remaining ticks
underflow ticks
interact in skipped ticks
```

### 3.2 interact 카운터의 의미 확인

`InteractFireCount`가 증가했다고 해서 실제 게임 상호작용이 성공했다는 뜻은 아닙니다.

다음은 반드시 별도 값이어야 합니다.

```text
requested
fired
fsm_blocked
api_called
api_succeeded
gameplay_succeeded
```

### 3.3 FSM 재라벨링의 한계

기존 녹화에서 oracle 정보만으로 만드는 `RECHECK`와 `UNCLEAR`는 실제 Qwen 실패 분포와 다를 수 있습니다.

새 학습 데이터에는 실제 Qwen 응답과 실패 후 복구 행동이 들어가야 합니다. 그렇지 않으면 모델은 실제 실패 상황이 아니라 성공 시연에서 합성된 FSM 문자열만 학습할 수 있습니다.

---

## 4. 권장 실행 순서

1. 수거 10판 기준선 확보
2. interact 원인 분리 계측
3. 반납 timeout과 retry 상태 확인
4. 서빙·수거 데이터 분포 전수 계산
5. validation/holdout 분리
6. 조준 고정과 FSM 차단 문제 확인
7. 실제 Qwen 기반 실패·복구 데이터 수집
8. targeted 재학습
9. 동일 holdout에서 기존 모델과 비교
10. 필요할 경우 DAgger 적용

---

## 5. 팀 합의용 최종 문장

> 재학습 방향 자체는 타당하다. 그러나 현재는 재학습을 시작할 단계가 아니라, 데이터 문제·VLM 문제·FSM 문제·실행기 문제를 분리하기 위한 계측 단계다. 기준선과 원인별 카운터를 먼저 확보한 뒤, 그 결과에 따라 코드 수정과 재학습 범위를 결정한다.

---

## 6. 참고한 프로젝트 구현

- `Assets/Scripts/VLA/VlaInferenceClient.cs`
- `Assets/Scripts/VLA/QwenVlmFsmClient.cs`
- `Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs`
- `vla_server/FSM_task_contract.py`
- `vla_server/convert_to_lerobot_FSM.py`
- `vla_server/train_xvla.py`
