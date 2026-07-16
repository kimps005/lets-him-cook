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

            // 이어하기: 슬롯 중 하나라도 세이브가 있을 때만 눌리도록 활성/비활성 처리한다.
            if (continueButton != null)
            {
                bool hasSave = SaveManager.AnySave();
                continueButton.interactable = hasSave;
                if (hasSave)
                {
                    continueButton.onClick.AddListener(ContinueGame);
                }
            }

            if (quitButton != null)
            {
                quitButton.onClick.AddListener(QuitGame);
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
            // 새 게임: 저장 복원 없이 처음(1일차 08:00)부터 시작한다.
            // 슬롯은 미배정(-1) 상태로 두고, 인게임 첫 저장 때 첫 빈 슬롯이 자동 배정된다.
            SaveManager.PendingLoad = false;
            SaveManager.CurrentSlot = -1;
            Debug.Log($"새 게임 — Loading Scene: {targetSceneName}");
            SceneManager.LoadScene(targetSceneName);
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
                SceneManager.LoadScene(targetSceneName);
            });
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