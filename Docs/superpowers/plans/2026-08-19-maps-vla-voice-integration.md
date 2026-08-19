# MAPS X-VLA-FSM 음성 서빙 통합 구현 계획

> **For agentic workers:** 이 계획은 `Docs/MapsVoiceServeXvlaFsmIntegrationPlan.md`를 구현한다. 각 단계는 체크박스로 추적하며, 코드 변경은 테스트 우선으로 진행한다.

**Goal:** `origin/ai-voice-serve`의 STT/TTS를 유지하면서 현재 ServeMode에서 검증한 X-VLA-FSM의 픽업·timeout·chunk·NavMesh·interact 동작을 MAPS 씬에 연결한다.

**Architecture:** 음성 계층은 `AiVoiceRig`와 `VoiceServeBridge`가 담당하고, 모델 실행은 현재 `VlaInferenceClient`와 FSM instruction bridge가 담당한다. 새 `MapsVlaServeCoordinator`가 두 계층 사이에서 STT 주문 번호, phase timer, chunk 전환, NavMesh handoff, 실제 게임 성공 이벤트를 조정한다. ServeMode 평가 러너/배치 집계는 MAPS 런타임에 재사용하지 않는다.

**Tech Stack:** Unity 6 C#, NUnit EditMode tests, Unity NavMesh, WebSocket STT/TTS/VLA adapters, current X-VLA-FSM server on port 8766.

**Spec:** `Docs/MapsVoiceServeXvlaFsmIntegrationPlan.md`

## Global Constraints

- 현재 평가 snapshot의 X-VLA-FSM action schema, FSM instruction contract, 10Hz 소비 주기를 유지한다.
- 픽업 phase는 총 30초 `10+10+10초`로 고정한다.
- 서빙 phase는 총 30초 `10+5+5+5+5초`로 고정한다.
- 고객 NavMesh handoff는 직원 현재 위치 기준 고객 주변 2m로 고정한다.
- 고객 interact 허용 반경은 2.5m로 고정하고, 실제 interact는 VLA action 상승 에지로만 발생시킨다.
- 고객 배지 안정화 시간은 0.75초로 고정한다.
- `TryReceiveItem()` 직접 호출이나 `DeliverTrayToCustomer()` 직접 호출로 모델 성공을 우회하지 않는다.
- STT/TTS/X-VLA 서버 포트는 각각 8767/8768/8766으로 유지한다.
- API key와 토큰은 코드나 prefab에 기록하지 않는다.
- `ServeMode` 공식 평가 파일과 100회 JSON 집계 semantics를 MAPS 통합 때문에 변경하지 않는다.
- `ai-voice-serve`의 이전 FSM 파일로 현재 평가 파일을 덮어쓰지 않는다.

---

### Task 1: 현재 평가 snapshot 보존 및 음성 브랜치 병합

**Files:**
- Modify: Git history only; no source file is edited in this task.
- Reference: `origin/ai-voice-serve` commit `c2a7a246`

**Interfaces:**
- Consumes: current `main` HEAD and `origin/ai-voice-serve`.
- Produces: local merge state retaining current evaluation files and adding the voice assets/scripts.

- [ ] **Step 1: Exclude the local Codex settings file from the merge scope**

```powershell
git status --short --branch
```

Expected: `.claude/settings.local.json` is the only unrelated local file and is not staged.

- [ ] **Step 2: Create a local checkpoint commit if the current worktree is dirty**

```powershell
git add Assets Docs prompts_2-70.md vla_server/serve_xvla_FSM.py
git commit -m "chore: checkpoint current FSM evaluation state"
```

Do not add `.claude/settings.local.json`, logs, checkpoints, credentials, or generated caches.

- [ ] **Step 3: Merge the voice branch without committing immediately**

```powershell
git merge --no-ff --no-commit origin/ai-voice-serve
```

If the merge reports conflicts, resolve them by retaining the current evaluation versions of `TeleopEvalRunner.cs`, `TeleopEvalVlmFsmDriver.cs`, `TeleopEvalHallNavMeshAssist.cs`, `VlaInferenceClient.cs`, `VlaInferenceFSMInstructionBridge.cs`, `FirstPersonFSMTaskStateMachine.cs`, `serve_xvla_FSM.py`, and their tests.

- [ ] **Step 4: Confirm the merge did not remove the current evaluation implementation**

```powershell
rg -n "10f|5f|CUSTOMER_NAVMESH_HANDOFF_DISTANCE|CUSTOMER_SERVE_INTERACT_MAX_DISTANCE|TASK_STAGE|NotifyOrderNumberRead" Assets/Scripts Assets/_Project/Scripts vla_server --glob '*.cs' --glob '*.py'
```

Expected: the current 30-second phase constants, current FSM contract, and current order-number bridge APIs remain present.

- [ ] **Step 5: Commit the resolved merge before behavior work**

```powershell
git add -A
git reset -- .claude/settings.local.json
git commit -m "merge: add ai voice serve integration base"
```

The commit must contain the voice assets and services but must not contain `.claude/settings.local.json`.

### Task 2: Add a pure MAPS phase schedule and tests

**Files:**
- Create: `Assets/_Project/Scripts/AI/Maps/MapsVlaPhaseSchedule.cs`
- Create: `Assets/_Project/Tests/AI/Maps/MapsVlaPhaseScheduleTests.cs`

**Interfaces:**
- Produces `MapsVlaPhaseSchedule.PickupChunkCount`, `MapsVlaPhaseSchedule.ServingChunkCount`, `GetPickupChunkIndex(float)`, `GetServingChunkIndex(float)`, and `IsExpired(float, bool)`.
- Chunk indices are zero-based and return `-1` before the phase starts or after expiry.

- [ ] **Step 1: Write the failing tests**

```csharp
[Test]
public void PickupUsesTenSecondChunksForThirtySeconds()
{
    Assert.That(MapsVlaPhaseSchedule.GetPickupChunkIndex(0f), Is.EqualTo(0));
    Assert.That(MapsVlaPhaseSchedule.GetPickupChunkIndex(9.99f), Is.EqualTo(0));
    Assert.That(MapsVlaPhaseSchedule.GetPickupChunkIndex(10f), Is.EqualTo(1));
    Assert.That(MapsVlaPhaseSchedule.GetPickupChunkIndex(20f), Is.EqualTo(2));
    Assert.That(MapsVlaPhaseSchedule.GetPickupChunkIndex(30f), Is.EqualTo(-1));
}

[Test]
public void ServingUsesTenThenFourFiveSecondChunks()
{
    Assert.That(MapsVlaPhaseSchedule.GetServingChunkIndex(0f), Is.EqualTo(0));
    Assert.That(MapsVlaPhaseSchedule.GetServingChunkIndex(9.99f), Is.EqualTo(0));
    Assert.That(MapsVlaPhaseSchedule.GetServingChunkIndex(10f), Is.EqualTo(1));
    Assert.That(MapsVlaPhaseSchedule.GetServingChunkIndex(15f), Is.EqualTo(2));
    Assert.That(MapsVlaPhaseSchedule.GetServingChunkIndex(25f), Is.EqualTo(4));
    Assert.That(MapsVlaPhaseSchedule.GetServingChunkIndex(30f), Is.EqualTo(-1));
}
```

- [ ] **Step 2: Run the focused EditMode test and verify RED**

Run the Unity Test Runner for `MapsVlaPhaseScheduleTests`. Expected: compilation/test failure because the production type does not exist.

- [ ] **Step 3: Implement the minimal immutable schedule**

Use constants for `30f`, pickup `[10f, 10f, 10f]`, and serving `[10f, 5f, 5f, 5f, 5f]`. Use a linear scan over five entries; this is O(1) with a fixed upper bound and avoids a configurable schedule that could silently diverge from the evaluation contract.

- [ ] **Step 4: Run the focused test and verify GREEN**

Run the same Unity Test Runner filter. Expected: all schedule tests pass.

- [ ] **Step 5: Commit the schedule and tests**

```powershell
git add Assets/_Project/Scripts/AI/Maps/MapsVlaPhaseSchedule.cs Assets/_Project/Tests/AI/Maps/MapsVlaPhaseScheduleTests.cs
git commit -m "feat: add MAPS FSM phase schedule"
```

### Task 3: Add MAPS NavMesh handoff without code-driven task completion

**Files:**
- Create: `Assets/_Project/Scripts/AI/Maps/MapsVlaNavMeshAssist.cs`
- Create: `Assets/_Project/Tests/AI/Maps/MapsVlaNavMeshAssistTests.cs`

**Interfaces:**
- `TryGetCustomerHandoff(Vector3 employeePosition, Transform customer, float handoffDistance, out Vector3 point)` returns the nearest valid customer-side NavMesh point at or inside 2m from the employee-computed approach target.
- `BeginMoveToCustomer(Transform customer)` starts movement assistance and releases control at the handoff point.
- The assist may use `AI_Movement.SetMoveInput` and `RotateBy` while active, but it must not call `TryReceiveItem`, `TakeHeldItem`, `DeliverTrayToCustomer`, or `Warp` during a task.

- [ ] **Step 1: Write the failing pure geometry tests**

Cover these behaviors:

```csharp
[Test]
public void HandoffDistanceIsExactlyTwoMeters()
{
    Assert.That(MapsVlaNavMeshAssist.CUSTOMER_HANDOFF_DISTANCE_METERS, Is.EqualTo(2f));
}

[Test]
public void HandoffUsesEmployeePositionAsTheOrigin()
{
    // The expected approach candidate must be selected from the employee-side path,
    // not from a fixed scene coordinate or a fixed customer-side point.
}
```

- [ ] **Step 2: Run the focused test and verify RED**

Expected: the new type/constant is missing.

- [ ] **Step 3: Implement the minimal NavMesh assist**

Reuse the current hall bounds/path selection rules from `TeleopEvalHallNavMeshAssist.cs`, but keep MAPS references in this new class. Calculate a path from the current employee position to a customer-side approach candidate, sample the closest reachable NavMesh location, and stop at the 2m handoff. If no complete path exists, return a structured movement failure so the coordinator can end the task as `target_lost` or `timeout`.

- [ ] **Step 4: Run the focused and existing NavMesh-related tests**

Expected: new geometry tests pass and existing tests remain green.

- [ ] **Step 5: Commit the MAPS NavMesh assist**

```powershell
git add Assets/_Project/Scripts/AI/Maps/MapsVlaNavMeshAssist.cs Assets/_Project/Tests/AI/Maps/MapsVlaNavMeshAssistTests.cs
git commit -m "feat: add MAPS customer NavMesh handoff"
```

### Task 4: Connect current X-VLA-FSM to the MAPS player and phase coordinator

**Files:**
- Create: `Assets/_Project/Scripts/AI/Maps/MapsVlaServeCoordinator.cs`
- Create: `Assets/_Project/Scripts/AI/Maps/MapsVlaServeBootstrap.cs`
- Modify: `Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs`
- Modify: `Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs`

**Interfaces:**
- `MapsVlaServeCoordinator.BeginServe(int orderNumber, string normalizedTranscript)` starts one voice-driven serving task.
- `MapsVlaServeCoordinator.CancelServe(string reason)` stops movement/action and emits a cancellation result.
- `MapsVlaServeCoordinator.OnTaskCompleted` reports `success`, `timeout`, `wrong_serve`, `target_lost`, or `setup_failed`.
- `VoiceServeBridge` calls `BeginServe` after parsing STT intent/order number and does not directly manipulate the held item or deliver the tray.

- [ ] **Step 1: Add a failing integration contract test**

Add an EditMode test that creates the coordinator contract and verifies:

```csharp
[Test]
public void BeginningServeUsesTheCurrentFsmInstructionContract()
{
    // The coordinator must produce the current `serve customer N` instruction
    // and preserve TASK_STAGE transitions; it must not produce the old generic
    // `TASK_STAGE + VLM_RESULT` contract from ai-voice-serve.
}

[Test]
public void TtsCompletionDoesNotExtendPhaseDeadline()
{
    // Phase elapsed time starts when BeginServe returns, not when TTS finishes.
}
```

- [ ] **Step 2: Run the focused test and verify RED**

Expected: the coordinator is not yet implemented or fails the contract assertions.

- [ ] **Step 3: Implement MAPS runtime wiring**

At runtime, locate the MAPS `AI_Movement`, observation camera, and current first-person camera rig. Configure the current `VlaInferenceClient` with `ws://127.0.0.1:8766/infer`, the same 512×288 capture and 10Hz settings, and the current FSM bridge. Do not use the branch's older `VlaInferenceClient` or bridge contract.

Start the pickup phase only after STT order parsing and current FSM order-number notification. Track `heldTargetTray` through the actual `HeldItem`/game event, not through a target lookup. Once the target tray is actually held, start the customer NavMesh handoff.

Start the serving phase after handoff. At each serving chunk boundary, re-evaluate the current customer position and, if needed, run the 2m NavMesh handoff/0.75-second badge stabilization again. Keep movement/yaw/pitch action active; only the interaction gate may reject an interact outside 2.5m.

Use `VlaInferenceClient` for the actual `interact` action. Do not call `TryReceiveItem`, `DeliverTrayToCustomer`, or a direct success setter from the coordinator.

- [ ] **Step 4: Connect STT to the coordinator**

Keep `AiVoiceRig` responsible for STT/TTS. Change only the bridge path so normalized text such as `3번 손님 서빙해` yields `BeginServe(3, text)`. The free-form text may continue to go to `QwenDialogueClient`, but its reply must never become the VLA instruction.

- [ ] **Step 5: Connect game outcomes to TTS**

Subscribe to the existing success/wrong-serve/customer state events. Publish one result event to `VoiceServeBridge`, which requests the matching TTS response. TTS errors use the existing fallback player and never pause the phase timer.

- [ ] **Step 6: Run focused tests and verify GREEN**

Run coordinator/instruction tests and the full existing EditMode suite. Expected: all tests pass with no compile errors.

- [ ] **Step 7: Commit the MAPS VLA coordinator**

```powershell
git add Assets/_Project/Scripts/AI/Maps Assets/_Project/Scripts/AI/Voice/VoiceServeBridge.cs Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs
git commit -m "feat: connect current FSM VLA to MAPS voice serving"
```

### Task 5: Keep the voice prefab/runtime bootstrap deterministic

**Files:**
- Modify: `Assets/_Project/Prefabs/AI/AiVoiceRig.prefab` only if the runtime coordinator is intentionally owned by the prefab.
- Modify: `Assets/Resources/Prefabs/AI/AiVoiceRig.prefab` only if it is the actual prefab loaded by `MapsVoiceServeBootstrap`.
- Modify: `Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs`

**Interfaces:**
- Consumes: `MapsVlaServeBootstrap` and the existing voice prefab.
- Produces: exactly one voice rig and exactly one MAPS VLA coordinator in a Maps scene.

- [ ] **Step 1: Write the duplicate-bootstrap test/diagnostic**

Verify the bootstrap is idempotent: loading Maps twice or invoking the editor test menu after auto-bootstrap does not create two `AiVoiceRig` or two VLA clients.

- [ ] **Step 2: Run the diagnostic before changing the prefab**

Expected: if the current branch has two prefab paths, the log identifies which path is loaded. Do not edit both copies independently.

- [ ] **Step 3: Wire one canonical runtime path**

Keep the current voice runtime loading behavior working first. Attach the VLA coordinator from `MapsVoiceServeBootstrap` or a dedicated runtime prefab; do not add a second STT/TTS client. `NavMeshAgent.Warp` may remain only as initial demo spawn preparation, never as task movement.

- [ ] **Step 4: Run Unity Play Mode one-cycle verification**

Verify one voice command produces one task, one pickup phase, one serving phase, and one TTS result.

- [ ] **Step 5: Commit bootstrap changes**

```powershell
git add Assets/_Project/Scripts/AI/Voice/MapsVoiceServeBootstrap.cs Assets/_Project/Prefabs/AI Assets/Resources/Prefabs/AI
git commit -m "fix: make MAPS voice and VLA bootstrap deterministic"
```

### Task 6: Regression verification and handoff

**Files:**
- Modify: `Docs/MapsVoiceServeXvlaFsmIntegrationPlan.md` only if implementation details changed.
- Modify: `prompts_2-70.md` only for the required project work log entry.

- [ ] **Step 1: Run the complete EditMode suite**

Expected: the previously verified FSM suite remains green, including the 119-test baseline plus the new MAPS tests.

- [ ] **Step 2: Verify the three service health endpoints**

```powershell
Invoke-RestMethod http://127.0.0.1:8766/health | ConvertTo-Json -Depth 5
Invoke-RestMethod http://127.0.0.1:8767/health | ConvertTo-Json -Depth 5
Invoke-RestMethod http://127.0.0.1:8768/health | ConvertTo-Json -Depth 5
```

Expected: X-VLA-FSM, STT, and TTS each report the intended service and model.

- [ ] **Step 3: Run MAPS one-cycle acceptance checks**

Record the transcript, phase transitions, chunk indices, NavMesh handoff distance, actual held-item event, VLA interact audit, final game event, and TTS result.

- [ ] **Step 4: Run one ServeMode FSM smoke regression**

The official ServeMode evaluation must still use the same phase constants and current FSM instruction contract. A MAPS voice test is not a substitute for this regression.

- [ ] **Step 5: Inspect the final diff**

```powershell
git status --short
git diff HEAD~1 --stat
rg -n "TryReceiveItem\(|DeliverTrayToCustomer\(|Warp\(" Assets/_Project/Scripts/AI/Maps Assets/_Project/Scripts/AI/Voice --glob '*.cs'
```

Any remaining direct pickup/delivery call in the task path must be either removed or explicitly restricted to a non-official fallback that is disabled in the model run.

- [ ] **Step 6: Commit the verified integration**

```powershell
git add Assets Docs prompts_2-70.md vla_server
git reset -- .claude/settings.local.json
git commit -m "feat: integrate FSM VLA serving with MAPS voice flow"
```

Do not push to GitHub until the user explicitly asks for the remote push.
