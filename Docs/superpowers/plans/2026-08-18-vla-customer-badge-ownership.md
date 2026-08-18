# VLA 고객 배지 인식 주체 변경 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 트레이 획득 이후 고객 배지 인식·접근·서빙의 제어 주체를 외부 Qwen VLM에서 X-VLA 모델로 변경한다.

**Architecture:** 주문 모니터 번호 판독과 트레이 수거의 외부 VLM 호출은 유지한다. `TeleopEvalVlmFsmDriver`가 실제 타깃 트레이를 확인한 뒤에는 고객용 Qwen VLM 요청을 발화하지 않고, FSM 지시문 `serve customer N TASK_STAGE=SEARCH_CUSTOMER`를 유지하여 VLA가 원본 1인칭 프레임을 보고 행동하게 한다. 성공과 오배달은 기존 Unity 게임 이벤트 판정을 사용한다.

**Tech Stack:** Unity 6 C#, Unity EditMode/NUnit 테스트, Python FSM 계약 테스트, Unity MCP 평가 러너.

**Spec:** `docs/superpowers/specs/2026-08-18-vla-customer-badge-ownership-design.md`

## Global Constraints

- 외부 VLM은 주문 모니터 번호 판독과 트레이 수거 8단계에서만 사용한다.
- 고객 단계에는 `VLM_RESULT`, `TARGET_CONFIRMED`, `READY_TO_INTERACT`를 주입하지 않는다.
- 고객번호는 외부 VLM이 저장한 1~15 값을 그대로 사용하며 자동 보정하지 않는다.
- Unity 정답 좌표·배지 번호를 VLA 입력에 주입하지 않는다.
- 새 외부 라이브러리와 패키지를 추가하지 않는다.
- 모든 설명·주석·기록은 한국어로 작성한다.

---

### Task 1: 고객 서빙 프롬프트 회귀 테스트 보강

**Files:**
- Modify: `Assets/_Project/Tests/AI/Teleop/FirstPersonFSMTaskStateMachineTests.cs`
- Test: Unity EditMode의 `FirstPersonFSMTaskStateMachineTests`

**Interfaces:**
- Consumes: `FirstPersonFSMTaskStateMachine.BuildModelInstruction(string)`
- Produces: 고객 내부 상태가 모두 `serve customer N TASK_STAGE=SEARCH_CUSTOMER`로 투영되고 `VLM_RESULT`가 포함되지 않는 회귀 보장

- [ ] **Step 1: 고객 단계별 고정 프롬프트 테스트를 먼저 작성한다.**

  `SEARCH_CUSTOMER`, `CHECK_NUMBER`, `TARGET_CONFIRMED`, `APPROACH_CUSTOMER`, `INTERACT`, `RECHECK_TARGET` 각각에 대해 `serve customer 11 TASK_STAGE=SEARCH_CUSTOMER`만 생성되는지 확인한다.

- [ ] **Step 2: Unity EditMode 테스트를 실행해 RED 결과를 확인한다.**

  Run: Unity MCP `run_tests`에서 `FirstPersonFSMTaskStateMachineTests` 실행

  Expected: 새 테스트가 현재 구현의 프롬프트 계약과 일치하면 통과할 수 있다. 이 테스트는 런타임 게이트 제거가 아니라 고객 프롬프트 계약의 회귀 방지용이며, 통과 여부와 관계없이 다음 Task의 런타임 분기 테스트를 별도 확인한다.

- [ ] **Step 3: 기존 구현을 변경하지 않고 테스트 통과 여부를 기록한다.**

  테스트가 통과하면 프롬프트 계약은 이미 충족된 것으로 기록하고, 실패하면 `FirstPersonFSMTaskStateMachine`의 기존 계약만 최소 수정한다.

### Task 2: 고객 단계 외부 VLM 게이트 제거

**Files:**
- Modify: `Assets/Scripts/ServeMode/TeleopEvalVlmFsmDriver.cs`
- Test: 1회 Unity FSM 스모크

**Interfaces:**
- Consumes: `_stage`, `holdingServingTray`, `VlaInferenceFSMInstructionBridge.ModelInstruction`
- Produces: 트레이 보유 이후 외부 고객 VLM 요청 없이 VLA가 계속 행동하는 런타임 흐름

- [ ] **Step 1: 고객 단계에서 외부 VLM을 요청하지 않는 검증 지점을 추가한다.**

  `TickServe`의 트레이 획득 전이 직후 `SEARCH_CUSTOMER`, `APPROACH_CUSTOMER`, `SERVE` 구간을 고객 VLA 전용 경로로 분리한다. 이 경로에서는 `TryRequestServeDecision`을 호출하지 않고 반환한다. 주문 모니터·트레이 정렬·트레이 픽업 전이와 `TickCollection`은 기존 흐름을 유지한다.

- [ ] **Step 2: 컴파일과 정적 계약을 확인한다.**

  Unity MCP editor state에서 컴파일 완료와 오류 없는 상태를 확인하고, Python FSM 계약 테스트를 실행한다.

- [ ] **Step 3: 1회 스모크로 트레이 획득 이후 행동을 확인한다.**

  메뉴 `Tools/VLA 평가/FSM 스모크 1회 시작`을 실행한다. 리포트에서 타깃 트레이 보유 여부, 서빙 성공·오배달·타임아웃을 확인하고 Unity 콘솔에 고객 단계 Qwen VLM 요청이 재발하지 않는지 확인한다.

### Task 3: 전체 회귀 검증과 기록

**Files:**
- Create: Unity가 생성하는 `teleop_eval_1회_fsm_*.json`
- Modify: `prompts_2-70.md`

**Interfaces:**
- Consumes: Task 1의 계약 테스트와 Task 2의 런타임 변경
- Produces: 컴파일·Python·Unity 테스트 및 1회 스모크 근거가 포함된 변경 기록

- [ ] **Step 1: Python FSM 계약 테스트를 실행한다.**

  Run: `C:\Users\USER\miniforge3\envs\vla\python.exe -m pytest vla_server/test_FSM_task_contract.py -q`

- [ ] **Step 2: Unity EditMode 전체 테스트를 실행한다.**

  Run: Unity MCP `run_tests`에서 EditMode 전체 실행

- [ ] **Step 3: 평가 후 Unity Play Mode를 정지하고 FSM 서버 헬스체크를 확인한다.**

  Run: Unity MCP editor state 확인 후 필요 시 `manage_editor(stop)`, `Invoke-RestMethod http://127.0.0.1:8766/health`

- [ ] **Step 4: `prompts_2-70.md`에 KST 기준 변경 이력을 append한다.**

  기록에는 수정 파일, 고객 VLM 게이트 제거, 테스트 결과, 스모크 결과, 실패 시 원인을 포함한다.

- [ ] **Step 5: `git diff --check`로 최종 공백 오류를 확인한다.**

  Run: `git diff --check`
