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

            // 이어하기: 저장된 진행도가 있을 때만 눌리도록 활성/비활성 처리한다.
            if (continueButton != null)
            {
                bool hasSave = SaveManager.HasSave();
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
        }

        public void StartGame()
        {
            // 새 게임: 저장 복원 없이 처음(1일차 08:00)부터 시작한다.
            SaveManager.PendingLoad = false;
            Debug.Log($"새 게임 — Loading Scene: {targetSceneName}");
            SceneManager.LoadScene(targetSceneName);
        }

        public void ContinueGame()
        {
            // 이어하기: 씬 로드 후 TimeManager 가 저장된 진행도를 복원하도록 신호를 켜둔다.
            SaveManager.PendingLoad = true;
            Debug.Log($"이어하기 — Loading Scene: {targetSceneName}");
            SceneManager.LoadScene(targetSceneName);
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