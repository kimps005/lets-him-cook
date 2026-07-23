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
    /// Canvas_Operator는 Screen Space - Overlay이므로 TeleopWorkerRig 카메라의 RGB 원본에 포함되지 않는다.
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
        private string _recorderStatusMessage = "상태: 대기";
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

        /// <summary>운영자 전용 캔버스와 텔레옵 작업 선택 UI를 코드로 조립한다.</summary>
        private void BuildOperatorCanvas()
        {
            // 캔버스 루트 (Overlay → 텔레옵 카메라 RenderTexture에는 찍히지 않음)
            var canvasGo = new GameObject("Canvas_Operator");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasGo.AddComponent<GraphicRaycaster>();

            // 버튼·Dropdown·InputField 클릭에 필요한 EventSystem이 씬에 없으면 만들어준다.
            // EventSystem.current는 Awake 시점에 미등록일 수 있어 씬 검색으로 확인한다.
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var eventSystemGo = new GameObject("EventSystem");
                eventSystemGo.AddComponent<EventSystem>();
                eventSystemGo.AddComponent<StandaloneInputModule>();
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 왼쪽 중앙 세로 배치 — 기존 게임 HUD(왼쪽 위 시간/돈)와 겹치지 않는 위치.
            // 시간 표시는 본편 HUD가 이미 하므로 별도 시계는 두지 않는다.
            CreateButton(
                canvasGo.transform,
                font,
                "손님 생성 [F2]",
                new Vector2(20f, 115f),
                _spawner.SpawnCustomer);
            CreateButton(
                canvasGo.transform,
                font,
                "다음날 [F3] (18시 이후)",
                new Vector2(20f, 60f),
                AdvanceToNextDay);

            CreateLabel(
                canvasGo.transform,
                font,
                "TaskTypeLabel",
                "작업 종류",
                new Vector2(20f, 5f),
                new Vector2(100f, 45f),
                TextAnchor.MiddleLeft,
                18);
            _taskDropdown = CreateTaskDropdown(
                canvasGo.transform,
                font,
                new Vector2(125f, 5f));

            CreateLabel(
                canvasGo.transform,
                font,
                "OrderNumberLabel",
                "주문 번호",
                new Vector2(20f, -50f),
                new Vector2(100f, 45f),
                TextAnchor.MiddleLeft,
                18);
            _orderNumberInput = CreateOrderNumberInput(
                canvasGo.transform,
                font,
                new Vector2(125f, -50f));

            _recordButtonLabel = CreateButton(
                canvasGo.transform,
                font,
                "수집 시작 [F4]",
                new Vector2(20f, -105f),
                ToggleRecording);
            _recordButton = _recordButtonLabel.GetComponentInParent<Button>();

            _recordingStatusLabel = CreateLabel(
                canvasGo.transform,
                font,
                "RecordingStatusLabel",
                _recorderStatusMessage,
                new Vector2(20f, -160f),
                new Vector2(420f, 75f),
                TextAnchor.UpperLeft,
                16);
            _recordingStatusLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            _recordingStatusLabel.verticalOverflow = VerticalWrapMode.Overflow;

            CreateLabel(
                canvasGo.transform,
                font,
                "ReplayDirectoryLabel",
                "리플레이 에피소드 디렉터리",
                new Vector2(20f, -250f),
                new Vector2(420f, 35f),
                TextAnchor.MiddleLeft,
                17);
            _replayDirectoryInput = CreateReplayDirectoryInput(
                canvasGo.transform,
                font,
                new Vector2(20f, -285f));
            _replayButtonLabel = CreateButton(
                canvasGo.transform,
                font,
                "리플레이 시작",
                new Vector2(20f, -340f),
                ToggleReplay);
            _replayButton = _replayButtonLabel.GetComponentInParent<Button>();
            _replayStatusLabel = CreateLabel(
                canvasGo.transform,
                font,
                "ReplayStatusLabel",
                _replayStatusMessage,
                new Vector2(20f, -395f),
                new Vector2(420f, 90f),
                TextAnchor.UpperLeft,
                16);
            _replayStatusLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            _replayStatusLabel.verticalOverflow = VerticalWrapMode.Overflow;

            _taskDropdown.onValueChanged.AddListener(HandleTaskSelectionChanged);
            HandleTaskSelectionChanged(_taskDropdown.value);
        }

        /// <summary>F4와 운영자 버튼이 공유하는 단일 에피소드 토글 진입점이다.</summary>
        private void ToggleRecording()
        {
            if (_recorder == null)
            {
                SetRecorderStatus("상태: 시작 실패 - TeleopEpisodeRecorder가 없습니다.");
                return;
            }

            if (_recorder.IsFinalizing)
            {
                SetRecorderStatus("상태: 저장 및 무결성 검사가 끝날 때까지 기다려 주세요.");
                return;
            }

            if (_recorder.IsRecording)
            {
                _recorder.RequestManualStop();
                SetRecorderStatus("상태: 수동 종료 요청을 처리 중입니다.");
                return;
            }

            TeleopTaskType taskType = GetSelectedTaskType();
            int orderNumber = -1;
            if (taskType == TeleopTaskType.Serve &&
                (!int.TryParse(_orderNumberInput.text, out orderNumber) || orderNumber <= 0))
            {
                SetRecorderStatus("상태: 시작 실패 - 서빙 주문 번호는 1 이상의 정수여야 합니다.");
                return;
            }

            if (!_recorder.TryBeginEpisode(taskType, orderNumber, out string error))
            {
                string reason = string.IsNullOrWhiteSpace(error)
                    ? "알 수 없는 오류"
                    : error;
                SetRecorderStatus("상태: 시작 실패 - " + reason);
                Debug.LogError(
                    "[ServeModeBootstrap] 텔레옵 에피소드 시작 실패: " + reason,
                    this);
            }
        }

        private void HandleRecordingStateChanged(bool isRecording, string detail)
        {
            if (isRecording)
            {
                SetRecorderStatus(string.IsNullOrWhiteSpace(detail)
                    ? "상태: 녹화 중"
                    : "상태: 녹화 중 - " + detail);
                return;
            }

            SetRecorderStatus(string.IsNullOrWhiteSpace(detail)
                ? "상태: 대기"
                : "상태: 마지막 종료 결과 - " + detail);

            if (_replayDirectoryInput != null &&
                string.IsNullOrWhiteSpace(_replayDirectoryInput.text) &&
                _recorder != null &&
                !string.IsNullOrWhiteSpace(_recorder.CompletedEpisodeDirectory))
            {
                _replayDirectoryInput.text = _recorder.CompletedEpisodeDirectory;
            }
        }

        /// <summary>운영자 UI에서 완료 에피소드 리플레이를 시작하거나 현재 리플레이를 중단한다.</summary>
        private void ToggleReplay()
        {
            if (_replay == null)
            {
                SetReplayStatus("리플레이: 시작 실패 - TeleopReplayPlayer가 없습니다.");
                return;
            }

            if (_replay.IsReplaying)
            {
                _replay.RequestStop();
                SetReplayStatus("리플레이: 운영자 중단 요청을 처리했습니다.");
                return;
            }

            if (_recorder != null && (_recorder.IsRecording || _recorder.IsFinalizing))
            {
                SetReplayStatus("리플레이: 수집 또는 저장이 끝난 뒤 시작해 주세요.");
                return;
            }

            string episodeDirectory = _replayDirectoryInput != null
                ? _replayDirectoryInput.text.Trim()
                : string.Empty;
            if (string.IsNullOrWhiteSpace(episodeDirectory) &&
                _recorder != null)
            {
                episodeDirectory = _recorder.CompletedEpisodeDirectory;
            }

            if (string.IsNullOrWhiteSpace(episodeDirectory))
            {
                SetReplayStatus("리플레이: 완료 에피소드 디렉터리를 입력해 주세요.");
                return;
            }

            if (!_replay.TryBeginReplay(episodeDirectory, out string error))
            {
                string reason = string.IsNullOrWhiteSpace(error)
                    ? "알 수 없는 오류"
                    : error;
                SetReplayStatus("리플레이: 시작 실패 - " + reason);
                Debug.LogError(
                    "[ServeModeBootstrap] 텔레옵 리플레이 시작 실패: " + reason,
                    this);
                return;
            }

            SetReplayStatus("리플레이: 실행 중 - " + episodeDirectory);
        }

        private void HandleReplayCompleted(TeleopReplayResult result)
        {
            SetReplayStatus(result.passed
                ? $"리플레이: 통과 - 위치 오차 {result.positionErrorMeters:F3}m"
                : "리플레이: 실패 - " + result.failureReason);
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
                    ? "저장 중..."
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
                    ? "상태: 저장 큐 flush 및 무결성 검사 중"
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

        /// <summary>왼쪽 중앙 앵커 기준의 버튼을 만들고 클릭 동작을 연결한다. 라벨 Text를 반환.</summary>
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
            SetLeftMiddle(rect, anchoredPosition, new Vector2(260f, 45f));

            var image = go.AddComponent<Image>();
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.9f);
            var button = go.AddComponent<Button>();
            button.onClick.AddListener(onClick);

            Text text = CreateStretchText(go.transform, font, "Label", 20, TextAnchor.MiddleCenter);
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
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(155f, 45f));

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
                texts[index].fontSize = 17;
            }
            dropdown.captionText.color = Color.white;
            dropdown.itemText.color = Color.black;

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
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(155f, 45f));

            var image = root.GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
            var input = root.GetComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 3;

            input.textComponent.font = font;
            input.textComponent.fontSize = 18;
            input.textComponent.color = Color.white;
            var placeholder = input.placeholder as Text;
            if (placeholder != null)
            {
                placeholder.font = font;
                placeholder.fontSize = 17;
                placeholder.color = new Color(1f, 1f, 1f, 0.45f);
                placeholder.text = "1 이상의 번호";
            }

            input.text = "1";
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
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(420f, 45f));

            var image = root.GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
            var input = root.GetComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = InputField.ContentType.Standard;
            input.lineType = InputField.LineType.SingleLine;

            input.textComponent.font = font;
            input.textComponent.fontSize = 15;
            input.textComponent.color = Color.white;
            var placeholder = input.placeholder as Text;
            if (placeholder != null)
            {
                placeholder.font = font;
                placeholder.fontSize = 15;
                placeholder.color = new Color(1f, 1f, 1f, 0.45f);
                placeholder.text = "완료 에피소드 절대 경로";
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
