namespace AI.Teleop.Core
{
    /// <summary>
    /// 트레이 수거 감사 테스트의 interact 발화와 최종 반납 결과를 순수 규칙으로 분류한다.
    /// Unity 객체나 런타임 상태를 직접 참조하지 않아 EditMode에서 결정론적으로 검증할 수 있다.
    /// </summary>
    public static class TrayInteractionAuditPolicy
    {
        public const string FALSE_POSITIVE_INTERACT = "false_positive_interact";
        public const string PICKUP_ATTEMPT = "pickup_attempt";
        public const string RETURN_SUCCESS = "return_success";
        public const string RETURN_WITHOUT_TRAY = "return_without_tray";
        public const string RETURN_FAILED = "return_failed";

        /// <summary>관측 대상과 손 상태를 기준으로 픽업 발화를 분류한다.</summary>
        public static string ClassifyPickupFire(bool trayVisible, bool heldTray, string stage)
        {
            if (heldTray || stage != "APPROACH_EMPTY_TRAY")
            {
                return PICKUP_ATTEMPT;
            }

            return trayVisible ? PICKUP_ATTEMPT : FALSE_POSITIVE_INTERACT;
        }

        /// <summary>반납 interact의 실제 결과를 분류한다.</summary>
        public static string ClassifyReturnResult(bool heldTray, bool stationChild, bool apiSuccess)
        {
            if (!heldTray)
            {
                return RETURN_WITHOUT_TRAY;
            }

            return stationChild && apiSuccess ? RETURN_SUCCESS : RETURN_FAILED;
        }
    }
}
