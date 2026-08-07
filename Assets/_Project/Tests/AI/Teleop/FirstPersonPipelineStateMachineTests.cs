using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class FirstPersonPipelineStateMachineTests
    {
        [Test]
        public void 정답_번호_확인_뒤_접근과_완료로_전이한다()
        {
            var fsm = new FirstPersonPipelineStateMachine();

            fsm.BeginServe();
            fsm.NotifyTrayAcquired();
            fsm.NotifyCheckStarted();
            fsm.NotifyTargetConfirmed();
            fsm.NotifyApproachStarted();
            fsm.NotifyServeStarted();
            fsm.NotifyDone();

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonPipelineStateMachine.STAGE_DONE));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonPipelineStateMachine.RESULT_CONFIRMED));
        }

        [Test]
        public void 틀린_번호는_부정_결과와_함께_검색으로_돌아간다()
        {
            var fsm = new FirstPersonPipelineStateMachine();

            fsm.BeginServe();
            fsm.NotifyTrayAcquired();
            fsm.NotifyCheckStarted();
            fsm.NotifyTargetRejected();

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonPipelineStateMachine.STAGE_SEARCH_CUSTOMER));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonPipelineStateMachine.RESULT_NOT_CONFIRMED));
        }

        [Test]
        public void 접근_중_목표를_놓치면_재확인으로_전이한다()
        {
            var fsm = new FirstPersonPipelineStateMachine();

            fsm.BeginServe();
            fsm.NotifyTrayAcquired();
            fsm.NotifyTargetConfirmed();
            fsm.NotifyApproachStarted();
            fsm.NotifyTargetLost();

            Assert.That(fsm.CurrentStage, Is.EqualTo(
                FirstPersonPipelineStateMachine.STAGE_RECHECK_TARGET));
            Assert.That(fsm.VlmResult, Is.EqualTo(
                FirstPersonPipelineStateMachine.RESULT_UNCLEAR));
        }
    }
}
