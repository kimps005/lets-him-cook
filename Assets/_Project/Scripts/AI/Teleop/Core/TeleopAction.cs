using System;
using System.Collections.Generic;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 사람 시연, AI 추론, 리플레이가 공통으로 사용하는 5채널 정규화 행동이다.
    /// 직렬화 필드 순서는 a0 forward, a1 strafe, a2 yaw, a3 pitch, a4 interact로 고정한다.
    /// forward/strafe는 이동 ZOH 명령이고 yaw/pitch는 해당 틱에 한 번 적용할 정규화 각도 변화량이다.
    /// </summary>
    [Serializable]
    public struct TeleopAction : IEquatable<TeleopAction>
    {
        public const int ACTION_DIM = 5;
        public const int FORWARD_INDEX = 0;
        public const int STRAFE_INDEX = 1;
        public const int YAW_INDEX = 2;
        public const int PITCH_INDEX = 3;
        public const int INTERACT_INDEX = 4;

        public float forward;
        public float strafe;
        public float yaw;
        public float pitch;
        public float interact;

        /// <summary>
        /// 정규화 행동을 생성한다. 연속 채널은 [-1, 1]로 제한하고 interact는 0 또는 1로 이진화한다.
        /// </summary>
        public TeleopAction(float forward, float strafe, float yaw, float pitch, float interact)
        {
            this.forward = ClampSigned(EnsureFinite(forward, nameof(forward)));
            this.strafe = ClampSigned(EnsureFinite(strafe, nameof(strafe)));
            this.yaw = ClampSigned(EnsureFinite(yaw, nameof(yaw)));
            this.pitch = ClampSigned(EnsureFinite(pitch, nameof(pitch)));
            this.interact = EnsureFinite(interact, nameof(interact)) >= 0.5f ? 1f : 0f;
        }

        /// <summary>
        /// 아무 동작도 하지 않는 행동을 반환한다.
        /// </summary>
        public static TeleopAction Zero => new TeleopAction(0f, 0f, 0f, 0f, 0f);

        /// <summary>
        /// 고정 채널 순서의 벡터에서 행동을 생성한다.
        /// </summary>
        /// <param name="values">정확히 5개 원소를 가진 행동 벡터.</param>
        /// <exception cref="ArgumentException">차원이 5가 아니거나 유한하지 않은 값이 있을 때 발생한다.</exception>
        public static TeleopAction FromOrderedVector(IReadOnlyList<float> values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            if (values.Count != ACTION_DIM)
            {
                throw new ArgumentException(
                    $"행동 벡터 차원은 {ACTION_DIM}이어야 합니다. 실제 값: {values.Count}",
                    nameof(values));
            }

            return new TeleopAction(
                values[FORWARD_INDEX],
                values[STRAFE_INDEX],
                values[YAW_INDEX],
                values[PITCH_INDEX],
                values[INTERACT_INDEX]);
        }

        /// <summary>
        /// X-VLA Action Registry와 같은 고정 순서의 새 배열을 반환한다.
        /// </summary>
        public float[] ToOrderedVector()
        {
            return new[]
            {
                forward,
                strafe,
                yaw,
                pitch,
                interact,
            };
        }

        /// <summary>
        /// 현재 필드가 데이터셋에 저장 가능한 범위와 이진 규약을 만족하는지 검사한다.
        /// public field 역직렬화는 생성자를 우회하므로 저장 직전에 이 검사를 수행해야 한다.
        /// </summary>
        public bool IsValid(out string error)
        {
            if (!IsFinite(forward) ||
                !IsFinite(strafe) ||
                !IsFinite(yaw) ||
                !IsFinite(pitch) ||
                !IsFinite(interact))
            {
                error = "행동 벡터에 NaN 또는 Infinity가 포함되어 있습니다.";
                return false;
            }

            if (!IsSignedNormalized(forward) ||
                !IsSignedNormalized(strafe) ||
                !IsSignedNormalized(yaw) ||
                !IsSignedNormalized(pitch))
            {
                error = "연속 행동 채널은 [-1, 1] 범위여야 합니다.";
                return false;
            }

            if (interact != 0f && interact != 1f)
            {
                error = "interact 행동은 0 또는 1이어야 합니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public bool Equals(TeleopAction other)
        {
            return forward.Equals(other.forward) &&
                   strafe.Equals(other.strafe) &&
                   yaw.Equals(other.yaw) &&
                   pitch.Equals(other.pitch) &&
                   interact.Equals(other.interact);
        }

        public override bool Equals(object obj)
        {
            return obj is TeleopAction other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hashCode = forward.GetHashCode();
                hashCode = (hashCode * 397) ^ strafe.GetHashCode();
                hashCode = (hashCode * 397) ^ yaw.GetHashCode();
                hashCode = (hashCode * 397) ^ pitch.GetHashCode();
                hashCode = (hashCode * 397) ^ interact.GetHashCode();
                return hashCode;
            }
        }

        public static bool operator ==(TeleopAction left, TeleopAction right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(TeleopAction left, TeleopAction right)
        {
            return !left.Equals(right);
        }

        private static float EnsureFinite(float value, string parameterName)
        {
            if (!IsFinite(value))
            {
                throw new ArgumentException("행동 값은 유한수여야 합니다.", parameterName);
            }

            return value;
        }

        private static float ClampSigned(float value)
        {
            if (value < -1f)
            {
                return -1f;
            }

            return value > 1f ? 1f : value;
        }

        private static bool IsSignedNormalized(float value)
        {
            return value >= -1f && value <= 1f;
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
