using AI.Teleop.Core;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using Scripts.VLA;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// FSM_TEST 전용 수거 근접정렬 보조기.
    /// VLA와 Qwen이 목표 단계 및 근접 이동을 끝낸 뒤, 빈 트레이 픽업과
    /// TrayStation 반납의 마지막 yaw/pitch 정렬 및 상호작용만 담당한다.
    /// </summary>
    [DefaultExecutionOrder(5200)]
    [DisallowMultipleComponent]
    public sealed class FSMTestCollectPrecisionAligner : MonoBehaviour
    {
        private enum AssistKind
        {
            None,
            EmptyTrayPickup,
            StationConfirmation,
            TrayStationReturn,
        }

        private static readonly FieldInfo PreviousInteractField =
            typeof(VlaInferenceClient).GetField(
                "_prevInteractFiring",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo StackColliderField =
            typeof(TrayStation).GetField(
                "_stackCollider",
                BindingFlags.Instance | BindingFlags.NonPublic);

        [Header("근접정렬 범위")]
        [SerializeField] private float _emptyTrayActivationDistance = 2.85f;
        [SerializeField] private float _stationConfirmationActivationDistance = 3.25f;
        [SerializeField] private float _stationActivationDistance = 1.9f;
        [SerializeField] private float _releaseMargin = 0.3f;

        [Header("정렬")]
        [SerializeField] private float _yawSpeedDegreesPerSecond = 360f;
        [SerializeField] private float _pitchSpeedDegreesPerSecond = 240f;
        [SerializeField] private int _requiredStableFrames = 3;
        [SerializeField] private float _retryIntervalSeconds = 0.2f;
        [SerializeField] private float _assistTimeoutSeconds = 8f;

        private readonly List<ServingTray> _collectibleBuffer =
            new List<ServingTray>();

        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private AI_Movement _movement;
        private ServeModeSeatGuard _seatGuard;
        private Camera _camera;
        private AICameraRig _cameraRig;
        private AIActor _actor;
        private AssistKind _kind;
        private ServingTray _targetTray;
        private PickupableItem _targetPickup;
        private Collider _stationCollider;
        private Vector3 _aimPoint;
        private bool _movementWasEnabled;
        private int _stableFrames;
        private float _startedAt;
        private float _nextInteractAt;
        private float _retryAfter;

        public bool IsAssisting => _kind != AssistKind.None;
        public int EmptyTrayActivationCount { get; private set; }
        public int EmptyTrayPickupSuccessCount { get; private set; }
        public int StationConfirmationActivationCount { get; private set; }
        public int StationActivationCount { get; private set; }
        public int StationReturnSuccessCount { get; private set; }
        public int TimeoutCount { get; private set; }

        public void Configure(
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            AI_Movement movement,
            ServeModeSeatGuard seatGuard,
            Camera observationCamera)
        {
            ReleaseAssist("reconfigure");
            _policy = policy;
            _bridge = bridge;
            _movement = movement;
            _seatGuard = seatGuard;
            _camera = observationCamera;
            _cameraRig = observationCamera != null
                ? observationCamera.GetComponent<AICameraRig>()
                : null;
            _actor = movement != null ? movement.GetComponent<AIActor>() : null;

            if (PreviousInteractField == null || StackColliderField == null)
            {
                Debug.LogError(
                    "[FSM_TEST][CollectAlign] 필요한 테스트 전용 reflection 필드를 찾지 못했습니다.",
                    this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (!TryResolveTarget(
                    out AssistKind desiredKind,
                    out ServingTray targetTray,
                    out PickupableItem targetPickup,
                    out Collider stationCollider,
                    out Vector3 aimPoint,
                    out float distance))
            {
                ReleaseAssist("stage_or_target_unavailable");
                return;
            }

            float activationDistance = desiredKind == AssistKind.EmptyTrayPickup
                ? _emptyTrayActivationDistance
                : desiredKind == AssistKind.StationConfirmation
                    ? _stationConfirmationActivationDistance
                    : _stationActivationDistance;
            if (_kind == AssistKind.None)
            {
                if (Time.time < _retryAfter || distance > activationDistance)
                {
                    return;
                }
                ActivateAssist(desiredKind, targetTray, targetPickup, stationCollider, aimPoint, distance);
            }
            else if (_kind != desiredKind ||
                     distance > activationDistance + _releaseMargin)
            {
                ReleaseAssist("stage_changed_or_out_of_range");
                return;
            }

            _targetTray = targetTray;
            _targetPickup = targetPickup;
            _stationCollider = stationCollider;
            _aimPoint = aimPoint;
            PreviousInteractField.SetValue(_policy, true);
            _movement.SetMoveInput(Vector2.zero);
            ApplyAlignment(aimPoint);

            if (Time.time - _startedAt >= _assistTimeoutSeconds)
            {
                TimeoutCount++;
                _retryAfter = Time.time + 1f;
                Debug.LogWarning(
                    $"[FSM_TEST][CollectAlign] 근접정렬 시간 초과: " +
                    $"kind={_kind}, distance={distance:F2}m",
                    this);
                ReleaseAssist("timeout");
            }
        }

        private void LateUpdate()
        {
            if (_kind == AssistKind.None || _movement == null ||
                Time.time < _nextInteractAt)
            {
                return;
            }

            bool targetStable;
            if (_kind == AssistKind.EmptyTrayPickup)
            {
                _movement.RefreshFirstPersonPickupCandidate();
                targetStable = _targetPickup != null &&
                    _movement.CurrentFirstPersonPickupCandidate == _targetPickup;
            }
            else
            {
                targetStable = IsAimingAtStationCollider();
            }

            if (!targetStable)
            {
                _stableFrames = 0;
                return;
            }

            _stableFrames++;
            if (_stableFrames < Mathf.Max(1, _requiredStableFrames))
            {
                return;
            }

            // CHECK_TRAY_STATION 단계에서는 화면 중앙 정렬만 제공한다.
            // Qwen이 TARGET_CONFIRMED를 내려 RETURN_TRAY로 전이하기 전에는
            // 좌표만으로 반납 상호작용을 선행하지 않는다.
            if (_kind == AssistKind.StationConfirmation)
            {
                return;
            }

            _nextInteractAt = Time.time + Mathf.Max(0.05f, _retryIntervalSeconds);
            if (_kind == AssistKind.EmptyTrayPickup)
            {
                ActionResult result = _policy.TryExecuteFsmInteractionRecoveryNow();
                if (result.Success && _movement.HeldItem == _targetPickup)
                {
                    EmptyTrayPickupSuccessCount++;
                    Debug.Log(
                        $"[FSM_TEST][CollectAlign] 빈 트레이 픽업 성공: " +
                        $"tray={_targetTray.name}, elapsed={Time.time - _startedAt:F2}s",
                        this);
                    _bridge.NotifyEmptyTrayPickedUp();
                    ReleaseAssist("empty_tray_pickup_success");
                }
                return;
            }

            if (_actor == null)
            {
                return;
            }
            ActionResult returnResult =
                _policy.TryExecuteFsmInteractionRecoveryNow();
            if (returnResult.Success)
            {
                StationReturnSuccessCount++;
                Debug.Log(
                    $"[FSM_TEST][CollectAlign] TrayStation 반납 성공: " +
                    $"elapsed={Time.time - _startedAt:F2}s",
                    this);
                ReleaseAssist("station_return_success");
            }
        }

        private bool TryResolveTarget(
            out AssistKind kind,
            out ServingTray targetTray,
            out PickupableItem targetPickup,
            out Collider stationCollider,
            out Vector3 aimPoint,
            out float distance)
        {
            kind = AssistKind.None;
            targetTray = null;
            targetPickup = null;
            stationCollider = null;
            aimPoint = Vector3.zero;
            distance = float.PositiveInfinity;

            if (_policy == null || !_policy.IsRunning || _bridge == null ||
                _movement == null || _seatGuard == null || _camera == null ||
                _cameraRig == null || _bridge.CurrentTask !=
                    FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray)
            {
                return false;
            }

            string stage = _bridge.CurrentStage;
            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY)
            {
                if (_movement.IsHoldingItem)
                {
                    return false;
                }
                _seatGuard.FillCollectibleEmptyTrays(_collectibleBuffer);
                float bestDistance = float.PositiveInfinity;
                for (int index = 0; index < _collectibleBuffer.Count; index++)
                {
                    ServingTray tray = _collectibleBuffer[index];
                    PickupableItem pickup = tray != null
                        ? tray.GetComponent<PickupableItem>()
                        : null;
                    if (pickup == null || !TryGetAimPoint(pickup, out Vector3 point))
                    {
                        continue;
                    }
                    float candidateDistance = HorizontalDistance(
                        _movement.transform.position,
                        point);
                    if (candidateDistance < bestDistance)
                    {
                        bestDistance = candidateDistance;
                        targetTray = tray;
                        targetPickup = pickup;
                        aimPoint = point;
                    }
                }
                if (targetTray == null)
                {
                    return false;
                }
                kind = AssistKind.EmptyTrayPickup;
                distance = bestDistance;
                return true;
            }

            bool checkingStation =
                stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_STATION ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION;
            bool returningTray =
                stage == FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY;
            if ((!checkingStation && !returningTray) || !_movement.IsHoldingItem ||
                _movement.HeldItem.GetComponent<ServingTray>() == null)
            {
                return false;
            }

            TrayStation station = FindFirstObjectByType<TrayStation>(
                FindObjectsInactive.Exclude);
            stationCollider = station != null
                ? StackColliderField.GetValue(station) as Collider
                : null;
            if (stationCollider == null || !stationCollider.enabled)
            {
                return false;
            }
            kind = checkingStation
                ? AssistKind.StationConfirmation
                : AssistKind.TrayStationReturn;
            targetTray = _movement.HeldItem.GetComponent<ServingTray>();
            aimPoint = stationCollider.bounds.center;
            distance = HorizontalDistance(_movement.transform.position, aimPoint);
            return true;
        }

        private void ActivateAssist(
            AssistKind kind,
            ServingTray targetTray,
            PickupableItem targetPickup,
            Collider stationCollider,
            Vector3 aimPoint,
            float distance)
        {
            _kind = kind;
            _targetTray = targetTray;
            _targetPickup = targetPickup;
            _stationCollider = stationCollider;
            _aimPoint = aimPoint;
            _movementWasEnabled = _movement.enabled;
            _movement.SetMoveInput(Vector2.zero);
            _movement.enabled = false;
            _cameraRig.ExternalPitchControl = true;
            _stableFrames = 0;
            _startedAt = Time.time;
            _nextInteractAt = Time.time;
            if (kind == AssistKind.EmptyTrayPickup)
            {
                EmptyTrayActivationCount++;
            }
            else if (kind == AssistKind.StationConfirmation)
            {
                StationConfirmationActivationCount++;
            }
            else
            {
                StationActivationCount++;
            }
            Debug.Log(
                $"[FSM_TEST][CollectAlign] 근접정렬 시작: " +
                $"kind={kind}, distance={distance:F2}m",
                this);
        }

        private void ReleaseAssist(string reason)
        {
            if (_kind == AssistKind.None)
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
            Debug.Log(
                $"[FSM_TEST][CollectAlign] 근접정렬 종료: kind={_kind}, reason={reason}",
                this);
            _kind = AssistKind.None;
            _targetTray = null;
            _targetPickup = null;
            _stationCollider = null;
            _stableFrames = 0;
        }

        private bool IsAimingAtStationCollider()
        {
            if (_camera == null || _stationCollider == null)
            {
                return false;
            }
            Ray ray = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(
                       ray,
                       out RaycastHit hit,
                       8f,
                       ~0,
                       QueryTriggerInteraction.Ignore) &&
                   hit.collider == _stationCollider;
        }

        private void ApplyAlignment(Vector3 aimPoint)
        {
            Vector3 direction = aimPoint - _camera.transform.position;
            Vector3 flat = direction;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0001f)
            {
                float targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                float yawError = Mathf.DeltaAngle(
                    _movement.transform.eulerAngles.y,
                    targetYaw);
                float maxYaw = Mathf.Max(1f, _yawSpeedDegreesPerSecond) * Time.deltaTime;
                _movement.RotateBy(Mathf.Clamp(yawError, -maxYaw, maxYaw));
            }
            float horizontal = new Vector2(direction.x, direction.z).magnitude;
            float targetPitch = Mathf.Atan2(
                direction.y,
                Mathf.Max(0.0001f, horizontal)) * Mathf.Rad2Deg;
            float pitchError = Mathf.DeltaAngle(_cameraRig.PitchDegrees, targetPitch);
            float maxPitch = Mathf.Max(1f, _pitchSpeedDegreesPerSecond) * Time.deltaTime;
            _cameraRig.ApplyPitchDelta(Mathf.Clamp(pitchError, -maxPitch, maxPitch));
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
            aimPoint = renderer != null ? renderer.bounds.center : target.transform.position;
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
