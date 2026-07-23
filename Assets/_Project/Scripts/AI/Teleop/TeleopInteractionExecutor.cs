using System;
using Scripts;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>텔레옵 통합 상호작용의 실제 분기 종류.</summary>
    public enum TeleopInteractionKind
    {
        None,
        Pickup,
        Serve,
        ReturnTray,
        Place
    }

    /// <summary>
    /// 한 제어 틱의 구조화된 상호작용 결과.
    /// requested와 fired를 분리하여 눌림 상태를 실제 a4 정답으로 오인하지 않게 한다.
    /// </summary>
    [Serializable]
    public struct TeleopInteractionResult
    {
        public bool requested;
        public bool fired;
        public bool success;
        public TeleopInteractionKind kind;
        public string failReason;
        public string targetType;
        public string targetId;
        public string serveResult;
        public string pickupResult;
        public string returnResult;
        public bool requestsTermination;
    }

    /// <summary>
    /// 10Hz interact 신호에 상승 에지와 쿨다운을 적용하고 공용 게임플레이 API 하나만 호출한다.
    /// 음식이 실린 트레이는 Serve, 빈 트레이는 ReturnTray 경로를 사용한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopInteractionExecutor : MonoBehaviour
    {
        private const string REASON_LATCHED = "latched";
        private const string REASON_INVALID_CONTROL_TIMESTAMP = "invalid_control_timestamp";
        private const string RESULT_SUCCESS = "success";
        // Inspector의 0.3f가 double로 승격될 때 약 1.19e-8초 커지므로
        // 1마이크로초 허용치로 정확히 3개의 0.1초 틱 뒤 입력을 같은 의미로 판정한다.
        private const double COOLDOWN_EPSILON_SECONDS = 1e-6d;

        [Header("명시적 역할 바인딩")]
        [SerializeField] private AI_Movement _movement;
        [SerializeField] private AIActor _actor;
        [SerializeField] private InteractionSystem _interactionSystem;

        [Header("발화 제한")]
        [Min(0f)]
        [SerializeField] private float _interactCooldownSeconds = 0.3f;

        private bool _interactSignalWasHigh;
        private double _nextAllowedInteractAt;

        /// <summary>요청 또는 발화 판정이 발생한 틱의 결과를 발행한다.</summary>
        public event Action<TeleopInteractionResult> InteractionExecuted;

        /// <summary>실행 대상을 TeleopWorkerRig의 컴포넌트로 명시적으로 연결한다.</summary>
        public void Initialize(
            AI_Movement movement,
            AIActor actor,
            InteractionSystem interactionSystem)
        {
            _movement = movement;
            _actor = actor;
            _interactionSystem = interactionSystem;
            ResetState();
        }

        /// <summary>필수 역할과 공용 상호작용 시스템의 연결을 검증한다.</summary>
        public bool TryValidate(out string error)
        {
            if (_movement == null || _actor == null)
            {
                error = "TeleopWorkerRig의 AI_Movement 또는 AIActor 참조가 없습니다.";
                return false;
            }

            if (_actor.GetComponent<AI_Movement>() != _movement)
            {
                error = "AIActor와 AI_Movement가 서로 다른 몸체에 연결되어 있습니다.";
                return false;
            }

            if (_interactionSystem == null)
            {
                _interactionSystem = InteractionSystem.Instance;
            }

            if (_interactionSystem == null)
            {
                error = "InteractionSystem 인스턴스가 없습니다.";
                return false;
            }

            error = null;
            return true;
        }

        /// <summary>
        /// interact 신호를 처리한다. 상승 에지와 쿨다운을 모두 통과해 공용 API를 호출한 경우에만
        /// 반환값의 fired가 true다.
        /// </summary>
        public TeleopInteractionResult Execute(
            bool interactSignal,
            double controlTimestampSeconds)
        {
            TeleopInteractionResult result = new TeleopInteractionResult
            {
                requested = interactSignal,
                kind = TeleopInteractionKind.None
            };

            if (!interactSignal)
            {
                _interactSignalWasHigh = false;
                return result;
            }

            if (double.IsNaN(controlTimestampSeconds) ||
                double.IsInfinity(controlTimestampSeconds))
            {
                result.failReason = REASON_INVALID_CONTROL_TIMESTAMP;
                Publish(result);
                return result;
            }

            if (_interactSignalWasHigh)
            {
                result.failReason = REASON_LATCHED;
                Publish(result);
                return result;
            }

            _interactSignalWasHigh = true;
            if (controlTimestampSeconds + COOLDOWN_EPSILON_SECONDS <
                _nextAllowedInteractAt)
            {
                result.failReason = ActionResult.REASON_COOLDOWN;
                Publish(result);
                return result;
            }

            if (!TryValidate(out _))
            {
                result.failReason = ActionResult.REASON_NOT_FOUND;
                Publish(result);
                return result;
            }

            try
            {
                result = ExecuteGameplayBranch(result);
                if (result.fired)
                {
                    _nextAllowedInteractAt =
                        controlTimestampSeconds + _interactCooldownSeconds;
                }
            }
            catch (Exception exception)
            {
                // 공용 private 필드 계약이 바뀐 경우 에피소드에 실패 근거를 남기고 게임 루프는 유지한다.
                Debug.LogError("[TeleopInteractionExecutor] 상호작용 실행 실패: " + exception, this);
                result.success = false;
                result.failReason = ActionResult.REASON_NOT_FOUND;
            }

            Publish(result);
            return result;
        }

        /// <summary>새 에피소드 또는 리플레이를 위해 상승 에지와 쿨다운 상태를 초기화한다.</summary>
        public void ResetState()
        {
            _interactSignalWasHigh = false;
            _nextAllowedInteractAt = double.NegativeInfinity;
        }

        private TeleopInteractionResult ExecuteGameplayBranch(TeleopInteractionResult result)
        {
            PickupableItem heldBefore = _actor.HeldItem;
            if (heldBefore == null)
            {
                result.fired = true;
                bool pickedUp = _movement.TryPickup();
                PickupableItem pickedItem = _actor.HeldItem;
                ActionResult actionResult = pickedUp
                    ? ActionResult.Ok("텔레옵 픽업", pickedItem != null ? pickedItem.transform : null)
                    : ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "범위 내 주울 아이템 없음");
                return Complete(result, TeleopInteractionKind.Pickup, actionResult, "pickupable_item");
            }

            ServingTray tray = heldBefore.GetComponent<ServingTray>();
            if (tray != null)
            {
                if (HasLoadedFood(tray))
                {
                    result.fired = true;
                    return Complete(
                        result,
                        TeleopInteractionKind.Serve,
                        _interactionSystem.Serve(_actor),
                        "customer");
                }

                result.fired = true;
                return Complete(
                    result,
                    TeleopInteractionKind.ReturnTray,
                    _interactionSystem.ReturnTray(_actor),
                    "tray_station");
            }

            string heldName = heldBefore.name;
            result.fired = true;
            bool placed = _movement.TryPlace();
            ActionResult placeResult = placed
                ? ActionResult.Ok(heldName + " 내려놓기", heldBefore.transform)
                : ActionResult.Fail(ActionResult.REASON_NOT_FOUND, heldName + " 내려놓기 실패");
            return Complete(result, TeleopInteractionKind.Place, placeResult, "world_surface");
        }

        private static bool HasLoadedFood(ServingTray tray)
        {
            PickupableItem[] loadedItems =
                ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
            if (loadedItems == null)
            {
                return false;
            }

            for (int index = 0; index < loadedItems.Length; index++)
            {
                if (loadedItems[index] != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static TeleopInteractionResult Complete(
            TeleopInteractionResult result,
            TeleopInteractionKind kind,
            ActionResult actionResult,
            string fallbackTargetType)
        {
            result.kind = kind;
            result.success = actionResult.Success;
            result.failReason = actionResult.FailReason;
            result.targetType = fallbackTargetType;
            result.targetId = ResolveTargetId(actionResult.Target);

            string branchResult = actionResult.Success ? RESULT_SUCCESS : actionResult.FailReason;
            if (kind == TeleopInteractionKind.Serve)
            {
                result.serveResult = branchResult;
            }
            else if (kind == TeleopInteractionKind.Pickup)
            {
                result.pickupResult = branchResult;
            }
            else if (kind == TeleopInteractionKind.ReturnTray)
            {
                result.returnResult = branchResult;
            }

            // 실제 오배식 종료 판정은 ServeModeWrongServeHandler/TaskTracker의 확정 이벤트가 담당한다.
            result.requestsTermination = false;
            return result;
        }

        private static string ResolveTargetId(Transform target)
        {
            if (target == null)
            {
                return null;
            }

            InteractableId marker = target.GetComponentInParent<InteractableId>();
            return marker != null && !string.IsNullOrEmpty(marker.Id) ? marker.Id : target.name;
        }

        private void Publish(TeleopInteractionResult result)
        {
            InteractionExecuted?.Invoke(result);
        }
    }
}
