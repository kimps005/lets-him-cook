using AI.Teleop.Core;
using Gameplay;
using Scripts;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 사람 시연 중 1인칭 화면 중앙의 번호표를 녹화용 정답으로 자동 판정한다.
    /// 내부 주문 번호는 라벨 생성에만 사용하며 RGB·상태 벡터·VLA 추론 입력에는 전달하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FirstPersonPipelineAutoLabeler : MonoBehaviour
    {
        private const string ANNOTATION_SOURCE = "unity_oracle_center_verifier";

        [Header("화면 중앙 번호표 판정")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float _centerHalfWidth = 0.12f;
        [Range(0.01f, 0.5f)]
        [SerializeField] private float _centerHalfHeight = 0.18f;
        [Min(0.1f)]
        [SerializeField] private float _stableSeconds = 0.5f;

        [Header("확정 및 목표 소실")]
        [Min(0f)]
        [SerializeField] private float _confirmedHoldSeconds = 0.5f;
        [Min(0.1f)]
        [SerializeField] private float _targetLostGraceSeconds = 0.75f;
        [Min(0.1f)]
        [SerializeField] private float _serveReadyDistance = 2.6f;
        [Range(0.1f, 0.5f)]
        [SerializeField] private float _trackingHalfWidth = 0.30f;
        [Range(0.1f, 0.5f)]
        [SerializeField] private float _trackingHalfHeight = 0.45f;

        [Header("녹화 HUD")]
        [SerializeField] private bool _showStatusOverlay = true;

        private readonly FirstPersonPipelineStateMachine _stateMachine =
            new FirstPersonPipelineStateMachine();

        private CandidateEntry[] _candidates = System.Array.Empty<CandidateEntry>();
        private UnityEngine.Camera _observationCamera;
        private Customer _centeredCandidate;
        private Customer _rejectedCandidate;
        private Customer _confirmedCustomer;
        private int _targetOrderNumber = -1;
        private double _candidateCenteredAt;
        private double _confirmedAt;
        private double _targetLostAt = -1d;
        private bool _active;

        /// <summary>현재 프레임에 기록할 FSM 단계다.</summary>
        public string CurrentStage => _stateMachine.CurrentStage;

        /// <summary>실제 VLM 출력과 같은 세 값 중 현재 프레임의 판정값이다.</summary>
        public string VlmResult => _stateMachine.VlmResult;

        /// <summary>이 값이 모델 입력이 아닌 Unity 녹화 정답에서 생성됐음을 나타낸다.</summary>
        public string AnnotationSource => ANNOTATION_SOURCE;

        /// <summary>현재 번호표 후보가 중앙 판정 영역 안에 있는지 나타낸다.</summary>
        public bool HasCenteredCandidate => _centeredCandidate != null;

        /// <summary>서빙 에피소드의 후보 목록을 한 번 캐시하고 자동 라벨링을 시작한다.</summary>
        public bool BeginServe(
            int targetOrderNumber,
            UnityEngine.Camera observationCamera,
            out string error)
        {
            if (targetOrderNumber <= 0)
            {
                error = "자동 라벨러에는 1 이상의 목표 주문 번호가 필요합니다.";
                return false;
            }

            if (observationCamera == null)
            {
                error = "자동 라벨러의 1인칭 관측 카메라가 없습니다.";
                return false;
            }

            Customer[] customers = FindObjectsByType<Customer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            _candidates = new CandidateEntry[customers.Length];
            for (int index = 0; index < customers.Length; index++)
            {
                Customer customer = customers[index];
                _candidates[index] = new CandidateEntry
                {
                    customer = customer,
                    statusUi = customer != null
                        ? customer.GetComponent<CustomerStatusUI>()
                        : null,
                };
            }

            _targetOrderNumber = targetOrderNumber;
            _observationCamera = observationCamera;
            _centeredCandidate = null;
            _rejectedCandidate = null;
            _confirmedCustomer = null;
            _candidateCenteredAt = 0d;
            _confirmedAt = 0d;
            _targetLostAt = -1d;
            _stateMachine.BeginServe();
            _active = true;
            error = string.Empty;
            return true;
        }

        /// <summary>10Hz 녹화 시각에서 중앙 후보 안정화와 목표 소실을 갱신한다.</summary>
        public void Tick(double monotonicTimeSeconds)
        {
            if (!_active)
            {
                return;
            }

            if (_stateMachine.CurrentStage ==
                FirstPersonPipelineStateMachine.STAGE_TARGET_CONFIRMED)
            {
                if (monotonicTimeSeconds - _confirmedAt >= _confirmedHoldSeconds)
                {
                    _stateMachine.NotifyApproachStarted();
                }
                return;
            }

            if (_stateMachine.CurrentStage ==
                FirstPersonPipelineStateMachine.STAGE_APPROACH_CUSTOMER)
            {
                UpdateConfirmedTargetTracking(monotonicTimeSeconds);
                return;
            }

            if (_stateMachine.CurrentStage ==
                    FirstPersonPipelineStateMachine.STAGE_ACQUIRE_SERVING_TRAY ||
                _stateMachine.CurrentStage == FirstPersonPipelineStateMachine.STAGE_SERVE ||
                _stateMachine.CurrentStage == FirstPersonPipelineStateMachine.STAGE_DONE)
            {
                return;
            }

            UpdateCenteredNumberVerification(monotonicTimeSeconds);
        }

        /// <summary>실제 게임 상호작용 결과를 FSM의 획득·서빙 단계로 반영한다.</summary>
        public void ObserveInteraction(
            TeleopInteractionResult result,
            PickupableItem heldAfter)
        {
            if (!_active || !result.fired)
            {
                return;
            }

            if (result.kind == TeleopInteractionKind.Pickup &&
                result.success &&
                heldAfter != null &&
                heldAfter.GetComponent<ServingTray>() != null)
            {
                _stateMachine.NotifyTrayAcquired();
                ResetCandidateTracking();
                return;
            }

            if (result.kind != TeleopInteractionKind.Serve)
            {
                return;
            }

            _stateMachine.NotifyServeStarted();
            if (result.success && !result.requestsTermination)
            {
                _stateMachine.NotifyDone();
            }
        }

        /// <summary>현재 에피소드의 캐시와 런타임 참조를 해제한다.</summary>
        public void End()
        {
            _active = false;
            _observationCamera = null;
            _candidates = System.Array.Empty<CandidateEntry>();
            _centeredCandidate = null;
            _rejectedCandidate = null;
            _confirmedCustomer = null;
            _targetOrderNumber = -1;
        }

        private void UpdateCenteredNumberVerification(double now)
        {
            Customer candidate = FindCenteredCandidate();
            if (candidate == null)
            {
                bool wasChecking = _centeredCandidate != null;
                ResetCandidateTracking();
                if (wasChecking &&
                    _stateMachine.CurrentStage !=
                    FirstPersonPipelineStateMachine.STAGE_RECHECK_TARGET)
                {
                    _stateMachine.NotifySearchContinues();
                }
                return;
            }

            if (candidate == _rejectedCandidate)
            {
                _centeredCandidate = candidate;
                return;
            }

            if (_rejectedCandidate != null && candidate != _rejectedCandidate)
            {
                _rejectedCandidate = null;
            }

            if (candidate != _centeredCandidate)
            {
                _centeredCandidate = candidate;
                _candidateCenteredAt = now;
                _stateMachine.NotifyCheckStarted();
                return;
            }

            if (now - _candidateCenteredAt < _stableSeconds ||
                candidate.CurrentOrder == null)
            {
                return;
            }

            if (candidate.CurrentOrder.Number == _targetOrderNumber)
            {
                _confirmedCustomer = candidate;
                _confirmedAt = now;
                _targetLostAt = -1d;
                _stateMachine.NotifyTargetConfirmed();
                return;
            }

            _rejectedCandidate = candidate;
            _stateMachine.NotifyTargetRejected();
        }

        private void UpdateConfirmedTargetTracking(double now)
        {
            // 실제 서빙 가능 반경(ServingTray 2.5m)에 들어오기 직전 SERVE로 먼저 전환한다.
            // 가까운 손님의 몸/번호표가 화면을 가득 채워 추적점이 화면 밖으로 나가도
            // 정상 접근을 RECHECK_TARGET으로 오라벨링하지 않는다.
            if (IsWithinServeReadyDistance())
            {
                _targetLostAt = -1d;
                _stateMachine.NotifyServeStarted();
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

            if (now - _targetLostAt < _targetLostGraceSeconds)
            {
                return;
            }

            _confirmedCustomer = null;
            _targetLostAt = -1d;
            ResetCandidateTracking();
            _stateMachine.NotifyTargetLost();
        }

        private bool IsWithinServeReadyDistance()
        {
            if (_confirmedCustomer == null || _observationCamera == null)
            {
                return false;
            }

            Vector3 delta =
                _confirmedCustomer.transform.position -
                _observationCamera.transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= _serveReadyDistance * _serveReadyDistance;
        }

        private Customer FindCenteredCandidate()
        {
            Customer best = null;
            float bestScore = float.PositiveInfinity;
            for (int index = 0; index < _candidates.Length; index++)
            {
                CandidateEntry entry = _candidates[index];
                if (entry.customer == null || entry.statusUi == null ||
                    entry.customer.State != CustomerState.WaitingForFood ||
                    entry.customer.CurrentOrder == null ||
                    !entry.statusUi.TryGetVisibleBadgeWorldPosition(out Vector3 badgePosition) ||
                    !TryProjectVisiblePoint(entry.customer.transform, badgePosition, out Vector3 viewport))
                {
                    continue;
                }

                float dx = Mathf.Abs(viewport.x - 0.5f);
                float dy = Mathf.Abs(viewport.y - 0.5f);
                if (dx > _centerHalfWidth || dy > _centerHalfHeight)
                {
                    continue;
                }

                float score = dx * dx + dy * dy;
                if (score < bestScore)
                {
                    best = entry.customer;
                    bestScore = score;
                }
            }
            return best;
        }

        private bool IsConfirmedCustomerTracked()
        {
            if (_confirmedCustomer == null || _observationCamera == null)
            {
                return false;
            }

            Vector3 bodyPoint = _confirmedCustomer.transform.position + Vector3.up * 1.2f;
            if (!TryProjectVisiblePoint(
                    _confirmedCustomer.transform,
                    bodyPoint,
                    out Vector3 viewport))
            {
                return false;
            }

            return Mathf.Abs(viewport.x - 0.5f) <= _trackingHalfWidth &&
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

        private void ResetCandidateTracking()
        {
            _centeredCandidate = null;
            _candidateCenteredAt = 0d;
            if (_rejectedCandidate != null)
            {
                _rejectedCandidate = null;
            }
        }

        private void OnGUI()
        {
            if (!_active || !_showStatusOverlay)
            {
                return;
            }

            GUI.Box(new Rect(16f, 16f, 410f, 70f), string.Empty);
            GUI.Label(new Rect(28f, 24f, 390f, 24f),
                "PIPELINE_STAGE: " + CurrentStage);
            GUI.Label(new Rect(28f, 50f, 390f, 24f),
                "VLM_LABEL: " + VlmResult + " (자동 녹화 정답)");
        }

        private struct CandidateEntry
        {
            public Customer customer;
            public CustomerStatusUI statusUi;
        }
    }
}
