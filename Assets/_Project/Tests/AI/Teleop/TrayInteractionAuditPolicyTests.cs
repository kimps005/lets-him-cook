using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class TrayInteractionAuditPolicyTests
    {
        [Test]
        public void 트레이_없는_픽업_발화는_false_positive로_분류된다()
        {
            string result = TrayInteractionAuditPolicy.ClassifyPickupFire(
                trayVisible: false,
                heldTray: false,
                stage: "APPROACH_EMPTY_TRAY");

            Assert.That(result, Is.EqualTo("false_positive_interact"));
        }

        [Test]
        public void 빈_트레이_확인_전의_픽업_발화는_픽업시도로_분류된다()
        {
            string result = TrayInteractionAuditPolicy.ClassifyPickupFire(
                trayVisible: true,
                heldTray: false,
                stage: "APPROACH_EMPTY_TRAY");

            Assert.That(result, Is.EqualTo("pickup_attempt"));
        }

        [Test]
        public void 트레이를_들고_스테이션에_편입되면_반납성공으로_분류된다()
        {
            string result = TrayInteractionAuditPolicy.ClassifyReturnResult(
                heldTray: true,
                stationChild: true,
                apiSuccess: true);

            Assert.That(result, Is.EqualTo("return_success"));
        }

        [Test]
        public void 트레이를_들지_않은_반납_발화는_잘못된_반납으로_분류된다()
        {
            string result = TrayInteractionAuditPolicy.ClassifyReturnResult(
                heldTray: false,
                stationChild: false,
                apiSuccess: false);

            Assert.That(result, Is.EqualTo("return_without_tray"));
        }
    }
}
