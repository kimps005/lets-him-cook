using AI.Teleop;
using System.Collections;
using System.Collections.Generic;
using AI.Teleop.Core;
using Data;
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
        private const KeyCode KEY_TOGGLE_TASK_TYPE = KeyCode.F5;
        private const KeyCode KEY_TOGGLE_ORDER_DIRECTION = KeyCode.F1;
        private const KeyCode KEY_SHUFFLE_STOCK = KeyCode.F6;
        private const int AUTOMATED_INITIAL_CUSTOMER_COUNT = 5;
        private const int AUTOMATED_COLLECT_MIN_CUSTOMERS = 1;
        private const int AUTOMATED_COLLECT_MAX_CUSTOMERS = 5;
        private const int AUTOMATED_COLLECT_MIN_TRAYS = 1;
        private const int AUTOMATED_COLLECT_MAX_TRAYS = 3;
        private const float AUTOMATED_COLLECT_MIN_PATIENCE_SECONDS = 60f;
        private const float AUTOMATED_COLLECT_MAX_PATIENCE_SECONDS = 120f;

        private ManualCustomerSpawner _spawner;
        private ServingCounterManager _counter;
        private ServeModeSeatGuard _seatGuard;
        private ServeModeRoleBindings _roleBindings;
        private ServeModeBinStocker _binStocker;
        private ServeModeShelfStocker _shelfStocker;
        private TeleopEpisodeRecorder _recorder;
        private TeleopReplayPlayer _replay;

        private Text _taskTypeValueText;
        private Text _orderDirectionValueText;
        private TeleopTaskType _selectedTaskType = TeleopTaskType.Serve;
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
        private Coroutine _automatedServePreparation;
        private Coroutine _automatedCollectPreparation;
        private bool _collectScenarioReady;

        private void Awake()
        {
            // 같은 오브젝트에 매니저들을 부착한다 — 없으면 생성, 이미 붙어 있으면 재사용
            _spawner = GetOrAdd<ManualCustomerSpawner>();
            GetOrAdd<OrderNumberManager>();
            _counter = GetOrAdd<ServingCounterManager>();
            _seatGuard = GetOrAdd<ServeModeSeatGuard>(); // 빈 트레이가 남은 좌석에 새 손님 배정 금지
            _roleBindings = FindFirstObjectByType<ServeModeRoleBindings>();
            GetOrAdd<ServeModeTrayIconSync>();   // 트레이 아이콘을 적재 상태에 맞게 갱신
            GetOrAdd<ServeModeCharacterSwap>();  // 플레이어 ↔ AI 직원 스킨 교체
            GetOrAdd<ServeModeCookNpc>();        // 주방 요리사 NPC (스킨 교체 후 AI rig 구동)
            _binStocker = GetOrAdd<ServeModeBinStocker>();     // 재료통 재고 셔플 (통마다 무작위 0~100%)
            _shelfStocker = GetOrAdd<ServeModeShelfStocker>(); // 창고 선반 재고 셔플 (칸마다 무작위 0~100%)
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

            if (_recorder != null && _recorder.AutomateServeOnlyLoop)
            {
                _selectedTaskType = TeleopTaskType.Serve;
                QueueAutomatedServePreparation(false);
            }
            else if (_recorder != null && _recorder.AutomateCollectOnlyLoop)
            {
                _selectedTaskType = TeleopTaskType.CollectAndReturnTray;
                QueueAutomatedCollectPreparation();
            }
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
            if (Input.GetKeyDown(KEY_TOGGLE_TASK_TYPE))
            {
                ToggleTaskType();
            }
            if (Input.GetKeyDown(KEY_TOGGLE_ORDER_DIRECTION))
            {
                ToggleOrderDirection();
            }
            if (Input.GetKeyDown(KEY_SHUFFLE_STOCK))
            {
                ShuffleStock();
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

            // InputField를 조작할 EventSystem이 씬에 없을 때만 생성한다.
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
            _taskTypeValueText = CreateReadOnlyValueDisplay(
                panel,
                font,
                new Vector2(112f, 70f),
                "TaskTypeDisplay",
                "서빙");

            CreateLabel(
                panel,
                font,
                "OrderDirectionLabel",
                "번호 순서",
                new Vector2(16f, 34f),
                new Vector2(88f, 30f),
                TextAnchor.MiddleLeft,
                15);
            _orderDirectionValueText = CreateReadOnlyValueDisplay(
                panel,
                font,
                new Vector2(112f, 34f),
                "OrderDirectionDisplay",
                "정순 (1→15) [F1]");

            CreateLabel(
                panel,
                font,
                "OrderNumberLabel",
                "주문 번호",
                new Vector2(16f, -2f),
                new Vector2(88f, 30f),
                TextAnchor.MiddleLeft,
                15);
            _orderNumberInput = CreateOrderNumberInput(
                panel,
                font,
                new Vector2(112f, -2f));

            _recordButtonLabel = CreateButton(
                panel,
                font,
                "수집 시작 [F4]",
                new Vector2(16f, -40f),
                ToggleRecording);
            _recordButton = _recordButtonLabel.GetComponentInParent<Button>();

            _recordingStatusLabel = CreateLabel(
                panel,
                font,
                "RecordingStatusLabel",
                _recorderStatusMessage,
                new Vector2(16f, -78f),
                new Vector2(328f, 20f),
                TextAnchor.MiddleLeft,
                14);

            _replayDirectoryInput = CreateReplayDirectoryInput(
                panel,
                font,
                new Vector2(16f, -106f));
            _replayButtonLabel = CreateButton(
                panel,
                font,
                "리플레이 시작",
                new Vector2(16f, -142f),
                ToggleReplay);
            _replayButton = _replayButtonLabel.GetComponentInParent<Button>();

            _replayStatusLabel = CreateLabel(
                panel,
                font,
                "ReplayStatusLabel",
                _replayStatusMessage,
                new Vector2(16f, -180f),
                new Vector2(328f, 20f),
                TextAnchor.MiddleLeft,
                14);

            RefreshRecordingUi();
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
            if (taskType == TeleopTaskType.CollectAndReturnTray &&
                _recorder.AutomateCollectOnlyLoop &&
                (!_collectScenarioReady || _automatedCollectPreparation != null))
            {
                SetRecorderStatus("수집: 빈 트레이 준비 중");
                return;
            }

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

            if (_recorder != null &&
                _recorder.AutomateServeOnlyLoop &&
                _recorder.LastCompletedEpisodeWasSuccessfulServe)
            {
                QueueAutomatedServePreparation(true);
            }

            if (_recorder != null && _recorder.AutomateCollectOnlyLoop)
            {
                _collectScenarioReady = false;
                QueueAutomatedCollectPreparation();
            }
        }

        private void QueueAutomatedServePreparation(bool recycleCompletedServe)
        {
            if (_automatedServePreparation != null)
            {
                return;
            }

            _automatedServePreparation = StartCoroutine(
                PrepareNextServeRoutine(recycleCompletedServe));
        }

        private IEnumerator PrepareNextServeRoutine(bool recycleCompletedServe)
        {
            // 모든 컴포넌트의 Start와 서빙 종료 프레임의 Destroy 예약이 끝난 뒤 정리한다.
            yield return null;

            if (recycleCompletedServe)
            {
                Customer customer = _recorder.LastServeTargetCustomer;
                ServingTray tray = _recorder.LastServeTargetTray;
                if (customer != null)
                {
                    customer.ForceLeave();
                }

                yield return null;

                if (tray != null && !_counter.RecycleServedTrayToStack(tray))
                {
                    Debug.LogWarning(
                        "[ServeModeBootstrap] 방금 서빙한 트레이 자동 회수에 실패했습니다.",
                        this);
                }
            }

            int spawnCount = recycleCompletedServe
                ? 1
                : AUTOMATED_INITIAL_CUSTOMER_COUNT;
            for (int index = 0; index < spawnCount; index++)
            {
                _spawner.SpawnCustomer();
                // 동시에 생성해 같은 프레임에 겹치지 않게 입장 동선을 조금씩 벌린다.
                if (index + 1 < spawnCount)
                {
                    yield return new WaitForSeconds(0.35f);
                }
            }
            _automatedServePreparation = null;
        }

        private void QueueAutomatedCollectPreparation()
        {
            if (_automatedCollectPreparation != null)
            {
                return;
            }

            _collectScenarioReady = false;
            SetRecorderStatus("수집: 빈 트레이 준비 중");
            _automatedCollectPreparation = StartCoroutine(PrepareNextCollectRoutine());
        }

        /// <summary>
        /// VLM/VLA 수거 스모크가 사용할 단일 빈 트레이 장면을 런타임에 준비한다.
        /// 녹화 자동 준비와 같은 본편 API를 사용하되, 배경 손님은 만들지 않는다.
        /// </summary>
        public IEnumerator PrepareSingleCollectSmokeScenario(System.Action<string> onDone)
        {
            yield return null;

            if (!TryResetRecordingCollectScenario(out string error))
            {
                onDone?.Invoke(error);
                yield break;
            }

            yield return new WaitForSeconds(0.35f);

            if (!TryCreateRecordingCollectibleTray(out error))
            {
                onDone?.Invoke(error);
                yield break;
            }

            Physics.SyncTransforms();
            yield return null;
            onDone?.Invoke(string.Empty);
        }

        /// <summary>
        /// 음성 대조 스모크용: 빈 트레이를 **놓지 않고** 홀만 초기화한 뒤, 조사 대상이 될
        /// 무작위 실제 좌석을 알려준다. 성공 시 error는 빈 문자열, probeSeat은 좌석 Transform이다.
        /// </summary>
        public IEnumerator PrepareNegativeCollectSmokeScenario(
            System.Action<string, Transform> onDone)
        {
            yield return null;

            if (!TryResetRecordingCollectScenario(out string error))
            {
                onDone?.Invoke(error, null);
                yield break;
            }

            yield return new WaitForSeconds(0.35f);

            if (!TryPickRandomProbeSeat(out Transform probeSeat, out error))
            {
                onDone?.Invoke(error, null);
                yield break;
            }

            Physics.SyncTransforms();
            yield return null;
            onDone?.Invoke(string.Empty, probeSeat);
        }

        /// <summary>정상 판의 트레이 배치 좌석 선정과 같은 조건(실좌석·가용)으로 조사 좌석을 고른다.</summary>
        private bool TryPickRandomProbeSeat(out Transform probeSeat, out string error)
        {
            probeSeat = null;
            error = string.Empty;

            Seat[] seats = FindObjectsByType<Seat>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            var availableSeats = new List<Seat>();
            foreach (Seat seat in seats)
            {
                if (seat != null &&
                    seat.IsAvailable &&
                    !seat.name.Contains("DummySeat"))
                {
                    availableSeats.Add(seat);
                }
            }

            if (availableSeats.Count == 0)
            {
                error = "음성 판을 진행할 실제 좌석이 없습니다.";
                return false;
            }

            probeSeat = availableSeats[Random.Range(0, availableSeats.Count)].transform;
            return true;
        }

        private IEnumerator PrepareNextCollectRoutine()
        {
            // 모든 매니저의 Start와 직전 편의 저장 완료 프레임을 먼저 끝낸다.
            yield return null;

            if (!TryResetRecordingCollectScenario(out string error))
            {
                Debug.LogError(
                    "[ServeModeBootstrap] 직전 트레이 수거 환경 초기화 실패: " + error,
                    this);
                SetRecorderStatus("수집: 환경 초기화 실패");
                _automatedCollectPreparation = null;
                yield break;
            }

            // SeatGuard가 회수된 트레이의 좌석을 반납하고 Destroy 예약이 반영될 시간을 준다.
            yield return new WaitForSeconds(0.35f);

            int trayCount = Random.Range(
                AUTOMATED_COLLECT_MIN_TRAYS,
                AUTOMATED_COLLECT_MAX_TRAYS + 1);
            for (int index = 0; index < trayCount; index++)
            {
                if (!TryCreateRecordingCollectibleTray(out error))
                {
                    Debug.LogError(
                        $"[ServeModeBootstrap] 빈 트레이 {index + 1}/{trayCount} 준비 실패: {error}",
                        this);
                    SetRecorderStatus("수집: 빈 트레이 준비 실패");
                    _automatedCollectPreparation = null;
                    yield break;
                }
            }

            int customerCount = Random.Range(
                AUTOMATED_COLLECT_MIN_CUSTOMERS,
                AUTOMATED_COLLECT_MAX_CUSTOMERS + 1);
            if (!TryPopulateRandomSeatedCustomers(customerCount, out error))
            {
                Debug.LogError(
                    "[ServeModeBootstrap] 무작위 배경 손님 준비 실패: " + error,
                    this);
                SetRecorderStatus("수집: 손님 배치 실패");
                _automatedCollectPreparation = null;
                yield break;
            }

            Physics.SyncTransforms();
            yield return null;

            _collectScenarioReady = true;
            _automatedCollectPreparation = null;
            SetRecorderStatus("수집: 빈 트레이 준비 완료");
            Debug.Log(
                $"[ServeModeBootstrap] 트레이 수거 장면 준비 완료 — " +
                $"앉은 손님 {customerCount}명, 빈 트레이 {trayCount}개. F4로 시작하세요.",
                this);
        }

        private bool TryResetRecordingCollectScenario(out string error)
        {
            error = string.Empty;
            if (_spawner == null || _seatGuard == null || _counter == null)
            {
                error = "손님 생성기, 좌석 가드 또는 배선대 관리자가 없습니다.";
                return false;
            }

            if (!_spawner.TryResetRecordingCustomers(out error))
            {
                return false;
            }

            if (!TryResolveCollectActors(
                    out AI_Movement movement,
                    out AIActor actor,
                    out TrayStation station,
                    out error))
            {
                return false;
            }

            if (movement.IsHoldingItem)
            {
                ServingTray heldTray = movement.HeldItem != null
                    ? movement.HeldItem.GetComponent<ServingTray>()
                    : null;
                if (heldTray == null)
                {
                    error = "AI 직원이 트레이가 아닌 물체를 들고 있어 장면을 초기화할 수 없습니다.";
                    return false;
                }

                ActionResult returnResult = station.ReturnTrayFrom(actor);
                if (!returnResult.Success)
                {
                    error = "직전 편에서 들고 있던 트레이를 스택에 반납하지 못했습니다: " +
                        returnResult.FailReason;
                    return false;
                }
            }

            // 빈 트레이뿐 아니라 취소된 이전 주문의 배선대 트레이·음식도 본편 다음날 규약으로 정리한다.
            // AI가 들고 있던 트레이는 위에서 먼저 반납했으므로 movement 참조가 남는 문제도 없다.
            _counter.CollectAllTraysToStack();
            return true;
        }

        private bool TryResolveCollectActors(
            out AI_Movement movement,
            out AIActor actor,
            out TrayStation station,
            out string error)
        {
            if (_roleBindings == null)
            {
                _roleBindings = FindFirstObjectByType<ServeModeRoleBindings>();
            }

            movement = _roleBindings != null
                ? _roleBindings.TeleopWorkerRig
                : null;
            actor = _roleBindings != null
                ? _roleBindings.TeleopWorkerActor
                : null;
            station = FindFirstObjectByType<TrayStation>();
            if (movement == null || actor == null || station == null)
            {
                error = "TeleopWorkerRig, AIActor 또는 TrayStation을 찾지 못했습니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private bool TryCreateRecordingCollectibleTray(out string error)
        {
            error = string.Empty;
            if (_seatGuard == null || _counter == null)
            {
                error = "ServeModeSeatGuard 또는 ServingCounterManager가 없습니다.";
                return false;
            }

            if (!TryResolveCollectActors(
                    out AI_Movement movement,
                    out AIActor actor,
                    out TrayStation station,
                    out error))
            {
                return false;
            }

            if (movement.IsHoldingItem)
            {
                error = "빈 트레이를 배치하는 동안 AI 직원의 손이 비어 있지 않습니다.";
                return false;
            }

            Seat[] seats = FindObjectsByType<Seat>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            var availableSeats = new List<Seat>();
            foreach (Seat seat in seats)
            {
                if (seat != null &&
                    seat.IsAvailable &&
                    !seat.name.Contains("DummySeat"))
                {
                    availableSeats.Add(seat);
                }
            }

            if (availableSeats.Count == 0)
            {
                error = "빈 트레이를 놓을 수 있는 실제 좌석이 없습니다.";
                return false;
            }

            Seat targetSeat = availableSeats[Random.Range(0, availableSeats.Count)];
            ActionResult takeResult = station.TakeTrayFrom(actor);
            if (!takeResult.Success)
            {
                error = "트레이 스택에서 빈 트레이를 꺼내지 못했습니다: " +
                    takeResult.FailReason;
                return false;
            }

            PickupableItem trayItem = movement.TakeHeldItem();
            ServingTray tray = trayItem != null
                ? trayItem.GetComponent<ServingTray>()
                : null;
            if (tray == null)
            {
                error = "TrayStation이 반환한 물체가 ServingTray가 아닙니다.";
                return false;
            }

            GameObject proxyObject = new GameObject(
                $"TrayCollectionPlacementProxy_{targetSeat.name}");
            Customer proxyCustomer = proxyObject.AddComponent<Customer>();
            proxyObject.transform.SetPositionAndRotation(
                targetSeat.transform.position,
                targetSeat.transform.rotation);
            try
            {
                ServeModeReflection.Invoke(tray, "PlaceTrayOnTable", proxyCustomer);
            }
            catch (System.Exception exception)
            {
                Destroy(proxyObject);
                _counter.RecycleServedTrayToStack(tray);
                error = "실제 테이블 배치 함수를 호출하지 못했습니다: " +
                    exception.GetBaseException().Message;
                return false;
            }
            Destroy(proxyObject);

            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = true;
            }
            tray.TakenFromServingMat = false;

            if (!_seatGuard.TryRegisterRecordingCollectibleTray(
                    tray,
                    targetSeat,
                    out error))
            {
                _counter.RecycleServedTrayToStack(tray);
                return false;
            }

            Debug.Log(
                $"[ServeModeBootstrap] 빈 트레이 수거 대상 준비: {targetSeat.name}",
                this);
            return true;
        }

        private bool TryPopulateRandomSeatedCustomers(
            int requestedCount,
            out string error)
        {
            error = string.Empty;
            if (_spawner == null || OrderManager.Instance == null)
            {
                error = "ManualCustomerSpawner 또는 OrderManager가 없습니다.";
                return false;
            }

            var knownCustomers = new HashSet<Customer>(
                FindObjectsByType<Customer>(FindObjectsSortMode.None));
            for (int index = 0; index < requestedCount; index++)
            {
                _spawner.SpawnCustomer();

                Customer customer = null;
                foreach (Customer candidate in
                         FindObjectsByType<Customer>(FindObjectsSortMode.None))
                {
                    if (candidate != null &&
                        !knownCustomers.Contains(candidate) &&
                        !candidate.name.StartsWith("TrayCollectionPlacementProxy_"))
                    {
                        customer = candidate;
                        break;
                    }
                }

                if (customer == null)
                {
                    error = $"배경 손님 {index + 1}/{requestedCount} 생성 결과를 찾지 못했습니다.";
                    return false;
                }
                knownCustomers.Add(customer);

                try
                {
                    Seat seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
                    if (seat == null)
                    {
                        error = $"배경 손님 '{customer.name}'에게 실제 좌석이 배정되지 않았습니다.";
                        return false;
                    }

                    OrderCounter counter =
                        ServeModeReflection.GetField<OrderCounter>(customer, "_orderCounter");
                    counter?.LeaveQueue(customer);

                    var items = (IReadOnlyList<MenuItemData>)ServeModeReflection.Invoke(
                        customer,
                        "ChooseOrderItems");
                    Order order = OrderManager.Instance.CreateOrder(items, customer);
                    ServeModeReflection.SetAutoProperty(customer, "CurrentOrder", order);

                    customer.transform.SetPositionAndRotation(
                        seat.transform.position,
                        seat.transform.rotation);
                    ServeModeReflection.SetField(
                        customer,
                        "_stateTimer",
                        Random.Range(
                            AUTOMATED_COLLECT_MIN_PATIENCE_SECONDS,
                            AUTOMATED_COLLECT_MAX_PATIENCE_SECONDS));
                    ServeModeReflection.SetAutoProperty(
                        customer,
                        "State",
                        CustomerState.WaitingForFood);
                }
                catch (System.Exception exception)
                {
                    error = "실제 손님 착석 상태 구성 실패: " +
                        exception.GetBaseException().Message;
                    return false;
                }
            }

            return true;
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

        /// <summary>대기 상태에서 F5를 누르면 수집 작업 종류를 순환 전환한다.</summary>
        private void ToggleTaskType()
        {
            if (_recorder != null && _recorder.AutomateServeOnlyLoop)
            {
                _selectedTaskType = TeleopTaskType.Serve;
                RefreshRecordingUi();
                return;
            }

            if (_recorder != null && _recorder.AutomateCollectOnlyLoop)
            {
                _selectedTaskType = TeleopTaskType.CollectAndReturnTray;
                RefreshRecordingUi();
                return;
            }

            bool isRecording = _recorder != null && _recorder.IsRecording;
            bool isFinalizing = _recorder != null && _recorder.IsFinalizing;
            bool isReplaying = _replay != null && _replay.IsReplaying;
            if (isRecording || isFinalizing || isReplaying)
            {
                return;
            }

            _selectedTaskType = _selectedTaskType == TeleopTaskType.Serve
                ? TeleopTaskType.CollectAndReturnTray
                : TeleopTaskType.Serve;
            RefreshRecordingUi();
        }

        private TeleopTaskType GetSelectedTaskType()
        {
            return _selectedTaskType;
        }

        /// <summary>
        /// 대기 상태에서 F1을 누르면 번호표 발급 방향(정순 1→15 / 역순 15→1)을 전환한다.
        /// 두 자릿수 타깃 시연을 모으기 위한 수집 전용 모드다(vla_spec §7.2).
        /// </summary>
        private void ToggleOrderDirection()
        {
            bool isRecording = _recorder != null && _recorder.IsRecording;
            bool isFinalizing = _recorder != null && _recorder.IsFinalizing;
            bool isReplaying = _replay != null && _replay.IsReplaying;
            if (isRecording || isFinalizing || isReplaying)
            {
                return;
            }

            OrderManager orders = OrderManager.Instance;
            if (orders == null)
            {
                SetRecorderStatus("번호 순서: OrderManager를 찾을 수 없습니다");
                return;
            }

            // 진행 중 주문이 남아 있으면 발급기를 되돌릴 때 기존 번호와 겹칠 수 있다.
            // 같은 번호 손님이 둘이면 번호 대조 서빙 판정이 깨지므로 전환을 막는다.
            if (!orders.TrySetReverseNumbering(!orders.ReverseNumbering))
            {
                SetRecorderStatus(
                    $"번호 순서: 진행 중 주문 {orders.ActiveOrderCount}건이 남아 전환할 수 없습니다 (F3으로 다음 날)");
                return;
            }

            RefreshRecordingUi();
        }

        /// <summary>
        /// F6: 주방 재료통과 창고 선반의 재고를 한 번에 0~100% 무작위 개수로 다시 뽑는다.
        /// 녹화·저장·리플레이 중에는 무시한다 — 진행 중인 에피소드 화면에서 재고가 튀면
        /// 그 프레임들이 실제 플레이에 없는 장면이 되어 데이터가 오염된다(F1·F5와 동일 규약).
        /// </summary>
        private void ShuffleStock()
        {
            bool isRecording = _recorder != null && _recorder.IsRecording;
            bool isFinalizing = _recorder != null && _recorder.IsFinalizing;
            bool isReplaying = _replay != null && _replay.IsReplaying;
            if (isRecording || isFinalizing || isReplaying)
            {
                return;
            }

            if (_binStocker != null)
            {
                _binStocker.Shuffle();
            }
            if (_shelfStocker != null)
            {
                _shelfStocker.Shuffle();
            }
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

            if (_taskTypeValueText != null)
            {
                string taskTypeLabel = GetSelectedTaskType() == TeleopTaskType.Serve
                    ? "서빙"
                    : "트레이 수거";
                if (_taskTypeValueText.text != taskTypeLabel)
                {
                    _taskTypeValueText.text = taskTypeLabel;
                }
            }

            if (_orderDirectionValueText != null)
            {
                bool reverse = OrderManager.Instance != null && OrderManager.Instance.ReverseNumbering;
                string directionLabel = reverse ? "역순 (15→1) [F1]" : "정순 (1→15) [F1]";
                if (_orderDirectionValueText.text != directionLabel)
                {
                    _orderDirectionValueText.text = directionLabel;
                }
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
            // 행 하나(36px)를 추가할 때마다 함께 키운다 — 현재: 번호 순서 행 추가로 390 → 426
            rect.sizeDelta = new Vector2(360f, 426f);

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

        private Text CreateReadOnlyValueDisplay(
            Transform parent,
            Font font,
            Vector2 anchoredPosition,
            string objectName,
            string initialText)
        {
            // 작업 종류·번호 순서는 단축키로만 전환하므로 클릭 가능한 Dropdown 대신 현재 상태만 표시한다.
            var root = new GameObject(objectName);
            root.transform.SetParent(parent, false);
            var rootRect = root.AddComponent<RectTransform>();
            SetLeftMiddle(rootRect, anchoredPosition, new Vector2(232f, 30f));

            var background = root.AddComponent<Image>();
            background.color = new Color(0.15f, 0.15f, 0.18f, 0.95f);
            background.raycastTarget = false;

            var valueGo = new GameObject("Value");
            valueGo.transform.SetParent(root.transform, false);
            var valueRect = valueGo.AddComponent<RectTransform>();
            valueRect.anchorMin = Vector2.zero;
            valueRect.anchorMax = Vector2.one;
            valueRect.offsetMin = new Vector2(10f, 0f);
            valueRect.offsetMax = new Vector2(-10f, 0f);

            var valueText = valueGo.AddComponent<Text>();
            valueText.font = font;
            valueText.fontSize = 14;
            valueText.color = Color.white;
            valueText.alignment = TextAnchor.MiddleLeft;
            valueText.raycastTarget = false;
            valueText.text = initialText;
            return valueText;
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
