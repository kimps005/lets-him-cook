# 새 채팅 작업 인수인계 프롬프트

아래 블록 전체를 새 채팅에 붙여 넣어 작업을 이어간다.

```text
너는 C:\mainproject Unity 프로젝트에서 ServeMode VLA-FSM 평가 파이프라인을 이어서 작업하는 개발 에이전트다. 이전 작업을 처음부터 다시 구현하거나 이미 확인한 내용을 반복하지 말고, 아래 상태를 기준으로 진행해라.

============================================================
1. 프로젝트 및 실행 환경
============================================================

- 프로젝트 경로: C:\mainproject
- Unity 씬: Assets/Scene/ServeMode.unity
- 현재 사용 모델: TeamMechu/xvla-FSM-final-1110-30k
- VLA 추론 서버 스크립트: C:\mainproject\vla_server\serve_xvla_FSM.py
- VLA WebSocket: ws://127.0.0.1:8766/infer
- 서버는 사용 전에 반드시 /health로 상태를 확인한다.
- 마지막 확인 상태: CUDA 정상, FSM 서버 정상, Play Mode 종료, 씬은 저장하지 않음.

프로젝트의 AGENTS.md 지침을 먼저 읽어라. 모든 설명·주석·문서는 한국어로 작성하고, 기존의 의도적인 dirty worktree 변경을 보존해야 한다. git reset --hard, git checkout --, 광범위한 삭제를 절대 실행하지 마라.

============================================================
2. 현재 확정된 서빙 FSM 계약
============================================================

서빙 FSM은 다음 4단계다.

① LOOK_AT_ORDER_MONITOR
지시문:
look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR

- 홀 전용 NavMesh가 배식대 앞 3m까지 이동한 뒤 시작한다.
- 주문 모니터 방향을 코드가 한 번 중앙 정렬한다.
- 외부 VLM이 모니터 화면에서 주문 번호를 판독한다.
- 번호는 1~15만 허용한다.
- 유효 범위 안의 오판독 번호는 Unity가 정답으로 보정하지 않고 그대로 저장한다.
- 이 단계에서는 고객 번호를 VLA 지시문에 넣지 않는다.

② LOOK_AT_SERVING_TRAY
지시문:
acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY

- VLM이 읽은 번호는 외부 메모리에만 유지한다.
- 현재 배식대의 타깃 트레이를 화면 중앙에 한 번 맞춘다.
- 약 0.4초 안정화 후 픽업 단계로 전이한다.

③ PICKUP_SERVING_TRAY
지시문:
acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY

- VLA가 1인칭 화면을 보고 트레이를 미세 조정한다.
- 이동·시선·interact는 기본적으로 VLA가 담당한다.
- 실제 손 보유 상태에서 올바른 타깃 ServingTray를 잡았을 때만 픽업 성공으로 기록한다.
- 올바른 타깃 트레이를 든 순간 픽업 타이머를 종료하고 서빙 타이머를 새로 시작한다.

④ SEARCH_CUSTOMER
지시문:
serve customer N TASK_STAGE=SEARCH_CUSTOMER

- N은 LOOK_AT_ORDER_MONITOR에서 외부 VLM이 읽어 ExternalOrderMemory에 저장한 번호다.
- 고객 배지 번호 판독, 고객 선택, 최종 접근, interact는 VLA가 직접 수행한다.
- 고객 단계에서 외부 Qwen VLM의 고객 판정 요청을 다시 보내지 않는다.
- FSM 내부 고객 상태가 CHECK_NUMBER, TARGET_CONFIRMED, APPROACH_CUSTOMER, SERVE, RECHECK_TARGET로 바뀌어도 모델 입력 TASK_STAGE는 SEARCH_CUSTOMER로 투영한다.

핵심 분담:

외부 VLM = 주문 모니터 번호 판독만 담당
NavMesh = 홀 안의 큰 이동과 지정 핸드오프 지점까지의 이동 담당
VLA = 트레이 픽업과 고객 배지 확인·최종 접근·interact 담당
Unity 게임 이벤트 = 실제 픽업·서빙 성공·오배달 판정 담당

============================================================
3. 현재 실제 코드에 반영된 값
============================================================

반드시 소스에서 재확인하되, 마지막 검증 기준 값은 다음과 같다.

- 배식대 NavMesh 핸드오프: 3.0m
- 고객 NavMesh 핸드오프: 4.0m
- 고객 interact 허용 거리: 1.2m
  - 1.2m보다 멀면 interact만 차단한다.
  - 이동·회전·pitch 액션은 계속 VLA에 전달한다.
- 고객 배지 중앙 정렬 후 안정화: 0.75초
- 픽업 타임아웃: 30초
- 서빙 타임아웃: 30초
- 각 단계 계측: 10초 × 3청크
- 청크 1: 기존 FSM 초기 정렬 사용
- 청크 2·3: 목표를 한 번 중앙 정렬하고 0.75초 안정화 후 VLA 제어 재개
- 청크 경계에서 VLA 세션·FSM 상태·현재 위치·카메라는 리셋하지 않는다.

중요: 과거에 2.5m interact 게이트를 실험한 기록이 있지만, 마지막 실제 소스와 최종 스모크는 1.2m 기준이다. 발표나 분석에서 2.5m를 현재 적용값으로 말하지 마라.

홀 전용 NavMesh:

- x 범위: 0.5~29.5
- z 범위: 0.5~13.8
- 테이블 6개에 테이블+의자 footprint 기반 직사각형 Not Walkable 차단영역 적용
- 테이블 차단영역 여유: 0.15m
- 식당 외부·주방 바닥은 NavMesh 입력에서 제외

============================================================
4. 핵심 소스 파일
============================================================

- Assets/Scripts/ServeMode/TeleopEvalRunner.cs
  - 롤아웃 전체 오케스트레이션
  - 3m 배식대 NavMesh 접근
  - 조리 대기
  - 픽업·서빙 단계 타이머
  - 고객 4m NavMesh 핸드오프
  - 중앙 정렬·안정화
  - 1.2m interact 인터록
  - 성공·도달·오배달·타임아웃 판정

- Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs
  - 주문 모니터 외부 VLM 요청
  - VLM 결과의 ExternalOrderMemory 저장
  - LOOK_AT_ORDER_MONITOR → LOOK_AT_SERVING_TRAY → PICKUP_SERVING_TRAY 전이
  - 타깃 트레이 획득 후 고객 단계를 VLA에 위임

- Assets/Scripts/ServeMode/TeleopEvalHallNavMeshAssist.cs
  - 홀 전용 런타임 NavMesh 베이크
  - 직사각형 테이블 차단영역
  - 배식대 3m·고객 4m 접근
  - 주문 모니터·트레이·고객 배지 중앙 정렬

- Assets/_Project/Scripts/AI/Teleop/Core/FirstPersonFSMTaskStateMachine.cs
  - FSM 상태 상수
  - 상태 전이
  - 모델 입력 지시문 계약
  - 최종 고객 단계의 SEARCH_CUSTOMER 투영

- Assets/Scripts/VLA/VlaInferenceClient.cs
  - VLA 서버 통신
  - a0 strafe, a1 forward, a2 yaw, a3 pitch, a4 interact 적용
  - ActionsSuspended / InteractionsSuspended 처리
  - interact 상승 에지 발화 및 계측

- Assets/Scripts/ServeMode/TeleopEvalBatch.cs
  - 시드 900000부터 반복 실행
  - 10회 스모크 집계
  - JSON 리포트 저장

관련 설명 문서:

- Docs/ServeModeVlaFsmPipeline.md
- Docs/DailyScrum_2026-08-18.md
- Docs/superpowers/specs/2026-08-18-vla-customer-badge-ownership-design.md
- Docs/superpowers/plans/2026-08-18-vla-customer-badge-ownership.md

============================================================
5. 마지막 검증 결과
============================================================

최신 스모크 리포트:
C:\Users\USER\AppData\LocalLow\TeamMechu\Lets_Him_Cook\teleop_eval_10회_fsm_20260818_172251.json

시드 900000~900009, 10회 결과:

- 타깃 트레이 픽업: 10/10 (100%)
- 고객 1.2m 도달: 4/10 (40%)
- 최종 서빙 성공: 0/10 (0%)
- 오배달: 0/10
- 평균 고객 최소거리: 1.36m
- 종료 사유: 서빙 단계 타임아웃 10회
- 픽업·서빙 청크 2·3 시작 중앙 정렬 로그 확인
- Unity EditMode FSM 관련 테스트: 29/29 통과
- 치명적 컴파일·런타임 오류: 없음
- 남은 경고: 서빙 타임아웃, 초기 트레이 미보유 전이, 배식 슬롯 부족, 트레이 아이템 겹침

해석:

- 주문 모니터 VLM 판독과 번호 저장은 정상이다.
- NavMesh의 배식대 3m·고객 4m 핸드오프도 동작한다.
- 픽업은 10/10까지 안정화됐다.
- 고객에게 0.73~0.90m까지 접근한 회차도 있지만 실제 주문 완료 이벤트가 발생하지 않았다.
- 현재 핵심 병목은 고객 최종 단계에서 VLA가 고객 배지를 유지하고, 올바른 고객에게 접근한 뒤 적절한 순간에 interact하는 부분이다.
- 따라서 다음 분석은 주문 모니터나 픽업보다 고객 단계의 프레임·행동·interact 타이밍에 집중해야 한다.

============================================================
6. 새 채팅에서 가장 먼저 할 일
============================================================

아직 사용자가 다음 구현 방향을 확정하지 않았으므로, 새 채팅이 시작되면 자동으로 코드를 수정하거나 10회 스모크를 다시 돌리지 마라.

1. C:\mainproject\AGENTS.md를 읽는다.
2. 위 관련 소스와 Docs/ServeModeVlaFsmPipeline.md, Docs/DailyScrum_2026-08-18.md를 읽는다.
3. Unity editor state와 VLA 서버 /health를 확인한다.
4. 현재 실제 상수와 FSM 지시문이 위 인수인계 내용과 일치하는지 소스에서 확인한다.
5. 최신 JSON 리포트와 콘솔 로그를 읽고 고객 단계 실패를 다음 범주로 분리한다.
   - 고객 배지를 화면에 유지하지 못함
   - 이동 방향·거리 제어 실패
   - 올바른 고객 도달 후 interact 타이밍 실패
   - interact는 발생했지만 Unity 주문 완료 이벤트 실패
6. 원인 분석 결과와 수정 후보를 한국어로 먼저 설명한다.
7. 파일 수정이 필요하면 변경 파일, 목적, 제어 흐름, 예상 부작용, 검증 방법을 먼저 제시하고 사용자 승인을 받은 뒤 수정한다.
8. 수정 후에는 최소한 관련 Unity 테스트와 짧은 1회 런타임 검증을 먼저 수행하고, 10회 스모크는 사용자가 요청했을 때 실행한다.

============================================================
7. 작업 원칙
============================================================

- 재학습 없이 먼저 해결한다.
- 고객을 코드가 대신 찾아주는 방식으로 바꾸지 않는다.
- 고객 번호 판독과 최종 접근·interact는 VLA 주도권을 유지한다.
- 코드 보조는 NavMesh 핸드오프와 위험한 원거리 interact 차단처럼 최소한의 안전장치로 제한한다.
- VLM이 읽은 주문 번호를 자동 교정하지 않는다.
- 기존 dirty worktree와 팀원의 변경을 보존한다.
- 파일 수정은 apply_patch를 사용한다.
- 모든 결과는 한국어로 설명하고, 성공을 주장하기 전에 로그·리포트·테스트 결과를 확인한다.
- 평가가 끝나면 Play Mode, 서버 상태, 생성된 리포트 경로, 콘솔 경고를 함께 보고한다.
```

## 현재 작업 기준 요약

- 생성 목적: 새 채팅에서 `TeamMechu/xvla-FSM-final-1110-30k` 평가 작업을 중단 지점부터 재개하기 위한 인수인계 프롬프트
- 기준 리포트: `teleop_eval_10회_fsm_20260818_172251.json`
- 다음 우선순위: 고객 단계 VLA의 배지 유지·최종 접근·interact 실패 원인 분리

