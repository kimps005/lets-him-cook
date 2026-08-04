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
    }
}
