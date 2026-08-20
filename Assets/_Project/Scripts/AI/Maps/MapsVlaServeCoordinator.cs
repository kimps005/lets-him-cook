using System;
using System.Collections;
using AI.Teleop.Core.Maps;
using AI.Teleop.Core;
using AI.Voice;
using Gameplay;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using Scripts.VLA;
using UnityEngine;

namespace AI.Maps
{
    /// <summary>
    /// MAPS의 STT 서빙 명령을 현재 ServeMode X-VLA-FSM 실행 코어에 연결한다.
    ///
    /// 음성은 주문 번호와 작업 시작 이벤트만 제공하고, 실제 트레이 탐색·픽업·고객 접근·
    /// interact는 <see cref="VlaInferenceClient"/>가 담당한다. 고객까지의 큰 이동만
    /// ServeMode에서 검증한 홀 NavMesh 보조기가 수행한다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VlaInferenceClient))]
    [RequireComponent(typeof(VlaInferenceFSMInstructionBridge))]
    public sealed class MapsVlaServeCoordinator : MonoBehaviour
    {
        public const float CUSTOMER_NAVMESH_HANDOFF_DISTANCE_METERS = 2f;
        public const float CUSTOMER_SERVE_INTERACT_MAX_DISTANCE_METERS = 2.5f;
        public const float TARGET_STABILIZATION_SECONDS = 0.75f;
        public const float SERVING_MAT_APPROACH_DISTANCE_METERS = 3f;
        public const float PICKUP_STOP_DISTANCE_METERS = 2f;
        public const float PICKUP_TARGET_RANGE_METERS = 3f;
        public const float PICKUP_AIM_RAY_DISTANCE_METERS = 8f;
        public const float COLLECTION_TIMEOUT_SECONDS = 60f;

        private const float ORDER_MEMORY_SETTLE_SECONDS = 0.4f;

        private AI_Movement _movement;
        private ServingMat _servingMat;
        private AiVoiceRig _voiceRig;
        private VlaInferenceClient _client;
        private VlaInferenceFSMInstructionBridge _fsmBridge;
        private TeleopEvalHallNavMeshAssist _navMeshAssist;
        private TeleopEvalVlmFsmDriver _vlmFsmDriver;

        private bool _cancelRequested;
        private Customer _targetCustomer;
        private int _targetOrderNumber = -1;

        /// <summary>현재 MAPS X-VLA 서빙 작업이 실행 중인지 여부.</summary>
        public bool IsBusy { get; private set; }

        private void Awake()
        {
            _client = GetComponent<VlaInferenceClient>();
            _fsmBridge = GetComponent<VlaInferenceFSMInstructionBridge>();
            _voiceRig = GetComponent<AiVoiceRig>();
            _movement = FindFirstObjectByType<AI_Movement>();
            _servingMat = FindFirstObjectByType<ServingMat>();
            _navMeshAssist = GetComponent<TeleopEvalHallNavMeshAssist>();
        }

        /// <summary>
        /// 런타임으로 생성된 음성 프리팹의 MAPS 의존성을 연결한다.
        /// </summary>
        public void Configure(
            AI_Movement movement,
            ServingMat servingMat,
            AiVoiceRig voiceRig,
            VlaInferenceClient client,
            VlaInferenceFSMInstructionBridge fsmBridge,
            TeleopEvalHallNavMeshAssist navMeshAssist,
            TeleopEvalVlmFsmDriver vlmFsmDriver = null)
        {
            _movement = movement;
            _servingMat = servingMat;
            _voiceRig = voiceRig;
            _client = client;
            _fsmBridge = fsmBridge;
            _navMeshAssist = navMeshAssist;
            _vlmFsmDriver = vlmFsmDriver;

            UnityEngine.Camera observationCamera = movement != null ? movement.AimCamera : null;
            if (_client != null && !_client.ConfigureRuntimeBindings(movement, observationCamera))
            {
                Debug.LogWarning(
                    "[MapsVlaServeCoordinator] VLA 런타임 배선에 실패했습니다. " +
                    "추론 시작 전에 AI_Movement와 AICamera를 확인하십시오.",
                    this);
            }

            if (_movement != null && observationCamera != null)
            {
                _movement.EnableFirstPersonPickupTargeting(
                    observationCamera,
                    PICKUP_TARGET_RANGE_METERS,
                    PICKUP_AIM_RAY_DISTANCE_METERS);
            }

            if (_navMeshAssist != null && _movement != null)
            {
                _navMeshAssist.Configure(
                    _movement,
                    _movement.transform,
                    observationCamera != null
                        ? observationCamera.GetComponent<AICameraRig>()
                        : null);
            }
        }

        /// <summary>
        /// text VLM 작업 계획을 검증한 뒤 해당 Maps FSM 실행 루틴으로 전달한다.
        /// </summary>
        public bool TryHandleTaskPlan(VoiceTaskPlan plan)
        {
            if (plan == null)
            {
                return false;
            }

            switch (plan.Task)
            {
                case VoiceCommandKind.Serve:
                    if (plan.InitialStage != FirstPersonFSMTaskStateMachine.SERVE_PICKUP_SERVING_TRAY)
                    {
                        Speak("서빙 작업의 시작 단계를 이해하지 못했어요.");
                        return true;
                    }
                    return TryHandleServePlan(plan);

                case VoiceCommandKind.CollectAndReturnTray:
                    return TryHandleCollectCommand(plan);

                default:
                    return false;
            }
        }

        /// <summary>
        /// text VLM이 수거 작업을 선택한 경우, visual VLM·FSM·VLA 수거 루틴을 시작한다.
        /// </summary>
        private bool TryHandleCollectCommand(VoiceTaskPlan plan)
        {
            if (IsBusy)
            {
                Speak("지금 작업 중이에요, 사장님!");
                return true;
            }
            if (plan.InitialStage != FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY)
            {
                Speak("트레이 수거 작업의 시작 단계를 이해하지 못했어요.");
                return true;
            }
            if (_movement == null || _client == null)
            {
                Speak("트레이 수거용 이동 모델이 아직 준비되지 않았어요.");
                return true;
            }
            if (_vlmFsmDriver == null)
            {
                Speak("트레이 수거용 시각 모델이 아직 준비되지 않았어요.");
                return true;
            }
            if (!_vlmFsmDriver.TryBeginCollection(out string error))
            {
                Debug.LogWarning("[MapsVlaServeCoordinator] 수거 FSM 시작 실패: " + error, this);
                Speak("트레이 수거 모델이 아직 준비되지 않았어요.");
                return true;
            }

            _cancelRequested = false;
            IsBusy = true;
            Speak("네, 빈 트레이를 찾아서 수거할게요!");
            StartCoroutine(RunCollectCycle());
            return true;
        }

        /// <summary>
        /// VoiceServeBridge가 판정한 서빙 명령을 한 번의 X-VLA 작업으로 시작한다.
        /// </summary>
        /// <returns>명령을 소비했으면 true. 일반 대화로 넘길 문장은 false.</returns>
        public bool TryHandleServeCommand(string text)
        {
            return TryStartServe(ParseOrderNumber(text), text);
        }

        private bool TryHandleServePlan(VoiceTaskPlan plan)
        {
            return TryStartServe(plan.OrderNumber, plan.SourceText);
        }

        private bool TryStartServe(int voiceNumber, string sourceText)
        {
            if (IsBusy)
            {
                Speak("지금 가고 있어요, 사장님!");
                return true;
            }

            if (HasBatchIntent(sourceText))
            {
                Speak("연속 서빙은 한 번에 한 트레이씩 말해 주세요.");
                return true;
            }

            int trayNumber = ReadTrayNumberOnMat(out bool trayLoaded);
            if (trayNumber <= 0)
            {
                Speak(voiceNumber > 0
                    ? $"사장님, {ToHangul(voiceNumber)} 번 트레이가 배선대에 안 보여요."
                    : "사장님, 배선대에 나갈 트레이가 없는데요?");
                return true;
            }

            if (!trayLoaded)
            {
                Speak($"{ToHangul(trayNumber)} 번 트레이가 아직 비어 있는데요?");
                return true;
            }

            if (voiceNumber > 0 && voiceNumber != trayNumber)
            {
                Speak($"어? 배선대엔 {ToHangul(trayNumber)} 번 트레이가 있는데요, " +
                      $"{ToHangul(voiceNumber)} 번은 안 보여요!");
                return true;
            }

            Customer customer = FindWaitingCustomerByNumber(trayNumber);
            if (customer == null)
            {
                Speak($"사장님, {ToHangul(trayNumber)} 번 손님을 아직 못 찾겠어요.");
                return true;
            }

            _targetOrderNumber = trayNumber;
            _targetCustomer = customer;
            _cancelRequested = false;
            IsBusy = true;
            Speak($"네, {ToHangul(trayNumber)} 번 손님께 바로 가져다드릴게요!");
            StartCoroutine(RunServeCycle());
            Debug.Log(
                $"[MapsVlaServeCoordinator] X-VLA 서빙 시작 — order={_targetOrderNumber}, " +
                "pickup=10+10+10초, serving=10+5+5+5+5초");
            return true;
        }

        /// <summary>음성 중단 명령을 현재 작업에 전달한다.</summary>
        public void RequestCancel()
        {
            _cancelRequested = true;
        }

        private IEnumerator RunCollectCycle()
        {
            bool previousDebugSuppressed = _movement != null && _movement.DebugControlSuppressed;
            bool succeeded = false;
            string failureReason = string.Empty;

            try
            {
                if (!ValidateRuntimeDependencies(out failureReason) || _vlmFsmDriver == null)
                {
                    yield break;
                }

                _movement.DebugControlSuppressed = true;
                _client.ActionsSuspended = false;
                _client.InteractionsSuspended = false;
                _client.StartInference();

                float startedAt = Time.unscaledTime;
                while (Time.unscaledTime - startedAt < COLLECTION_TIMEOUT_SECONDS)
                {
                    if (_cancelRequested)
                    {
                        failureReason = "cancelled";
                        yield break;
                    }

                    ServingTray heldTray = _movement.HeldItem != null
                        ? _movement.HeldItem.GetComponent<ServingTray>()
                        : null;
                    bool heldTrayIsEmpty = heldTray != null && !heldTray.HasLoadedItems;
                    _vlmFsmDriver.Tick(_movement.IsHoldingItem, heldTrayIsEmpty);

                    if (_vlmFsmDriver.CollectionDone)
                    {
                        succeeded = true;
                        break;
                    }
                    if (_vlmFsmDriver.HasFatalVlmError)
                    {
                        failureReason = "visual_vlm_error";
                        yield break;
                    }

                    yield return null;
                }

                if (!succeeded && string.IsNullOrEmpty(failureReason))
                {
                    failureReason = "collect_timeout";
                }
            }
            finally
            {
                _vlmFsmDriver?.EndRollout();
                if (_client != null)
                {
                    _client.ActionsSuspended = false;
                    _client.InteractionsSuspended = false;
                    if (_client.IsRunning)
                    {
                        _client.StopInference();
                    }
                }
                if (_movement != null)
                {
                    _movement.SetMoveInput(Vector2.zero);
                    _movement.DebugControlSuppressed = previousDebugSuppressed;
                }

                if (succeeded)
                {
                    Speak("빈 트레이를 수거해서 반납했어요!");
                }
                else if (failureReason == "cancelled")
                {
                    Speak("네, 트레이 수거를 여기서 멈췄어요!");
                }
                else
                {
                    Speak("죄송해요, 트레이를 수거하지 못했어요.");
                }

                IsBusy = false;
                _cancelRequested = false;
            }
        }

        private IEnumerator RunServeCycle()
        {
            bool previousDebugSuppressed = _movement != null && _movement.DebugControlSuppressed;
            string failureReason = string.Empty;
            bool succeeded = false;

            try
            {
                if (!ValidateRuntimeDependencies(out failureReason))
                {
                    yield break;
                }

                ServingTray targetTray = _servingMat.CurrentTray;
                if (!IsTargetTray(targetTray, _targetOrderNumber))
                {
                    failureReason = "배선대의 타깃 트레이가 작업 중 사라졌습니다.";
                    yield break;
                }

                // 현재 위치에서 배선대 3m 지점까지는 평가 코드와 같은 홀 NavMesh가 담당한다.
                _movement.DebugControlSuppressed = true;
                bool matArrived = false;
                yield return _navMeshAssist.NavigateToServingMatApproach(
                    SERVING_MAT_APPROACH_DISTANCE_METERS,
                    arrived => matArrived = arrived);
                if (!matArrived)
                {
                    failureReason = "홀 NavMesh로 배선대 3m 지점에 도착하지 못했습니다.";
                    yield break;
                }

                // STT가 읽은 번호를 기존 외부 주문번호 메모리와 같은 FSM 전이로 기록한다.
                if (!_fsmBridge.BeginServe($"serve customer {_targetOrderNumber}"))
                {
                    failureReason = "X-VLA-FSM에 주문 번호를 전달하지 못했습니다.";
                    yield break;
                }
                _fsmBridge.NotifyOrderNumberRead(_targetOrderNumber);

                _navMeshAssist.AlignServingTrayForFsm();
                yield return new WaitForSecondsRealtime(ORDER_MEMORY_SETTLE_SECONDS);
                _fsmBridge.NotifyServingTrayViewReady();

                if (_navMeshAssist.TryGetServingTrayTargetPosition(out Vector3 trayPosition))
                {
                    _client.ConfigurePickupMotionConstraint(
                        trayPosition,
                        PICKUP_STOP_DISTANCE_METERS);
                }

                _client.ActionsSuspended = false;
                _client.InteractionsSuspended = false;
                _client.StartInference();

                bool targetHeld = false;
                float phaseStarted = Time.unscaledTime;
                int lastAlignedChunk = 0;
                while (true)
                {
                    if (_cancelRequested)
                    {
                        failureReason = "cancelled";
                        yield break;
                    }

                    float elapsed = Time.unscaledTime - phaseStarted;
                    int chunk = MapsVlaPhaseSchedule.GetChunkIndex(
                        MapsVlaPhaseSchedule.Phase.Pickup,
                        elapsed);
                    if (chunk < 0)
                    {
                        failureReason = "pickup_timeout";
                        yield break;
                    }

                    if (MapsVlaPhaseSchedule.ShouldAlignTarget(chunk, lastAlignedChunk))
                    {
                        lastAlignedChunk = chunk;
                        yield return StabilizeTarget(
                            () => _navMeshAssist.AlignServingTrayForFsm(),
                            "픽업 트레이");
                    }

                    targetHeld = IsTargetTray(_movement.HeldItem, _targetOrderNumber);
                    if (targetHeld)
                    {
                        break;
                    }

                    yield return null;
                }

                _fsmBridge.NotifyServingTrayAcquired();
                _client.ClearPickupMotionConstraint();

                // 트레이 획득 순간부터 서빙 타이머를 새로 시작한다. 고객까지의 큰 이동도
                // ServeMode와 동일하게 이 30초 서빙 단계 안에서 계측한다.
                _client.ActionsSuspended = true;
                _client.InteractionsSuspended = true;
                if (!TryRefreshTargetCustomer())
                {
                    failureReason = "target_lost";
                    yield break;
                }

                bool customerArrived = false;
                yield return _navMeshAssist.NavigateToCustomerApproach(
                    _targetCustomer,
                    CUSTOMER_NAVMESH_HANDOFF_DISTANCE_METERS,
                    arrived => customerArrived = arrived);
                if (!customerArrived)
                {
                    failureReason = "customer_navmesh_failed";
                    yield break;
                }

                _navMeshAssist.AlignCustomerBadgeForFsm(_targetCustomer);
                yield return new WaitForSecondsRealtime(TARGET_STABILIZATION_SECONDS);
                _client.ActionsSuspended = false;

                phaseStarted = Time.unscaledTime;
                lastAlignedChunk = 0;
                while (true)
                {
                    if (_cancelRequested)
                    {
                        failureReason = "cancelled";
                        yield break;
                    }

                    if (_targetCustomer.CurrentOrder != null &&
                        _targetCustomer.CurrentOrder.State == OrderState.Completed)
                    {
                        succeeded = true;
                        break;
                    }

                    if (!TryRefreshTargetCustomer())
                    {
                        failureReason = "target_lost";
                        yield break;
                    }

                    float elapsed = Time.unscaledTime - phaseStarted;
                    int chunk = MapsVlaPhaseSchedule.GetChunkIndex(
                        MapsVlaPhaseSchedule.Phase.Serving,
                        elapsed);
                    if (chunk < 0)
                    {
                        failureReason = "serving_timeout";
                        yield break;
                    }

                    _client.InteractionsSuspended =
                        HorizontalDistance(_movement.transform.position, _targetCustomer.transform.position) >
                        CUSTOMER_SERVE_INTERACT_MAX_DISTANCE_METERS;

                    if (MapsVlaPhaseSchedule.ShouldAlignTarget(chunk, lastAlignedChunk))
                    {
                        lastAlignedChunk = chunk;
                        _client.ActionsSuspended = true;
                        _client.InteractionsSuspended = true;
                        bool reapproached = false;
                        yield return _navMeshAssist.NavigateToCustomerApproach(
                            _targetCustomer,
                            CUSTOMER_NAVMESH_HANDOFF_DISTANCE_METERS,
                            arrived => reapproached = arrived);
                        if (!reapproached)
                        {
                            Debug.LogWarning(
                                $"[MapsVlaServeCoordinator] 서빙 청크 {chunk + 1} 고객 재접근 실패 — " +
                                "현재 위치에서 VLA를 계속합니다.",
                                this);
                        }
                        _navMeshAssist.AlignCustomerBadgeForFsm(_targetCustomer);
                        yield return new WaitForSecondsRealtime(TARGET_STABILIZATION_SECONDS);
                        _client.ActionsSuspended = false;
                    }

                    yield return null;
                }

                if (succeeded)
                {
                    // 실제 주문 완료 이벤트가 발생한 뒤에만 FSM을 종료한다. 고객 배지 확정이나
                    // 상호작용 준비 판정을 코드로 주입하지 않고, 그 구간은 VLA 화면 정책에 맡긴다.
                    _fsmBridge.NotifyDone();
                }
            }
            finally
            {
                _client.ActionsSuspended = false;
                _client.InteractionsSuspended = false;
                _client.ClearPickupMotionConstraint();
                if (_client.IsRunning)
                {
                    _client.StopInference();
                }
                if (_movement != null)
                {
                    _movement.SetMoveInput(Vector2.zero);
                    _movement.DebugControlSuppressed = previousDebugSuppressed;
                }

                if (succeeded)
                {
                    Speak($"{ToHangul(_targetOrderNumber)} 번 손님께 전달 완료했어요!");
                }
                else if (!string.IsNullOrWhiteSpace(failureReason) && failureReason != "cancelled")
                {
                    Speak(failureReason == "pickup_timeout"
                        ? "트레이를 시간 안에 못 받았어요, 사장님."
                        : failureReason == "serving_timeout"
                            ? "죄송해요, 손님께 전달하지 못했어요."
                            : "죄송해요, 이번 서빙은 실패했어요.");
                }
                else if (failureReason == "cancelled")
                {
                    Speak("네, 여기까지 하고 멈췄어요!");
                }

                IsBusy = false;
                _cancelRequested = false;
                _targetCustomer = null;
                _targetOrderNumber = -1;
            }
        }

        private IEnumerator StabilizeTarget(Func<bool> align, string label)
        {
            _client.ActionsSuspended = true;
            _client.InteractionsSuspended = true;
            bool aligned = align == null || align();
            Debug.Log(
                $"[MapsVlaServeCoordinator] {label} 청크 재정렬 — " +
                $"정렬={(aligned ? "완료" : "실패")}, 안정화={TARGET_STABILIZATION_SECONDS:F2}초",
                this);
            yield return new WaitForSecondsRealtime(TARGET_STABILIZATION_SECONDS);
            _client.ActionsSuspended = false;
            _client.InteractionsSuspended = false;
        }

        private bool ValidateRuntimeDependencies(out string failureReason)
        {
            if (_movement == null || _servingMat == null || _client == null ||
                _fsmBridge == null || _navMeshAssist == null)
            {
                failureReason = "MAPS X-VLA 의존성 배선이 불완전합니다.";
                return false;
            }

            failureReason = string.Empty;
            return true;
        }

        private bool TryRefreshTargetCustomer()
        {
            Customer refreshed = FindWaitingCustomerByNumber(_targetOrderNumber);
            if (refreshed == null)
            {
                return false;
            }

            _targetCustomer = refreshed;
            return true;
        }

        private int ReadTrayNumberOnMat(out bool trayLoaded)
        {
            trayLoaded = false;
            ServingTray tray = _servingMat != null ? _servingMat.CurrentTray : null;
            if (tray == null)
            {
                return -1;
            }

            trayLoaded = tray.HasLoadedItems;
            TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
            return tag != null ? tag.Number : -1;
        }

        private static bool IsTargetTray(PickupableItem item, int orderNumber)
        {
            if (item == null)
            {
                return false;
            }

            return IsTargetTray(item.GetComponent<ServingTray>(), orderNumber);
        }

        private static bool IsTargetTray(ServingTray tray, int orderNumber)
        {
            if (tray == null)
            {
                return false;
            }

            TrayOrderTag tag = tray != null ? tray.GetComponent<TrayOrderTag>() : null;
            return tray != null && tag != null && tag.Number == orderNumber;
        }

        private static Customer FindWaitingCustomerByNumber(int number)
        {
            foreach (Customer customer in Customer.Active)
            {
                if (customer.State == CustomerState.WaitingForFood &&
                    customer.CurrentOrder != null &&
                    customer.CurrentOrder.Number == number)
                {
                    return customer;
                }
            }

            return null;
        }

        private static float HorizontalDistance(Vector3 left, Vector3 right)
        {
            left.y = 0f;
            right.y = 0f;
            return Vector3.Distance(left, right);
        }

        private static int ParseOrderNumber(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return -1;
            }

            System.Text.RegularExpressions.Match match =
                System.Text.RegularExpressions.Regex.Match(text, @"(\d+)\s*번");
            return match.Success && int.TryParse(match.Groups[1].Value, out int number)
                ? number
                : -1;
        }

        private static bool HasBatchIntent(string text)
        {
            return !string.IsNullOrWhiteSpace(text) &&
                (text.Contains("전부") || text.Contains("모두") || text.Contains("다 서빙"));
        }

        private void Speak(string text)
        {
            Debug.Log($"[MapsVlaServeCoordinator] {text}", this);
            if (_voiceRig != null)
            {
                _voiceRig.Speak(text);
            }
        }

        private static string ToHangul(int number)
        {
            string[] digits = { "", "일", "이", "삼", "사", "오", "육", "칠", "팔", "구" };
            if (number >= 1 && number <= 9)
            {
                return digits[number];
            }
            if (number >= 10 && number <= 19)
            {
                return number == 10 ? "십" : "십" + digits[number - 10];
            }
            return number.ToString();
        }
    }
}
