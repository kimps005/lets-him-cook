using System;
using System.Collections;
using System.Globalization;
using System.IO;
using AI.Teleop.Core;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop.Collection
{
    /// <summary>
    /// AAA 씬에서 배선대 모니터 보기 → 트레이 보기 → 실제 픽업만 자동 시연·기록한다.
    /// 시작 위치와 정면 시선은 매 편 동일하며 a0/a1 이동은 항상 0으로 고정한다.
    /// </summary>
    [DefaultExecutionOrder(1250)]
    [DisallowMultipleComponent]
    public sealed class CoreStageAutoCollector : MonoBehaviour,
        ITeleopActionSource,
        ITeleopEpisodeLabelSource
    {
        public const string STAGE_LOOK_AT_ORDER_MONITOR =
            "LOOK_AT_ORDER_MONITOR";
        public const string STAGE_LOOK_AT_SERVING_TRAY =
            "LOOK_AT_SERVING_TRAY";
        public const string STAGE_PICKUP_SERVING_TRAY =
            "PICKUP_SERVING_TRAY";

        private const string ANNOTATION_SOURCE =
            "unity_oracle_core_stage_expert";

        [Header("자동수집 실행")]
        [SerializeField] private bool _autoStart = true;
        [Min(1)]
        [SerializeField] private int _targetEpisodeCount = 255;
        [Range(1, 15)]
        [SerializeField] private int _firstOrderNumber = 1;
        [Min(0f)]
        [SerializeField] private float _betweenEpisodesSeconds = 0.4f;
        [Min(1)]
        [SerializeField] private int _maximumConsecutiveFailures = 5;

        [Header("고정 시작 자세")]
        [SerializeField] private Vector2 _startOffsetFromServingMat =
            new Vector2(0f, -1.1f);
        [SerializeField] private float _initialCameraPitchDegrees;

        [Header("화면 중앙 판정")]
        [Range(0.01f, 0.25f)]
        [SerializeField] private float _centerHalfWidth = 0.07f;
        [Range(0.01f, 0.25f)]
        [SerializeField] private float _centerHalfHeight = 0.09f;
        [Min(1)]
        [SerializeField] private int _stableCenterTicks = 3;
        [Min(1)]
        [SerializeField] private int _minimumLookTicks = 4;
        [Min(1)]
        [SerializeField] private int _pickupSettleTicks = 2;
        [Min(10)]
        [SerializeField] private int _maximumEpisodeTicks = 140;

        private TeleopEpisodeRecorder _recorder;
        private ServeModeRoleBindings _roleBindings;
        private TeleopActionApplier _actionApplier;
        private ServingCounterManager _counter;
        private ServingMat _servingMat;
        private TeleopFirstPersonCameraRig _teleopCameraRig;
        private UnityEngine.Camera _teleopCamera;
        private Player_Movement _sourcePlayerMovement;
        private CameraRig _sourceCameraRig;
        private ServingTray _preparedTray;
        private Transform _monitorAimTarget;
        private Coroutine _collectionRoutine;
        private int _completedEpisodes;
        private int _successfulEpisodes;
        private int _episodeTicks;
        private int _stageTicks;
        private int _centeredTicks;
        private int _retryAllowedTick;
        private bool _policyActive;
        private bool _interactRequested;
        private bool _pickupSucceeded;
        private bool _failureRequested;

        /// <summary>현재 프레임에 기록할 FSM 단계.</summary>
        public string CurrentStage { get; private set; } =
            STAGE_LOOK_AT_ORDER_MONITOR;

        /// <summary>픽셀 계약에는 판정 토큰을 저장하지 않는다.</summary>
        public string VlmResult => string.Empty;

        /// <summary>Unity 정답 기반 자동 시연 라벨의 출처.</summary>
        public string AnnotationSource => ANNOTATION_SOURCE;

        /// <summary>자동수집 코루틴이 실행 중인지 여부.</summary>
        public bool IsRunning => _collectionRoutine != null;

        /// <summary>성공·실패를 합친 완료 에피소드 수.</summary>
        public int CompletedEpisodes => _completedEpisodes;

        /// <summary>실제 트레이 픽업에 성공한 에피소드 수.</summary>
        public int SuccessfulEpisodes => _successfulEpisodes;

        private void Awake()
        {
            ResolveReferences();
        }

        private void Start()
        {
            if (_autoStart)
            {
                StartCollection();
            }
        }

        /// <summary>Inspector 또는 테스트에서 설정한 횟수의 자동수집을 시작한다.</summary>
        public void StartCollection()
        {
            if (_collectionRoutine != null)
            {
                Debug.LogWarning("[AAA AutoCollector] 이미 자동수집 중입니다.", this);
                return;
            }

            _collectionRoutine = StartCoroutine(RunCollectionRoutine());
        }

        private IEnumerator RunCollectionRoutine()
        {
            // 모든 ServeMode 관리자의 Start 초기화가 끝난 뒤 실제 트레이 스택을 사용한다.
            yield return null;

            if (!ResolveReferences())
            {
                Debug.LogError(
                    "[AAA AutoCollector] 자동수집 초기화 실패: 필수 참조 누락",
                    this);
                _collectionRoutine = null;
                yield break;
            }

            if (!_recorder.TrySetActionSource(this, out string sourceError))
            {
                Debug.LogError(
                    "[AAA AutoCollector] 행동 소스 연결 실패: " + sourceError,
                    this);
                _collectionRoutine = null;
                yield break;
            }

            _completedEpisodes = 0;
            _successfulEpisodes = 0;
            int nextOrderNumber = Mathf.Clamp(_firstOrderNumber, 1, 15);
            int consecutiveFailures = 0;

            while (_successfulEpisodes < _targetEpisodeCount)
            {
                if (!_counter.TryPrepareCoreStageTrainingTray(
                        _roleBindings.TeleopWorkerActor,
                        nextOrderNumber,
                        out _preparedTray,
                        out string prepareError))
                {
                    Debug.LogError(
                        "[AAA AutoCollector] 트레이 준비 실패: " + prepareError,
                        this);
                    break;
                }

                if (!ApplyFixedStartPose(_preparedTray, out string poseError))
                {
                    Debug.LogError(
                        "[AAA AutoCollector] 고정 시작 자세 적용 실패: " + poseError,
                        this);
                    CleanupPreparedTray();
                    break;
                }

                BeginPolicyEpisode();
                if (!_recorder.TryBeginCoreStagePickupEpisode(
                        nextOrderNumber,
                        out string beginError))
                {
                    Debug.LogError(
                        "[AAA AutoCollector] 녹화 시작 실패: " + beginError,
                        this);
                    _policyActive = false;
                    CleanupPreparedTray();
                    break;
                }

                while (_recorder.IsRecording || _recorder.IsFinalizing)
                {
                    yield return null;
                }

                _policyActive = false;
                string completedDirectory =
                    _recorder.CompletedEpisodeDirectory;
                string rejectionReason = _pickupSucceeded
                    ? string.Empty
                    : "pickup_failed";
                bool accepted = _pickupSucceeded &&
                    IsCleanCompletedEpisode(
                        completedDirectory,
                        out rejectionReason);
                string organizedPath = OrganizeCompletedEpisode(
                    completedDirectory,
                    accepted);
                _completedEpisodes++;
                if (accepted)
                {
                    _successfulEpisodes++;
                    consecutiveFailures = 0;
                }
                else
                {
                    consecutiveFailures++;
                }

                AppendCollectionResult(
                    _completedEpisodes,
                    nextOrderNumber,
                    accepted,
                    organizedPath);
                Debug.Log(
                    $"[AAA AutoCollector] 성공 {_successfulEpisodes}/{_targetEpisodeCount}, " +
                    $"시도 {_completedEpisodes}회 " +
                    $"{(accepted ? "성공" : "실패")} — order={nextOrderNumber}, " +
                    $"reason={(accepted ? "clean" : rejectionReason)}, " +
                    $"path={organizedPath}",
                    this);

                CleanupPreparedTray();
                if (consecutiveFailures >= _maximumConsecutiveFailures)
                {
                    Debug.LogError(
                        $"[AAA AutoCollector] 연속 실패 {consecutiveFailures}회로 " +
                        "자동수집을 중단합니다. Rejected 원인을 먼저 확인하세요.",
                        this);
                    break;
                }

                // 실패한 번호를 넘기면 번호별 표본 수가 틀어지므로 같은 번호를 재시도한다.
                if (accepted)
                {
                    nextOrderNumber = nextOrderNumber >= 15
                        ? 1
                        : nextOrderNumber + 1;
                }

                if (_successfulEpisodes < _targetEpisodeCount &&
                    _betweenEpisodesSeconds > 0f)
                {
                    yield return new WaitForSecondsRealtime(
                        _betweenEpisodesSeconds);
                }
                else
                {
                    yield return null;
                }
            }

            Debug.Log(
                $"[AAA AutoCollector] 자동수집 완료 — " +
                $"성공={_successfulEpisodes}, " +
                $"실패={_completedEpisodes - _successfulEpisodes}, " +
                $"시도={_completedEpisodes}, 목표={_targetEpisodeCount}",
                this);
            _collectionRoutine = null;
        }

        private static bool IsCleanCompletedEpisode(
            string episodePath,
            out string rejectionReason)
        {
            if (string.IsNullOrWhiteSpace(episodePath) ||
                !Directory.Exists(episodePath))
            {
                rejectionReason = "episode_directory_missing";
                return false;
            }

            string manifestPath = Path.Combine(episodePath, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                rejectionReason = "manifest_missing";
                return false;
            }

            try
            {
                TeleopEpisodeManifest manifest = JsonUtility.FromJson<
                    TeleopEpisodeManifest>(File.ReadAllText(manifestPath));
                if (manifest == null || !manifest.success ||
                    !manifest.validForBc || !manifest.isComplete)
                {
                    rejectionReason = "episode_not_training_ready";
                    return false;
                }

                if (manifest.integrity == null ||
                    !manifest.integrity.isValid)
                {
                    rejectionReason = "integrity_failed";
                    return false;
                }

                if (manifest.droppedFrameCount != 0 ||
                    manifest.droppedTickCount != 0)
                {
                    rejectionReason =
                        $"capture_drop(frame={manifest.droppedFrameCount}," +
                        $"tick={manifest.droppedTickCount})";
                    return false;
                }
            }
            catch (Exception exception)
            {
                rejectionReason = "manifest_read_failed:" +
                    exception.GetBaseException().Message;
                return false;
            }

            rejectionReason = string.Empty;
            return true;
        }

        /// <summary>레코더가 행동을 저장하기 전에 화면 중앙 안정화와 단계 전이를 갱신한다.</summary>
        public void Tick(double monotonicTimeSeconds)
        {
            if (!_policyActive || _failureRequested)
            {
                return;
            }

            _episodeTicks++;
            _stageTicks++;
            if (_episodeTicks > _maximumEpisodeTicks)
            {
                _failureRequested = true;
                _recorder.RequestCoreStageFailure(
                    $"AAA 핵심 단계 자동수집이 {_maximumEpisodeTicks}틱 안에 픽업하지 못했습니다.");
                return;
            }

            if (CurrentStage == STAGE_LOOK_AT_ORDER_MONITOR)
            {
                UpdateCenteredTicks(ResolveMonitorAimPoint());
                if (_stageTicks >= _minimumLookTicks &&
                    _centeredTicks >= _stableCenterTicks)
                {
                    SetStage(STAGE_LOOK_AT_SERVING_TRAY);
                }
                return;
            }

            if (CurrentStage == STAGE_LOOK_AT_SERVING_TRAY)
            {
                UpdateCenteredTicks(ResolveTrayAimPoint());
                if (_stageTicks >= _minimumLookTicks &&
                    _centeredTicks >= _stableCenterTicks)
                {
                    SetStage(STAGE_PICKUP_SERVING_TRAY);
                }
            }
        }

        /// <summary>현재 단계의 전문가 행동을 10Hz 정답으로 반환한다.</summary>
        public bool TryGetAction(
            long tickIndex,
            double tickTimestampSeconds,
            out TeleopAction action)
        {
            if (!_policyActive)
            {
                action = TeleopAction.Zero;
                return false;
            }

            if (CurrentStage == STAGE_LOOK_AT_ORDER_MONITOR)
            {
                action = CreateLookAction(ResolveMonitorAimPoint());
                return true;
            }

            if (CurrentStage == STAGE_LOOK_AT_SERVING_TRAY)
            {
                action = CreateLookAction(ResolveTrayAimPoint());
                return true;
            }

            Vector3 trayAimPoint = ResolveTrayAimPoint();
            if (!IsCentered(trayAimPoint))
            {
                action = CreateLookAction(trayAimPoint);
                return true;
            }

            if (!_interactRequested &&
                _stageTicks >= _pickupSettleTicks &&
                _episodeTicks >= _retryAllowedTick)
            {
                _interactRequested = true;
                action = new TeleopAction(0f, 0f, 0f, 0f, 1f);
                return true;
            }

            action = TeleopAction.Zero;
            return true;
        }

        /// <summary>실제 상호작용 성공과 손 상태를 함께 확인해 픽업 종료를 요청한다.</summary>
        public void ObserveInteraction(
            TeleopInteractionResult result,
            bool holdingServingTray)
        {
            if (!_policyActive ||
                CurrentStage != STAGE_PICKUP_SERVING_TRAY ||
                !result.requested)
            {
                return;
            }

            if (result.fired && result.success && holdingServingTray)
            {
                _pickupSucceeded = _recorder.TryRequestCoreStagePickupSuccess(
                    out string successError);
                if (!_pickupSucceeded)
                {
                    Debug.LogError(
                        "[AAA AutoCollector] 픽업 성공 종료 거부: " + successError,
                        this);
                    _failureRequested = true;
                    _recorder.RequestCoreStageFailure(successError);
                }
                return;
            }

            // 조준 누락이나 쿨다운은 복구 가능한 실패다. 0.4초 뒤 화면을 다시 확인하고 한 번 더 누른다.
            _interactRequested = false;
            _retryAllowedTick = _episodeTicks + 4;
        }

        private bool ResolveReferences()
        {
            _recorder = _recorder != null
                ? _recorder
                : FindFirstObjectByType<TeleopEpisodeRecorder>();
            _roleBindings = _roleBindings != null
                ? _roleBindings
                : FindFirstObjectByType<ServeModeRoleBindings>();
            _actionApplier = _actionApplier != null
                ? _actionApplier
                : FindFirstObjectByType<TeleopActionApplier>();
            _counter = _counter != null
                ? _counter
                : FindFirstObjectByType<ServingCounterManager>();
            _servingMat = _servingMat != null
                ? _servingMat
                : FindFirstObjectByType<ServingMat>();
            _sourcePlayerMovement = _sourcePlayerMovement != null
                ? _sourcePlayerMovement
                : FindFirstObjectByType<Player_Movement>();
            _sourceCameraRig = _sourceCameraRig != null
                ? _sourceCameraRig
                : FindFirstObjectByType<CameraRig>();

            if (_roleBindings != null)
            {
                _teleopCamera = _roleBindings.TeleopCamera;
                _teleopCameraRig = _teleopCamera != null
                    ? _teleopCamera.GetComponent<TeleopFirstPersonCameraRig>()
                    : null;
            }

            return _recorder != null &&
                _roleBindings != null &&
                _roleBindings.TeleopWorkerRig != null &&
                _roleBindings.TeleopWorkerActor != null &&
                _actionApplier != null &&
                _counter != null &&
                _servingMat != null &&
                _teleopCamera != null &&
                _teleopCameraRig != null &&
                _sourcePlayerMovement != null &&
                _sourceCameraRig != null;
        }

        private bool ApplyFixedStartPose(
            ServingTray tray,
            out string error)
        {
            if (tray == null || _servingMat == null ||
                _sourcePlayerMovement == null || _sourceCameraRig == null)
            {
                error = "트레이, ServingMat, Player 또는 CameraRig 참조가 없습니다.";
                return false;
            }

            Transform player = _sourcePlayerMovement.transform;
            Vector3 matPosition = _servingMat.transform.position;
            Vector3 startPosition = new Vector3(
                matPosition.x + _startOffsetFromServingMat.x,
                player.position.y,
                matPosition.z + _startOffsetFromServingMat.y);
            // 배선대 중앙과 X축을 맞추고 중앙을 바라보게 하여 대각선 시작을 방지한다.
            Vector3 flatDirection = matPosition - startPosition;
            flatDirection.y = 0f;
            if (flatDirection.sqrMagnitude < 0.0001f)
            {
                error = "고정 시작 위치와 배선대 트레이 위치가 같습니다.";
                return false;
            }

            CharacterController controller =
                player.GetComponent<CharacterController>();
            bool controllerWasEnabled =
                controller != null && controller.enabled;
            try
            {
                if (controller != null)
                {
                    controller.enabled = false;
                }

                player.SetPositionAndRotation(
                    startPosition,
                    Quaternion.LookRotation(flatDirection.normalized, Vector3.up));
                // CameraRig은 양수=아래, Teleop 카메라는 양수=위이므로 부호를 반대로 기록한다.
                ServeModeReflection.SetField(
                    _sourceCameraRig,
                    "_pitch",
                    -_initialCameraPitchDegrees);
                Physics.SyncTransforms();
            }
            catch (Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }
            finally
            {
                if (controller != null)
                {
                    controller.enabled = controllerWasEnabled;
                }
            }

            error = string.Empty;
            return true;
        }

        private void BeginPolicyEpisode()
        {
            _monitorAimTarget = null;
            _episodeTicks = 0;
            _stageTicks = 0;
            _centeredTicks = 0;
            _retryAllowedTick = 0;
            _interactRequested = false;
            _pickupSucceeded = false;
            _failureRequested = false;
            CurrentStage = STAGE_LOOK_AT_ORDER_MONITOR;
            _policyActive = true;
        }

        private void SetStage(string stage)
        {
            CurrentStage = stage;
            _stageTicks = 0;
            _centeredTicks = 0;
            _interactRequested = false;
            Debug.Log("[AAA AutoCollector] FSM 전이: " + stage, this);
        }

        private TeleopAction CreateLookAction(Vector3 targetPoint)
        {
            if (_teleopCamera == null || _teleopCameraRig == null ||
                _roleBindings == null ||
                _roleBindings.TeleopWorkerRig == null)
            {
                return TeleopAction.Zero;
            }

            Vector3 direction = targetPoint - _teleopCamera.transform.position;
            float horizontalDistance = new Vector2(direction.x, direction.z).magnitude;
            if (horizontalDistance < 0.001f)
            {
                return TeleopAction.Zero;
            }

            float desiredYaw = Mathf.Atan2(direction.x, direction.z) *
                Mathf.Rad2Deg;
            float currentYaw =
                _roleBindings.TeleopWorkerRig.transform.eulerAngles.y;
            float yawError = Mathf.DeltaAngle(currentYaw, desiredYaw);
            float desiredPitch = Mathf.Atan2(direction.y, horizontalDistance) *
                Mathf.Rad2Deg;
            float pitchError = desiredPitch - _teleopCameraRig.PitchDegrees;

            float yawAction = Mathf.Clamp(
                yawError / Mathf.Max(0.001f, _actionApplier.MaxYawDeltaPerTick),
                -1f,
                1f);
            float pitchAction = Mathf.Clamp(
                pitchError / Mathf.Max(0.001f, _actionApplier.MaxPitchDeltaPerTick),
                -1f,
                1f);
            return new TeleopAction(0f, 0f, yawAction, pitchAction, 0f);
        }

        private void UpdateCenteredTicks(Vector3 targetPoint)
        {
            _centeredTicks = IsCentered(targetPoint)
                ? _centeredTicks + 1
                : 0;
        }

        private bool IsCentered(Vector3 targetPoint)
        {
            if (_teleopCamera == null)
            {
                return false;
            }

            Vector3 viewport = _teleopCamera.WorldToViewportPoint(targetPoint);
            return viewport.z > 0f &&
                Mathf.Abs(viewport.x - 0.5f) <= _centerHalfWidth &&
                Mathf.Abs(viewport.y - 0.5f) <= _centerHalfHeight;
        }

        private Vector3 ResolveMonitorAimPoint()
        {
            if (_monitorAimTarget == null && MonitorOrderDisplay.Instance != null)
            {
                _monitorAimTarget =
                    MonitorOrderDisplay.Instance.transform.Find("OrderNumberText");
                if (_monitorAimTarget == null)
                {
                    _monitorAimTarget = MonitorOrderDisplay.Instance.transform;
                }
            }

            if (_monitorAimTarget == null)
            {
                return _servingMat != null
                    ? _servingMat.transform.position + Vector3.up * 1.5f
                    : Vector3.zero;
            }

            Renderer renderer = _monitorAimTarget.GetComponent<Renderer>();
            return renderer != null
                ? renderer.bounds.center
                : _monitorAimTarget.position;
        }

        private Vector3 ResolveTrayAimPoint()
        {
            if (_preparedTray == null)
            {
                return _servingMat != null
                    ? _servingMat.transform.position
                    : Vector3.zero;
            }

            Collider[] colliders = _preparedTray.GetComponentsInChildren<Collider>();
            bool hasBounds = false;
            Bounds combined = default;
            foreach (Collider trayCollider in colliders)
            {
                if (trayCollider == null || !trayCollider.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    combined = trayCollider.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(trayCollider.bounds);
                }
            }

            return hasBounds
                ? combined.center
                : _preparedTray.transform.position;
        }

        private void CleanupPreparedTray()
        {
            if (_preparedTray == null || _counter == null)
            {
                return;
            }

            AIActor actor = _roleBindings != null
                ? _roleBindings.TeleopWorkerActor
                : null;
            if (actor != null && actor.HeldItem != null)
            {
                actor.TakeHeldItem();
            }

            if (!_counter.RecycleServedTrayToStack(_preparedTray))
            {
                Debug.LogWarning(
                    "[AAA AutoCollector] 완료 트레이를 스택으로 되돌리지 못했습니다.",
                    this);
            }
            _preparedTray = null;
        }

        private string OrganizeCompletedEpisode(
            string sourcePath,
            bool accepted)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) ||
                !Directory.Exists(sourcePath))
            {
                return string.IsNullOrWhiteSpace(sourcePath)
                    ? "not_saved"
                    : sourcePath;
            }

            try
            {
                var episodeDirectory = new DirectoryInfo(sourcePath);
                DirectoryInfo sessionDirectory = episodeDirectory.Parent;
                DirectoryInfo taskDirectory = sessionDirectory?.Parent;
                DirectoryInfo datasetRoot = taskDirectory?.Parent;
                if (sessionDirectory == null || datasetRoot == null)
                {
                    return sourcePath;
                }

                string category = accepted ? "Accepted" : "Rejected";
                string device = SanitizePathSegment(Environment.MachineName);
                string destinationSession = Path.Combine(
                    datasetRoot.FullName,
                    category,
                    device,
                    sessionDirectory.Name);
                Directory.CreateDirectory(destinationSession);
                string destination = Path.Combine(
                    destinationSession,
                    episodeDirectory.Name);
                if (Directory.Exists(destination))
                {
                    destination += "_" + DateTime.UtcNow.ToString(
                        "yyyyMMdd_HHmmss_fff",
                        CultureInfo.InvariantCulture);
                }

                Directory.Move(sourcePath, destination);
                return destination;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[AAA AutoCollector] 성공/실패 폴더 분리 실패: " +
                    exception.GetBaseException().Message,
                    this);
                return sourcePath;
            }
        }

        private void AppendCollectionResult(
            int ordinal,
            int orderNumber,
            bool accepted,
            string episodePath)
        {
            try
            {
                DirectoryInfo episodeDirectory =
                    !string.IsNullOrWhiteSpace(episodePath)
                        ? new DirectoryInfo(episodePath)
                        : null;
                DirectoryInfo datasetRoot = episodeDirectory;
                while (datasetRoot != null &&
                    datasetRoot.Name != "AAA_CoreStageDataset")
                {
                    datasetRoot = datasetRoot.Parent;
                }

                if (datasetRoot == null)
                {
                    return;
                }

                string reportPath = Path.Combine(
                    datasetRoot.FullName,
                    "AAA_collection_results.csv");
                bool writeHeader = !File.Exists(reportPath);
                using (var writer = new StreamWriter(reportPath, true))
                {
                    if (writeHeader)
                    {
                        writer.WriteLine(
                            "utc,device,ordinal,order_number,result,episode_path");
                    }
                    writer.WriteLine(string.Join(
                        ",",
                        DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                        SanitizeCsv(Environment.MachineName),
                        ordinal.ToString(CultureInfo.InvariantCulture),
                        orderNumber.ToString(CultureInfo.InvariantCulture),
                        accepted ? "accepted" : "rejected",
                        SanitizeCsv(episodePath)));
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[AAA AutoCollector] 결과 CSV 기록 실패: " +
                    exception.GetBaseException().Message,
                    this);
            }
        }

        private static string SanitizePathSegment(string value)
        {
            string result = string.IsNullOrWhiteSpace(value)
                ? "unknown_device"
                : value.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                result = result.Replace(invalid, '_');
            }
            return result;
        }

        private static string SanitizeCsv(string value)
        {
            string text = value ?? string.Empty;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }
}
