using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 게임 진행도(며칠차 / 현재 시각 / 하루 단계)를 저장·복원하는 세이브 시스템.
    ///
    /// 설계 의도:
    /// - MonoBehaviour 가 아닌 순수 static 클래스다. 세이브는 씬에 종속되지 않는
    ///   "앱 전역 서비스"이며, 인스턴스를 씬에 배치하면 씬 파일(특히 Maps)을 건드리게 되므로
    ///   의도적으로 static 으로 둔다.
    /// - 저장 매체는 PlayerPrefs. 진행도가 정수/실수 3개뿐이라 JSON 직렬화 인프라를 도입할
    ///   필요가 없다. (설정값도 이미 PlayerPrefs 를 쓰고 있어 규약이 일관된다.)
    /// - <see cref="PendingLoad"/> 는 "이어하기로 진입했는가"를 씬 전환 너머로 전달하는
    ///   신호다. static 변수는 씬을 바꿔도 앱이 실행되는 동안 값이 유지되므로,
    ///   MainMenu 에서 켜두면 다음 씬에서 새로 생성된 TimeManager 가 이를 읽고 스스로 복원한다.
    ///   → 덕분에 Maps 씬에 복원용 오브젝트를 넣지 않아도 된다(씬 파일 미접촉).
    /// </summary>
    public static class SaveManager
    {
        // PlayerPrefs 키 (오타로 인한 키 불일치를 막기 위해 상수로 격리)
        private const string KEY_HAS_SAVE = "Save_HasProgress"; // 1이면 세이브 존재
        private const string KEY_DAY = "Save_Day";
        private const string KEY_HOUR = "Save_Hour";
        private const string KEY_PHASE = "Save_Phase"; // DayPhase 를 int 로 캐스팅해 저장

        /// <summary>
        /// 이어하기(Continue)로 게임에 진입했는지 여부.
        /// MainMenu 의 이어하기 버튼이 true 로 켜고, 복원을 마친 TimeManager 가 다시 false 로 끈다.
        /// (씬 전환 사이에도 유지되어야 하므로 static)
        /// </summary>
        public static bool PendingLoad { get; set; }

        /// <summary>저장된 진행도가 존재하는지. 이어하기 버튼 활성화 판단에 쓴다.</summary>
        public static bool HasSave()
        {
            return PlayerPrefs.GetInt(KEY_HAS_SAVE, 0) == 1;
        }

        /// <summary>
        /// 현재 진행 중인 게임 상태를 저장한다.
        /// 인게임 세팅 패널의 "저장하기" 버튼이 호출할 진입점.
        /// TimeManager 가 아직 없으면(씬 미로드 등) 아무것도 하지 않고 false 를 돌려준다(방어적 처리).
        /// </summary>
        /// <returns>저장에 성공했으면 true.</returns>
        public static bool SaveCurrentProgress()
        {
            var tm = TimeManager.Instance;
            if (tm == null)
            {
                Debug.LogWarning("[SaveManager] TimeManager 가 없어 저장을 건너뜁니다.");
                return false;
            }

            PlayerPrefs.SetInt(KEY_DAY, tm.Day);
            PlayerPrefs.SetFloat(KEY_HOUR, tm.CurrentHour);
            PlayerPrefs.SetInt(KEY_PHASE, (int)tm.Phase);
            PlayerPrefs.SetInt(KEY_HAS_SAVE, 1);
            PlayerPrefs.Save();

            Debug.Log($"[SaveManager] 저장 완료 — {tm.Day}일차 {tm.GetClockText()} ({tm.Phase})");
            return true;
        }

        /// <summary>
        /// 저장된 진행도를 읽어온다. TimeManager 가 복원 시 호출한다.
        /// </summary>
        /// <returns>세이브가 있으면 true 와 함께 out 값들이 채워진다. 없으면 false.</returns>
        public static bool TryGetSavedProgress(out int day, out float hour, out int phase)
        {
            if (!HasSave())
            {
                day = 1;
                hour = 0f;
                phase = 0;
                return false;
            }

            day = PlayerPrefs.GetInt(KEY_DAY, 1);
            hour = PlayerPrefs.GetFloat(KEY_HOUR, 8f);
            phase = PlayerPrefs.GetInt(KEY_PHASE, 0);
            return true;
        }

        /// <summary>세이브를 삭제한다. (필요 시 "새 게임"에서 초기화용으로 사용)</summary>
        public static void DeleteSave()
        {
            PlayerPrefs.DeleteKey(KEY_HAS_SAVE);
            PlayerPrefs.DeleteKey(KEY_DAY);
            PlayerPrefs.DeleteKey(KEY_HOUR);
            PlayerPrefs.DeleteKey(KEY_PHASE);
            PlayerPrefs.Save();
            Debug.Log("[SaveManager] 세이브 삭제됨");
        }
    }
}
