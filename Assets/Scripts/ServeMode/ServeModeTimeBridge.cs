using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 본편 TimeManager를 "수정 없이" 서빙 모드에서 제어하기 위한 리플렉션 브리지.
    /// 팀 원칙(기존 코드 무수정)에 따라 TimeManager에 메서드를 추가하는 대신,
    /// private 상태(백킹 필드/이벤트)에 ServeModeReflection으로 접근해 점프를 수행한다.
    /// 주의: TimeManager의 프로퍼티/이벤트 이름이 바뀌면 여기가 깨진다 — 실패 시 명확한 에러 로그를 남긴다.
    /// </summary>
    public static class ServeModeTimeBridge
    {
        private const float OPEN_HOUR = 10f; // TimeManager의 OPEN_HOUR와 동일 (기획 상수)

        /// <summary>
        /// 준비 단계면 즉시 10:00 영업 시작으로, 마감 상태면 다음날 10:00으로 점프한다.
        /// 본편 취침 절차(정산·자동 저장)는 수행하지 않는다 — 수집 플레이가 세이브를 오염시키지 않게 격리.
        /// </summary>
        public static void JumpToOpen()
        {
            TimeManager tm = TimeManager.Instance;
            if (tm == null)
            {
                Debug.LogWarning("[ServeModeTimeBridge] TimeManager가 씬에 없습니다.");
                return;
            }

            try
            {
                // 마감 상태면 먼저 다음날로 날짜를 넘긴다 (통계 리셋 포함, 저장은 하지 않음)
                if (tm.Phase == DayPhase.Closed)
                {
                    ServeModeReflection.SetAutoProperty(tm, "Day", tm.Day + 1);
                    ServeModeReflection.SetField(tm, "_lastOrderNotified", false);
                    DailyStats.ResetDay();
                    ServeModeReflection.RaiseEvent(tm, "DayStarted"); // 스포너의 잔여 손님 정리 등이 구독
                }

                // 준비 단계(또는 방금 넘긴 다음날)를 건너뛰고 곧바로 영업 시작
                if (tm.Phase != DayPhase.Open)
                {
                    ServeModeReflection.SetAutoProperty(tm, "CurrentHour", OPEN_HOUR);
                    ServeModeReflection.SetAutoProperty(tm, "Phase", DayPhase.Open);
                    Debug.Log($"[ServeModeTimeBridge] (서빙 모드) {tm.Day}일차 10:00 영업 시작으로 점프");
                    ServeModeReflection.RaiseEvent(tm, "BusinessOpened"); // OPEN 안내 표시 등이 구독
                }
            }
            catch (System.Exception e)
            {
                // TimeManager 내부 구조가 바뀐 경우 — 어떤 이름을 못 찾았는지 그대로 알려준다
                Debug.LogError($"[ServeModeTimeBridge] TimeManager 제어 실패 (내부 구조 변경 가능성): {e.Message}");
            }
        }
    }
}
