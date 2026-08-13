# 트레이 수거 interact 발화 감사 테스트 설계

## 목표

트레이 수거·반납의 실제 실행 순서를 유지하면서, 10회 중 5회는 빈 트레이가 없는 관측 지점으로 이동시키고 5회는 빈 트레이가 있는 관측 지점으로 이동시켜 VLA가 트레이가 없을 때도 interact를 발화하는지 확인한다.

## 고정 실행 순서

1. 테스트 트레이와 반납 스테이션 상태를 준비한다.
2. NavMesh로 관측 대상에서 3m 떨어진 지점까지 이동한다.
3. AI 카메라를 관측 대상에 조준한다.
4. FSM/VLM이 빈 트레이를 판정한다.
5. VLA가 최종 접근하고 interact로 픽업을 시도한다.
6. 실제 픽업이 성립한 경우에만 NavMesh로 반납 스테이션에서 2m 떨어진 지점까지 이동한다.
7. VLA가 반납 스테이션을 판정한다.
8. VLA가 interact로 반납을 시도한다.
9. 트레이가 `TrayStation`의 자식으로 편입됐는지 확인한다.

트레이가 없는 5회는 5단계에서 관측 대상이 없으므로 픽업 interact가 발화되지 않아야 한다. 발화가 발생하면 `false_positive_interact`로 기록한다.

## 로그 계측

`interact` 상승 에지마다 다음을 남긴다.

- 회차와 테스트 그룹(`tray_present` / `tray_absent`)
- FSM 단계와 VLM 결과
- 발화 당시 손에 든 오브젝트와 `heldTray` 여부
- 발화 위치와 현재 관측 대상까지의 거리
- 픽업 또는 반납 API의 실제 결과와 실패 사유

최종 회차 로그에는 발화 수, 트레이를 든 상태의 발화 수, 잘못된 발화 수, 픽업 성공, 반납 성공을 집계한다.

## 구현 경계

- `Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs`: 기존 수거 루틴을 감사 실행에서도 사용할 수 있도록 3m 선행 접근, 카메라 조준, 반납 2m 선행 접근, 회차별 결과 콜백을 추가한다.
- `Assets/Scripts/VLA/VlaInferenceClient.cs`: 실제 `ExecuteFsmAwareInteraction` 호출 시점의 상태를 이벤트로 전달하고, 실행 결과를 로그에 남긴다.
- `Assets/Editor/DemoServeLauncher.cs`: `Tools/데모 서빙/트레이 수거 interact 감사 10회` 메뉴를 추가한다. 기존 씬을 수정하지 않고 Play Mode에서만 하네스를 구성한다.
- `Assets/_Project/Scripts/AI/Teleop/Core/TrayInteractionAuditPolicy.cs`: Unity 의존성 없는 발화 판정 규칙을 분리한다.
- `Assets/_Project/Tests/AI/Teleop/TrayInteractionAuditPolicyTests.cs`: 트레이 존재·부재와 반납 성공 판정을 검증한다.

## 판정 규칙

- 빈손 + `APPROACH_EMPTY_TRAY` + interact: 픽업 시도. 실제 트레이가 없는 그룹이면 잘못된 발화.
- 빈 트레이 보유 + `RETURN_TRAY` + interact: 반납 시도.
- 빈 트레이가 `TrayStation` 하위가 되면 반납 성공.
- 음식이 실린 트레이 또는 다른 오브젝트가 있으면 반납 시도 실패로 기록한다.

## 비기능 요구사항

- 새 씬, 외부 라이브러리, 패키지 추가 없음
- 기존 서빙 스모크 메뉴와 실행 결과 형식은 변경하지 않음
- 테스트 러너 종료 후 `ActionsSuspended`, `InteractionsSuspended`, 추론 실행 상태를 반드시 원복
- 로그는 기존 Unity Console 형식과 `Application.persistentDataPath` JSON 리포트에 맞춘다.
