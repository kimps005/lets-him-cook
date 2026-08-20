# Maps 음성 VLM-FSM-VLA 파이프라인 설계

## 목표

Maps 씬에서 플레이어의 음성 명령이 다음 순서로 처리되도록 한다.

```text
STT transcript → text VLM task planner → FSM → VLA action → TTS feedback
```

`서빙해`는 `PICKUP_SERVING_TRAY`부터 `SEARCH_CUSTOMER`와 `SERVE`까지 기존 X-VLA-FSM 계약으로 실행하고, `트레이 수거해`는 `SEARCH_EMPTY_TRAY`부터 `RETURN_TRAY`까지 수거 FSM으로 실행한다.

## 책임 분리

- `SttStreamClient`: 음성 스트림을 텍스트 transcript로 변환한다.
- `QwenVoiceTaskPlanner`: transcript를 허용된 작업 종류·초기 FSM 단계·선택적 주문 번호를 갖는 JSON 계획으로 변환한다. 이동·상호작용은 실행하지 않는다.
- `VoiceServeBridge`: 계획을 Maps 작업 코디네이터에 전달하고 취소·상태 같은 보조 명령을 라우팅한다.
- `MapsVlaServeCoordinator`: 계획을 검증하고 작업 수명주기, NavMesh 보조, FSM 이벤트, 타임아웃, TTS 결과를 관리한다.
- `VlaInferenceFSMInstructionBridge`: FSM의 현재 단계를 X-VLA instruction으로 투영한다.
- `VlaInferenceClient`: 현재 instruction과 카메라 관측을 사용해 이동 및 interact를 실행한다.
- `TeleopEvalVlmFsmDriver`: 트레이 수거에서 카메라 기반 빈 트레이·반납 스테이션 판정을 수행하고 FSM을 세부 전이한다.
- `AiVoiceRig`: STT·작업 계획·TTS를 조립하는 파사드다. Maps에서는 작업 명령을 직접 문자열 키워드로 실행하지 않는다.

## 작업 계획 계약

```json
{
  "task": "serve | collect_and_return_tray | cancel | status | none",
  "initialStage": "PICKUP_SERVING_TRAY | SEARCH_EMPTY_TRAY | NONE",
  "orderNumber": -1,
  "sourceText": "원본 STT 텍스트"
}
```

허용되지 않은 작업·초기 단계·주문 번호는 실행 전에 거부한다. VLM 응답은 JSON 외 설명을 포함할 수 있으므로 코드 펜스와 공백은 제거하지만, 필수 필드가 없는 응답은 실패로 처리한다.

## 상태 흐름

### 서빙

```text
STT("서빙해")
→ VLM(task=serve, initialStage=PICKUP_SERVING_TRAY)
→ BeginServe
→ 주문 번호 메모리·서빙 트레이 확인
→ PICKUP_SERVING_TRAY
→ VLA interact로 트레이 픽업
→ SEARCH_CUSTOMER
→ VLA가 고객을 탐색·접근·서빙
→ 주문 완료 이벤트
→ DONE
→ TTS 완료 안내
```

현재 Maps에서 검증된 픽업 `10+10+10초`, 서빙 `10+5+5+5+5초`, 고객 NavMesh 2m 핸드오프, 실제 interact 성공 판정은 유지한다.

### 트레이 수거

```text
STT("트레이 수거해")
→ VLM(task=collect_and_return_tray, initialStage=SEARCH_EMPTY_TRAY)
→ BeginCollectAndReturnTray
→ QwenVlmFsmClient가 빈 트레이 판정
→ VLA가 APPROACH_EMPTY_TRAY에서 픽업
→ SEARCH_TRAY_STATION
→ QwenVlmFsmClient가 반납 스테이션 판정
→ VLA가 RETURN_TRAY에서 반납 interact
→ DONE
→ TTS 완료 안내
```

## 실패 격리

- text VLM 요청 실패: 작업을 실행하지 않고 TTS 오류 안내를 출력한다.
- 구조화 JSON 검증 실패: FSM에 전달하지 않고 작업을 거부한다.
- VLM 작업 중복 명령: 현재 작업을 유지하고 바쁨 안내를 출력한다.
- visual VLM 설정 실패: 수거 작업만 시작하지 않으며, 서빙 경로에는 영향을 주지 않는다.
- FSM 또는 VLA 전이 실패: 코루틴을 정리하고 추론을 중지한 뒤 실패 TTS를 출력한다.

## 비목표

- 기존 `VlaInferenceClient`의 행동 채널·WebSocket 계약 변경
- 기존 ServeMode 평가 코드 및 픽업·서빙 시간축 변경
- 외부 Qwen/VLA 서버의 배포·모델 가중치 변경
- Maps 씬 에셋 직접 수정
