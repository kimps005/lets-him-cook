using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class PickupMotionConstraintTests
    {
        [Test]
        public void 픽업_범위_밖에서는_전진만_허용하고_시선과_횡이동을_차단한다()
        {
            var action = new TeleopAction(
                forward: 0.8f,
                strafe: -0.4f,
                yaw: 0.3f,
                pitch: 0.2f,
                interact: 0f);

            TeleopAction constrained = VlaPickupMotionConstraint.Apply(
                action,
                horizontalDistanceMeters: 3.15f,
                stopDistanceMeters: 2f);

            Assert.That(constrained.forward, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(constrained.strafe, Is.Zero);
            Assert.That(constrained.yaw, Is.Zero);
            Assert.That(constrained.pitch, Is.Zero);
            Assert.That(constrained.interact, Is.Zero);
        }

        [Test]
        public void 픽업_범위_안에서는_이동을_멈추고_interact는_유지한다()
        {
            var action = new TeleopAction(
                forward: 0.8f,
                strafe: 0.1f,
                yaw: -0.2f,
                pitch: -0.1f,
                interact: 1f);

            TeleopAction constrained = VlaPickupMotionConstraint.Apply(
                action,
                horizontalDistanceMeters: 1.5f,
                stopDistanceMeters: 2f);

            Assert.That(constrained.forward, Is.Zero);
            Assert.That(constrained.strafe, Is.Zero);
            Assert.That(constrained.yaw, Is.Zero);
            Assert.That(constrained.pitch, Is.Zero);
            Assert.That(constrained.interact, Is.EqualTo(1f));
        }

        [Test]
        public void 픽업_범위_밖의_후진_명령은_전진으로_뒤집지_않고_정지한다()
        {
            var action = new TeleopAction(
                forward: -0.7f,
                strafe: 0f,
                yaw: 0f,
                pitch: 0f,
                interact: 0f);

            TeleopAction constrained = VlaPickupMotionConstraint.Apply(
                action,
                horizontalDistanceMeters: 3f,
                stopDistanceMeters: 2f);

            Assert.That(constrained.forward, Is.Zero);
        }
    }
}
