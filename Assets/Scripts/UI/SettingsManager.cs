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
        [SerializeField] private Button btnFps60;
        [SerializeField] private Button btnFps120;
        [SerializeField] private Slider brightnessSlider;

        [Header("Audio Settings UI")]
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Slider bgmVolumeSlider;
        [SerializeField] private Slider sfxVolumeSlider;

        [Header("Controls Settings UI")]
        [SerializeField] private Slider mouseSensitivitySlider;
        [SerializeField] private TextMeshProUGUI sensitivityValueText;
        [SerializeField] private Button btnInvertOff;
        [SerializeField] private Button btnInvertOn;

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

        /// <summary>
        /// 저장된 전역 설정(볼륨/화면 모드/해상도/품질)을 게임 부팅 시 1회 자동 적용한다.
        /// 설정창 UI가 씬에서 꺼진 채 시작해도(첫 프레임 겹침 방지) 설정값은 즉시 반영되도록
        /// UI(LoadSettings)와 분리해 둔 부트스트랩. 전역 값이라 앱 실행당 한 번이면 충분하다.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedSettingsOnBoot()
        {
            AudioListener.volume = PlayerPrefs.GetFloat("MasterVolume", 1f);
            QualitySettings.SetQualityLevel(PlayerPrefs.GetInt("QualityLevel", 2), true);

            int screenMode = PlayerPrefs.GetInt("ScreenMode", 0);
            Screen.fullScreenMode = screenMode == 2 ? FullScreenMode.Windowed : FullScreenMode.ExclusiveFullScreen;

            int resIndex = PlayerPrefs.GetInt("ResolutionIndex", 0);
            Screen.SetResolution(resIndex == 1 ? 1280 : 1920, resIndex == 1 ? 720 : 1080, Screen.fullScreenMode);

            int fpsIndex = Mathf.Clamp(PlayerPrefs.GetInt("FrameRateIndex", 1), 0, 1); // 기본 120
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fpsIndex == 0 ? 60 : 120;
        }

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

            if (btnFps60 != null) btnFps60.onClick.AddListener(() => SetFrameRate(0));
            if (btnFps120 != null) btnFps120.onClick.AddListener(() => SetFrameRate(1));
            if (brightnessSlider != null) brightnessSlider.onValueChanged.AddListener(SetBrightness);

            if (btnInvertOff != null) btnInvertOff.onClick.AddListener(() => SetInvertY(0));
            if (btnInvertOn != null) btnInvertOn.onClick.AddListener(() => SetInvertY(1));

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
            // 탭 방식: 선택된 패널만 표시 (한 화면에 전부 나열하지 않음)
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
                // 다이너 테마: 활성 = 주황 / 비활성 = 흰색 (흰 버튼 스프라이트에 틴트로 적용)
                img.color = active ? new Color(0.96f, 0.61f, 0.17f, 1f) : Color.white;
            }
            var txt = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (txt != null)
            {
                // 활성 = 흰 글자 / 비활성 = 진갈색 글자
                txt.color = active ? Color.white : new Color(0.36f, 0.27f, 0.14f, 1f);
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

            SetFrameRate(PlayerPrefs.GetInt("FrameRateIndex", 1)); // 기본 120

            float brightness = PlayerPrefs.GetFloat(ScreenBrightness.PREF_KEY, 1f);
            if (brightnessSlider != null) brightnessSlider.value = brightness;
            SetBrightness(brightness);

            SetInvertY(PlayerPrefs.GetInt("InvertY", 0));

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

        /// <summary>프레임 제한: 0=60, 1=120. V-Sync 를 끄고 targetFrameRate 로 제한한다.</summary>
        private void SetFrameRate(int index)
        {
            index = Mathf.Clamp(index, 0, 1); // 과거 저장값(무제한=2) 방어
            PlayerPrefs.SetInt("FrameRateIndex", index);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = index == 0 ? 60 : 120;

            SetButtonActiveVisual(btnFps60, index == 0);
            SetButtonActiveVisual(btnFps120, index == 1);
            PlayerPrefs.Save();
        }

        /// <summary>화면 밝기(0.5~1.5)를 전역 오버레이에 반영한다.</summary>
        private void SetBrightness(float value)
        {
            PlayerPrefs.SetFloat(ScreenBrightness.PREF_KEY, value);
            ScreenBrightness.Apply(value);
            PlayerPrefs.Save();
        }

        /// <summary>마우스 상하 반전: 0=일반, 1=반전. 카메라 스크립트가 PlayerPrefs 를 읽어 적용한다.</summary>
        private void SetInvertY(int index)
        {
            PlayerPrefs.SetInt("InvertY", index);
            SetButtonActiveVisual(btnInvertOff, index == 0);
            SetButtonActiveVisual(btnInvertOn, index == 1);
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