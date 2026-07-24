using Scripts;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 플레이어의 기존 F 상호작용을 다시 실행하지 않고, 프레임 전후의 손 상태를 비교해
    /// 텔레옵 데이터 형식의 상호작용 결과로 변환한다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class TeleopPlayerInteractionObserver : MonoBehaviour
    {
        private const string RESULT_SUCCESS = "success";
        private const string REASON_NO_STATE_CHANGE = "player_interaction_no_state_change";

        private Actor _actor;
        private ServingMat _servingMat;
        private TrayStation _trayStation;
        private PickupableItem _heldAtPreviousFrame;
        private bool _heldTrayWasLoadedAtPreviousFrame;
        private PickupableItem _pendingHeldBefore;
        private PickupableItem _pendingHeldAfter;
        private TeleopInteractionResult _pendingResult;
        private bool _hasPendingResult;
        private bool _isObserving;

        /// <summary>현재 플레이어의 손 상태를 기준점으로 삼아 상호작용 관찰을 시작한다.</summary>
        public bool TryBegin(
            Actor actor,
            ServingMat servingMat,
            TrayStation trayStation,
            out string error)
        {
            if (actor == null)
            {
                error = "플레이어 Actor 참조가 없습니다.";
                return false;
            }

            _actor = actor;
            _servingMat = servingMat;
            _trayStation = trayStation;
            _heldAtPreviousFrame = _actor.HeldItem;
            _heldTrayWasLoadedAtPreviousFrame =
                IsLoadedTray(_heldAtPreviousFrame);
            _hasPendingResult = false;
            _isObserving = true;
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 마지막 10Hz 소비 이후 관찰된 F 상호작용 하나를 반환한다.
        /// 원시 입력도 한 틱당 단일 interact edge이므로 같은 구간의 최신 결과만 보존한다.
        /// </summary>
        public bool TryConsume(
            out TeleopInteractionResult result,
            out PickupableItem heldBefore,
            out PickupableItem heldAfter)
        {
            if (!_hasPendingResult)
            {
                result = default;
                heldBefore = null;
                heldAfter = null;
                return false;
            }

            result = _pendingResult;
            heldBefore = _pendingHeldBefore;
            heldAfter = _pendingHeldAfter;
            _hasPendingResult = false;
            return true;
        }

        /// <summary>관찰 상태와 소비되지 않은 결과를 초기화한다.</summary>
        public void End()
        {
            _isObserving = false;
            _hasPendingResult = false;
            _heldAtPreviousFrame = null;
            _pendingHeldBefore = null;
            _pendingHeldAfter = null;
        }

        private void Update()
        {
            if (!_isObserving || _actor == null)
            {
                return;
            }

            PickupableItem heldAfter = _actor.HeldItem;
            if (Input.GetKeyDown(KeyCode.F))
            {
                _pendingHeldBefore = _heldAtPreviousFrame;
                _pendingHeldAfter = heldAfter;
                _pendingResult = ClassifyInteraction(
                    _pendingHeldBefore,
                    _pendingHeldAfter,
                    _heldTrayWasLoadedAtPreviousFrame);
                _hasPendingResult = true;
            }

            // 숫자 키·마우스 휠로 손 아이템이 바뀌는 경우도 다음 F의 정확한 이전 상태로 반영한다.
            _heldAtPreviousFrame = heldAfter;
            _heldTrayWasLoadedAtPreviousFrame = IsLoadedTray(heldAfter);
        }

        private TeleopInteractionResult ClassifyInteraction(
            PickupableItem heldBefore,
            PickupableItem heldAfter,
            bool heldTrayWasLoaded)
        {
            if (heldBefore == null)
            {
                return CreateResult(
                    TeleopInteractionKind.Pickup,
                    heldAfter != null,
                    "pickupable_item",
                    heldAfter);
            }

            ServingTray tray = heldBefore.GetComponent<ServingTray>();
            if (tray == null)
            {
                return CreateResult(
                    TeleopInteractionKind.Place,
                    heldAfter != heldBefore,
                    "world_surface",
                    heldBefore);
            }

            if (IsTrayOnServingMat(tray))
            {
                return CreateResult(
                    TeleopInteractionKind.Place,
                    heldAfter == null,
                    "serving_mat",
                    _servingMat);
            }

            if (IsTrayAtStation(tray))
            {
                return CreateResult(
                    TeleopInteractionKind.ReturnTray,
                    heldAfter == null,
                    "tray_station",
                    _trayStation);
            }

            TeleopInteractionKind kind = heldTrayWasLoaded
                ? TeleopInteractionKind.Serve
                : TeleopInteractionKind.ReturnTray;
            string targetType = heldTrayWasLoaded ? "customer" : "tray_station";
            return CreateResult(
                kind,
                heldAfter == null,
                targetType,
                heldBefore);
        }

        private bool IsTrayOnServingMat(ServingTray tray)
        {
            return _servingMat != null && _servingMat.CurrentTray == tray;
        }

        private bool IsTrayAtStation(ServingTray tray)
        {
            return _trayStation != null &&
                   tray != null &&
                   tray.transform.IsChildOf(_trayStation.transform);
        }

        private static bool IsLoadedTray(PickupableItem item)
        {
            ServingTray tray = item != null ? item.GetComponent<ServingTray>() : null;
            if (tray == null)
            {
                return false;
            }

            try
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
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning(
                    "[TeleopPlayerInteractionObserver] 트레이 적재 상태 확인 실패: " +
                    exception.Message,
                    tray);
            }

            return false;
        }

        private static TeleopInteractionResult CreateResult(
            TeleopInteractionKind kind,
            bool success,
            string targetType,
            Component target)
        {
            string branchResult = success ? RESULT_SUCCESS : REASON_NO_STATE_CHANGE;
            var result = new TeleopInteractionResult
            {
                requested = true,
                fired = true,
                success = success,
                kind = kind,
                failReason = success ? string.Empty : REASON_NO_STATE_CHANGE,
                targetType = targetType,
                targetId = ResolveTargetId(target),
                requestsTermination = false,
            };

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

            return result;
        }

        private static string ResolveTargetId(Component target)
        {
            if (target == null)
            {
                return string.Empty;
            }

            InteractableId marker = target.GetComponentInParent<InteractableId>();
            return marker != null && !string.IsNullOrWhiteSpace(marker.Id)
                ? marker.Id
                : target.name;
        }
    }
}
