using UnityEngine;
using UnityEngine.UI;
using Gameplay;

namespace UI
{
    /// <summary>
    /// 세이브 슬롯 4개를 보여주는 공용 선택 창.
    /// - 메인메뉴 "게임 시작" → NewGame 모드 (모든 슬롯 선택 가능, 채워진 슬롯은 덮어쓰기 확인)
    /// - 메인메뉴 "이어하기" → Load 모드 (빈 슬롯은 비활성)
    /// - 인게임 설정창 "저장하기" → Save 모드 (모든 슬롯 선택 가능, 덮어쓰기 허용)
    /// 슬롯을 고른 뒤의 실제 동작(저장/씬 로드)은 호출자가 콜백으로 주입한다.
    /// → 패널은 "슬롯 고르기" 하나만 책임지고, 여러 화면에서 재사용된다(SRP).
    /// </summary>
    public class SaveSlotPanel : MonoBehaviour
    {
        public enum PanelMode { Save, Load, NewGame }

        [Header("슬롯 버튼 (SLOT_COUNT 개)")]
        [SerializeField] private Button[] _slotButtons;

        [Header("기타")]
        [SerializeField] private Button _closeButton;
        [SerializeField] private TMPro.TextMeshProUGUI _titleLabel;

        [Header("덮어쓰기 확인 (NewGame 모드 전용)")]
        [SerializeField] private GameObject _confirmPanel;
        [SerializeField] private Button _confirmYesButton;
        [SerializeField] private Button _confirmNoButton;

        private PanelMode _mode;
        private System.Action<int> _onSlotChosen;
        private int _pendingSlot = -1; // 덮어쓰기 확인 대기 중인 슬롯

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

            // 덮어쓰기 확인 창 배선
            if (_confirmYesButton != null)
            {
                _confirmYesButton.onClick.AddListener(OnConfirmOverwrite);
            }
            if (_confirmNoButton != null)
            {
                _confirmNoButton.onClick.AddListener(CloseConfirm);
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
                switch (mode)
                {
                    case PanelMode.Save: _titleLabel.text = "저장할 슬롯 선택"; break;
                    case PanelMode.Load: _titleLabel.text = "불러올 슬롯 선택"; break;
                    case PanelMode.NewGame: _titleLabel.text = "새 게임을 시작할 슬롯 선택"; break;
                }
            }

            CloseConfirm();
            gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            CloseConfirm();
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

                // Load 모드에서만 빈 슬롯을 막는다. Save/NewGame 모드는 전부 선택 가능
                // (NewGame 에서 채워진 슬롯은 클릭 시 덮어쓰기 확인을 거친다).
                _slotButtons[i].interactable = _mode != PanelMode.Load
                                               || (hasSave && !SaveManager.IsCleared(i));
            }
        }

        /// <summary>슬롯에 저장된 진행도를 "N일차 HH:MM" 형태로 요약한다.</summary>
        private string FormatSummary(int slot)
        {
            if (SaveManager.IsCleared(slot))
            {
                return "CLEAR!";
            }

            SaveManager.TryGetSavedProgress(slot, out int day, out float hour, out _);
            int h = Mathf.FloorToInt(hour);
            int m = Mathf.FloorToInt((hour - h) * 60f);
            return $"{day}일차 {h:00}:{m:00}";
        }

        private void OnClickSlot(int slot)
        {
            // 새 게임 모드에서 채워진 슬롯: 기존 세이브가 날아가므로 덮어쓰기 확인을 먼저 거친다.
            if (_mode == PanelMode.NewGame && SaveManager.HasSave(slot))
            {
                _pendingSlot = slot;
                if (_confirmPanel != null)
                {
                    _confirmPanel.SetActive(true);
                    return;
                }
                // 확인 창이 배선되지 않은 예외 상황이면 안전하게 아무것도 하지 않는다
                Debug.LogWarning("[SaveSlotPanel] 덮어쓰기 확인 창이 배선되지 않아 선택을 무시합니다.");
                return;
            }

            _onSlotChosen?.Invoke(slot);

            // Save 모드: 창을 유지한 채 라벨을 갱신해 "저장됨"을 눈으로 확인시킨다.
            // Load/NewGame 모드: 곧바로 씬 전환(페이드)으로 이어지므로 별도 처리 불필요.
            if (_mode == PanelMode.Save)
            {
                Refresh();
            }
        }

        /// <summary>덮어쓰기 확인 창에서 [덮어쓰기] 클릭 — 보류했던 슬롯 선택을 확정한다.</summary>
        private void OnConfirmOverwrite()
        {
            int slot = _pendingSlot; // CloseConfirm 이 값을 지우므로 먼저 보관
            CloseConfirm();
            if (slot >= 0)
            {
                _onSlotChosen?.Invoke(slot);
            }
        }

        private void CloseConfirm()
        {
            _pendingSlot = -1;
            if (_confirmPanel != null)
            {
                _confirmPanel.SetActive(false);
            }
        }
    }
}
