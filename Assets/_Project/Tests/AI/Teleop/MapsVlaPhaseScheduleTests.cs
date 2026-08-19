using NUnit.Framework;
using AI.Teleop.Core.Maps;

namespace AI.Teleop.Tests
{
    public sealed class MapsVlaPhaseScheduleTests
    {
        [Test]
        public void 픽업_청크는_10초씩_세_구간이다()
        {
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkCount(MapsVlaPhaseSchedule.Phase.Pickup),
                Is.EqualTo(3));
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkDuration(MapsVlaPhaseSchedule.Phase.Pickup, 0),
                Is.EqualTo(10f));
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkDuration(MapsVlaPhaseSchedule.Phase.Pickup, 1),
                Is.EqualTo(10f));
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkDuration(MapsVlaPhaseSchedule.Phase.Pickup, 2),
                Is.EqualTo(10f));
        }

        [Test]
        public void 서빙_청크는_10초_후_5초씩_네_번이다()
        {
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkCount(MapsVlaPhaseSchedule.Phase.Serving),
                Is.EqualTo(5));
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkDuration(MapsVlaPhaseSchedule.Phase.Serving, 0),
                Is.EqualTo(10f));
            for (int index = 1; index < 5; index++)
            {
                Assert.That(
                    MapsVlaPhaseSchedule.GetChunkDuration(
                        MapsVlaPhaseSchedule.Phase.Serving,
                        index),
                    Is.EqualTo(5f));
            }
        }

        [TestCase(MapsVlaPhaseSchedule.Phase.Pickup, 0f, 0)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Pickup, 9.999f, 0)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Pickup, 10f, 1)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Pickup, 20f, 2)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Pickup, 30f, -1)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Serving, 9.999f, 0)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Serving, 10f, 1)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Serving, 14.999f, 1)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Serving, 15f, 2)]
        [TestCase(MapsVlaPhaseSchedule.Phase.Serving, 30f, -1)]
        public void 시간_경계에서_청크_번호를_결정한다(
            MapsVlaPhaseSchedule.Phase phase,
            float elapsedSeconds,
            int expectedChunk)
        {
            Assert.That(
                MapsVlaPhaseSchedule.GetChunkIndex(phase, elapsedSeconds),
                Is.EqualTo(expectedChunk));
        }

        [Test]
        public void 첫_청크_이후에는_새_청크마다_목표_정렬을_요청한다()
        {
            Assert.That(
                MapsVlaPhaseSchedule.ShouldAlignTarget(0, 0),
                Is.False);
            Assert.That(
                MapsVlaPhaseSchedule.ShouldAlignTarget(1, 0),
                Is.True);
            Assert.That(
                MapsVlaPhaseSchedule.ShouldAlignTarget(1, 1),
                Is.False);
        }
    }
}
