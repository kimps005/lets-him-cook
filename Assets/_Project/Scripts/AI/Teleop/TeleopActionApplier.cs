using AI.Teleop.Core;
using System;
using Scripts;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 사람·AI 추론·리플레이가 공유하는 10Hz 행동 적용기.
    /// 호출자가 만든 틱 경계에서만 호출되며 이동 ZOH, 틱당 yaw/pitch, interact 발화를 한곳에서 확정한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopActionApplier : MonoBehaviour
    {
        public const float CONTROL_HZ = 10f;
        public const float NOMINAL_CONTROL_DT = 0.1f;

        [Header("명시적 TeleopWorkerRig 바인딩")]
        [SerializeField] private AI_Movement _movement;
        [SerializeField] private TeleopFirstPersonCameraRig _cameraRig;
        [SerializeField] private TeleopInteractionExecutor _interactionExecutor;

        [Header("본게임과 동일한 조준 픽업")]
        [SerializeField] private float _pickupRange = 3f;
        [SerializeField] private float _aimRayDistance = 8f;

        private TeleopPickupHighlighter _pickupHighlighter;

        [Header("승인된 틱당 각도 규약")]
        [SerializeField] private float _maxYawDeltaPerTick = 18f;
        [SerializeField] private float _maxPitchDeltaPerTick = 12f;

        /// <summary>공통 제어 주파수.</summary>
        public float ControlHz => CONTROL_HZ;

        /// <summary>공통 제어 틱의 명목 간격.</summary>
        public float NominalControlDt => NOMINAL_CONTROL_DT;

        /// <summary>yaw_action=±1에 대응하는 틱당 최대 yaw 각도.</summary>
        public float MaxYawDeltaPerTick => _maxYawDeltaPerTick;

        /// <summary>pitch_action=±1에 대응하는 틱당 최대 pitch 각도.</summary>
        public float MaxPitchDeltaPerTick => _maxPitchDeltaPerTick;

        /// <summary>카메라 최소 pitch.</summary>
        public float MinPitch => _cameraRig != null ? _cameraRig.MinPitch : -60f;

        /// <summary>카메라 최대 pitch.</summary>
        public float MaxPitch => _cameraRig != null ? _cameraRig.MaxPitch : 80f;

        /// <summary>현재 행동 적용을 허용하는 에피소드 상태인지 여부.</summary>
        public bool IsControlActive { get; private set; }

        /// <summary>요청 행동, 실제 적용 행동, 상호작용 결과를 같은 틱 단위로 발행한다.</summary>
        public event Action<TeleopAction, TeleopAction, TeleopInteractionResult> ActionApplied;

        /// <summary>런타임 역할 바인딩을 명시적으로 설정한다.</summary>
        public void Initialize(
            AI_Movement movement,
            TeleopFirstPersonCameraRig cameraRig,
            TeleopInteractionExecutor interactionExecutor)
        {
            _movement = movement;
            _cameraRig = cameraRig;
            _interactionExecutor = interactionExecutor;
            if (_movement != null && _cameraRig != null)
            {
                _movement.SetHeldItemAnchor(_cameraRig.EnsureHeldItemAnchor());
                _pickupHighlighter =
                    _movement.GetComponent<TeleopPickupHighlighter>();
                if (_pickupHighlighter == null)
                {
                    _pickupHighlighter = _movement.gameObject.AddComponent<
                        TeleopPickupHighlighter>();
                }
            }
        }

        /// <summary>의존성과 입력 소유권을 검증하고 새 제어 세션을 연다.</summary>
        public bool TryBeginControl(out string error)
        {
            if (_movement == null || _cameraRig == null || _interactionExecutor == null)
            {
                error = "TeleopActionApplier의 Movement/CameraRig/InteractionExecutor 참조가 없습니다.";
                return false;
            }

            if (!_movement.DebugControlSuppressed)
            {
                error = "AI_Movement 디버그 입력이 억제되지 않아 텔레옵 명령과 충돌할 수 있습니다.";
                return false;
            }

            if (!_interactionExecutor.TryValidate(out error))
            {
                return false;
            }

            _movement.SetMoveInput(Vector2.zero);
            _movement.EnableFirstPersonPickupTargeting(
                _cameraRig.GetComponent<UnityEngine.Camera>(),
                _pickupRange,
                _aimRayDistance);
            // UnityEngine.Object uses a special destroyed-object null check.
            // The null-conditional operator bypasses it and can invoke methods on
            // an already destroyed runtime component while Play Mode is ending.
            if (_pickupHighlighter != null)
            {
                _pickupHighlighter.Begin(_movement);
            }
            _interactionExecutor.ResetState();
            IsControlActive = true;
            error = null;
            return true;
        }

        /// <summary>
        /// 한 10Hz 틱의 행동을 적용하고 clamp 및 실제 interact 발화를 반영한 최종 행동을 반환한다.
        /// 데이터셋은 요청 행동이 아니라 appliedAction을 정답으로 저장해야 한다.
        /// </summary>
        public TeleopInteractionResult Apply(
            TeleopAction requestedAction,
            double controlTimestampSeconds,
            out TeleopAction appliedAction)
        {
            return ApplyInternal(
                requestedAction,
                controlTimestampSeconds,
                true,
                out appliedAction);
        }

        /// <summary>
        /// 사람 시연 입력은 이동·시점을 렌더 프레임마다 이미 반영한다.
        /// 이 경로는 10Hz 정답값을 확정하고 상호작용만 한 번 발화해 이중 회전을 막는다.
        /// </summary>
        public TeleopInteractionResult ApplyHumanSample(
            TeleopAction requestedAction,
            double controlTimestampSeconds,
            out TeleopAction appliedAction)
        {
            return ApplyInternal(
                requestedAction,
                controlTimestampSeconds,
                false,
                out appliedAction);
        }

        private TeleopInteractionResult ApplyInternal(
            TeleopAction requestedAction,
            double controlTimestampSeconds,
            bool applyMotionAndLook,
            out TeleopAction appliedAction)
        {
            if (!IsControlActive)
            {
                appliedAction = TeleopAction.Zero;
                return new TeleopInteractionResult
                {
                    requested = requestedAction.interact >= 0.5f,
                    failReason = "control_inactive"
                };
            }

            Vector2 movement = Vector2.ClampMagnitude(
                new Vector2(
                    SanitizeAction(requestedAction.strafe),
                    SanitizeAction(requestedAction.forward)),
                1f);
            float yaw = SanitizeAction(requestedAction.yaw);
            float pitch = SanitizeAction(requestedAction.pitch);

            if (applyMotionAndLook)
            {
                _movement.SetMoveInput(movement);
                _movement.RotateBy(yaw * _maxYawDeltaPerTick);
                _cameraRig.ApplyPitchDelta(pitch * _maxPitchDeltaPerTick);
            }

            TeleopInteractionResult interaction =
                _interactionExecutor.Execute(
                    SanitizeAction(requestedAction.interact) >= 0.5f,
                    controlTimestampSeconds);

            appliedAction = new TeleopAction(
                movement.y,
                movement.x,
                yaw,
                pitch,
                interaction.fired ? 1f : 0f);

            ActionApplied?.Invoke(requestedAction, appliedAction, interaction);
            return interaction;
        }

        /// <summary>현재 ZOH 이동을 0으로 만들고 제어 세션을 멱등 종료한다.</summary>
        public void EndControl()
        {
            if (_movement != null)
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.DisableFirstPersonPickupTargeting();
                _movement.RestoreHeldItemAnchor();
            }

            if (_pickupHighlighter != null)
            {
                _pickupHighlighter.End();
            }

            if (_interactionExecutor != null)
            {
                _interactionExecutor.ResetState();
            }

            IsControlActive = false;
        }

        private void OnDisable()
        {
            EndControl();
        }

        private static float SanitizeAction(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0f;
            }

            return Mathf.Clamp(value, -1f, 1f);
        }
    }
}
