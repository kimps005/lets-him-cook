using System;
using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    /// <summary>
    /// 추론 서버 응답의 5채널(schema v3) 해석 규약을 고정하는 테스트.
    /// 구형 4D 매핑으로 회귀하면 a3(pitch)이 interact로 해석되어 원치 않는 줍기/서빙이 발화하므로,
    /// 차원·길이 검증과 채널 순서를 모두 잠가 둔다.
    /// </summary>
    public class TeleopActionChunkTests
    {
        /// <summary>스텝 2개짜리 정상 청크 — 각 스텝의 5채널이 모두 다른 값이라 순서 오류가 드러난다.</summary>
        private static float[] TwoStepChunk()
        {
            return new[]
            {
                0.1f, 0.2f, 0.3f, 0.4f, 0f,   // step 0: interact 미발화
                -0.5f, -0.6f, -0.7f, -0.8f, 1f, // step 1: interact 발화
            };
        }

        [Test]
        public void TryValidate_5채널_청크를_통과시킨다()
        {
            bool ok = TeleopActionChunk.TryValidate(TwoStepChunk(), 2, 5, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(error, Is.Empty);
        }

        [TestCase(4)]
        [TestCase(6)]
        [TestCase(0)]
        public void TryValidate_ActionDim이_5가_아니면_거부한다(int actionDim)
        {
            bool ok = TeleopActionChunk.TryValidate(TwoStepChunk(), 2, actionDim, out string error);

            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void TryValidate_길이가_5의_배수가_아니면_거부한다()
        {
            // 9개 = 5의 배수가 아님 → 마지막 스텝이 잘려 채널이 밀린다
            float[] truncated = { 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f };

            bool ok = TeleopActionChunk.TryValidate(truncated, 2, 5, out string error);

            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void TryValidate_신고한_청크_길이와_배열_길이가_다르면_거부한다()
        {
            // 배열은 2스텝인데 chunk_len이 3이라고 신고한 경우
            bool ok = TeleopActionChunk.TryValidate(TwoStepChunk(), 3, 5, out string error);

            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void TryValidate_배열이_null이면_거부한다()
        {
            bool ok = TeleopActionChunk.TryValidate(null, 2, 5, out string error);

            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void TryValidate_유한수가_아닌_값이_하나라도_있으면_거부한다(float invalidValue)
        {
            float[] chunk = TwoStepChunk();
            chunk[7] = invalidValue;

            bool ok = TeleopActionChunk.TryValidate(chunk, 2, 5, out string error);

            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void At_각_스텝을_Forward_Strafe_Yaw_Pitch_Interact_순서로_읽는다()
        {
            float[] chunk = TwoStepChunk();

            TeleopAction step0 = TeleopActionChunk.At(chunk, 2, 0);
            TeleopAction step1 = TeleopActionChunk.At(chunk, 2, 1);

            Assert.That(step0.forward, Is.EqualTo(0.1f).Within(1e-6f));
            Assert.That(step0.strafe, Is.EqualTo(0.2f).Within(1e-6f));
            Assert.That(step0.yaw, Is.EqualTo(0.3f).Within(1e-6f));
            Assert.That(step0.pitch, Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(step0.interact, Is.EqualTo(0f));

            Assert.That(step1.forward, Is.EqualTo(-0.5f).Within(1e-6f));
            Assert.That(step1.strafe, Is.EqualTo(-0.6f).Within(1e-6f));
            Assert.That(step1.yaw, Is.EqualTo(-0.7f).Within(1e-6f));
            Assert.That(step1.pitch, Is.EqualTo(-0.8f).Within(1e-6f));
            Assert.That(step1.interact, Is.EqualTo(1f));
        }

        [Test]
        public void At_Pitch가_커도_Interact로_새지_않는다()
        {
            // 구형 4D 매핑(a3=interact)이 남아 있으면 pitch=1.0이 interact 발화로 오인된다
            float[] chunk = { 0f, 0f, 0f, 1f, 0f };

            TeleopAction action = TeleopActionChunk.At(chunk, 1, 0);

            Assert.That(action.pitch, Is.EqualTo(1f));
            Assert.That(action.interact, Is.EqualTo(0f), "a3(pitch)이 interact로 해석되면 안 된다");
        }

        [Test]
        public void At_Interact는_a4만_보고_0_5_기준으로_이진화한다()
        {
            float[] below = { 0f, 0f, 0f, 0f, 0.49f };
            float[] atThreshold = { 0f, 0f, 0f, 0f, 0.5f };

            Assert.That(TeleopActionChunk.At(below, 1, 0).interact, Is.EqualTo(0f));
            Assert.That(TeleopActionChunk.At(atThreshold, 1, 0).interact, Is.EqualTo(1f));
        }

        [Test]
        public void At_연속_채널을_범위_밖에서_클램프한다()
        {
            float[] chunk = { 5f, -5f, 2f, -2f, 0f };

            TeleopAction action = TeleopActionChunk.At(chunk, 1, 0);

            Assert.That(action.forward, Is.EqualTo(1f));
            Assert.That(action.strafe, Is.EqualTo(-1f));
            Assert.That(action.yaw, Is.EqualTo(1f));
            Assert.That(action.pitch, Is.EqualTo(-1f));
        }

        [TestCase(-1)]
        [TestCase(2)]
        public void At_청크_범위_밖_인덱스를_거부한다(int stepIndex)
        {
            float[] chunk = TwoStepChunk();

            Assert.Throws<ArgumentOutOfRangeException>(
                () => TeleopActionChunk.At(chunk, 2, stepIndex));
        }

        /// <summary>
        /// interact 상승 에지 규약 — 연속 청크에서 임계값을 넘고 있는 동안 재발화하면 안 된다.
        /// VlaInferenceClient.ApplyAction의 _prevInteractFiring 래치와 동일한 판정을 재현한다.
        /// </summary>
        [Test]
        public void Interact_상승_에지에서만_1회_발화한다()
        {
            // 0.0 → 0.4 → 0.6 → 0.7 → 0.2 → 0.9 : 상승 돌파는 2회(0.6 진입, 0.9 진입)
            float[] interactSequence = { 0f, 0.4f, 0.6f, 0.7f, 0.2f, 0.9f };
            var chunk = new float[interactSequence.Length * 5];
            for (int step = 0; step < interactSequence.Length; step++)
            {
                chunk[step * 5 + TeleopAction.INTERACT_INDEX] = interactSequence[step];
            }

            Assert.That(
                TeleopActionChunk.TryValidate(chunk, interactSequence.Length, 5, out string error),
                Is.True,
                error);

            int fireCount = 0;
            bool previousFiring = false;
            for (int step = 0; step < interactSequence.Length; step++)
            {
                bool firing = TeleopActionChunk.At(chunk, interactSequence.Length, step).interact >= 0.5f;
                if (firing && !previousFiring)
                {
                    fireCount++;
                }
                previousFiring = firing;
            }

            Assert.That(fireCount, Is.EqualTo(2), "상승 에지에서만 발화해야 하며 유지 구간은 재발화하지 않는다");
        }
    }
}
