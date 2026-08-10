namespace Gameplay
{
    /// <summary>
    /// 오늘 하루의 영업 통계(온 손님 수·성공/실패 주문 수·매출)를 집계하는 정적 클래스.
    /// 손님 스폰(CustomerSpawner)·주문 확정(OrderManager)·결제(Customer)가 값을 올리고,
    /// 취침 정산서(Home_Entrance)가 읽은 뒤 다음날로 넘어갈 때(TimeManager.SleepToNextDay) 리셋된다.
    /// MoneyManager와 같은 이유로, 씬 오브젝트가 필요 없는 순수 상태 저장소라 static으로 둔다.
    /// </summary>
    public static class DailyStats
    {
        /// <summary>오늘 가게에 온 손님 수 (만석 대기 포함, 스폰 기준).</summary>
        public static int CustomerCount { get; private set; }

        /// <summary>오늘 성공(전달 완료)한 주문 수.</summary>
        public static int CompletedOrderCount { get; private set; }

        /// <summary>오늘 실패(인내심 소진 등으로 취소)한 주문 수.</summary>
        public static int FailedOrderCount { get; private set; }

        /// <summary>오늘 벌어들인 매출($).</summary>
        public static float Revenue { get; private set; }

        /// <summary>
        /// 오늘 아침을 시작할 때의 보유 현금($) — 전날에서 이월된 잔액.
        /// 정산서가 "시작 잔액 + 매출 - 지출 = 잔액" 뺄셈 열을 실제로 맞추기 위해 필요하다.
        /// </summary>
        public static float StartBalance { get; private set; }

        public static void AddCustomer()
        {
            CustomerCount++;
        }

        public static void AddCompletedOrder()
        {
            CompletedOrderCount++;
        }

        public static void AddFailedOrder()
        {
            FailedOrderCount++;
        }

        /// <summary>매출을 더한다. 0 이하 금액은 무시한다 (MoneyManager.Add와 동일 규약).</summary>
        public static void AddRevenue(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }
            Revenue += amount;
        }

        /// <summary>
        /// 새 하루를 시작하며 모든 집계를 0으로 되돌리고, 그 시점의 잔액을 이월 잔액으로 기록한다.
        /// (취침 정산은 일급·일세를 차감한 "뒤에" 이 함수를 부르므로 다음날 시작 잔액이 정확히 잡힌다)
        /// </summary>
        public static void ResetDay()
        {
            CustomerCount = 0;
            CompletedOrderCount = 0;
            FailedOrderCount = 0;
            Revenue = 0f;
            StartBalance = MoneyManager.Balance;
        }

        // 에디터에서 도메인 리로드를 꺼둔 경우에도 플레이를 시작할 때마다
        // 이전 플레이의 집계가 이월되지 않도록 정적 상태를 초기화한다 (MoneyManager와 동일)
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            ResetDay();
        }
    }
}
