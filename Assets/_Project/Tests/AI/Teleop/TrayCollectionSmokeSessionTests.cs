using NUnit.Framework;
using Scripts.ServeMode.Demo;

namespace AI.Teleop.Tests
{
    public sealed class TrayCollectionSmokeSessionTests
    {
        [Test]
        public void 수거_타임아웃은_30초를_10초씩_세_번으로_나눈다()
        {
            var policy = new TrayCollectionRetryPolicy(30f, 10f);

            Assert.That(policy.TotalTimeoutSeconds, Is.EqualTo(30f));
            Assert.That(policy.AttemptTimeoutSeconds, Is.EqualTo(10f));
            Assert.That(policy.MaxAttempts, Is.EqualTo(3));
        }

        [Test]
        public void 결과를_기록할_때마다_회차와_성공여부를_반환한다()
        {
            var session = new TrayCollectionSmokeSession(10);

            TrayCollectionSmokeResult first = session.Record("success");
            TrayCollectionSmokeResult second = session.Record("timeout");

            Assert.That(first.ordinal, Is.EqualTo(1));
            Assert.That(first.success, Is.True);
            Assert.That(second.ordinal, Is.EqualTo(2));
            Assert.That(second.success, Is.False);
            Assert.That(second.detail, Is.EqualTo("timeout"));
        }

        [Test]
        public void 목표_회차에_도달하면_완료된다()
        {
            var session = new TrayCollectionSmokeSession(2);

            session.Record("success");
            Assert.That(session.IsComplete, Is.False);

            session.Record("vlm_fatal");
            Assert.That(session.IsComplete, Is.True);
            Assert.That(session.SuccessCount, Is.EqualTo(1));
            Assert.That(session.FailureCount, Is.EqualTo(1));
        }
    }
}
