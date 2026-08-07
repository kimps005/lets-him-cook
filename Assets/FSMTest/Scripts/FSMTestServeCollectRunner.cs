using Scripts;
using Scripts.ServeMode;
using Scripts.VLA;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FSMTest
{
    [Serializable]
    public sealed class FSMTestRolloutResult
    {
        public int seed;
        public int targetOrderNumber;
        public string targetSeatId = string.Empty;
        public bool serveSuccess;
        public string serveReason = string.Empty;
        public float serveSeconds;
        public bool collectReady;
        public bool collectPicked;
        public bool collectReturned;
        public bool wrongObjectPicked;
        public string wrongObjectName = string.Empty;
        public string collectReason = string.Empty;
        public float collectSeconds;
        public int collectInteractFires;
        public string vlmModel = string.Empty;
        public int vlmConfirmed;
        public int vlmRejected;
        public int vlmUnclear;
        public int vlmRequests;
        public int vlmFailures;
        public int vlmInputTokens;
        public int vlmOutputTokens;
        public int vlmTotalTokens;
        public int vlmSharedObservationFrames;
        public int vlmInvalidOrOffCenterBoundingBoxes;
        public int vlmPendingCenteredConfirmations;
        public float vlmAverageLatencyMs;
        public bool success;
        public string detail = string.Empty;
    }

    /// <summary>기존 서빙 평가 뒤 같은 빈 트레이를 수거·반납하는 FSM_TEST 전용 러너.</summary>
    [DisallowMultipleComponent]
    public sealed class FSMTestServeCollectRunner : MonoBehaviour
    {
        [SerializeField] private float _emptyTrayWaitTimeoutSeconds = 25f;
        [SerializeField] private float _serverConnectTimeoutSeconds = 10f;
        [SerializeField] private float _collectTimeoutSeconds = 60f;

        private readonly List<ServingTray> _collectibleBuffer = new List<ServingTray>();
        private TeleopEvalRunner _serveRunner;
        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private IFSMTestVlmVerifier _verifier;
        private AI_Movement _movement;
        private ServeModeSeatGuard _seatGuard;

        public void Configure(
            TeleopEvalRunner serveRunner,
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            IFSMTestVlmVerifier verifier,
            AI_Movement movement,
            ServeModeSeatGuard seatGuard)
        {
            _serveRunner = serveRunner;
            _policy = policy;
            _bridge = bridge;
            _verifier = verifier;
            _movement = movement;
            _seatGuard = seatGuard;
        }

        public IEnumerator RunRollout(int seed, Action<FSMTestRolloutResult> onDone)
        {
            var result = new FSMTestRolloutResult { seed = seed };
            if (!ValidateSetup(out result.detail))
            {
                result.serveReason = "setup_failed";
                Complete(result, onDone);
                yield break;
            }
            _verifier.ResetMetrics();
            result.vlmModel = _verifier.ModelName;

            TeleopEvalResult serve = default;
            bool serveDone = false;
            yield return _serveRunner.RunRollout(seed, value =>
            {
                serve = value;
                serveDone = true;
            });
            result.targetOrderNumber = serve.targetOrderNumber;
            result.targetSeatId = serve.targetSeatId;
            result.serveSuccess = serveDone && serve.served;
            result.serveReason = serve.terminationReason;
            result.serveSeconds = serve.elapsedSeconds;
            if (!result.serveSuccess)
            {
                result.detail = string.IsNullOrWhiteSpace(serve.detail)
                    ? $"서빙 실패: {serve.terminationReason}"
                    : serve.detail;
                Complete(result, onDone);
                yield break;
            }

            ServingTray targetTray = null;
            float locateDeadline = Time.realtimeSinceStartup + 3f;
            while (targetTray == null && Time.realtimeSinceStartup < locateDeadline)
            {
                targetTray = FindServedTray(result.targetOrderNumber);
                yield return null;
            }
            if (targetTray == null)
            {
                result.collectReason = "setup_failed";
                result.detail = "서빙된 타깃 트레이를 찾지 못했습니다.";
                Complete(result, onDone);
                yield break;
            }

            float emptyWaitStarted = Time.realtimeSinceStartup;
            while (!IsCollectible(targetTray))
            {
                if (targetTray == null ||
                    Time.realtimeSinceStartup - emptyWaitStarted >= _emptyTrayWaitTimeoutSeconds)
                {
                    result.collectReason = "empty_tray_timeout";
                    result.detail = "식사 완료 후 빈 트레이 전환을 기다리다 시간 초과했습니다.";
                    Complete(result, onDone);
                    yield break;
                }
                yield return null;
            }
            result.collectReady = true;

            if (!_bridge.BeginCollectAndReturnTray("collect and return the tray"))
            {
                result.collectReason = "setup_failed";
                result.detail = "수거 FSM 지시문 설정에 실패했습니다.";
                Complete(result, onDone);
                yield break;
            }
            _policy.StartInference();
            float connectDeadline = Time.realtimeSinceStartup + _serverConnectTimeoutSeconds;
            while (!_policy.IsRunning && Time.realtimeSinceStartup < connectDeadline)
            {
                yield return null;
            }
            if (!_policy.IsRunning)
            {
                result.collectReason = "connect_failed";
                result.detail = $"FSM 서버에 연결하지 못했습니다: {_policy.ServerUrl}";
                Complete(result, onDone);
                yield break;
            }

            TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            float collectStarted = Time.realtimeSinceStartup;
            result.collectReason = "timeout";
            try
            {
                while (Time.realtimeSinceStartup - collectStarted < _collectTimeoutSeconds)
                {
                    if (targetTray == null)
                    {
                        result.collectReason = "target_lost";
                        result.detail = "수거 중 타깃 트레이가 사라졌습니다.";
                        break;
                    }
                    PickupableItem held = _movement.IsHoldingItem ? _movement.HeldItem : null;
                    ServingTray heldTray = held != null ? held.GetComponent<ServingTray>() : null;
                    if (heldTray == targetTray)
                    {
                        result.collectPicked = true;
                    }
                    else if (held != null)
                    {
                        result.wrongObjectPicked = true;
                        result.wrongObjectName = held.name;
                        result.collectReason = "wrong_object";
                        result.detail = $"타깃 빈 트레이 대신 '{held.name}'을 집었습니다.";
                        break;
                    }

                    if (result.collectPicked && IsReturnedToStation(targetTray, station))
                    {
                        result.collectReturned = true;
                        result.collectReason = "success";
                        _bridge.NotifyDone();
                        break;
                    }
                    yield return null;
                }
            }
            finally
            {
                result.collectInteractFires = _policy.InteractFireCount;
                _policy.StopInference();
            }

            result.collectSeconds = Time.realtimeSinceStartup - collectStarted;
            result.success = result.serveSuccess && result.collectReturned;
            if (!result.success && string.IsNullOrEmpty(result.detail))
            {
                result.detail = result.collectPicked
                    ? "빈 트레이는 집었지만 제한 시간 안에 반납하지 못했습니다."
                    : "제한 시간 안에 빈 트레이를 집지 못했습니다.";
            }
            Complete(result, onDone);
        }

        public void Abort()
        {
            _serveRunner?.AbortRollout();
            if (_policy != null && _policy.IsRunning)
            {
                _policy.StopInference();
            }
        }

        private bool ValidateSetup(out string error)
        {
            if (_serveRunner == null || _policy == null || _bridge == null ||
                _verifier == null || _movement == null || _seatGuard == null)
            {
                error = "FSM_TEST 런타임 배선이 완성되지 않았습니다.";
                return false;
            }
            _verifier.ReloadConfiguration();
            if (!_verifier.IsConfigured)
            {
                error = _verifier.ConfigurationError;
                return false;
            }
            error = string.Empty;
            return true;
        }

        private void Complete(
            FSMTestRolloutResult result,
            Action<FSMTestRolloutResult> onDone)
        {
            if (_verifier != null)
            {
                result.vlmModel = _verifier.ModelName;
                result.vlmConfirmed = _verifier.ConfirmedDecisions;
                result.vlmRejected = _verifier.RejectedDecisions;
                result.vlmUnclear = _verifier.UnclearDecisions;
                result.vlmRequests = _verifier.RequestCount;
                result.vlmFailures = _verifier.FailureCount;
                result.vlmInputTokens = _verifier.InputTokens;
                result.vlmOutputTokens = _verifier.OutputTokens;
                result.vlmTotalTokens = _verifier.TotalTokens;
                result.vlmAverageLatencyMs = _verifier.AverageLatencyMs;
                if (_verifier is FSMTestQwenVlmVerifier qwenVerifier)
                {
                    result.vlmSharedObservationFrames =
                        qwenVerifier.SharedObservationFrameCount;
                    result.vlmInvalidOrOffCenterBoundingBoxes =
                        qwenVerifier.InvalidOrOffCenterBoundingBoxCount;
                    result.vlmPendingCenteredConfirmations =
                        qwenVerifier.PendingCenteredConfirmationCount;
                }
            }
            onDone?.Invoke(result);
        }

        private bool IsCollectible(ServingTray tray)
        {
            _seatGuard.FillCollectibleEmptyTrays(_collectibleBuffer);
            return _collectibleBuffer.Contains(tray);
        }

        private static ServingTray FindServedTray(int orderNumber)
        {
            ServingTray[] trays = FindObjectsByType<ServingTray>(FindObjectsSortMode.None);
            for (int index = 0; index < trays.Length; index++)
            {
                ServingTray tray = trays[index];
                TrayOrderTag tag = tray != null ? tray.GetComponent<TrayOrderTag>() : null;
                if (tag != null && tag.Number == orderNumber &&
                    tray.GetComponentInParent<TrayStation>() == null &&
                    tray.GetComponentInParent<AI_Movement>() == null)
                {
                    return tray;
                }
            }
            return null;
        }

        private static bool IsReturnedToStation(ServingTray tray, TrayStation station)
        {
            return tray != null && station != null && tray.transform.IsChildOf(station.transform);
        }
    }
}
