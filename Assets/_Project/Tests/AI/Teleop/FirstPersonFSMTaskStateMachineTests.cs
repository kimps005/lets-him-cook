using System;
using System.Reflection;
using AI.Teleop.Core;
using NUnit.Framework;
using UnityEngine;

namespace AI.Teleop.Tests
{
    public sealed class FirstPersonFSMTaskStateMachineTests
    {
        [Test]
        public void 서빙_VLM_확인부터_완료까지_문서_순서로_전이한다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();

            fsm.BeginServe();
            fsm.NotifyServingTrayAcquired();
            fsm.NotifyCustomerCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            fsm.NotifyCustomerApproachStarted();
            fsm.NotifyServeInteractionStarted();
            fsm.NotifyDone();

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.DONE));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED));
        }

        [Test]
        public void 트레이와_반납_장소를_각각_VLM으로_확인한다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();

            fsm.BeginCollectAndReturnTray();
            fsm.NotifyEmptyTrayCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY));

            fsm.NotifyEmptyTrayPickedUp();
            fsm.NotifyTrayStationCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            fsm.NotifyReturnTrayInteractionStarted();
            fsm.NotifyDone();

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.DONE));
        }

        [Test]
        public void 부정_트레이_판정은_검색으로_돌아간다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();

            fsm.BeginCollectAndReturnTray();
            fsm.NotifyEmptyTrayCheckStarted();
            fsm.ApplyVlmResult(
                FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED);

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY));
        }

        [Test]
        public void 모델_지시문에_FSM과_VLM_결과를_한_번만_붙인다()
        {
            string prompt = FirstPersonFSMTaskPrompt.Compose(
                "serve customer 7 TASK_STAGE=SEARCH_CUSTOMER " +
                "VLM_RESULT=TARGET_UNCLEAR",
                FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER,
                FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);

            Assert.That(prompt, Is.EqualTo(
                "serve customer 7 TASK_STAGE=APPROACH_CUSTOMER " +
                "VLM_RESULT=TARGET_CONFIRMED"));
        }
        [Test]
        public void 서빙은_주문_모니터_OCR_후에만_트레이와_고객_단계로_전이한다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();

            fsm.BeginServe();
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_LOOK_AT_ORDER_MONITOR));
            fsm.NotifyOrderNumberRead(7);
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_LOOK_AT_SERVING_TRAY));
            fsm.NotifyServingTrayViewReady();
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_PICKUP_SERVING_TRAY));
            fsm.NotifyServingTrayAcquired();
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER));
        }

        [Test]
        public void 주문_번호는_1부터_15_밖이면_메모리에_저장하지_않는다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();
            fsm.BeginServe();

            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                fsm.NotifyOrderNumberRead(16));
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_LOOK_AT_ORDER_MONITOR));
        }

        [Test]
        public void 최종_서빙_계약은_트레이_획득_후에만_주문번호를_주입한다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();

            fsm.BeginServe();
            Assert.That(fsm.BuildModelInstruction("serve customer 1"), Is.EqualTo(
                "look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR"));

            fsm.NotifyOrderNumberRead(7);
            Assert.That(fsm.ServeOrderNumber, Is.EqualTo(7));
            Assert.That(fsm.BuildModelInstruction("look at order monitor"), Is.EqualTo(
                "acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY"));

            fsm.NotifyServingTrayViewReady();
            Assert.That(fsm.BuildModelInstruction("acquire serving tray"), Is.EqualTo(
                "acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY"));

            fsm.NotifyServingTrayAcquired();
            Assert.That(fsm.BuildModelInstruction("acquire serving tray"), Is.EqualTo(
                "serve customer 7 TASK_STAGE=SEARCH_CUSTOMER"));
        }

        [Test]
        public void 최종_서빙_계약은_내부_고객확인_상태를_SEARCH_CUSTOMER로_투영한다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();
            fsm.BeginServe();
            fsm.NotifyOrderNumberRead(11);
            fsm.NotifyServingTrayViewReady();
            fsm.NotifyServingTrayAcquired();
            fsm.NotifyCustomerCheckStarted();

            Assert.That(fsm.BuildModelInstruction("serve customer 11"), Is.EqualTo(
                "serve customer 11 TASK_STAGE=SEARCH_CUSTOMER"));
        }

        [TestCase(FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER)]
        [TestCase(FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER)]
        [TestCase(FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED)]
        [TestCase(FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER)]
        [TestCase(FirstPersonFSMTaskStateMachine.SERVE_INTERACT)]
        [TestCase(FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET)]
        public void 고객_배지_인식은_VLA가_담당하므로_모든_내부_상태를_고정_서빙지시로_투영한다(
            string internalStage)
        {
            var fsm = new FirstPersonFSMTaskStateMachine();
            fsm.BeginServe();
            fsm.NotifyOrderNumberRead(11);
            fsm.NotifyServingTrayViewReady();
            fsm.NotifyServingTrayAcquired();

            switch (internalStage)
            {
                case FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER:
                    fsm.NotifyCustomerCheckStarted();
                    break;
                case FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED:
                    fsm.NotifyCustomerCheckStarted();
                    fsm.ApplyVlmResult(
                        FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
                    break;
                case FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER:
                    fsm.NotifyCustomerCheckStarted();
                    fsm.ApplyVlmResult(
                        FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
                    fsm.NotifyCustomerApproachStarted();
                    break;
                case FirstPersonFSMTaskStateMachine.SERVE_INTERACT:
                    fsm.NotifyCustomerCheckStarted();
                    fsm.ApplyVlmResult(
                        FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
                    fsm.NotifyCustomerApproachStarted();
                    fsm.NotifyServeInteractionStarted();
                    break;
                case FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET:
                    fsm.NotifyCustomerLost();
                    break;
            }

            Assert.That(fsm.BuildModelInstruction("serve customer 11"), Is.EqualTo(
                "serve customer 11 TASK_STAGE=SEARCH_CUSTOMER"));
            Assert.That(fsm.BuildModelInstruction("serve customer 11"),
                Does.Not.Contain("VLM_RESULT"));
            Assert.That(fsm.CurrentStage, Is.EqualTo(internalStage));
        }

        [Test]
        public void 고객_배지_초기정렬은_고객이없으면_안전하게_실패한다()
        {
            GameObject assistObject = new GameObject(nameof(
                고객_배지_초기정렬은_고객이없으면_안전하게_실패한다));
            try
            {
                Type assistType = Type.GetType(
                    "Scripts.ServeMode.TeleopEvalHallNavMeshAssist, Assembly-CSharp");
                Assert.That(assistType, Is.Not.Null);

                Component assist = assistObject.AddComponent(assistType);
                MethodInfo alignMethod = assistType.GetMethod(
                    "AlignCustomerBadgeForFsm",
                    BindingFlags.Instance | BindingFlags.Public);
                Assert.That(alignMethod, Is.Not.Null);

                Assert.That(alignMethod.Invoke(assist, new object[] { null }), Is.EqualTo(false));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(assistObject);
            }
        }

        [Test]
        public void 고객_인터랙션은_실제_서빙_반경_안에서만_허용한다()
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            MethodInfo gateMethod = runnerType.GetMethod(
                "IsCustomerInteractAllowed",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(gateMethod, Is.Not.Null);

            Assert.That(
                gateMethod.Invoke(null, new object[] { 2f }),
                Is.True);
            Assert.That(
                gateMethod.Invoke(null, new object[] { 2.5f }),
                Is.True);
            Assert.That(
                gateMethod.Invoke(null, new object[] { 2.5001f }),
                Is.False);
            Assert.That(
                gateMethod.Invoke(null, new object[] { 10f }),
                Is.False);
            Assert.That(
                gateMethod.Invoke(null, new object[] { -1f }),
                Is.False);
        }

        [TestCase(false, true, false, false)]
        [TestCase(true, false, false, false)]
        [TestCase(true, true, false, true)]
        [TestCase(true, true, true, false)]
        public void 고객_서빙_반경_진입은_중앙정렬을_한번만_요청한다(
            bool customerNavMeshArrived,
            bool interactAllowed,
            bool customerAimAligned,
            bool expected)
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            MethodInfo method = runnerType.GetMethod(
                "ShouldAlignCustomerOnServeGateOpen",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            bool actual = (bool)method.Invoke(
                null,
                new object[]
                {
                    customerNavMeshArrived,
                    interactAllowed,
                    customerAimAligned
                });
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void 고객_서빙_인터랙션_게이트는_VLA_정책보다_먼저_갱신된다()
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            MethodInfo updateMethod = runnerType.GetMethod(
                "Update",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            Assert.That(updateMethod, Is.Not.Null);

            var executionOrder = runnerType.GetCustomAttribute<DefaultExecutionOrder>();
            Assert.That(executionOrder, Is.Not.Null);
            Assert.That(executionOrder.order, Is.LessThan(0));
        }

        [TestCase(true, true, false)]
        [TestCase(true, false, false)]
        [TestCase(false, false, false)]
        [TestCase(false, true, true)]
        public void interact_차단_중에는_상승에지를_기억하지_않아_허용시_재발화한다(
            bool interactionsSuspended,
            bool firing,
            bool expected)
        {
            Type clientType = Type.GetType(
                "Scripts.VLA.VlaInferenceClient, Assembly-CSharp");
            Assert.That(clientType, Is.Not.Null);

            MethodInfo method = clientType.GetMethod(
                "ShouldLatchInteractFiring",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            bool actual = (bool)method.Invoke(
                null,
                new object[] { interactionsSuspended, firing });
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void 고객_NavMesh_핸드오프는_실제_서빙_반경_안쪽인_2m이다()
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            FieldInfo handoffField = runnerType.GetField(
                "CUSTOMER_NAVMESH_HANDOFF_DISTANCE_METERS",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(handoffField, Is.Not.Null);

            float handoffDistance = (float)handoffField.GetRawConstantValue();
            Assert.That(handoffDistance, Is.EqualTo(2f));
        }

        [Test]
        public void 고객_접근_후보의_첫_위치는_직원_현재_위치_방향이다()
        {
            Type assistType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalHallNavMeshAssist, Assembly-CSharp");
            Assert.That(assistType, Is.Not.Null);

            MethodInfo method = assistType.GetMethod(
                "BuildCustomerApproachCandidates",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            Vector3[] candidates = (Vector3[])method.Invoke(
                null,
                new object[]
                {
                    Vector3.zero,
                    new Vector3(0f, 0f, -4f),
                    new Vector3(4f, 0f, 0f),
                    2f
                });

            Assert.That(candidates, Is.Not.Null.And.Not.Empty);
            Assert.That(Vector3.Distance(candidates[0], new Vector3(0f, 0f, -2f)), Is.LessThan(0.001f));
        }

        [Test]
        public void 고객_접근_후보는_직원에서_가장_짧은_유효_경로를_선택한다()
        {
            Type assistType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalHallNavMeshAssist, Assembly-CSharp");
            Assert.That(assistType, Is.Not.Null);

            MethodInfo method = assistType.GetMethod(
                "SelectShortestCustomerApproachCandidate",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            int selected = (int)method.Invoke(
                null,
                new object[] { new[] { 4f, 2f, 3f, float.PositiveInfinity } });
            int noCandidate = (int)method.Invoke(
                null,
                new object[] { new[] { float.PositiveInfinity, float.PositiveInfinity } });

            Assert.That(selected, Is.EqualTo(1));
            Assert.That(noCandidate, Is.EqualTo(-1));
        }

        [Test]
        public void 고객_배지_정렬_후_안정화_시간은_0점5초에서_1초_사이다()
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            FieldInfo durationField = runnerType.GetField(
                "CUSTOMER_BADGE_STABILIZATION_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(durationField, Is.Not.Null);

            float duration = (float)durationField.GetRawConstantValue();
            Assert.That(duration, Is.InRange(0.5f, 1f));
        }

        [Test]
        public void 평가_픽업과_서빙은_서로_다른_청크_스케줄을_사용한다()
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            FieldInfo pickupTimeoutField = runnerType.GetField(
                "PICKUP_PHASE_TIMEOUT_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo serveTimeoutField = runnerType.GetField(
                "SERVE_PHASE_TIMEOUT_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo pickupInitialChunkDurationField = runnerType.GetField(
                "PICKUP_PHASE_INITIAL_CHUNK_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo pickupRepeatedChunkDurationField = runnerType.GetField(
                "PICKUP_PHASE_REPEATING_CHUNK_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo pickupChunkCountField = runnerType.GetField(
                "PICKUP_PHASE_CHUNK_COUNT",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo serveInitialChunkDurationField = runnerType.GetField(
                "SERVE_PHASE_INITIAL_CHUNK_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo serveRepeatedChunkDurationField = runnerType.GetField(
                "SERVE_PHASE_REPEATING_CHUNK_SECONDS",
                BindingFlags.Static | BindingFlags.Public);
            FieldInfo serveChunkCountField = runnerType.GetField(
                "SERVE_PHASE_CHUNK_COUNT",
                BindingFlags.Static | BindingFlags.Public);

            Assert.That(pickupTimeoutField, Is.Not.Null);
            Assert.That(serveTimeoutField, Is.Not.Null);
            Assert.That(pickupInitialChunkDurationField, Is.Not.Null);
            Assert.That(pickupRepeatedChunkDurationField, Is.Not.Null);
            Assert.That(pickupChunkCountField, Is.Not.Null);
            Assert.That(serveInitialChunkDurationField, Is.Not.Null);
            Assert.That(serveRepeatedChunkDurationField, Is.Not.Null);
            Assert.That(serveChunkCountField, Is.Not.Null);
            Assert.That((float)pickupTimeoutField.GetRawConstantValue(), Is.EqualTo(30f));
            Assert.That((float)serveTimeoutField.GetRawConstantValue(), Is.EqualTo(30f));
            Assert.That((float)pickupInitialChunkDurationField.GetRawConstantValue(), Is.EqualTo(10f));
            Assert.That((float)pickupRepeatedChunkDurationField.GetRawConstantValue(), Is.EqualTo(10f));
            Assert.That((int)pickupChunkCountField.GetRawConstantValue(), Is.EqualTo(3));
            Assert.That((float)serveInitialChunkDurationField.GetRawConstantValue(), Is.EqualTo(10f));
            Assert.That((float)serveRepeatedChunkDurationField.GetRawConstantValue(), Is.EqualTo(5f));
            Assert.That((int)serveChunkCountField.GetRawConstantValue(), Is.EqualTo(5));
        }

        [TestCase(false, 0f, 1)]
        [TestCase(false, 9.99f, 1)]
        [TestCase(false, 10f, 2)]
        [TestCase(false, 19.99f, 2)]
        [TestCase(false, 20f, 3)]
        [TestCase(false, 29.99f, 3)]
        [TestCase(false, 30f, 3)]
        [TestCase(true, 0f, 1)]
        [TestCase(true, 9.99f, 1)]
        [TestCase(true, 10f, 2)]
        [TestCase(true, 14.99f, 2)]
        [TestCase(true, 15f, 3)]
        [TestCase(true, 19.99f, 3)]
        [TestCase(true, 20f, 4)]
        [TestCase(true, 24.99f, 4)]
        [TestCase(true, 25f, 5)]
        [TestCase(true, 29.99f, 5)]
        [TestCase(true, 30f, 5)]
        [TestCase(true, 45f, 5)]
        public void 단계_종류와_경과시간에_따라_청크_번호를_계산한다(
            bool servingPhaseStarted,
            float elapsedSeconds,
            int expectedChunk)
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            MethodInfo method = runnerType.GetMethod(
                "GetPhaseChunkIndex",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            int actualChunk = (int)method.Invoke(
                null,
                new object[] { elapsedSeconds, servingPhaseStarted });
            Assert.That(actualChunk, Is.EqualTo(expectedChunk));
        }

        [TestCase(1, 0, false)]
        [TestCase(2, 1, true)]
        [TestCase(2, 2, false)]
        [TestCase(3, 2, true)]
        [TestCase(3, 3, false)]
        [TestCase(4, 3, true)]
        [TestCase(5, 4, true)]
        [TestCase(5, 5, false)]
        public void 청크_시작_중앙정렬은_첫_청크를_제외하고_각_청크당_한번만_수행한다(
            int phaseChunk,
            int lastAlignedChunk,
            bool expected)
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            MethodInfo method = runnerType.GetMethod(
                "ShouldAlignPhaseTarget",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            bool actual = (bool)method.Invoke(
                null,
                new object[] { phaseChunk, lastAlignedChunk });
            Assert.That(actual, Is.EqualTo(expected));
        }

        [TestCase(false, 2, 1, false)]
        [TestCase(true, 1, 1, false)]
        [TestCase(true, 2, 1, true)]
        [TestCase(true, 2, 2, false)]
        [TestCase(true, 3, 2, true)]
        [TestCase(true, 5, 4, true)]
        public void 서빙_청크_시작은_2청크부터_고객_핸드오프_재접근을_수행한다(
            bool servingPhaseStarted,
            int phaseChunk,
            int lastAlignedPhaseChunk,
            bool expected)
        {
            Type runnerType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalRunner, Assembly-CSharp");
            Assert.That(runnerType, Is.Not.Null);

            MethodInfo method = runnerType.GetMethod(
                "ShouldReapproachCustomerAtPhaseStart",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(method, Is.Not.Null);

            bool actual = (bool)method.Invoke(
                null,
                new object[] { servingPhaseStarted, phaseChunk, lastAlignedPhaseChunk });
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void 테이블_차단영역은_테이블과_의자를_포함하되_여유가_작다()
        {
            Type assistType = Type.GetType(
                "Scripts.ServeMode.TeleopEvalHallNavMeshAssist, Assembly-CSharp");
            Assert.That(assistType, Is.Not.Null);

            MethodInfo boundsMethod = assistType.GetMethod(
                "CalculateRectangularTableBlockerBounds",
                BindingFlags.Static | BindingFlags.Public);
            Assert.That(boundsMethod, Is.Not.Null);

            Bounds tableBounds = new Bounds(
                new Vector3(6f, 0.88f, 4f),
                new Vector3(1.83f, 1.76f, 1.83f));
            Vector3[] seatPositions =
            {
                new Vector3(4.6f, 0f, 4f),
                new Vector3(7.4f, 0f, 4f)
            };

            Bounds result = (Bounds)boundsMethod.Invoke(
                null,
                new object[] { tableBounds, seatPositions });

            Assert.That(result.size.x, Is.EqualTo(4.2f).Within(0.1f));
            Assert.That(result.size.z, Is.EqualTo(2.13f).Within(0.1f));
            Assert.That(result.size.x, Is.LessThan(4.5f));
            Assert.That(result.size.z, Is.LessThan(2.5f));
        }
    }
}
