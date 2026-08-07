using AI.Teleop.Core;
using Scripts;
using Scripts.Camera;
using Scripts.VLA;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// FSM_TEST 전용 서빙 트레이 근접정렬 보조기.
    /// VLA가 목표 트레이 근처까지 이동하면 이동 제어만 잠시 멈추고, Unity 좌표로 몸통 yaw와
    /// 카메라 pitch를 트레이 픽업 콜라이더에 정렬한다. 화면 중앙 픽업 후보가 목표 트레이로
    /// 연속 확인된 경우에만 FSM이 TryInteract를 실행한다.
    ///
    /// 공용 VLA/이동 스크립트는 수정하지 않으며 ACQUIRE_SERVING_TRAY 단계에서만 동작한다.
    /// </summary>
    [DefaultExecutionOrder(5000)]
    [DisallowMultipleComponent]
    public sealed class FSMTestServingTrayPrecisionAligner : MonoBehaviour
    {
        private static readonly Regex ServeOrderPattern = new Regex(
            @"^serve customer\s+(\d+)(?:\s|$)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant |
            RegexOptions.IgnoreCase);

        private static readonly FieldInfo PreviousInteractField =
            typeof(VlaInferenceClient).GetField(
                "_prevInteractFiring",
                BindingFlags.Instance | BindingFlags.NonPublic);

        [Header("근접정렬 범위")]
        [SerializeField] private float _activationDistance = 2.85f;
        [SerializeField] private float _releaseDistance = 3.15f;

        [Header("정렬 속도")]
        [SerializeField] private float _yawSpeedDegreesPerSecond = 360f;
        [SerializeField] private float _pitchSpeedDegreesPerSecond = 240f;
        [SerializeField] private int _requiredStableFrames = 3;

        [Header("상호작용")]
        [SerializeField] private float _retryIntervalSeconds = 0.2f;
        [SerializeField] private float _assistTimeoutSeconds = 8f;

        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private AI_Movement _movement;
        private Camera _camera;
        private AICameraRig _cameraRig;
        private ServingTray _targetTray;
        private PickupableItem _targetPickup;
        private Vector3 _aimPoint;
        private bool _assistActive;
        private bool _movementWasEnabled;
        private int _stableCandidateFrames;
        private float _assistStartedAt;
        private float _nextInteractAt;
        private bool _timeoutLogged;

        public bool IsAssisting => _assistActive;
        public int ActivationCount { get; private set; }
        public int PickupSuccessCount { get; private set; }
        public int PickupAttemptCount { get; private set; }
        public int TimeoutCount { get; private set; }
        public string LastResult { get; private set; } = string.Empty;

        public void Configure(
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            AI_Movement movement,
            Camera observationCamera)
        {
            ReleaseAssist("reconfigure");
            _policy = policy;
            _bridge = bridge;
            _movement = movement;
            _camera = observationCamera;
            _cameraRig = observationCamera != null
                ? observationCamera.GetComponent<AICameraRig>()
                : null;

            if (PreviousInteractField == null)
            {
                Debug.LogError(
                    "[FSM_TEST][PrecisionAlign] VLA interact 래치 필드를 찾지 못했습니다.",
                    this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (!TryGetEligibleTarget(out ServingTray targetTray, out int orderNumber))
            {
                ReleaseAssist("stage_or_target_unavailable");
                return;
            }

            if (_movement.IsHoldingItem)
            {
                ReleaseAssist("item_already_held");
                return;
            }

            PickupableItem targetPickup = targetTray.GetComponent<PickupableItem>();
            if (targetPickup == null || !TryGetAimPoint(targetPickup, out Vector3 aimPoint))
            {
                ReleaseAssist("pickup_collider_unavailable");
                return;
            }

            float distance = HorizontalDistance(_movement.transform.position, aimPoint);
            if (!_assistActive)
            {
                if (distance > _activationDistance)
                {
                    return;
                }
                ActivateAssist(targetTray, targetPickup, aimPoint, orderNumber, distance);
            }
            else if (distance > _releaseDistance)
            {
                ReleaseAssist("target_out_of_range");
                return;
            }

            _targetTray = targetTray;
            _targetPickup = targetPickup;
            _aimPoint = aimPoint;

            // 이 컴포넌트는 VLA보다 늦게 실행된다. 매 프레임 래치를 high로 유지하면
            // 근접정렬 중 VLA의 희소 interact 상승 에지는 발화하지 않고 FSM만 상호작용한다.
            PreviousInteractField.SetValue(_policy, true);
            _movement.SetMoveInput(Vector2.zero);
            ApplyAlignment(aimPoint);

            if (!_timeoutLogged && Time.time - _assistStartedAt >= _assistTimeoutSeconds)
            {
                _timeoutLogged = true;
                TimeoutCount++;
                LastResult = "align_timeout";
                Debug.LogWarning(
                    $"[FSM_TEST][PrecisionAlign] 정렬 제한시간 초과: " +
                    $"tray={targetTray.name}, distance={distance:F2}m, " +
                    $"yawError={GetYawError(aimPoint):F1}, " +
                    $"pitchError={GetPitchError(aimPoint):F1}",
                    this);
            }
        }

        private void LateUpdate()
        {
            if (!_assistActive || _movement == null || _targetPickup == null)
            {
                return;
            }

            _movement.RefreshFirstPersonPickupCandidate();
            PickupableItem candidate = _movement.CurrentFirstPersonPickupCandidate;
            if (candidate != _targetPickup)
            {
                _stableCandidateFrames = 0;
                return;
            }

            _stableCandidateFrames++;
            if (_stableCandidateFrames < Mathf.Max(1, _requiredStableFrames) ||
                Time.time < _nextInteractAt)
            {
                return;
            }

            _nextInteractAt = Time.time + Mathf.Max(0.05f, _retryIntervalSeconds);
            PickupAttemptCount++;
            ActionResult result = _policy.TryExecuteFsmInteractionRecoveryNow();
            bool pickedTarget = result.Success && _movement.HeldItem == _targetPickup;
            if (pickedTarget)
            {
                PickupSuccessCount++;
                LastResult = "pickup_success";
                Debug.Log(
                    $"[FSM_TEST][PrecisionAlign] 목표 트레이 픽업 성공: " +
                    $"tray={_targetTray.name}, attempts={PickupAttemptCount}, " +
                    $"elapsed={Time.time - _assistStartedAt:F2}s",
                    this);
                ReleaseAssist("pickup_success");
                return;
            }

            LastResult = string.IsNullOrEmpty(result.FailReason)
                ? "pickup_failed"
                : result.FailReason;
            if (result.FailReason != ActionResult.REASON_COOLDOWN)
            {
                Debug.LogWarning(
                    $"[FSM_TEST][PrecisionAlign] 픽업 재시도 예정: " +
                    $"reason={result.FailReason}, detail={result.Detail}",
                    this);
            }
        }

        private bool TryGetEligibleTarget(out ServingTray targetTray, out int orderNumber)
        {
            targetTray = null;
            orderNumber = -1;
            if (_policy == null || _bridge == null || _movement == null ||
                _camera == null || _cameraRig == null || !_policy.IsRunning ||
                _bridge.CurrentTask != FirstPersonFSMTaskStateMachine.TaskKind.Serve ||
                _bridge.CurrentStage != FirstPersonFSMTaskStateMachine.SERVE_ACQUIRE_TRAY)
            {
                return false;
            }

            Match match = ServeOrderPattern.Match(_bridge.ModelInstruction ?? string.Empty);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out orderNumber))
            {
                return false;
            }

            ServingMat[] mats = FindObjectsByType<ServingMat>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            for (int index = 0; index < mats.Length; index++)
            {
                ServingTray tray = mats[index] != null ? mats[index].CurrentTray : null;
                TrayOrderTag tag = tray != null ? tray.GetComponent<TrayOrderTag>() : null;
                if (tag != null && tag.Number == orderNumber)
                {
                    targetTray = tray;
                    return true;
                }
            }
            return false;
        }

        private void ActivateAssist(
            ServingTray targetTray,
            PickupableItem targetPickup,
            Vector3 aimPoint,
            int orderNumber,
            float distance)
        {
            _assistActive = true;
            _targetTray = targetTray;
            _targetPickup = targetPickup;
            _aimPoint = aimPoint;
            _movementWasEnabled = _movement.enabled;
            _movement.SetMoveInput(Vector2.zero);
            _movement.enabled = false;
            _cameraRig.ExternalPitchControl = true;
            _stableCandidateFrames = 0;
            _assistStartedAt = Time.time;
            _nextInteractAt = Time.time;
            _timeoutLogged = false;
            ActivationCount++;
            LastResult = "aligning";

            Debug.Log(
                $"[FSM_TEST][PrecisionAlign] 근접정렬 시작: order={orderNumber}, " +
                $"tray={targetTray.name}, distance={distance:F2}m",
                this);
        }

        private void ReleaseAssist(string reason)
        {
            if (!_assistActive)
            {
                return;
            }

            if (_movement != null)
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.enabled = _movementWasEnabled;
            }
            if (_policy != null && PreviousInteractField != null)
            {
                PreviousInteractField.SetValue(_policy, false);
            }

            _assistActive = false;
            _targetTray = null;
            _targetPickup = null;
            _stableCandidateFrames = 0;
            Debug.Log($"[FSM_TEST][PrecisionAlign] 근접정렬 종료: {reason}", this);
        }

        private void ApplyAlignment(Vector3 aimPoint)
        {
            float maxYawDelta = Mathf.Max(1f, _yawSpeedDegreesPerSecond) * Time.deltaTime;
            float yawDelta = Mathf.Clamp(GetYawError(aimPoint), -maxYawDelta, maxYawDelta);
            _movement.RotateBy(yawDelta);

            float maxPitchDelta = Mathf.Max(1f, _pitchSpeedDegreesPerSecond) * Time.deltaTime;
            float pitchDelta = Mathf.Clamp(GetPitchError(aimPoint), -maxPitchDelta, maxPitchDelta);
            _cameraRig.ApplyPitchDelta(pitchDelta);
        }

        private float GetYawError(Vector3 aimPoint)
        {
            Vector3 direction = aimPoint - _camera.transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
            {
                return 0f;
            }
            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(_movement.transform.eulerAngles.y, targetYaw);
        }

        private float GetPitchError(Vector3 aimPoint)
        {
            Vector3 direction = aimPoint - _camera.transform.position;
            float horizontal = new Vector2(direction.x, direction.z).magnitude;
            float targetPitch = Mathf.Atan2(direction.y, Mathf.Max(0.0001f, horizontal)) *
                Mathf.Rad2Deg;
            return Mathf.DeltaAngle(_cameraRig.PitchDegrees, targetPitch);
        }

        private static bool TryGetAimPoint(PickupableItem target, out Vector3 aimPoint)
        {
            Collider[] colliders = target.GetComponentsInChildren<Collider>(false);
            for (int index = 0; index < colliders.Length; index++)
            {
                Collider collider = colliders[index];
                if (collider == null || !collider.enabled || collider.isTrigger ||
                    collider.GetComponentInParent<PickupableItem>() != target)
                {
                    continue;
                }
                aimPoint = collider.bounds.center;
                return true;
            }

            Renderer renderer = target.GetComponentInChildren<Renderer>(false);
            if (renderer != null)
            {
                aimPoint = renderer.bounds.center;
                return true;
            }

            aimPoint = target.transform.position;
            return true;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void OnDisable()
        {
            ReleaseAssist("component_disabled");
        }

        private void OnDestroy()
        {
            ReleaseAssist("component_destroyed");
        }
    }
}
