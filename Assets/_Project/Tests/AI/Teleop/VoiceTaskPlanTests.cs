using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class VoiceTaskPlanTests
    {
        [Test]
        public void 서빙_명령은_트레이_픽업_시작_단계로_정규화된다()
        {
            bool parsed = VoiceTaskPlan.TryParse(
                "{\"task\":\"serve\",\"initialStage\":\"PICKUP_SERVING_TRAY\",\"orderNumber\":-1}",
                "서빙해",
                out VoiceTaskPlan plan,
                out string error);

            Assert.That(parsed, Is.True, error);
            Assert.That(plan.Task, Is.EqualTo(VoiceCommandKind.Serve));
            Assert.That(plan.InitialStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.SERVE_PICKUP_SERVING_TRAY));
            Assert.That(plan.SourceText, Is.EqualTo("서빙해"));
        }

        [Test]
        public void 트레이_수거_명령은_빈_트레이_검색_단계로_정규화된다()
        {
            bool parsed = VoiceTaskPlan.TryParse(
                "```json\n{\"task\":\"collect_and_return_tray\",\"initialStage\":\"SEARCH_EMPTY_TRAY\"}\n```",
                "트레이 수거해",
                out VoiceTaskPlan plan,
                out string error);

            Assert.That(parsed, Is.True, error);
            Assert.That(plan.Task, Is.EqualTo(VoiceCommandKind.CollectAndReturnTray));
            Assert.That(plan.InitialStage, Is.EqualTo(
                FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY));
        }

        [Test]
        public void 작업과_초기_FSM_단계가_불일치하면_거부한다()
        {
            bool parsed = VoiceTaskPlan.TryParse(
                "{\"task\":\"serve\",\"initialStage\":\"SEARCH_EMPTY_TRAY\"}",
                "서빙해",
                out _,
                out string error);

            Assert.That(parsed, Is.False);
            Assert.That(error, Does.Contain("초기 FSM 단계"));
        }
    }
}
