using UnityEngine;
using UnityEngine.UI;
using Gameplay;

namespace UI
{
    /// <summary>
    /// 세이브 슬롯 4개를 보여주는 공용 선택 창.
    /// - 메인메뉴 "이어하기" → Load 모드로 열림 (빈 슬롯은 비활성)
    /// - 인게임 설정창 "저장하기" → Save 모드로 열림 (모든 슬롯 선택 가능, 덮어쓰기 허용)
    /// 슬롯을 고른 뒤의 실제 동작(저장/씬 로드)은 호출자가 콜백으로 주입한다.
    /// → 패널은 "슬롯 고르기" 하나만 책임지고, 양쪽 화면에서 재사용된다(SRP).
    /// </summary>
    public class SaveSlotPanel : MonoBehaviour
    {
        public enum PanelMode { Save, Load }

        [Header("슬롯 버튼 (SLOT_COUNT 개)")]
        [SerializeField] private Button[] _slotButtons;

        [Header("기타")]
        [SerializeField] private Button _closeButton;
        [SerializeField] private TMPro.TextMeshProUGUI _titleLabel;

        private PanelMode _mode;
        private System.Action<int> _onSlotChosen;

        private void Awake()
        {
            // 슬롯 버튼 클릭 배선. 루프 변수를 그대로 캡처하면 전부 마지막 값이 되므로 지역 변수로 고정한다.
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                int slot = i;
                _slotButtons[i].onClick.AddListener(() => OnClickSlot(slot));
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.AddListener(Close);
            }
        }

        /// <summary>
        /// 패널을 연다.
        /// </summary>
        /// <param name="mode">Save: 모든 슬롯 선택 가능 / Load: 세이브 있는 슬롯만 선택 가능</param>
        /// <param name="onSlotChosen">슬롯 선택 시 호출될 콜백(슬롯 번호 0~3 전달)</param>
        public void Open(PanelMode mode, System.Action<int> onSlotChosen)
        {
            _mode = mode;
            _onSlotChosen = onSlotChosen;

            if (_titleLabel != null)
            {
                _titleLabel.text = mode == PanelMode.Save ? "저장할 슬롯 선택" : "불러올 슬롯 선택";
            }

            gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            gameObject.SetActive(false);
        }

        /// <summary>슬롯 라벨과 선택 가능 여부를 현재 세이브 상태로 갱신한다. (저장 직후 피드백 겸용)</summary>
        private void Refresh()
        {
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                bool hasSave = SaveManager.HasSave(i);

                var label = _slotButtons[i].GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
                if (label != null)
                {
                    label.text = hasSave ? $"슬롯 {i + 1} — {FormatSummary(i)}" : $"슬롯 {i + 1} — 빈 슬롯";
                }

                // Load 모드에서 빈 슬롯은 누를 수 없게 막는다. Save 모드는 덮어쓰기 포함 전부 허용.
                _slotButtons[i].interactable = _mode == PanelMode.Save || hasSave;
            }
        }

        /// <summary>슬롯에 저장된 진행도를 "N일차 HH:MM" 형태로 요약한다.</summary>
        private string FormatSummary(int slot)
        {
            SaveManager.TryGetSavedProgress(slot, out int day, out float hour, out _);
            int h = Mathf.FloorToInt(hour);
            int m = Mathf.FloorToInt((hour - h) * 60f);
            return $"{day}일차 {h:00}:{m:00}";
        }

        private void OnClickSlot(int slot)
        {
            _onSlotChosen?.Invoke(slot);

            // Save 모드: 창을 유지한 채 라벨을 갱신해 "저장됨"을 눈으로 확인시킨다.
            // Load 모드: 곧바로 씬이 전환되므로 별도 처리 불필요.
            if (_mode == PanelMode.Save)
            {
                Refresh();
            }
        }
    }
}
