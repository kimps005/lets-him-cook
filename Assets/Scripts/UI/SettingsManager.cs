using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;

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

        [Header("Key Bind Buttons")]
        [SerializeField] private Button btnKeyForward;
        [SerializeField] private Button btnKeyLeft;
        [SerializeField] private Button btnKeyBackward;
        [SerializeField] private Button btnKeyRight;
        [SerializeField] private Button btnKeyVoice;
        [SerializeField] private Button btnKeyGrab;
        [SerializeField] private Button btnKeyDrop;

        private string currentRebindAction = null;
        private bool isRebinding = false;
        private Button cachedCloseButton = null;

        public bool IsRebinding => isRebinding;

        private void Start()
        {
            cachedCloseButton = transform.Find("Popup/Button_Close")?.GetComponent<Button>();
            if (cachedCloseButton == null) cachedCloseButton = transform.Find("Button_Close")?.GetComponent<Button>();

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

            if (btnKeyForward != null) btnKeyForward.onClick.AddListener(() => StartRebind("Forward"));
            if (btnKeyLeft != null) btnKeyLeft.onClick.AddListener(() => StartRebind("Left"));
            if (btnKeyBackward != null) btnKeyBackward.onClick.AddListener(() => StartRebind("Backward"));
            if (btnKeyRight != null) btnKeyRight.onClick.AddListener(() => StartRebind("Right"));
            if (btnKeyVoice != null) btnKeyVoice.onClick.AddListener(() => StartRebind("Voice"));
            if (btnKeyGrab != null) btnKeyGrab.onClick.AddListener(() => StartRebind("Grab"));
            if (btnKeyDrop != null) btnKeyDrop.onClick.AddListener(() => StartRebind("Drop"));

            LoadSettings();
            ShowTab(0);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (isRebinding)
                {
                    isRebinding = false;
                    UpdateButtonText(currentRebindAction, PlayerPrefs.GetString("Key_" + currentRebindAction, ""));
                    currentRebindAction = null;
                    return;
                }

                if (cachedCloseButton != null)
                {
                    cachedCloseButton.onClick.Invoke();
                }
                else
                {
                    gameObject.SetActive(false);
                }
                return;
            }

            if (isRebinding && currentRebindAction != null)
            {
                foreach (KeyCode kcode in Enum.GetValues(typeof(KeyCode)))
                {
                    if (Input.GetKeyDown(kcode))
                     {
                        if (kcode == KeyCode.Mouse0 || kcode == KeyCode.Mouse1 || kcode == KeyCode.Mouse2)
                             continue;
 
                         ApplyRebind(currentRebindAction, kcode);
                         break;
                     }
                 }
             }
         }

        private void StartRebind(string action)
        {
            currentRebindAction = action;
            isRebinding = true;
            UpdateButtonText(action, "Press Key...");
        }

        private void ApplyRebind(string action, KeyCode code)
        {
            PlayerPrefs.SetString("Key_" + action, code.ToString());
            PlayerPrefs.Save();
            UpdateButtonText(action, code.ToString());
            isRebinding = false;
            currentRebindAction = null;
        }

        private void UpdateButtonText(string action, string text)
        {
            Button targetBtn = null;
            switch (action)
            {
                case "Forward": targetBtn = btnKeyForward; break;
                case "Left": targetBtn = btnKeyLeft; break;
                case "Backward": targetBtn = btnKeyBackward; break;
                case "Right": targetBtn = btnKeyRight; break;
                case "Voice": targetBtn = btnKeyVoice; break;
                case "Grab": targetBtn = btnKeyGrab; break;
                case "Drop": targetBtn = btnKeyDrop; break;
            }

            if (targetBtn != null)
            {
                var tmpText = targetBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (tmpText != null)
                {
                    tmpText.text = text;
                }
            }
        }

        public void ShowTab(int index)
        {
            if (graphicsPanel != null) graphicsPanel.SetActive(true);
            if (audioPanel != null) audioPanel.SetActive(true);
            if (controlsPanel != null) controlsPanel.SetActive(true);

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
                img.color = active ? new Color(0.0f, 0.47f, 0.84f, 1f) : new Color(0.15f, 0.15f, 0.15f, 1f);
            }
            var txt = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (txt != null)
            {
                txt.color = active ? Color.white : new Color(0.8f, 0.8f, 0.8f, 1f);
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

            UpdateButtonText("Forward", PlayerPrefs.GetString("Key_Forward", "W"));
            UpdateButtonText("Left", PlayerPrefs.GetString("Key_Left", "A"));
            UpdateButtonText("Backward", PlayerPrefs.GetString("Key_Backward", "S"));
            UpdateButtonText("Right", PlayerPrefs.GetString("Key_Right", "D"));
            UpdateButtonText("Voice", PlayerPrefs.GetString("Key_Voice", "V"));
            UpdateButtonText("Grab", PlayerPrefs.GetString("Key_Grab", "F"));
            UpdateButtonText("Drop", PlayerPrefs.GetString("Key_Drop", "Q"));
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