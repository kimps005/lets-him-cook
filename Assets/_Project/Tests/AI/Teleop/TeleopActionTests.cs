using System;
using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class TeleopActionTests
    {
        [Test]
        public void ToOrderedVector_항상_Forward_Strafe_Yaw_Pitch_Interact_순서다()
        {
            var action = new TeleopAction(0.1f, -0.2f, 0.3f, -0.4f, 1f);

            CollectionAssert.AreEqual(
                new[] { 0.1f, -0.2f, 0.3f, -0.4f, 1f },
                action.ToOrderedVector());
        }

        [Test]
        public void 생성자_연속값을_클램프하고_Interact를_이진화한다()
        {
            var action = new TeleopAction(2f, -2f, 0.25f, -0.25f, 0.5f);

            Assert.That(action.forward, Is.EqualTo(1f));
            Assert.That(action.strafe, Is.EqualTo(-1f));
            Assert.That(action.yaw, Is.EqualTo(0.25f));
            Assert.That(action.pitch, Is.EqualTo(-0.25f));
            Assert.That(action.interact, Is.EqualTo(1f));
            Assert.That(action.IsValid(out string error), Is.True, error);
        }

        [Test]
        public void FromOrderedVector_5차원이_아니면_거부한다()
        {
            Assert.Throws<ArgumentException>(
                () => TeleopAction.FromOrderedVector(new[] { 0f, 0f, 0f, 0f }));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void 생성자_유한수가_아닌_행동을_거부한다(float invalidValue)
        {
            Assert.Throws<ArgumentException>(
                () => new TeleopAction(invalidValue, 0f, 0f, 0f, 0f));
        }

        [Test]
        public void IsValid_역직렬화로_들어온_비이진_Interact를_거부한다()
        {
            var action = TeleopAction.Zero;
            action.interact = 0.25f;

            Assert.That(action.IsValid(out string error), Is.False);
            StringAssert.Contains("0 또는 1", error);
        }
    }
}

