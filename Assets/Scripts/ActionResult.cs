using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 상호작용 액션 1회의 결과 — 성공 여부와 실패 사유(snake_case)를 담는다.
    /// 이 반환값은 AI 직원의 재계획과 학습 데이터 라벨의 원천이므로 void 반환을 금지하고,
    /// 실패 사유는 반드시 아래 상수 중 하나를 사용해 라벨 일관성을 유지한다.
    /// </summary>
    public struct ActionResult
    {
        // ─── 실패 사유 상수 (학습 라벨 일관성을 위해 호출부의 문자열 하드코딩 금지) ───
        public const string REASON_NOT_FOUND = "not_found";                       // 미등록 ID / 반경 내 대상 없음
        public const string REASON_TOO_FAR = "too_far";                           // 상호작용 반경(1.5m) 밖
        public const string REASON_HANDS_FULL = "hands_full";                     // 손(인벤토리)이 가득 참
        public const string REASON_HAND_EMPTY = "hand_empty";                     // 빈손 (들고 있어야 하는 액션)
        public const string REASON_WRONG_ITEM = "wrong_item";                     // 든 아이템이 대상/요청과 불일치
        public const string REASON_STATION_FULL = "station_full";                 // 가공대 동시 처리 용량 초과
        public const string REASON_OUTPUT_FULL = "output_full";                   // 결과물 선반 가득 (히터 포장)
        public const string REASON_OCCUPIED = "occupied";                         // 완성품 미수거로 자리 점유 중
        public const string REASON_BIN_FULL = "bin_full";                         // 재료통 가득
        public const string REASON_BIN_EMPTY = "bin_empty";                       // 재료통 빔
        public const string REASON_TRAY_FULL = "tray_full";                       // 트레이 슬롯(3) 가득
        public const string REASON_NOT_FOOD = "not_food";                         // 완성 음식이 아니라 트레이 적재 불가
        public const string REASON_NOT_A_TRAY = "not_a_tray";                     // 트레이를 들고 있지 않음
        public const string REASON_NO_CUSTOMER = "no_customer";                   // 반경 내 주문 일치 대기 손님 없음
        public const string REASON_STACK_EMPTY = "stack_empty";                   // 트레이 모음이 빔
        public const string REASON_SPOTS_FULL = "spots_full";                     // 트레이 배치 자리(3) 가득
        public const string REASON_NOT_INGREDIENT = "not_ingredient";             // 버거 재료가 아님
        public const string REASON_INGREDIENT_NOT_CUT = "ingredient_not_cut";     // 썰지 않은 재료 (도마 필요)
        public const string REASON_INGREDIENT_NOT_COOKED = "ingredient_not_cooked"; // 굽지 않은 재료 (그릴 필요)
        public const string REASON_NOTHING_TO_PROCESS = "nothing_to_process";     // 가공대에 올려진 재료 없음
        public const string REASON_UNKNOWN_ACTION = "unknown_action";             // 정의되지 않은 액션 이름
        public const string REASON_COOLDOWN = "cooldown";                         // interact 발화 후 쿨다운 중 (ai_prd.md §4.4)

        /// <summary>액션 성공 여부.</summary>
        public bool Success;

        /// <summary>실패 시 위 상수 중 하나, 성공 시 null.</summary>
        public string FailReason;

        /// <summary>부가 설명 — 실패 시 "무엇이 부족한지"(재계획 단서), 성공 시 결과 요약.</summary>
        public string Detail;

        /// <summary>판정에 사용된 대상 — AI 시선 연출(FaceTarget)용. 데이터 판정에는 쓰이지 않는다.</summary>
        public Transform Target;

        /// <summary>성공 결과를 만든다.</summary>
        public static ActionResult Ok(string detail = null, Transform target = null)
        {
            return new ActionResult { Success = true, Detail = detail, Target = target };
        }

        /// <summary>실패 결과를 만든다. 사유는 반드시 REASON_ 상수를 사용한다.</summary>
        public static ActionResult Fail(string reason, string detail = null, Transform target = null)
        {
            return new ActionResult { Success = false, FailReason = reason, Detail = detail, Target = target };
        }

        public override string ToString()
        {
            string body = Success ? "OK" : "FAIL(" + FailReason + ")";
            return string.IsNullOrEmpty(Detail) ? body : body + " — " + Detail;
        }
    }
}
