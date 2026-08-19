# MAPS 음성 서빙에 현재 X-VLA-FSM 평가 동작 이식 계획

작성 기준일: 2026-08-19 (KST)  
대상 음성 브랜치: `origin/ai-voice-serve`  
대상 음성 브랜치 commit: `c2a7a246`  
목표: 팀원이 구현한 MAPS STT/TTS는 유지하면서, 현재 우리가 검증한 X-VLA-FSM의 실제 트레이 픽업, phase timeout/chunk, 고객 NavMesh 핸드오프, VLA 최종 접근/interact 동작을 MAPS 서빙 흐름에 이식한다.

## 1. 먼저 결론

`ai-voice-serve` 브랜치를 현재 평가 브랜치에 통째로 merge하면 안 된다.

이 브랜치는 STT/TTS만 추가한 것이 아니라 현재 `main`과 비교해 173개 파일을 변경했다. 그 과정에서 현재 평가에 사용하는 `TeleopEvalHallNavMeshAssist.cs`, 일부 FSM/테스트/문서가 삭제되거나 이전 버전으로 대체되었고, FSM 서버의 instruction contract도 달라졌다.

따라서 목표 구조는 다음과 같다.

```text
ai-voice-serve의 음성 계층 재사용
  ├─ MicCaptureSource
  ├─ SttStreamClient
  ├─ TtsStreamClient
  ├─ TtsAudioPlayer / VoiceFallbackPlayer
  ├─ QwenDialogueClient
  └─ AiVoiceRig

현재 평가 브랜치의 X-VLA-FSM 계층 재사용
  ├─ VlaInferenceClient
  ├─ VlaInferenceFSMInstructionBridge
  ├─ 현재 FSM instruction contract
  ├─ 10Hz action / chunk buffer / interact rising edge
  └─ 현재 NavMesh 접근 알고리즘과 거리·timeout 조건

새로운 MAPS 연결 계층
  ├─ MapsVlaServeBootstrap
  ├─ MapsVlaServeCoordinator
  ├─ VoiceServeBridge → STT 주문 번호를 FSM 이벤트로 변환
  └─ 게임 성공/실패 이벤트 → TTS 대사
```

핵심은 음성 명령이 “서빙 작업을 시작하는 이벤트”만 만들고, 실제 트레이 탐색·픽업·고객 접근·interact는 X-VLA가 수행하게 만드는 것이다.

## 2. `ai-voice-serve` 브랜치에서 확인한 현재 구현

### 2.1 재사용 가능한 음성 기능

브랜치에는 다음 음성 계층이 구현되어 있다.

- `Assets/_Project/Scripts/AI/Voice/MicCaptureSource.cs`
  - Push-to-talk 입력
  - 기본 키: `V`
  - 16kHz mono 샘플
  - 최대 녹음 시간 15초
- `Assets/_Project/Scripts/AI/Voice/SttStreamClient.cs`
  - `ws://127.0.0.1:8767/stt`
  - PCM16 + base64 JSON 전송
  - STT 결과의 숫자 정규화 수신
- `Assets/_Project/Scripts/AI/Voice/TtsStreamClient.cs`
  - `ws://127.0.0.1:8768/tts`
  - 문장별 오디오 chunk 스트리밍
  - 오디오가 도착하는 즉시 재생 큐로 전달
- `Assets/_Project/Scripts/AI/Voice/TtsAudioPlayer.cs`
  - 스트리밍 오디오 큐 재생
- `Assets/_Project/Scripts/AI/Voice/VoiceFallbackPlayer.cs`
  - STT/TTS 서버 장애 시 맞장구·필러·오류 음성 재생
- `Assets/_Project/Scripts/AI/Voice/QwenDialogueClient.cs`
  - STT 텍스트를 대화 모델에 전달
  - 응답 대사를 TTS로 연결
- `Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs`
  - 마이크, STT, TTS, 대화, 폴백을 조립하는 façade
- `Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs`
  - Maps 씬 로드 후 `AiVoiceRig`를 런타임 부착

### 2.2 STT/TTS Python 서버

- STT: `vla_server/stt_service.py`
  - 기본 포트 `8767`
  - faster-whisper `large-v3-turbo`
  - 한국어 인식
  - `일 번`, `삼번`, `3 번` 등을 `1번`, `3번`으로 정규화
- TTS: `vla_server/tts_service.py`
  - 기본 포트 `8768`
  - Supertonic-3
  - 기본 voice `F2`
  - 기본 sample rate `44100`
- X-VLA-FSM 서버: 현재 평가 기준은 별도 포트 `8766`

세 서버는 역할이 다르므로 포트를 혼동하지 않는다.

```text
8766 = X-VLA-FSM action inference
8767 = STT
8768 = TTS
```

### 2.3 현재 브랜치의 MAPS 서빙 구현에서 교체해야 하는 부분

`Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs`의 현재 MAPS 흐름은 NavMesh로 이동하는 것처럼 보이지만, 실제 최종 행동은 모델이 수행하지 않는다.

현재 코드에는 다음과 같은 코드 주도 동작이 있다.

- 트레이를 찾은 뒤 `AI_Movement.TryReceiveItem(trayItem)`을 직접 호출
- 고객에게 접근한 뒤 `DeliverTrayToCustomer(...)`를 직접 호출
- 트레이 번호만 대조하고 메뉴/실제 interact 정책은 우회
- 구간별 `_walkTimeoutSeconds = 15초`
- 고객 도착 거리 `_walkArriveDistance = 1.3m`
- 배선대 도착 거리 `_matArriveDistance = 2.2m`
- `MapsVoiceServeBootstrap`에서 시작 시 `NavMeshAgent.Warp(...)`로 AI를 배선대 근처에 배치

이 구조는 음성 데모에는 동작할 수 있지만, 우리가 발표하려는 “학습한 X-VLA가 실제로 행동을 수행하는가”를 검증하는 구조와 다르다. MAPS 이식 시 직접 픽업/전달 호출은 제거하거나 평가되지 않는 별도 fallback으로 분리해야 한다.

## 3. 현재 X-VLA-FSM 평가 동작의 이식 대상

### 3.1 모델과 통신

- checkpoint: `TeamMechu/xvla-FSM-final-1110-30k`
- 서버: `vla_server/serve_xvla_FSM.py`
- WebSocket: `ws://127.0.0.1:8766/infer`
- 입력 이미지: 512×288 JPEG
- action 소비 주기: 10Hz
- action 5채널: `strafe`, `forward`, `yaw`, `pitch`, `interact`
- interact: 0.5 threshold + 상승 에지
- action chunk: Active/Next buffer, stale chunk skip, underflow 시 이동 정지

MAPS 통합에서도 현재 `main` 평가 코드의 `VlaInferenceClient.cs`를 기준으로 사용한다. `ai-voice-serve` 브랜치의 이전 버전 `VlaInferenceClient.cs`를 덮어쓰지 않는다.

### 3.2 현재 phase timeout/chunk

#### 트레이 픽업

```text
총 30초
10초 + 10초 + 10초
총 3개 chunk
```

- STT로 주문 번호를 받았다고 해서 Unity가 트레이를 손에 넣어주지 않는다.
- 각 chunk에서 VLA가 카메라를 보고 트레이를 탐색하고 interact해야 한다.
- chunk 전환 시 주문 번호를 다시 STT/VLM으로 읽는 retry는 넣지 않는다.
- 실제 타깃 트레이를 `AI_Movement.TryReceiveItem()`으로 직접 지급하지 않는다.
- 실제 `VlaInferenceClient`의 interact가 성공하여 손에 들었을 때만 픽업 성공으로 기록한다.

#### 고객 서빙

```text
총 30초
10초 + 5초 + 5초 + 5초 + 5초
총 5개 chunk
```

- 첫 10초 뒤 네 번의 5초 재시도 기회를 둔다.
- chunk 전환 시 현재 직원 위치와 고객 상태를 다시 확인한다.
- 고객 근처 2m까지 NavMesh assist로 이동한 뒤 VLA에 제어권을 넘긴다.
- 고객 배지를 다시 중앙에 맞추고 0.75초 안정화할 수 있다.
- 최종 interact는 VLA의 action으로 발생해야 한다.
- `DeliverTrayToCustomer(...)` 직접 호출로 성공 처리하지 않는다.

### 3.3 현재 거리 조건

| 항목 | 현재 평가 기준 | MAPS 이식 규칙 |
|---|---:|---|
| 서빙 매트 초기 접근 | 3.0m 근처 | 현재 평가와 같은 접근 의미로 사용 |
| 고객 NavMesh 핸드오프 | 2.0m 근처 | 직원 현재 위치에서 가장 가까운 접근 가능한 NavMesh 위치 선택 |
| 고객 interact 허용 거리 | 2.5m 이내 | 코드가 interact를 대신하지 않고, 허용 범위만 제한 |
| 고객 도달 평가 반경 | 1.2m | MAPS의 성공 조건으로 강제하지 말고 진단 로그로만 기록 가능 |
| 고객 배지 안정화 | 0.75초 | 화면/목표 정렬 후 안정화 시간. 위치 고정이 아님 |
| 픽업 first-person 타깃팅 | 3m / 8m 설정 | 현재 VLA 카메라·픽업 타깃팅 규약 유지 |

`2m 핸드오프`는 직원을 순간이동시키는 값이 아니다. 직원의 현재 위치에서 고객 주변 NavMesh 경로를 계산하고, 이동이 끝나면 마지막 구간을 VLA가 수행한다.

### 3.4 MAPS에서 STT 주문 번호를 FSM에 연결하는 방법

STT는 음성에서 주문 번호를 얻는 역할만 담당한다.

```text
"삼 번 손님 서빙해"
  → STT normalized: "3번 손님 서빙해"
  → VoiceServeBridge가 주문 번호 3 추출
  → 현재 FSM bridge의 주문 번호 판독 완료 이벤트 호출
  → 타깃 주문/고객 참조를 애플리케이션 계층에서 보관
  → 모델 instruction은 현재 학습 계약에 맞춰 생성
```

현재 평가에 사용한 FSM bridge에 이미 있는 주문 번호/트레이 확인 전이(`NotifyOrderNumberRead`, `NotifyServingTrayViewReady` 등)를 기준으로 한다. `ai-voice-serve` 브랜치에서 삭제된 이전 bridge 메서드나 `TASK_STAGE + VLM_RESULT` 계약으로 되돌리지 않는다.

고객 좌표, 트레이 좌표, 정답 오브젝트 ID를 VLA instruction에 삽입하지 않는다. 주문 번호는 task identity이며, 공간 위치는 카메라 관측과 NavMesh handoff로 해결한다.

## 4. 목표 MAPS 실행 흐름

```text
1. Maps 씬 로드
2. MapsVoiceServeBootstrap이 AiVoiceRig와 Maps용 VLA runtime을 준비
3. V 키로 음성 녹음
4. STT가 음성 → 정규화 텍스트로 변환
5. VoiceServeBridge가 서빙 의도와 주문 번호를 결정
6. TTS 맞장구는 병렬 재생하되, TTS 완료까지 작업 timeout을 지연하지 않음
7. current FSM bridge가 serve task를 시작
8. pickup phase timer 시작: 10+10+10초
9. VLA가 카메라를 보고 타깃 트레이를 직접 획득
10. 실제 타깃 트레이 보유 이벤트 발생
11. NavMesh assist가 직원 현재 위치 기준 고객 주변 2m로 이동
12. serving phase timer 시작: 10+5+5+5+5초
13. chunk 경계에서 고객 주변 재접근/배지 안정화
14. VLA가 고객에게 최종 접근하고 interact
15. 실제 게임 주문 완료 이벤트 수신
16. 성공/오배달/timeout을 판정하고 TTS 대사 출력
```

TTS는 사용자 경험 계층이다. TTS 서버가 느리거나 실패해도 VLA phase timer 자체가 멈추면 안 된다. 음성 대기 때문에 이동을 무기한 보류하지 말고, 음성은 branch의 fallback 정책에 따라 처리한다.

## 5. 권장 파일 구조와 변경 범위

### 5.1 유지할 파일

`ai-voice-serve`에서 다음 음성 파일은 우선 유지한다.

- `Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs`
- `Assets/_Project/Scripts/AI/Voice/MicCaptureSource.cs`
- `Assets/_Project/Scripts/AI/Voice/SttStreamClient.cs`
- `Assets/_Project/Scripts/AI/Voice/TtsStreamClient.cs`
- `Assets/_Project/Scripts/AI/Voice/TtsAudioPlayer.cs`
- `Assets/_Project/Scripts/AI/Voice/VoiceFallbackPlayer.cs`
- `Assets/_Project/Scripts/AI/Voice/QwenDialogueClient.cs`
- `Assets/_Project/Scripts/AI/Voice/VoiceWsUtil.cs`
- `vla_server/stt_service.py`
- `vla_server/tts_service.py`
- 필요한 음성 `.wav` 및 `.meta` 파일

### 5.2 현재 평가 브랜치에서 복원·기준으로 삼을 파일

- `Assets/Scripts/VLA/VlaInferenceClient.cs`
- `Assets/Scripts/VLA/VlaInferenceFSMInstructionBridge.cs`
- `Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs`
- `Assets/Scripts/ServeMode/TeleopEvalRunner.cs`
- `Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs`
- `Assets/Scripts/ServeMode/TeleopEvalBatch.cs`
- `Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs`
- `vla_server/serve_xvla_FSM.py`
- 현재 FSM 테스트와 `.meta` 파일

`ai-voice-serve` 브랜치에서 위 파일이 삭제되거나 이전 버전으로 되돌아가 있으면, 브랜치 파일을 기준으로 수정하지 말고 현재 평가 snapshot의 파일을 기준으로 재적용한다.

### 5.3 새로 분리할 MAPS 연결 계층

새 코드는 프로젝트 규칙에 맞춰 다음처럼 분리하는 것을 권장한다.

- `Assets/_Project/Scripts/AI/Maps/MapsVlaServeBootstrap.cs`
  - Maps 씬에서만 runtime 구성
  - AI 직원, 관측 카메라, `AI_Movement`, VLA client 연결
- `Assets/_Project/Scripts/AI/Maps/MapsVlaServeCoordinator.cs`
  - STT 주문 번호를 받은 뒤 FSM phase를 시작
  - pickup/serve chunk timer 관리
  - target tray/customer 상태 감시
  - 성공/실패 이벤트를 Voice 계층으로 발행
- `Assets/_Project/Scripts/AI/Maps/MapsVlaNavMeshAssist.cs`
  - 현재 직원 위치 기준 접근 가능한 고객 주변 위치 계산
  - NavMesh 경로 계산과 2m handoff
  - 이동 실패 timeout 처리

가능하면 `VoiceServeBridge`는 직접 이동·픽업·전달을 구현하지 않고 `MapsVlaServeCoordinator`에 명령을 위임한다. STT/TTS와 VLA/게임 제어를 한 클래스에 계속 넣으면 단일 책임 원칙이 깨지고, 음성 지연이 행동 timeout에 영향을 주는 구조가 된다.

### 5.4 처음에는 MAPS 씬 파일을 직접 수정하지 않는 방법

현재 브랜치는 `MapsVoiceServeBootstrap`의 `RuntimeInitializeOnLoadMethod`로 음성 리그를 자동 부착한다. VLA runtime도 처음에는 같은 방식으로 런타임 조립하여 씬 충돌을 줄이는 것이 좋다.

단, `MapsVoiceServeBootstrap`의 `NavMeshAgent.Warp`는 초기 배치 convenience일 뿐이다. 서빙 명령이 시작된 뒤의 이동을 Warp로 처리하면 안 된다. 실제 task는 NavMesh path + `AI_Movement.SetMoveInput/RotateBy` 또는 현재 프로젝트의 VLA/assist 제어를 사용한다.

브랜치에는 `Assets/Resources/Prefabs/AI/AiVoiceRig.prefab`와 `Assets/_Project/Prefabs/AI/AiVoiceRig.prefab`가 중복되어 있고, 서로 다른 로더가 사용한다. 첫 이식에서는 음성 동작을 깨뜨리지 않도록 현재 runtime loader가 실제로 읽는 prefab을 확인하고, 두 prefab을 서로 다르게 수정하지 않는다. 이식 완료 후 canonical prefab을 하나로 정리하는 것은 별도 작업으로 둔다.

## 6. 절대 유지해야 하는 분리

### 평가용 ServeMode

- 100회 평가
- seed `900000~900099`
- JSON aggregate
- reach/serve rate와 Wilson CI
- 평가 전용 timeout/chunk
- `TeleopEvalRunner`와 `TeleopEvalBatch`

### 실제 MAPS 음성 데모

- STT로 작업 시작
- TTS로 음성 응답
- 단일 또는 연속 서빙 task
- 실제 게임 이벤트 기반 성공/실패
- 사용자의 취소/재지시 처리
- MAPS 씬의 실제 고객·트레이 상태

MAPS 데모 결과를 ServeMode 100회 평가 결과에 합산하지 않는다. 같은 모델을 사용하더라도 씬·초기화·입력 방식이 다르므로 별도 실험이다.

## 7. 수용 기준

다음 조건을 모두 만족해야 “MAPS에 현재 모델 동작을 이식했다”고 판단한다.

- Maps 씬에서 `AiVoiceRig`가 중복 생성되지 않는다.
- STT 서버 8767, TTS 서버 8768, X-VLA-FSM 서버 8766을 각각 health 확인할 수 있다.
- `"삼 번 손님 서빙해"`가 주문 번호 3으로 정규화된다.
- STT 결과가 현재 FSM bridge의 이벤트로 연결된다.
- STT가 주문 번호를 알았다는 이유로 Unity가 트레이를 손에 넣어주지 않는다.
- `TryReceiveItem()` 직접 호출 없이 VLA interact로 트레이를 획득한다.
- `DeliverTrayToCustomer()` 직접 호출 없이 VLA interact와 실제 게임 이벤트로 서빙한다.
- 픽업 timeout은 `10+10+10초`다.
- 서빙 timeout은 `10+5+5+5+5초`다.
- 고객 접근은 직원 현재 위치에서 계산한 NavMesh 경로를 따른다.
- 고객 NavMesh handoff는 고객 주변 2m 기준이다.
- 고객 interact 허용 거리는 2.5m로 제한하되, interact action은 VLA가 발화한다.
- chunk 경계에서 현재 위치/타깃 상태를 재확인하고 필요하면 고객 주변 재접근을 한다.
- TTS 지연이 VLA timeout을 무기한 연장하지 않는다.
- 오배달, target lost, timeout, 실제 success가 서로 다른 로그/이벤트로 구분된다.
- current ServeMode 100회 평가 코드와 FSM instruction contract가 변경되지 않는다.
- Unity 컴파일 오류가 없고 기존 FSM EditMode 테스트가 통과한다.

## 8. 검증 순서

1. 음성 서버 health 확인
2. X-VLA-FSM 서버 health 확인
3. Unity compile/domain reload 확인
4. MAPS에서 STT → 텍스트 로그만 확인
5. MAPS에서 TTS 단독 재생 확인
6. MAPS에서 NavMesh assist 단독 이동 확인
7. 모델을 통한 트레이 픽업 1회 확인
8. 모델을 통한 고객 접근/interact 1회 확인
9. 전체 음성 → VLA → 실제 서빙 → TTS 1회 확인
10. timeout chunk 경계 로그 확인
11. 기존 ServeMode FSM smoke 1회로 회귀 확인

처음부터 100회 평가를 MAPS에서 실행하지 않는다. MAPS는 통합 데모 검증이고, 공식 비교 평가는 기존 ServeMode에서 수행한다.

## 9. 팀원이 Codex에 보낼 요청 프롬프트

아래 프롬프트와 이 Markdown 파일을 함께 전달한다.

```text
C:\mainproject\Docs\MapsVoiceServeXvlaFsmIntegrationPlan.md를 먼저 읽어줘.

현재 작업 대상은 `origin/ai-voice-serve` 브랜치이며, 기준 commit은 `c2a7a246`이다. 이 브랜치에는 MAPS STT/TTS 음성 계층이 이미 들어가 있다. 그러나 현재 우리가 평가에 사용한 X-VLA-FSM 동작과는 다르므로, 브랜치를 통째로 merge하거나 현재 FSM 파일을 브랜치 버전으로 덮어쓰지 마라.

이번 작업의 목표는 다음이다.

1. ai-voice-serve 브랜치의 STT/TTS/AiVoiceRig는 유지한다.
2. 현재 평가 snapshot의 X-VLA-FSM 실행 코어를 MAPS 서빙에 연결한다.
3. 현재 평가에서 검증한 픽업 timeout, 서빙 timeout/chunk, NavMesh 고객 핸드오프, VLA 최종 interact를 MAPS에도 적용한다.
4. ServeMode 공식 평가 파이프라인은 변경하지 않는다.

반드시 먼저 다음을 수행하고, 코드 수정 전에 결과와 변경 계획을 보고해줘.

- 현재 git branch, HEAD, working tree 확인
- `origin/ai-voice-serve`와 현재 평가 snapshot의 diff 확인
- 현재 평가 snapshot에 포함된 최신 파일이 GitHub main에 commit되어 있는지 확인
- 다음 파일이 ai-voice-serve에서 삭제/이전 버전으로 바뀌었는지 확인:
  - `Assets/Scripts/VLA/VlaInferenceClient.cs`
  - `Assets/Scripts/VLA/VlaInferenceFSMInstructionBridge.cs`
  - `Assets/Scripts/ServeMode/TeleopEvalRunner.cs`
  - `Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs`
  - `Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs`
  - `Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs`
  - `vla_server/serve_xvla_FSM.py`
- `ai-voice-serve`의 `VoiceServeBridge.cs`에서 `TryReceiveItem()`과 `DeliverTrayToCustomer()`가 코드로 직접 호출되는 위치 확인

중요한 금지사항:

- `git merge origin/ai-voice-serve`를 통째로 실행하지 마라.
- 현재 평가 파일을 ai-voice-serve의 이전 버전으로 덮어쓰지 마라.
- FSM 서버의 현재 instruction contract를 `TASK_STAGE + VLM_RESULT` 형식으로 임의 변경하지 마라.
- `serve_xvla.py`/8765로 우회하지 마라. X-VLA-FSM은 8766을 사용한다.
- STT가 주문 번호를 인식했다는 이유로 `TryReceiveItem()`을 호출해 트레이를 지급하지 마라.
- `DeliverTrayToCustomer()`나 유사한 직접 전달 함수로 성공을 처리하지 마라.
- 고객 좌표, 트레이 좌표, Unity 정답 오브젝트 ID를 VLA instruction에 넣지 마라.
- API key, token, 비밀번호를 코드나 prefab에 하드코딩하지 마라.
- 현재 ServeMode 평가의 거리·timeout·chunk 조건을 모델별/씬별로 조용히 바꾸지 마라.

현재 X-VLA-FSM 동작은 다음과 같다.

- VLA server: `ws://127.0.0.1:8766/infer`
- action 소비: 10Hz
- action: strafe, forward, yaw, pitch, interact
- interact: 0.5 threshold의 상승 에지
- 픽업 phase: 총 30초, `10+10+10초`
- 서빙 phase: 총 30초, `10+5+5+5+5초`
- 고객 NavMesh handoff: 직원 현재 위치 기준 고객 주변 2m
- 고객 interact 허용 거리: 2.5m
- 고객 배지 안정화: 0.75초
- STT: `ws://127.0.0.1:8767/stt`
- TTS: `ws://127.0.0.1:8768/tts`

MAPS 통합 목표 흐름:

STT 음성
  → 정규화 주문 번호
  → 현재 FSM bridge의 주문 번호 완료 이벤트
  → pickup timeout/chunk 시작
  → VLA가 트레이를 카메라로 보고 실제 interact로 획득
  → NavMesh assist가 직원 현재 위치에서 고객 주변 2m까지 이동
  → serving timeout/chunk 시작
  → chunk마다 필요하면 고객 주변 재접근/배지 안정화
  → VLA가 최종 interact
  → 실제 게임 주문 완료 이벤트
  → TTS 성공/실패 대사

권장 구현 구조:

- `MapsVlaServeBootstrap`: Maps에서만 VLA runtime 구성
- `MapsVlaServeCoordinator`: phase timer, chunk, FSM event, target 상태, success/failure 관리
- `MapsVlaNavMeshAssist`: 현재 직원 위치 기준 NavMesh 경로와 2m handoff
- `VoiceServeBridge`: STT intent/order number를 coordinator에 전달하고, 직접 픽업/전달하지 않음
- `AiVoiceRig`: STT/TTS/대화 기능 유지

TTS 응답 대기 때문에 phase timer를 멈추지 마라. 맞장구/대사는 병렬 재생하고, 음성 서버가 실패하면 fallback을 사용하되 VLA task timeout은 독립적으로 진행해야 한다.

`MapsVoiceServeBootstrap`의 시작 시 `NavMeshAgent.Warp()`는 초기 배치 convenience로만 허용한다. 서빙 task 진행 중 이동은 Warp가 아니라 NavMesh 경로와 AI_Movement/VLA 제어를 사용해야 한다.

코드 수정 전 다음을 텍스트로 제시해줘.

1. 수정/추가/삭제 파일 목록
2. 각 파일의 변경 목적
3. STT → FSM → VLA → NavMesh → 실제 interact → TTS 제어 흐름
4. `TryReceiveItem()`과 `DeliverTrayToCustomer()`를 제거/대체하는 방법
5. 기존 ServeMode 평가 코드와 분리되는 방법
6. 테스트와 Play Mode 검증 순서

그 계획을 확인한 뒤에만 구현해줘.

구현 후 검증:

- Unity compile/domain reload 오류 없음
- 기존 FSM EditMode 테스트 통과
- STT health 8767 확인
- TTS health 8768 확인
- X-VLA-FSM health 8766 확인
- MAPS에서 음성 주문 번호 정규화 확인
- 트레이를 코드로 지급하지 않고 VLA interact로 획득하는 로그 확인
- 고객 접근이 직원 현재 위치 기준 NavMesh 경로인지 확인
- 고객 주변 2m handoff 확인
- 픽업 `10+10+10초`, 서빙 `10+5+5+5+5초` timeout 로그 확인
- 실제 주문 완료 이벤트와 TTS 성공 대사 확인
- timeout/오배달/target lost가 성공과 분리되어 기록되는지 확인
- ServeMode FSM smoke 1회로 기존 평가 파이프라인 회귀 여부 확인
```

## 10. 이식 완료 후 발표/평가 구분

발표용 학습 전후 비교는 계속 기존 ServeMode에서 한다.

```text
ServeMode = 통제된 100회 모델 평가
MAPS      = STT/TTS가 포함된 실제 통합 데모
```

MAPS 통합 결과는 “음성 명령을 통해 실제 게임에서 모델이 서빙을 수행했다”는 시스템 통합 증거로 사용하고, 학습 모델의 성능 향상률은 동일 조건의 ServeMode 100회 결과로 계산한다.

## 11. 참고 파일

- `Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs`
- `Assets/_Project/Scripts/AI/Voice/AiVoiceRig.cs`
- `Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs`
- `Assets/_Project/Scripts/AI/Voice/SttStreamClient.cs`
- `Assets/_Project/Scripts/AI/Voice/TtsStreamClient.cs`
- `vla_server/stt_service.py`
- `vla_server/tts_service.py`
- `Assets/Scripts/VLA/VlaInferenceClient.cs`
- `Assets/Scripts/VLA/VlaInferenceFSMInstructionBridge.cs`
- `Assets/Scripts/ServeMode/TeleopEvalRunner.cs`
- `Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs`
- `vla_server/serve_xvla_FSM.py`
