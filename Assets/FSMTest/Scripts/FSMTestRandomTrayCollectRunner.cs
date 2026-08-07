using AI.Teleop.Core;
using Data;
using Gameplay;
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
    public sealed class FSMTestRandomTrayCollectResult
    {
        public int seed;
        public string targetSeatId = string.Empty;
        public Vector3 workerStartPosition;
        public float workerStartYaw;
        public Vector3 targetTrayPosition;
        public bool targetRegisteredCollectible;
        public bool picked;
        public bool returned;
        public bool wrongObjectPicked;
        public string wrongObjectName = string.Empty;
        public float pickupSeconds = -1f;
        public float totalSeconds;
        public float minDistanceToTray = float.PositiveInfinity;
        public float minDistanceToStation = float.PositiveInfinity;
        public int interactFires;
        public int interactionRecoveryAttempts;
        public int interactionRecoverySuccesses;
        public int pickupAssistActivations;
        public int pickupAssistSuccesses;
        public int stationConfirmationAssistActivations;
        public int stationAssistActivations;
        public int stationAssistSuccesses;
        public string vlmModel = string.Empty;
        public int vlmConfirmed;
        public int vlmRejected;
        public int vlmUnclear;
        public int vlmRequests;
        public int vlmFailures;
        public int vlmInputTokens;
        public int vlmOutputTokens;
        public int vlmTotalTokens;
        public int vlmCandidateApproachFallbacks;
        public int vlmSharedObservationFrames;
        public int vlmInvalidOrOffCenterBoundingBoxes;
        public int vlmPendingCenteredConfirmations;
        public float vlmAverageLatencyMs;
        public bool success;
        public string reason = string.Empty;
        public string detail = string.Empty;
    }

    /// <summary>
    /// FSM_TEST 전용 독립 수거 평가 러너.
    /// 서빙/식사 대기를 거치지 않고 매 회차 실제 좌석 하나에 빈 트레이를 무작위 배치한다.
    /// 모델에는 좌표나 좌석 ID를 주지 않으며, Qwen+VLA가 1인칭 화면으로 탐색한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FSMTestRandomTrayCollectRunner : MonoBehaviour
    {
        [SerializeField, Min(0)] private int _backgroundCustomerCount = 4;
        [SerializeField, Min(5f)] private float _serverConnectTimeoutSeconds = 10f;
        [SerializeField, Min(10f)] private float _collectTimeoutSeconds = 90f;
        [SerializeField, Min(1f)] private float _qwenDrainTimeoutSeconds = 25f;

        private readonly List<ServingTray> _collectibleBuffer = new List<ServingTray>();
        private TeleopEvalRunner _scenarioResetRunner;
        private ManualCustomerSpawner _spawner;
        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private IFSMTestVlmVerifier _verifier;
        private AI_Movement _movement;
        private ServeModeSeatGuard _seatGuard;
        private FSMTestCollectPrecisionAligner _aligner;
        private bool _abortRequested;

        public string CurrentTargetSeat { get; private set; } = "randomizing";

        public void Configure(
            TeleopEvalRunner scenarioResetRunner,
            ManualCustomerSpawner spawner,
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            IFSMTestVlmVerifier verifier,
            AI_Movement movement,
            ServeModeSeatGuard seatGuard,
            FSMTestCollectPrecisionAligner aligner)
        {
            _scenarioResetRunner = scenarioResetRunner;
            _spawner = spawner;
            _policy = policy;
            _bridge = bridge;
            _verifier = verifier;
            _movement = movement;
            _seatGuard = seatGuard;
            _aligner = aligner;
        }

        public IEnumerator RunRollout(
            int seed,
            Action<FSMTestRandomTrayCollectResult> onDone)
        {
            _abortRequested = false;
            CurrentTargetSeat = "randomizing";
            float rolloutStarted = Time.realtimeSinceStartup;
            var result = new FSMTestRandomTrayCollectResult
            {
                seed = seed,
                reason = "setup_failed",
            };

            if (!ValidateSetup(out result.detail))
            {
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            // 이전 회차의 마지막 Qwen 요청이 끝나기 전에 지표를 초기화하면 토큰이
            // 다음 회차로 섞일 수 있으므로 먼저 안전하게 비운다.
            FSMTestQwenVlmVerifier qwen = _verifier as FSMTestQwenVlmVerifier;
            float drainDeadline = Time.realtimeSinceStartup + _qwenDrainTimeoutSeconds;
            while (qwen != null && qwen.IsRequestInFlight &&
                   Time.realtimeSinceStartup < drainDeadline && !_abortRequested)
            {
                yield return null;
            }
            if (_abortRequested)
            {
                yield break;
            }
            if (qwen != null && qwen.IsRequestInFlight)
            {
                result.detail = "이전 Qwen 요청이 제한 시간 안에 종료되지 않았습니다.";
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            _verifier.ResetMetrics();
            result.vlmModel = _verifier.ModelName;

            try
            {
                // 공용 러너를 수정하지 않고 그 러너가 이미 검증한 초기화 절차만 호출한다.
                ServeModeReflection.Invoke(_scenarioResetRunner, "ResetHall");
                // ResetHall이 이전 목표 트레이를 스택으로 옮긴 직후 좌석 가드의 0.25초
                // 폴링을 기다리지 않으면 같은 트레이가 다음 회차에 다시 꺼내져 중복 등록된다.
                ServeModeReflection.Invoke(_seatGuard, "UpdateTrackedSeats");
                UnityEngine.Random.InitState(seed);
                ServeModeReflection.Invoke(_scenarioResetRunner, "ApplySeededStartPose");
            }
            catch (Exception exception)
            {
                result.detail = "회차 초기화 실패: " + exception.GetBaseException().Message;
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            // Destroy/좌석 가드/CharacterController 상태를 한 프레임 반영한다.
            yield return null;
            if (_abortRequested)
            {
                yield break;
            }

            AIActor actor = _movement.GetComponent<AIActor>();
            TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            if (actor == null || station == null)
            {
                result.detail = "AIActor 또는 TrayStation을 찾지 못했습니다.";
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            if (!TryCreateRandomEmptyTray(
                    seed,
                    actor,
                    station,
                    out ServingTray targetTray,
                    out string targetSeatId,
                    out string setupError))
            {
                result.detail = setupError;
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            result.targetSeatId = targetSeatId;
            CurrentTargetSeat = targetSeatId;
            result.workerStartPosition = _movement.transform.position;
            result.workerStartYaw = _movement.transform.eulerAngles.y;
            result.targetTrayPosition = targetTray.transform.position;
            _seatGuard.FillCollectibleEmptyTrays(_collectibleBuffer);
            result.targetRegisteredCollectible = _collectibleBuffer.Contains(targetTray);
            if (!result.targetRegisteredCollectible)
            {
                result.detail = "무작위 빈 트레이가 ServeModeSeatGuard의 수거 후보로 등록되지 않았습니다.";
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            Physics.SyncTransforms();
            yield return null;

            if (!_bridge.BeginCollectAndReturnTray("collect and return the tray"))
            {
                result.detail = "독립 수거 FSM 지시문 설정에 실패했습니다.";
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            int pickupActivationStart = _aligner.EmptyTrayActivationCount;
            int pickupSuccessStart = _aligner.EmptyTrayPickupSuccessCount;
            int stationActivationStart = _aligner.StationActivationCount;
            int stationSuccessStart = _aligner.StationReturnSuccessCount;
            int stationConfirmationStart =
                _aligner.StationConfirmationActivationCount;

            _policy.StartInference();
            float connectDeadline = Time.realtimeSinceStartup + _serverConnectTimeoutSeconds;
            while (!_policy.IsRunning && Time.realtimeSinceStartup < connectDeadline &&
                   !_abortRequested)
            {
                yield return null;
            }
            if (_abortRequested)
            {
                _policy.StopInference();
                yield break;
            }
            if (!_policy.IsRunning)
            {
                result.reason = "connect_failed";
                result.detail = "로컬 VLA 서버에 연결하지 못했습니다: " + _policy.ServerUrl;
                Complete(result, rolloutStarted, onDone);
                yield break;
            }

            float collectStarted = Time.realtimeSinceStartup;
            result.reason = "timeout";
            try
            {
                while (!_abortRequested &&
                       Time.realtimeSinceStartup - collectStarted < _collectTimeoutSeconds)
                {
                    if (targetTray == null)
                    {
                        result.reason = "target_lost";
                        result.detail = "수거 중 목표 빈 트레이가 사라졌습니다.";
                        break;
                    }

                    PickupableItem held = _movement.IsHoldingItem ? _movement.HeldItem : null;
                    ServingTray heldTray = held != null ? held.GetComponent<ServingTray>() : null;
                    if (heldTray == targetTray && !result.picked)
                    {
                        result.picked = true;
                        result.pickupSeconds = Time.realtimeSinceStartup - collectStarted;
                    }
                    else if (held != null && heldTray != targetTray)
                    {
                        result.wrongObjectPicked = true;
                        result.wrongObjectName = held.name;
                        result.reason = "wrong_object";
                        result.detail = "목표 빈 트레이 대신 '" + held.name + "'을 집었습니다.";
                        break;
                    }

                    if (!result.picked)
                    {
                        result.minDistanceToTray = Mathf.Min(
                            result.minDistanceToTray,
                            HorizontalDistance(_movement.transform.position, targetTray.transform.position));
                    }
                    else
                    {
                        result.minDistanceToStation = Mathf.Min(
                            result.minDistanceToStation,
                            HorizontalDistance(_movement.transform.position, station.transform.position));
                    }

                    if (result.picked && IsReturnedToStation(targetTray, station))
                    {
                        result.returned = true;
                        result.reason = "success";
                        result.success = true;
                        _bridge.NotifyDone();
                        break;
                    }
                    yield return null;
                }
            }
            finally
            {
                result.interactFires = _policy.InteractFireCount;
                result.interactionRecoveryAttempts =
                    _policy.InteractionRecoveryAttemptCount;
                result.interactionRecoverySuccesses =
                    _policy.InteractionRecoverySuccessCount;
                _policy.StopInference();
            }

            if (_abortRequested)
            {
                yield break;
            }

            // 마지막 요청의 실제 토큰까지 해당 회차에 귀속시킨다.
            drainDeadline = Time.realtimeSinceStartup + _qwenDrainTimeoutSeconds;
            while (qwen != null && qwen.IsRequestInFlight &&
                   Time.realtimeSinceStartup < drainDeadline && !_abortRequested)
            {
                yield return null;
            }

            result.pickupAssistActivations =
                _aligner.EmptyTrayActivationCount - pickupActivationStart;
            result.pickupAssistSuccesses =
                _aligner.EmptyTrayPickupSuccessCount - pickupSuccessStart;
            result.stationAssistActivations =
                _aligner.StationActivationCount - stationActivationStart;
            result.stationAssistSuccesses =
                _aligner.StationReturnSuccessCount - stationSuccessStart;
            result.stationConfirmationAssistActivations =
                _aligner.StationConfirmationActivationCount -
                stationConfirmationStart;
            if (!result.success && string.IsNullOrWhiteSpace(result.detail))
            {
                result.detail = result.picked
                    ? "빈 트레이는 집었지만 제한 시간 안에 TrayStation으로 반납하지 못했습니다."
                    : "제한 시간 안에 무작위 위치의 빈 트레이를 찾아 집지 못했습니다.";
            }
            Complete(result, rolloutStarted, onDone);
        }

        public void Abort()
        {
            _abortRequested = true;
            if (_policy != null && _policy.IsRunning)
            {
                _policy.StopInference();
            }
        }

        private bool ValidateSetup(out string error)
        {
            if (_scenarioResetRunner == null || _spawner == null || _policy == null ||
                _bridge == null || _verifier == null || _movement == null ||
                _seatGuard == null || _aligner == null)
            {
                error = "FSM_TEST 독립 수거 참조가 완성되지 않았습니다.";
                return false;
            }
            if (_policy.IsRunning)
            {
                error = "이전 VLA 추론이 아직 실행 중입니다.";
                return false;
            }
            _verifier.ReloadConfiguration();
            if (!_verifier.IsConfigured)
            {
                error = _verifier.ConfigurationError;
                return false;
            }
            FSMTestQwenVlmVerifier qwen = _verifier as FSMTestQwenVlmVerifier;
            if (qwen != null && qwen.BudgetExhausted)
            {
                error = "Qwen 누적 1M 토큰 가드에 도달했습니다.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        private bool TryCreateRandomEmptyTray(
            int seed,
            AIActor actor,
            TrayStation station,
            out ServingTray tray,
            out string seatId,
            out string error)
        {
            tray = null;
            seatId = string.Empty;
            error = string.Empty;

            Seat[] seats = FindObjectsByType<Seat>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            Array.Sort(seats, (left, right) => string.CompareOrdinal(
                left != null ? left.name : string.Empty,
                right != null ? right.name : string.Empty));
            var usableSeats = new List<Seat>();
            foreach (Seat seat in seats)
            {
                if (seat != null && seat.IsAvailable && !seat.name.Contains("DummySeat"))
                {
                    usableSeats.Add(seat);
                }
            }
            if (usableSeats.Count == 0)
            {
                error = "무작위 빈 트레이를 놓을 실제 좌석이 없습니다.";
                return false;
            }

            Seat targetSeat = usableSeats[UnityEngine.Random.Range(0, usableSeats.Count)];
            seatId = targetSeat.name;

            // 배경 손님이 목표 좌석을 선점하지 못하게 잠시 예약한다.
            targetSeat.Reserve();
            bool backgroundReady;
            try
            {
                backgroundReady = TryPopulateBackgroundCustomers(
                    Mathf.Min(_backgroundCustomerCount, usableSeats.Count - 1),
                    out error);
            }
            finally
            {
                targetSeat.Release();
            }
            if (!backgroundReady)
            {
                return false;
            }

            ActionResult takeResult = station.TakeTrayFrom(actor);
            if (!takeResult.Success)
            {
                error = "TrayStation에서 평가용 트레이를 꺼내지 못했습니다: " +
                    takeResult.FailReason;
                return false;
            }

            PickupableItem trayItem = _movement.TakeHeldItem();
            tray = trayItem != null ? trayItem.GetComponent<ServingTray>() : null;
            if (tray == null)
            {
                error = "TrayStation에서 꺼낸 물체가 ServingTray가 아닙니다.";
                return false;
            }

            GameObject proxyObject = new GameObject("FSMTestRandomTrayProxy_" + seed);
            Customer proxyCustomer = proxyObject.AddComponent<Customer>();
            proxyObject.transform.SetPositionAndRotation(
                targetSeat.transform.position,
                targetSeat.transform.rotation);
            try
            {
                ServeModeReflection.Invoke(tray, "PlaceTrayOnTable", proxyCustomer);
            }
            catch (Exception exception)
            {
                Destroy(proxyObject);
                error = "실제 테이블 배치 함수 호출 실패: " +
                    exception.GetBaseException().Message;
                return false;
            }
            Destroy(proxyObject);

            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = true;
            }
            tray.TakenFromServingMat = false;

            if (!_seatGuard.TryRegisterRecordingCollectibleTray(
                    tray,
                    targetSeat,
                    out error))
            {
                return false;
            }
            return true;
        }

        private bool TryPopulateBackgroundCustomers(int requestedCount, out string error)
        {
            error = string.Empty;
            if (requestedCount <= 0)
            {
                return true;
            }
            if (OrderManager.Instance == null)
            {
                error = "배경 손님을 구성할 OrderManager가 없습니다.";
                return false;
            }

            var knownCustomers = new HashSet<Customer>(
                FindObjectsByType<Customer>(FindObjectsSortMode.None));
            for (int index = 0; index < requestedCount; index++)
            {
                _spawner.SpawnCustomer();
                Customer customer = null;
                foreach (Customer candidate in
                         FindObjectsByType<Customer>(FindObjectsSortMode.None))
                {
                    if (candidate != null && !knownCustomers.Contains(candidate))
                    {
                        customer = candidate;
                        break;
                    }
                }
                if (customer == null)
                {
                    error = $"배경 손님 {index + 1}/{requestedCount} 생성 결과를 찾지 못했습니다.";
                    return false;
                }
                knownCustomers.Add(customer);

                try
                {
                    Seat seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
                    if (seat == null)
                    {
                        error = "배경 손님에게 실제 좌석이 배정되지 않았습니다.";
                        return false;
                    }
                    OrderCounter counter =
                        ServeModeReflection.GetField<OrderCounter>(customer, "_orderCounter");
                    counter?.LeaveQueue(customer);
                    var items = (IReadOnlyList<MenuItemData>)ServeModeReflection.Invoke(
                        customer,
                        "ChooseOrderItems");
                    Order order = OrderManager.Instance.CreateOrder(items, customer);
                    ServeModeReflection.SetAutoProperty(customer, "CurrentOrder", order);
                    customer.transform.SetPositionAndRotation(
                        seat.transform.position,
                        seat.transform.rotation);
                    ServeModeReflection.SetField(customer, "_stateTimer", 300f);
                    ServeModeReflection.SetAutoProperty(
                        customer,
                        "State",
                        CustomerState.WaitingForFood);
                }
                catch (Exception exception)
                {
                    error = "배경 손님 실제 게임 상태 구성 실패: " +
                        exception.GetBaseException().Message;
                    return false;
                }
            }
            return true;
        }

        private void Complete(
            FSMTestRandomTrayCollectResult result,
            float rolloutStarted,
            Action<FSMTestRandomTrayCollectResult> onDone)
        {
            result.totalSeconds = Time.realtimeSinceStartup - rolloutStarted;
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
                    result.vlmCandidateApproachFallbacks =
                        qwenVerifier.CandidateApproachFallbackCount;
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

        private static bool IsReturnedToStation(ServingTray tray, TrayStation station)
        {
            return tray != null && station != null &&
                tray.transform.IsChildOf(station.transform);
        }

        private static float HorizontalDistance(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            delta.y = 0f;
            return delta.magnitude;
        }
    }
}
