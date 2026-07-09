using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace UI
{
    public class MainMenuUI : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] private Button startButton;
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
            Debug.Log($"Loading Scene: {targetSceneName}");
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