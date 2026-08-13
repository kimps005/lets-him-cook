using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using AI.Teleop.Core;
using Gameplay;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// ServeMode의 F4 에피소드 생명주기, 10Hz 시간 정렬, RGB/상태/행동 기록과
    /// 모든 종료 경로의 flush·입력·카메라 복원을 단일 소유자로 관리한다.
    /// </summary>
    [DefaultExecutionOrder(1100)]
    [DisallowMultipleComponent]
    public sealed class TeleopEpisodeRecorder : MonoBehaviour
    {
        private const int MAX_TICKS_APPLIED_PER_RENDER_FRAME = 1;
        private const float GPU_DRAIN_TIMEOUT_SECONDS = 5f;
        // 손님 힌트 조준 높이 (루트 기준). 손님 루트는 발밑이라 그대로 조준하면 근거리에서 화면 아래로
        // 빠지고 앞쪽 테이블에 레이캐스트가 막힌다 — 실측에서 접근 구간의 절반 이상이 not_visible로 오기록됐다.
        //
        // 2.0m는 녹화분 12편 1,144스텝(좌석 10종)에 실제 카메라 자세를 그대로 넣어 후보 높이를 전수 평가해
        // 고른 값이다. 가시 판정 전체 67% / 근거리(≤5m) 95%로 모든 구간에서 최적이었다.
        //   0.01m(원래) 45%/30%   1.5m 19%/63%   1.8m 51%/89%   [2.0m 67%/95%]   2.71m 62%/65%   3.42m 58%/40%
        // - 1.5m 이하는 테이블 상판에 레이캐스트가 막혀 원거리 가시율이 급락한다.
        // - 배지 높이(3.42m)는 시연자가 착석 손님을 보려고 고개를 숙이는 근거리에서 화면 위로 벗어난다.
        // 즉 이 값은 배지 위치가 아니라 "손님을 대표하는 관측 프록시 점"이다. 좌석·테이블 높이나
        // 카메라 눈높이(2.35m)가 바뀌면 같은 방법으로 재평가해야 한다.
        private const float CUSTOMER_HINT_AIM_HEIGHT = 2.0f;

        private const string DATASET_DIRECTORY_NAME = "ServeModeTeleopDataset";
        private const string SERVE_DATASET_DIRECTORY_NAME = "Serve";
        private const string COLLECT_DATASET_DIRECTORY_NAME = "CollectAndReturnTray";
        private const string CORE_STAGE_INSTRUCTION = "acquire serving tray";
        private const string CORE_STAGE_PICKUP = "PICKUP_SERVING_TRAY";

        [Header("승인된 설정과 역할")]
        [SerializeField] private ServeModeTeleopConfig _config;
        [SerializeField] private ServeModeRoleBindings _roleBindings;

        [Header("동일 GameObject의 텔레옵 계층")]
        [SerializeField] private TeleopHumanInputSource _humanInputSource;
        [SerializeField] private TeleopBufferedActionSource _bufferedActionSource;
        [SerializeField] private TeleopActionApplier _actionApplier;
        [SerializeField] private TeleopInteractionExecutor _interactionExecutor;
        [SerializeField] private TeleopInputOwnership _inputOwnership;
        [SerializeField] private TeleopCameraOwnership _cameraOwnership;
        [SerializeField] private TeleopTaskTracker _taskTracker;
        [SerializeField] private FirstPersonPipelineAutoLabeler _pipelineAutoLabeler;
        [SerializeField] private TeleopRgbCapture _rgbCapture;
        [SerializeField] private TeleopEpisodeWriter _writer;

        private readonly List<MonoBehaviour> _inputBehaviours =
            new List<MonoBehaviour>();
        private readonly List<TeleopPrivateKeyBinding> _privateKeyBindings =
            new List<TeleopPrivateKeyBinding>();

        private ITeleopActionSource _activeActionSource;
        private ITeleopEpisodeLabelSource _activeLabelSource;
        private TeleopFixedRateClock _clock;
        private TeleopFirstPersonCameraRig _teleopCameraRig;
        private AI_Movement _teleopMovement;
        private AIActor _teleopActor;
        private UnityEngine.Camera _teleopCamera;
        private Transform _sourcePlayerTransform;
        private CameraRig _sourcePlayerCameraRig;
        private Transform _recordedPlayerTransform;
        private CharacterController _recordedCharacterController;
        private Actor _recordedActor;
        private UnityEngine.Camera _recordingCamera;
        private TeleopThirdPersonCameraRig _thirdPersonCameraRig;

        private string _sessionId;
        private string _episodeId;
        private string _startedAtUtcIso8601;
        private string _endedAtUtcIso8601;
        private string _completedEpisodeDirectory;
        private double _startedAtMonotonicSeconds;
        private double _endedAtMonotonicSeconds;
        private float _timeoutSeconds;
        private int _episodeSequence;
        private int _nextFrameIndex;
        private int _droppedFrameCount;
        private int _droppedTickCount;
        private int _pendingDroppedTicksBeforeStep;
        private long _lastTickIndex;
        private float _lastObservedYaw;
        private double _lastObservationTimestamp;
        private TeleopAction _lastRequestedAction;

        private TeleopTaskType _taskType;
        private int _targetOrderNumber;
        private string _normalizedInstruction;
        private Customer _targetCustomer;
        private ServingTray _targetServingTray;
        private ServingMat _servingMat;
        private TrayStation _trayStation;
        private PickupableItem _cachedHeldItemForTray;
        private ServingTray _cachedHeldTray;
        private string _customerAppearanceId;
        private string _targetSeatId;
        private TeleopHoldoutAssignment _holdoutAssignment;
        private int _randomStateFingerprint;

        private TeleopTerminationReason _pendingTerminationReason;
        private string _pendingTerminationDetail;
        private TeleopTerminationReason _finalTerminationReason;
        private string _finalTerminationDetail;
        private Coroutine _finalizeCoroutine;
        private bool _isRecording;
        private bool _isFinalizing;
        private bool _isShuttingDown;
        private bool _hasRecordedWorkerPose;
        private bool _coreStageCollectionMode;
        private object _externalControlOwner;
        private string _asynchronousRecorderError;

        /// <summary>현재 10Hz 행동과 데이터가 기록되는 중인지 여부다.</summary>
        public bool IsRecording => _isRecording;

        /// <summary>terminal observation과 저장 큐 flush를 수행하는 중인지 여부다.</summary>
        public bool IsFinalizing => _isFinalizing;

        /// <summary>마지막으로 무결성 검사를 통과한 에피소드 디렉터리다.</summary>
        public string CompletedEpisodeDirectory => _completedEpisodeDirectory;

        /// <summary>녹화 전용 서빙 반복 자동화가 활성화됐는지 나타낸다.</summary>
        public bool AutomateServeOnlyLoop =>
            _config != null && _config.AutomateServeOnlyLoop;

        /// <summary>녹화 전용 트레이 수거 반복 자동화가 활성화됐는지 나타낸다.</summary>
        public bool AutomateCollectOnlyLoop =>
            _config != null && _config.AutomateCollectOnlyLoop;

        /// <summary>마지막 저장 완료 편이 정상 서빙 성공인지 나타낸다.</summary>
        public bool LastCompletedEpisodeWasSuccessfulServe =>
            _finalTerminationReason == TeleopTerminationReason.Success &&
            _taskType == TeleopTaskType.Serve &&
            !string.IsNullOrWhiteSpace(_completedEpisodeDirectory);

        /// <summary>마지막 서빙 성공 편의 목표 손님이다. 편 사이 자동 정리에만 사용한다.</summary>
        public Customer LastServeTargetCustomer => _targetCustomer;

        /// <summary>마지막 서빙 성공 편에서 사용한 트레이다. 편 사이 자동 정리에만 사용한다.</summary>
        public ServingTray LastServeTargetTray => _targetServingTray;

        /// <summary>리플레이 같은 외부 제어기가 공유 액터 경로를 점유 중인지 여부다.</summary>
        public bool IsExternalControlActive => _externalControlOwner != null;

        /// <summary>운영자 UI가 버튼 라벨과 오류를 갱신할 때 사용하는 상태 이벤트다.</summary>
        public event Action<bool, string> RecordingStateChanged;

        private void Awake()
        {
            CacheLocalComponents();
            _activeActionSource = _activeActionSource ?? _bufferedActionSource;
            _activeLabelSource = _activeActionSource as ITeleopEpisodeLabelSource;
            SubscribeTaskTracker();
            _sessionId = "session_" + DateTime.UtcNow.ToString(
                "yyyyMMdd_HHmmss_fff",
                CultureInfo.InvariantCulture);
        }

        private void OnEnable()
        {
            SubscribeTaskTracker();
        }

        private void LateUpdate()
        {
            if (!_isRecording)
            {
                return;
            }

            if (_writer.WorkerException != null)
            {
                RequestTermination(
                    TeleopTerminationReason.RecorderError,
                    "백그라운드 저장 오류: " + _writer.WorkerException.Message);
            }

            if (!string.IsNullOrEmpty(_asynchronousRecorderError))
            {
                RequestTermination(
                    TeleopTerminationReason.RecorderError,
                    _asynchronousRecorderError);
                _asynchronousRecorderError = string.Empty;
            }

            // 외부 이벤트나 비동기 저장 오류가 종료를 요청했다면 다음 행동 틱을 적용하지 않는다.
            if (_pendingTerminationReason != TeleopTerminationReason.None)
            {
                BeginPendingFinalization();
                return;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            TeleopClockAdvance advance;
            try
            {
                advance = _clock.Advance(now);
            }
            catch (Exception exception)
            {
                RequestTermination(
                    TeleopTerminationReason.UnexpectedGameplayFailure,
                    "10Hz 시계 오류: " + exception.Message);
                BeginPendingFinalization();
                return;
            }

            for (int offset = 0; offset < advance.EmittedTickCount; offset++)
            {
                try
                {
                    bool stepRecorded = ProcessControlTick(
                        advance.GetTickIndex(offset),
                        advance.GetTickTimestampSeconds(offset),
                        now,
                        _pendingDroppedTicksBeforeStep);
                    if (stepRecorded)
                    {
                        _pendingDroppedTicksBeforeStep = 0;
                    }
                }
                catch (Exception exception)
                {
                    RequestTermination(
                        TeleopTerminationReason.UnexpectedGameplayFailure,
                        "10Hz 행동 처리 오류: " + exception.Message);
                    BeginPendingFinalization();
                    return;
                }

                if (_pendingTerminationReason != TeleopTerminationReason.None)
                {
                    break;
                }
            }

            if (advance.DroppedTickCount > 0)
            {
                int dropped = advance.DroppedTickCount > int.MaxValue
                    ? int.MaxValue
                    : (int)advance.DroppedTickCount;
                _droppedTickCount = SaturatingAdd(_droppedTickCount, dropped);
                _pendingDroppedTicksBeforeStep =
                    SaturatingAdd(_pendingDroppedTicksBeforeStep, dropped);
                EnqueueEvent(
                    "dropped_tick",
                    false,
                    dropped.ToString(CultureInfo.InvariantCulture),
                    "느린 렌더 프레임에서 catch-up 행동 적용을 생략함");
            }

            BeginPendingFinalization();
        }

        /// <summary>
        /// 운영자 UI가 선택한 작업으로 새 사람 시연 에피소드를 시작한다.
        /// 플레이어·메인 카메라·홀드아웃·레거시 레코더 불변조건이 하나라도 깨지면 시작하지 않는다.
        /// </summary>
        public bool TryBeginEpisode(
            TeleopTaskType taskType,
            int targetOrderNumber,
            out string error)
        {
            return TryBeginEpisodeInternal(
                taskType,
                targetOrderNumber,
                false,
                out error);
        }

        /// <summary>
        /// 손님 탐색·서빙을 제외하고 배선대 모니터 보기부터 실제 트레이 픽업까지만 기록한다.
        /// 단계 라벨은 현재 외부 행동 소스가 제공하며 지시문에는 주문 번호를 넣지 않는다.
        /// </summary>
        public bool TryBeginCoreStagePickupEpisode(
            int targetOrderNumber,
            out string error)
        {
            return TryBeginEpisodeInternal(
                TeleopTaskType.Serve,
                targetOrderNumber,
                true,
                out error);
        }

        private bool TryBeginEpisodeInternal(
            TeleopTaskType taskType,
            int targetOrderNumber,
            bool coreStageCollectionMode,
            out string error)
        {
            if (_isRecording || _isFinalizing || _externalControlOwner != null)
            {
                error = _externalControlOwner != null
                    ? "리플레이 또는 외부 제어가 TeleopWorkerRig를 사용 중입니다."
                    : "이미 녹화 또는 종료 flush가 진행 중입니다.";
                return false;
            }

            _coreStageCollectionMode = coreStageCollectionMode;
            if (_coreStageCollectionMode &&
                (_activeLabelSource == null ||
                 _config != null && _config.EnableFirstPersonPipelineLabels))
            {
                error = _activeLabelSource == null
                    ? "핵심 단계 자동수집 행동 소스가 FSM 라벨 인터페이스를 제공하지 않습니다."
                    : "핵심 단계 자동수집 설정에서는 기존 1인칭 파이프라인 라벨을 꺼야 합니다.";
                return false;
            }

            if (!TryInitializeRuntime(out error))
            {
                return false;
            }

            if (!ValidateLegacyRecorderIsolation(out error) ||
                !PrepareTaskMetadata(taskType, targetOrderNumber, out error))
            {
                return false;
            }

            if (!SnapTeleopWorkerToPlayerStart(out error) ||
                !_inputOwnership.TryAcquire(out error) ||
                !_cameraOwnership.TryAcquire(out error) ||
                !_actionApplier.TryBeginControl(out error))
            {
                RestoreRuntimeOwnership();
                return false;
            }

            if (_thirdPersonCameraRig != null &&
                !_thirdPersonCameraRig.TryBeginFollowing(
                    _recordedPlayerTransform,
                    out error))
            {
                RestoreRuntimeOwnership();
                return false;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            bool taskBegan = taskType == TeleopTaskType.Serve
                ? _taskTracker.BeginServe(targetOrderNumber, now)
                : _taskTracker.BeginCollect(now);
            if (!taskBegan || !_taskTracker.IsActive)
            {
                error = string.IsNullOrWhiteSpace(_taskTracker.TerminalDetail)
                    ? "작업 추적기를 시작하지 못했습니다."
                    : _taskTracker.TerminalDetail;
                _taskTracker.End();
                RestoreRuntimeOwnership();
                return false;
            }

            if (_config.EnableFirstPersonPipelineLabels &&
                (taskType != TeleopTaskType.Serve ||
                 !_pipelineAutoLabeler.BeginServe(
                     targetOrderNumber,
                     _recordingCamera,
                     out error)))
            {
                RestoreRuntimeOwnership();
                _taskTracker.End();
                return false;
            }

            if (!_rgbCapture.Initialize(
                    _recordingCamera,
                    _config.CaptureWidth,
                    _config.CaptureHeight,
                    _config.MaxPendingCaptures,
                    out error))
            {
                RestoreRuntimeOwnership();
                _taskTracker.End();
                return false;
            }

            _activeActionSource = _activeActionSource ?? _bufferedActionSource;
            bool usesHumanBuffer =
                ReferenceEquals(_activeActionSource, _bufferedActionSource);
            if (usesHumanBuffer && !_bufferedActionSource.TryBegin(out error))
            {
                RestoreRuntimeOwnership();
                _taskTracker.End();
                return false;
            }

            _episodeId = BuildEpisodeId();
            string datasetRoot = ResolveDatasetRoot(taskType);
            if (!_writer.BeginEpisode(
                    datasetRoot,
                    _sessionId,
                    _episodeId,
                    _config.WriterQueueCapacity,
                    out error))
            {
                _bufferedActionSource.End();
                RestoreRuntimeOwnership();
                _taskTracker.End();
                return false;
            }

            ResetEpisodeCounters(taskType, targetOrderNumber, now);
            _clock = new TeleopFixedRateClock(
                _config.ControlHz,
                MAX_TICKS_APPLIED_PER_RENDER_FRAME);
            _clock.Reset(now);

            // 녹화 세션 전체를 선택한 단일 모델 관측 구간으로 등록한다.
            // 1인칭 파이프라인 씬은 사람이 보는 Main Camera와 저장 RGB가 같은 시점을 사용한다.
            ObservationCameraRegistry.Register(_recordingCamera);

            _isRecording = true;
            _isFinalizing = false;
            _hasRecordedWorkerPose = true;
            _rgbCapture.ResumeAccepting();
            RecordingStateChanged?.Invoke(true, _episodeId);
            Debug.Log(
                $"[TeleopEpisodeRecorder] 녹화 시작: {_episodeId}, " +
                $"task={TeleopDatasetSchema.ToWireValue(taskType)}, " +
                $"split={TeleopDatasetSchema.ToWireValue(_holdoutAssignment.splitAssignment)}",
                this);
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 자동수집기가 실제 손에 ServingTray가 들어온 틱을 검증한 뒤 성공 종료를 요청한다.
        /// 번호 비교는 하지 않으며 PICKUP_SERVING_TRAY 단계와 실제 보유 상태만 검사한다.
        /// </summary>
        public bool TryRequestCoreStagePickupSuccess(out string error)
        {
            if (!_isRecording || !_coreStageCollectionMode)
            {
                error = "핵심 단계 픽업 에피소드가 기록 중이 아닙니다.";
                return false;
            }

            if (_activeLabelSource == null ||
                _activeLabelSource.CurrentStage != CORE_STAGE_PICKUP)
            {
                error = "현재 FSM 단계가 PICKUP_SERVING_TRAY가 아닙니다.";
                return false;
            }

            PickupableItem held = _teleopActor != null
                ? _teleopActor.HeldItem
                : null;
            if (held == null || held.GetComponent<ServingTray>() == null)
            {
                error = "실제 손에 ServingTray가 들어오지 않았습니다.";
                return false;
            }

            RequestTermination(
                TeleopTerminationReason.Success,
                "AAA 핵심 단계 자동수집에서 실제 ServingTray 픽업을 확인했습니다.");
            error = string.Empty;
            return true;
        }

        /// <summary>자동수집 제한시간 또는 조준 실패를 학습 제외 에피소드로 종료한다.</summary>
        public void RequestCoreStageFailure(string detail)
        {
            if (!_isRecording || !_coreStageCollectionMode)
            {
                return;
            }

            RequestTermination(
                TeleopTerminationReason.InteractionFailed,
                string.IsNullOrWhiteSpace(detail)
                    ? "AAA 핵심 단계 자동수집 실패"
                    : detail);
        }

        /// <summary>F4 두 번째 입력으로 현재 에피소드를 학습 제외 수동 중단한다.</summary>
        public void RequestManualStop()
        {
            if (!_isRecording)
            {
                return;
            }

            RequestTermination(
                TeleopTerminationReason.ManualAbort,
                "운영자가 F4로 에피소드를 수동 종료했습니다.");
            BeginPendingFinalization();
        }

        /// <summary>
        /// 리플레이가 F4 녹화와 경쟁하지 않도록 TeleopWorkerRig 제어권을 원자적으로 예약한다.
        /// Unity 메인 스레드에서 호출하며 같은 소유자의 중복 획득은 허용한다.
        /// </summary>
        /// <param name="owner">제어권을 보유할 리플레이 인스턴스다.</param>
        /// <param name="error">획득 실패 사유다.</param>
        public bool TryAcquireExternalControl(object owner, out string error)
        {
            if (owner == null)
            {
                error = "외부 제어 소유자가 null입니다.";
                return false;
            }

            if (_isRecording || _isFinalizing)
            {
                error = "녹화 또는 종료 flush 중에는 외부 제어를 시작할 수 없습니다.";
                return false;
            }

            if (_externalControlOwner != null &&
                !ReferenceEquals(_externalControlOwner, owner))
            {
                error = "다른 외부 제어기가 TeleopWorkerRig를 사용 중입니다.";
                return false;
            }

            _externalControlOwner = owner;
            error = string.Empty;
            return true;
        }

        /// <summary>동일 소유자가 보유한 외부 제어 예약만 해제한다.</summary>
        /// <param name="owner">획득 때 사용한 동일 인스턴스다.</param>
        public void ReleaseExternalControl(object owner)
        {
            if (ReferenceEquals(_externalControlOwner, owner))
            {
                _externalControlOwner = null;
            }
        }

        /// <summary>
        /// 향후 AI 추론 입력원을 동일한 10Hz 적용 경로로 교체한다.
        /// 녹화 중에는 소스 교체를 거부한다.
        /// </summary>
        public bool TrySetActionSource(ITeleopActionSource actionSource, out string error)
        {
            if (_isRecording || _isFinalizing)
            {
                error = "에피소드 실행 중에는 행동 소스를 바꿀 수 없습니다.";
                return false;
            }

            if (actionSource == null)
            {
                error = "행동 소스가 null입니다.";
                return false;
            }

            _activeActionSource = actionSource;
            _activeLabelSource = actionSource as ITeleopEpisodeLabelSource;
            error = string.Empty;
            return true;
        }

        private bool TryInitializeRuntime(out string error)
        {
            CacheLocalComponents();
            if (_config == null || _roleBindings == null ||
                _humanInputSource == null || _bufferedActionSource == null ||
                _actionApplier == null || _interactionExecutor == null ||
                _inputOwnership == null || _cameraOwnership == null ||
                _taskTracker == null || _rgbCapture == null || _writer == null ||
                (_config != null && _config.EnableFirstPersonPipelineLabels &&
                 _pipelineAutoLabeler == null))
            {
                error = "ServeMode Teleop 필수 컴포넌트 또는 설정 asset이 누락되었습니다.";
                return false;
            }

            if (!_config.Validate(out error))
            {
                return false;
            }

            _teleopMovement = _roleBindings.TeleopWorkerRig;
            _teleopActor = _roleBindings.TeleopWorkerActor;
            _teleopCamera = _roleBindings.TeleopCamera;
            _teleopCameraRig = _teleopCamera != null
                ? _teleopCamera.GetComponent<TeleopFirstPersonCameraRig>()
                : null;

            if (_teleopMovement == null || _teleopActor == null ||
                _teleopCamera == null || _teleopCameraRig == null)
            {
                error = "TeleopWorkerRig 또는 전용 카메라 역할 참조가 누락되었습니다.";
                return false;
            }

            _teleopCameraRig.Initialize(
                _roleBindings.TeleopFirstPersonAnchor,
                _teleopCameraRig.PitchDegrees);
            _roleBindings.ApplyConsumerReferences();
            if (!_roleBindings.Validate(out error))
            {
                return false;
            }

            if (HasCompetingController(_roleBindings.CookRig) ||
                HasCompetingController(_teleopMovement))
            {
                error = "CookRig 또는 TeleopWorkerRig에 활성 AIExecutor/AIDebugCommand가 남아 있습니다.";
                return false;
            }

            InteractionSystem interactionSystem = InteractionSystem.Instance;
            if (interactionSystem == null)
            {
                interactionSystem = FindFirstObjectByType<InteractionSystem>();
            }
            if (interactionSystem == null)
            {
                error = "InteractionSystem이 없습니다.";
                return false;
            }

            _interactionExecutor.Initialize(
                _teleopMovement,
                _teleopActor,
                interactionSystem);
            _actionApplier.Initialize(
                _teleopMovement,
                _teleopCameraRig,
                _interactionExecutor);
            _bufferedActionSource.Initialize(_humanInputSource, _actionApplier);
            _humanInputSource.InitializeRealtimeControl(
                _teleopMovement,
                _teleopCameraRig);

            Player_Movement[] playerMovements = FindObjectsByType<Player_Movement>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Player_ItemPickup[] playerPickups = FindObjectsByType<Player_ItemPickup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            CameraRig[] playerCameraRigs = FindObjectsByType<CameraRig>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (playerMovements.Length != 1 ||
                playerPickups.Length != 1 ||
                playerCameraRigs.Length != 1)
            {
                error =
                    $"플레이어 녹화 구성요소 수가 유일하지 않습니다: " +
                    $"movement={playerMovements.Length}, pickup={playerPickups.Length}, " +
                    $"cameraRig={playerCameraRigs.Length}";
                return false;
            }

            _sourcePlayerTransform = playerMovements[0].transform;
            _sourcePlayerCameraRig = playerCameraRigs[0];
            UnityEngine.Camera playerCamera =
                _sourcePlayerCameraRig.GetComponent<UnityEngine.Camera>();

            // 사람 입력은 TeleopWorkerRig에 적용되고, RGB·속도·손 상태도 같은 몸체에서
            // 기록해야 학습과 추론의 embodiment가 일치한다. Player는 에피소드 시작 자세를
            // 정하는 기준점으로만 사용하고 녹화 중 입력은 TeleopInputOwnership이 차단한다.
            _recordedPlayerTransform = _teleopMovement.transform;
            _recordedCharacterController =
                _teleopMovement.GetComponent<CharacterController>();
            _recordedActor = _teleopActor;
            bool useFirstPerson = _config.ObservationCameraMode ==
                TeleopObservationCameraMode.FirstPerson;
            _recordingCamera = useFirstPerson
                ? _teleopCamera
                : _roleBindings.TeleopThirdPersonCamera;
            _thirdPersonCameraRig = !useFirstPerson && _recordingCamera != null
                ? _recordingCamera.GetComponent<TeleopThirdPersonCameraRig>()
                : null;

            if (_recordedCharacterController == null ||
                _recordedActor == null ||
                playerCamera == null ||
                _recordingCamera == null ||
                (!useFirstPerson && _thirdPersonCameraRig == null))
            {
                error = "선택한 Player 1인칭 또는 3인칭 모델 관측 카메라 참조가 누락되었습니다.";
                return false;
            }

            ServeModeSeatGuard seatGuard = FindFirstObjectByType<ServeModeSeatGuard>();
            ServeModeWrongServeHandler wrongServeHandler =
                FindFirstObjectByType<ServeModeWrongServeHandler>();
            _taskTracker.Configure(
                _config,
                seatGuard,
                wrongServeHandler,
                _recordingCamera);

            _servingMat = FindFirstObjectByType<ServingMat>();
            _trayStation = FindFirstObjectByType<TrayStation>();
            if (!ConfigureInputOwnership(out error) ||
                !ConfigureCameraOwnership(out error))
            {
                return false;
            }

            error = string.Empty;
            return true;
        }

        private bool ConfigureInputOwnership(out string error)
        {
            Player_Movement[] playerMovements = FindObjectsByType<Player_Movement>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            Player_ItemPickup[] playerPickups = FindObjectsByType<Player_ItemPickup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            CameraRig[] playerCameraRigs = FindObjectsByType<CameraRig>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            if (playerMovements.Length != 1 ||
                playerPickups.Length != 1 ||
                playerCameraRigs.Length != 1)
            {
                error =
                    $"플레이어 입력 컴포넌트 수가 유일하지 않습니다: " +
                    $"movement={playerMovements.Length}, pickup={playerPickups.Length}, " +
                    $"cameraRig={playerCameraRigs.Length}";
                return false;
            }

            _inputBehaviours.Clear();
            AddAll(_inputBehaviours, FindObjectsByType<Player_MopCleaning>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None));
            AddAll(_inputBehaviours, FindObjectsByType<DeliveryBox>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None));
            // ESC 설정창이 닫힐 때 플레이어 이동·카메라를 다시 켜는 공용 컨트롤러도
            // 텔레옵 소유 기간에는 멈춰 같은 프레임의 입력 재활성화를 차단한다.
            AddAll(_inputBehaviours, FindObjectsByType<UI.InGameSettingsController>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None));

            _privateKeyBindings.Clear();
            AddPrivateKeyBindings(FindObjectsByType<BurgerAssembler>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None), "_interactKey");
            AddPrivateKeyBindings(FindObjectsByType<IngredientBin>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None), "_interactKey");
            AddPrivateKeyBindings(FindObjectsByType<IngredientProcessor>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None), "_interactKey");
            AddPrivateKeyBindings(FindObjectsByType<Home_Entrance>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None), "_interactKey");
            AddPrivateKeyBindings(FindObjectsByType<SupplyKiosk>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None), "_interactKey");
            AddPrivateKeyBindings(FindObjectsByType<ServingMat>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None), "_interactKey");

            _inputOwnership.Initialize(
                playerMovements[0],
                playerPickups[0],
                playerCameraRigs[0],
                _teleopMovement,
                _inputBehaviours.ToArray(),
                _privateKeyBindings.ToArray());
            error = string.Empty;
            return true;
        }

        private bool ConfigureCameraOwnership(out string error)
        {
            CameraRig[] cameraRigs = FindObjectsByType<CameraRig>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (cameraRigs.Length != 1)
            {
                error = $"Main Camera의 CameraRig가 정확히 1개가 아닙니다: {cameraRigs.Length}";
                return false;
            }

            UnityEngine.Camera mainCamera =
                cameraRigs[0].GetComponent<UnityEngine.Camera>();
            if (mainCamera == null)
            {
                error = "CameraRig GameObject에 Camera 컴포넌트가 없습니다.";
                return false;
            }

            AICameraRig legacyRig = _teleopCamera.GetComponent<AICameraRig>();
            _cameraOwnership.Initialize(
                mainCamera,
                _teleopCamera,
                _teleopCameraRig,
                legacyRig);
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 녹화 버튼을 누른 순간의 Player 자세를 TeleopWorkerRig 시작 자세로 복사한다.
        /// 이후에는 Player 입력을 끄고 Worker 하나만 움직이므로 사람이 본 화면, 저장 RGB,
        /// 상태 벡터와 실제 적용 행동이 모두 같은 몸체를 가리킨다.
        /// </summary>
        private bool SnapTeleopWorkerToPlayerStart(out string error)
        {
            if (_sourcePlayerTransform == null || _sourcePlayerCameraRig == null ||
                _recordedPlayerTransform == null ||
                _recordedCharacterController == null || _teleopCameraRig == null)
            {
                error = "Player 시작 자세 또는 TeleopWorkerRig 참조가 없습니다.";
                return false;
            }

            bool controllerWasEnabled = _recordedCharacterController.enabled;
            try
            {
                _recordedCharacterController.enabled = false;
                _recordedPlayerTransform.SetPositionAndRotation(
                    _sourcePlayerTransform.position,
                    Quaternion.Euler(0f, _sourcePlayerTransform.eulerAngles.y, 0f));
                float initialPitch =
                    _config.ObservationCameraMode ==
                    TeleopObservationCameraMode.FirstPerson
                        ? -_sourcePlayerCameraRig.PitchDegrees
                        : _sourcePlayerCameraRig.PitchDegrees;
                _teleopCameraRig.SetPitchDegrees(initialPitch);
                _teleopCameraRig.SnapToAnchor();
            }
            catch (Exception exception)
            {
                error = "TeleopWorkerRig 시작 자세 복사 실패: " + exception.Message;
                return false;
            }
            finally
            {
                if (_recordedCharacterController != null)
                {
                    _recordedCharacterController.enabled = controllerWasEnabled;
                }
            }

            error = string.Empty;
            return true;
        }

        private bool IsRecordingCameraBoundToTeleopWorker()
        {
            if (_recordingCamera == null || _teleopMovement == null)
            {
                return false;
            }

            Transform worker = _teleopMovement.transform;
            if (_config.ObservationCameraMode == TeleopObservationCameraMode.FirstPerson)
            {
                Transform anchor = _teleopCameraRig != null
                    ? _teleopCameraRig.FirstPersonAnchor
                    : null;
                return _recordingCamera == _teleopCamera &&
                    anchor != null &&
                    (anchor == worker || anchor.IsChildOf(worker));
            }

            Transform thirdPersonAnchor = _thirdPersonCameraRig != null
                ? _thirdPersonCameraRig.WorkerAnchor
                : null;
            return thirdPersonAnchor != null &&
                (thirdPersonAnchor == worker || thirdPersonAnchor.IsChildOf(worker));
        }

        private bool ValidateLegacyRecorderIsolation(out string error)
        {
            DatasetCapture[] legacyRecorders = FindObjectsByType<DatasetCapture>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < legacyRecorders.Length; index++)
            {
                if (legacyRecorders[index].IsCapturing)
                {
                    error = "기존 5Hz DatasetCapture가 실행 중입니다.";
                    return false;
                }
            }

            TeleopEpisodeRecorder[] recorders = FindObjectsByType<TeleopEpisodeRecorder>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (recorders.Length != 1 || recorders[0] != this)
            {
                error = $"TeleopEpisodeRecorder는 정확히 1개여야 합니다. 현재 {recorders.Length}개입니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private bool PrepareTaskMetadata(
            TeleopTaskType taskType,
            int targetOrderNumber,
            out string error)
        {
            _taskType = taskType;
            _targetOrderNumber = taskType == TeleopTaskType.Serve
                ? targetOrderNumber
                : -1;
            _targetCustomer = null;
            _targetServingTray = null;
            _customerAppearanceId = TeleopDatasetSchema.NOT_APPLICABLE;
            _targetSeatId = TeleopDatasetSchema.NOT_APPLICABLE;

            if (taskType == TeleopTaskType.Serve)
            {
                if (_coreStageCollectionMode)
                {
                    return PrepareCoreStageMetadata(
                        targetOrderNumber,
                        out error);
                }

                return PrepareServeMetadata(targetOrderNumber, out error);
            }

            if (taskType != TeleopTaskType.CollectAndReturnTray)
            {
                error = "지원하지 않는 작업 종류입니다.";
                return false;
            }

            _normalizedInstruction = TeleopDatasetSchema.INSTRUCTION_COLLECT_AND_RETURN_TRAY;
            TeleopHoldoutKey collectKey =
                TeleopHoldoutKey.CreateCollectAndReturnTray(null);
            _holdoutAssignment = _config.CreateHoldoutPolicy().Resolve(collectKey);
            WarnIfUnassigned(_holdoutAssignment);
            error = string.Empty;
            return true;
        }

        private bool PrepareCoreStageMetadata(
            int targetOrderNumber,
            out string error)
        {
            if (targetOrderNumber < 1 || targetOrderNumber > 16)
            {
                error = "AAA 핵심 단계 수집 주문 번호는 1~16이어야 합니다.";
                return false;
            }

            ServingTray currentTray = _servingMat != null
                ? _servingMat.CurrentTray
                : null;
            TrayOrderTag tag = currentTray != null
                ? currentTray.GetComponent<TrayOrderTag>()
                : null;
            if (currentTray == null || tag == null || tag.Number != targetOrderNumber)
            {
                error = $"배선대 위에 주문 #{targetOrderNumber} 트레이가 준비되지 않았습니다.";
                return false;
            }

            _targetServingTray = currentTray;
            _customerAppearanceId = "core_stage_collection";
            _targetSeatId = "serving_mat";
            _normalizedInstruction = CORE_STAGE_INSTRUCTION;
            TeleopHoldoutKey key = TeleopHoldoutKey.CreateServe(
                targetOrderNumber,
                _customerAppearanceId,
                _targetSeatId);
            _holdoutAssignment = _config.CreateHoldoutPolicy().Resolve(key);
            WarnIfUnassigned(_holdoutAssignment);
            error = string.Empty;
            return true;
        }

        private bool PrepareServeMetadata(int targetOrderNumber, out string error)
        {
            if (targetOrderNumber <= 0)
            {
                error = "서빙 작업에는 1 이상의 목표 주문 번호가 필요합니다.";
                return false;
            }

            Customer[] customers = FindObjectsByType<Customer>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            int matchingCustomerCount = 0;
            for (int index = 0; index < customers.Length; index++)
            {
                Customer customer = customers[index];
                if (customer.State == CustomerState.WaitingForFood &&
                    customer.CurrentOrder != null &&
                    customer.CurrentOrder.Number == targetOrderNumber)
                {
                    _targetCustomer = customer;
                    matchingCustomerCount++;
                }
            }

            if (matchingCustomerCount != 1)
            {
                error =
                    $"대기 중인 주문 #{targetOrderNumber} 손님이 정확히 1명이어야 합니다. " +
                    $"현재 {matchingCustomerCount}명입니다.";
                return false;
            }

            TrayOrderTag[] trayTags = FindObjectsByType<TrayOrderTag>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            int matchingTrayCount = 0;
            for (int index = 0; index < trayTags.Length; index++)
            {
                if (trayTags[index].Number != targetOrderNumber)
                {
                    continue;
                }

                ServingTray tray = trayTags[index].GetComponent<ServingTray>();
                if (tray != null)
                {
                    _targetServingTray = tray;
                    matchingTrayCount++;
                }
            }

            if (matchingTrayCount != 1)
            {
                error =
                    $"주문 #{targetOrderNumber} 번호표를 가진 트레이가 정확히 1개여야 합니다. " +
                    $"현재 {matchingTrayCount}개입니다.";
                return false;
            }

            if (!_config.TryResolveAppearanceId(
                    _targetCustomer.name,
                    out _customerAppearanceId))
            {
                error = "손님 외형을 안정적인 appearance catalog ID로 해석하지 못했습니다.";
                return false;
            }

            try
            {
                Seat seat = ServeModeReflection.GetField<Seat>(_targetCustomer, "_seat");
                if (seat == null || string.IsNullOrWhiteSpace(seat.name))
                {
                    error = "목표 손님의 안정적인 좌석 이름이 없습니다.";
                    return false;
                }
                _targetSeatId = seat.name;
            }
            catch (Exception exception)
            {
                error = "목표 손님의 좌석 참조를 읽지 못했습니다: " + exception.Message;
                return false;
            }

            _normalizedInstruction = "serve customer " +
                targetOrderNumber.ToString(CultureInfo.InvariantCulture);
            TeleopHoldoutKey key = TeleopHoldoutKey.CreateServe(
                targetOrderNumber,
                _customerAppearanceId,
                _targetSeatId);
            _holdoutAssignment = _config.CreateHoldoutPolicy().Resolve(key);
            WarnIfUnassigned(_holdoutAssignment);
            error = string.Empty;
            return true;
        }

        private bool ProcessControlTick(
            long tickIndex,
            double tickTimestamp,
            double observedAt,
            int droppedTicksBeforeStep)
        {
            _thirdPersonCameraRig?.SnapToTarget();

            // 제한시간 판정은 행동 적용보다 먼저 수행한다.
            // 그렇지 않으면 프레임 지연 뒤 첫 틱에서 제한시간을 넘긴 성공 상호작용이 유효 성공으로 기록될 수 있다.
            _taskTracker.Tick(observedAt);
            if (_pendingTerminationReason != TeleopTerminationReason.None)
            {
                return false;
            }

            _pipelineAutoLabeler?.Tick(observedAt);
            if (_coreStageCollectionMode)
            {
                _activeLabelSource?.Tick(observedAt);
            }
            if (_pendingTerminationReason != TeleopTerminationReason.None)
            {
                return false;
            }

            bool usesExternalLabels =
                _coreStageCollectionMode && _activeLabelSource != null;
            bool usesPipelineLabels =
                !usesExternalLabels && _config.EnableFirstPersonPipelineLabels;
            string stageBeforeAction = usesExternalLabels
                ? _activeLabelSource.CurrentStage
                : usesPipelineLabels
                    ? _pipelineAutoLabeler.CurrentStage
                    : _taskTracker.CurrentStage;
            string vlmResultBeforeAction = usesExternalLabels
                ? _activeLabelSource.VlmResult
                : usesPipelineLabels
                    ? _pipelineAutoLabeler.VlmResult
                    : string.Empty;
            TeleopObservation observation = CaptureObservation(observedAt);

            // 새 소스 표본이 없으면 연속 이동 채널만 ZOH로 유지한다.
            // yaw/pitch는 틱당 각도 impulse, interact는 이산 edge이므로 재적용하면 안 된다.
            TeleopAction requestedAction = new TeleopAction(
                _lastRequestedAction.forward,
                _lastRequestedAction.strafe,
                0f,
                0f,
                0f);
            TeleopRawInputSnapshot rawSnapshot = CreateNonHumanRawSnapshot(observedAt);
            if (_activeActionSource != null &&
                _activeActionSource.TryGetAction(
                    tickIndex,
                    tickTimestamp,
                    out TeleopAction sourceAction))
            {
                requestedAction = sourceAction;
                _lastRequestedAction = sourceAction;
                if (ReferenceEquals(_activeActionSource, _bufferedActionSource) &&
                    _bufferedActionSource.HasLastRawInput)
                {
                    rawSnapshot = _bufferedActionSource.LastRawInput;
                }
            }

            // 외부 행동 소스가 예외를 던진 경우 frame_index를 소비하지 않는다.
            // 상위 종료 경로의 terminal observation이 같은 번호를 사용해 연속 인덱스를 보존한다.
            int frameIndex = _nextFrameIndex++;
            _lastTickIndex = tickIndex;

            // RGB와 상태·힌트·디버그 관측은 action_t가 몸체를 바꾸기 전에 같은 논리 시점으로 고정한다.
            TeleopStepRecord step = CreateBaseStep(
                frameIndex,
                tickIndex,
                tickTimestamp,
                observedAt,
                droppedTicksBeforeStep,
                observation,
                ConvertRawInput(rawSnapshot, requestedAction),
                stageBeforeAction,
                vlmResultBeforeAction);
            step.targetLocked = _taskTracker.TargetLocked;
            step.candidateOracle = _taskTracker.CreateCandidateOracleSnapshot();
            step.resolvedTargetTray = _taskTracker.ResolvedTargetTrayId;
            step.targetSwitch = _taskTracker.TargetSwitch;
            FillHint(step);
            FillDebugState(step);

            TeleopRgbCaptureResult earlyCapture = null;
            bool stepReadyForWriter = false;
            RequestStepCapture(
                step.frameIndex,
                step.monotonicTimestampSeconds,
                capture =>
                {
                    // 슬롯 부족은 동기 콜백일 수 있으므로 action 결과가 채워질 때까지 저장을 지연한다.
                    if (stepReadyForWriter)
                    {
                        HandleCaptureCompleted(step, capture);
                    }
                    else
                    {
                        earlyCapture = capture;
                    }
                });

            try
            {
                PickupableItem heldBefore = _recordedActor.HeldItem;
                TeleopAction appliedAction;
                TeleopInteractionResult interaction;
                if (ReferenceEquals(_activeActionSource, _bufferedActionSource))
                {
                    interaction = _actionApplier.ApplyHumanSample(
                        requestedAction,
                        tickTimestamp,
                        out appliedAction);
                }
                else
                {
                    interaction = _actionApplier.Apply(
                        requestedAction,
                        tickTimestamp,
                        out appliedAction);
                }
                PickupableItem heldAfter = _recordedActor.HeldItem;
                _taskTracker.ObserveInteraction(interaction, heldBefore, heldAfter);
                _pipelineAutoLabeler?.ObserveInteraction(interaction, heldAfter);
                if (_coreStageCollectionMode)
                {
                    _activeLabelSource?.ObserveInteraction(
                        interaction,
                        heldAfter != null &&
                        heldAfter.GetComponent<ServingTray>() != null);
                }

                ApplyNormalizedActionToRawInput(step.rawInput, appliedAction);
                step.action = appliedAction;
                step.appliedAction = appliedAction;
                step.actionFrameIndex = frameIndex;
                step.hasAction = true;
                step.interaction = ConvertInteraction(interaction);
                step.targetLocked = _taskTracker.TargetLocked;
                step.resolvedTargetTray = _taskTracker.ResolvedTargetTrayId;
                step.targetSwitch = _taskTracker.TargetSwitch;

                stepReadyForWriter = true;
                if (earlyCapture != null)
                {
                    HandleCaptureCompleted(step, earlyCapture);
                }

                if (interaction.requested || interaction.fired)
                {
                    EnqueueInteractionEvent(interaction, frameIndex);
                }
            }
            catch (Exception exception)
            {
                // 캡처 요청 이후 예외가 나도 frame_index 연속성이 끊기지 않도록
                // 학습 제외용 안전 행동 레코드를 완성하고 상위 종료 경로로 예외를 전달한다.
                if (!stepReadyForWriter)
                {
                    TeleopAction safeAction = TeleopAction.Zero;
                    ApplyNormalizedActionToRawInput(step.rawInput, safeAction);
                    step.action = safeAction;
                    step.appliedAction = safeAction;
                    step.actionFrameIndex = frameIndex;
                    step.hasAction = true;
                    step.interaction = new TeleopInteractionSample
                    {
                        requested = requestedAction.interact >= 0.5f,
                        fired = false,
                        succeeded = false,
                        interactionType = "none",
                        failureReason = "tick_exception: " + exception.Message,
                    };
                    stepReadyForWriter = true;
                    if (earlyCapture != null)
                    {
                        HandleCaptureCompleted(step, earlyCapture);
                    }
                }

                throw;
            }

            return true;
        }

        private static TeleopInteractionResult CreateUnobservedInteraction(
            TeleopAction requestedAction)
        {
            bool requested = requestedAction.interact >= 0.5f;
            return new TeleopInteractionResult
            {
                requested = requested,
                fired = false,
                success = false,
                kind = TeleopInteractionKind.None,
                failReason = requested
                    ? "player_interaction_not_observed"
                    : string.Empty,
            };
        }

        private TeleopStepRecord CreateBaseStep(
            int frameIndex,
            long tickIndex,
            double tickTimestamp,
            double observedAt,
            int droppedTicksBeforeStep,
            TeleopObservation observation,
            TeleopRawInputSample rawInput,
            string taskStage,
            string vlmResult)
        {
            return new TeleopStepRecord
            {
                sessionId = _sessionId,
                episodeId = _episodeId,
                frameIndex = frameIndex,
                tickIndex = tickIndex,
                monotonicTimestampSeconds = observedAt,
                gameTimeSeconds = Time.time,
                unityFrameCount = Time.frameCount,
                controlHz = _config.ControlHz,
                controlDtSeconds = 1f / _config.ControlHz,
                zeroOrderHold = true,
                rotationZeroOrderHold = false,
                rotationApplicationMode = TeleopDatasetSchema.ROTATION_APPLICATION_MODE,
                tickTimestampSeconds = tickTimestamp,
                droppedTickCountBeforeStep = droppedTicksBeforeStep,
                rgbFrameIndex = frameIndex,
                imageWidth = _config.CaptureWidth,
                imageHeight = _config.CaptureHeight,
                observationFrameIndex = frameIndex,
                observation = observation,
                cameraPose = CaptureCameraPose(),
                rawInputFrameIndex = frameIndex,
                rawInput = rawInput,
                reward = TeleopDatasetSchema.STEP_REWARD,
                taskType = TeleopDatasetSchema.ToWireValue(_taskType),
                normalizedInstruction = _normalizedInstruction,
                instructionLanguage = TeleopDatasetSchema.INSTRUCTION_LANGUAGE,
                taskStage = taskStage ?? string.Empty,
                vlmResult = vlmResult ?? string.Empty,
                annotationSource =
                    _coreStageCollectionMode && _activeLabelSource != null
                    ? _activeLabelSource.AnnotationSource
                    : _config.EnableFirstPersonPipelineLabels
                        ? _pipelineAutoLabeler.AnnotationSource
                        : "online",
                actorBindingVersion = _config.ActorBindingVersion,
                rigsAreSeparated =
                    _roleBindings.CookRig != _roleBindings.TeleopWorkerRig,
                cameraIsBoundToTeleopWorker =
                    IsRecordingCameraBoundToTeleopWorker(),
                recorderTargetsTeleopWorker =
                    _recordedPlayerTransform == _teleopMovement.transform &&
                    _recordedActor == _teleopActor,
            };
        }

        private TeleopObservation CaptureObservation(double observedAt)
        {
            Vector3 localVelocity = _recordedPlayerTransform.InverseTransformDirection(
                _recordedCharacterController.velocity);
            float yaw = _recordedPlayerTransform.eulerAngles.y;
            double elapsed = Math.Max(
                1e-6d,
                observedAt - _lastObservationTimestamp);
            float yawRate = Mathf.DeltaAngle(_lastObservedYaw, yaw) / (float)elapsed;

            _lastObservedYaw = yaw;
            _lastObservationTimestamp = observedAt;

            return new TeleopObservation
            {
                localForwardVelocity = localVelocity.z,
                localStrafeVelocity = localVelocity.x,
                yawAngularVelocity = yawRate,
                handOccupied = _recordedActor.IsHoldingItem ? 1f : 0f,
                cameraPitch = _teleopCameraRig.PitchDegrees,
            };
        }

        private TeleopCameraPose CaptureCameraPose()
        {
            _thirdPersonCameraRig?.SnapToTarget();
            Transform cameraTransform = _recordingCamera.transform;
            Vector3 position = cameraTransform.position;
            Quaternion rotation = cameraTransform.rotation;
            return new TeleopCameraPose
            {
                positionX = position.x,
                positionY = position.y,
                positionZ = position.z,
                rotationX = rotation.x,
                rotationY = rotation.y,
                rotationZ = rotation.z,
                rotationW = rotation.w,
            };
        }

        private void QueueStepCapture(TeleopStepRecord step)
        {
            RequestStepCapture(
                step.frameIndex,
                step.monotonicTimestampSeconds,
                result => HandleCaptureCompleted(step, result));
        }

        private void RequestStepCapture(
            int frameIndex,
            double monotonicTimestampSeconds,
            Action<TeleopRgbCaptureResult> completed)
        {
            bool callbackInvoked = false;
            bool requested = _rgbCapture.TryCapture(
                frameIndex,
                monotonicTimestampSeconds,
                result =>
                {
                    callbackInvoked = true;
                    completed(result);
                },
                out string captureError);

            if (!requested && !callbackInvoked)
            {
                completed(TeleopRgbCaptureResult.Dropped(
                    frameIndex,
                    monotonicTimestampSeconds,
                    captureError));
            }
        }

        private void HandleCaptureCompleted(
            TeleopStepRecord step,
            TeleopRgbCaptureResult capture)
        {
            bool writerQueueDropped = false;
            string combinedError = capture.error ?? string.Empty;

            step.rgbCaptureTimestampSeconds = capture.requestedAtSeconds;
            step.rgbCaptureLatencyMilliseconds = capture.latencyMilliseconds;
            step.rgbDropped = capture.dropped;
            step.rgbRelativePath = string.Empty;

            if (!capture.dropped)
            {
                if (_writer.TryEnqueueFrame(
                        step.frameIndex,
                        capture.rgb24,
                        out string relativePath,
                        out string writerError))
                {
                    step.rgbRelativePath = relativePath;
                }
                else
                {
                    step.rgbDropped = true;
                    writerQueueDropped = true;
                    combinedError = AppendError(combinedError, writerError);
                }
            }

            if (step.rgbDropped)
            {
                _droppedFrameCount = SaturatingAdd(_droppedFrameCount, 1);
            }

            var captureLog = new TeleopCaptureLogRecord
            {
                frameIndex = step.frameIndex,
                requestedAtSeconds = capture.requestedAtSeconds,
                completedAtSeconds = capture.completedAtSeconds,
                latencyMilliseconds = capture.latencyMilliseconds,
                gpuReadbackDropped = capture.dropped,
                writerQueueDropped = writerQueueDropped,
                pendingGpuRequests = _rgbCapture.PendingCount,
                queuedWriterFrames = _writer.QueuedFrameCount,
                error = combinedError,
            };

            if (!_writer.TryEnqueueCaptureLog(
                    JsonUtility.ToJson(captureLog),
                    out string captureLogError))
            {
                SetAsynchronousRecorderError(
                    "capture_log 저장 큐 실패: " + captureLogError);
            }

            step.captureQueueLength =
                _rgbCapture.PendingCount + _writer.QueuedFrameCount;
            if (!_writer.TryEnqueueStep(
                    step.frameIndex,
                    JsonUtility.ToJson(step),
                    out string stepError))
            {
                SetAsynchronousRecorderError(
                    "step 저장 큐 실패: " + stepError);
            }
        }

        private void RequestTermination(
            TeleopTerminationReason reason,
            string detail)
        {
            if (!_isRecording ||
                _pendingTerminationReason != TeleopTerminationReason.None)
            {
                return;
            }

            _pendingTerminationReason = reason;
            _pendingTerminationDetail = detail ?? string.Empty;
        }

        private void SnapshotEpisodeEndTime()
        {
            if (!string.IsNullOrEmpty(_endedAtUtcIso8601))
            {
                return;
            }

            _endedAtUtcIso8601 = DateTime.UtcNow.ToString(
                "O",
                CultureInfo.InvariantCulture);
            _endedAtMonotonicSeconds = Time.realtimeSinceStartupAsDouble;
        }

        private void HandleTaskTerminalRequested(
            TeleopTerminationReason reason,
            string detail)
        {
            RequestTermination(reason, detail);
        }

        private void BeginPendingFinalization()
        {
            if (_pendingTerminationReason == TeleopTerminationReason.None ||
                _isFinalizing)
            {
                return;
            }

            BeginFinalization(
                _pendingTerminationReason,
                _pendingTerminationDetail);
        }

        private void BeginFinalization(
            TeleopTerminationReason reason,
            string detail)
        {
            if (!_isRecording || _isFinalizing)
            {
                return;
            }

            // 디스크 flush 지연은 작업 수행 시간에 포함하지 않도록 종료 요청 시각을 한 번만 고정한다.
            SnapshotEpisodeEndTime();
            _finalTerminationReason = reason;
            _finalTerminationDetail = detail ?? string.Empty;
            _isRecording = false;
            _isFinalizing = true;

            _bufferedActionSource.End();
            _actionApplier.EndControl();
            _taskTracker.End();

            // 오배식은 일반 종료 사유에 묻히지 않도록 판정 근거를 독립 이벤트로 먼저 남긴다.
            // 뒤이어 terminal observation과 episode_termination이 기록되어 §16의 순서를 보존한다.
            if (reason == TeleopTerminationReason.WrongServe)
            {
                EnqueueEvent(
                    "wrong_serve",
                    false,
                    TeleopDatasetSchema.ToWireValue(reason),
                    _finalTerminationDetail);
            }

            EnqueueEvent(
                "episode_termination",
                reason == TeleopTerminationReason.Success,
                TeleopDatasetSchema.ToWireValue(reason),
                _finalTerminationDetail);

            QueueTerminalObservation();
            _rgbCapture.StopAccepting();
            _finalizeCoroutine = StartCoroutine(FinalizeEpisodeRoutine());
        }

        private void QueueTerminalObservation()
        {
            SnapshotEpisodeEndTime();
            double now = _endedAtMonotonicSeconds;
            int frameIndex = _nextFrameIndex++;
            long terminalTickIndex = _lastTickIndex +
                _pendingDroppedTicksBeforeStep + 1L;
            TeleopRawInputSample raw = new TeleopRawInputSample
            {
                intervalStartedAtSeconds = now,
                intervalEndedAtSeconds = now,
                inputDevice = "terminal",
            };

            TeleopStepRecord terminal = CreateBaseStep(
                frameIndex,
                terminalTickIndex,
                now,
                now,
                _pendingDroppedTicksBeforeStep,
                CaptureObservation(now),
                raw,
                _coreStageCollectionMode && _activeLabelSource != null
                    ? _activeLabelSource.CurrentStage
                    : _config.EnableFirstPersonPipelineLabels
                        ? _pipelineAutoLabeler.CurrentStage
                        : "terminal",
                _coreStageCollectionMode && _activeLabelSource != null
                    ? _activeLabelSource.VlmResult
                    : _config.EnableFirstPersonPipelineLabels
                        ? _pipelineAutoLabeler.VlmResult
                        : string.Empty);
            terminal.hasAction = false;
            terminal.actionFrameIndex = -1;
            terminal.action = TeleopAction.Zero;
            terminal.appliedAction = TeleopAction.Zero;
            terminal.reward = _finalTerminationReason == TeleopTerminationReason.Success
                ? TeleopDatasetSchema.SUCCESS_REWARD
                : TeleopDatasetSchema.FAILURE_REWARD;
            terminal.isTerminalObservation = true;
            terminal.interaction = ConvertInteraction(_taskTracker.LastInteraction);
            terminal.targetLocked = _taskTracker.TargetLocked;
            terminal.candidateOracle = _taskTracker.CreateCandidateOracleSnapshot();
            terminal.resolvedTargetTray = _taskTracker.ResolvedTargetTrayId;
            terminal.targetSwitch = _taskTracker.TargetSwitch;
            FillHint(terminal);
            FillDebugState(terminal);
            QueueStepCapture(terminal);
            _pendingDroppedTicksBeforeStep = 0;
        }

        private IEnumerator FinalizeEpisodeRoutine()
        {
            double deadline =
                Time.realtimeSinceStartupAsDouble + GPU_DRAIN_TIMEOUT_SECONDS;
            while (_rgbCapture.PendingCount > 0 &&
                   Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            if (_rgbCapture.PendingCount > 0)
            {
                _rgbCapture.WaitForAllRequestsInEmergency();
            }

            yield return null;

            if (_writer.TryRequestCompletion(out string completionRequestError))
            {
                // RGB 콜백이 모두 큐에 들어간 뒤에는 플레이어·카메라를 즉시 돌려주고,
                // 저장 스레드만 비동기로 끝까지 비운다.
                RestoreRuntimeOwnership();
                double warningInterval = Math.Max(
                    1d,
                    _config.WriterFlushTimeoutSeconds);
                double nextWarningAt =
                    Time.realtimeSinceStartupAsDouble + warningInterval;
                while (!_writer.IsFlushComplete)
                {
                    if (Time.realtimeSinceStartupAsDouble >= nextWarningAt)
                    {
                        Debug.LogWarning(
                            "[TeleopEpisodeRecorder] 저장 flush가 제한 시간을 넘겨 " +
                            "부분 데이터를 보존한 채 계속 대기합니다.",
                            this);
                        nextWarningAt += warningInterval;
                    }

                    yield return null;
                }
            }
            else
            {
                Debug.LogError(
                    "[TeleopEpisodeRecorder] 저장 완료 요청 실패: " +
                    completionRequestError,
                    this);
            }

            CompleteWriterAndRestore();
        }

        private void CompleteWriterAndRestore()
        {
            string finalDirectory = string.Empty;
            string completionDetail = string.Empty;
            string error = string.Empty;

            try
            {
                int writerFlushTimeoutMilliseconds =
                    Mathf.CeilToInt(_config.WriterFlushTimeoutSeconds * 1000f);
                if (_finalTerminationReason == TeleopTerminationReason.WrongServe)
                {
                    bool discarded = _writer.DiscardEpisode(
                        writerFlushTimeoutMilliseconds,
                        out error);
                    if (discarded)
                    {
                        completionDetail = "오서빙 에피소드를 자동 폐기했습니다.";
                        Debug.Log(
                            "[TeleopEpisodeRecorder] " + completionDetail,
                            this);
                    }
                    else
                    {
                        Debug.LogError(
                            "[TeleopEpisodeRecorder] 오서빙 에피소드 폐기 실패: " + error,
                            this);
                    }
                }
                else
                {
                    bool completed = _writer.CompleteEpisode(
                        writerFlushTimeoutMilliseconds,
                        _config.CaptureWidth,
                        _config.CaptureHeight,
                        BuildFinalManifest,
                        out finalDirectory,
                        out error);

                    if (completed)
                    {
                        _completedEpisodeDirectory = finalDirectory;
                        completionDetail = finalDirectory;
                        Debug.Log(
                            $"[TeleopEpisodeRecorder] 에피소드 완료: {finalDirectory}",
                            this);
                    }
                    else
                    {
                        Debug.LogError(
                            "[TeleopEpisodeRecorder] 에피소드 부분 데이터 보존: " + error,
                            this);
                    }
                }
            }
            catch (Exception exception)
            {
                error = "종료 처리 예외: " + exception.Message;
                Debug.LogError("[TeleopEpisodeRecorder] " + error, this);
            }
            finally
            {
                RestoreRuntimeOwnership();
                _isFinalizing = false;
                _coreStageCollectionMode = false;
                _pendingTerminationReason = TeleopTerminationReason.None;
                _pendingTerminationDetail = string.Empty;
                _finalizeCoroutine = null;
                RecordingStateChanged?.Invoke(false, string.IsNullOrEmpty(error)
                    ? completionDetail
                    : error);
            }
        }

        private TeleopEpisodeManifest BuildFinalManifest(
            TeleopWriterStatistics statistics)
        {
            SnapshotEpisodeEndTime();
            RefreshCollectHoldoutIfResolved();

            bool success =
                _finalTerminationReason == TeleopTerminationReason.Success;
            Vector3 startPosition = _episodeStartPosition;

            return new TeleopEpisodeManifest
            {
                actionRegistryVersion = _config.ActionRegistryVersion,
                sessionId = _sessionId,
                episodeId = _episodeId,
                taskType = TeleopDatasetSchema.ToWireValue(_taskType),
                normalizedInstruction = _normalizedInstruction,
                instructionTemplateVersion = _config.InstructionTemplateVersion,
                startedAtUtcIso8601 = _startedAtUtcIso8601,
                endedAtUtcIso8601 = _endedAtUtcIso8601,
                startedAtMonotonicSeconds = _startedAtMonotonicSeconds,
                elapsedSeconds =
                    Math.Max(0d, _endedAtMonotonicSeconds - _startedAtMonotonicSeconds),
                timeoutSeconds = _timeoutSeconds,
                success = success,
                terminationReason =
                    TeleopDatasetSchema.ToWireValue(_finalTerminationReason),
                validForBc = success,
                isComplete = true,
                imageWidth = _config.CaptureWidth,
                imageHeight = _config.CaptureHeight,
                imageFormat = TeleopDatasetSchema.IMAGE_FORMAT_RGB24,
                imageRowOrigin =
                    TeleopDatasetSchema.IMAGE_ROW_ORIGIN_BOTTOM_LEFT,
                colorSpace = TeleopDatasetSchema.COLOR_SPACE_SRGB,
                cameraFieldOfViewDegrees = _recordingCamera.fieldOfView,
                controlHz = _config.ControlHz,
                nominalControlDtSeconds = 1f / _config.ControlHz,
                zeroOrderHold = true,
                rotationZeroOrderHold = false,
                rotationApplicationMode =
                    TeleopDatasetSchema.ROTATION_APPLICATION_MODE,
                maxYawDeltaDegreesPerTick =
                    _actionApplier.MaxYawDeltaPerTick,
                maxPitchDeltaDegreesPerTick =
                    _actionApplier.MaxPitchDeltaPerTick,
                yawPositiveDirection = "right_clockwise",
                pitchPositiveDirection = "up",
                minimumCameraPitchDegrees = _actionApplier.MinPitch,
                maximumCameraPitchDegrees = _actionApplier.MaxPitch,
                randomSeed = _randomStateFingerprint,
                startWorldPositionX = startPosition.x,
                startWorldPositionY = startPosition.y,
                startWorldPositionZ = startPosition.z,
                startWorldYaw = _episodeStartYaw,
                startCameraPitch = _episodeStartPitch,
                actorBindingVersion = _config.ActorBindingVersion,
                cookRigStableId = "cook_rig",
                teleopWorkerRigStableId = "teleop_worker_rig",
                cameraStableId = _config.CameraStableId,
                holdoutCombinationId = _holdoutAssignment.combinationId,
                holdoutPolicyVersion = _holdoutAssignment.policyVersion,
                splitAssignment =
                    TeleopDatasetSchema.ToWireValue(
                        _holdoutAssignment.splitAssignment),
                orderNumber = _taskType == TeleopTaskType.Serve
                    ? _targetOrderNumber.ToString(CultureInfo.InvariantCulture)
                    : TeleopDatasetSchema.NOT_APPLICABLE,
                customerAppearanceId = _customerAppearanceId,
                seatId = _taskType == TeleopTaskType.Serve
                    ? _targetSeatId
                    : string.IsNullOrWhiteSpace(_taskTracker.ResolvedTargetSeatId)
                        ? TeleopDatasetSchema.NOT_APPLICABLE
                        : _taskTracker.ResolvedTargetSeatId,
                layoutSeed = _randomStateFingerprint,
                evaluationOnlyCombination = _holdoutAssignment.evaluationOnly,
                stepCount = statistics.stepCount,
                actionCount = Math.Max(0, statistics.stepCount - 1),
                eventCount = statistics.eventCount,
                droppedFrameCount = _droppedFrameCount,
                droppedTickCount = _droppedTickCount,
                projectVersion = Application.productName + ":" + Application.version,
                buildVersion = Application.unityVersion,
            };
        }

        private Vector3 _episodeStartPosition;
        private float _episodeStartYaw;
        private float _episodeStartPitch;

        private void ResetEpisodeCounters(
            TeleopTaskType taskType,
            int targetOrderNumber,
            double startedAt)
        {
            _taskType = taskType;
            _targetOrderNumber = taskType == TeleopTaskType.Serve
                ? targetOrderNumber
                : -1;
            _normalizedInstruction = _coreStageCollectionMode
                ? CORE_STAGE_INSTRUCTION
                : _taskTracker.NormalizedInstruction;
            _startedAtUtcIso8601 = DateTime.UtcNow.ToString(
                "O",
                CultureInfo.InvariantCulture);
            _startedAtMonotonicSeconds = startedAt;
            _endedAtUtcIso8601 = string.Empty;
            _endedAtMonotonicSeconds = double.NaN;
            _timeoutSeconds = _config.GetTimeoutSeconds(taskType);
            _nextFrameIndex = 0;
            _droppedFrameCount = 0;
            _droppedTickCount = 0;
            _pendingDroppedTicksBeforeStep = 0;
            _lastTickIndex = -1L;
            _lastRequestedAction = TeleopAction.Zero;
            _lastObservedYaw = _recordedPlayerTransform.eulerAngles.y;
            _lastObservationTimestamp = startedAt;
            _pendingTerminationReason = TeleopTerminationReason.None;
            _pendingTerminationDetail = string.Empty;
            _finalTerminationReason = TeleopTerminationReason.None;
            _finalTerminationDetail = string.Empty;
            _completedEpisodeDirectory = string.Empty;
            _asynchronousRecorderError = string.Empty;
            _randomStateFingerprint = CaptureRandomStateFingerprint();
            _episodeStartPosition = _recordedPlayerTransform.position;
            _episodeStartYaw = _recordedPlayerTransform.eulerAngles.y;
            _episodeStartPitch = _teleopCameraRig.PitchDegrees;
        }

        private void RefreshCollectHoldoutIfResolved()
        {
            if (_taskType != TeleopTaskType.CollectAndReturnTray)
            {
                return;
            }

            string sourceSeat = _taskTracker.ResolvedTargetSeatId;
            TeleopHoldoutKey key =
                TeleopHoldoutKey.CreateCollectAndReturnTray(sourceSeat);
            _holdoutAssignment = _config.CreateHoldoutPolicy().Resolve(key);
            WarnIfUnassigned(_holdoutAssignment);
        }

        private void FillHint(TeleopStepRecord step)
        {
            if (_coreStageCollectionMode)
            {
                // AAA 픽셀 계약은 단계·행동만 감독하고 방향 힌트나 주문 번호 정답을 입력에 넣지 않는다.
                step.hint = "unavailable";
                step.targetVisible = false;
                step.debugTargetDistance = _targetServingTray == null
                    ? -1f
                    : Vector3.Distance(
                        _recordingCamera.transform.position,
                        _targetServingTray.transform.position);
                return;
            }

            if (_config.EnableFirstPersonPipelineLabels)
            {
                step.hint = "unavailable";
                step.targetVisible = _pipelineAutoLabeler.HasCenteredCandidate;
                step.debugTargetDistance = _targetCustomer == null
                    ? -1f
                    : Vector3.Distance(
                        _recordingCamera.transform.position,
                        _targetCustomer.transform.position);
                return;
            }

            Transform target = ResolveCurrentHintTarget(out float aimHeightOffset);
            if (target == null ||
                !TryEvaluateVisibleDirection(target, aimHeightOffset, out string hint))
            {
                step.hint = "not_visible";
                step.targetVisible = false;
                step.debugTargetDistance = target == null
                    ? -1f
                    : Vector3.Distance(_recordingCamera.transform.position, target.position);
                return;
            }

            step.hint = hint;
            step.targetVisible = true;
            step.debugTargetDistance =
                Vector3.Distance(_recordingCamera.transform.position, target.position);
        }

        /// <summary>현재 힌트 대상과, 그 트랜스폼 원점에서 위로 얼마를 조준해야 하는지를 함께 돌려준다.</summary>
        /// <param name="aimHeightOffset">
        /// 손님만 <see cref="CUSTOMER_HINT_AIM_HEIGHT"/>를 쓴다. 트레이·배선대·트레이 스테이션은
        /// 원점 자체가 눈높이 근처이거나 근접 상호작용 대상이라 보정이 필요 없다.
        /// </param>
        private Transform ResolveCurrentHintTarget(out float aimHeightOffset)
        {
            aimHeightOffset = 0f;

            if (_taskType == TeleopTaskType.Serve)
            {
                if (_taskTracker.CurrentStage == "acquire_serving_tray")
                {
                    return _targetServingTray != null
                        ? _targetServingTray.transform
                        : _servingMat != null ? _servingMat.transform : null;
                }

                if (_targetCustomer == null)
                {
                    return null;
                }

                aimHeightOffset = CUSTOMER_HINT_AIM_HEIGHT;
                return _targetCustomer.transform;
            }

            if (_taskTracker.TargetLocked &&
                GetHeldServingTray() != null)
            {
                return _trayStation != null ? _trayStation.transform : null;
            }

            return _taskTracker.ResolvedTargetTray != null
                ? _taskTracker.ResolvedTargetTray.transform
                : null;
        }

        private bool TryEvaluateVisibleDirection(
            Transform target,
            float aimHeightOffset,
            out string direction)
        {
            // 조준점은 트랜스폼 원점이 아니라 "모델이 실제로 판독하는 지점"이다.
            // 레이캐스트 길이가 ray.magnitude로 이 점에서 끊기므로 뒤쪽 지오메트리는 잡히지 않는다.
            Vector3 targetPosition = target.position + Vector3.up * aimHeightOffset;
            Vector3 viewport = _recordingCamera.WorldToViewportPoint(targetPosition);
            if (viewport.z <= 0f ||
                viewport.x < 0f || viewport.x > 1f ||
                viewport.y < 0f || viewport.y > 1f)
            {
                direction = "not_visible";
                return false;
            }

            Vector3 origin = _recordingCamera.transform.position;
            Vector3 ray = targetPosition - origin;
            if (Physics.Raycast(
                    origin,
                    ray.normalized,
                    out RaycastHit hit,
                    ray.magnitude,
                    ~0,
                    QueryTriggerInteraction.Ignore) &&
                hit.transform != target &&
                !hit.transform.IsChildOf(target) &&
                !target.IsChildOf(hit.transform))
            {
                direction = "not_visible";
                return false;
            }

            direction = viewport.x < 0.4f
                ? "left"
                : viewport.x > 0.6f ? "right" : "center";
            return true;
        }

        private void FillDebugState(TeleopStepRecord step)
        {
            Vector3 position = _recordedPlayerTransform.position;
            step.debugWorldPositionX = position.x;
            step.debugWorldPositionY = position.y;
            step.debugWorldPositionZ = position.z;
            step.debugWorldYaw = _recordedPlayerTransform.eulerAngles.y;
            step.debugHeldItemType = _recordedActor.HeldItem != null
                ? _recordedActor.HeldItem.name
                : string.Empty;
            step.debugTrayState = DescribeHeldTrayState();
            step.captureQueueLength =
                _rgbCapture.PendingCount + _writer.QueuedFrameCount;
        }

        private string DescribeHeldTrayState()
        {
            ServingTray tray = GetHeldServingTray();
            if (tray == null)
            {
                return "not_holding_tray";
            }

            try
            {
                PickupableItem[] items =
                    ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
                for (int index = 0; index < items.Length; index++)
                {
                    if (items[index] != null)
                    {
                        return "loaded";
                    }
                }
                return "empty";
            }
            catch (Exception)
            {
                return "unknown";
            }
        }

        private ServingTray GetHeldServingTray()
        {
            PickupableItem heldItem = _recordedActor != null
                ? _recordedActor.HeldItem
                : null;
            if (ReferenceEquals(heldItem, _cachedHeldItemForTray))
            {
                return _cachedHeldTray;
            }

            _cachedHeldItemForTray = heldItem;
            _cachedHeldTray = heldItem != null
                ? heldItem.GetComponent<ServingTray>()
                : null;
            return _cachedHeldTray;
        }

        private void EnqueueInteractionEvent(
            TeleopInteractionResult interaction,
            int frameIndex)
        {
            var eventRecord = new TeleopEventRecord
            {
                sessionId = _sessionId,
                episodeId = _episodeId,
                frameIndex = frameIndex,
                monotonicTimestampSeconds = Time.realtimeSinceStartupAsDouble,
                eventType = "interaction_" + ToWireInteractionKind(interaction.kind),
                succeeded = interaction.success,
                result = interaction.success
                    ? "success"
                    : interaction.failReason ?? string.Empty,
                evidence =
                    $"requested={interaction.requested}, fired={interaction.fired}, " +
                    $"target_type={interaction.targetType}, target_id={interaction.targetId}",
            };
            EnqueueEvent(eventRecord);
        }

        private void EnqueueEvent(
            string eventType,
            bool succeeded,
            string result,
            string evidence)
        {
            EnqueueEvent(new TeleopEventRecord
            {
                sessionId = _sessionId,
                episodeId = _episodeId,
                frameIndex = Math.Max(-1, _nextFrameIndex - 1),
                monotonicTimestampSeconds = Time.realtimeSinceStartupAsDouble,
                eventType = eventType,
                succeeded = succeeded,
                result = result ?? string.Empty,
                evidence = evidence ?? string.Empty,
            });
        }

        private void EnqueueEvent(TeleopEventRecord eventRecord)
        {
            if (_writer == null || !_writer.IsWriting)
            {
                return;
            }

            if (!_writer.TryEnqueueEvent(
                    JsonUtility.ToJson(eventRecord),
                    out string error))
            {
                SetAsynchronousRecorderError("event 저장 큐 실패: " + error);
            }
        }

        private static TeleopRawInputSample ConvertRawInput(
            TeleopRawInputSnapshot raw,
            TeleopAction appliedAction)
        {
            return new TeleopRawInputSample
            {
                wHeld = raw.wHeld,
                aHeld = raw.aHeld,
                sHeld = raw.sHeld,
                dHeld = raw.dHeld,
                interactPressed = raw.fPressed,
                interactHeld = raw.fHeld,
                interactReleased = raw.fReleased,
                accumulatedMouseDeltaX = raw.mouseDeltaX,
                accumulatedMouseDeltaY = raw.mouseDeltaY,
                mouseSensitivity = raw.mouseSensitivity,
                invertY = raw.invertY,
                normalizedForward = appliedAction.forward,
                normalizedStrafe = appliedAction.strafe,
                normalizedYaw = appliedAction.yaw,
                normalizedPitch = appliedAction.pitch,
                movementWasClamped =
                    (raw.wHeld || raw.sHeld) &&
                    (raw.aHeld || raw.dHeld),
                yawWasClamped = raw.yawClamped,
                pitchWasClamped = raw.pitchClamped,
                intervalStartedAtSeconds = raw.intervalStartedAt,
                intervalEndedAtSeconds = raw.intervalEndedAt,
                lastInputEventAtSeconds = raw.lastInputEventAt,
                renderSampleCount = raw.renderSampleCount,
                inputDevice = raw.inputDevice ?? string.Empty,
                yawDegreesBeforeClamp = raw.yawDegreesBeforeClamp,
                pitchDegreesBeforeClamp = raw.pitchDegreesBeforeClamp,
                yawDegreesAfterClamp = raw.yawDegreesAfterClamp,
                pitchDegreesAfterClamp = raw.pitchDegreesAfterClamp,
            };
        }

        private static void ApplyNormalizedActionToRawInput(
            TeleopRawInputSample rawInput,
            TeleopAction appliedAction)
        {
            if (rawInput == null)
            {
                return;
            }

            rawInput.normalizedForward = appliedAction.forward;
            rawInput.normalizedStrafe = appliedAction.strafe;
            rawInput.normalizedYaw = appliedAction.yaw;
            rawInput.normalizedPitch = appliedAction.pitch;
        }

        private static TeleopInteractionSample ConvertInteraction(
            TeleopInteractionResult result)
        {
            return new TeleopInteractionSample
            {
                requested = result.requested,
                fired = result.fired,
                succeeded = result.success,
                interactionType = ToWireInteractionKind(result.kind),
                failureReason = result.failReason ?? string.Empty,
                targetType = result.targetType ?? string.Empty,
                targetId = result.targetId ?? string.Empty,
                gameplayResult = result.success ? "success" : result.failReason ?? string.Empty,
                serveResult = result.serveResult ?? string.Empty,
                pickupResult = result.pickupResult ?? string.Empty,
                returnResult = result.returnResult ?? string.Empty,
                requestsTermination = result.requestsTermination,
            };
        }

        private static string ToWireInteractionKind(TeleopInteractionKind kind)
        {
            switch (kind)
            {
                case TeleopInteractionKind.Pickup:
                    return "pickup";
                case TeleopInteractionKind.Serve:
                    return "serve";
                case TeleopInteractionKind.ReturnTray:
                    return "return_tray";
                case TeleopInteractionKind.Place:
                    return "place";
                default:
                    return "none";
            }
        }

        private static TeleopRawInputSnapshot CreateNonHumanRawSnapshot(double now)
        {
            return new TeleopRawInputSnapshot
            {
                intervalStartedAt = now,
                intervalEndedAt = now,
                inputDevice = "ai_or_replay",
            };
        }

        private void RestoreRuntimeOwnership()
        {
            // 관측 구간 해제 — 모든 종료·중단·실패 경로가 이 메서드를 지나므로 여기 한 곳이면 충분하다.
            // Release는 등록 주인이 자신일 때만 해제하므로 추론 중 등록을 지우지 않는다.
            ObservationCameraRegistry.Release(_recordingCamera);
            _thirdPersonCameraRig?.EndFollowing();
            _pipelineAutoLabeler?.End();
            _bufferedActionSource?.End();
            _actionApplier?.EndControl();
            SyncSourcePlayerToRecordedWorkerPose();
            _cameraOwnership?.Restore();
            _inputOwnership?.Restore();
            // TrySetActionSource로 선택한 사람/AI 정책은 에피소드 사이에도 유지한다.
            // 여기서는 런타임 소유권만 복원하고 입력원 구성은 변경하지 않는다.
            _cachedHeldItemForTray = null;
            _cachedHeldTray = null;
        }

        /// <summary>
        /// 녹화 전용 연속 수집에서는 카메라 소유권을 Player로 돌려주기 전에 Player를
        /// 방금 직원이 끝낸 위치로 옮긴다. 따라서 편 사이 화면이 배선대로 튀지 않고,
        /// 사용자가 걸어서 위치를 바꾸면 다음 F4도 바로 그 현재 위치에서 시작한다.
        /// </summary>
        private void SyncSourcePlayerToRecordedWorkerPose()
        {
            if (_config == null ||
                !_config.PreserveWorkerPoseBetweenEpisodes ||
                !_hasRecordedWorkerPose ||
                _sourcePlayerTransform == null ||
                _sourcePlayerCameraRig == null ||
                _recordedPlayerTransform == null ||
                _teleopCameraRig == null)
            {
                return;
            }

            CharacterController sourceController =
                _sourcePlayerTransform.GetComponent<CharacterController>();
            bool controllerWasEnabled =
                sourceController != null && sourceController.enabled;
            try
            {
                if (sourceController != null)
                {
                    sourceController.enabled = false;
                }

                _sourcePlayerTransform.SetPositionAndRotation(
                    _recordedPlayerTransform.position,
                    Quaternion.Euler(
                        0f,
                        _recordedPlayerTransform.eulerAngles.y,
                        0f));
                ServeModeReflection.SetField(
                    _sourcePlayerCameraRig,
                    "_pitch",
                    -_teleopCameraRig.PitchDegrees);
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[TeleopEpisodeRecorder] 편 사이 현재 위치 유지 실패: " +
                    exception.Message,
                    this);
            }
            finally
            {
                if (sourceController != null)
                {
                    sourceController.enabled = controllerWasEnabled;
                }
            }
        }

        private void CacheLocalComponents()
        {
            _roleBindings = _roleBindings != null
                ? _roleBindings
                : GetComponent<ServeModeRoleBindings>();
            _humanInputSource = _humanInputSource != null
                ? _humanInputSource
                : GetComponent<TeleopHumanInputSource>();
            _bufferedActionSource = _bufferedActionSource != null
                ? _bufferedActionSource
                : GetComponent<TeleopBufferedActionSource>();
            _actionApplier = _actionApplier != null
                ? _actionApplier
                : GetComponent<TeleopActionApplier>();
            _interactionExecutor = _interactionExecutor != null
                ? _interactionExecutor
                : GetComponent<TeleopInteractionExecutor>();
            _inputOwnership = _inputOwnership != null
                ? _inputOwnership
                : GetComponent<TeleopInputOwnership>();
            _cameraOwnership = _cameraOwnership != null
                ? _cameraOwnership
                : GetComponent<TeleopCameraOwnership>();
            _taskTracker = _taskTracker != null
                ? _taskTracker
                : GetComponent<TeleopTaskTracker>();
            _pipelineAutoLabeler = _pipelineAutoLabeler != null
                ? _pipelineAutoLabeler
                : GetComponent<FirstPersonPipelineAutoLabeler>();
            _rgbCapture = _rgbCapture != null
                ? _rgbCapture
                : GetComponent<TeleopRgbCapture>();
            _writer = _writer != null
                ? _writer
                : GetComponent<TeleopEpisodeWriter>();
        }

        private void SubscribeTaskTracker()
        {
            if (_taskTracker == null)
            {
                CacheLocalComponents();
            }

            if (_taskTracker != null)
            {
                _taskTracker.TerminalRequested -= HandleTaskTerminalRequested;
                _taskTracker.TerminalRequested += HandleTaskTerminalRequested;
            }
        }

        private void UnsubscribeTaskTracker()
        {
            if (_taskTracker != null)
            {
                _taskTracker.TerminalRequested -= HandleTaskTerminalRequested;
            }
        }

        private string ResolveDatasetRoot(TeleopTaskType taskType)
        {
            string configuredRoot = _config.DatasetRootOverride?.Trim();
            string datasetRoot;
            if (string.IsNullOrWhiteSpace(configuredRoot))
            {
                datasetRoot = System.IO.Path.Combine(
                    Application.persistentDataPath,
                    DATASET_DIRECTORY_NAME);
            }
            else
            {
                datasetRoot = System.IO.Path.IsPathRooted(configuredRoot)
                    ? configuredRoot
                    : System.IO.Path.Combine(
                        Application.persistentDataPath,
                        configuredRoot);
            }

            // 작업별 데이터셋 루트를 분리해 학습 파이프라인이 파일 경로만으로도 작업군을 구분하게 한다.
            switch (taskType)
            {
                case TeleopTaskType.Serve:
                    return System.IO.Path.Combine(datasetRoot, SERVE_DATASET_DIRECTORY_NAME);

                case TeleopTaskType.CollectAndReturnTray:
                    return System.IO.Path.Combine(datasetRoot, COLLECT_DATASET_DIRECTORY_NAME);

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(taskType),
                        taskType,
                        "지원하지 않는 텔레옵 작업 종류입니다.");
            }
        }

        private string BuildEpisodeId()
        {
            _episodeSequence++;
            return "episode_" +
                DateTime.UtcNow.ToString(
                    "yyyyMMdd_HHmmss_fff",
                    CultureInfo.InvariantCulture) +
                "_" +
                _episodeSequence.ToString("D3", CultureInfo.InvariantCulture);
        }

        private static bool HasCompetingController(AI_Movement movement)
        {
            if (movement == null)
            {
                return true;
            }

            AIExecutor executor = movement.GetComponent<AIExecutor>();
            AIDebugCommand debugCommand = movement.GetComponent<AIDebugCommand>();
            return (executor != null && executor.enabled) ||
                   (debugCommand != null && debugCommand.enabled);
        }

        private static int CaptureRandomStateFingerprint()
        {
            string stateJson = JsonUtility.ToJson(UnityEngine.Random.state);
            unchecked
            {
                uint hash = 2166136261u;
                for (int index = 0; index < stateJson.Length; index++)
                {
                    hash ^= stateJson[index];
                    hash *= 16777619u;
                }
                return (int)hash;
            }
        }

        private static void WarnIfUnassigned(TeleopHoldoutAssignment assignment)
        {
            if (assignment != null &&
                assignment.splitAssignment == TeleopSplitAssignment.Unassigned)
            {
                Debug.LogWarning(
                    "[TeleopEpisodeRecorder] 현재 조합은 holdout 정책에 예약되지 않아 split=unassigned로 기록됩니다.");
            }
        }

        private void AddPrivateKeyBindings<T>(T[] targets, string fieldName)
            where T : MonoBehaviour
        {
            for (int index = 0; index < targets.Length; index++)
            {
                _privateKeyBindings.Add(new TeleopPrivateKeyBinding
                {
                    target = targets[index],
                    fieldName = fieldName,
                });
            }
        }

        private static void AddAll<T>(
            ICollection<MonoBehaviour> destination,
            T[] sources)
            where T : MonoBehaviour
        {
            for (int index = 0; index < sources.Length; index++)
            {
                destination.Add(sources[index]);
            }
        }

        private void SetAsynchronousRecorderError(string error)
        {
            if (string.IsNullOrWhiteSpace(_asynchronousRecorderError))
            {
                _asynchronousRecorderError = error;
            }
        }

        private static int SaturatingAdd(int left, int right)
        {
            long sum = (long)left + right;
            return sum > int.MaxValue ? int.MaxValue : (int)sum;
        }

        private static string AppendError(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left))
            {
                return right ?? string.Empty;
            }
            return string.IsNullOrWhiteSpace(right) ? left : left + " | " + right;
        }

        private void OnDisable()
        {
            if (_isShuttingDown)
            {
                return;
            }

            _isShuttingDown = true;
            try
            {
                if ((_isRecording || _isFinalizing) && _writer != null && _writer.IsWriting)
                {
                    if (_isRecording)
                    {
                        SnapshotEpisodeEndTime();
                        _finalTerminationReason =
                            TeleopTerminationReason.UnexpectedGameplayFailure;
                        _finalTerminationDetail =
                            "Recorder가 비활성화되어 긴급 종료했습니다.";
                        _isRecording = false;
                        _isFinalizing = true;
                        _bufferedActionSource?.End();
                        _actionApplier?.EndControl();
                        _taskTracker?.End();
                        EnqueueEvent(
                            "episode_termination",
                            false,
                            TeleopDatasetSchema.ToWireValue(_finalTerminationReason),
                            _finalTerminationDetail);
                        QueueTerminalObservation();
                        _rgbCapture?.StopAccepting();
                    }

                    _rgbCapture?.WaitForAllRequestsInEmergency();
                    CompleteWriterAndRestore();
                }
                else if (_externalControlOwner == null)
                {
                    RestoreRuntimeOwnership();
                }
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[TeleopEpisodeRecorder] OnDisable 긴급 복원 실패: " + exception,
                    this);
                if (_externalControlOwner == null)
                {
                    RestoreRuntimeOwnership();
                }
            }
            finally
            {
                UnsubscribeTaskTracker();
                _isShuttingDown = false;
            }
        }
    }
}
