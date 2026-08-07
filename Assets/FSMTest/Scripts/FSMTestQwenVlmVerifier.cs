using AI.Teleop.Core;
using Gameplay;
using Scripts;
using Scripts.VLA;
using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace FSMTest
{
    /// <summary>
    /// Qwen Cloud qwen3-vl-flash에 1인칭 카메라 프레임을 보내고, 검증된 세 판정값만
    /// FirstPersonFSMTaskStateMachine에 반영한다. API 키는 씬/저장소에 직렬화하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FSMTestQwenVlmVerifier : MonoBehaviour, IFSMTestVlmVerifier
    {
        public const string ApiKeyEnvironmentVariable = "DASHSCOPE_API_KEY";
        public const string BaseUrlEnvironmentVariable = "QWEN_VLM_BASE_URL";
        public const string ModelEnvironmentVariable = "QWEN_VLM_MODEL";
        public const string DefaultBaseUrl =
            "https://dashscope-intl.aliyuncs.com/compatible-mode/v1";
        public const string DefaultModel = "qwen3-vl-flash";
        private const int KnownUsageBeforeLedger = 69507;
        private const string FreeQuotaExhaustedCode = "AllocationQuota.FreeTierOnly";
        private const string FreeQuotaExhaustedMarkerFile =
            "qwen_free_quota_exhausted.flag";

        private static readonly Regex ServeNumberPattern = new Regex(
            @"^serve customer (\d+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private enum RequestKind
        {
            CustomerCheck,
            CustomerApproach,
            EmptyTrayCheck,
            TrayStationCheck,
        }

        [Header("Qwen Cloud")]
        [SerializeField] private string _defaultBaseUrl = DefaultBaseUrl;
        [SerializeField] private string _defaultModel = DefaultModel;
        [SerializeField, Min(2)] private int _timeoutSeconds = 20;
        [SerializeField, Min(0.25f)] private float _requestIntervalSeconds = 0.75f;

        [Header("VLA 공유 관측 / 화면 중앙 판정")]
        [Tooltip("VLM 박스 중심이 화면 중심에서 벗어나도 허용할 가로 반경(정규화 좌표).")]
        [SerializeField, Range(0.05f, 0.5f)]
        private float _centerHorizontalHalfExtent = 0.15f;
        [Tooltip("VLM 박스 중심이 화면 중심에서 벗어나도 허용할 세로 반경(정규화 좌표).")]
        [SerializeField, Range(0.05f, 0.5f)]
        private float _centerVerticalHalfExtent = 0.20f;
        [Tooltip("접근/반납 단계 진입 전에 필요한 연속 중앙 확인 횟수.")]
        [SerializeField, Min(1)] private int _requiredCenteredConfirmations = 1;

        [Header("FSM 전이")]
        [SerializeField, Min(0f)] private float _confirmedHoldSeconds = 0.35f;
        [SerializeField, Min(0.5f)] private float _maxServeTransitionDistance = 2.35f;
        [SerializeField] private bool _showOverlay = true;

        [Header("Qwen Evaluation Budget Guard")]
        [SerializeField, Min(1000)] private int _accountTokenLimit = 1000000;
        [Tooltip("콘솔 외부 사용량·집계 지연에 대비해 무료 한도에서 반드시 남겨둘 토큰.")]
        [SerializeField, Min(0)] private int _billingSafetyReserveTokens = 50000;
        [Tooltip("다음 요청의 최대 비용을 선예약한다. 잔여량이 이 값보다 작으면 요청하지 않는다.")]
        [SerializeField, Min(128)] private int _perRequestTokenReserve = 1500;

        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private UnityEngine.Camera _observationCamera;
        private AI_Movement _movement;
        private string _apiKey = string.Empty;
        private string _endpoint = string.Empty;
        private string _resolvedModel = DefaultModel;
        private bool _requestInFlight;
        private float _nextRequestAt;
        private double _confirmedAt = -1d;
        private int _targetOrderNumber = -1;
        private FirstPersonFSMTaskStateMachine.TaskKind _observedTask;
        private string _observedInstruction = string.Empty;
        private double _latencyTotalMs;
        private bool _budgetExhaustedLogged;
        private bool _providerFreeQuotaExhausted;
        private int _ledgerTokens;
        private int _lastSharedObservationId = -1;
        private int _consecutiveCenteredConfirmations;
        private RequestKind _lastCenteredDecisionKind;
        private bool _hasLastCenteredDecisionKind;

        public bool IsConfigured { get; private set; }
        public string ConfigurationError { get; private set; } = string.Empty;
        public string ModelName => _resolvedModel;
        public int ConfirmedDecisions { get; private set; }
        public int RejectedDecisions { get; private set; }
        public int UnclearDecisions { get; private set; }
        public int RequestCount { get; private set; }
        public int FailureCount { get; private set; }
        public int InputTokens { get; private set; }
        public int OutputTokens { get; private set; }
        public int TotalTokens { get; private set; }
        public int DistanceRejectedReadyCount { get; private set; }
        public int SkippedNoCenteredCandidateCount { get; private set; }
        public int CandidateApproachFallbackCount { get; private set; }
        public int InvalidOrOffCenterBoundingBoxCount { get; private set; }
        public int PendingCenteredConfirmationCount { get; private set; }
        public int SharedObservationFrameCount { get; private set; }
        public int PoseInvalidatedResponseCount { get; private set; }
        private int KnownUsageForResolvedModel => string.Equals(
            _resolvedModel,
            DefaultModel,
            StringComparison.OrdinalIgnoreCase)
                ? KnownUsageBeforeLedger
                : 0;
        public int TrackedAccountTokens => KnownUsageForResolvedModel + _ledgerTokens;
        public int SafeTokenCeiling => Mathf.Max(
            0,
            _accountTokenLimit - Mathf.Max(0, _billingSafetyReserveTokens));
        public int RemainingSafeTokens => _providerFreeQuotaExhausted
            ? 0
            : Mathf.Max(0, SafeTokenCeiling - TrackedAccountTokens);
        public bool BudgetExhausted =>
            _providerFreeQuotaExhausted ||
            TrackedAccountTokens + Mathf.Max(128, _perRequestTokenReserve) >
                SafeTokenCeiling;
        public bool ProviderFreeQuotaExhausted => _providerFreeQuotaExhausted;
        public bool IsRequestInFlight => _requestInFlight;
        public float AverageLatencyMs => RequestCount > 0
            ? (float)(_latencyTotalMs / RequestCount)
            : 0f;
        public string LastDecision { get; private set; } =
            FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
        public string LastReason { get; private set; } = string.Empty;
        public string LastError { get; private set; } = string.Empty;
        public long LastHttpStatus { get; private set; }

        public void Configure(
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            UnityEngine.Camera observationCamera,
            AI_Movement movement)
        {
            _policy = policy;
            _bridge = bridge;
            _observationCamera = observationCamera;
            _movement = movement;
            ReloadConfiguration();
            ResetTracking();
            ResetMetrics();
        }

        public void ReloadConfiguration()
        {
            _apiKey = (Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable) ??
                string.Empty).Trim();
            string baseUrl = (Environment.GetEnvironmentVariable(BaseUrlEnvironmentVariable) ??
                _defaultBaseUrl ?? string.Empty).Trim();
            _resolvedModel = (Environment.GetEnvironmentVariable(ModelEnvironmentVariable) ??
                _defaultModel ?? DefaultModel).Trim();

            IsConfigured = false;
            ConfigurationError = string.Empty;
            if (string.IsNullOrWhiteSpace(_apiKey))
            {
                ConfigurationError =
                    $"{ApiKeyEnvironmentVariable}가 없습니다. Tools > FSM TEST > Qwen3-VL 연결 설정에서 입력하세요.";
                return;
            }
            if (string.IsNullOrWhiteSpace(_resolvedModel))
            {
                ConfigurationError = "Qwen VLM 모델명이 비어 있습니다.";
                return;
            }

            _endpoint = NormalizeEndpoint(baseUrl);
            if (!Uri.TryCreate(_endpoint, UriKind.Absolute, out Uri uri) ||
                uri.Scheme != Uri.UriSchemeHttps)
            {
                ConfigurationError = "Qwen Base URL은 유효한 HTTPS 주소여야 합니다.";
                return;
            }
            IsConfigured = true;
            _ledgerTokens = ReadUsageLedgerTotal(_resolvedModel);
            _providerFreeQuotaExhausted = HasFreeQuotaExhaustedMarker();
        }

        public void ResetMetrics()
        {
            ConfirmedDecisions = 0;
            RejectedDecisions = 0;
            UnclearDecisions = 0;
            RequestCount = 0;
            FailureCount = 0;
            InputTokens = 0;
            OutputTokens = 0;
            TotalTokens = 0;
            DistanceRejectedReadyCount = 0;
            SkippedNoCenteredCandidateCount = 0;
            CandidateApproachFallbackCount = 0;
            InvalidOrOffCenterBoundingBoxCount = 0;
            PendingCenteredConfirmationCount = 0;
            SharedObservationFrameCount = 0;
            PoseInvalidatedResponseCount = 0;
            _lastSharedObservationId = -1;
            ResetCenteredConfirmationTracking();
            _budgetExhaustedLogged = false;
            _latencyTotalMs = 0d;
            LastDecision = FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            LastReason = string.Empty;
            LastError = string.Empty;
            LastHttpStatus = 0;
        }

        private void Update()
        {
            if (!IsConfigured || _policy == null || !_policy.IsRunning ||
                _bridge == null || _observationCamera == null || _movement == null)
            {
                return;
            }

            RefreshObservedTask();
            MaintainDeterministicTransitions();
            if (BudgetExhausted)
            {
                if (!_budgetExhaustedLogged)
                {
                    _budgetExhaustedLogged = true;
                    LastReason =
                        $"Qwen account budget guard stopped new requests: " +
                        $"trackedTokens={TrackedAccountTokens}, " +
                        $"safeCeiling={SafeTokenCeiling}, " +
                        $"freeLimit={_accountTokenLimit}.";
                    Debug.LogWarning("[FSM_TEST][QwenVLM] " + LastReason, this);
                }
                return;
            }
            if (_requestInFlight || Time.unscaledTime < _nextRequestAt)
            {
                return;
            }

            if (TryPrepareRequest(out RequestKind kind, out string prompt))
            {
                StartCoroutine(RequestDecision(kind, prompt));
            }
        }

        private void RefreshObservedTask()
        {
            string instruction = _bridge.ModelInstruction ?? string.Empty;
            if (_observedTask == _bridge.CurrentTask &&
                string.Equals(_observedInstruction, instruction, StringComparison.Ordinal))
            {
                return;
            }

            _observedTask = _bridge.CurrentTask;
            _observedInstruction = instruction;
            _targetOrderNumber = _observedTask ==
                    FirstPersonFSMTaskStateMachine.TaskKind.Serve
                ? ParseTargetOrderNumber(instruction)
                : -1;
            ResetTracking();
        }

        private void MaintainDeterministicTransitions()
        {
            string stage = _bridge.CurrentStage;
            if (_bridge.CurrentTask == FirstPersonFSMTaskStateMachine.TaskKind.Serve &&
                stage == FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED)
            {
                if (_confirmedAt < 0d)
                {
                    _confirmedAt = Time.unscaledTimeAsDouble;
                }
                if (Time.unscaledTimeAsDouble - _confirmedAt >= _confirmedHoldSeconds)
                {
                    _bridge.NotifyCustomerApproachStarted();
                }
                return;
            }

            if (_bridge.CurrentTask ==
                    FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray &&
                stage == FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY)
            {
                PickupableItem held = _movement.IsHoldingItem ? _movement.HeldItem : null;
                if (held != null && held.GetComponent<ServingTray>() != null)
                {
                    _bridge.NotifyEmptyTrayPickedUp();
                }
            }
        }

        private bool TryPrepareRequest(out RequestKind kind, out string prompt)
        {
            kind = default;
            prompt = string.Empty;
            string stage = _bridge.CurrentStage;

            if (_bridge.CurrentTask == FirstPersonFSMTaskStateMachine.TaskKind.Serve)
            {
                if (stage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER ||
                    stage == FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER ||
                    stage == FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET)
                {
                    kind = RequestKind.CustomerCheck;
                    prompt = BuildCustomerCheckPrompt(_targetOrderNumber);
                    return true;
                }
                if (stage == FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER)
                {
                    kind = RequestKind.CustomerApproach;
                    prompt = BuildCustomerApproachPrompt(_targetOrderNumber);
                    return true;
                }
                return false;
            }

            if (_bridge.CurrentTask !=
                FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray)
            {
                return false;
            }

            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_EMPTY_TRAY ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_EMPTY_TRAY)
            {
                kind = RequestKind.EmptyTrayCheck;
                prompt = BuildEmptyTrayPrompt();
                return true;
            }
            if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_STATION ||
                stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION)
            {
                kind = RequestKind.TrayStationCheck;
                prompt = BuildTrayStationPrompt();
                return true;
            }
            return false;
        }

        private IEnumerator RequestDecision(RequestKind kind, string prompt)
        {
            _requestInFlight = true;
            yield return new WaitForEndOfFrame();

            if (!_policy.TryGetLatestObservationFrame(
                    out byte[] jpeg,
                    out int observationId,
                    out _,
                    out string sharedInstruction) ||
                observationId == _lastSharedObservationId ||
                !string.Equals(
                    sharedInstruction,
                    _bridge.ModelInstruction,
                    StringComparison.Ordinal))
            {
                _requestInFlight = false;
                yield break;
            }

            // Qwen은 VLA 서버에 전송된 바로 그 JPG를 사용한다. 별도 렌더,
            // 월드 목표 조준, FOV 확대를 수행하지 않는다.
            _lastSharedObservationId = observationId;
            SharedObservationFrameCount++;
            Vector3 verificationPosition = _movement.transform.position;
            Quaternion verificationCameraRotation = _observationCamera.transform.rotation;
            _policy.SuspendForVlmVerification();

            string dataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(jpeg);
            var body = new QwenRequestBody
            {
                model = _resolvedModel,
                messages = new[]
                {
                    new QwenMessage
                    {
                        role = "user",
                        content = new[]
                        {
                            QwenContent.CreateImage(dataUrl),
                            QwenContent.CreateText(prompt),
                        },
                    },
                },
            };
            byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(body));
            double started = Time.realtimeSinceStartupAsDouble;
            string responseText = string.Empty;
            bool succeeded = false;

            using (var request = new UnityWebRequest(_endpoint, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(payload);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = Mathf.Max(2, _timeoutSeconds);
                request.SetRequestHeader("Authorization", "Bearer " + _apiKey);
                request.SetRequestHeader("Content-Type", "application/json");
                yield return request.SendWebRequest();

                LastHttpStatus = request.responseCode;
                responseText = request.downloadHandler != null
                    ? request.downloadHandler.text
                    : string.Empty;
                succeeded = request.result == UnityWebRequest.Result.Success;
                if (!succeeded)
                {
                    if (request.responseCode == 403 &&
                        IsFreeQuotaExhaustedResponse(responseText))
                    {
                        MarkProviderFreeQuotaExhausted(responseText);
                    }
                    RegisterFailure(
                        $"Qwen HTTP {request.responseCode}: {Truncate(responseText, 320)}");
                }
            }

            try
            {
            RequestCount++;
            _latencyTotalMs +=
                (Time.realtimeSinceStartupAsDouble - started) * 1000d;
            if (succeeded && _policy != null && _policy.IsRunning)
            {
                bool parsed = TryParseDecision(
                    responseText,
                    out QwenDecision decision,
                    out QwenUsage usage,
                    out string error);
                // 판정 JSON이 깨져도 API가 보고한 사용량은 이미 과금 대상이므로 반드시 장부에 남긴다.
                if (usage != null)
                {
                    int inputTokens = Mathf.Max(0, usage.prompt_tokens);
                    int outputTokens = Mathf.Max(0, usage.completion_tokens);
                    int totalTokens = Mathf.Max(0, usage.total_tokens);
                    if (totalTokens == 0)
                    {
                        totalTokens = inputTokens + outputTokens;
                    }
                    InputTokens += inputTokens;
                    OutputTokens += outputTokens;
                    TotalTokens += totalTokens;
                    AppendUsageLedger(
                        kind,
                        inputTokens,
                        outputTokens,
                        totalTokens);
                }

                if (parsed)
                {
                    if (!string.Equals(
                            sharedInstruction,
                            _bridge.ModelInstruction,
                            StringComparison.Ordinal))
                    {
                        LastReason =
                            "Ignored stale VLM response after FSM instruction changed.";
                    }
                    else if (!IsVerificationPoseValid(
                                 verificationPosition,
                                 verificationCameraRotation))
                    {
                        PoseInvalidatedResponseCount++;
                        LastReason =
                            "Ignored VLM response because the worker pose changed after capture.";
                    }
                    else
                    {
                        LastError = string.Empty;
                        ApplyDecision(kind, decision);
                    }
                }
                else
                {
                    RegisterFailure(error);
                }
            }
            }
            finally
            {
                _policy?.ResumeAfterVlmVerification();
                _nextRequestAt = Time.unscaledTime + _requestIntervalSeconds;
                _requestInFlight = false;
            }
        }


        private void ApplyDecision(RequestKind kind, QwenDecision decision)
        {
            string normalized = NormalizeDecision(decision.decision);
            if (string.IsNullOrEmpty(normalized))
            {
                RegisterFailure("Qwen이 허용되지 않은 판정값을 반환했습니다: " +
                    Truncate(decision.decision, 80));
                return;
            }

            LastReason = Truncate(decision.reason, 180);
            normalized = ApplyScreenCenterGate(kind, decision, normalized);
            LastDecision = normalized;
            CountDecision(normalized);

            if (kind == RequestKind.CustomerApproach)
            {
                if (_bridge.CurrentTask != FirstPersonFSMTaskStateMachine.TaskKind.Serve ||
                    _bridge.CurrentStage !=
                        FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER)
                {
                    return;
                }
                if (normalized == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
                {
                    if (decision.ready_to_interact)
                    {
                        if (TryGetTargetCustomerDistance(out float distance) &&
                            distance <= _maxServeTransitionDistance)
                        {
                            _bridge.NotifyServeInteractionStarted();
                        }
                        else
                        {
                            DistanceRejectedReadyCount++;
                            Debug.Log(
                                $"[FSM_TEST][QwenVLM] 원거리 ready_to_interact 차단: " +
                                $"order={_targetOrderNumber}, " +
                                $"distance={(float.IsPositiveInfinity(distance) ? -1f : distance):F2}m, " +
                                $"limit={_maxServeTransitionDistance:F2}m",
                                this);
                        }
                    }
                }
                else
                {
                    _confirmedAt = -1d;
                    _bridge.NotifyCustomerLost();
                }
                return;
            }

            if (!IsCompatibleCheckStage(kind))
            {
                return;
            }

            if (kind == RequestKind.CustomerCheck &&
                normalized == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
            {
                bool isRecheck = _bridge.CurrentStage ==
                    FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
                _bridge.ApplyCustomerConfirmedAndBeginApproach(isRecheck);
                _confirmedAt = -1d;
                return;
            }
            ApplyCheckResult(kind, normalized);
        }

        private string ApplyScreenCenterGate(
            RequestKind kind,
            QwenDecision decision,
            string normalized)
        {
            if (normalized != FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
            {
                ResetCenteredConfirmationTracking();
                return normalized;
            }

            if (!VlmTargetBoundingBox.IsCentered(
                    decision.bbox,
                    _centerHorizontalHalfExtent,
                    _centerVerticalHalfExtent,
                    out float centerX,
                    out float centerY))
            {
                InvalidOrOffCenterBoundingBoxCount++;
                ResetCenteredConfirmationTracking();
                LastReason =
                    "VLM target was confirmed but its bbox was missing, invalid, or " +
                    "outside the screen-center gate.";
                return FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            }

            // 접근 중에는 매 프레임 중앙 유지 여부만 확인한다. SEARCH/CHECK에서
            // 접근 또는 반납 단계로 넘어갈 때에만 연속 확인을 요구한다.
            if (kind == RequestKind.CustomerApproach)
            {
                ResetCenteredConfirmationTracking();
                return normalized;
            }

            if (!_hasLastCenteredDecisionKind ||
                kind != _lastCenteredDecisionKind)
            {
                _lastCenteredDecisionKind = kind;
                _hasLastCenteredDecisionKind = true;
                _consecutiveCenteredConfirmations = 0;
            }

            _consecutiveCenteredConfirmations++;
            int required = Mathf.Max(1, _requiredCenteredConfirmations);
            if (_consecutiveCenteredConfirmations < required)
            {
                PendingCenteredConfirmationCount++;
                LastReason =
                    $"Centered VLM bbox ({centerX:F2},{centerY:F2}) confirmation " +
                    $"{_consecutiveCenteredConfirmations}/{required}; keep searching.";
                return FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            }

            ResetCenteredConfirmationTracking();
            return normalized;
        }

        private void ResetCenteredConfirmationTracking()
        {
            _consecutiveCenteredConfirmations = 0;
            _hasLastCenteredDecisionKind = false;
        }

        private bool TryGetTargetCustomerDistance(out float distance)
        {
            distance = float.PositiveInfinity;
            if (_movement == null || OrderManager.Instance == null ||
                _targetOrderNumber <= 0)
            {
                return false;
            }

            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order == null || order.Number != _targetOrderNumber ||
                    order.Customer == null)
                {
                    continue;
                }

                Vector3 delta = order.Customer.transform.position -
                    _movement.transform.position;
                delta.y = 0f;
                distance = delta.magnitude;
                return true;
            }
            return false;
        }

        private bool IsVerificationPoseValid(
            Vector3 capturePosition,
            Quaternion captureCameraRotation)
        {
            if (_movement == null || _observationCamera == null)
            {
                return false;
            }

            float movedMeters = Vector3.Distance(
                capturePosition,
                _movement.transform.position);
            float rotatedDegrees = Quaternion.Angle(
                captureCameraRotation,
                _observationCamera.transform.rotation);
            return movedMeters <= 0.10f && rotatedDegrees <= 3f;
        }

        private bool IsCompatibleCheckStage(RequestKind kind)
        {
            string stage = _bridge.CurrentStage;
            switch (kind)
            {
                case RequestKind.CustomerCheck:
                    return _bridge.CurrentTask ==
                            FirstPersonFSMTaskStateMachine.TaskKind.Serve &&
                        (stage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER ||
                         stage == FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER ||
                         stage == FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET);
                case RequestKind.EmptyTrayCheck:
                    return _bridge.CurrentTask ==
                            FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray &&
                        (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY ||
                         stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_EMPTY_TRAY ||
                         stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_EMPTY_TRAY);
                case RequestKind.TrayStationCheck:
                    return _bridge.CurrentTask ==
                            FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray &&
                        (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION ||
                         stage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_STATION ||
                         stage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION);
                default:
                    return false;
            }
        }

        private void ApplyCheckResult(RequestKind kind, string result)
        {
            string stage = _bridge.CurrentStage;
            switch (kind)
            {
                case RequestKind.CustomerCheck:
                    if (stage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER)
                    {
                        _bridge.ApplyCustomerCheckResult(result);
                    }
                    else
                    {
                        _bridge.ApplyVlmResult(result);
                    }
                    break;
                case RequestKind.EmptyTrayCheck:
                    if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY)
                    {
                        _bridge.ApplyEmptyTrayCheckResult(result);
                    }
                    else
                    {
                        _bridge.ApplyVlmResult(result);
                    }
                    break;
                case RequestKind.TrayStationCheck:
                    if (stage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION)
                    {
                        _bridge.ApplyTrayStationCheckResult(result);
                    }
                    else
                    {
                        _bridge.ApplyVlmResult(result);
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }


        private static bool TryParseDecision(
            string responseJson,
            out QwenDecision decision,
            out QwenUsage usage,
            out string error)
        {
            decision = null;
            usage = null;
            error = string.Empty;
            QwenResponse response;
            try
            {
                response = JsonUtility.FromJson<QwenResponse>(responseJson);
            }
            catch (Exception exception)
            {
                error = "Qwen 응답 JSON 파싱 실패: " + exception.Message;
                return false;
            }
            if (response == null || response.choices == null ||
                response.choices.Length == 0 || response.choices[0].message == null ||
                string.IsNullOrWhiteSpace(response.choices[0].message.content))
            {
                error = "Qwen 응답에 choices[0].message.content가 없습니다.";
                return false;
            }
            usage = response.usage;

            string content = StripCodeFence(response.choices[0].message.content.Trim());
            try
            {
                decision = JsonUtility.FromJson<QwenDecision>(content);
            }
            catch (Exception exception)
            {
                error = "Qwen 판정 JSON 파싱 실패: " + exception.Message;
                return false;
            }
            if (decision == null || string.IsNullOrWhiteSpace(decision.decision))
            {
                error = "Qwen 판정 JSON에 decision이 없습니다: " + Truncate(content, 220);
                return false;
            }
            return true;
        }

        private void RegisterFailure(string message)
        {
            FailureCount++;
            LastError = Truncate(message, 360);
            Debug.LogWarning("[FSM_TEST][Qwen VLM] " + LastError, this);
        }

        private static bool IsFreeQuotaExhaustedResponse(string responseText)
        {
            return !string.IsNullOrEmpty(responseText) &&
                (responseText.IndexOf(
                    FreeQuotaExhaustedCode,
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                 responseText.IndexOf(
                    "free quota has been exhausted",
                    StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void MarkProviderFreeQuotaExhausted(string responseText)
        {
            _providerFreeQuotaExhausted = true;
            LastReason =
                "Qwen provider reported that the free-only quota is exhausted; " +
                "all further requests are disabled.";
            try
            {
                string path = ResolveFreeQuotaExhaustedMarkerPath();
                if (string.IsNullOrEmpty(path))
                {
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(
                    path,
                    DateTime.Now.ToString("O") + Environment.NewLine +
                    Truncate(responseText, 600),
                    Encoding.UTF8);
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[FSM_TEST][QwenVLM] Failed to persist free-quota stop marker: " +
                    exception.Message,
                    this);
            }
        }

        private bool HasFreeQuotaExhaustedMarker()
        {
            string path = ResolveFreeQuotaExhaustedMarkerPath();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                return true;
            }

            return string.Equals(
                       _resolvedModel,
                       DefaultModel,
                       StringComparison.OrdinalIgnoreCase) &&
                   File.Exists(ResolveLegacyFreeQuotaExhaustedMarkerPath());
        }

        private string ResolveFreeQuotaExhaustedMarkerPath()
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
            return string.IsNullOrEmpty(projectRoot)
                ? string.Empty
                : Path.Combine(
                    projectRoot,
                    "Logs",
                    "FSMTest",
                    "qwen_free_quota_exhausted_" +
                    SanitizeFileSegment(_resolvedModel) + ".flag");
        }

        private static string ResolveLegacyFreeQuotaExhaustedMarkerPath()
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
            return string.IsNullOrEmpty(projectRoot)
                ? string.Empty
                : Path.Combine(
                    projectRoot,
                    "Logs",
                    "FSMTest",
                    FreeQuotaExhaustedMarkerFile);
        }

        private static string SanitizeFileSegment(string value)
        {
            string sanitized = Regex.Replace(
                value ?? string.Empty,
                "[^A-Za-z0-9._-]+",
                "_");
            return string.IsNullOrWhiteSpace(sanitized) ? "unknown" : sanitized;
        }

        private void CountDecision(string decision)
        {
            if (decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
            {
                ConfirmedDecisions++;
            }
            else if (decision == FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED)
            {
                RejectedDecisions++;
            }
            else
            {
                UnclearDecisions++;
            }
        }

        private void ResetTracking()
        {
            _confirmedAt = -1d;
            _nextRequestAt = Time.unscaledTime + _requestIntervalSeconds;
        }

        private static string BuildCustomerCheckPrompt(int targetNumber)
        {
            return
                "This is the unmodified first-person frame sent to the VLA. Serve customer number " +
                targetNumber + ". Judge the customer/order badge in the central half only. " +
                "TARGET_CONFIRMED only if a customer/table order-number badge " + targetNumber +
                " is clearly readable and centered. TARGET_NOT_CONFIRMED only if a different " +
                "number badge is clearly readable and centered. Use TARGET_UNCLEAR when no badge " +
                "is readable, no customer is centered, or evidence is ambiguous. " +
                "For TARGET_CONFIRMED include the target bbox as normalized [x1,y1,x2,y2] in " +
                "0..1 image coordinates; otherwise use [0,0,0,0]. " +
                "Return JSON only: {\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|" +
                "TARGET_UNCLEAR\",\"bbox\":[0.0,0.0,0.0,0.0]," +
                "\"ready_to_interact\":false,\"reason\":\"short evidence\"}.";
        }

        private static string BuildCustomerApproachPrompt(int targetNumber)
        {
            return
                "Inspect this unmodified first-person VLA frame while approaching customer number " +
                targetNumber + ". TARGET_CONFIRMED only if the same numbered customer/table remains " +
                "the primary centered target. Set ready_to_interact true only when that customer's " +
                "serving area is visibly close and reachable now. If a different number is clearly " +
                "centered use TARGET_NOT_CONFIRMED; if the badge or target is lost use TARGET_UNCLEAR. " +
                "For TARGET_CONFIRMED include the target bbox as normalized [x1,y1,x2,y2] in " +
                "0..1 image coordinates; otherwise use [0,0,0,0]. " +
                "Return JSON only: {\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|" +
                "TARGET_UNCLEAR\",\"bbox\":[0.0,0.0,0.0,0.0]," +
                "\"ready_to_interact\":true|false,\"reason\":\"short evidence\"}.";
        }

        private static string BuildEmptyTrayPrompt()
        {
            return
                "Inspect this unmodified first-person VLA frame for the collect task. Judge the " +
                "central half only. In this game, a collectible serving tray is " +
                "a SMALL portable tan/brown rectangular platter with a visible raised rim, resting " +
                "on top of a table. Its outline must be visibly separate from the furniture. " +
                "TARGET_CONFIRMED only when that distinct tray is centered and visibly has no food. " +
                "A large yellow or red rectangle is a TABLE TOP, never a tray. Counters, tables, " +
                "chairs, boxes, floor panels, loaded trays, and vague flat surfaces must be " +
                "TARGET_NOT_CONFIRMED when clearly centered. Use TARGET_UNCLEAR when the small tray " +
                "itself is not clearly distinguishable. " +
                "For TARGET_CONFIRMED include the tray bbox as normalized [x1,y1,x2,y2] in " +
                "0..1 image coordinates; otherwise use [0,0,0,0]. " +
                "Return JSON only: {\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|" +
                "TARGET_UNCLEAR\",\"bbox\":[0.0,0.0,0.0,0.0]," +
                "\"ready_to_interact\":false,\"reason\":\"short evidence\"}.";
        }

        private static string BuildTrayStationPrompt()
        {
            return
                "Inspect this unmodified first-person VLA frame while holding an empty tray. Judge " +
                "the central half only. The return target is the gray/black tray " +
                "rack at the restaurant service counter, where multiple matching serving trays are " +
                "stacked; it does not need a text label. TARGET_CONFIRMED when that rack, holder, or " +
                "stack of trays is clearly centered and close. TARGET_NOT_CONFIRMED if a dining " +
                "table, chair, food counter surface, or different workstation is clearly centered. " +
                "Otherwise use TARGET_UNCLEAR. " +
                "For TARGET_CONFIRMED include the station bbox as normalized [x1,y1,x2,y2] in " +
                "0..1 image coordinates; otherwise use [0,0,0,0]. " +
                "Return JSON only: {\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|" +
                "TARGET_UNCLEAR\",\"bbox\":[0.0,0.0,0.0,0.0]," +
                "\"ready_to_interact\":false,\"reason\":\"short evidence\"}.";
        }

        private static int ParseTargetOrderNumber(string instruction)
        {
            Match match = ServeNumberPattern.Match(instruction ?? string.Empty);
            return match.Success && int.TryParse(match.Groups[1].Value, out int value)
                ? value
                : -1;
        }

        private static string NormalizeDecision(string value)
        {
            string normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
            if (normalized == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED ||
                normalized == FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED ||
                normalized == FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR)
            {
                return normalized;
            }
            return string.Empty;
        }

        private static string NormalizeEndpoint(string baseUrl)
        {
            string value = (baseUrl ?? string.Empty).Trim().TrimEnd('/');
            return value.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? value
                : value + "/chat/completions";
        }

        private static string StripCodeFence(string value)
        {
            if (!value.StartsWith("```", StringComparison.Ordinal))
            {
                return value;
            }
            int firstNewline = value.IndexOf('\n');
            int lastFence = value.LastIndexOf("```", StringComparison.Ordinal);
            return firstNewline >= 0 && lastFence > firstNewline
                ? value.Substring(firstNewline + 1, lastFence - firstNewline - 1).Trim()
                : value;
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value ?? string.Empty;
            }
            return value.Substring(0, maxLength) + "...";
        }

        private void OnGUI()
        {
            if (!_showOverlay || _bridge == null)
            {
                return;
            }
            GUI.Box(new Rect(16f, 16f, 620f, 158f), string.Empty);
            GUI.Label(new Rect(28f, 22f, 596f, 24f),
                $"FSM_TEST — QWEN VLM ({ModelName}) " +
                (IsConfigured ? (_requestInFlight ? "REQUESTING" : "READY") : "NOT CONFIGURED"));
            GUI.Label(new Rect(28f, 48f, 596f, 24f),
                $"TASK={_bridge.CurrentTask}  STAGE={_bridge.CurrentStage}");
            GUI.Label(new Rect(28f, 74f, 596f, 24f),
                $"VLM_RESULT={_bridge.VlmResult}  C/R/U={ConfirmedDecisions}/" +
                $"{RejectedDecisions}/{UnclearDecisions}  avg={AverageLatencyMs:F0}ms");
            GUI.Label(new Rect(28f, 100f, 596f, 24f),
                $"QWEN USAGE: eval={RequestCount} req/{TotalTokens} tok  " +
                $"tracked={TrackedAccountTokens}, safeRemain={RemainingSafeTokens}  " +
                (BudgetExhausted ? "STOPPED" : "ACTIVE"));
            string status = !IsConfigured ? ConfigurationError :
                (!string.IsNullOrEmpty(LastError) ? LastError : LastReason);
            GUI.Label(new Rect(28f, 126f, 596f, 40f), Truncate(status, 105));
        }

        private void AppendUsageLedger(
            RequestKind kind,
            int inputTokens,
            int outputTokens,
            int totalTokens)
        {
            _ledgerTokens += Mathf.Max(0, totalTokens);
            try
            {
                string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
                if (string.IsNullOrEmpty(projectRoot))
                {
                    return;
                }
                string directory = Path.Combine(projectRoot, "Logs", "FSMTest");
                Directory.CreateDirectory(directory);
                var entry = new QwenUsageLedgerEntry
                {
                    timestamp = DateTime.Now.ToString("O"),
                    model = ModelName,
                    requestKind = kind.ToString(),
                    inputTokens = inputTokens,
                    outputTokens = outputTokens,
                    totalTokens = totalTokens,
                    evaluationRequestCount = RequestCount,
                    evaluationTotalTokens = TotalTokens,
                };
                File.AppendAllText(
                    Path.Combine(directory, "qwen_usage_ledger.jsonl"),
                    JsonUtility.ToJson(entry) + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[FSM_TEST][QwenVLM] Failed to write token usage ledger: " +
                    exception.Message,
                    this);
            }
        }

        private int ReadUsageLedgerTotal(string model)
        {
            try
            {
                string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
                if (string.IsNullOrEmpty(projectRoot))
                {
                    return 0;
                }
                string path = Path.Combine(
                    projectRoot,
                    "Logs",
                    "FSMTest",
                    "qwen_usage_ledger.jsonl");
                if (!File.Exists(path))
                {
                    return 0;
                }

                int sum = 0;
                foreach (string line in File.ReadLines(path))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }
                    QwenUsageLedgerEntry entry =
                        JsonUtility.FromJson<QwenUsageLedgerEntry>(line);
                    if (entry != null && string.Equals(
                            entry.model,
                            model,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        sum += Mathf.Max(0, entry.totalTokens);
                    }
                }
                return sum;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[FSM_TEST][QwenVLM] Failed to read token usage ledger: " +
                    exception.Message,
                    this);
                return 0;
            }
        }

        [Serializable]
        private sealed class QwenRequestBody
        {
            public string model;
            public QwenMessage[] messages;
            public QwenResponseFormat response_format = new QwenResponseFormat();
            public bool enable_thinking = false;
            public float temperature = 0f;
            public int max_tokens = 128;
        }

        [Serializable]
        private sealed class QwenResponseFormat
        {
            public string type = "json_object";
        }

        [Serializable]
        private sealed class QwenMessage
        {
            public string role;
            public QwenContent[] content;
        }

        [Serializable]
        private sealed class QwenContent
        {
            public string type;
            public string text;
            public QwenImageUrl image_url;

            public static QwenContent CreateText(string value)
            {
                return new QwenContent { type = "text", text = value };
            }

            public static QwenContent CreateImage(string value)
            {
                return new QwenContent
                {
                    type = "image_url",
                    image_url = new QwenImageUrl { url = value },
                };
            }
        }

        [Serializable]
        private sealed class QwenImageUrl
        {
            public string url;
        }

        [Serializable]
        private sealed class QwenResponse
        {
            public QwenChoice[] choices;
            public QwenUsage usage;
        }

        [Serializable]
        private sealed class QwenUsage
        {
            public int prompt_tokens;
            public int completion_tokens;
            public int total_tokens;
        }

        [Serializable]
        private sealed class QwenUsageLedgerEntry
        {
            public string timestamp;
            public string model;
            public string requestKind;
            public int inputTokens;
            public int outputTokens;
            public int totalTokens;
            public int evaluationRequestCount;
            public int evaluationTotalTokens;
        }

        [Serializable]
        private sealed class QwenChoice
        {
            public QwenResponseMessage message;
        }

        [Serializable]
        private sealed class QwenResponseMessage
        {
            public string content;
        }

        [Serializable]
        private sealed class QwenDecision
        {
            public string decision;
            public float[] bbox;
            public bool ready_to_interact;
            public string reason;
        }
    }
}
