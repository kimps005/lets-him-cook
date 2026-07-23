using System;
using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class TeleopHoldoutPolicyTests
    {
        [Test]
        public void 예약한_서빙_조합은_정확히_지정한_Test로_배정된다()
        {
            TeleopHoldoutKey reservedKey = TeleopHoldoutKey.CreateServe(3, "appearance_red", "seat_02");
            var policy = CreatePolicy(
                new TeleopHoldoutRule
                {
                    key = reservedKey,
                    splitAssignment = TeleopSplitAssignment.Test,
                    evaluationOnly = true,
                });

            TeleopHoldoutAssignment assignment = policy.Resolve(
                TeleopHoldoutKey.CreateServe(3, "appearance_red", "seat_02"));

            Assert.That(assignment.splitAssignment, Is.EqualTo(TeleopSplitAssignment.Test));
            Assert.That(assignment.evaluationOnly, Is.True);
            Assert.That(assignment.isExplicitlyReserved, Is.True);
            Assert.That(
                assignment.combinationId,
                Is.EqualTo("serve|order=3|appearance=appearance_red|seat=seat_02"));
        }

        [Test]
        public void 예약하지_않은_조합은_임의_해시_분할하지_않고_Unassigned다()
        {
            var policy = CreatePolicy(
                new TeleopHoldoutRule
                {
                    key = TeleopHoldoutKey.CreateServe(3, "appearance_red", "seat_02"),
                    splitAssignment = TeleopSplitAssignment.Test,
                    evaluationOnly = true,
                });

            TeleopHoldoutAssignment assignment = policy.Resolve(
                TeleopHoldoutKey.CreateServe(4, "appearance_blue", "seat_03"));

            Assert.That(assignment.splitAssignment, Is.EqualTo(TeleopSplitAssignment.Unassigned));
            Assert.That(assignment.isExplicitlyReserved, Is.False);
        }

        [Test]
        public void 같은_조합을_두_Split에_중복_예약하면_거부한다()
        {
            TeleopHoldoutKey firstKey = TeleopHoldoutKey.CreateServe(3, "appearance_red", "seat_02");
            TeleopHoldoutKey duplicateKey = TeleopHoldoutKey.CreateServe(3, "appearance_red", "seat_02");
            var policy = CreatePolicy(
                new TeleopHoldoutRule
                {
                    key = firstKey,
                    splitAssignment = TeleopSplitAssignment.Train,
                },
                new TeleopHoldoutRule
                {
                    key = duplicateKey,
                    splitAssignment = TeleopSplitAssignment.Test,
                    evaluationOnly = true,
                });

            Assert.Throws<InvalidOperationException>(() => policy.ValidateOrThrow());
        }

        [Test]
        public void 평가_전용_조합을_Train에_배정하면_거부한다()
        {
            var policy = CreatePolicy(
                new TeleopHoldoutRule
                {
                    key = TeleopHoldoutKey.CreateServe(3, "appearance_red", "seat_02"),
                    splitAssignment = TeleopSplitAssignment.Train,
                    evaluationOnly = true,
                });

            Assert.Throws<InvalidOperationException>(() => policy.ValidateOrThrow());
        }

        [Test]
        public void 수거_작업은_주문과_외형을_NotApplicable로_고정한다()
        {
            TeleopHoldoutKey key = TeleopHoldoutKey.CreateCollectAndReturnTray("seat_04");

            Assert.That(key.orderNumber, Is.EqualTo(-1));
            Assert.That(key.customerAppearanceId, Is.EqualTo(TeleopDatasetSchema.NOT_APPLICABLE));
            Assert.That(
                key.ToCombinationId(),
                Is.EqualTo(
                    "collect_and_return_tray|order=not_applicable|" +
                    "appearance=not_applicable|seat=seat_04"));
        }

        private static TeleopHoldoutPolicy CreatePolicy(params TeleopHoldoutRule[] rules)
        {
            return new TeleopHoldoutPolicy
            {
                policyVersion = "serve_holdout_v1",
                rules = rules,
            };
        }
    }
}

