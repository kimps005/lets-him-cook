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
            public readonly string BlinkStationId; // InteractableId — null이면 아래 BlinkAllBins를 본다
            public readonly bool BlinkAllBins;

            public Step(string message, System.Func<TutorialManager, bool> isDone, string blinkStationId, bool blinkAllBins = false)
            {
                Message = message;
                IsDone = isDone;
                BlinkStationId = blinkStationId;
                BlinkAllBins = blinkAllBins;
            }
        }

        private const float POLL_INTERVAL = 0.3f;
        private static readonly Color BLINK_COLOR = new Color(1f, 0.85f, 0.25f);

        // 단계 정의 (위에서부터 순서대로 진행). 완료 판정은 모두 월드 상태 관찰이다.
        private static readonly Step[] STEPS =
        {
            new Step("창고 선반에서 재료를 꺼내(F) 주방 재료 보관함에 넣어보세요",
                self => self.GetTotalBinCount() > self._binBaselineCount, null, true),

            new Step("생패티·베이컨은 그릴에 올려(F) 구워야 합니다",
                self => AnyItemStartsWith("Cooked_"), InteractionSystem.ID_GRILL),

            new Step("치즈·토마토 같은 재료는 도마에 올려(F) 썰어야 합니다",
                self => AnyItemStartsWith("Sliced_"), InteractionSystem.ID_CUTTING_BOARD),

            new Step("감자·치킨은 튀김기에 넣어(F) 튀겨야 합니다",
                self => AnyItemStartsWith("Fried_"), InteractionSystem.ID_FRYER),

            new Step("튀긴 감자는 히터로 옮긴 뒤(F), 히터에서 F를 눌러 포장하세요",
                self => AnyItemStartsWith("Packed_"), InteractionSystem.ID_HEATER),

            new Step("트레이를 꺼내(F) 배선대 자리에 놓고, E로 주문 번호를 입력하세요",
                self => AnyTrayNumbered(), InteractionSystem.ID_TRAY_STATION),

            new Step("완성한 음식을 트레이에 올리면(F) 서빙 준비 끝입니다",
                self => AnyTrayLoaded(), null),
        };

        private int _stepIndex = -1;      // -1 = 아직 시작 안 함, STEPS.Length = 완료
        private int _binBaselineCount;    // 1단계 시작 시점의 재료통 총 재고 (증가분으로 완료 판정)
        private float _pollTimer;
        private readonly List<GameObject> _blinkTargets = new List<GameObject>();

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
            UpdateHint();

            _pollTimer -= Time.deltaTime;
            if (_pollTimer > 0f)
            {
                return;
            }
            _pollTimer = POLL_INTERVAL;

            // 마감 후 안내가 튜토리얼보다 우선한다 — 장사가 끝난 뒤 할 일이 더 급하다
            if (TryShowClosingGuide())
            {
                return;
            }

            UpdateTutorial();
        }

        /// <summary>준비 시간(08~10시)에는 팝업 위에 [F8] 빨리 오픈 힌트를 작게 띄운다.</summary>
        private void UpdateHint()
        {
            bool isPreparation = TimeManager.Instance != null && TimeManager.Instance.Phase == DayPhase.Preparation;
            GuidePopupUI.SetHint(isPreparation ? "[F8] 준비를 마치고 바로 오픈하기" : null);
        }

        /// <summary>
        /// 마감 후 아직 재료를 신청하지 않았으면 안내를 띄우고 true를 반환한다.
        /// (같은 조건에서 키오스크도 스스로 깜빡인다 — SupplyKiosk.UpdateBlink)
        /// </summary>
        private bool TryShowClosingGuide()
        {
            bool needsSupplyOrder = TimeManager.Instance != null
                                    && TimeManager.Instance.Phase == DayPhase.Closed
                                    && SupplyKiosk.Instance != null
                                    && !SupplyKiosk.Instance.HasPendingOrder;
            if (!needsSupplyOrder)
            {
                return false;
            }

            ClearBlink(); // 튜토리얼 대상 강조는 거두고 키오스크에 시선을 몰아준다
            GuidePopupUI.SetGuide("내일 장사를 위해 깜빡이는 컴퓨터에서 재료를 신청하세요");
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
            GuidePopupUI.SetGuide(STEPS[index].Message);

            ClearBlink();
            if (STEPS[index].BlinkAllBins)
            {
                foreach (IngredientBin bin in FindObjectsByType<IngredientBin>(FindObjectsSortMode.None))
                {
                    AddBlink(bin.gameObject);
                }
                return;
            }

            InteractableId station = InteractableId.Find(STEPS[index].BlinkStationId);
            if (station != null)
            {
                AddBlink(station.gameObject);
            }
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

        /// <summary>이름이 접두사로 시작하는 아이템이 씬에 하나라도 있는지 — 가공 산출물 판정.</summary>
        private static bool AnyItemStartsWith(string namePrefix)
        {
            foreach (PickupableItem item in FindObjectsByType<PickupableItem>(FindObjectsSortMode.None))
            {
                if (item.name.StartsWith(namePrefix))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>주문 번호가 배정된 트레이가 하나라도 있는지.</summary>
        private static bool AnyTrayNumbered()
        {
            foreach (TrayOrderTag tag in FindObjectsByType<TrayOrderTag>(FindObjectsSortMode.None))
            {
                if (tag.Number != TrayOrderTag.NUMBER_NONE)
                {
                    return true;
                }
            }
            return false;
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
