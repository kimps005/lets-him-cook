using System.Collections.Generic;
using Scripts;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 1일차 조리 파이프라인 튜토리얼과 상시 안내(마감 후 재고 신청, 준비 시간 F8 힌트)를 담당한다.
    ///
    /// 설계 요지 — "관찰형" 단계 진행:
    /// 각 단계의 완료를 이벤트 구독이 아니라 월드 상태 폴링으로 판정한다. 조리 파이프라인의
    /// 스테이션(IngredientProcessor 등)에 완료 콜백을 심으려면 여러 파일을 고쳐야 하는데,
    /// 산출물의 이름 규약(Cooked_/Sliced_/Fried_/Packed_)만 보면 외부에서 같은 판정을 할 수 있다.
    /// 튜토리얼 때문에 조리 로직을 건드리지 않는다는 뜻이라, 결합도 면에서 이쪽이 낫다.
    /// 폴링은 0.3초 간격이고 대상 수가 수십 개라 비용은 무시할 수준이다.
    ///
    /// 현재 단계의 대상 설비는 BlinkHighlight로 깜빡여 어디로 가야 하는지 보여준다.
    /// </summary>
    public class TutorialManager : MonoBehaviour
    {
        /// <summary>튜토리얼 한 단계 — 안내 문구, 완료 판정, 깜빡일 대상.</summary>
        private readonly struct Step
        {
            public readonly string Message;
            public readonly System.Func<TutorialManager, bool> IsDone;
            public readonly System.Func<GameObject> ResolveBlinkTarget;

            public Step(string message, System.Func<TutorialManager, bool> isDone,
                System.Func<GameObject> resolveBlinkTarget = null)
            {
                Message = message;
                IsDone = isDone;
                ResolveBlinkTarget = resolveBlinkTarget;
            }
        }

        private const float POLL_INTERVAL = 0.3f;
        private static readonly Color BLINK_COLOR = new Color(1f, 0.85f, 0.25f);

        // 단계 정의 (위에서부터 순서대로 진행). 완료 판정은 모두 월드 상태 관찰이다.
        private static readonly Step[] STEPS =
        {
            new Step("창고 선반에서 재료를 꺼내(F) 주방 재료 보관함에 넣어보세요",
                self => self.GetTotalBinCount() > self._binBaselineCount,
                () => GameObject.Find("Storage")),

            new Step("생패티·베이컨은 그릴에 올려(F) 구워야 합니다",
                self => AnyItemStartsWith("Cooked_"),
                () => FindStation(InteractionSystem.ID_GRILL)),

            new Step("치즈·토마토·양파는 도마에 올려(F) 썰어야 합니다",
                self => AnyItemStartsWith("Sliced_SI_Food_Ingredients_Cheese",
                    "Sliced_SI_Food_Ingredients_Tomato", "Sliced_SI_Food_Ingredients_Onion"),
                () => FindStation(InteractionSystem.ID_CUTTING_BOARD)),

            new Step("감자는 먼저 도마에 올려(F) 썰어주세요",
                self => AnyItemStartsWith("Sliced_PotatoCut"),
                () => FindStation(InteractionSystem.ID_CUTTING_BOARD)),

            new Step("썬 감자를 튀김기에 넣어(F) 감자튀김을 만드세요",
                self => AnyItemStartsWith("Fried_PotatoFried"),
                () => FindStation(InteractionSystem.ID_FRYER)),

            new Step("튀긴 감자는 히터로 옮긴 뒤(F), 히터에서 F를 눌러 포장하세요",
                self => AnyItemStartsWith("Packed_Fries"),
                () => FindStation(InteractionSystem.ID_HEATER)),

            new Step("빈 컵을 음료 기계에 올리고(F) 콜라를 채우세요",
                self => AnyItemStartsWith("Filled_Cola"),
                () => FindStation(InteractionSystem.ID_SODA_DISPENSER)),

            new Step("트레이를 꺼내(F) 빈 자리에 놓고, 트레이를 조준해 E로 주문 번호를 직접 확정하세요",
                self => AnyTrayNumberSetByPlayer(),
                () => FindStation(InteractionSystem.ID_TRAY_STATION)),

            new Step("완성한 음식과 콜라를 트레이에 올리세요(F)",
                self => AnyTrayLoaded()),

            new Step("트레이를 들어 오른쪽 빨간 배선대에 올리면(F) AI 직원이 서빙해줍니다",
                self => IsTrayOnServingMat(),
                () => FindFirstObjectByType<ServingMat>()?.gameObject),
        };

        private int _stepIndex = -1;      // -1 = 아직 시작 안 함, STEPS.Length = 완료
        private int _binBaselineCount;    // 1단계 시작 시점의 재료통 총 재고 (증가분으로 완료 판정)
        private float _pollTimer;
        private readonly List<GameObject> _blinkTargets = new List<GameObject>();
        private bool _closingGuideShown;
        private bool _homeGuideShown;
        private bool _deliveryGuideShown;

        private void Start()
        {
            // 1일차에만 튜토리얼을 진행한다. 2일차 이후 이어하기로 들어오면 단계를 건너뛴다.
            if (TimeManager.Instance != null && TimeManager.Instance.Day == 1)
            {
                BeginStep(0);
            }
            else
            {
                _stepIndex = STEPS.Length;
            }
        }

        private void OnDestroy()
        {
            ClearBlink();
        }

        private void Update()
        {
            // 재료 신청 태블릿이 열려 있는 동안에는 안내 캔버스 전체를 숨겨 상품 카드와 버튼을 가리지 않는다.
            // 텍스트 상태는 유지하므로 태블릿을 닫으면 현재 튜토리얼 안내가 그대로 복구된다.
            bool supplyUiOpen = SupplyKiosk.Instance != null && SupplyKiosk.Instance.IsOrderUiOpen;
            GuidePopupUI.SetSuppressed(supplyUiOpen);
            if (supplyUiOpen)
            {
                return;
            }

            UpdateHint();

            _pollTimer -= Time.deltaTime;
            if (_pollTimer > 0f)
            {
                return;
            }
            _pollTimer = POLL_INTERVAL;

            // 다음 날 배달 상자와 마감 후 행동 안내가 조리 튜토리얼보다 우선한다.
            if (TryShowDeliveryGuide())
            {
                return;
            }

            if (TryShowClosingGuide())
            {
                return;
            }

            UpdateTutorial();
        }

        /// <summary>준비 시간(08~10시)에는 팝업 위에 [F8] 빨리 오픈 힌트를 작게 띄운다.</summary>
        private void UpdateHint()
        {
            Home_Entrance home = FindFirstObjectByType<Home_Entrance>();
            bool isInRoom = home != null && home.IsInRoom;
            bool isPreparation = !isInRoom && TimeManager.Instance != null
                                 && TimeManager.Instance.Phase == DayPhase.Preparation;
            bool tutorialActive = _stepIndex >= 0 && _stepIndex < STEPS.Length;

            if (tutorialActive && isPreparation)
            {
                GuidePopupUI.SetHint("[Tab] 레시피 확인  ·  [F8] 준비를 마치고 바로 오픈하기");
            }
            else if (tutorialActive && isInRoom)
            {
                GuidePopupUI.SetHint("[Tab] 가구 상점");
            }
            else if (tutorialActive)
            {
                GuidePopupUI.SetHint("[Tab] 레시피 확인");
            }
            else
            {
                GuidePopupUI.SetHint(isPreparation ? "[F8] 준비를 마치고 바로 오픈하기" : null);
            }
        }

        /// <summary>
        /// 마감 후에는 재료 신청을 먼저, 신청이 끝나면 귀가를 안내한다.
        /// </summary>
        private bool TryShowClosingGuide()
        {
            bool isClosed = TimeManager.Instance != null && TimeManager.Instance.Phase == DayPhase.Closed;
            if (!isClosed)
            {
                if (_closingGuideShown || _homeGuideShown)
                {
                    _closingGuideShown = false;
                    _homeGuideShown = false;
                    RestoreCurrentStepPresentation();
                }
                return false;
            }

            bool needsSupplyOrder = SupplyKiosk.Instance != null && !SupplyKiosk.Instance.HasPendingOrder;
            if (needsSupplyOrder)
            {
                if (!_closingGuideShown)
                {
                    _closingGuideShown = true;
                    _homeGuideShown = false;
                    ClearBlink();
                }
                GuidePopupUI.SetGuide("내일 장사를 위해 컴퓨터에서 재료를 신청하세요");
                return true;
            }

            Home_Entrance home = FindFirstObjectByType<Home_Entrance>();
            if (home != null && home.IsInRoom)
            {
                if (_closingGuideShown || _homeGuideShown)
                {
                    _closingGuideShown = false;
                    _homeGuideShown = false;
                    ClearBlink();
                }
                GuidePopupUI.SetGuide(null);
                return true;
            }

            if (!_homeGuideShown)
            {
                _closingGuideShown = false;
                _homeGuideShown = true;
                ClearBlink();
                if (home != null)
                {
                    AddBlink(home.gameObject);
                }
            }
            GuidePopupUI.SetGuide("오늘 영업을 마쳤습니다. 집으로 돌아가 하루를 마무리하세요");
            return true;
        }

        /// <summary>다음 날 도착한 상자를 창고에 입고할 때까지 강조하고 실제 F 흐름을 안내한다.</summary>
        private bool TryShowDeliveryGuide()
        {
            DeliveryBox box = FindFirstObjectByType<DeliveryBox>();
            Home_Entrance home = FindFirstObjectByType<Home_Entrance>();
            bool shouldShow = box != null && (home == null || !home.IsInRoom);
            if (!shouldShow)
            {
                if (_deliveryGuideShown)
                {
                    _deliveryGuideShown = false;
                    RestoreCurrentStepPresentation();
                }
                return false;
            }

            if (!_deliveryGuideShown)
            {
                _deliveryGuideShown = true;
                ClearBlink();
                AddBlink(box.gameObject);
            }
            GuidePopupUI.SetGuide("배달된 상자를 F로 들고 창고로 옮긴 뒤, 창고 앞에서 F를 눌러 입고하세요");
            return true;
        }

        /// <summary>현재 단계의 완료를 판정해 다음 단계로 넘긴다. 전 단계를 마치면 안내를 정리한다.</summary>
        private void UpdateTutorial()
        {
            if (_stepIndex < 0 || _stepIndex >= STEPS.Length)
            {
                GuidePopupUI.SetGuide(null);
                return;
            }

            if (!STEPS[_stepIndex].IsDone(this))
            {
                return;
            }

            int next = _stepIndex + 1;
            if (next >= STEPS.Length)
            {
                _stepIndex = STEPS.Length;
                ClearBlink();
                GuidePopupUI.SetGuide(null);
                ScreenToast.Show("튜토리얼 완료! 이제 손님 주문대로 만들어 서빙하세요");
                return;
            }

            BeginStep(next);
        }

        /// <summary>단계를 시작한다 — 안내 문구를 띄우고 대상 설비에 깜빡임을 건다.</summary>
        private void BeginStep(int index)
        {
            _stepIndex = index;
            _binBaselineCount = GetTotalBinCount(); // 1단계 완료 판정 기준(증가분)
            RestoreCurrentStepPresentation();
        }

        /// <summary>
        /// 현재 튜토리얼 단계의 문구와 강조 대상을 다시 표시한다.
        /// 재고 신청 안내가 끝난 뒤 돌아올 때 완료 판정 기준값은 건드리지 않는다.
        /// </summary>
        private void RestoreCurrentStepPresentation()
        {
            ClearBlink();
            if (_stepIndex < 0 || _stepIndex >= STEPS.Length)
            {
                GuidePopupUI.SetGuide(null);
                return;
            }

            Step step = STEPS[_stepIndex];
            GuidePopupUI.SetGuide(step.Message);

            GameObject blinkTarget = step.ResolveBlinkTarget?.Invoke();
            if (blinkTarget != null)
            {
                AddBlink(blinkTarget);
            }
        }

        /// <summary>상호작용 ID에 해당하는 설비 오브젝트를 단계 강조 대상으로 변환한다.</summary>
        private static GameObject FindStation(string stationId)
        {
            InteractableId station = InteractableId.Find(stationId);
            return station != null ? station.gameObject : null;
        }

        private void AddBlink(GameObject target)
        {
            if (BlinkHighlight.Apply(target, BLINK_COLOR) != null)
            {
                _blinkTargets.Add(target);
            }
        }

        /// <summary>걸어 둔 깜빡임을 모두 걷어내 원래 재질로 되돌린다.</summary>
        private void ClearBlink()
        {
            foreach (GameObject target in _blinkTargets)
            {
                BlinkHighlight.Remove(target); // 대상이 파괴됐으면 내부에서 무시한다
            }
            _blinkTargets.Clear();
        }

        // ─────────────────────── 완료 판정 (월드 상태 관찰) ───────────────────────

        /// <summary>주방 재료 보관함들의 총 재고 수.</summary>
        private int GetTotalBinCount()
        {
            int total = 0;
            foreach (IngredientBin bin in FindObjectsByType<IngredientBin>(FindObjectsSortMode.None))
            {
                total += bin.Count;
            }
            return total;
        }

        /// <summary>주어진 접두사 중 하나로 시작하는 아이템이 씬에 있는지 — 가공 산출물 판정.</summary>
        private static bool AnyItemStartsWith(params string[] namePrefixes)
        {
            foreach (PickupableItem item in FindObjectsByType<PickupableItem>(FindObjectsSortMode.None))
            {
                foreach (string prefix in namePrefixes)
                {
                    if (item.name.StartsWith(prefix))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>플레이어가 E로 번호를 직접 확정한 트레이가 하나라도 있는지.</summary>
        private static bool AnyTrayNumberSetByPlayer()
        {
            foreach (TrayOrderTag tag in FindObjectsByType<TrayOrderTag>(FindObjectsSortMode.None))
            {
                if (tag.WasNumberSetByPlayer)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>오른쪽 빨간 배선대에 트레이가 올라갔는지.</summary>
        private static bool IsTrayOnServingMat()
        {
            ServingMat servingMat = FindFirstObjectByType<ServingMat>();
            return servingMat != null && servingMat.CurrentTray != null;
        }

        /// <summary>음식이 올라간 트레이가 하나라도 있는지.</summary>
        private static bool AnyTrayLoaded()
        {
            foreach (ServingTray tray in FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                if (tray.HasLoadedItems)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
