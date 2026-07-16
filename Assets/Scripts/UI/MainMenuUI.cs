using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Gameplay;

namespace UI
{
    public class MainMenuUI : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] private Button startButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private Button settingButton;
        [SerializeField] private Button settingCloseButton;

        [Header("Panels")]
        [SerializeField] private GameObject settingPopup;
        [SerializeField] private SaveSlotPanel saveSlotPanel;
        [SerializeField] private GameObject quitConfirmPopup;

        [Header("Scene Settings")]
        [SerializeField] private string targetSceneName = "Maps";

        private void Start()
        {
            if (startButton != null)
            {
                startButton.onClick.AddListener(StartGame);
            }
            else
            {
                Debug.LogWarning("StartButton is not assigned in MainMenuUI.");
            }

            // 이어하기: 세이브가 없어도 항상 눌리게 두고, 슬롯 창에서 빈 슬롯이
            // 비활성으로 보이게 한다 (창을 열어봐야 "저장이 없다"는 걸 알 수 있는 UX).
            if (continueButton != null)
            {
                continueButton.onClick.AddListener(ContinueGame);
            }

            // 게임 종료: 실수 클릭 방지를 위해 바로 끄지 않고 확인 팝업을 먼저 띄운다.
            // (팝업이 배선되지 않은 경우엔 기존처럼 즉시 종료)
            if (quitButton != null)
            {
                if (quitConfirmPopup != null)
                {
                    quitButton.onClick.AddListener(OpenQuitConfirm);
                }
                else
                {
                    quitButton.onClick.AddListener(QuitGame);
                }
            }

            // 확인 팝업 내부 버튼 배선 + 시작 시 닫아두기
            if (quitConfirmPopup != null)
            {
                Button confirmBtn = quitConfirmPopup.transform.Find("Panel/Button_Quit")?.GetComponent<Button>();
                if (confirmBtn != null)
                {
                    confirmBtn.onClick.AddListener(QuitGame);
                }

                Button cancelBtn = quitConfirmPopup.transform.Find("Panel/Button_Cancel")?.GetComponent<Button>();
                if (cancelBtn != null)
                {
                    cancelBtn.onClick.AddListener(CloseQuitConfirm);
                }

                quitConfirmPopup.SetActive(false);
            }

            if (settingButton != null && settingPopup != null)
            {
                settingButton.onClick.AddListener(OpenSettings);
            }

            if (settingCloseButton != null && settingPopup != null)
            {
                settingCloseButton.onClick.AddListener(CloseSettings);
            }

            // 설정창은 씬(에디터 작업 편의상 켜져 있을 수 있음)과 무관하게 시작 시 항상 닫아둔다.
            // (Maps 씬의 InGameSettingsController 와 동일한 패턴)
            if (settingPopup != null)
            {
                settingPopup.SetActive(false);
            }
        }

        public void StartGame()
        {
            // 새 게임: 슬롯 선택 창을 띄우고, 슬롯이 정해지면 그 슬롯을 이 판의 저장 슬롯으로
            // 배정한 뒤 페이드 아웃과 함께 게임을 시작한다.
            // (채워진 슬롯은 SaveSlotPanel 이 덮어쓰기 확인을 거친 뒤에만 콜백을 부른다)
            if (saveSlotPanel == null)
            {
                // 패널 미배선 폴백: 기존처럼 즉시 시작
                SaveManager.PendingLoad = false;
                SaveManager.CurrentSlot = -1;
                SceneManager.LoadScene(targetSceneName);
                return;
            }

            saveSlotPanel.Open(SaveSlotPanel.PanelMode.NewGame, slot =>
            {
                SaveManager.DeleteSave(slot); // 덮어쓰기 확정: 기존 세이브 제거 (빈 슬롯이면 아무 일 없음)
                SaveManager.PendingLoad = false;
                SaveManager.CurrentSlot = slot;
                Debug.Log($"새 게임(슬롯 {slot + 1}) — Loading Scene: {targetSceneName}");
                ScreenFader.FadeToScene(targetSceneName);
            });
        }

        public void ContinueGame()
        {
            // 이어하기: 슬롯 선택 창을 띄우고, 슬롯이 골라지면 그 슬롯을 복원하도록
            // 신호(PendingLoad/PendingSlot)를 켠 채 씬을 로드한다.
            if (saveSlotPanel == null)
            {
                Debug.LogWarning("SaveSlotPanel is not assigned in MainMenuUI.");
                return;
            }

            saveSlotPanel.Open(SaveSlotPanel.PanelMode.Load, slot =>
            {
                // 선택한 슬롯을 복원 대상이자 이후 인게임 저장 대상으로 배정한다.
                SaveManager.PendingLoad = true;
                SaveManager.CurrentSlot = slot;
                Debug.Log($"이어하기(슬롯 {slot + 1}) — Loading Scene: {targetSceneName}");
                ScreenFader.FadeToScene(targetSceneName);
            });
        }

        public void OpenQuitConfirm()
        {
            if (quitConfirmPopup != null)
            {
                quitConfirmPopup.SetActive(true);
            }
        }

        public void CloseQuitConfirm()
        {
            if (quitConfirmPopup != null)
            {
                quitConfirmPopup.SetActive(false);
            }
        }

        public void QuitGame()
        {
            Debug.Log("Quitting Game...");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OpenSettings()
        {
            if (settingPopup != null)
            {
                settingPopup.SetActive(true);
                var sm = settingPopup.GetComponent<SettingsManager>();
                if (sm != null)
                {
                    sm.ShowTab(0);
                }
            }
        }

        public void CloseSettings()
        {
            if (settingPopup != null)
            {
                settingPopup.SetActive(false);
            }
        }
    }
}