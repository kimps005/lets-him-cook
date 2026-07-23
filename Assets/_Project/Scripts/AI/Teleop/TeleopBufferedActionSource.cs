using AI.Teleop.Core;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 렌더 프레임 원시 입력 버퍼를 10Hz 경계에서 정규화된 행동 요청으로 변환한다.
    /// 이 컴포넌트는 틱을 생성하거나 행동을 적용하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopBufferedActionSource : MonoBehaviour, ITeleopActionSource
    {
        private const float DEFAULT_MOUSE_SENSITIVITY = 2f;

        [SerializeField] private TeleopHumanInputSource _inputSource;
        [SerializeField] private float _maxYawDeltaPerTick = 18f;
        [SerializeField] private float _maxPitchDeltaPerTick = 12f;

        /// <summary>yaw_action=±1에 대응하는 틱당 최대 yaw 각도.</summary>
        public float MaxYawDeltaPerTick => _maxYawDeltaPerTick;

        /// <summary>pitch_action=±1에 대응하는 틱당 최대 pitch 각도.</summary>
        public float MaxPitchDeltaPerTick => _maxPitchDeltaPerTick;

        /// <summary>ITeleopActionSource로 마지막에 소비한 원시 입력 구간.</summary>
        public TeleopRawInputSnapshot LastRawInput { get; private set; }

        /// <summary>LastRawInput이 현재 틱의 유효한 스냅샷인지 여부.</summary>
        public bool HasLastRawInput { get; private set; }

        /// <summary>런타임에 입력원과 적용기의 동일한 회전 스케일을 명시적으로 연결한다.</summary>
        public void Initialize(TeleopHumanInputSource inputSource, TeleopActionApplier applier)
        {
            _inputSource = inputSource;
            if (applier != null)
            {
                _maxYawDeltaPerTick = applier.MaxYawDeltaPerTick;
                _maxPitchDeltaPerTick = applier.MaxPitchDeltaPerTick;
            }
        }

        /// <summary>원시 입력 버퍼링을 시작한다.</summary>
        public bool TryBegin(out string error)
        {
            if (_inputSource == null)
            {
                error = "TeleopHumanInputSource 참조가 없습니다.";
                return false;
            }

            if (_maxYawDeltaPerTick <= 0f || _maxPitchDeltaPerTick <= 0f)
            {
                error = "yaw/pitch 틱당 최대 각도는 0보다 커야 합니다.";
                return false;
            }

            _inputSource.BeginSampling();
            HasLastRawInput = false;
            error = null;
            return true;
        }

        /// <summary>원시 입력 버퍼링을 종료한다.</summary>
        public void End()
        {
            if (_inputSource != null)
            {
                _inputSource.StopSampling();
            }
            HasLastRawInput = false;
        }

        /// <summary>
        /// 공통 사람·추론·리플레이 입력 경계에서 사람 행동 하나를 반환한다.
        /// tickIndex와 시각은 상위 고정 시계가 검증하며 여기서는 원시 구간 소비 경계로만 사용한다.
        /// </summary>
        public bool TryGetAction(
            long tickIndex,
            double tickTimestampSeconds,
            out TeleopAction action)
        {
            bool consumed = TryConsume(out action, out TeleopRawInputSnapshot rawInput);
            if (consumed)
            {
                LastRawInput = rawInput;
                HasLastRawInput = true;
            }
            else
            {
                HasLastRawInput = false;
            }

            return consumed;
        }

        /// <summary>
        /// 현재 10Hz 구간을 소비하여 행동 요청과 동일 구간의 원시 입력을 반환한다.
        /// 대각선 이동은 AI_Movement의 실제 입력 클램프와 동일하게 단위 원으로 제한한다.
        /// </summary>
        public bool TryConsume(out TeleopAction requestedAction, out TeleopRawInputSnapshot rawInput)
        {
            rawInput = default;
            if (_inputSource == null || !_inputSource.TryConsumeSnapshot(out rawInput))
            {
                requestedAction = TeleopAction.Zero;
                return false;
            }

            Vector2 move = new Vector2(
                (rawInput.dHeld ? 1f : 0f) - (rawInput.aHeld ? 1f : 0f),
                (rawInput.wHeld ? 1f : 0f) - (rawInput.sHeld ? 1f : 0f));
            move = Vector2.ClampMagnitude(move, 1f);

            float sensitivity = SanitizeSensitivity(rawInput.mouseSensitivity);
            rawInput.mouseSensitivity = sensitivity;

            float yawDegrees = rawInput.mouseDeltaX * sensitivity;
            float pitchSign = rawInput.invertY ? -1f : 1f;
            float pitchDegrees = rawInput.mouseDeltaY * sensitivity * pitchSign;
            float clampedYawDegrees = Mathf.Clamp(yawDegrees, -_maxYawDeltaPerTick, _maxYawDeltaPerTick);
            float clampedPitchDegrees = Mathf.Clamp(pitchDegrees, -_maxPitchDeltaPerTick, _maxPitchDeltaPerTick);

            rawInput.yawDegreesBeforeClamp = yawDegrees;
            rawInput.pitchDegreesBeforeClamp = pitchDegrees;
            rawInput.yawDegreesAfterClamp = clampedYawDegrees;
            rawInput.pitchDegreesAfterClamp = clampedPitchDegrees;
            rawInput.yawClamped = !Mathf.Approximately(yawDegrees, clampedYawDegrees);
            rawInput.pitchClamped = !Mathf.Approximately(pitchDegrees, clampedPitchDegrees);

            requestedAction = new TeleopAction(
                move.y,
                move.x,
                clampedYawDegrees / _maxYawDeltaPerTick,
                clampedPitchDegrees / _maxPitchDeltaPerTick,
                rawInput.fPressed ? 1f : 0f);
            return true;
        }

        private static float SanitizeSensitivity(float sensitivity)
        {
            if (float.IsNaN(sensitivity) || float.IsInfinity(sensitivity))
            {
                return DEFAULT_MOUSE_SENSITIVITY;
            }

            return Mathf.Max(0f, sensitivity);
        }
    }
}
