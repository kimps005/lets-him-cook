using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace UI
{
    public class SettingsManager : MonoBehaviour
    {
        [Header("Tab Panels")]
        [SerializeField] private GameObject graphicsPanel;
        [SerializeField] private GameObject audioPanel;
        [SerializeField] private GameObject controlsPanel;

        [Header("Tab Buttons")]
        [SerializeField] private Button tabButtonGraphics;
        [SerializeField] private Button tabButtonAudio;
        [SerializeField] private Button tabButtonControls;

        [Header("Graphics Buttons")]
        [SerializeField] private Button btnScreenFull;
        [SerializeField] private Button btnScreenWindow;
        [SerializeField] private Button btnQualityLow;
        [SerializeField] private Button btnQualityMed;
        [SerializeField] private Button btnQualityHigh;
        [SerializeField] private Button btnResFHD;
        [SerializeField] private Button btnResHD;

        [Header("Audio Settings UI")]
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Slider bgmVolumeSlider;
        [SerializeField] private Slider sfxVolumeSlider;

        [Header("Controls Settings UI")]
        [SerializeField] private Slider mouseSensitivitySlider;
        [SerializeField] private TextMeshProUGUI sensitivityValueText;

        private void Start()
        {
            if (tabButtonGraphics != null) tabButtonGraphics.onClick.AddListener(() => ShowTab(0));
            if (tabButtonAudio != null) tabButtonAudio.onClick.AddListener(() => ShowTab(1));
            if (tabButtonControls != null) tabButtonControls.onClick.AddListener(() => ShowTab(2));

            if (btnScreenFull != null) btnScreenFull.onClick.AddListener(() => SetScreenMode(0));
            if (btnScreenWindow != null) btnScreenWindow.onClick.AddListener(() => SetScreenMode(2));

            if (btnQualityLow != null) btnQualityLow.onClick.AddListener(() => SetQuality(0));
            if (btnQualityMed != null) btnQualityMed.onClick.AddListener(() => SetQuality(1));
            if (btnQualityHigh != null) btnQualityHigh.onClick.AddListener(() => SetQuality(2));

            if (btnResFHD != null) btnResFHD.onClick.AddListener(() => SetResolution(0));
            if (btnResHD != null) btnResHD.onClick.AddListener(() => SetResolution(1));

            if (masterVolumeSlider != null) masterVolumeSlider.onValueChanged.AddListener(SetMasterVolume);
            if (bgmVolumeSlider != null) bgmVolumeSlider.onValueChanged.AddListener(SetBgmVolume);
            if (sfxVolumeSlider != null) sfxVolumeSlider.onValueChanged.AddListener(SetSfxVolume);
            if (mouseSensitivitySlider != null) mouseSensitivitySlider.onValueChanged.AddListener(SetMouseSensitivity);

            LoadSettings();
            ShowTab(0);
        }

        public void ShowTab(int index)
        {
            if (graphicsPanel != null) graphicsPanel.SetActive(index == 0);
            if (audioPanel != null) audioPanel.SetActive(index == 1);
            if (controlsPanel != null) controlsPanel.SetActive(index == 2);

            SetButtonActiveVisual(tabButtonGraphics, index == 0);
            SetButtonActiveVisual(tabButtonAudio, index == 1);
            SetButtonActiveVisual(tabButtonControls, index == 2);
        }

        private void SetButtonActiveVisual(Button btn, bool active)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = active ? Color.white : new Color(0.6f, 0.6f, 0.6f, 0.8f);
            }
        }

        private void LoadSettings()
        {
            int screenMode = PlayerPrefs.GetInt("ScreenMode", 0);
            SetScreenMode(screenMode);

            int quality = PlayerPrefs.GetInt("QualityLevel", 2);
            SetQuality(quality);

            int resIndex = PlayerPrefs.GetInt("ResolutionIndex", 0);
            SetResolution(resIndex);

            float masterVol = PlayerPrefs.GetFloat("MasterVolume", 1f);
            if (masterVolumeSlider != null) masterVolumeSlider.value = masterVol;
            SetMasterVolume(masterVol);

            float bgmVol = PlayerPrefs.GetFloat("BgmVolume", 0.8f);
            if (bgmVolumeSlider != null) bgmVolumeSlider.value = bgmVol;
            SetBgmVolume(bgmVol);

            float sfxVol = PlayerPrefs.GetFloat("SfxVolume", 0.8f);
            if (sfxVolumeSlider != null) sfxVolumeSlider.value = sfxVol;
            SetSfxVolume(sfxVol);

            float sensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
            if (mouseSensitivitySlider != null) mouseSensitivitySlider.value = sensitivity;
            SetMouseSensitivity(sensitivity);
        }

        private void SetScreenMode(int index)
        {
            PlayerPrefs.SetInt("ScreenMode", index);
            switch (index)
            {
                case 0:
                    Screen.fullScreenMode = FullScreenMode.ExclusiveFullScreen;
                    break;
                case 2:
                    Screen.fullScreenMode = FullScreenMode.Windowed;
                    break;
            }
            SetButtonActiveVisual(btnScreenFull, index == 0);
            SetButtonActiveVisual(btnScreenWindow, index == 2);
            PlayerPrefs.Save();
        }

        private void SetResolution(int index)
        {
            PlayerPrefs.SetInt("ResolutionIndex", index);
            int width = 1920;
            int height = 1080;
            if (index == 1) { width = 1280; height = 720; }

            Screen.SetResolution(width, height, Screen.fullScreenMode);
            
            SetButtonActiveVisual(btnResFHD, index == 0);
            SetButtonActiveVisual(btnResHD, index == 1);
            PlayerPrefs.Save();
        }

        private void SetQuality(int index)
        {
            PlayerPrefs.SetInt("QualityLevel", index);
            QualitySettings.SetQualityLevel(index, true);
            
            SetButtonActiveVisual(btnQualityLow, index == 0);
            SetButtonActiveVisual(btnQualityMed, index == 1);
            SetButtonActiveVisual(btnQualityHigh, index == 2);
            PlayerPrefs.Save();
        }

        private void SetMasterVolume(float value)
        {
            PlayerPrefs.SetFloat("MasterVolume", value);
            AudioListener.volume = value;
            PlayerPrefs.Save();
        }

        private void SetBgmVolume(float value)
        {
            PlayerPrefs.SetFloat("BgmVolume", value);
            PlayerPrefs.Save();
        }

        private void SetSfxVolume(float value)
        {
            PlayerPrefs.SetFloat("SfxVolume", value);
            PlayerPrefs.Save();
        }

        private void SetMouseSensitivity(float value)
        {
            PlayerPrefs.SetFloat("MouseSensitivity", value);
            if (sensitivityValueText != null)
            {
                sensitivityValueText.text = value.ToString("F1");
            }
            PlayerPrefs.Save();
        }
    }
}