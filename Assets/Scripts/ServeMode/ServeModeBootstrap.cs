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
            // 캔버스 루트(Overlay)는 실제 플레이 카메라의 RenderTexture에 합성되지 않는다.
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

            // 반투명 배경 위에 기능을 묶어 월드 배경의 명암과 무관하게 읽을 수 있게 한다.
            Transform panel = CreateOperatorPanel(canvasGo.transform);
            Text title = CreateLabel(
                panel,
                font,
                "OperatorTitle",
                "ServeMode 데이터 수집",
                new Vector2(24f, 420f),
                new Vector2(422f, 42f),
                TextAnchor.MiddleLeft,
                24);
            title.fontStyle = FontStyle.Bold;
            title.color = new Color(0.78f, 0.9f, 1f);

            Text captureNotice = CreateLabel(
                panel,
                font,
                "CaptureNotice",
                "● 저장되는 RGB에는 이 운영자 패널이 포함되지 않습니다.",
                new Vector2(24f, 375f),
                new Vector2(422f, 44f),
                TextAnchor.UpperLeft,
                15);
            captureNotice.color = new Color(0.5f, 1f, 0.72f);
            captureNotice.horizontalOverflow = HorizontalWrapMode.Wrap;

            CreateButton(
                panel,
                font,
                "손님 생성 [F2]",
                new Vector2(24f, 320f),
                _spawner.SpawnCustomer);
            CreateDescription(
                panel,
                font,
                "한 명을 즉시 입장시킵니다. 자동 손님 생성은 계속 꺼져 있습니다.",
                new Vector2(24f, 268f));

            CreateButton(
                panel,
                font,
                "다음날 [F3] (18시 이후)",
                new Vector2(24f, 225f),
                AdvanceToNextDay);
            CreateDescription(
                panel,
                font,
                "영업 종료 후 10시로 전환하고 남아 있는 트레이를 회수합니다.",
                new Vector2(24f, 173f));

            Text collectionSection = CreateLabel(
                panel,
                font,
                "CollectionSectionLabel",
                "에피소드 수집",
                new Vector2(24f, 130f),
                new Vector2(422f, 34f),
                TextAnchor.MiddleLeft,
                19);
            collectionSection.fontStyle = FontStyle.Bold;
            collectionSection.color = new Color(0.4f, 0.76f, 1f);

            CreateLabel(
                panel,
                font,
                "TaskTypeLabel",
                "작업 종류",
                new Vector2(24f, 88f),
                new Vector2(100f, 45f),
                TextAnchor.MiddleLeft,
                18);
            _taskDropdown = CreateTaskDropdown(
                panel,
                font,
                new Vector2(137f, 88f));

            CreateLabel(
                panel,
                font,
                "OrderNumberLabel",
                "주문 번호",
                new Vector2(24f, 33f),
                new Vector2(100f, 45f),
                TextAnchor.MiddleLeft,
                18);
            _orderNumberInput = CreateOrderNumberInput(
                panel,
                font,
                new Vector2(137f, 33f));

            _recordButtonLabel = CreateButton(
                panel,
                font,
                "수집 시작 [F4]",
                new Vector2(24f, -22f),
                ToggleRecording);
            _recordButton = _recordButtonLabel.GetComponentInParent<Button>();
            CreateDescription(
                panel,
                font,
                "플레이어 시점 RGB와 WASD·마우스·F, 상태·판정 데이터를 10Hz로 기록합니다.",
                new Vector2(24f, -74f));

            _recordingStatusLabel = CreateLabel(
                panel,
                font,
                "RecordingStatusLabel",
                _recorderStatusMessage,
                new Vector2(24f, -112f),
                new Vector2(422f, 56f),
                TextAnchor.UpperLeft,
                16);
            _recordingStatusLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            _recordingStatusLabel.verticalOverflow = VerticalWrapMode.Overflow;

            Text replaySection = CreateLabel(
                panel,
                font,
                "ReplayDirectoryLabel",
                "리플레이 에피소드 디렉터리",
                new Vector2(24f, -178f),
                new Vector2(422f, 34f),
                TextAnchor.MiddleLeft,
                19);
            replaySection.fontStyle = FontStyle.Bold;
            replaySection.color = new Color(0.4f, 0.76f, 1f);

            CreateLabel(
                panel,
                font,
                "ReplayPathHelpLabel",
                "완료된 에피소드 폴더 경로",
                new Vector2(24f, -215f),
                new Vector2(422f, 30f),
                TextAnchor.MiddleLeft,
                15);
            _replayDirectoryInput = CreateReplayDirectoryInput(
                panel,
                font,
                new Vector2(24f, -250f));
            _replayButtonLabel = CreateButton(
                panel,
                font,
                "리플레이 시작",
                new Vector2(24f, -305f),
                ToggleReplay);
            _replayButton = _replayButtonLabel.GetComponentInParent<Button>();
            CreateDescription(
                panel,
                font,
                "저장된 행동을 TeleopWorkerRig로 재생해 위치·상태 일치 여부를 검사합니다.",
                new Vector2(24f, -357f));

            _replayStatusLabel = CreateLabel(
                panel,
                font,
                "ReplayStatusLabel",
                _replayStatusMessage,
                new Vector2(24f, -397f),
                new Vector2(422f, 60f),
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

        /// <summary>운영 UI의 고대비 배경 패널을 생성한다.</summary>
        private static Transform CreateOperatorPanel(Transform parent)
        {
            var panel = new GameObject("Panel_Operator");
            panel.transform.SetParent(parent, false);
            var rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-12f, 480f);
            rect.sizeDelta = new Vector2(470f, 920f);

            var image = panel.AddComponent<Image>();
            image.color = new Color(0.035f, 0.055f, 0.09f, 0.94f);
            image.raycastTarget = false;

            var outline = panel.AddComponent<Outline>();
            outline.effectColor = new Color(0.22f, 0.52f, 0.75f, 0.75f);
            outline.effectDistance = new Vector2(2f, -2f);
            return panel.transform;
        }

        /// <summary>버튼 아래에 표시할 보조 설명을 생성한다.</summary>
        private Text CreateDescription(
            Transform parent,
            Font font,
            string description,
            Vector2 anchoredPosition)
        {
            Text text = CreateLabel(
                parent,
                font,
                "Description",
                description,
                anchoredPosition,
                new Vector2(422f, 38f),
                TextAnchor.UpperLeft,
                14);
            text.color = new Color(0.74f, 0.8f, 0.88f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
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
            SetLeftMiddle(rect, anchoredPosition, new Vector2(422f, 45f));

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

            Text text = CreateStretchText(go.transform, font, "Label", 20, TextAnchor.MiddleCenter);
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
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(309f, 45f));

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
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(309f, 45f));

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
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(422f, 45f));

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
