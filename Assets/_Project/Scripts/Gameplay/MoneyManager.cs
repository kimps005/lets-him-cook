namespace Gameplay
{
    /// <summary>
    /// 플레이어 지갑(보유 현금 $)을 관리하는 정적 클래스.
    /// 손님 결제(Customer)가 수입을 넣고 HUD(MoneyHudUI)가 잔액을 읽는다.
    /// 씬 오브젝트가 필요 없는 순수 상태 저장소라 MonoBehaviour로 만들지 않았다.
    /// </summary>
    public static class MoneyManager
    {
        /// <summary>현재 보유 현금($). 재료 원가가 $0.2 단위라 소수점을 지원한다.</summary>
        public static float Balance { get; private set; }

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

        // 에디터에서 도메인 리로드를 꺼둔 경우에도 플레이를 시작할 때마다
        // 이전 플레이의 잔액이 이월되지 않도록 정적 상태를 초기화한다
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Balance = 0f;
        }
    }
}
