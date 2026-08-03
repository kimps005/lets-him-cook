namespace Gameplay
{
    /// <summary>
    /// 플레이어 지갑(보유 현금 $)을 관리하는 정적 클래스.
    /// 손님 결제(Customer)가 수입을 넣고 HUD(MoneyHudUI)가 잔액을 읽는다.
    /// 씬 오브젝트가 필요 없는 순수 상태 저장소라 MonoBehaviour로 만들지 않았다.
    /// </summary>
    public static class MoneyManager
    {
        /// <summary>
        /// 게임 시작 시 들고 시작하는 종잣돈($).
        /// 1일차부터 일세($10)와 직원 일급이 빠져나가므로, 첫날 재료를 보충할 최소 여유를 준다.
        /// </summary>
        public const float STARTING_BALANCE = 50f;

        /// <summary>현재 보유 현금($). 재료 원가가 $0.3 단위라 소수점을 지원한다.</summary>
        public static float Balance { get; private set; } = STARTING_BALANCE;

        /// <summary>수입을 더한다. 0 이하 금액은 무시한다.</summary>
        public static void Add(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }
            Balance += amount;
        }

        /// <summary>
        /// 지출을 시도한다 — 잔액이 충분하면 차감하고 true, 부족하면 차감 없이 false.
        /// (재료 신청 결제 등 호출부가 실패 시 사용자에게 안내한다)
        /// </summary>
        public static bool TrySpend(float amount)
        {
            if (amount <= 0f)
            {
                return true;
            }
            if (Balance < amount)
            {
                return false;
            }
            Balance -= amount;
            return true;
        }

        /// <summary>
        /// 잔액과 무관하게 무조건 차감한다 — 모자라면 잔액이 마이너스가 된다.
        /// 고정 지출(일세·직원 일급)처럼 "돈이 없다고 안 낼 수는 없는" 항목 전용이다.
        /// 선택적 지출(재료 신청 등)은 반드시 TrySpend를 쓴다.
        /// </summary>
        public static void ForceSpend(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }
            Balance -= amount;
        }

        /// <summary>
        /// 저장된 잔액을 그대로 복원한다 (세이브 로드 전용).
        /// 수입/지출 규칙을 우회하므로 SaveManager 복원 경로 외에서는 쓰지 않는다.
        /// </summary>
        public static void RestoreBalance(float balance)
        {
            Balance = balance;
        }

        // 에디터에서 도메인 리로드를 꺼둔 경우에도 플레이를 시작할 때마다
        // 이전 플레이의 잔액이 이월되지 않도록 정적 상태를 초기화한다
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Balance = STARTING_BALANCE;
        }
    }
}
