using System.Collections.Generic;
using Data;

namespace Gameplay
{
    /// <summary>
    /// 데모 버전의 일차별 메뉴 해금표.
    /// 손님 주문(Customer)과 레시피 북(RecipeBookUI)이 공유하는 단일 기준이다.
    /// 시간 시스템이 없으면 모두 해금으로 폴백한다 (상시 영업 폴백과 동일 규약).
    /// </summary>
    public static class MenuUnlocks
    {
        // menuId → 해금 일차. 미등록 메뉴(감자튀김/콜라 등)는 처음부터 해금.
        private static readonly Dictionary<string, int> UNLOCK_DAYS = new Dictionary<string, int>
        {
            { "burger", 1 }, { "burger_cheese", 1 },
            { "burger_onion", 2 }, { "burger_bacon", 2 },
            { "burger_classic", 3 }, { "burger_allinone", 3 },
            { "chicken", 5 }, { "burger_shrimp", 6 },
            { "cookie", 7 }, { "brownie", 8 },
        };

        /// <summary>이 메뉴의 해금 일차를 반환한다 (해금표에 없으면 1일차 = 상시).</summary>
        public static int GetUnlockDay(MenuItemData menu)
        {
            return menu != null && UNLOCK_DAYS.TryGetValue(menu.menuId, out int unlockDay) ? unlockDay : 1;
        }

        /// <summary>이 메뉴가 현재 일차에 해금되어 있는지 판정한다.</summary>
        public static bool IsUnlocked(MenuItemData menu)
        {
            if (menu == null)
            {
                return false;
            }
            if (!UNLOCK_DAYS.TryGetValue(menu.menuId, out int unlockDay))
            {
                return true; // 해금표에 없는 메뉴는 상시 판매
            }
            if (TimeManager.Instance == null)
            {
                return true; // 시간 시스템이 없는 씬에서는 전부 해금
            }
            return TimeManager.Instance.Day >= unlockDay;
        }
    }
}
