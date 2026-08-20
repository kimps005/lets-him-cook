# Maps 음성 VLM-FSM-VLA 파이프라인 구현 계획

> **실행 규칙:** 이 계획은 단계별로 실행하고, 각 단계의 검증 결과를 다음 단계로 넘긴다.

## 목표

Maps 씬의 음성 명령을 `STT → text VLM task planner → FSM → VLA → TTS`로 연결한다. `서빙해`와 `트레이 수거해`를 각각 기존 서빙·수거 FSM의 유효한 시작 단계로 라우팅한다.

## 변경 대상

- `Assets/_Project/Scripts/AI/Teleop/Core/VoiceTaskPlan.cs` (신규)
- `Assets/_Project/Scripts/AI/Voice/QwenVoiceTaskPlanner.cs` (신규)
- `Assets/_Project/Tests/AI/Teleop/VoiceTaskPlanTests.cs` (신규)
- `Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs` (수정)
- `Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs` (수정)
- `Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs` (수정)
- `Assets/_Project/Scripts/AI/Maps/MapsVlaServeCoordinator.cs` (수정)

신규 C# 스크립트의 Unity `.meta` 파일도 함께 추가한다.

## 단계 1: 순수 작업 계획 계약과 RED 테스트

1. `VoiceTaskPlanTests`에 다음 실패 테스트를 먼저 작성한다.
   - `serve` 응답이 `PICKUP_SERVING_TRAY`로 정규화된다.
   - `collect_and_return_tray` 응답이 `SEARCH_EMPTY_TRAY`로 정규화된다.
   - 코드 펜스 JSON을 허용한다.
   - 작업과 초기 단계가 불일치하면 거부한다.
2. Unity EditMode 테스트 또는 기존 Roslyn 응답 파일 컴파일로 RED를 확인한다.

## 단계 2: text VLM planner 구현

1. `VoiceTaskPlan`에 작업 종류, 초기 단계, 주문 번호, 원본 텍스트를 정의한다.
2. JSON 응답 정규화·검증을 순수 코드로 구현해 네트워크와 분리한다.
3. `QwenVoiceTaskPlanner`가 transcript를 Qwen OpenAI 호환 `/chat/completions`에 보내고, 응답 content를 `VoiceTaskPlan`으로 변환해 메인 스레드 이벤트로 발행한다.
4. 입력 중복 요청은 1건만 허용하고, 오류는 `OnError`로 전달한다.
5. 테스트를 GREEN으로 만든다.

## 단계 3: STT와 계획 라우팅 연결

1. `AiVoiceRig`에 planner 연결 지점과 이벤트 구독 수명주기를 추가한다.
2. Maps bootstrap에서 planner를 런타임 조립하고 `AiVoiceRig`에 주입한다.
3. planner가 `none`을 반환한 텍스트만 기존 `QwenDialogueClient` 일반 대화로 넘긴다.
4. Maps의 서빙·수거 작업 명령은 transcript 문자열 키워드 브리지를 거치지 않고 구조화 계획으로 전달한다.

## 단계 4: FSM/VLA 작업 실행 연결

1. `VoiceServeBridge`에 구조화 계획 라우팅 API를 추가한다.
2. `MapsVlaServeCoordinator`가 `serve` 계획을 검증하고 기존 픽업·서빙 코루틴을 시작한다.
3. `MapsVlaServeCoordinator`가 `collect_and_return_tray` 계획을 검증하고 기존 `TeleopEvalVlmFsmDriver`·`QwenVlmFsmClient`·`VlaInferenceClient` 조합으로 수거 FSM을 실행한다.
4. FSM 단계는 `VlaInferenceFSMInstructionBridge`를 통해서만 VLA instruction으로 반영한다.
5. 성공·중복·실패·취소 상태는 TTS로 안내한다.

## 단계 5: 검증

1. Unity EditMode 테스트 전체 실행.
2. `git diff --check` 실행.
3. Maps 경로의 컴파일 및 런타임 로그에서 다음 순서를 확인한다.
   - `STT transcript`
   - `VLM task plan`
   - `FSM stage`
   - `VLA inference started`
   - `TTS feedback`
4. 기존 사용자 변경 `.claude/settings.local.json`은 건드리지 않는다.
5. `prompts_2-70.md`에 KST 기준 마일스톤과 변경 이력을 append한다.

## 예상 결과

- `서빙해`: VLM 계획이 `PICKUP_SERVING_TRAY`로 기록되고, 실제 트레이 픽업부터 고객 서빙까지 VLA가 실행한다.
- `트레이 수거해`: VLM 계획이 `SEARCH_EMPTY_TRAY`로 기록되고, 빈 트레이 판정·픽업·반납 스테이션 판정·반납을 VLA가 실행한다.
- 일반 대화: task가 `none`이면 기존 Qwen 대화 응답을 TTS로 재생한다.
- 서버 오류나 잘못된 계획은 FSM/VLA를 발차시키지 않고 안전하게 TTS 오류로 종료한다.
