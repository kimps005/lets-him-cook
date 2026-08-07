using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using System.Collections.Generic;

namespace UI
{
    public class SettingsManager : MonoBehaviour
    {
        // ===== PlayerPrefs 저장 키 =====
        private const string KEY_SCREEN_MODE = "ScreenMode";     // 0=전체 화면, 1=테두리 없는 창, 2=창 모드
        private const string KEY_RES_WIDTH = "ResolutionWidth";  // 실제 해상도 가로 (신규 키)
        private const string KEY_RES_HEIGHT = "ResolutionHeight";
        private const string KEY_RES_LEGACY = "ResolutionIndex"; // 구버전 키 (0=1920x1080, 1=1280x720)
        private const string KEY_QUALITY = "QualityLevel";
        private const string KEY_VSYNC = "VSync";                // 0=OFF, 1=ON
        private const string KEY_FPS = "FrameRateLimit";         // 실제 fps 값 저장, -1=무제한 (신규 키)
        private const string KEY_FPS_LEGACY = "FrameRateIndex";  // 구버전 키 (0=60, 1=120)
        private const string KEY_MUTED = "Muted";                // 0=해제, 1=음소거

        private const float DEFAULT_SENSITIVITY = 2f;

        // 조작 키 액션명과 기본 키 (인덱스로 짝을 맞춘다)
        private static readonly string[] KEY_ACTIONS = { "Forward", "Left", "Backward", "Right", "Voice", "Grab", "Drop" };
        private static readonly string[] KEY_DEFAULTS = { "W", "A", "S", "D", "V", "F", "Q" };

        [Header("Tab Panels")]
        [SerializeField] private GameObject graphicsPanel;
        [SerializeField] private GameObject audioPanel;
        [SerializeField] private GameObject controlsPanel;

        [Header("Tab Buttons")]
        [SerializeField] private Button tabButtonGraphics;
        [SerializeField] private Button tabButtonAudio;
        [SerializeField] private Button tabButtonControls;

        [Header("Graphics - Screen Mode")]
        [SerializeField] private Button btnScreenFull;
        [SerializeField] private Button btnScreenBorderless;
        [SerializeField] private Button btnScreenWindow;

        [Header("Graphics - Resolution")]
        [SerializeField] private TMP_Dropdown resolutionDropdown;

        [Header("Graphics - Quality")]
        [SerializeField] private Button btnQualityLow;
        [SerializeField] private Button btnQualityMed;
        [SerializeField] private Button btnQualityHigh;

        [Header("Graphics - VSync / FrameRate")]
        [SerializeField] private Button btnVSyncOff;
        [SerializeField] private Button btnVSyncOn;
        [SerializeField] private Button btnFps30;
        [SerializeField] private Button btnFps60;
        [SerializeField] private Button btnFps120;
        [SerializeField] private Button btnFpsUnlimited;

        [Header("Graphics - Etc")]
        [SerializeField] private Slider brightnessSlider;
        [SerializeField] private Button btnApplyGraphics;

        [Header("Audio Settings UI")]
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Slider bgmVolumeSlider;
        [SerializeField] private Slider sfxVolumeSlider;
        [SerializeField] private Slider voiceVolumeSlider;
        [SerializeField] private Button btnMuteOff;
        [SerializeField] private Button btnMuteOn;

        [Header("Controls Settings UI")]
        [SerializeField] private Slider mouseSensitivitySlider;
        [SerializeField] private TextMeshProUGUI sensitivityValueText;
        [SerializeField] private Button btnInvertOff;
        [SerializeField] private Button btnInvertOn;
        [SerializeField] private Button btnResetControls;

        [Header("Key Bind Buttons")]
        [SerializeField] private Button btnKeyForward;
        [SerializeField] private Button btnKeyLeft;
        [SerializeField] private Button btnKeyBackward;
        [SerializeField] private Button btnKeyRight;
        [SerializeField] private Button btnKeyVoice;
        [SerializeField] private Button btnKeyGrab;
        [SerializeField] private Button btnKeyDrop;

        // ===== 전 탭 pending 상태 =====
        // 모든 설정 항목(그래픽/오디오/조작)은 UI를 조작해도 즉시 반영하지 않고
        // 여기에 보관했다가 [적용] 버튼을 누를 때 일괄 반영+저장한다.
        // 적용 없이 창을 닫았다 다시 열면 저장값 기준으로 되돌아간다 (OnEnable → RefreshFromSaved).
        private int _pendingScreenMode;
        private int _pendingWidth;
        private int _pendingHeight;
        private int _pendingQuality;
        private int _pendingVSync;
        private int _pendingFps;
        private float _pendingBrightness;
        private float _pendingMaster;
        private float _pendingBgm;
        private float _pendingSfx;
        private float _pendingVoice;
        private int _pendingMuted;
        private float _pendingSensitivity;
        private int _pendingInvertY;
        // 액션명 → 아직 적용 전인 키 이름. 적용 시 PlayerPrefs("Key_액션")로 일괄 저장된다
        private readonly Dictionary<string, string> _pendingKeys = new Dictionary<string, string>();
        private readonly List<Vector2Int> _resolutionOptions = new List<Vector2Int>();

        private string currentRebindAction = null;
        private bool isRebinding = false;
        private Button cachedCloseButton = null;
        private bool listenersWired = false;

        public bool IsRebinding => isRebinding;

        /// <summary>
        /// 저장된 전역 설정(볼륨/화면 모드/해상도/품질/VSync/프레임)을 게임 부팅 시 1회 자동 적용한다.
        /// 설정창 UI가 씬에서 꺼진 채 시작해도 설정값은 즉시 반영되도록 UI와 분리해 둔 부트스트랩.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedSettingsOnBoot()
        {
            AudioListener.volume = AudioVolumes.Muted ? 0f : AudioVolumes.Master;
            QualitySettings.SetQualityLevel(PlayerPrefs.GetInt(KEY_QUALITY, 2), true);

            int width, height;
            GetSavedResolution(out width, out height);
            Screen.SetResolution(width, height, ToFullScreenMode(PlayerPrefs.GetInt(KEY_SCREEN_MODE, 0)));

            ApplyFrameSettings(PlayerPrefs.GetInt(KEY_VSYNC, 0), GetSavedFrameRateLimit());
        }

        /// <summary>저장된 해상도를 읽는다. 신규 W/H 키가 없으면 구버전 인덱스 키로 폴백한다.</summary>
        private static void GetSavedResolution(out int width, out int height)
        {
            if (PlayerPrefs.HasKey(KEY_RES_WIDTH) && PlayerPrefs.HasKey(KEY_RES_HEIGHT))
            {
                width = PlayerPrefs.GetInt(KEY_RES_WIDTH);
                height = PlayerPrefs.GetInt(KEY_RES_HEIGHT);
            }
            else
            {
                // 구버전 저장값 호환: 0=FHD, 1=HD
                int legacy = PlayerPrefs.GetInt(KEY_RES_LEGACY, 0);
                width = legacy == 1 ? 1280 : 1920;
                height = legacy == 1 ? 720 : 1080;
            }
        }

        /// <summary>저장된 프레임 제한을 읽는다. 신규 키가 없으면 구버전 인덱스 키로 폴백한다.</summary>
        private static int GetSavedFrameRateLimit()
        {
            if (PlayerPrefs.HasKey(KEY_FPS)) return PlayerPrefs.GetInt(KEY_FPS);
            return PlayerPrefs.GetInt(KEY_FPS_LEGACY, 1) == 0 ? 60 : 120;
        }

        private static FullScreenMode ToFullScreenMode(int mode)
        {
            switch (mode)
            {
                case 1: return FullScreenMode.FullScreenWindow; // 테두리 없는 창
                case 2: return FullScreenMode.Windowed;
                default: return FullScreenMode.ExclusiveFullScreen;
            }
        }

        /// <summary>VSync가 켜지면 targetFrameRate는 무시되므로 무제한(-1)으로 두고, 꺼진 경우에만 fps 제한을 건다.</summary>
        private static void ApplyFrameSettings(int vsync, int fps)
        {
            QualitySettings.vSyncCount = vsync;
            Application.targetFrameRate = vsync == 1 ? -1 : fps;
        }

        private void Start()
        {
            cachedCloseButton = transform.Find("Popup/Button_Close")?.GetComponent<Button>();
            if (cachedCloseButton == null) cachedCloseButton = transform.Find("Button_Close")?.GetComponent<Button>();

            WireListeners();
            RefreshFromSaved();
            ShowTab(0);
        }

        private void OnEnable()
        {
            // 설정창을 닫았다 다시 열면 미적용 pending 값을 버리고 저장값 기준으로 UI를 되돌린다.
            // (첫 활성화 시점에는 Start보다 먼저 불리므로 Start에서 한 번 더 갱신된다)
            if (listenersWired) RefreshFromSaved();
        }

        private void WireListeners()
        {
            if (tabButtonGraphics != null) tabButtonGraphics.onClick.AddListener(() => ShowTab(0));
            if (tabButtonAudio != null) tabButtonAudio.onClick.AddListener(() => ShowTab(1));
            if (tabButtonControls != null) tabButtonControls.onClick.AddListener(() => ShowTab(2));

            if (btnScreenFull != null) btnScreenFull.onClick.AddListener(() => SelectScreenMode(0));
            if (btnScreenBorderless != null) btnScreenBorderless.onClick.AddListener(() => SelectScreenMode(1));
            if (btnScreenWindow != null) btnScreenWindow.onClick.AddListener(() => SelectScreenMode(2));

            if (resolutionDropdown != null) resolutionDropdown.onValueChanged.AddListener(SelectResolution);

            if (btnQualityLow != null) btnQualityLow.onClick.AddListener(() => SelectQuality(0));
            if (btnQualityMed != null) btnQualityMed.onClick.AddListener(() => SelectQuality(1));
            if (btnQualityHigh != null) btnQualityHigh.onClick.AddListener(() => SelectQuality(2));

            if (btnVSyncOff != null) btnVSyncOff.onClick.AddListener(() => SelectVSync(0));
            if (btnVSyncOn != null) btnVSyncOn.onClick.AddListener(() => SelectVSync(1));

            if (btnFps30 != null) btnFps30.onClick.AddListener(() => SelectFrameRate(30));
            if (btnFps60 != null) btnFps60.onClick.AddListener(() => SelectFrameRate(60));
            if (btnFps120 != null) btnFps120.onClick.AddListener(() => SelectFrameRate(120));
            if (btnFpsUnlimited != null) btnFpsUnlimited.onClick.AddListener(() => SelectFrameRate(-1));

            if (btnApplyGraphics != null) btnApplyGraphics.onClick.AddListener(ApplyAllSettings);
            if (brightnessSlider != null) brightnessSlider.onValueChanged.AddListener(SetBrightness);

            if (masterVolumeSlider != null) masterVolumeSlider.onValueChanged.AddListener(SetMasterVolume);
            if (bgmVolumeSlider != null) bgmVolumeSlider.onValueChanged.AddListener(SetBgmVolume);
            if (sfxVolumeSlider != null) sfxVolumeSlider.onValueChanged.AddListener(SetSfxVolume);
            if (voiceVolumeSlider != null) voiceVolumeSlider.onValueChanged.AddListener(SetVoiceVolume);
            if (btnMuteOff != null) btnMuteOff.onClick.AddListener(() => SetMuted(0));
            if (btnMuteOn != null) btnMuteOn.onClick.AddListener(() => SetMuted(1));

            if (mouseSensitivitySlider != null) mouseSensitivitySlider.onValueChanged.AddListener(SetMouseSensitivity);
            if (btnInvertOff != null) btnInvertOff.onClick.AddListener(() => SetInvertY(0));
            if (btnInvertOn != null) btnInvertOn.onClick.AddListener(() => SetInvertY(1));
            if (btnResetControls != null) btnResetControls.onClick.AddListener(ResetControlsToDefaults);

            if (btnKeyForward != null) btnKeyForward.onClick.AddListener(() => StartRebind("Forward"));
            if (btnKeyLeft != null) btnKeyLeft.onClick.AddListener(() => StartRebind("Left"));
            if (btnKeyBackward != null) btnKeyBackward.onClick.AddListener(() => StartRebind("Backward"));
            if (btnKeyRight != null) btnKeyRight.onClick.AddListener(() => StartRebind("Right"));
            if (btnKeyVoice != null) btnKeyVoice.onClick.AddListener(() => StartRebind("Voice"));
            if (btnKeyGrab != null) btnKeyGrab.onClick.AddListener(() => StartRebind("Grab"));
            if (btnKeyDrop != null) btnKeyDrop.onClick.AddListener(() => StartRebind("Drop"));

            listenersWired = true;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (isRebinding)
                {
                    isRebinding = false;
                    // 키를 빼앗긴 채 취소하면 빈 키("-")로 표시된다 — [적용] 전이면 창을 닫아 원복 가능
                    UpdateButtonText(currentRebindAction, KeyNameToDisplay(GetEffectiveKeyName(currentRebindAction)));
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
            // 고정 조작 키(달리기 Shift, 점프 Space, 레시피북 Tab, 감정표현 G)와의 충돌은 거부한다
            // (ESC는 리바인딩 취소 키라 여기까지 오지 않는다)
            if (code == KeyCode.LeftShift || code == KeyCode.Space ||
                code == KeyCode.Tab || code == KeyCode.G)
            {
                UpdateButtonText(action, KeyNameToDisplay(GetEffectiveKeyName(action)));
                isRebinding = false;
                currentRebindAction = null;
                return;
            }

            // 중복 처리: 다른 액션이 이미 쓰는 키(미적용 pending 포함)면 그 액션에서 키를 빼앗아 온다
            string stolenFromAction = null;
            for (int i = 0; i < KEY_ACTIONS.Length; i++)
            {
                if (KEY_ACTIONS[i] == action)
                {
                    continue;
                }
                if (GetEffectiveKeyName(KEY_ACTIONS[i]) == code.ToString())
                {
                    stolenFromAction = KEY_ACTIONS[i];
                    break;
                }
            }

            // 즉시 저장하지 않고 pending에만 보관한다 — [적용]을 눌러야 실제 반영된다
            _pendingKeys[action] = code.ToString();
            UpdateButtonText(action, code.ToString());

            // 키를 빼앗긴 액션은 빈 키가 되고, 곧바로 리바인딩 대기(Press Key...)로 전환해
            // 사용자가 이어서 새 키를 지정하게 한다. (ESC로 취소하면 빈 키 상태로 남는다)
            if (stolenFromAction != null)
            {
                _pendingKeys[stolenFromAction] = KeyCode.None.ToString();
                currentRebindAction = stolenFromAction;
                isRebinding = true;
                UpdateButtonText(stolenFromAction, "Press Key...");
                return;
            }

            isRebinding = false;
            currentRebindAction = null;
        }

        /// <summary>키 이름을 버튼 표시용 문자열로 바꾼다 — 빈 키(None)는 "-"로 표시한다.</summary>
        private static string KeyNameToDisplay(string keyName)
        {
            return keyName == KeyCode.None.ToString() ? "-" : keyName;
        }

        /// <summary>액션의 현재 표시 키 이름 — 미적용 pending이 있으면 그 값, 없으면 저장값(없으면 기본 키).</summary>
        private string GetEffectiveKeyName(string action)
        {
            if (_pendingKeys.TryGetValue(action, out string pendingKey))
            {
                return pendingKey;
            }
            return PlayerPrefs.GetString("Key_" + action, GetDefaultKeyName(action));
        }

        /// <summary>액션명에 대응하는 기본 키 이름을 돌려준다 (KEY_ACTIONS/KEY_DEFAULTS 인덱스 짝).</summary>
        private static string GetDefaultKeyName(string action)
        {
            for (int i = 0; i < KEY_ACTIONS.Length; i++)
            {
                if (KEY_ACTIONS[i] == action)
                {
                    return KEY_DEFAULTS[i];
                }
            }
            return "";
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

        /// <summary>저장값 기준으로 pending 상태와 모든 UI 표시를 되돌린다. (실제 적용은 하지 않음)</summary>
        private void RefreshFromSaved()
        {
            _pendingScreenMode = PlayerPrefs.GetInt(KEY_SCREEN_MODE, 0);
            GetSavedResolution(out _pendingWidth, out _pendingHeight);
            _pendingQuality = PlayerPrefs.GetInt(KEY_QUALITY, 2);
            _pendingVSync = PlayerPrefs.GetInt(KEY_VSYNC, 0);
            _pendingFps = GetSavedFrameRateLimit();
            _pendingBrightness = PlayerPrefs.GetFloat(ScreenBrightness.PREF_KEY, 1f);
            _pendingMaster = AudioVolumes.Master;
            _pendingBgm = AudioVolumes.Bgm;
            _pendingSfx = AudioVolumes.Sfx;
            _pendingVoice = AudioVolumes.Voice;
            _pendingMuted = AudioVolumes.Muted ? 1 : 0;
            _pendingSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", DEFAULT_SENSITIVITY);
            _pendingInvertY = PlayerPrefs.GetInt("InvertY", 0);
            _pendingKeys.Clear();

            BuildResolutionOptions();
            UpdateScreenModeVisuals();
            UpdateQualityVisuals();
            UpdateVSyncVisuals();
            UpdateFrameRateVisuals();

            // 슬라이더는 SetValueWithoutNotify로 갱신해 핸들러가 pending을 다시 건드리지 않게 한다
            if (masterVolumeSlider != null) masterVolumeSlider.SetValueWithoutNotify(_pendingMaster);
            if (bgmVolumeSlider != null) bgmVolumeSlider.SetValueWithoutNotify(_pendingBgm);
            if (sfxVolumeSlider != null) sfxVolumeSlider.SetValueWithoutNotify(_pendingSfx);
            if (voiceVolumeSlider != null) voiceVolumeSlider.SetValueWithoutNotify(_pendingVoice);
            UpdateMuteVisuals();

            if (brightnessSlider != null) brightnessSlider.SetValueWithoutNotify(_pendingBrightness);

            if (mouseSensitivitySlider != null) mouseSensitivitySlider.SetValueWithoutNotify(_pendingSensitivity);
            UpdateSensitivityText(_pendingSensitivity);
            UpdateInvertVisuals(_pendingInvertY);

            for (int i = 0; i < KEY_ACTIONS.Length; i++)
            {
                UpdateButtonText(KEY_ACTIONS[i], KeyNameToDisplay(PlayerPrefs.GetString("Key_" + KEY_ACTIONS[i], KEY_DEFAULTS[i])));
            }
        }

        // ===== 그래픽 탭: 선택(pending)과 적용 =====

        /// <summary>모니터가 지원하는 해상도로 드롭다운을 채운다. (가로x세로 기준 중복 제거, 오름차순)</summary>
        private void BuildResolutionOptions()
        {
            if (resolutionDropdown == null) return;

            _resolutionOptions.Clear();
            foreach (var res in Screen.resolutions)
            {
                var size = new Vector2Int(res.width, res.height);
                if (!_resolutionOptions.Contains(size)) _resolutionOptions.Add(size);
            }
            // 지원 목록이 비거나(예외적 환경) 저장된 해상도가 목록에 없으면 선택지를 보전한다
            var saved = new Vector2Int(_pendingWidth, _pendingHeight);
            if (!_resolutionOptions.Contains(saved)) _resolutionOptions.Add(saved);
            _resolutionOptions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));

            var labels = new List<string>();
            foreach (var size in _resolutionOptions) labels.Add(size.x + " x " + size.y);
            resolutionDropdown.ClearOptions();
            resolutionDropdown.AddOptions(labels);
            resolutionDropdown.SetValueWithoutNotify(_resolutionOptions.IndexOf(saved));
            resolutionDropdown.RefreshShownValue();
        }

        private void SelectResolution(int optionIndex)
        {
            if (optionIndex < 0 || optionIndex >= _resolutionOptions.Count) return;
            _pendingWidth = _resolutionOptions[optionIndex].x;
            _pendingHeight = _resolutionOptions[optionIndex].y;
        }

        private void SelectScreenMode(int mode)
        {
            _pendingScreenMode = mode;
            UpdateScreenModeVisuals();
        }

        private void SelectQuality(int level)
        {
            _pendingQuality = level;
            UpdateQualityVisuals();
        }

        private void SelectVSync(int vsync)
        {
            _pendingVSync = vsync;
            UpdateVSyncVisuals();
            UpdateFrameRateVisuals();
        }

        private void SelectFrameRate(int fps)
        {
            _pendingFps = fps;
            UpdateFrameRateVisuals();
        }

        /// <summary>[적용] 버튼: 전 탭의 pending 설정을 일괄 저장하고 실제 반영한다.</summary>
        private void ApplyAllSettings()
        {
            // ── 저장 (그래픽/오디오/조작 전부) ──
            PlayerPrefs.SetInt(KEY_SCREEN_MODE, _pendingScreenMode);
            PlayerPrefs.SetInt(KEY_RES_WIDTH, _pendingWidth);
            PlayerPrefs.SetInt(KEY_RES_HEIGHT, _pendingHeight);
            PlayerPrefs.SetInt(KEY_QUALITY, _pendingQuality);
            PlayerPrefs.SetInt(KEY_VSYNC, _pendingVSync);
            PlayerPrefs.SetInt(KEY_FPS, _pendingFps);
            PlayerPrefs.SetFloat(ScreenBrightness.PREF_KEY, _pendingBrightness);
            PlayerPrefs.SetFloat("MasterVolume", _pendingMaster);
            PlayerPrefs.SetFloat("BgmVolume", _pendingBgm);
            PlayerPrefs.SetFloat("SfxVolume", _pendingSfx);
            PlayerPrefs.SetFloat("VoiceVolume", _pendingVoice);
            PlayerPrefs.SetInt(KEY_MUTED, _pendingMuted);
            PlayerPrefs.SetFloat("MouseSensitivity", _pendingSensitivity);
            PlayerPrefs.SetInt("InvertY", _pendingInvertY);
            foreach (KeyValuePair<string, string> pendingKey in _pendingKeys)
            {
                PlayerPrefs.SetString("Key_" + pendingKey.Key, pendingKey.Value);
            }
            PlayerPrefs.Save();

            // ── 실제 반영 ──
            QualitySettings.SetQualityLevel(_pendingQuality, true);
            Screen.SetResolution(_pendingWidth, _pendingHeight, ToFullScreenMode(_pendingScreenMode));
            ApplyFrameSettings(_pendingVSync, _pendingFps);
            ScreenBrightness.Apply(_pendingBrightness);
            AudioListener.volume = _pendingMuted == 1 ? 0f : _pendingMaster;
            // 게임플레이 입력부가 캐싱한 키를 갱신한다 (감도/반전은 소비처가 PlayerPrefs를 직접 읽는다)
            Scripts.KeyBindings.Reload();
            _pendingKeys.Clear(); // 저장 완료 — 이후 표시는 저장값 기준
        }

        private void UpdateScreenModeVisuals()
        {
            SetButtonActiveVisual(btnScreenFull, _pendingScreenMode == 0);
            SetButtonActiveVisual(btnScreenBorderless, _pendingScreenMode == 1);
            SetButtonActiveVisual(btnScreenWindow, _pendingScreenMode == 2);
        }

        private void UpdateQualityVisuals()
        {
            SetButtonActiveVisual(btnQualityLow, _pendingQuality == 0);
            SetButtonActiveVisual(btnQualityMed, _pendingQuality == 1);
            SetButtonActiveVisual(btnQualityHigh, _pendingQuality == 2);
        }

        private void UpdateVSyncVisuals()
        {
            SetButtonActiveVisual(btnVSyncOff, _pendingVSync == 0);
            SetButtonActiveVisual(btnVSyncOn, _pendingVSync == 1);
        }

        /// <summary>VSync ON이면 프레임 제한이 무시되므로 프레임 버튼들을 비활성화해 상태를 드러낸다.</summary>
        private void UpdateFrameRateVisuals()
        {
            bool usable = _pendingVSync == 0;
            SetFrameButton(btnFps30, 30, usable);
            SetFrameButton(btnFps60, 60, usable);
            SetFrameButton(btnFps120, 120, usable);
            SetFrameButton(btnFpsUnlimited, -1, usable);
        }

        private void SetFrameButton(Button btn, int fps, bool usable)
        {
            if (btn == null) return;
            btn.interactable = usable;
            SetButtonActiveVisual(btn, usable && _pendingFps == fps);
        }

        /// <summary>화면 밝기(0.5~1.5) 선택 — pending에만 보관, [적용] 시 전역 오버레이에 반영.</summary>
        private void SetBrightness(float value)
        {
            _pendingBrightness = value;
        }

        // ===== 오디오 탭 (pending — [적용] 시 일괄 반영) =====

        private void SetMasterVolume(float value)
        {
            _pendingMaster = value;
            // 슬라이더를 움직였다면 소리를 들으려는 의도로 보고 음소거를 자동 해제한다 (적용 시 반영)
            if (_pendingMuted == 1)
            {
                _pendingMuted = 0;
                UpdateMuteVisuals();
            }
        }

        private void SetBgmVolume(float value)
        {
            _pendingBgm = value;
        }

        private void SetSfxVolume(float value)
        {
            _pendingSfx = value;
        }

        private void SetVoiceVolume(float value)
        {
            _pendingVoice = value;
        }

        /// <summary>음소거 선택: 전체 볼륨 값은 유지한 채 [적용] 시 AudioListener만 0으로 만든다.</summary>
        private void SetMuted(int muted)
        {
            _pendingMuted = muted;
            UpdateMuteVisuals();
        }

        private void UpdateMuteVisuals()
        {
            bool muted = _pendingMuted == 1;
            SetButtonActiveVisual(btnMuteOff, !muted);
            SetButtonActiveVisual(btnMuteOn, muted);
        }

        // ===== 조작 탭 (pending — [적용] 시 일괄 반영) =====

        /// <summary>마우스 상하 반전 선택: 0=일반, 1=반전. [적용] 시 저장되면 카메라 스크립트가 PlayerPrefs를 읽어 반영한다.</summary>
        private void SetInvertY(int index)
        {
            _pendingInvertY = index;
            UpdateInvertVisuals(index);
        }

        private void UpdateInvertVisuals(int index)
        {
            SetButtonActiveVisual(btnInvertOff, index == 0);
            SetButtonActiveVisual(btnInvertOn, index == 1);
        }

        private void SetMouseSensitivity(float value)
        {
            _pendingSensitivity = value;
            UpdateSensitivityText(value);
        }

        private void UpdateSensitivityText(float value)
        {
            if (sensitivityValueText != null)
            {
                sensitivityValueText.text = value.ToString("F1");
            }
        }

        /// <summary>[기본값 복원]: 감도 2.0, 상하 반전 OFF, 키 7종 기본값을 pending에 담고 UI를 갱신한다. ([적용] 시 실제 반영)</summary>
        private void ResetControlsToDefaults()
        {
            if (isRebinding)
            {
                isRebinding = false;
                currentRebindAction = null;
            }

            if (mouseSensitivitySlider != null) mouseSensitivitySlider.SetValueWithoutNotify(DEFAULT_SENSITIVITY);
            SetMouseSensitivity(DEFAULT_SENSITIVITY);
            SetInvertY(0);

            for (int i = 0; i < KEY_ACTIONS.Length; i++)
            {
                _pendingKeys[KEY_ACTIONS[i]] = KEY_DEFAULTS[i];
                UpdateButtonText(KEY_ACTIONS[i], KEY_DEFAULTS[i]);
            }
        }
    }
}
