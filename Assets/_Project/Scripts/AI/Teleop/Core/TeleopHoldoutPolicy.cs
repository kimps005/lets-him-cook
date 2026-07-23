using System;
using System.Collections.Generic;
using System.Globalization;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 홀드아웃 분할의 정확 일치 키다. 런타임 InstanceID가 아닌 안정적인 카탈로그 ID만 사용한다.
    /// </summary>
    [Serializable]
    public sealed class TeleopHoldoutKey : IEquatable<TeleopHoldoutKey>
    {
        public TeleopTaskType taskType;
        public int orderNumber = -1;
        public string customerAppearanceId = TeleopDatasetSchema.NOT_APPLICABLE;
        public string seatId = TeleopDatasetSchema.NOT_APPLICABLE;

        /// <summary>
        /// 서빙 작업의 홀드아웃 키를 생성한다.
        /// </summary>
        public static TeleopHoldoutKey CreateServe(
            int orderNumber,
            string customerAppearanceId,
            string seatId)
        {
            var key = new TeleopHoldoutKey
            {
                taskType = TeleopTaskType.Serve,
                orderNumber = orderNumber,
                customerAppearanceId = NormalizeId(customerAppearanceId),
                seatId = NormalizeId(seatId),
            };
            key.ValidateOrThrow();
            return key;
        }

        /// <summary>
        /// 빈 트레이 수거 작업의 홀드아웃 키를 생성한다.
        /// </summary>
        public static TeleopHoldoutKey CreateCollectAndReturnTray(string sourceSeatId)
        {
            var key = new TeleopHoldoutKey
            {
                taskType = TeleopTaskType.CollectAndReturnTray,
                orderNumber = -1,
                customerAppearanceId = TeleopDatasetSchema.NOT_APPLICABLE,
                seatId = string.IsNullOrWhiteSpace(sourceSeatId)
                    ? TeleopDatasetSchema.NOT_APPLICABLE
                    : NormalizeId(sourceSeatId),
            };
            key.ValidateOrThrow();
            return key;
        }

        /// <summary>
        /// manifest에 저장할 안정적인 조합 ID를 반환한다.
        /// </summary>
        public string ToCombinationId()
        {
            ValidateOrThrow();

            string orderValue = taskType == TeleopTaskType.Serve
                ? orderNumber.ToString(CultureInfo.InvariantCulture)
                : TeleopDatasetSchema.NOT_APPLICABLE;

            return string.Join(
                "|",
                TeleopDatasetSchema.ToWireValue(taskType),
                $"order={orderValue}",
                $"appearance={customerAppearanceId}",
                $"seat={seatId}");
        }

        /// <summary>
        /// 작업별 ID 불변조건을 검사한다.
        /// </summary>
        public void ValidateOrThrow()
        {
            customerAppearanceId = NormalizeId(customerAppearanceId);
            seatId = NormalizeId(seatId);

            switch (taskType)
            {
                case TeleopTaskType.Serve:
                    if (orderNumber <= 0)
                    {
                        throw new InvalidOperationException("서빙 홀드아웃의 주문 번호는 1 이상이어야 합니다.");
                    }

                    if (customerAppearanceId == TeleopDatasetSchema.NOT_APPLICABLE ||
                        seatId == TeleopDatasetSchema.NOT_APPLICABLE)
                    {
                        throw new InvalidOperationException("서빙 홀드아웃에는 안정적인 손님 외형 ID와 좌석 ID가 필요합니다.");
                    }

                    break;

                case TeleopTaskType.CollectAndReturnTray:
                    if (orderNumber != -1 ||
                        customerAppearanceId != TeleopDatasetSchema.NOT_APPLICABLE)
                    {
                        throw new InvalidOperationException(
                            "빈 트레이 수거 홀드아웃은 주문 번호 -1과 customerAppearanceId=not_applicable을 사용해야 합니다.");
                    }

                    break;

                default:
                    throw new InvalidOperationException("홀드아웃 작업 종류가 지정되지 않았습니다.");
            }
        }

        public bool Equals(TeleopHoldoutKey other)
        {
            if (other == null)
            {
                return false;
            }

            return taskType == other.taskType &&
                   orderNumber == other.orderNumber &&
                   string.Equals(customerAppearanceId, other.customerAppearanceId, StringComparison.Ordinal) &&
                   string.Equals(seatId, other.seatId, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as TeleopHoldoutKey);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hashCode = (int)taskType;
                hashCode = (hashCode * 397) ^ orderNumber;
                hashCode = (hashCode * 397) ^ (customerAppearanceId?.GetHashCode() ?? 0);
                hashCode = (hashCode * 397) ^ (seatId?.GetHashCode() ?? 0);
                return hashCode;
            }
        }

        private static string NormalizeId(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? TeleopDatasetSchema.NOT_APPLICABLE
                : value.Trim();
        }
    }

    /// <summary>
    /// 녹화 전에 사람이 명시적으로 예약하는 단일 홀드아웃 조합 규칙이다.
    /// </summary>
    [Serializable]
    public sealed class TeleopHoldoutRule
    {
        public TeleopHoldoutKey key = new TeleopHoldoutKey();
        public TeleopSplitAssignment splitAssignment = TeleopSplitAssignment.Unassigned;
        public bool evaluationOnly;
    }

    /// <summary>
    /// 한 에피소드에 적용된 홀드아웃 판정 결과다.
    /// </summary>
    [Serializable]
    public sealed class TeleopHoldoutAssignment
    {
        public string combinationId = string.Empty;
        public string policyVersion = string.Empty;
        public TeleopSplitAssignment splitAssignment = TeleopSplitAssignment.Unassigned;
        public bool evaluationOnly;
        public bool isExplicitlyReserved;
    }

    /// <summary>
    /// 주문 번호 × 손님 외형 × 좌석 조합을 녹화 전에 명시적으로 예약하는 정책이다.
    /// 해시 기반 무작위 분할을 사용하지 않아 같은 조합의 train/test 누수를 구조적으로 차단한다.
    /// </summary>
    [Serializable]
    public sealed class TeleopHoldoutPolicy
    {
        public string policyVersion = string.Empty;
        public TeleopHoldoutRule[] rules = Array.Empty<TeleopHoldoutRule>();

        /// <summary>
        /// 정확히 일치하는 예약 규칙을 찾아 분할을 반환한다. 미예약 조합은 Unassigned다.
        /// </summary>
        public TeleopHoldoutAssignment Resolve(TeleopHoldoutKey key)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            ValidateOrThrow();
            key.ValidateOrThrow();

            for (int index = 0; index < rules.Length; index++)
            {
                TeleopHoldoutRule rule = rules[index];
                if (rule.key.Equals(key))
                {
                    return new TeleopHoldoutAssignment
                    {
                        combinationId = key.ToCombinationId(),
                        policyVersion = policyVersion,
                        splitAssignment = rule.splitAssignment,
                        evaluationOnly = rule.evaluationOnly,
                        isExplicitlyReserved = true,
                    };
                }
            }

            return new TeleopHoldoutAssignment
            {
                combinationId = key.ToCombinationId(),
                policyVersion = policyVersion,
                splitAssignment = TeleopSplitAssignment.Unassigned,
                evaluationOnly = false,
                isExplicitlyReserved = false,
            };
        }

        /// <summary>
        /// 정책 버전, 규칙 키, 중복 및 평가 전용 분할을 전수 검사한다.
        /// </summary>
        public void ValidateOrThrow()
        {
            if (string.IsNullOrWhiteSpace(policyVersion))
            {
                throw new InvalidOperationException("홀드아웃 정책 버전이 필요합니다.");
            }

            if (rules == null)
            {
                throw new InvalidOperationException("홀드아웃 규칙 배열이 null입니다.");
            }

            var seenKeys = new HashSet<TeleopHoldoutKey>();

            for (int index = 0; index < rules.Length; index++)
            {
                TeleopHoldoutRule rule = rules[index];
                if (rule == null || rule.key == null)
                {
                    throw new InvalidOperationException($"홀드아웃 규칙 {index}의 키가 없습니다.");
                }

                rule.key.ValidateOrThrow();

                if (rule.splitAssignment == TeleopSplitAssignment.Unassigned)
                {
                    throw new InvalidOperationException($"홀드아웃 규칙 {index}의 split이 지정되지 않았습니다.");
                }

                if (rule.evaluationOnly && rule.splitAssignment == TeleopSplitAssignment.Train)
                {
                    throw new InvalidOperationException("평가 전용 조합을 train split에 예약할 수 없습니다.");
                }

                // 동일 조합의 중복 규칙 자체를 금지해 train/test 이중 배정을 원천 차단한다.
                if (!seenKeys.Add(rule.key))
                {
                    throw new InvalidOperationException(
                        $"중복 홀드아웃 조합이 있습니다: {rule.key.ToCombinationId()}");
                }
            }
        }
    }
}

