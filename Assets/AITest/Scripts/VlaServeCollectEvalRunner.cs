using System;
using System.Collections;
using System.Collections.Generic;
using Data;
using Gameplay;
using Scripts.VLA;
using Scripts;
using Scripts.ServeMode;
using UnityEngine;

namespace AITest
{
    /// <summary>서빙 후 같은 트레이를 수거·반납하는 폐루프 평가 1회의 결과.</summary>
    [Serializable]
    public struct VlaServeCollectEvalResult
    {
        public int seed;
        public int targetOrderNumber;
        public string targetSeatId;

        public bool serveSuccess;
        public bool collectReady;
        public bool collectPicked;
        public bool collectReturned;
        public bool collectWrongObjectPicked;
        public string collectWrongObjectName;
        public bool success;

        public float serveSeconds;
        public float waitForEmptySeconds;
        public float collectPickupSeconds;
        public float collectSeconds;
        public float totalSeconds;
        public int serveInteractFires;
        public int collectInteractFires;

        public float collectMinDistanceMeters;
        public float collectMinDistanceToStationMeters;
        public string collectHintStats;
        public string collectHintResponse;
        public int collectStalenessSkippedTicks;
        public int collectUnderflowTicks;

        public bool serveReached;
        public float serveMinDistanceMeters;
        public float serveMinDistanceToMatMeters;
        public bool serveHeldAnyItem;
        public string serveFirstHeldItemName;
        public bool serveHeldTargetTray;
        public int serveFiresHoldingTargetTray;
        public float serveMinFireDistanceMeters;
        public string serveFireLog;
        public string serveHintStats;

        /// <summary>서빙 구간의 a4 확률 분포 요약 — 근접 미발화가 임계 미달인지 무반응인지 가른다.</summary>
        public string serveA4Stats;

        /// <summary>힌트 종류별 모델 반응 요약 — 모델이 힌트를 실제로 따르는지 가른다.</summary>
        public string serveHintResponse;

        /// <summary>낡아서 버린 틱 수 — 정책이 과거 화면 기준으로 조작한 정도.</summary>
        public int serveStalenessSkippedTicks;

        /// <summary>버퍼 언더플로 틱 수.</summary>
        public int serveUnderflowTicks;

        public string serveReason;
        public string collectReason;
        public string detail;
    }

    /// <summary>
    /// 1회 = 주문 생성 → 올바른 손님에게 서빙 → 식사 완료 → 같은 빈 트레이 픽업 →
    /// TrayStation 반납. 두 작업이 모두 성공해야 최종 성공으로 센다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VlaServeCollectEvalRunner : MonoBehaviour
    {
        private const string COLLECT_INSTRUCTION =
            "collect and return the tray VISUAL_HINT=unavailable";
        private const string COLLECT_HINT_TEMPLATE =
            "collect and return the tray VISUAL_HINT={0}";
        private const string HINT_UNAVAILABLE = "unavailable";
        private const string HINT_NOT_VISIBLE = "not_visible";
        private const int BACKGROUND_CUSTOMER_COUNT = 5;

        [SerializeField] private AITestTeleopEvalRunner _serveRunner;
        [SerializeField] private AITestVlaInferenceClient _policy;
        [SerializeField] private Transform _policyRig;
        [SerializeField] private ServeModeSeatGuard _seatGuard;
        [SerializeField] private UnityEngine.Camera _hintCamera;
        [SerializeField] private float _emptyTrayWaitTimeoutSeconds = 25f;
        [SerializeField] private float _serverConnectTimeoutSeconds = 10f;
        [SerializeField] private float _collectTimeoutSeconds = 60f;

        private readonly List<ServingTray> _collectibleBuffer = new List<ServingTray>();
        private readonly HashSet<ServingTray> _collectibleAtStart = new HashSet<ServingTray>();

        public void Configure(
            AITestTeleopEvalRunner serveRunner,
            AITestVlaInferenceClient policy,
            Transform policyRig,
            ServeModeSeatGuard seatGuard,
            UnityEngine.Camera hintCamera = null)
        {
            _serveRunner = serveRunner;
            _policy = policy;
            _policyRig = policyRig;
            _seatGuard = seatGuard;
            _hintCamera = hintCamera;
        }

        public IEnumerator RunRollout(int seed, Action<VlaServeCollectEvalResult> onDone)
        {
            float rolloutStarted = Time.realtimeSinceStartup;
            var result = new VlaServeCollectEvalResult
            {
                seed = seed,
                collectPickupSeconds = -1f,
                serveReason = string.Empty,
                collectReason = string.Empty,
                detail = string.Empty,
            };

            if (!TryValidateSetup(out string setupError))
            {
                Finish(ref result, rolloutStarted, "setup_failed", setupError, onDone);
                yield break;
            }

            TeleopEvalResult serveResult = default;
            bool serveDone = false;
            yield return _serveRunner.RunRollout(seed, value =>
            {
                serveResult = value;
                serveDone = true;
            });

            result.targetOrderNumber = serveResult.targetOrderNumber;
            result.targetSeatId = serveResult.targetSeatId;
            result.serveSuccess = serveDone && serveResult.served;
            result.serveSeconds = serveResult.elapsedSeconds;
            result.serveInteractFires = serveResult.interactFires;
            result.serveReason = serveResult.terminationReason;
            result.serveReached = serveResult.reached;
            result.serveMinDistanceMeters = serveResult.minDistanceMeters;
            result.serveMinDistanceToMatMeters = serveResult.minDistanceToServingMat;
            result.serveHeldAnyItem = serveResult.everHeldItem;
            result.serveFirstHeldItemName = serveResult.firstHeldItemName;
            result.serveHeldTargetTray = serveResult.everHeldTargetTray;
            result.serveFiresHoldingTargetTray = serveResult.firesHoldingTargetTray;
            result.serveMinFireDistanceMeters = serveResult.minFireDistanceMeters;
            result.serveFireLog = serveResult.fireLog;
            result.serveHintStats = serveResult.hintStats;
            result.serveA4Stats = serveResult.a4Stats;
            result.serveHintResponse = serveResult.hintResponseStats;
            result.serveStalenessSkippedTicks = serveResult.stalenessSkippedTicks;
            result.serveUnderflowTicks = serveResult.underflowTicks;

            if (!result.serveSuccess)
            {
                Finish(
                    ref result,
                    rolloutStarted,
                    "serve_failed",
                    string.IsNullOrWhiteSpace(serveResult.detail)
                        ? $"서빙 종료 사유: {serveResult.terminationReason}"
                        : serveResult.detail,
                    onDone);
                yield break;
            }

            // 서빙 완료 프레임 직후에는 트레이 배치와 SeatGuard의 0.25초 폴링이 아직
            // 반영되지 않았을 수 있으므로 번호가 일치하는 테이블 트레이를 짧게 기다린다.
            ServingTray targetTray = null;
            float locateDeadline = Time.realtimeSinceStartup + 3f;
            while (targetTray == null && Time.realtimeSinceStartup < locateDeadline)
            {
                targetTray = FindServedTray(result.targetOrderNumber);
                if (targetTray == null)
                {
                    yield return null;
                }
            }

            if (targetTray == null)
            {
                Finish(
                    ref result,
                    rolloutStarted,
                    "collect_setup_failed",
                    $"서빙된 주문 #{result.targetOrderNumber}의 트레이를 찾지 못했습니다.",
                    onDone);
                yield break;
            }

            // Customer의 실제 15초 식사와 FinishMeal을 그대로 기다린다. 평가기가 음식이나
            // 트레이를 인위적으로 비우면 학습 시연과 다른 게임 상태를 만들게 된다.
            float emptyWaitStarted = Time.realtimeSinceStartup;
            while (!IsCollectible(targetTray))
            {
                if (targetTray == null)
                {
                    Finish(
                        ref result,
                        rolloutStarted,
                        "collect_setup_failed",
                        "식사 완료를 기다리는 중 타깃 트레이가 사라졌습니다.",
                        onDone);
                    yield break;
                }

                if (Time.realtimeSinceStartup - emptyWaitStarted >= _emptyTrayWaitTimeoutSeconds)
                {
                    Finish(
                        ref result,
                        rolloutStarted,
                        "collect_setup_failed",
                        $"{_emptyTrayWaitTimeoutSeconds:F0}초 안에 서빙 트레이가 수거 가능한 빈 트레이가 되지 않았습니다.",
                        onDone);
                    yield break;
                }
                yield return null;
            }

            result.collectReady = true;
            result.waitForEmptySeconds = Time.realtimeSinceStartup - emptyWaitStarted;
            SnapshotCollectibleTrays();

            if (!_policy.TrySetInstruction(COLLECT_INSTRUCTION))
            {
                Finish(ref result, rolloutStarted, "collect_setup_failed", "수거 지시문 설정에 실패했습니다.", onDone);
                yield break;
            }

            _policy.StartInference();
            float connectDeadline = Time.realtimeSinceStartup + _serverConnectTimeoutSeconds;
            while (!_policy.IsRunning && _policy.IsConnecting &&
                   Time.realtimeSinceStartup < connectDeadline)
            {
                yield return null;
            }

            if (!_policy.IsRunning)
            {
                _policy.StopInference();
                Finish(
                    ref result,
                    rolloutStarted,
                    "collect_connect_failed",
                    $"로컬 추론 서버에 연결하지 못했습니다: {_policy.StatusMessage}",
                    onDone);
                yield break;
            }

            AI_Movement movement = _policyRig.GetComponentInChildren<AI_Movement>();
            TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            float collectStarted = Time.realtimeSinceStartup;
            ServingTray wrongHeldTray = null;
            string collectReason = "timeout";
            string detail = string.Empty;

            try
            {
                while (true)
                {
                    if (targetTray == null)
                    {
                        collectReason = "target_lost";
                        detail = "수거 중 타깃 트레이가 파괴되거나 사라졌습니다.";
                        break;
                    }

                    ServingTray heldTray = GetHeldServingTray(movement);
                    if (heldTray == targetTray && !result.collectPicked)
                    {
                        result.collectPicked = true;
                        result.collectPickupSeconds = Time.realtimeSinceStartup - collectStarted;
                    }
                    else if (heldTray != null && heldTray != targetTray &&
                             _collectibleAtStart.Contains(heldTray))
                    {
                        wrongHeldTray = heldTray;
                    }

                    if (result.collectPicked && IsReturnedToStation(targetTray, station))
                    {
                        result.collectReturned = true;
                        collectReason = "success";
                        break;
                    }

                    if (wrongHeldTray != null && IsReturnedToStation(wrongHeldTray, station))
                    {
                        collectReason = "wrong_tray_returned";
                        detail = $"타깃 대신 다른 빈 트레이 '{wrongHeldTray.name}'를 반납했습니다.";
                        break;
                    }

                    if (Time.realtimeSinceStartup - collectStarted >= _collectTimeoutSeconds)
                    {
                        detail = result.collectPicked
                            ? "타깃 트레이는 집었지만 제한 시간 안에 TrayStation에 반납하지 못했습니다."
                            : "제한 시간 안에 타깃 빈 트레이를 집지 못했습니다.";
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
            result.collectReason = collectReason;
            result.success = result.serveSuccess && result.collectReturned;
            result.detail = detail;
            result.totalSeconds = Time.realtimeSinceStartup - rolloutStarted;
            onDone?.Invoke(result);
        }

        /// <summary>
        /// 서빙 성공과 무관하게 시작하는 빈 트레이 수거 전용 평가다.
        /// 실제 좌석 중 하나를 시드로 고르고 본편 트레이 풀의 빈 트레이를
        /// <see cref="ServingTray"/>의 실제 테이블 배치 함수로 놓는다. 이 배치는 초기 상태 생성에만
        /// 사용되며 모델에는 타깃 좌표나 좌석 ID를 전달하지 않는다.
        /// </summary>
        public IEnumerator RunCollectOnlyRollout(
            int seed,
            bool oracleHint,
            Action<VlaServeCollectEvalResult> onDone)
        {
            float rolloutStarted = Time.realtimeSinceStartup;
            var result = new VlaServeCollectEvalResult
            {
                seed = seed,
                targetOrderNumber = -1,
                targetSeatId = string.Empty,
                collectPickupSeconds = -1f,
                collectMinDistanceMeters = float.PositiveInfinity,
                collectMinDistanceToStationMeters = float.PositiveInfinity,
                collectWrongObjectName = string.Empty,
                collectHintStats = string.Empty,
                collectHintResponse = string.Empty,
                serveReason = "not_run_independent_collect",
                collectReason = string.Empty,
                detail = string.Empty,
            };

            if (!TryValidateSetup(out string setupError))
            {
                FinishCollectOnly(ref result, rolloutStarted, "setup_failed", setupError, onDone);
                yield break;
            }

            if (!_serveRunner.TryPrepareIndependentScenario(seed, out setupError))
            {
                FinishCollectOnly(ref result, rolloutStarted, "setup_failed", setupError, onDone);
                yield break;
            }

            // ResetHall의 트레이 회수와 CharacterController 위치 이동이 한 프레임 안에 반영되도록 둔다.
            yield return null;

            AI_Movement movement = _policyRig.GetComponentInChildren<AI_Movement>();
            AIActor actor = movement != null ? movement.GetComponent<AIActor>() : null;
            TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            if (movement == null || actor == null || station == null)
            {
                FinishCollectOnly(
                    ref result,
                    rolloutStarted,
                    "setup_failed",
                    "AI_Movement/AIActor/TrayStation 중 하나를 찾지 못했습니다.",
                    onDone);
                yield break;
            }

            if (!TryCreateIndependentEmptyTray(
                    seed,
                    movement,
                    actor,
                    station,
                    out ServingTray targetTray,
                    out string targetSeatId,
                    out setupError))
            {
                FinishCollectOnly(ref result, rolloutStarted, "setup_failed", setupError, onDone);
                yield break;
            }

            result.targetSeatId = targetSeatId;
            result.collectReady = true;

            // 물리·렌더러가 새 테이블 위치를 한 프레임 반영한 뒤 첫 관측을 보낸다.
            Physics.SyncTransforms();
            yield return null;

            string initialHint = oracleHint
                ? ComputeCollectionOracleHint(targetTray.transform)
                : HINT_UNAVAILABLE;
            if (!_policy.TrySetInstruction(string.Format(COLLECT_HINT_TEMPLATE, initialHint)))
            {
                FinishCollectOnly(
                    ref result,
                    rolloutStarted,
                    "setup_failed",
                    "수거 지시문 설정에 실패했습니다.",
                    onDone);
                yield break;
            }

            _policy.StartInference();
            float connectDeadline = Time.realtimeSinceStartup + _serverConnectTimeoutSeconds;
            while (!_policy.IsRunning && _policy.IsConnecting &&
                   Time.realtimeSinceStartup < connectDeadline)
            {
                yield return null;
            }

            if (!_policy.IsRunning)
            {
                _policy.StopInference();
                FinishCollectOnly(
                    ref result,
                    rolloutStarted,
                    "collect_connect_failed",
                    $"로컬 추론 서버에 연결하지 못했습니다: {_policy.StatusMessage}",
                    onDone);
                yield break;
            }

            float collectStarted = Time.realtimeSinceStartup;
            string collectReason = "timeout";
            string detail = string.Empty;
            string lastHint = initialHint;
            int lastAppliedTick = -1;
            int hintLeft = 0;
            int hintCenter = 0;
            int hintRight = 0;
            int hintNotVisible = 0;
            int responseLeft = 0;
            int responseLeftMatched = 0;
            int responseRight = 0;
            int responseRightMatched = 0;

            try
            {
                while (true)
                {
                    if (targetTray == null)
                    {
                        collectReason = "target_lost";
                        detail = "수거 중 타깃 빈 트레이가 파괴되거나 사라졌습니다.";
                        break;
                    }

                    PickupableItem held = movement.IsHoldingItem ? movement.HeldItem : null;
                    ServingTray heldTray = held != null ? held.GetComponent<ServingTray>() : null;
                    if (heldTray == targetTray && !result.collectPicked)
                    {
                        result.collectPicked = true;
                        result.collectPickupSeconds = Time.realtimeSinceStartup - collectStarted;
                    }
                    else if (held != null && heldTray != targetTray && !result.collectWrongObjectPicked)
                    {
                        result.collectWrongObjectPicked = true;
                        result.collectWrongObjectName = held.name;
                    }

                    if (!result.collectPicked)
                    {
                        result.collectMinDistanceMeters = Mathf.Min(
                            result.collectMinDistanceMeters,
                            HorizontalDistance(_policyRig.position, targetTray.transform.position));
                    }
                    else
                    {
                        result.collectMinDistanceToStationMeters = Mathf.Min(
                            result.collectMinDistanceToStationMeters,
                            HorizontalDistance(_policyRig.position, station.transform.position));
                    }

                    if (result.collectPicked && IsReturnedToStation(targetTray, station))
                    {
                        result.collectReturned = true;
                        collectReason = "success";
                        break;
                    }

                    string frameHint = HINT_UNAVAILABLE;
                    if (oracleHint)
                    {
                        Transform hintTarget = result.collectPicked
                            ? station.transform
                            : targetTray.transform;
                        frameHint = ComputeCollectionOracleHint(hintTarget);
                        if (frameHint != lastHint)
                        {
                            _policy.TrySetInstruction(
                                string.Format(COLLECT_HINT_TEMPLATE, frameHint));
                            lastHint = frameHint;
                        }
                    }

                    if (oracleHint && _policy.AppliedTickCount != lastAppliedTick)
                    {
                        lastAppliedTick = _policy.AppliedTickCount;
                        switch (frameHint)
                        {
                            case "left":
                                hintLeft++;
                                responseLeft++;
                                if (_policy.LastYawAction < 0f) responseLeftMatched++;
                                break;
                            case "center":
                                hintCenter++;
                                break;
                            case "right":
                                hintRight++;
                                responseRight++;
                                if (_policy.LastYawAction > 0f) responseRightMatched++;
                                break;
                            default:
                                hintNotVisible++;
                                break;
                        }
                    }

                    if (Time.realtimeSinceStartup - collectStarted >= _collectTimeoutSeconds)
                    {
                        detail = result.collectPicked
                            ? "타깃 빈 트레이는 집었지만 제한 시간 안에 TrayStation에 반납하지 못했습니다."
                            : "제한 시간 안에 타깃 빈 트레이를 집지 못했습니다.";
                        break;
                    }

                    yield return null;
                }
            }
            finally
            {
                result.collectInteractFires = _policy.InteractFireCount;
                result.collectStalenessSkippedTicks = _policy.StalenessSkippedTicks;
                result.collectUnderflowTicks = _policy.UnderflowTicks;
                _policy.StopInference();
            }

            if (oracleHint)
            {
                int totalHints = hintLeft + hintCenter + hintRight + hintNotVisible;
                result.collectHintStats = totalHints > 0
                    ? $"left {100 * hintLeft / totalHints}% center {100 * hintCenter / totalHints}% " +
                      $"right {100 * hintRight / totalHints}% not_visible {100 * hintNotVisible / totalHints}%"
                    : "표집없음";
                result.collectHintResponse =
                    $"left {responseLeftMatched}/{responseLeft} " +
                    $"right {responseRightMatched}/{responseRight}";
            }

            result.collectSeconds = Time.realtimeSinceStartup - collectStarted;
            result.collectReason = collectReason;
            result.success = result.collectReturned;
            result.detail = detail;
            result.totalSeconds = Time.realtimeSinceStartup - rolloutStarted;
            onDone?.Invoke(result);
        }

        public void AbortRollout()
        {
            _serveRunner?.AbortRollout();
            if (_policy != null && (_policy.IsRunning || _policy.IsConnecting))
            {
                _policy.StopInference();
            }
        }

        private bool TryCreateIndependentEmptyTray(
            int seed,
            AI_Movement movement,
            AIActor actor,
            TrayStation station,
            out ServingTray tray,
            out string seatId,
            out string error)
        {
            tray = null;
            seatId = string.Empty;
            error = string.Empty;

            Seat[] seats = FindObjectsByType<Seat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Array.Sort(seats, (left, right) =>
                string.CompareOrdinal(left != null ? left.name : string.Empty,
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
                error = "독립 수거 초기 상태를 만들 실제 좌석을 찾지 못했습니다.";
                return false;
            }

            // TryPrepareIndependentScenario가 시드를 이미 초기화하고 시작 yaw를 하나 소비했다.
            Seat targetSeat = usableSeats[UnityEngine.Random.Range(0, usableSeats.Count)];
            seatId = targetSeat.name;

            // 타깃 테이블은 방금 식사를 마친 손님이 떠난 자리여야 한다. 이 좌석만 잠시 예약해
            // 배경 손님이 차지하지 못하게 하고, 나머지 좌석에는 실제 손님·주문·번호표를 만든다.
            targetSeat.Reserve();
            bool backgroundReady;
            try
            {
                backgroundReady = TryPopulateBackgroundCustomers(
                    Mathf.Min(BACKGROUND_CUSTOMER_COUNT, usableSeats.Count - 1),
                    out error);
            }
            finally
            {
                // 자동 스폰은 무력화되어 있으므로 배경 배치가 끝난 뒤 풀어도 타깃 좌석은 비어 있다.
                targetSeat.Release();
            }
            if (!backgroundReady)
            {
                return false;
            }

            ActionResult takeResult = station.TakeTrayFrom(actor);
            if (!takeResult.Success)
            {
                error = $"트레이 풀에서 평가용 빈 트레이를 꺼내지 못했습니다: {takeResult.FailReason}";
                return false;
            }

            PickupableItem trayItem = movement.TakeHeldItem();
            tray = trayItem != null ? trayItem.GetComponent<ServingTray>() : null;
            if (tray == null)
            {
                error = "TrayStation이 반환한 아이템이 ServingTray가 아닙니다.";
                return false;
            }

            // 본편의 private 배치 함수는 Customer의 transform만 사용한다. 초기화되지 않은 프록시를
            // 같은 프레임 안에서 만들고 제거해, 실제 손님 FSM이나 주문 상태에는 영향을 주지 않는다.
            GameObject proxyObject = new GameObject($"AITestCollectPlacementProxy_{seed}");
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
                error = $"실제 테이블 배치 함수 호출 실패: {exception.GetBaseException().Message}";
                return false;
            }
            Destroy(proxyObject);

            // 스택에서 꺼낼 때 비활성화된 콜라이더를, 실제 식사 완료와 같은 상태로 되살린다.
            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = true;
            }
            tray.TakenFromServingMat = false;
            return true;
        }

        private static bool TryPopulateBackgroundCustomers(int requestedCount, out string error)
        {
            error = string.Empty;
            if (requestedCount <= 0)
            {
                error = "실제 게임형 수거 장면에 배치할 다른 손님 좌석이 없습니다.";
                return false;
            }

            ManualCustomerSpawner spawner = FindFirstObjectByType<ManualCustomerSpawner>();
            if (spawner == null || OrderManager.Instance == null)
            {
                error = "다른 손님을 배치할 ManualCustomerSpawner/OrderManager가 없습니다.";
                return false;
            }

            var knownCustomers = new HashSet<Customer>(
                FindObjectsByType<Customer>(FindObjectsSortMode.None));
            for (int index = 0; index < requestedCount; index++)
            {
                spawner.SpawnCustomer();
                Customer customer = null;
                foreach (Customer candidate in FindObjectsByType<Customer>(FindObjectsSortMode.None))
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
                        error = $"배경 손님 '{customer.name}'에게 실제 좌석이 배정되지 않았습니다.";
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
                    error = $"배경 손님 실제 게임 상태 구성 실패: {exception.GetBaseException().Message}";
                    return false;
                }
            }

            return true;
        }

        private string ComputeCollectionOracleHint(Transform hintTarget)
        {
            if (_hintCamera == null)
            {
                return HINT_UNAVAILABLE;
            }
            if (hintTarget == null)
            {
                return HINT_NOT_VISIBLE;
            }

            Vector3 targetPosition = hintTarget.position;
            Vector3 viewport = _hintCamera.WorldToViewportPoint(targetPosition);
            if (viewport.z <= 0f ||
                viewport.x < 0f || viewport.x > 1f ||
                viewport.y < 0f || viewport.y > 1f)
            {
                return HINT_NOT_VISIBLE;
            }

            Vector3 origin = _hintCamera.transform.position;
            Vector3 ray = targetPosition - origin;
            if (Physics.Raycast(
                    origin,
                    ray.normalized,
                    out RaycastHit hit,
                    ray.magnitude,
                    ~0,
                    QueryTriggerInteraction.Ignore) &&
                hit.transform != hintTarget &&
                !hit.transform.IsChildOf(hintTarget) &&
                !hintTarget.IsChildOf(hit.transform))
            {
                return HINT_NOT_VISIBLE;
            }

            return viewport.x < 0.4f
                ? "left"
                : viewport.x > 0.6f ? "right" : "center";
        }

        private static float HorizontalDistance(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            delta.y = 0f;
            return delta.magnitude;
        }

        private static void FinishCollectOnly(
            ref VlaServeCollectEvalResult result,
            float started,
            string reason,
            string detail,
            Action<VlaServeCollectEvalResult> onDone)
        {
            result.collectReason = reason;
            result.detail = detail;
            result.success = false;
            result.totalSeconds = Time.realtimeSinceStartup - started;
            onDone?.Invoke(result);
        }

        private bool TryValidateSetup(out string error)
        {
            if (_serveRunner == null) { error = "AITestTeleopEvalRunner 미연결"; return false; }
            if (_policy == null) { error = "AITestVlaInferenceClient 미연결"; return false; }
            if (_policyRig == null) { error = "TeleopWorkerRig 미연결"; return false; }
            if (_seatGuard == null) { error = "ServeModeSeatGuard 미연결"; return false; }
            error = string.Empty;
            return true;
        }

        private bool IsCollectible(ServingTray target)
        {
            _seatGuard.FillCollectibleEmptyTrays(_collectibleBuffer);
            return _collectibleBuffer.Contains(target);
        }

        private void SnapshotCollectibleTrays()
        {
            _seatGuard.FillCollectibleEmptyTrays(_collectibleBuffer);
            _collectibleAtStart.Clear();
            foreach (ServingTray tray in _collectibleBuffer)
            {
                if (tray != null)
                {
                    _collectibleAtStart.Add(tray);
                }
            }
        }

        private static ServingTray FindServedTray(int orderNumber)
        {
            foreach (ServingTray tray in FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                TrayOrderTag tag = tray != null ? tray.GetComponent<TrayOrderTag>() : null;
                if (tag == null || tag.Number != orderNumber)
                {
                    continue;
                }

                if (tray.GetComponentInParent<TrayStation>() == null &&
                    tray.GetComponentInParent<AI_Movement>() == null)
                {
                    return tray;
                }
            }
            return null;
        }

        private static ServingTray GetHeldServingTray(AI_Movement movement)
        {
            PickupableItem held = movement != null && movement.IsHoldingItem
                ? movement.HeldItem
                : null;
            return held != null ? held.GetComponent<ServingTray>() : null;
        }

        private static bool IsReturnedToStation(ServingTray tray, TrayStation station)
        {
            return tray != null && station != null && tray.transform.IsChildOf(station.transform);
        }

        private static void Finish(
            ref VlaServeCollectEvalResult result,
            float started,
            string reason,
            string detail,
            Action<VlaServeCollectEvalResult> onDone)
        {
            result.collectReason = reason;
            result.detail = detail;
            result.success = false;
            result.totalSeconds = Time.realtimeSinceStartup - started;
            onDone?.Invoke(result);
        }
    }
}
