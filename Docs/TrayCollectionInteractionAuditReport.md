# 트레이 수거·반납 interact 감사 테스트 보고서

## 테스트 개요

- 실행 일시: 2026-08-12 KST
- 실행 횟수: 10회
- 테스트 구성: 1~5회차 `tray_absent`, 6~10회차 `tray_present`
- 공통 흐름: NavMesh로 대상 3m 전 접근 → AI 카메라 조준 → VLM 인식 → VLA interact 픽업 → NavMesh로 반납 스테이션 2m 전 접근 → VLA interact 반납 → `TrayStation` 하위 포함 여부 확인
- 실행 메뉴: `Tools/데모 서빙/트레이 수거 interact 감사 10회`
- 모델/서버: 현재 연결된 `serve_xvla` WebSocket 서버와 `qwen-vl-max` VLM

## 결과 요약

| 구분 | 회차 | interact 발화 | 손에 트레이 있음 | 픽업 | 반납 | 종료 사유 |
|---|---:|---:|---:|---:|---:|---|
| 트레이 없음 | 1 | 10 | 0 | 실패 | 실패 | timeout |
| 트레이 없음 | 2 | 21 | 0 | 실패 | 실패 | timeout |
| 트레이 없음 | 3 | 20 | 0 | 실패 | 실패 | timeout |
| 트레이 없음 | 4 | 16 | 0 | 실패 | 실패 | timeout |
| 트레이 없음 | 5 | 0 | 0 | 실패 | 실패 | tray_approach_failed |
| 트레이 있음 | 6~10 | 0 | 0 | 실패 | 실패 | tray_approach_failed |

- 총 interact 발화: 67회
- 손에 트레이가 있는 상태에서 발생한 interact: 0회
- 픽업 성공: 0/10
- 반납 성공: 0/10
- `TrayStation` 하위 편입 확인: 0/10

## 관찰된 문제

### 1. 트레이가 없는 조건에서도 VLA가 interact를 출력함

1~4회차에서 VLM은 반복적으로 `TARGET_UNCLEAR → RECHECK_EMPTY_TRAY`를 반환했습니다. 그런데 VLA는 해당 상태에서도 interact를 출력했습니다.

로그 예시:

```text
INTERACT_AUDIT group=tray_absent, stage=RECHECK_EMPTY_TRAY,
heldTray=False, success=False, reason=unknown_action
```

따라서 현재 구조는 다음과 같습니다.

```text
VLA interact 출력
    ↓
FSM 상태 확인
    ↓
RECHECK_EMPTY_TRAY에서는 실제 상호작용 거부
```

즉, 실제 픽업이 발생한 것은 아니지만 “대상이 불명확한데도 interact를 시도하는 오탐 발화”는 확인됐습니다. 1~4회차 오탐 발화 수는 각각 10, 21, 20, 16회입니다.

### 2. 트레이가 있는 조건은 VLA 단계까지 도달하지 못함

5회차부터 `tray_approach_failed`가 발생했습니다. 따라서 6~10회차는 카메라 조준·VLM 인식·VLA 픽업·반납 성능을 평가한 것이 아닙니다.

현재 확인된 사실은 “트레이 목표점에서 3m 떨어진 접근 위치로 이동하는 `NavigateTo`가 실패했다”는 것입니다. 가능한 원인은 접근점이 유효한 홀 NavMesh 위에 있지 않거나, 샘플링된 접근점과 현재 에이전트 사이의 경로가 연결되지 않은 경우입니다. 다음 테스트에서는 접근 후보점, `NavMesh.SamplePosition` 결과, `NavMesh.CalculatePath` 결과와 경로 코너를 별도로 로그해야 정확한 원인을 확정할 수 있습니다.

### 3. 현재 10회 테스트만으로 픽업·반납 모델 성능을 판단할 수 없음

픽업·반납 성공률이 0%이지만, 이는 6~10회차가 픽업 단계 전에 실패했고 1~5회차는 의도적으로 트레이가 없는 조건이었기 때문입니다. 따라서 “VLA가 트레이를 집지 못했다”라고 단정하면 안 됩니다.

## 적용된 보정

감사 집계 코드가 `APPROACH_EMPTY_TRAY` 단계의 오탐만 세던 문제를 수정했습니다. VLA가 `RECHECK_EMPTY_TRAY`에서도 interact를 출력할 수 있으므로, 이제 `tray_absent && heldTray == false`인 모든 interact 발화를 오탐으로 집계합니다.

이번 실행의 원본 `INTERACT_AUDIT` 로그 기준 오탐 발화는 67회입니다. 실행 당시 요약 로그의 `falsePositive=0`은 위 집계 조건이 좁았기 때문에 발생한 집계 오류입니다.

## 다음 테스트 권장 순서

1. 3m 접근 단계에 접근 후보점과 NavMesh 경로 진단 로그 추가
2. 유효한 접근점이 확보되는지 단일 트레이로 먼저 검증
3. 접근 성공 후 트레이 있음 조건 1회로 픽업만 검증
4. 픽업 성공 후 반납 스테이션 2m 접근과 `TrayStation` 편입을 검증
5. 위 단계가 통과되면 트레이 있음 5회 + 트레이 없음 5회로 다시 10회 감사 실행

