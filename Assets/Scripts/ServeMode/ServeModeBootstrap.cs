using System.Collections.Generic;
using AI.Teleop;
using AI.Teleop.Core;
using Gameplay;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 진입점 — 씬의 빈 오브젝트에 이 컴포넌트 하나만 붙이면
    /// 매니저들(손님 생성/배선대/주문번호/텔레옵 녹화)을 자동 구성하고,
    /// 운영자 전용 UI(Canvas_Operator)를 코드로 조립한다.
    /// 시간은 본편 TimeManager를 그대로 사용하며(중복 시계 없음), 시작 시 10:00 영업으로 점프한다.
    /// Canvas_Operator는 Screen Space - Overlay이므로 Main Camera의 RGB 원본에 포함되지 않는다.
    /// (런타임 UI 조립은 CustomerStatusUI/MonitorOrderDisplay와 동일한 프로젝트 규약)
    /// </summary>
    public class ServeModeBootstrap : MonoBehaviour
    {
        // 운영자 단축키 — 본편이 쓰는 키(WASD/E/F/ESC/숫자/F8/F9)와 겹치지 않게 선정
        private const KeyCode KEY_SPAWN_CUSTOMER = KeyCode.F2;
        private const KeyCode KEY_NEXT_DAY = KeyCode.F3;
        private const KeyCode KEY_TOGGLE_RECORDING = KeyCode.F4;

        private ManualCustomerSpawner _spawner;
        private ServingCounterManager _counter;
        private TeleopEpisodeRecorder _recorder;
        private TeleopReplayPlayer _replay;

        private Dropdown _taskDropdown;
        private InputField _orderNumberInput;
        private Button _recordButton;
        private Text _recordButtonLabel;
        private Text _recordingStatusLabel;
        private string _recorderStatusMessage = "수집: 대기";
        private InputField _replayDirectoryInput;
        private Button _replayButton;
        private Text _replayButtonLabel;
        private Text _replayStatusLabel;
        private string _replayStatusMessage = "리플레이: 대기";

        private void Awake()
        {
            // 같은 오브젝트에 매니저들을 부착한다 — 없으면 생성, 이미 붙어 있으면 재사용
            _spawner = GetOrAdd<ManualCustomerSpawner>();
            GetOrAdd<OrderNumberManager>();
            _counter = GetOrAdd<ServingCounterManager>();
            GetOrAdd<ServeModeSeatGuard>();      // 빈 트레이가 남은 좌석에 새 손님 배정 금지
            GetOrAdd<ServeModeTrayIconSync>();   // 트레이 아이콘을 적재 상태에 맞게 갱신
            GetOrAdd<ServeModeCharacterSwap>();  // 플레이어 ↔ AI 직원 스킨 교체
            GetOrAdd<ServeModeCookNpc>();        // 주방 요리사 NPC (스킨 교체 후 AI rig 구동)
            GetOrAdd<ServeModeBinStocker>();     // 재료통 재고 채움 (매일 아침 무작위 60~100%)
            GetOrAdd<ServeModePlayerTweaks>();   // 댄스/달리기/점프 비활성화 + 스태미너 UI 숨김
            GetOrAdd<ServeModeWrongServeHandler>(); // 오배식 트레이: 받아 먹고 화내며 퇴장 (빈 트레이 남김)
            _recorder = GetOrAdd<TeleopEpisodeRecorder>();
            _replay = GetOrAdd<TeleopReplayPlayer>();

            // 자동 스폰 차단은 ManualCustomerSpawner가 담당한다 (스포너 컴포넌트 자체는 켜둠 —
            // 대기줄 착석/퇴장 정리 로직이 Update에서 계속 돌아야 하기 때문)
            // 트레이 번호 배지는 본편 규약 그대로 KitchenZone 안에서만 보인다 —
            // 서빙 데이터도 실제 게임과 같은 표시 규칙으로 수집되어야 하기 때문 (존 제거했다가 원복)
            BuildOperatorCanvas();

            _recorder.RecordingStateChanged -= HandleRecordingStateChanged;
            _recorder.RecordingStateChanged += HandleRecordingStateChanged;
            _replay.ReplayCompleted -= HandleReplayCompleted;
            _replay.ReplayCompleted += HandleReplayCompleted;
            RefreshRecordingUi();
            RefreshReplayUi();
        }

        private void Start()
        {
            // 서빙 모드는 준비 단계(08~10시) 없이 곧바로 10:00 영업 시작 (기존 코드 무수정 — 브리지 사용)
            ServeModeTimeBridge.JumpToOpen();
        }

        private void Update()
        {
            // 운영자 단축키 — 버튼과 동일한 동작 (마우스 조준을 풀지 않고 조작하기 위함)
            if (Input.GetKeyDown(KEY_SPAWN_CUSTOMER))
            {
                _spawner.SpawnCustomer();
            }
            if (Input.GetKeyDown(KEY_NEXT_DAY))
            {
                AdvanceToNextDay();
            }
            if (Input.GetKeyDown(KEY_TOGGLE_RECORDING))
            {
                ToggleRecording();
            }

            // Recorder는 flush 시작 이벤트를 별도로 발행하지 않으므로 공개 상태도 함께 반영한다.
            RefreshRecordingUi();
            RefreshReplayUi();
        }

        private void OnDestroy()
        {
            if (_recorder != null)
            {
                _recorder.RecordingStateChanged -= HandleRecordingStateChanged;
            }
            if (_replay != null)
            {
                _replay.ReplayCompleted -= HandleReplayCompleted;
            }
        }

        private T GetOrAdd<T>() where T : Component
        {
            T found = GetComponent<T>();
            return found != null ? found : gameObject.AddComponent<T>();
        }

        /// <summary>다음날 10:00으로 전환 — 마감(18:00) 상태에서만 동작한다.</summary>
        private void AdvanceToNextDay()
        {
            if (TimeManager.Instance == null)
            {
                return;
            }
            if (TimeManager.Instance.Phase != DayPhase.Closed)
            {
                Debug.LogWarning("[ServeModeBootstrap] 아직 영업 중이라 다음날로 넘어갈 수 없습니다.");
                return;
            }
            ServeModeTimeBridge.JumpToOpen();

            // 새 하루는 깨끗한 배선대로 시작 — 어제 남은 트레이(배선대/깔개/테이블)를 전부 회수한다
            if (_counter != null)
            {
                _counter.CollectAllTraysToStack();
            }
        }

        /// <summary>운영자 전용 캔버스에 핵심 수집 조작만 압축해 표시한다.</summary>
        private void BuildOperatorCanvas()
        {
            // 캔버스 루트(Overlay)는 실제 플레이 카메라의 RenderTexture에 합성되지 않는다.
            var canvasGo = new GameObject("Canvas_Operator");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasGo.AddComponent<GraphicRaycaster>();

            // Dropdown과 InputField를 조작할 EventSystem이 씬에 없을 때만 생성한다.
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var eventSystemGo = new GameObject("EventSystem");
                eventSystemGo.AddComponent<EventSystem>();
                eventSystemGo.AddComponent<StandaloneInputModule>();
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 설명문을 제거하고 핵심 조작 요소만 일정한 간격으로 배치한다.
            Transform panel = CreateOperatorPanel(canvasGo.transform);

            CreateButton(
                panel,
                font,
                "손님 생성 [F2]",
                new Vector2(16f, 180f),
                _spawner.SpawnCustomer);

            CreateButton(
                panel,
                font,
                "다음 날 [F3]",
                new Vector2(16f, 140f),
                AdvanceToNextDay);

            Text collectionSection = CreateLabel(
                panel,
                font,
                "CollectionSectionLabel",
                "에피소드 수집",
                new Vector2(16f, 98f),
                new Vector2(328f, 22f),
                TextAnchor.MiddleLeft,
                16);
            collectionSection.fontStyle = FontStyle.Bold;
            collectionSection.color = new Color(0.4f, 0.76f, 1f);

            CreateLabel(
                panel,
                font,
                "TaskTypeLabel",
                "작업 종류",
                new Vector2(16f, 70f),
                new Vector2(88f, 30f),
                TextAnchor.MiddleLeft,
                15);
            _taskDropdown = CreateTaskDropdown(
                panel,
                font,
                new Vector2(112f, 70f));

            CreateLabel(
                panel,
                font,
                "OrderNumberLabel",
                "주문 번호",
                new Vector2(16f, 34f),
                new Vector2(88f, 30f),
                TextAnchor.MiddleLeft,
                15);
            _orderNumberInput = CreateOrderNumberInput(
                panel,
                font,
                new Vector2(112f, 34f));

            _recordButtonLabel = CreateButton(
                panel,
                font,
                "수집 시작 [F4]",
                new Vector2(16f, -4f),
                ToggleRecording);
            _recordButton = _recordButtonLabel.GetComponentInParent<Button>();

            _recordingStatusLabel = CreateLabel(
                panel,
                font,
                "RecordingStatusLabel",
                _recorderStatusMessage,
                new Vector2(16f, -42f),
                new Vector2(328f, 20f),
                TextAnchor.MiddleLeft,
                14);

            _replayDirectoryInput = CreateReplayDirectoryInput(
                panel,
                font,
                new Vector2(16f, -70f));
            _replayButtonLabel = CreateButton(
                panel,
                font,
                "리플레이 시작",
                new Vector2(16f, -106f),
                ToggleReplay);
            _replayButton = _replayButtonLabel.GetComponentInParent<Button>();

            _replayStatusLabel = CreateLabel(
                panel,
                font,
                "ReplayStatusLabel",
                _replayStatusMessage,
                new Vector2(16f, -144f),
                new Vector2(328f, 20f),
                TextAnchor.MiddleLeft,
                14);

            _taskDropdown.onValueChanged.AddListener(HandleTaskSelectionChanged);
            HandleTaskSelectionChanged(_taskDropdown.value);
        }

        /// <summary>F4로 에피소드 수집을 시작하거나 종료한다.</summary>
        private void ToggleRecording()
        {
            if (_recorder == null)
            {
                SetRecorderStatus("수집: 오류");
                return;
            }

            if (_recorder.IsFinalizing)
            {
                SetRecorderStatus("수집: 저장 중");
                return;
            }

            if (_recorder.IsRecording)
            {
                _recorder.RequestManualStop();
                SetRecorderStatus("수집: 종료 중");
                return;
            }

            TeleopTaskType taskType = GetSelectedTaskType();
            int orderNumber = -1;
            if (taskType == TeleopTaskType.Serve)
            {
                // 사람이 입력한 값이 아니라 배선대 모니터와 같은 TrayOrderTag 원본을 사용한다.
                // 따라서 화면에 보이는 음식 번호와 에피소드 manifest의 목표 번호가 항상 일치한다.
                string trayError = "배선대 관리자를 찾을 수 없습니다.";
                if (_counter == null ||
                    !_counter.TryGetCurrentTrayOrderNumber(out orderNumber, out trayError))
                {
                    string reason = string.IsNullOrWhiteSpace(trayError)
                        ? "배선대 번호를 확인할 수 없습니다."
                        : trayError;
                    SetRecorderStatus("수집: 배선대 번호 오류");
                    Debug.LogWarning(
                        "[ServeModeBootstrap] 텔레옵 에피소드 시작 거부: " + reason,
                        this);
                    return;
                }

                if (_orderNumberInput != null)
                {
                    _orderNumberInput.text = orderNumber.ToString();
                }
            }

            if (!_recorder.TryBeginEpisode(taskType, orderNumber, out string error))
            {
                string reason = string.IsNullOrWhiteSpace(error)
                    ? "알 수 없는 오류"
                    : error;
                SetRecorderStatus("수집: 오류");
                Debug.LogError(
                    "[ServeModeBootstrap] 텔레옵 에피소드 시작 실패: " + reason,
                    this);
            }
        }

        private void HandleRecordingStateChanged(bool isRecording, string detail)
        {
            if (isRecording)
            {
                SetRecorderStatus("수집: 진행 중");
                return;
            }

            SetRecorderStatus("수집: 대기");

            if (_replayDirectoryInput != null &&
                string.IsNullOrWhiteSpace(_replayDirectoryInput.text) &&
                _recorder != null &&
                !string.IsNullOrWhiteSpace(_recorder.CompletedEpisodeDirectory))
            {
                _replayDirectoryInput.text = _recorder.CompletedEpisodeDirectory;
            }
        }

        /// <summary>완료 에피소드 리플레이를 시작하거나 현재 리플레이를 중단한다.</summary>
        private void ToggleReplay()
        {
            if (_replay == null)
            {
                SetReplayStatus("리플레이: 오류");
                return;
            }

            if (_replay.IsReplaying)
            {
                _replay.RequestStop();
                SetReplayStatus("리플레이: 중단 중");
                return;
            }

            if (_recorder != null && (_recorder.IsRecording || _recorder.IsFinalizing))
            {
                SetReplayStatus("리플레이: 수집 종료 필요");
                return;
            }

            string episodeDirectory = _replayDirectoryInput != null
                ? _replayDirectoryInput.text.Trim()
                : string.Empty;
            if (string.IsNullOrWhiteSpace(episodeDirectory) && _recorder != null)
            {
                episodeDirectory = _recorder.CompletedEpisodeDirectory;
            }

            if (string.IsNullOrWhiteSpace(episodeDirectory))
            {
                SetReplayStatus("리플레이: 경로 필요");
                return;
            }

            if (!_replay.TryBeginReplay(episodeDirectory, out string error))
            {
                string reason = string.IsNullOrWhiteSpace(error)
                    ? "알 수 없는 오류"
                    : error;
                SetReplayStatus("리플레이: 오류");
                Debug.LogError(
                    "[ServeModeBootstrap] 텔레옵 리플레이 시작 실패: " + reason,
                    this);
                return;
            }

            SetReplayStatus("리플레이: 진행 중");
        }

        private void HandleReplayCompleted(TeleopReplayResult result)
        {
            SetReplayStatus(result.passed
                ? "리플레이: 완료"
                : "리플레이: 실패");
        }

        private void HandleTaskSelectionChanged(int selectedIndex)
        {
            RefreshRecordingUi();
        }

        private TeleopTaskType GetSelectedTaskType()
        {
            return _taskDropdown != null && _taskDropdown.value == 1
                ? TeleopTaskType.CollectAndReturnTray
                : TeleopTaskType.Serve;
        }

        private void SetRecorderStatus(string message)
        {
            _recorderStatusMessage = message;
            RefreshRecordingUi();
        }

        private void SetReplayStatus(string message)
        {
            _replayStatusMessage = message;
            RefreshReplayUi();
        }

        private void RefreshRecordingUi()
        {
            bool isRecording = _recorder != null && _recorder.IsRecording;
            bool isFinalizing = _recorder != null && _recorder.IsFinalizing;
            bool isReplaying = _replay != null && _replay.IsReplaying;
            bool isIdle = !isRecording && !isFinalizing && !isReplaying;

            if (_recordButtonLabel != null)
            {
                string buttonLabel = isFinalizing
                    ? "저장 중"
                    : isRecording ? "수집 종료 [F4]" : "수집 시작 [F4]";
                if (_recordButtonLabel.text != buttonLabel)
                {
                    _recordButtonLabel.text = buttonLabel;
                }
            }

            if (_recordButton != null)
            {
                _recordButton.interactable = !isFinalizing && !isReplaying;
            }

            if (_taskDropdown != null)
            {
                _taskDropdown.interactable = isIdle;
            }

            if (_orderNumberInput != null)
            {
                _orderNumberInput.interactable =
                    isIdle && GetSelectedTaskType() == TeleopTaskType.Serve;
            }

            if (_recordingStatusLabel != null)
            {
                string status = isFinalizing
                    ? "수집: 저장 중"
                    : _recorderStatusMessage;
                if (_recordingStatusLabel.text != status)
                {
                    _recordingStatusLabel.text = status;
                }
            }
        }

        private void RefreshReplayUi()
        {
            bool recorderBusy =
                _recorder != null && (_recorder.IsRecording || _recorder.IsFinalizing);
            bool isReplaying = _replay != null && _replay.IsReplaying;

            if (_replayButtonLabel != null)
            {
                string label = isReplaying ? "리플레이 중단" : "리플레이 시작";
                if (_replayButtonLabel.text != label)
                {
                    _replayButtonLabel.text = label;
                }
            }

            if (_replayButton != null)
            {
                _replayButton.interactable = _replay != null && !recorderBusy;
            }

            if (_replayDirectoryInput != null)
            {
                _replayDirectoryInput.interactable = !recorderBusy && !isReplaying;
            }

            if (_replayStatusLabel != null &&
                _replayStatusLabel.text != _replayStatusMessage)
            {
                _replayStatusLabel.text = _replayStatusMessage;
            }
        }

        /// <summary>운영 UI의 고대비 배경 패널을 생성한다.</summary>
        private static Transform CreateOperatorPanel(Transform parent)
        {
            var panel = new GameObject("Panel_Operator");
            panel.transform.SetParent(parent, false);
            var rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(12f, 380f);
            rect.sizeDelta = new Vector2(360f, 390f);

            var image = panel.AddComponent<Image>();
            image.color = new Color(0.035f, 0.055f, 0.09f, 0.94f);
            image.raycastTarget = false;

            var outline = panel.AddComponent<Outline>();
            outline.effectColor = new Color(0.22f, 0.52f, 0.75f, 0.75f);
            outline.effectDistance = new Vector2(2f, -2f);
            return panel.transform;
        }

        /// <summary>압축형 운영 버튼을 만들고 클릭 동작을 연결한다.</summary>
        private Text CreateButton(
            Transform parent,
            Font font,
            string label,
            Vector2 anchoredPosition,
            UnityAction onClick)
        {
            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            SetLeftMiddle(rect, anchoredPosition, new Vector2(328f, 34f));

            var image = go.AddComponent<Image>();
            image.color = new Color(0.12f, 0.28f, 0.43f, 1f);
            var button = go.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.72f, 0.82f, 0.92f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(0.42f, 0.46f, 0.52f, 0.7f);
            button.colors = colors;
            button.onClick.AddListener(onClick);

            Text text = CreateStretchText(go.transform, font, "Label", 16, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold;
            text.text = label;
            return text;
        }

        private Text CreateLabel(
            Transform parent,
            Font font,
            string objectName,
            string label,
            Vector2 anchoredPosition,
            Vector2 size,
            TextAnchor alignment,
            int fontSize)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            SetLeftMiddle(rect, anchoredPosition, size);

            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = alignment;
            text.text = label;
            return text;
        }

        private Dropdown CreateTaskDropdown(
            Transform parent,
            Font font,
            Vector2 anchoredPosition)
        {
            // Unity UI 패키지의 공식 런타임 팩토리를 사용해 펼침 목록의
            // Template/Viewport/Item 계층과 Toggle 연결을 빠짐없이 구성한다.
            GameObject root = DefaultControls.CreateDropdown(new DefaultControls.Resources());
            root.name = "Dropdown_TaskType";
            root.transform.SetParent(parent, false);
            var rootRect = root.GetComponent<RectTransform>();
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(232f, 30f));

            var rootImage = root.GetComponent<Image>();
            rootImage.type = Image.Type.Simple;
            rootImage.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
            var dropdown = root.GetComponent<Dropdown>();
            dropdown.targetGraphic = rootImage;
            dropdown.options = new List<Dropdown.OptionData>
            {
                new Dropdown.OptionData("서빙"),
                new Dropdown.OptionData("빈 트레이 회수"),
            };
            dropdown.value = 0;

            Text[] texts = root.GetComponentsInChildren<Text>(true);
            for (int index = 0; index < texts.Length; index++)
            {
                texts[index].font = font;
                texts[index].fontSize = 14;
            }
            dropdown.captionText.color = Color.white;
            dropdown.itemText.color = Color.white;

            // 기본 Dropdown Template의 흰 배경은 운영자 패널과 대비가 낮다.
            // 실제 항목을 복제하는 원본 Template에 색을 지정해 펼친 목록에도 동일하게 반영한다.
            Transform template = root.transform.Find("Template");
            if (template != null)
            {
                Image templateImage = template.GetComponent<Image>();
                if (templateImage != null)
                {
                    templateImage.color = new Color(0.06f, 0.1f, 0.16f, 0.98f);
                }

                Transform item = template.Find("Viewport/Content/Item");
                if (item != null)
                {
                    Transform itemBackground = item.Find("Item Background");
                    Image itemBackgroundImage = itemBackground != null
                        ? itemBackground.GetComponent<Image>()
                        : null;
                    if (itemBackgroundImage != null)
                    {
                        itemBackgroundImage.color = new Color(0.12f, 0.28f, 0.43f, 1f);
                    }

                    Text itemLabel = item.GetComponentInChildren<Text>(true);
                    if (itemLabel != null)
                    {
                        itemLabel.color = Color.white;
                    }

                    Toggle itemToggle = item.GetComponent<Toggle>();
                    if (itemToggle != null)
                    {
                        ColorBlock colors = itemToggle.colors;
                        colors.normalColor = Color.white;
                        colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1f);
                        colors.pressedColor = new Color(0.72f, 0.82f, 0.92f, 1f);
                        colors.selectedColor = colors.highlightedColor;
                        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.7f);
                        itemToggle.colors = colors;
                    }
                }
            }

            // null Sprite로 만든 기본 Arrow 대신 항상 표시되는 문자 화살표를 사용한다.
            Transform arrowTransform = root.transform.Find("Arrow");
            if (arrowTransform != null)
            {
                Image arrowImage = arrowTransform.GetComponent<Image>();
                if (arrowImage != null)
                {
                    arrowImage.enabled = false;
                }

                // Image와 Text는 같은 UI 오브젝트에 공존할 수 없으므로 문자 화살표를 자식으로 분리한다.
                var arrowTextObject = new GameObject(
                    "ArrowText",
                    typeof(RectTransform),
                    typeof(Text));
                arrowTextObject.transform.SetParent(arrowTransform, false);
                var arrowTextRect = arrowTextObject.GetComponent<RectTransform>();
                arrowTextRect.anchorMin = Vector2.zero;
                arrowTextRect.anchorMax = Vector2.one;
                arrowTextRect.offsetMin = Vector2.zero;
                arrowTextRect.offsetMax = Vector2.zero;

                var arrowText = arrowTextObject.GetComponent<Text>();
                arrowText.font = font;
                arrowText.fontSize = 15;
                arrowText.color = Color.white;
                arrowText.alignment = TextAnchor.MiddleCenter;
                arrowText.text = "▼";
            }

            dropdown.RefreshShownValue();
            return dropdown;
        }

        private InputField CreateOrderNumberInput(
            Transform parent,
            Font font,
            Vector2 anchoredPosition)
        {
            GameObject root = DefaultControls.CreateInputField(new DefaultControls.Resources());
            root.name = "InputField_OrderNumber";
            root.transform.SetParent(parent, false);
            var rootRect = root.GetComponent<RectTransform>();
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(232f, 30f));

            var image = root.GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
            var input = root.GetComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 3;
            input.readOnly = true;

            input.textComponent.font = font;
            input.textComponent.fontSize = 15;
            input.textComponent.color = Color.white;
            var placeholder = input.placeholder as Text;
            if (placeholder != null)
            {
                placeholder.font = font;
                placeholder.fontSize = 14;
                placeholder.color = new Color(1f, 1f, 1f, 0.45f);
                placeholder.text = "자동";
            }

            input.text = string.Empty;
            return input;
        }

        private InputField CreateReplayDirectoryInput(
            Transform parent,
            Font font,
            Vector2 anchoredPosition)
        {
            GameObject root = DefaultControls.CreateInputField(new DefaultControls.Resources());
            root.name = "InputField_ReplayEpisodeDirectory";
            root.transform.SetParent(parent, false);
            var rootRect = root.GetComponent<RectTransform>();
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(328f, 30f));

            var image = root.GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
            var input = root.GetComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = InputField.ContentType.Standard;
            input.lineType = InputField.LineType.SingleLine;

            input.textComponent.font = font;
            input.textComponent.fontSize = 13;
            input.textComponent.color = Color.white;
            var placeholder = input.placeholder as Text;
            if (placeholder != null)
            {
                placeholder.font = font;
                placeholder.fontSize = 13;
                placeholder.color = new Color(1f, 1f, 1f, 0.45f);
                placeholder.text = "리플레이 에피소드 경로";
            }

            input.text = string.Empty;
            return input;
        }

        private static Text CreateStretchText(
            Transform parent,
            Font font,
            string objectName,
            int fontSize,
            TextAnchor alignment)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            SetStretch(rect, Vector2.zero, Vector2.zero);

            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = alignment;
            return text;
        }

        /// <summary>RectTransform을 화면 왼쪽 중앙 앵커 기준으로 배치한다 (기존 HUD 회피).</summary>
        private static void SetLeftMiddle(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        private static void SetStretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }
}
