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
    }
}
