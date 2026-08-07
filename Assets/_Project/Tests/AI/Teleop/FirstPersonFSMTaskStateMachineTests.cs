using AI.Teleop.Core;
using NUnit.Framework;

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
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR));
        }

        [Test]
        public void 부정_반납장소_판정도_UNCLEAR로_정규화한다()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();

            fsm.BeginCollectAndReturnTray();
            fsm.NotifyEmptyTrayCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            fsm.NotifyEmptyTrayPickedUp();
            fsm.NotifyTrayStationCheckStarted();
            fsm.ApplyVlmResult(
                FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED);

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR));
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
        public void 런타임에_없는_CHECK_CONFIRMED_조합을_거부한다()
        {
            Assert.Throws<System.ArgumentException>(() =>
                FirstPersonFSMTaskPrompt.Compose(
                    "collect and return the tray",
                    FirstPersonFSMTaskStateMachine.COLLECT_CHECK_EMPTY_TRAY,
                    FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED));
        }

        [Test]
        public void 서빙_명령에_수거_단계가_섞이면_거부한다()
        {
            Assert.Throws<System.ArgumentException>(() =>
                FirstPersonFSMTaskPrompt.Compose(
                    "serve customer 3",
                    FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY,
                    FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR));
        }

        [Test]
        public void ServeUnclearReturnsToCustomerSearch()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();
            fsm.BeginServe();
            fsm.NotifyServingTrayAcquired();
            fsm.NotifyCustomerCheckStarted();

            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR);

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR));
        }

        [Test]
        public void CollectUnclearReturnsToTheMatchingSearchStage()
        {
            var fsm = new FirstPersonFSMTaskStateMachine();
            fsm.BeginCollectAndReturnTray();
            fsm.NotifyEmptyTrayCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR);
            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY));

            fsm.NotifyEmptyTrayCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            fsm.NotifyEmptyTrayPickedUp();
            fsm.NotifyTrayStationCheckStarted();
            fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR);

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR));
        }

        [Test]
        public void InstructionChangeRejectsThePreviousObservationResponse()
        {
            var gate = new VlaObservationRequestGate();
            gate.BeginRequest(10);

            gate.InvalidateForInstructionChange();
            gate.BeginRequest(11);

            Assert.That(gate.TryComplete(10), Is.False);
            Assert.That(gate.IsRequestInFlight, Is.True);
            Assert.That(gate.TryComplete(11), Is.True);
            Assert.That(gate.IsRequestInFlight, Is.False);
            Assert.That(gate.Generation, Is.EqualTo(1));
        }

        [Test]
        public void InteractionPolicyOnlyAllowsTaskStageCompatibleEdges()
        {
            Assert.That(
                VlaFsmInteractionPolicy.Decide(
                    FirstPersonFSMTaskStateMachine.TaskKind.Serve,
                    FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER,
                    false,
                    false,
                    false),
                Is.EqualTo(VlaFsmInteractionKind.Blocked));
            Assert.That(
                VlaFsmInteractionPolicy.Decide(
                    FirstPersonFSMTaskStateMachine.TaskKind.Serve,
                    FirstPersonFSMTaskStateMachine.SERVE_INTERACT,
                    true,
                    true,
                    true),
                Is.EqualTo(VlaFsmInteractionKind.Serve));
            Assert.That(
                VlaFsmInteractionPolicy.Decide(
                    FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray,
                    FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY,
                    true,
                    true,
                    false),
                Is.EqualTo(VlaFsmInteractionKind.ReturnTray));
            Assert.That(
                VlaFsmInteractionPolicy.Decide(
                    FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray,
                    FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY,
                    true,
                    true,
                    true),
                Is.EqualTo(VlaFsmInteractionKind.Blocked));
        }

        [Test]
        public void VlmBoundingBoxAcceptsNormalizedCenteredTarget()
        {
            bool centered = VlmTargetBoundingBox.IsCentered(
                new[] { 0.35f, 0.2f, 0.65f, 0.8f },
                0.25f,
                0.25f,
                out float centerX,
                out float centerY);

            Assert.That(centered, Is.True);
            Assert.That(centerX, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(centerY, Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void VlmBoundingBoxAcceptsQwenThousandScaleCoordinates()
        {
            bool centered = VlmTargetBoundingBox.IsCentered(
                new[] { 350f, 200f, 650f, 800f },
                0.25f,
                0.25f,
                out float centerX,
                out float centerY);

            Assert.That(centered, Is.True);
            Assert.That(centerX, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(centerY, Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void VlmBoundingBoxRejectsOffCenterOrInvalidCoordinates()
        {
            Assert.That(
                VlmTargetBoundingBox.IsCentered(
                    new[] { 0.01f, 0.2f, 0.2f, 0.8f },
                    0.25f,
                    0.25f,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                VlmTargetBoundingBox.IsCentered(
                    new[] { 0.7f, 0.2f, 0.3f, 0.8f },
                    0.25f,
                    0.25f,
                    out _,
                    out _),
                Is.False);
            Assert.That(
                VlmTargetBoundingBox.IsCentered(
                    null,
                    0.25f,
                    0.25f,
                    out _,
                    out _),
                Is.False);
        }
    }
}
