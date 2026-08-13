# 트레이 수거 interact 감사 테스트 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 빈 트레이가 있는 위치와 없는 위치를 각각 5회씩 실행해 VLA interact 발화의 근거를 계측한다.

**Architecture:** 기존 `DemoServeDirector`의 NavMesh와 수거 FSM/VLA 흐름을 재사용한다. 순수 판정 규칙은 Core 클래스로 분리해 EditMode 테스트로 검증하고, Unity 런타임 계측과 Editor 메뉴는 기존 데모 하네스에 얹는다.

**Tech Stack:** Unity 6 C#, NUnit EditMode tests, Unity MCP, X-VLA-FSM WebSocket server

## Global Constraints

- 실행 순서는 트레이 3m 접근 → AI 카메라 조준 → VLM/FSM 인식 → VLA 픽업 interact → 반납 스테이션 2m 접근 → VLA 반납 interact → `TrayStation` 하위 편입 확인으로 고정한다.
- 트레이 있음 5회와 트레이 없음 5회를 구분한다.
- 새 씬과 외부 의존성은 추가하지 않는다.
- 기존 서빙 평가 경로와 메뉴는 변경하지 않는다.

---

### Task 1: 순수 interact 발화 판정 규칙

**Files:**
- Create: `Assets/_Project/Scripts/AI/Teleop/Core/TrayInteractionAuditPolicy.cs`
- Create: `Assets/_Project/Tests/AI/Teleop/TrayInteractionAuditPolicyTests.cs`

**Interfaces:**
- Produces: `TrayInteractionAuditPolicy.ClassifyPickupFire(bool trayVisible, bool heldTray, string stage)` and `ClassifyReturnResult(bool heldTray, bool stationChild, bool apiSuccess)`

- [ ] **Step 1: Write the failing test**

  `trayVisible=false`인 픽업 interact는 `false_positive_interact`, `trayVisible=true`의 빈손 픽업은 `pickup_attempt`, 트레이 보유 반납 성공은 `return_success`가 되는 테스트를 작성한다.

- [ ] **Step 2: Run test to verify it fails**

  Unity Test Runner에서 `TrayInteractionAuditPolicyTests`를 실행하고 타입 또는 메서드 부재로 실패하는지 확인한다.

- [ ] **Step 3: Write minimal implementation**

  문자열 상수와 두 개의 정적 메서드만 구현한다. UnityEngine 참조는 사용하지 않는다.

- [ ] **Step 4: Run test to verify it passes**

  같은 테스트를 재실행해 전체 케이스가 통과하는지 확인한다.

### Task 2: 발화 시점 런타임 계측

**Files:**
- Modify: `Assets/Scripts/VLA/VlaInferenceClient.cs`
- Modify: `Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs`

**Interfaces:**
- Produces: 발화 시점 이벤트 또는 감사 콜백에 `stage`, `heldTray`, `interactionResult`, `position`, `targetDistance`를 전달한다.

- [ ] **Step 1: Write the failing test**

  Task 1 정책 테스트에 실패 결과와 실제 반납 성공 조건을 추가해, 단순 `InteractFireCount`만으로는 성공을 판정할 수 없음을 고정한다.

- [ ] **Step 2: Run test to verify it fails**

  Unity EditMode 테스트를 실행해 새 결과 필드가 없어서 실패하는지 확인한다.

- [ ] **Step 3: Write minimal implementation**

  `ExecuteFsmAwareInteraction` 직전에 held object와 FSM 상태를 캡처하고, 호출 결과를 `Debug.Log`와 감사 러너 콜백으로 전달한다. `InteractFireCount`는 기존 호환성을 위해 유지한다.

- [ ] **Step 4: Run test to verify it passes**

  EditMode 테스트와 Unity 컴파일을 확인한다.

### Task 3: 3m/2m 수거·반납 실행 루틴과 10회 메뉴

**Files:**
- Modify: `Assets/Scripts/ServeMode/Demo/DemoServeDirector.cs`
- Modify: `Assets/Editor/DemoServeLauncher.cs`

**Interfaces:**
- Produces: `Tools/데모 서빙/트레이 수거 interact 감사 10회` 메뉴와 회차별 결과 로그/JSON 리포트

- [ ] **Step 1: Write the failing test**

  감사 결과 집계가 트레이 있음 5회와 트레이 없음 5회를 각각 5회로 집계하고 false-positive 발화를 별도 집계하는 Core 테스트를 추가한다.

- [ ] **Step 2: Run test to verify it fails**

  집계 API가 없어서 실패하는지 확인한다.

- [ ] **Step 3: Write minimal implementation**

  실제 트레이 위치와 NavMesh 상의 빈 관측 위치를 번갈아 선택한다. 각 위치에서 3m 선행 접근 후 카메라를 조준하고 수거 FSM/VLA를 실행한다. 픽업이 확인된 회차만 반납 스테이션 2m 선행 접근 후 반납 단계를 진행한다.

- [ ] **Step 4: Run test to verify it passes**

  Core 집계 테스트와 Unity 컴파일을 실행한다.

### Task 4: MCP 실환경 10회 실행 및 검증

**Files:**
- Modify: `prompts_2-70.md` (작업 이력 append)
- Create: `docs/TrayCollectionInteractionAuditReport.md`

- [ ] **Step 1: Start the FSM VLA server**

  `TeamMechu/xvla-FSM-serve-tray` 체크포인트로 `serve_xvla_FSM.py`를 포트 8765에서 실행한다.

- [ ] **Step 2: Run the Unity menu**

  Unity MCP로 Play Mode를 시작하고 감사 메뉴를 실행한다.

- [ ] **Step 3: Verify every episode**

  10개 회차 각각에 대해 그룹, VLM 결과, heldTray, interact 발화, API 결과, 최종 편입 여부를 기록한다.

- [ ] **Step 4: Write the report**

  트레이 없음 5회에서의 false-positive 발화와 트레이 있음 5회의 픽업·반납 성공률을 분리해 기록한다.
