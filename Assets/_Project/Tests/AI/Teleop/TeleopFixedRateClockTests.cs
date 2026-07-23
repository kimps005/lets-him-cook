using System;
using System.Collections.Generic;
using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class TeleopFixedRateClockTests
    {
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void 렌더_FPS와_무관하게_1초_구간에_10개_틱을_방출한다(int renderFps)
        {
            var clock = new TeleopFixedRateClock(
                TeleopFixedRateClock.DEFAULT_CONTROL_HZ,
                maxTicksPerAdvance: 16);
            var tickIndices = new List<long>();
            var tickTimestamps = new List<double>();
            clock.Reset(0d);

            // [0, 1) 구간의 렌더 프레임을 흘려도 논리 틱은 0.0~0.9초의 10개로 동일해야 한다.
            for (int renderFrame = 0; renderFrame < renderFps; renderFrame++)
            {
                double now = renderFrame / (double)renderFps;
                TeleopClockAdvance advance = clock.Advance(now);

                for (int offset = 0; offset < advance.EmittedTickCount; offset++)
                {
                    tickIndices.Add(advance.GetTickIndex(offset));
                    tickTimestamps.Add(advance.GetTickTimestampSeconds(offset));
                }
            }

            Assert.That(tickIndices, Has.Count.EqualTo(10));

            for (int tick = 0; tick < 10; tick++)
            {
                Assert.That(tickIndices[tick], Is.EqualTo(tick));
                Assert.That(tickTimestamps[tick], Is.EqualTo(tick * 0.1d).Within(1e-9d));
            }
        }

        [Test]
        public void 틱_사이에는_새_행동_갱신을_요청하지_않는다()
        {
            var clock = new TeleopFixedRateClock();
            clock.Reset(0d);

            Assert.That(clock.Advance(0d).EmittedTickCount, Is.EqualTo(1));
            Assert.That(clock.Advance(0.05d).EmittedTickCount, Is.EqualTo(0));
            Assert.That(clock.Advance(0.099d).EmittedTickCount, Is.EqualTo(0));
            Assert.That(clock.Advance(0.1d).EmittedTickCount, Is.EqualTo(1));
        }

        [Test]
        public void 처리_한도를_넘긴_틱을_조용히_버리지_않고_보고한다()
        {
            var clock = new TeleopFixedRateClock(controlHz: 10d, maxTicksPerAdvance: 2);
            clock.Reset(0d);

            TeleopClockAdvance advance = clock.Advance(0.5d);

            Assert.That(advance.EmittedTickCount, Is.EqualTo(2));
            Assert.That(advance.DroppedTickCount, Is.EqualTo(4));
            Assert.That(advance.HasDroppedTicks, Is.True);
            Assert.That(advance.GetTickIndex(0), Is.EqualTo(0));
            Assert.That(advance.GetTickIndex(1), Is.EqualTo(1));

            TeleopClockAdvance nextAdvance = clock.Advance(0.6d);
            Assert.That(nextAdvance.GetTickIndex(0), Is.EqualTo(6));
        }

        [Test]
        public void 단조_증가하지_않는_시각을_거부한다()
        {
            var clock = new TeleopFixedRateClock();
            clock.Reset(1d);
            clock.Advance(1.1d);

            Assert.Throws<InvalidOperationException>(() => clock.Advance(1.05d));
        }
    }
}

