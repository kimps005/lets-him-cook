using System.IO;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 게임 진행도(며칠차 / 현재 시각 / 하루 단계 / 잔액 / 방 상태)를 슬롯 4개에 저장·복원하는 세이브 시스템.
    ///
    /// 설계 의도:
    /// - MonoBehaviour 가 아닌 순수 static 클래스다. 세이브는 씬에 종속되지 않는
    ///   "앱 전역 서비스"이며, 인스턴스를 씬에 배치하면 씬 파일(특히 Maps)을 건드리게 되므로
    ///   의도적으로 static 으로 둔다.
    /// - 저장 매체는 <see cref="Application.persistentDataPath"/> 아래의 JSON 파일(슬롯당 1개)이다.
    ///   PlayerPrefs 는 Windows 에서 레지스트리에 기록되는데, Steam Auto-Cloud 는 "파일"만
    ///   동기화하므로 레지스트리 값은 클라우드에 올라갈 수 없다. 파일로 두면 게임 코드를
    ///   전혀 건드리지 않고 Steamworks 설정만으로 플레이어별 클라우드 저장이 켜진다.
    /// - 슬롯당 파일을 나누는 이유: 클라우드 충돌 해결이 파일 단위로 일어나므로,
    ///   한 슬롯의 충돌이 다른 슬롯 진행도를 말아먹지 않는다.
    /// - <see cref="PendingLoad"/>/<see cref="CurrentSlot"/> 은 "어느 슬롯으로 이어하기 했는가"를
    ///   씬 전환 너머로 전달하는 신호다. static 변수는 씬을 바꿔도 앱이 실행되는 동안 값이
    ///   유지되므로, MainMenu 에서 켜두면 다음 씬의 TimeManager 가 이를 읽고 스스로 복원한다.
    ///   → 덕분에 Maps 씬에 복원용 오브젝트를 넣지 않아도 된다(씬 파일 미접촉).
    /// </summary>
    public static class SaveManager
    {
        /// <summary>세이브 슬롯 개수. 슬롯 UI 와 파일 생성 양쪽에서 이 값을 기준으로 삼는다.</summary>
        public const int SLOT_COUNT = 4;

        // 슬롯 파일 이름 규약: save_slot0.json ~ save_slot3.json
        // Steam Auto-Cloud 의 파일 패턴(save_slot*.json)이 이 이름에 맞춰져 있으므로 바꾸지 않는다.
        private const string FILE_PREFIX = "save_slot";
        private const string FILE_EXTENSION = ".json";

        /// <summary>
        /// 슬롯 하나에 저장되는 전체 진행도. JsonUtility 직렬화 대상이라 public 필드로 둔다.
        /// 필드를 추가해도 기존 파일은 그 필드만 기본값으로 읽히므로 하위 호환이 유지된다.
        /// </summary>
        [System.Serializable]
        private class SlotData
        {
            public int day = 1;
            public float hour = 8f;
            public int phase;
            public float money = MoneyManager.STARTING_BALANCE;
            public string roomJson = string.Empty;
            public int bankruptcyWarned; // 1이면 "적자 경고" 상태 — 이틀 연속 적자 판정에 쓴다
            public int cleared;           // 1이면 10일차 완주 — 슬롯에는 남지만 이어하기 대상에서는 제외
        }

        // 디스크 읽기 캐시. 슬롯 선택 UI 가 열릴 때마다 4슬롯을 훑으므로 매번 파일을 읽지 않는다.
        // _cacheValid 가 false 면 "아직 안 읽음", true 인데 _cache 가 null 이면 "세이브 없음"이다.
        private static readonly SlotData[] _cache = new SlotData[SLOT_COUNT];
        private static readonly bool[] _cacheValid = new bool[SLOT_COUNT];

        /// <summary>
        /// 이어하기(Continue)로 게임에 진입했는지 여부.
        /// MainMenu 의 슬롯 선택이 true 로 켜고, 복원을 마친 TimeManager 가 다시 false 로 끈다.
        /// (씬 전환 사이에도 유지되어야 하므로 static)
        /// </summary>
        public static bool PendingLoad { get; set; }

        /// <summary>
        /// 지금 플레이 중인 판이 묶인 슬롯 번호(0~3). -1 이면 미배정.
        /// - 이어하기/새 게임: 메인메뉴에서 고른 슬롯이 그대로 배정된다.
        /// - 미배정(-1) 상태로 저장하면 첫 빈 슬롯이 자동 배정된다.
        /// </summary>
        public static int CurrentSlot { get; set; } = -1;

        /// <summary>
        /// 새 게임을 시작한다 — 지정 슬롯의 세이브를 지우고, 씬을 넘어 살아남는 진행 상태를
        /// 시작값으로 되돌린 뒤 그 슬롯을 이 판의 저장 슬롯으로 배정한다.
        ///
        /// 정적 상태(잔액·오늘 통계)는 앱을 켠 뒤 한 번만 초기화되므로, 게임 중 메인메뉴로
        /// 나갔다가 새 게임을 시작하면 이전 판의 값이 그대로 이월된다(일차만 1로 돌아가고
        /// 잔액은 남는 문제). 새 게임 진입점을 여기 하나로 모아 그 이월을 끊는다.
        /// 슬롯이 -1이면 세이브 삭제만 생략하고 나머지 초기화는 동일하게 수행한다.
        /// </summary>
        public static void BeginNewGame(int slot)
        {
            DeleteSave(slot);
            MoneyManager.RestoreBalance(MoneyManager.STARTING_BALANCE);
            DailyStats.ResetDay();
            PendingLoad = false;
            CurrentSlot = slot;
        }

        /// <summary>슬롯 번호가 유효 범위(0~SLOT_COUNT-1)인지 검사한다.</summary>
        private static bool IsValidSlot(int slot)
        {
            return slot >= 0 && slot < SLOT_COUNT;
        }

        /// <summary>슬롯 파일의 전체 경로. (예: slot 0 → .../save_slot0.json)</summary>
        private static string PathFor(int slot)
        {
            return Path.Combine(Application.persistentDataPath, FILE_PREFIX + slot + FILE_EXTENSION);
        }

        /// <summary>해당 슬롯에 저장된 진행도가 존재하는지.</summary>
        public static bool HasSave(int slot)
        {
            return Load(slot) != null;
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

        /// <summary>10일차를 완주해 CLEAR 상태로 저장된 슬롯인지.</summary>
        public static bool IsCleared(int slot)
        {
            SlotData data = Load(slot);
            return data != null && data.cleared == 1;
        }

        /// <summary>
        /// 현재 판을 자기 슬롯(CurrentSlot)에 저장한다. 하루 단위 자동 저장의 진입점.
        /// 슬롯이 미배정(-1)이면 첫 빈 슬롯을 찾아 배정한 뒤 저장한다.
        /// </summary>
        /// <returns>저장에 성공했으면 true. (빈 슬롯이 없거나 TimeManager 부재 시 false)</returns>
        public static bool SaveCurrentGame()
        {
            // 슬롯 미배정 상태의 첫 저장: 첫 빈 슬롯 자동 배정 (기존 세이브는 절대 덮어쓰지 않음)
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
        /// 현재 진행 중인 게임 상태를 지정 슬롯 파일에 저장한다.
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

            // 기존 파일을 바탕으로 갱신한다 — 이번에 안 건드리는 항목(방 상태·파산 경고)이 보존된다
            SlotData data = Load(slot) ?? new SlotData();
            data.day = tm.Day;
            data.hour = tm.CurrentHour;
            data.phase = (int)tm.Phase;
            data.money = MoneyManager.Balance;

            // 방 꾸미기 상태 — 방(RoomDecor)이 없는 씬에서 저장할 수도 있으므로 있을 때만 기록한다.
            // (기존 값을 지우지 않는다 — 다른 씬에서 저장했다고 방이 초기화되면 안 된다)
            var decor = Object.FindFirstObjectByType<RoomDecor>();
            if (decor != null)
            {
                data.roomJson = decor.CaptureStateJson();
            }

            if (!Write(slot, data))
            {
                return false;
            }

            Debug.Log($"[SaveManager] 슬롯 {slot + 1} 저장 완료 — {tm.Day}일차 {tm.GetClockText()} ({tm.Phase}), 잔액 ${MoneyManager.Balance:0.##}");
            return true;
        }

        /// <summary>
        /// 지정 슬롯의 진행도를 읽어온다. TimeManager 가 복원 시, 슬롯 UI 가 라벨 표시 시 호출한다.
        /// </summary>
        /// <returns>세이브가 있으면 true 와 함께 out 값들이 채워진다. 없으면 false.</returns>
        public static bool TryGetSavedProgress(int slot, out int day, out float hour, out int phase)
        {
            SlotData data = Load(slot);
            if (data == null)
            {
                day = 1;
                hour = 8f;
                phase = 0;
                return false;
            }

            day = data.day;
            hour = data.hour;
            phase = data.phase;
            return true;
        }

        /// <summary>
        /// 지정 슬롯에 저장된 보유 현금을 돌려준다. 세이브가 없으면 시작 종잣돈을 돌려준다.
        /// (TimeManager 가 진행도를 복원할 때 함께 호출한다)
        /// </summary>
        public static float GetSavedMoney(int slot)
        {
            SlotData data = Load(slot);
            return data != null ? data.money : MoneyManager.STARTING_BALANCE;
        }

        /// <summary>
        /// 지정 슬롯의 방 상태 JSON을 돌려준다. 없으면 빈 문자열.
        /// (RoomDecor 가 방을 되살릴 때 호출한다)
        /// </summary>
        public static string GetSavedRoomJson(int slot)
        {
            SlotData data = Load(slot);
            return data != null ? data.roomJson : string.Empty;
        }

        /// <summary>
        /// 이 슬롯이 "적자 경고" 상태인지 — 어제 잔액이 마이너스여서 경고 도장을 받았는지.
        /// 취침 정산(Home_Entrance)이 이틀 연속 적자(=폐업)를 판정하는 기준이다.
        /// </summary>
        public static bool GetBankruptcyWarned(int slot)
        {
            SlotData data = Load(slot);
            return data != null && data.bankruptcyWarned == 1;
        }

        /// <summary>적자 경고 상태를 기록한다. 세이브가 없는 슬롯이면 기록할 곳이 없어 무시한다.</summary>
        public static void SetBankruptcyWarned(int slot, bool warned)
        {
            SlotData data = Load(slot);
            if (data == null)
            {
                return;
            }
            data.bankruptcyWarned = warned ? 1 : 0;
            Write(slot, data);
        }

        /// <summary>
        /// 현재 10일차 최종 상태를 저장하고 슬롯을 CLEAR로 확정한다.
        /// 완료 슬롯은 삭제하지 않아 메인 메뉴에서 완주 기록을 확인할 수 있다.
        /// </summary>
        public static bool MarkCleared(int slot)
        {
            if (!SaveToSlot(slot))
            {
                return false;
            }

            SlotData data = Load(slot);
            if (data == null)
            {
                return false;
            }

            data.bankruptcyWarned = 0;
            data.cleared = 1;
            return Write(slot, data);
        }

        /// <summary>지정 슬롯의 세이브 파일을 삭제한다.</summary>
        public static void DeleteSave(int slot)
        {
            if (!IsValidSlot(slot)) return;

            try
            {
                string path = PathFor(slot);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[SaveManager] 슬롯 {slot + 1} 삭제 실패 — {e.Message}");
            }

            _cache[slot] = null;
            _cacheValid[slot] = true;
            Debug.Log($"[SaveManager] 슬롯 {slot + 1} 세이브 삭제됨");
        }

        // ─────────────────────────── 파일 입출력 ───────────────────────────

        /// <summary>슬롯 데이터를 읽는다 (캐시 우선). 세이브가 없으면 null.</summary>
        private static SlotData Load(int slot)
        {
            if (!IsValidSlot(slot))
            {
                return null;
            }

            if (!_cacheValid[slot])
            {
                _cacheValid[slot] = true;
                _cache[slot] = ReadFromDisk(slot);
            }
            return _cache[slot];
        }

        /// <summary>디스크에서 슬롯 파일을 읽는다. 파일이 없으면 세이브가 없는 슬롯이다.</summary>
        private static SlotData ReadFromDisk(int slot)
        {
            string path = PathFor(slot);

            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                SlotData data = JsonUtility.FromJson<SlotData>(File.ReadAllText(path));
                if (data == null)
                {
                    Debug.LogWarning($"[SaveManager] 슬롯 {slot + 1} 파일이 비어 있어 무시합니다.");
                }
                return data;
            }
            catch (System.Exception e)
            {
                // 손상된 파일 때문에 게임이 멈추지는 않게 한다 — 해당 슬롯만 "세이브 없음"으로 취급
                Debug.LogError($"[SaveManager] 슬롯 {slot + 1} 읽기 실패 — {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// 슬롯 데이터를 파일에 쓴다. 쓰기 도중 종료돼도 기존 세이브가 깨지지 않도록
        /// 임시 파일에 먼저 쓴 뒤 교체한다(원자적 저장).
        /// </summary>
        private static bool Write(int slot, SlotData data)
        {
            string path = PathFor(slot);
            string tempPath = path + ".tmp";

            try
            {
                File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[SaveManager] 슬롯 {slot + 1} 저장 실패 — {e.Message}");
                return false;
            }

            _cache[slot] = data;
            _cacheValid[slot] = true;
            return true;
        }

        // 에디터에서 도메인 리로드를 꺼둔 경우에도 플레이를 시작할 때마다 디스크를 다시 읽도록
        // 읽기 캐시를 비운다 (MoneyManager·DailyStats 의 정적 상태 초기화와 동일한 규약)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                _cache[i] = null;
                _cacheValid[i] = false;
            }
        }
    }
}
