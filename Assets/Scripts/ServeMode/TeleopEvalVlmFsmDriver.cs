using AI.Teleop.Core;
using Scripts.VLA;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 주문번호·트레이 수거 판정에 필요한 실제 AICamera 화면을 Qwen VLM에 보내고,
    /// 고객 배지 인식·접근·서빙 행동은 VLA에 위임한다.
    /// 타깃 Transform·거리·가시성 같은 Unity 정답 정보는 모델 입력에 사용하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VlaInferenceFSMInstructionBridge))]
    [RequireComponent(typeof(QwenVlmFsmClient))]
    public sealed class TeleopEvalVlmFsmDriver : MonoBehaviour
    {
        private enum RuntimeTask
        {
            None = 0,
            Serve = 1,
            CollectAndReturnTray = 2,
        }

        private enum RuntimeStage
        {
            None = 0,
            LookAtOrderMonitor = 1,
            LookAtServingTray = 2,
            PickupServingTray = 3,
            SearchCustomer = 4,
            ApproachCustomer = 5,
            Serve = 6,
            SearchEmptyTray = 7,
            ApproachEmptyTray = 8,
            SearchTrayStation = 9,
            ReturnTray = 10,
            Done = 11,
        }

        private const string ORDER_MONITOR_INSTRUCTION = "look at order monitor";
        private const string SERVING_TRAY_INSTRUCTION = "acquire serving tray";
        private const string COLLECT_INSTRUCTION = "collect and return the tray";
        private const float ORDER_MONITOR_SETTLE_SECONDS = 0.4f;
        private const float PICKUP_STOP_DISTANCE_METERS = 2f;

        [Header("연결")]
        [SerializeField] private VlaInferenceFSMInstructionBridge _bridge;
        [SerializeField] private VlaInferenceClient _policy;
        [SerializeField] private QwenVlmFsmClient _vlm;
        [SerializeField] private UnityEngine.Camera _observationCamera;
        [SerializeField] private TeleopEvalHallNavMeshAssist _navMeshAssist;

        private RuntimeTask _task;
        private RuntimeStage _stage;
        private int _targetOrderNumber = -1;
        private int _vlmReadOrderNumber = -1;
        private bool _orderNumberVlmRequested;
        private bool _orderMonitorAligned;
        private bool _servingTrayAligned;
        private float _nextVlmRequestAt;
        private int _rolloutGeneration;
        private bool _emptyTrayCheckStarted;
        private bool _trayStationCheckStarted;

        public string CurrentInstruction => _bridge != null
            ? _bridge.ModelInstruction
            : string.Empty;
        public string LastVlmStatus => _vlm != null ? _vlm.LastStatus : string.Empty;
        public bool HasFatalVlmError =>
            _vlm != null && _vlm.HasFatalConfigurationError;
        public bool IsCollectionRunning => _task == RuntimeTask.CollectAndReturnTray &&
            _stage != RuntimeStage.None && _stage != RuntimeStage.Done;
        public bool CollectionDone => _task == RuntimeTask.CollectAndReturnTray &&
            _stage == RuntimeStage.Done;

        private void Awake()
        {
            _bridge = _bridge != null
                ? _bridge
                : GetComponent<VlaInferenceFSMInstructionBridge>();
            _policy = _policy != null
                ? _policy
                : GetComponent<VlaInferenceClient>();
            _vlm = _vlm != null
                ? _vlm
                : GetComponent<QwenVlmFsmClient>();
        }

        public void Configure(
            VlaInferenceFSMInstructionBridge bridge,
            VlaInferenceClient policy,
            QwenVlmFsmClient vlm,
            UnityEngine.Camera observationCamera,
            TeleopEvalHallNavMeshAssist navMeshAssist = null)
        {
            _bridge = bridge;
            _policy = policy;
            _vlm = vlm;
            _observationCamera = observationCamera;
            _navMeshAssist = navMeshAssist;
            _vlm?.Configure(observationCamera);
        }

        public bool TryBeginRollout(int targetOrderNumber, out string error)
        {
            if (!TryPrepareTask(out error))
            {
                return false;
            }
            if (targetOrderNumber <= 0)
            {
                error = $"타깃 주문 번호가 유효하지 않습니다: {targetOrderNumber}";
                return false;
            }

            _targetOrderNumber = -1;
            _vlmReadOrderNumber = -1;
            _orderNumberVlmRequested = false;
            _orderMonitorAligned = false;
            _servingTrayAligned = false;
            if (!_bridge.BeginServe(ORDER_MONITOR_INSTRUCTION))
            {
                error = "FSM 브리지가 기본 서빙 지시문을 거부했습니다.";
                return false;
            }

            _task = RuntimeTask.Serve;
            _stage = RuntimeStage.LookAtOrderMonitor;
            // 먼저 X-VLA가 모니터 방향으로 카메라를 정렬할 시간을 확보한 뒤 외부 VLM을 호출한다.
            _nextVlmRequestAt = Time.unscaledTime + ORDER_MONITOR_SETTLE_SECONDS;
            error = string.Empty;
            Debug.Log(
                $"[VlmFsm] 서빙 시작 — target={targetOrderNumber}, VLM={_vlm.ModelName}",
                this);
            return true;
        }

        /// <summary>화면에서 빈 트레이를 찾고 집은 뒤 반납 랙까지 찾는 수거 FSM을 시작한다.</summary>
        public bool TryBeginCollection(out string error)
        {
            if (!TryPrepareTask(out error))
            {
                return false;
            }
            if (!_bridge.BeginCollectAndReturnTray(COLLECT_INSTRUCTION))
            {
                error = "FSM 브리지가 트레이 수거 지시문을 거부했습니다.";
                return false;
            }

            _task = RuntimeTask.CollectAndReturnTray;
            _stage = RuntimeStage.SearchEmptyTray;
            _emptyTrayCheckStarted = false;
            _trayStationCheckStarted = false;
            error = string.Empty;
            Debug.Log($"[VlmFsm] 빈 트레이 수거 시작 — VLM={_vlm.ModelName}", this);
            return true;
        }

        private bool TryPrepareTask(out string error)
        {
            if (_bridge == null || _policy == null || _vlm == null)
            {
                error = "VLM FSM 드라이버의 Bridge/Policy/VLM 연결이 비어 있습니다.";
                return false;
            }
            if (_observationCamera == null)
            {
                error = "VLM 관측 카메라가 연결되지 않았습니다.";
                return false;
            }

            _vlm.Configure(_observationCamera);
            if (!_vlm.IsConfigured)
            {
                error = _vlm.ConfigurationError;
                return false;
            }

            _policy.ClearPickupMotionConstraint();
            _rolloutGeneration++;
            _vlm.ResetSession(true);
            _targetOrderNumber = -1;
            _orderMonitorAligned = false;
            _servingTrayAligned = false;
            _nextVlmRequestAt = Time.unscaledTime;
            _task = RuntimeTask.None;
            _stage = RuntimeStage.None;
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 인자는 로봇 손 센서에 해당하는 보유 상태뿐이다. 트레이/고객/스테이션 Transform은 받지 않는다.
        /// 수거에서는 <paramref name="heldTrayIsEmpty"/>가 true여야 빈 트레이 획득으로 인정한다.
        /// </summary>
        /// <summary>직전에 찍은 "요청 미발생" 사유 — 매 프레임 같은 줄이 도배되는 것을 막는 진단용 필드다.</summary>
        private string _lastBlockReason;

        /// <summary>요청이 안 나간 사유를 사유가 바뀔 때만 남긴다(Tick은 매 프레임 호출된다).</summary>
        private void LogBlock(string reason)
        {
            if (reason == _lastBlockReason)
            {
                return;
            }
            _lastBlockReason = reason;
            if (reason != null)
            {
                Debug.LogWarning($"[VlmFsm] 요청 미발생 — {reason}", this);
            }
        }

        public void Tick(bool holdingServingTray, bool heldTrayIsEmpty = false)
        {
            if (_task == RuntimeTask.None || _stage == RuntimeStage.None ||
                _stage == RuntimeStage.Done || _bridge == null || _vlm == null ||
                _policy == null)
            {
                // 진단(2026-08-07): 이 진입 차단이 조용해서 "요청이 안 나간 것"의 원인이 안 보였다.
                LogBlock($"Tick 진입 차단 — task={_task}, stage={_stage}, " +
                         $"bridge={_bridge != null}, vlm={_vlm != null}, " +
                         $"policy={_policy != null}, policyRunning={_policy != null && _policy.IsRunning}");
                return;
            }

            if (_task == RuntimeTask.Serve)
            {
                TickServe(holdingServingTray);
            }
            else
            {
                TickCollection(holdingServingTray, heldTrayIsEmpty);
            }
        }

        private void TickServe(bool holdingServingTray)
        {
            if (_stage == RuntimeStage.LookAtOrderMonitor)
            {
                if (!_orderMonitorAligned)
                {
                    _navMeshAssist?.AlignOrderMonitorForFsm();
                    _orderMonitorAligned = true;
                    _nextVlmRequestAt = Time.unscaledTime + ORDER_MONITOR_SETTLE_SECONDS;
                    Debug.Log(
                        $"[VlmFsm] LOOK_AT_ORDER_MONITOR 초기 정렬 완료 — VLM 요청까지 {ORDER_MONITOR_SETTLE_SECONDS:F1}초 대기",
                        this);
                    return;
                }

                if (!_orderNumberVlmRequested && CanRequestVlm())
                {
                    int vlmGeneration = _rolloutGeneration;
                    _orderNumberVlmRequested = true;
                    if (_vlm.TryRequestOrderNumberByVlm(result =>
                            ApplyVlmOrderNumber(vlmGeneration, result)))
                    {
                        ScheduleNextRequest();
                    }
                }
                return;
            }

            if (_stage == RuntimeStage.LookAtServingTray)
            {
                if (!_servingTrayAligned)
                {
                    _navMeshAssist?.AlignServingTrayForFsm();
                    if (_navMeshAssist != null &&
                        _navMeshAssist.TryGetServingTrayTargetPosition(out Vector3 trayPosition))
                    {
                        _policy.ConfigurePickupMotionConstraint(
                            trayPosition,
                            PICKUP_STOP_DISTANCE_METERS);
                        Debug.Log(
                            $"[VlmFsm] 픽업 이동 제약 활성화 — 정지 거리={PICKUP_STOP_DISTANCE_METERS:F1}m",
                            this);
                    }
                    _servingTrayAligned = true;
                    _nextVlmRequestAt = Time.unscaledTime + ORDER_MONITOR_SETTLE_SECONDS;
                    Debug.Log(
                        $"[VlmFsm] LOOK_AT_SERVING_TRAY 초기 정렬 완료 — 픽업 단계 전환까지 {ORDER_MONITOR_SETTLE_SECONDS:F1}초 대기",
                        this);
                    return;
                }

                if (Time.unscaledTime >= _nextVlmRequestAt)
                {
                    _bridge.NotifyServingTrayViewReady();
                    _stage = RuntimeStage.PickupServingTray;
                }
                return;
            }

            if (_stage == RuntimeStage.PickupServingTray)
            {
                if (!holdingServingTray)
                {
                    LogBlock("서빙 트레이 미보유 — holdingServingTray=false라 SearchCustomer로 전이 못 함");
                    return;
                }
                _bridge.NotifyServingTrayAcquired();
                _stage = RuntimeStage.SearchCustomer;
                _nextVlmRequestAt = Time.unscaledTime;
                Debug.Log(
                    "[VlmFsm] 고객 서빙 단계 진입 — 배지 인식·접근·interact를 VLA에 위임합니다.",
                    this);
            }

            // 최종 서빙 계약에서는 고객 배지 확인을 외부 VLM에 위임하지 않는다.
            // VLA는 동일한 1인칭 프레임을 직접 보고 `serve customer N TASK_STAGE=SEARCH_CUSTOMER`
            // 지시를 수행한다. 실제 성공·오배달은 TeleopEvalRunner가 게임 상호작용으로 판정한다.
            if (_stage == RuntimeStage.SearchCustomer ||
                _stage == RuntimeStage.ApproachCustomer ||
                _stage == RuntimeStage.Serve)
            {
                return;
            }

            if (!CanRequestVlm())
            {
                // 주기 대기(0.75초)는 정상이라 안 찍고, 비정상적으로 오래 기다리는 경우만 남긴다.
                float wait = _nextVlmRequestAt - Time.unscaledTime;
                if (_vlm.IsRequestInFlight)
                {
                    LogBlock("이전 요청이 아직 진행 중 — IsRequestInFlight가 안 풀림");
                }
                else if (wait > 3f)
                {
                    LogBlock($"요청 주기 대기가 비정상적으로 김 — {wait:F1}초 남음(주기 {_vlm.RequestIntervalSeconds:F2}초)");
                }
                return;
            }

            LogBlock(null);   // 요청이 나가는 순간 사유를 비워, 다음 차단이 다시 찍히게 한다
            int generation = _rolloutGeneration;
            VlmServePhase phase =
                (_stage == RuntimeStage.ApproachCustomer || _stage == RuntimeStage.Serve)
                    ? VlmServePhase.Approach
                    : VlmServePhase.Search;
            if (_vlm.TryRequestServeDecision(
                    _targetOrderNumber,
                    phase,
                    decision => ApplyServeDecision(generation, phase, decision)))
            {
                ScheduleNextRequest();
            }
        }

        private void ApplyVlmOrderNumber(int generation, VlmOrderNumberResult result)
        {
            _orderNumberVlmRequested = false;
            if (generation != _rolloutGeneration || _task != RuntimeTask.Serve ||
                _stage != RuntimeStage.LookAtOrderMonitor || result == null)
            {
                return;
            }

            if (!result.Success || result.Number < 1 || result.Number > 15)
            {
                Debug.LogWarning(
                    $"[VlmFsm] VLM_NUMBER_INVALID — 번호를 저장하지 않고 서빙을 중단합니다. " +
                    $"read={result.Number}, reason={result.Reason}", this);
                _stage = RuntimeStage.Done;
                return;
            }

            // VLM 판독값을 그대로 저장한다. Unity의 정답 번호로 교정하지 않는다.
            _vlmReadOrderNumber = result.Number;
            _targetOrderNumber = _vlmReadOrderNumber;
            _bridge.NotifyOrderNumberRead(_vlmReadOrderNumber);
            _stage = RuntimeStage.LookAtServingTray;
            _nextVlmRequestAt = Time.unscaledTime + 1f;
            Debug.Log(
                $"[VlmFsm] ExternalOrderMemory 저장 — vlmReadOrderNumber={_vlmReadOrderNumber}, " +
                $"confidence={result.Confidence:F2}", this);
        }

        private void TickCollection(bool holdingServingTray, bool heldTrayIsEmpty)
        {
            if (_stage == RuntimeStage.ApproachEmptyTray && holdingServingTray)
            {
                if (!heldTrayIsEmpty)
                {
                    Debug.LogWarning(
                        "[VlmFsm] VLM이 빈 트레이로 확정한 대상 대신 적재 트레이를 집어 수거 전이를 차단했습니다.",
                        this);
                    return;
                }
                _bridge.NotifyEmptyTrayPickedUp();
                _stage = RuntimeStage.SearchTrayStation;
                _trayStationCheckStarted = false;
                _nextVlmRequestAt = Time.unscaledTime;
            }
            else if (_stage == RuntimeStage.ReturnTray && !holdingServingTray)
            {
                _bridge.NotifyDone();
                _stage = RuntimeStage.Done;
                Debug.Log("[VlmFsm] 빈 트레이 반납 완료.", this);
                return;
            }

            if (!CanRequestVlm())
            {
                return;
            }

            bool lookingForTray = _stage == RuntimeStage.SearchEmptyTray ||
                _stage == RuntimeStage.ApproachEmptyTray;
            VlmCollectionTarget target = lookingForTray
                ? VlmCollectionTarget.EmptyServingTray
                : VlmCollectionTarget.TrayReturnStation;
            int generation = _rolloutGeneration;
            if (_vlm.TryRequestCollectionDecision(
                    target,
                    decision => ApplyCollectionDecision(generation, target, decision)))
            {
                ScheduleNextRequest();
            }
        }

        private bool CanRequestVlm()
        {
            return !_vlm.IsRequestInFlight && Time.unscaledTime >= _nextVlmRequestAt;
        }

        private void ScheduleNextRequest()
        {
            _nextVlmRequestAt = Time.unscaledTime + _vlm.RequestIntervalSeconds;
        }

        public void EndRollout()
        {
            _rolloutGeneration++;
            _vlm?.ResetSession();
            _task = RuntimeTask.None;
            _stage = RuntimeStage.None;
            _targetOrderNumber = -1;
            _vlmReadOrderNumber = -1;
            _orderNumberVlmRequested = false;
        }

        private void ApplyServeDecision(
            int generation,
            VlmServePhase requestedPhase,
            VlmFsmDecisionResult decision)
        {
            if (!CanApply(generation, RuntimeTask.Serve, decision))
            {
                return;
            }
            if (!decision.Success)
            {
                HandleDecisionFailure("서빙", decision);
                return;
            }

            try
            {
                bool confirmed = decision.Decision ==
                    FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED;
                if (_stage == RuntimeStage.SearchCustomer)
                {
                    _bridge.NotifyCustomerCheckStarted(
                        requestedPhase == VlmServePhase.Approach);
                    if (confirmed)
                    {
                        _bridge.ApplyVlmResult(
                            FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
                        _bridge.NotifyCustomerApproachStarted();
                        _stage = RuntimeStage.ApproachCustomer;
                    }
                    else if (decision.Decision ==
                             FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED)
                    {
                        _bridge.ApplyVlmResult(
                            FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED);
                    }
                    else
                    {
                        _bridge.ApplyVlmResult(
                            FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR);
                        _bridge.NotifyCustomerLost();
                    }
                }
                else if (_stage == RuntimeStage.ApproachCustomer ||
                         _stage == RuntimeStage.Serve)
                {
                    if (confirmed && decision.ReadyToInteract &&
                        decision.ProposedStage ==
                            FirstPersonFSMTaskStateMachine.SERVE_INTERACT)
                    {
                        if (_stage != RuntimeStage.Serve)
                        {
                            _bridge.NotifyServeInteractionStarted();
                        }
                        _stage = RuntimeStage.Serve;
                    }
                    else if (!confirmed)
                    {
                        _bridge.NotifyCustomerLost();
                        _stage = RuntimeStage.SearchCustomer;
                    }
                }

                LogDecision(decision);
            }
            catch (System.Exception exception)
            {
                LogApplyException(exception);
            }
        }

        private void ApplyCollectionDecision(
            int generation,
            VlmCollectionTarget target,
            VlmFsmDecisionResult decision)
        {
            if (!CanApply(generation, RuntimeTask.CollectAndReturnTray, decision))
            {
                return;
            }

            // 픽업 직전에 요청한 "빈 트레이" 응답이 네트워크 지연으로 픽업 뒤에 도착할 수 있다.
            // 그 응답을 SEARCH_TRAY_STATION 상태에 적용하면 FSM이 과거의 CHECK_EMPTY_TRAY로
            // 되돌아간다. 현재 단계가 여전히 요청 도메인을 기다릴 때만 응답을 반영한다.
            bool expectsEmptyTray = _stage == RuntimeStage.SearchEmptyTray ||
                _stage == RuntimeStage.ApproachEmptyTray;
            bool responseIsForEmptyTray = target == VlmCollectionTarget.EmptyServingTray;
            if (expectsEmptyTray != responseIsForEmptyTray)
            {
                Debug.Log(
                    $"[VlmFsm] 단계가 바뀌어 지연 VLM 응답을 폐기합니다: " +
                    $"target={target}, stage={_stage}",
                    this);
                return;
            }
            if (!decision.Success)
            {
                HandleDecisionFailure("트레이 수거", decision);
                return;
            }

            try
            {
                bool confirmed = decision.Decision ==
                    FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED;
                if (target == VlmCollectionTarget.EmptyServingTray)
                {
                    _bridge.NotifyEmptyTrayCheckStarted(_emptyTrayCheckStarted);
                    _emptyTrayCheckStarted = true;
                    _bridge.ApplyVlmResult(decision.Decision);
                    _stage = confirmed
                        ? RuntimeStage.ApproachEmptyTray
                        : RuntimeStage.SearchEmptyTray;
                    if (decision.Decision ==
                        FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED)
                    {
                        _emptyTrayCheckStarted = false;
                    }
                }
                else
                {
                    _bridge.NotifyTrayStationCheckStarted(_trayStationCheckStarted);
                    _trayStationCheckStarted = true;
                    _bridge.ApplyVlmResult(decision.Decision);
                    _stage = confirmed
                        ? RuntimeStage.ReturnTray
                        : RuntimeStage.SearchTrayStation;
                    if (decision.Decision ==
                        FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED)
                    {
                        _trayStationCheckStarted = false;
                    }
                }

                LogDecision(decision);
            }
            catch (System.Exception exception)
            {
                LogApplyException(exception);
            }
        }

        private bool CanApply(
            int generation,
            RuntimeTask expectedTask,
            VlmFsmDecisionResult decision)
        {
            bool ok = generation == _rolloutGeneration && _task == expectedTask &&
                _stage != RuntimeStage.None && _stage != RuntimeStage.Done &&
                decision != null;

            // 진단(2026-08-07): 판정이 도착해도 여기서 조용히 폐기되면 로그가 한 줄도 안 남아
            // "요청이 안 나간 것"과 구분되지 않았다. 폐기될 때만 사유를 남긴다(빈도가 낮아 도배 위험 없음).
            if (!ok)
            {
                Debug.LogWarning(
                    $"[VlmFsm] 판정 폐기 — 세대={generation}/{_rolloutGeneration}, " +
                    $"작업={_task}(기대={expectedTask}), 단계={_stage}, 판정null={decision == null}",
                    this);
            }
            return ok;
        }

        private void HandleDecisionFailure(string taskName, VlmFsmDecisionResult decision)
        {
            Debug.LogWarning($"[VlmFsm] {taskName} VLM 판정 실패: {decision.Error}", this);
            _nextVlmRequestAt = Time.unscaledTime +
                (_vlm != null ? _vlm.RequestIntervalSeconds : 1f);
        }

        private void LogDecision(VlmFsmDecisionResult decision)
        {
            Debug.Log(
                $"[VlmFsm] {_task}: {decision.Decision} → {_bridge.CurrentStage} " +
                $"(ready={decision.ReadyToInteract}, conf={decision.Confidence:F2}, " +
                $"reason={decision.Reason})",
                this);
        }

        private void LogApplyException(System.Exception exception)
        {
            Debug.LogError(
                "[VlmFsm] VLM 판정의 FSM 적용 실패: " + exception.Message,
                this);
        }
    }
}
