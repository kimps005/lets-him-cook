using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 게임 진행도(며칠차 / 현재 시각 / 하루 단계)를 슬롯 4개에 저장·복원하는 세이브 시스템.
    ///
    /// 설계 의도:
    /// - MonoBehaviour 가 아닌 순수 static 클래스다. 세이브는 씬에 종속되지 않는
    ///   "앱 전역 서비스"이며, 인스턴스를 씬에 배치하면 씬 파일(특히 Maps)을 건드리게 되므로
    ///   의도적으로 static 으로 둔다.
    /// - 저장 매체는 PlayerPrefs. 슬롯당 진행도가 정수/실수 3개뿐이라 JSON 직렬화 인프라를
    ///   도입할 필요가 없다. 슬롯 구분은 키 이름에 슬롯 번호를 끼워 넣는 방식으로 한다.
    /// - <see cref="PendingLoad"/>/<see cref="PendingSlot"/> 은 "어느 슬롯으로 이어하기 했는가"를
    ///   씬 전환 너머로 전달하는 신호다. static 변수는 씬을 바꿔도 앱이 실행되는 동안 값이
    ///   유지되므로, MainMenu 에서 켜두면 다음 씬의 TimeManager 가 이를 읽고 스스로 복원한다.
    ///   → 덕분에 Maps 씬에 복원용 오브젝트를 넣지 않아도 된다(씬 파일 미접촉).
    /// </summary>
    public static class SaveManager
    {
        /// <summary>세이브 슬롯 개수. 슬롯 UI 와 키 생성 양쪽에서 이 값을 기준으로 삼는다.</summary>
        public const int SLOT_COUNT = 4;

        // PlayerPrefs 키 접두사 (오타로 인한 키 불일치를 막기 위해 상수로 격리)
        // 실제 키는 "Save_Slot{n}_..." 형태로 슬롯별로 분리된다.
        private const string KEY_HAS_SAVE = "_HasProgress"; // 1이면 세이브 존재
        private const string KEY_DAY = "_Day";
        private const string KEY_HOUR = "_Hour";
        private const string KEY_PHASE = "_Phase"; // DayPhase 를 int 로 캐스팅해 저장
        private const string KEY_MONEY = "_Money"; // 보유 현금($)
        private const string KEY_ROOM = "_Room";   // 내 방 상태(벽 색 + 가구 배치) JSON

        /// <summary>
        /// 이어하기(Continue)로 게임에 진입했는지 여부.
        /// MainMenu 의 슬롯 선택이 true 로 켜고, 복원을 마친 TimeManager 가 다시 false 로 끈다.
        /// (씬 전환 사이에도 유지되어야 하므로 static)
        /// </summary>
        public static bool PendingLoad { get; set; }

        /// <summary>
        /// 지금 플레이 중인 판이 묶인 슬롯 번호(0~3). -1 이면 미배정.
        /// - 이어하기: 선택한 슬롯이 그대로 배정된다 (복원 대상이자 이후 저장 대상).
        /// - 새 게임: -1 로 시작하고, 첫 저장 때 첫 빈 슬롯이 자동 배정된다.
        /// </summary>
        public static int CurrentSlot { get; set; } = -1;

        /// <summary>슬롯 번호가 유효 범위(0~SLOT_COUNT-1)인지 검사한다.</summary>
        private static bool IsValidSlot(int slot)
        {
            return slot >= 0 && slot < SLOT_COUNT;
        }

        /// <summary>슬롯별 PlayerPrefs 키를 만든다. (예: slot 0 → "Save_Slot0_Day")</summary>
        private static string Key(int slot, string suffix)
        {
            return "Save_Slot" + slot + suffix;
        }

        /// <summary>해당 슬롯에 저장된 진행도가 존재하는지.</summary>
        public static bool HasSave(int slot)
        {
            if (!IsValidSlot(slot)) return false;
            return PlayerPrefs.GetInt(Key(slot, KEY_HAS_SAVE), 0) == 1;
        }

        /// <summary>슬롯 중 하나라도 세이브가 있는지. 이어하기 버튼 활성화 판단에 쓴다.</summary>
        public static bool AnySave()
        {
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                if (HasSave(i)) return true;
            }
            return false;
        }

        /// <summary>
        /// 현재 판을 자기 슬롯(CurrentSlot)에 저장한다. 인게임 "저장하기" 버튼의 진입점.
        /// 새 게임이라 슬롯이 미배정(-1)이면 첫 빈 슬롯을 찾아 배정한 뒤 저장한다.
        /// </summary>
        /// <returns>저장에 성공했으면 true. (빈 슬롯이 없거나 TimeManager 부재 시 false)</returns>
        public static bool SaveCurrentGame()
        {
            // 새 게임 첫 저장: 첫 빈 슬롯 자동 배정 (기존 세이브는 절대 덮어쓰지 않음)
            if (!IsValidSlot(CurrentSlot))
            {
                for (int i = 0; i < SLOT_COUNT; i++)
                {
                    if (!HasSave(i))
                    {
                        CurrentSlot = i;
                        break;
                    }
                }

                if (!IsValidSlot(CurrentSlot))
                {
                    Debug.LogWarning("[SaveManager] 빈 슬롯이 없어 저장할 수 없습니다.");
                    return false;
                }
            }

            return SaveToSlot(CurrentSlot);
        }

        /// <summary>
        /// 현재 진행 중인 게임 상태를 지정 슬롯에 저장한다.
        /// TimeManager 가 아직 없으면(씬 미로드 등) 아무것도 하지 않고 false 를 돌려준다(방어적 처리).
        /// </summary>
        /// <returns>저장에 성공했으면 true.</returns>
        public static bool SaveToSlot(int slot)
        {
            if (!IsValidSlot(slot))
            {
                Debug.LogWarning($"[SaveManager] 잘못된 슬롯 번호({slot}) — 저장을 건너뜁니다.");
                return false;
            }

            var tm = TimeManager.Instance;
            if (tm == null)
            {
                Debug.LogWarning("[SaveManager] TimeManager 가 없어 저장을 건너뜁니다.");
                return false;
            }

            PlayerPrefs.SetInt(Key(slot, KEY_DAY), tm.Day);
            PlayerPrefs.SetFloat(Key(slot, KEY_HOUR), tm.CurrentHour);
            PlayerPrefs.SetInt(Key(slot, KEY_PHASE), (int)tm.Phase);
            PlayerPrefs.SetFloat(Key(slot, KEY_MONEY), MoneyManager.Balance);

            // 방 꾸미기 상태 — 방(RoomDecor)이 없는 씬에서 저장할 수도 있으므로 있을 때만 기록한다.
            // (기존 값을 지우지 않는다 — 다른 씬에서 저장했다고 방이 초기화되면 안 된다)
            var decor = Object.FindFirstObjectByType<RoomDecor>();
            if (decor != null)
            {
                PlayerPrefs.SetString(Key(slot, KEY_ROOM), decor.CaptureStateJson());
            }

            PlayerPrefs.SetInt(Key(slot, KEY_HAS_SAVE), 1);
            PlayerPrefs.Save();

            Debug.Log($"[SaveManager] 슬롯 {slot + 1} 저장 완료 — {tm.Day}일차 {tm.GetClockText()} ({tm.Phase}), 잔액 ${MoneyManager.Balance:0.##}");
            return true;
        }

        /// <summary>
        /// 지정 슬롯의 진행도를 읽어온다. TimeManager 가 복원 시, 슬롯 UI 가 라벨 표시 시 호출한다.
        /// </summary>
        /// <returns>세이브가 있으면 true 와 함께 out 값들이 채워진다. 없으면 false.</returns>
        public static bool TryGetSavedProgress(int slot, out int day, out float hour, out int phase)
        {
            if (!HasSave(slot))
            {
                day = 1;
                hour = 8f;
                phase = 0;
                return false;
            }

            day = PlayerPrefs.GetInt(Key(slot, KEY_DAY), 1);
            hour = PlayerPrefs.GetFloat(Key(slot, KEY_HOUR), 8f);
            phase = PlayerPrefs.GetInt(Key(slot, KEY_PHASE), 0);
            return true;
        }

        /// <summary>
        /// 지정 슬롯에 저장된 보유 현금을 돌려준다. 세이브가 없으면 시작 종잣돈을 돌려준다.
        /// (TimeManager 가 진행도를 복원할 때 함께 호출한다)
        /// </summary>
        public static float GetSavedMoney(int slot)
        {
            if (!HasSave(slot))
            {
                return MoneyManager.STARTING_BALANCE;
            }
            return PlayerPrefs.GetFloat(Key(slot, KEY_MONEY), MoneyManager.STARTING_BALANCE);
        }

        /// <summary>
        /// 지정 슬롯의 방 상태 JSON을 돌려준다. 없으면 빈 문자열.
        /// (RoomDecor 가 방을 되살릴 때 호출한다)
        /// </summary>
        public static string GetSavedRoomJson(int slot)
        {
            if (!HasSave(slot))
            {
                return string.Empty;
            }
            return PlayerPrefs.GetString(Key(slot, KEY_ROOM), string.Empty);
        }

        /// <summary>지정 슬롯의 세이브를 삭제한다.</summary>
        public static void DeleteSave(int slot)
        {
            if (!IsValidSlot(slot)) return;
            PlayerPrefs.DeleteKey(Key(slot, KEY_HAS_SAVE));
            PlayerPrefs.DeleteKey(Key(slot, KEY_DAY));
            PlayerPrefs.DeleteKey(Key(slot, KEY_HOUR));
            PlayerPrefs.DeleteKey(Key(slot, KEY_PHASE));
            PlayerPrefs.DeleteKey(Key(slot, KEY_MONEY));
            PlayerPrefs.DeleteKey(Key(slot, KEY_ROOM));
            PlayerPrefs.Save();
            Debug.Log($"[SaveManager] 슬롯 {slot + 1} 세이브 삭제됨");
        }
    }
}
