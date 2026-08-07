using AI.Teleop.Core;
using Gameplay;
using Scripts;
using Scripts.ServeMode;
using Scripts.VLA;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// FSM_TEST 씬에서만 실제 VLM을 대신하는 화면 중앙 oracle이다.
    /// 방향·좌표·경로는 모델에 전달하지 않고 VLM의 세 판정 문자열만 FSM에 넣는다.
    /// 최종 성능 수치가 아니라 VLA+FSM 분리 검증에만 사용한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FSMTestOracleVerifier : MonoBehaviour, IFSMTestVlmVerifier
    {
        private static readonly Regex ServeNumberPattern = new Regex(
            @"^serve customer (\d+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        [Header("중앙 판정")]
        [SerializeField, Range(0.01f, 0.5f)] private float _centerHalfWidth = 0.12f;
        [SerializeField, Range(0.01f, 0.5f)] private float _centerHalfHeight = 0.18f;
        [SerializeField, Min(0.1f)] private float _stableSeconds = 0.5f;
        [SerializeField, Min(1f)] private float _oracleTickHz = 10f;

        [Header("서빙 추적")]
        [SerializeField, Min(0f)] private float _confirmedHoldSeconds = 0.5f;
        [SerializeField, Min(0.1f)] private float _targetLostGraceSeconds = 0.75f;
        [SerializeField, Min(0.1f)] private float _serveReadyDistance = 2.6f;
        [SerializeField, Range(0.1f, 0.5f)] private float _trackingHalfWidth = 0.30f;
        [SerializeField, Range(0.1f, 0.5f)] private float _trackingHalfHeight = 0.45f;

        [Header("테스트 표시")]
        [SerializeField] private bool _showOverlay = true;

        private readonly List<ServingTray> _collectibleTrays = new List<ServingTray>();
        private VlaInferenceFSMInstructionBridge _bridge;
        private UnityEngine.Camera _observationCamera;
        private ServeModeSeatGuard _seatGuard;
        private AI_Movement _movement;
        private TrayStation _trayStation;

        private FirstPersonFSMTaskStateMachine.TaskKind _observedTask;
        private string _lastStage = string.Empty;
        private int _targetOrderNumber = -1;
        private Customer _centeredCustomer;
        private Customer _rejectedCustomer;
        private Customer _confirmedCustomer;
        private ServingTray _centeredTray;
        private ServingTray _confirmedTray;
        private double _candidateCenteredAt;
        private double _confirmedAt;
        private double _targetLostAt = -1d;
        private float _nextTickTime;

        public int ConfirmedDecisions { get; private set; }
        public int RejectedDecisions { get; private set; }
        public int UnclearDecisions => 0;
        public int RequestCount => ConfirmedDecisions + RejectedDecisions;
        public int FailureCount => 0;
        public int InputTokens => 0;
        public int OutputTokens => 0;
        public int TotalTokens => 0;
        public float AverageLatencyMs => 0f;
        public bool IsConfigured => true;
        public string ConfigurationError => string.Empty;
        public string ModelName => "oracle_confirmation";
        public string LastDecision { get; private set; } =
            FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;

        public void ReloadConfiguration()
        {
        }

        public void Configure(
            VlaInferenceFSMInstructionBridge bridge,
            UnityEngine.Camera observationCamera,
            ServeModeSeatGuard seatGuard,
            AI_Movement movement)
        {
            _bridge = bridge;
            _observationCamera = observationCamera;
            _seatGuard = seatGuard;
            _movement = movement;
            _trayStation = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            ResetTracking(resetMetrics: true);
        }

        public void ResetMetrics()
        {
            ConfirmedDecisions = 0;
            RejectedDecisions = 0;
            LastDecision = FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
        }

        private void Update()
        {
            if (_bridge == null || _observationCamera == null || _movement == null ||
                Time.unscaledTime < _nextTickTime)
            {
                return;
            }
            _nextTickTime = Time.unscaledTime + 1f / Mathf.Max(1f, _oracleTickHz);

            FirstPersonFSMTaskStateMachine.TaskKind task = _bridge.CurrentTask;
            string stage = _bridge.CurrentStage;
            int parsedTarget = task == FirstPersonFSMTaskStateMachine.TaskKind.Serve
                ? ParseTargetOrderNumber(_bridge.ModelInstruction)
                : -1;
            bool restarted = task != _observedTask ||
                parsedTarget != _targetOrderNumber ||
                ((stage == FirstPersonFSMTaskStateMachine.SERVE_ACQUIRE_TRAY ||
                  stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY) &&
                 _lastStage == FirstPersonFSMTaskStateMachine.DONE);
            if (restarted)
            {
                ResetTracking(resetMetrics: true);
                _observedTask = task;
                _targetOrderNumber = parsedTarget;
            }

            if (task == FirstPersonFSMTaskStateMachine.TaskKind.Serve)
            {
                TickServe(Time.unscaledTimeAsDouble);
            }
            else if (task == FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray)
            {
                TickCollect(Time.unscaledTimeAsDouble);
            }
            _lastStage = _bridge.CurrentStage;
        }

        private void TickServe(double now)
        {
            string stage = _bridge.CurrentStage;
            if (stage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER ||
                stage == FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER ||
                stage == FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET)
            {
                VerifyCenteredCustomer(now, stage);
                return;
            }

            if (stage == FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED)
            {
                if (now - _confirmedAt >= _confirmedHoldSeconds)
                {
                    _bridge.NotifyCustomerApproachStarted();
                }
                return;
            }

            if (stage != FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER)
            {
                return;
            }

            if (IsWithinServeReadyDistance())
            {
                _targetLostAt = -1d;
                _bridge.NotifyServeInteractionStarted();
                return;
            }
            if (IsConfirmedCustomerTracked())
            {
                _targetLostAt = -1d;
                return;
            }
            if (_targetLostAt < 0d)
            {
                _targetLostAt = now;
                return;
            }
            if (now - _targetLostAt >= _targetLostGraceSeconds)
            {
                _confirmedCustomer = null;
                _targetLostAt = -1d;
                ResetCandidateTracking();
                _bridge.NotifyCustomerLost();
            }
        }

        private void VerifyCenteredCustomer(double now, string stage)
        {
            Customer candidate = FindCenteredCustomer();
            if (candidate == null)
            {
                _centeredCustomer = null;
                _candidateCenteredAt = 0d;
                return;
            }
            if (candidate == _rejectedCustomer)
            {
                return;
            }
            if (_rejectedCustomer != null && candidate != _rejectedCustomer)
            {
                _rejectedCustomer = null;
            }
            if (candidate != _centeredCustomer)
            {
                _centeredCustomer = candidate;
                _candidateCenteredAt = now;
                if (stage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER)
                {
                    _bridge.NotifyCustomerCheckStarted();
                }
                return;
            }
            if (now - _candidateCenteredAt < _stableSeconds || candidate.CurrentOrder == null)
            {
                return;
            }

            if (candidate.CurrentOrder.Number == _targetOrderNumber)
            {
                _confirmedCustomer = candidate;
                _confirmedAt = now;
                _targetLostAt = -1d;
                ApplyDecision(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            }
            else
            {
                _rejectedCustomer = candidate;
                ApplyDecision(FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED);
            }
        }

        private void TickCollect(double now)
        {
            string stage = _bridge.CurrentStage;
            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_EMPTY_TRAY ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_EMPTY_TRAY)
            {
                VerifyCenteredEmptyTray(now, stage);
                return;
            }

            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY)
            {
                PickupableItem held = _movement.IsHoldingItem ? _movement.HeldItem : null;
                ServingTray heldTray = held != null ? held.GetComponent<ServingTray>() : null;
                if (heldTray != null && heldTray == _confirmedTray)
                {
                    _bridge.NotifyEmptyTrayPickedUp();
                    ResetCandidateTracking();
                }
                return;
            }

            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_STATION ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION)
            {
                VerifyTrayStation(now, stage);
            }
        }

        private void VerifyCenteredEmptyTray(double now, string stage)
        {
            ServingTray candidate = FindCenteredCollectibleTray();
            if (candidate == null)
            {
                _centeredTray = null;
                _candidateCenteredAt = 0d;
                return;
            }
            if (candidate != _centeredTray)
            {
                _centeredTray = candidate;
                _candidateCenteredAt = now;
                if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY)
                {
                    _bridge.NotifyEmptyTrayCheckStarted();
                }
                return;
            }
            if (now - _candidateCenteredAt < _stableSeconds)
            {
                return;
            }
            _confirmedTray = candidate;
            ApplyDecision(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
        }

        private void VerifyTrayStation(double now, string stage)
        {
            if (_trayStation == null)
            {
                _trayStation = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            }
            bool centered = _trayStation != null &&
                TryProjectVisiblePoint(
                    _trayStation.transform,
                    _trayStation.transform.position + Vector3.up,
                    out Vector3 viewport) &&
                IsInCenter(viewport);
            if (!centered)
            {
                _candidateCenteredAt = 0d;
                return;
            }
            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION)
            {
                _candidateCenteredAt = now;
                _bridge.NotifyTrayStationCheckStarted();
                return;
            }
            if (_candidateCenteredAt <= 0d)
            {
                _candidateCenteredAt = now;
                return;
            }
            if (now - _candidateCenteredAt >= _stableSeconds)
            {
                ApplyDecision(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            }
        }

        private void ApplyDecision(string result)
        {
            _bridge.ApplyVlmResult(result);
            LastDecision = result;
            if (result == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
            {
                ConfirmedDecisions++;
            }
            else if (result == FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED)
            {
                RejectedDecisions++;
            }
        }

        private Customer FindCenteredCustomer()
        {
            Customer best = null;
            float bestScore = float.PositiveInfinity;
            Customer[] customers = FindObjectsByType<Customer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            for (int index = 0; index < customers.Length; index++)
            {
                Customer customer = customers[index];
                CustomerStatusUI status = customer != null
                    ? customer.GetComponent<CustomerStatusUI>()
                    : null;
                if (customer == null || status == null ||
                    customer.State != CustomerState.WaitingForFood ||
                    customer.CurrentOrder == null ||
                    !status.TryGetVisibleBadgeWorldPosition(out Vector3 badgePosition) ||
                    !TryProjectVisiblePoint(customer.transform, badgePosition, out Vector3 viewport) ||
                    !IsInCenter(viewport))
                {
                    continue;
                }
                float dx = viewport.x - 0.5f;
                float dy = viewport.y - 0.5f;
                float score = dx * dx + dy * dy;
                if (score < bestScore)
                {
                    best = customer;
                    bestScore = score;
                }
            }
            return best;
        }

        private ServingTray FindCenteredCollectibleTray()
        {
            if (_seatGuard == null)
            {
                return null;
            }
            _seatGuard.FillCollectibleEmptyTrays(_collectibleTrays);
            ServingTray best = null;
            float bestScore = float.PositiveInfinity;
            for (int index = 0; index < _collectibleTrays.Count; index++)
            {
                ServingTray tray = _collectibleTrays[index];
                if (tray == null)
                {
                    continue;
                }
                Vector3 point = tray.transform.position;
                if (PickupableItem.TryGetCombinedBounds(tray.transform, out Bounds bounds))
                {
                    point = bounds.center;
                }
                if (!TryProjectVisiblePoint(tray.transform, point, out Vector3 viewport) ||
                    !IsInCenter(viewport))
                {
                    continue;
                }
                float dx = viewport.x - 0.5f;
                float dy = viewport.y - 0.5f;
                float score = dx * dx + dy * dy;
                if (score < bestScore)
                {
                    best = tray;
                    bestScore = score;
                }
            }
            return best;
        }

        private bool IsInCenter(Vector3 viewport)
        {
            return Mathf.Abs(viewport.x - 0.5f) <= _centerHalfWidth &&
                Mathf.Abs(viewport.y - 0.5f) <= _centerHalfHeight;
        }

        private bool IsWithinServeReadyDistance()
        {
            if (_confirmedCustomer == null)
            {
                return false;
            }
            Vector3 delta = _confirmedCustomer.transform.position - _movement.transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= _serveReadyDistance * _serveReadyDistance;
        }

        private bool IsConfirmedCustomerTracked()
        {
            if (_confirmedCustomer == null)
            {
                return false;
            }
            Vector3 point = _confirmedCustomer.transform.position + Vector3.up * 1.2f;
            return TryProjectVisiblePoint(
                    _confirmedCustomer.transform,
                    point,
                    out Vector3 viewport) &&
                Mathf.Abs(viewport.x - 0.5f) <= _trackingHalfWidth &&
                Mathf.Abs(viewport.y - 0.5f) <= _trackingHalfHeight;
        }

        private bool TryProjectVisiblePoint(
            Transform targetRoot,
            Vector3 worldPosition,
            out Vector3 viewport)
        {
            viewport = _observationCamera.WorldToViewportPoint(worldPosition);
            if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f ||
                viewport.y < 0f || viewport.y > 1f)
            {
                return false;
            }
            Vector3 origin = _observationCamera.transform.position;
            Vector3 ray = worldPosition - origin;
            if (Physics.Raycast(
                    origin,
                    ray.normalized,
                    out RaycastHit hit,
                    ray.magnitude,
                    ~0,
                    QueryTriggerInteraction.Ignore) &&
                hit.transform != targetRoot &&
                !hit.transform.IsChildOf(targetRoot) &&
                !targetRoot.IsChildOf(hit.transform))
            {
                return false;
            }
            return true;
        }

        private static int ParseTargetOrderNumber(string instruction)
        {
            Match match = ServeNumberPattern.Match(instruction ?? string.Empty);
            return match.Success && int.TryParse(match.Groups[1].Value, out int value)
                ? value
                : -1;
        }

        private void ResetTracking(bool resetMetrics)
        {
            _centeredCustomer = null;
            _rejectedCustomer = null;
            _confirmedCustomer = null;
            _centeredTray = null;
            _confirmedTray = null;
            _candidateCenteredAt = 0d;
            _confirmedAt = 0d;
            _targetLostAt = -1d;
            if (resetMetrics)
            {
                ResetMetrics();
            }
        }

        private void ResetCandidateTracking()
        {
            _centeredCustomer = null;
            _centeredTray = null;
            _candidateCenteredAt = 0d;
        }

        private void OnGUI()
        {
            if (!_showOverlay || _bridge == null)
            {
                return;
            }
            GUI.Box(new Rect(16f, 16f, 520f, 96f), string.Empty);
            GUI.Label(new Rect(28f, 22f, 500f, 24f),
                "FSM_TEST — ORACLE CONFIRMATION (실제 VLM 아님)");
            GUI.Label(new Rect(28f, 48f, 500f, 24f),
                $"TASK={_bridge.CurrentTask}  STAGE={_bridge.CurrentStage}");
            GUI.Label(new Rect(28f, 74f, 500f, 24f),
                $"VLM_RESULT={_bridge.VlmResult}  confirmed={ConfirmedDecisions} rejected={RejectedDecisions}");
        }
    }
}
