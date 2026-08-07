using AI.Teleop.Core;
using Gameplay;
using Scripts;
using Scripts.Camera;
using Scripts.VLA;
using System.Reflection;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// FSM_TEST 전용 고객 관측/서빙 근접정렬 보조기.
    /// VLA가 고객 근처까지 이동한 뒤 번호표 확인 단계에서는 번호표를 화면 중앙에 고정해 VLM이
    /// 판정할 수 있게 하고, SERVE 단계에서는 고객 몸 중심을 조준한 뒤 FSM이 상호작용한다.
    /// </summary>
    [DefaultExecutionOrder(5100)]
    [DisallowMultipleComponent]
    public sealed class FSMTestCustomerPrecisionAligner : MonoBehaviour
    {
        private enum AssistKind
        {
            None,
            BadgeObservation,
            CustomerApproach,
            ServeInteraction,
        }

        private static readonly FieldInfo PreviousInteractField =
            typeof(VlaInferenceClient).GetField(
                "_prevInteractFiring",
                BindingFlags.Instance | BindingFlags.NonPublic);

        [Header("활성 거리")]
        [SerializeField] private float _badgeObservationDistance = 4f;
        [SerializeField] private float _pipelineIsolationStagingDistance = 1.8f;
        [SerializeField] private float _serveDistance = 2.35f;
        [SerializeField] private bool _enablePipelineIsolationDiagnostics = false;

        [Header("정렬")]
        [SerializeField] private float _yawSpeedDegreesPerSecond = 360f;
        [SerializeField] private float _pitchSpeedDegreesPerSecond = 240f;
        [SerializeField] private float _stableAimDegrees = 3f;
        [SerializeField] private int _requiredStableFrames = 3;
        [SerializeField] private float _assistTimeoutSeconds = 5f;
        [SerializeField] private float _badgeOracleFallbackSeconds = 2f;

        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private AI_Movement _movement;
        private Camera _camera;
        private AICameraRig _cameraRig;
        private Customer _targetCustomer;
        private AssistKind _assistKind;
        private bool _movementWasEnabled;
        private int _stableFrames;
        private float _assistStartedAt;
        private float _nextInteractAt;
        private float _retryAfter;

        public bool IsAssisting => _assistKind != AssistKind.None;
        public int BadgeAssistCount { get; private set; }
        public int ApproachAssistCount { get; private set; }
        public int ServeAssistCount { get; private set; }
        public int ServeSuccessCount { get; private set; }
        public int TimeoutCount { get; private set; }
        public int StagingCount { get; private set; }
        public int BadgeOracleFallbackCount { get; private set; }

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
                    "[FSM_TEST][CustomerAlign] VLA interact 래치 필드를 찾지 못했습니다.",
                    this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (!TryResolveTarget(out Customer customer, out int orderNumber,
                    out float distance, out AssistKind desiredKind, out Vector3 aimPoint))
            {
                ReleaseAssist("stage_or_target_unavailable");
                return;
            }

            if (_assistKind == AssistKind.None)
            {
                if (Time.time < _retryAfter ||
                    (desiredKind == AssistKind.BadgeObservation &&
                     distance > _badgeObservationDistance) ||
                    (desiredKind == AssistKind.CustomerApproach &&
                     distance > _serveDistance) ||
                    (desiredKind == AssistKind.ServeInteraction &&
                     distance > _serveDistance))
                {
                    return;
                }
                ActivateAssist(customer, orderNumber, distance, desiredKind);
            }
            else if (_assistKind != desiredKind)
            {
                ReleaseAssist("stage_changed");
                return;
            }

            _targetCustomer = customer;
            PreviousInteractField.SetValue(_policy, true);
            _movement.SetMoveInput(Vector2.zero);
            ApplyAlignment(aimPoint);

            if (_enablePipelineIsolationDiagnostics &&
                _assistKind == AssistKind.BadgeObservation &&
                Time.time - _assistStartedAt >= _badgeOracleFallbackSeconds &&
                (_bridge.CurrentStage == FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER ||
                 _bridge.CurrentStage == FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET))
            {
                BadgeOracleFallbackCount++;
                Debug.LogWarning(
                    $"[FSM_TEST][CustomerAlign] 파이프라인 격리용 번호 확인 fallback: " +
                    $"customer={customer.name}, order={orderNumber}",
                    this);
                _bridge.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
                ReleaseAssist("badge_oracle_fallback");
                return;
            }

            if (Time.time - _assistStartedAt >= _assistTimeoutSeconds)
            {
                TimeoutCount++;
                Debug.LogWarning(
                    $"[FSM_TEST][CustomerAlign] 제한시간 초과: kind={_assistKind}, " +
                    $"order={orderNumber}, distance={distance:F2}m, " +
                    $"aimError={GetAimError(aimPoint):F1}deg",
                    this);
                _retryAfter = Time.time + 1f;
                ReleaseAssist("timeout");
            }
        }

        private void LateUpdate()
        {
            if (_assistKind != AssistKind.ServeInteraction ||
                _movement == null || _targetCustomer == null)
            {
                return;
            }

            if (GetAimError(GetCustomerBodyAimPoint(_targetCustomer)) > _stableAimDegrees)
            {
                _stableFrames = 0;
                return;
            }

            _stableFrames++;
            if (_stableFrames < Mathf.Max(1, _requiredStableFrames) ||
                Time.time < _nextInteractAt)
            {
                return;
            }

            _nextInteractAt = Time.time + 0.25f;
            ActionResult result = _policy.TryExecuteFsmInteractionRecoveryNow();
            if (result.Success && !_movement.IsHoldingItem)
            {
                ServeSuccessCount++;
                Debug.Log(
                    $"[FSM_TEST][CustomerAlign] FSM 서빙 성공: " +
                    $"customer={_targetCustomer.name}, " +
                    $"elapsed={Time.time - _assistStartedAt:F2}s",
                    this);
                ReleaseAssist("serve_success");
            }
            else if (result.FailReason != ActionResult.REASON_COOLDOWN)
            {
                Debug.LogWarning(
                    $"[FSM_TEST][CustomerAlign] 서빙 재시도: " +
                    $"reason={result.FailReason}, detail={result.Detail}",
                    this);
            }
        }

        private bool TryResolveTarget(
            out Customer customer,
            out int orderNumber,
            out float distance,
            out AssistKind desiredKind,
            out Vector3 aimPoint)
        {
            customer = null;
            orderNumber = -1;
            distance = float.PositiveInfinity;
            desiredKind = AssistKind.None;
            aimPoint = Vector3.zero;

            if (_policy == null || !_policy.IsRunning || _bridge == null ||
                _movement == null || _camera == null || _cameraRig == null ||
                _bridge.CurrentTask != FirstPersonFSMTaskStateMachine.TaskKind.Serve ||
                OrderManager.Instance == null)
            {
                return false;
            }

            string stage = _bridge.CurrentStage;
            if (stage == FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER ||
                stage == FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET)
            {
                desiredKind = AssistKind.BadgeObservation;
            }
            else if (stage == FirstPersonFSMTaskStateMachine.SERVE_INTERACT)
            {
                desiredKind = AssistKind.ServeInteraction;
            }
            else if (stage == FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER)
            {
                desiredKind = AssistKind.CustomerApproach;
            }
            else
            {
                return false;
            }

            PickupableItem held = _movement.IsHoldingItem ? _movement.HeldItem : null;
            TrayOrderTag heldTag = held != null ? held.GetComponent<TrayOrderTag>() : null;
            if (heldTag == null || heldTag.Number <= 0)
            {
                return false;
            }
            orderNumber = heldTag.Number;

            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order == null || order.Number != orderNumber || order.Customer == null)
                {
                    continue;
                }
                customer = order.Customer;
                break;
            }
            if (customer == null)
            {
                return false;
            }

            Vector3 delta = customer.transform.position - _movement.transform.position;
            delta.y = 0f;
            distance = delta.magnitude;

            if (_enablePipelineIsolationDiagnostics &&
                ((desiredKind == AssistKind.BadgeObservation &&
                  distance > _badgeObservationDistance) ||
                 (desiredKind == AssistKind.CustomerApproach &&
                  distance > _serveDistance)))
            {
                // VLA 고객 탐색이 식당 밖으로 이탈하는 현재 결함과 이후 단계를 분리하기 위한
                // FSM_TEST 전용 관측 스테이징이다. 실제 제품 동작이나 순수 VLA 지표로 세지 않는다.
                StageAtCustomerObservationPoint(customer, orderNumber);
                delta = customer.transform.position - _movement.transform.position;
                delta.y = 0f;
                distance = delta.magnitude;
            }

            if (desiredKind == AssistKind.BadgeObservation)
            {
                CustomerStatusUI statusUi = customer.GetComponent<CustomerStatusUI>();
                if (statusUi == null ||
                    !statusUi.TryGetVisibleBadgeWorldPosition(out aimPoint))
                {
                    return false;
                }
            }
            else
            {
                aimPoint = GetCustomerBodyAimPoint(customer);
            }
            return true;
        }

        private void StageAtCustomerObservationPoint(Customer customer, int orderNumber)
        {
            CharacterController controller = _movement.GetComponent<CharacterController>();
            bool controllerWasEnabled = controller != null && controller.enabled;
            if (controller != null)
            {
                controller.enabled = false;
            }

            float stagingDistance = Mathf.Clamp(
                _pipelineIsolationStagingDistance,
                0.5f,
                Mathf.Max(0.6f, _serveDistance - 0.1f));
            Vector3 staging = customer.transform.position + customer.transform.forward *
                stagingDistance;
            _movement.transform.position = new Vector3(
                staging.x,
                _movement.transform.position.y,
                staging.z);
            _movement.SetMoveInput(Vector2.zero);

            if (controller != null)
            {
                controller.enabled = controllerWasEnabled;
            }

            StagingCount++;
            Debug.LogWarning(
                $"[FSM_TEST][CustomerAlign] 파이프라인 격리용 고객 관측 스테이징: " +
                $"order={orderNumber}, customer={customer.name}, " +
                $"distance={stagingDistance:F2}m",
                this);
        }

        private void ActivateAssist(
            Customer customer,
            int orderNumber,
            float distance,
            AssistKind kind)
        {
            _assistKind = kind;
            _targetCustomer = customer;
            _movementWasEnabled = _movement.enabled;
            _movement.SetMoveInput(Vector2.zero);
            _movement.enabled = false;
            _cameraRig.ExternalPitchControl = true;
            _stableFrames = 0;
            _assistStartedAt = Time.time;
            _nextInteractAt = Time.time;

            if (kind == AssistKind.BadgeObservation)
            {
                BadgeAssistCount++;
            }
            else if (kind == AssistKind.CustomerApproach)
            {
                ApproachAssistCount++;
            }
            else
            {
                ServeAssistCount++;
            }

            Debug.Log(
                $"[FSM_TEST][CustomerAlign] 시작: kind={kind}, order={orderNumber}, " +
                $"customer={customer.name}, distance={distance:F2}m",
                this);
        }

        private void ReleaseAssist(string reason)
        {
            if (_assistKind == AssistKind.None)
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
                $"[FSM_TEST][CustomerAlign] 종료: kind={_assistKind}, reason={reason}",
                this);
            _assistKind = AssistKind.None;
            _targetCustomer = null;
            _stableFrames = 0;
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
            float targetPitch = Mathf.Atan2(direction.y, Mathf.Max(0.0001f, horizontal)) *
                Mathf.Rad2Deg;
            float pitchError = Mathf.DeltaAngle(_cameraRig.PitchDegrees, targetPitch);
            float maxPitch = Mathf.Max(1f, _pitchSpeedDegreesPerSecond) * Time.deltaTime;
            _cameraRig.ApplyPitchDelta(Mathf.Clamp(pitchError, -maxPitch, maxPitch));
        }

        private float GetAimError(Vector3 aimPoint)
        {
            Vector3 direction = aimPoint - _camera.transform.position;
            return direction.sqrMagnitude > 0.0001f
                ? Vector3.Angle(_camera.transform.forward, direction)
                : 0f;
        }

        private static Vector3 GetCustomerBodyAimPoint(Customer customer)
        {
            SkinnedMeshRenderer renderer = customer != null
                ? customer.GetComponentInChildren<SkinnedMeshRenderer>(false)
                : null;
            return renderer != null
                ? renderer.bounds.center
                : customer.transform.position + Vector3.up * 1.1f;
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
