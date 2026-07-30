using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using AI.Teleop.Core;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>완료된 한 에피소드의 리플레이 재현 오차와 상호작용 발화 비교 결과.</summary>
    [Serializable]
    public struct TeleopReplayResult
    {
        public bool passed;
        public string episodeDirectory;
        public string failureReason;
        public float positionErrorMeters;
        public float positionToleranceMeters;
        public float yawErrorDegrees;
        public float yawToleranceDegrees;
        public float pitchErrorDegrees;
        public float pitchToleranceDegrees;
        public int expectedInteractCount;
        public int actualInteractCount;
        public string expectedInteractTicks;
        public string actualInteractTicks;
        public int appliedActionMismatchCount;
        public int gameplayOutcomeMismatchCount;
        public bool terminalInteractionMatches;
        public bool terminalActorStateMatches;
    }

    /// <summary>
    /// 완료된 manifest/steps.jsonl을 검증한 뒤 기록된 행동을 동일한 10Hz 시계와 적용기로 재생한다.
    /// 사람 입력과 Recorder는 외부 제어 lease 및 공용 입력·카메라 소유권으로 상호 배제한다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class TeleopReplayPlayer : MonoBehaviour, ITeleopActionSource
    {
        private const int MAX_TICKS_APPLIED_PER_RENDER_FRAME = 1;
        private const float ACTION_COMPARE_EPSILON = 1e-5f;

        [Header("에피소드")]
        [Tooltip("절대 경로 또는 Application.persistentDataPath 기준 상대 경로")]
        [SerializeField] private string _episodeDirectory = string.Empty;

        [Header("동일 GameObject의 텔레옵 계층")]
        [SerializeField] private TeleopEpisodeRecorder _recorder;
        [SerializeField] private ServeModeTeleopConfig _config;
        [SerializeField] private ServeModeRoleBindings _roleBindings;
        [SerializeField] private TeleopHumanInputSource _humanInputSource;
        [SerializeField] private TeleopBufferedActionSource _bufferedActionSource;
        [SerializeField] private TeleopActionApplier _actionApplier;
        [SerializeField] private TeleopInteractionExecutor _interactionExecutor;
        [SerializeField] private TeleopInputOwnership _inputOwnership;
        [SerializeField] private TeleopCameraOwnership _cameraOwnership;

        [Header("승인된 재현 허용 오차")]
        [Min(0f)]
        [SerializeField] private float _positionToleranceMeters = 0.25f;
        [Min(0f)]
        [SerializeField] private float _yawToleranceDegrees = 2f;
        [Min(0f)]
        [SerializeField] private float _pitchToleranceDegrees = 1f;

        private readonly List<TeleopStepRecord> _steps = new List<TeleopStepRecord>();
        private readonly List<TeleopStepRecord> _actionSteps = new List<TeleopStepRecord>();
        private readonly List<long> _expectedInteractTicks = new List<long>();
        private readonly List<long> _actualInteractTicks = new List<long>();
        private readonly List<MonoBehaviour> _inputBehaviours = new List<MonoBehaviour>();
        private readonly List<TeleopPrivateKeyBinding> _privateKeyBindings =
            new List<TeleopPrivateKeyBinding>();

        private TeleopEpisodeManifest _manifest;
        private TeleopStepRecord _terminalStep;
        private TeleopStepRecord _lastProvidedStep;
        private TeleopFixedRateClock _clock;
        private AI_Movement _teleopMovement;
        private AIActor _teleopActor;
        private TeleopFirstPersonCameraRig _teleopCameraRig;
        private CharacterController _characterController;
        private int _nextActionIndex;
        private int _appliedActionMismatchCount;
        private int _gameplayOutcomeMismatchCount;
        private TeleopInteractionResult _lastActualInteraction;
        private double _terminalComparisonDueAt;
        private bool _waitingForTerminalComparison;
        private bool _hasRecorderLease;
        private bool _hasPreReplayPose;
        private Vector3 _preReplayPosition;
        private Quaternion _preReplayRotation;
        private float _preReplayPitch;
        private Vector2 _preReplayMoveInput;
        private float _preReplayVerticalVelocity;
        private string _sourceError = string.Empty;

        /// <summary>현재 검증된 행동 시퀀스를 TeleopWorkerRig에 적용 중인지 여부.</summary>
        public bool IsReplaying { get; private set; }

        /// <summary>마지막으로 완료 또는 중단된 리플레이 결과.</summary>
        public TeleopReplayResult LastResult { get; private set; }

        /// <summary>리플레이 정상 완료 또는 오류 중단 후 한 번 발행한다.</summary>
        public event Action<TeleopReplayResult> ReplayCompleted;

        private void Awake()
        {
            CacheLocalComponents();
        }

        private void Update()
        {
            if (!IsReplaying)
            {
                return;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            try
            {
                if (_waitingForTerminalComparison)
                {
                    if (now >= _terminalComparisonDueAt)
                    {
                        CompleteReplay();
                    }
                    return;
                }

                TeleopClockAdvance advance = _clock.Advance(now);
                if (advance.DroppedTickCount > 0L)
                {
                    FailReplay(
                        "리플레이 렌더 지연으로 제어 틱이 누락되었습니다: " +
                        advance.DroppedTickCount.ToString(CultureInfo.InvariantCulture));
                    return;
                }

                for (int offset = 0; offset < advance.EmittedTickCount; offset++)
                {
                    long tickIndex = advance.GetTickIndex(offset);
                    double tickTimestamp = advance.GetTickTimestampSeconds(offset);
                    if (TryGetAction(tickIndex, tickTimestamp, out TeleopAction action))
                    {
                        ApplyRecordedAction(tickIndex, tickTimestamp, action);
                    }

                    if (!string.IsNullOrEmpty(_sourceError))
                    {
                        FailReplay(_sourceError);
                        return;
                    }

                    if (_nextActionIndex >= _actionSteps.Count)
                    {
                        BeginTerminalComparisonWait(now);
                        return;
                    }
                }
            }
            catch (Exception exception)
            {
                FailReplay("리플레이 제어 예외: " + exception.Message);
            }
        }

        /// <summary>
        /// 완료 에피소드의 manifest.json과 steps.jsonl을 읽고 Core 데이터 계약으로 검증한다.
        /// 이 단계에서는 게임 상태나 소유권을 변경하지 않는다.
        /// </summary>
        public bool TryLoadEpisode(string episodeDirectory, out string error)
        {
            if (IsReplaying)
            {
                error = "리플레이 중에는 다른 에피소드를 로드할 수 없습니다.";
                return false;
            }

            string resolvedDirectory;
            try
            {
                resolvedDirectory = ResolveEpisodeDirectory(episodeDirectory);
            }
            catch (Exception exception)
            {
                error = "에피소드 경로 해석 실패: " + exception.Message;
                return false;
            }

            string manifestPath = Path.Combine(resolvedDirectory, "manifest.json");
            string stepsPath = Path.Combine(resolvedDirectory, "steps.jsonl");
            if (!Directory.Exists(resolvedDirectory) ||
                !File.Exists(manifestPath) ||
                !File.Exists(stepsPath))
            {
                error = "완료 에피소드의 manifest.json 또는 steps.jsonl이 없습니다.";
                return false;
            }

            try
            {
                string manifestJson = File.ReadAllText(manifestPath);
                if (ContainsNonFiniteLiteral(manifestJson))
                {
                    error = "manifest.json에 NaN 또는 Infinity가 있습니다.";
                    return false;
                }

                TeleopEpisodeManifest loadedManifest =
                    JsonUtility.FromJson<TeleopEpisodeManifest>(manifestJson);
                if (loadedManifest == null)
                {
                    error = "manifest.json을 역직렬화하지 못했습니다.";
                    return false;
                }

                if (loadedManifest.integrity == null ||
                    !loadedManifest.integrity.isValid)
                {
                    error = "manifest가 완료 시점의 무결성 통과 상태가 아닙니다.";
                    return false;
                }

                // 실패 에피소드는 종료 사건을 재현하려면 전체 월드 스냅샷이 필요하다.
                // 현재 리플레이 검증은 BC에 채택된 성공 에피소드만 fail-closed로 허용한다.
                if (!loadedManifest.success ||
                    !loadedManifest.validForBc ||
                    loadedManifest.terminationReason !=
                    TeleopDatasetSchema.TERMINATION_SUCCESS)
                {
                    error =
                        "리플레이 검증은 success=true, valid_for_bc=true인 " +
                        "정상 완료 에피소드만 지원합니다.";
                    return false;
                }

                if (!ValidateCompletedFileEntries(
                        resolvedDirectory,
                        loadedManifest.files,
                        out error))
                {
                    return false;
                }

                var loadedSteps = new List<TeleopStepRecord>();
                int lineNumber = 0;
                foreach (string line in File.ReadLines(stepsPath))
                {
                    lineNumber++;
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        error = $"steps.jsonl {lineNumber}행이 비어 있습니다.";
                        return false;
                    }

                    if (ContainsNonFiniteLiteral(line))
                    {
                        error = $"steps.jsonl {lineNumber}행에 NaN 또는 Infinity가 있습니다.";
                        return false;
                    }

                    TeleopStepRecord step = JsonUtility.FromJson<TeleopStepRecord>(line);
                    if (step == null)
                    {
                        error = $"steps.jsonl {lineNumber}행을 역직렬화하지 못했습니다.";
                        return false;
                    }
                    loadedSteps.Add(step);
                }

                TeleopIntegrityResult integrity =
                    TeleopDatasetValidator.ValidateEpisode(loadedManifest, loadedSteps);
                if (!integrity.isValid)
                {
                    error = "데이터 계약 검사 실패: " + string.Join(" | ", integrity.errors);
                    return false;
                }

                if (loadedSteps.Count < 2 ||
                    loadedSteps[loadedSteps.Count - 1].hasAction ||
                    !loadedSteps[loadedSteps.Count - 1].isTerminalObservation)
                {
                    error = "리플레이에는 하나 이상의 행동과 마지막 terminal observation이 필요합니다.";
                    return false;
                }

                _episodeDirectory = resolvedDirectory;
                _manifest = loadedManifest;
                _steps.Clear();
                _steps.AddRange(loadedSteps);
                BuildReplayIndex();
                error = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                error = "에피소드 로드 실패: " + exception.Message;
                return false;
            }
        }

        /// <summary>에피소드를 로드·검증하고 TeleopWorkerRig 전용 리플레이를 시작한다.</summary>
        public bool TryBeginReplay(string episodeDirectory, out string error)
        {
            if (!TryLoadEpisode(episodeDirectory, out error))
            {
                return false;
            }

            return TryBeginLoadedReplay(out error);
        }

        /// <summary>마지막으로 검증해 둔 에피소드의 리플레이를 시작한다.</summary>
        public bool TryBeginLoadedReplay(out string error)
        {
            if (IsReplaying)
            {
                error = "이미 리플레이 중입니다.";
                return false;
            }

            if (_manifest == null || _actionSteps.Count == 0 || _terminalStep == null)
            {
                error = "먼저 완료 에피소드를 로드해야 합니다.";
                return false;
            }

            CacheLocalComponents();
            if (!TryInitializeRuntime(out error) ||
                !ValidateReplayControlContract(out error) ||
                !ValidateReplayInitialActorState(out error))
            {
                return false;
            }

            if (!_recorder.TryAcquireExternalControl(this, out error))
            {
                return false;
            }
            _hasRecorderLease = true;

            try
            {
                // idle 상태만 획득하므로 기존 사람 입력 세션을 파괴하지 않고 버퍼 잔여값만 비운다.
                _bufferedActionSource.End();

                if (!_inputOwnership.TryAcquire(out error))
                {
                    RestoreRuntimeOwnership();
                    return false;
                }

                if (!_cameraOwnership.TryAcquire(out error))
                {
                    RestoreRuntimeOwnership();
                    return false;
                }

                SnapshotPreReplayPose();
                RestoreStartPose();
                if (!_actionApplier.TryBeginControl(out error))
                {
                    RestoreRuntimeOwnership();
                    return false;
                }

                ResetReplayCounters();
                double now = Time.realtimeSinceStartupAsDouble;
                _clock = new TeleopFixedRateClock(
                    _manifest.controlHz,
                    MAX_TICKS_APPLIED_PER_RENDER_FRAME);
                _clock.Reset(now, _actionSteps[0].tickIndex);
                IsReplaying = true;

                Debug.Log(
                    $"[TeleopReplayPlayer] 리플레이 시작: {_episodeDirectory}, " +
                    $"actions={_actionSteps.Count}, firstTick={_actionSteps[0].tickIndex}",
                    this);
                error = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                error = "리플레이 시작 실패: " + exception.Message;
                RestoreRuntimeOwnership();
                return false;
            }
        }

        /// <summary>실행 중인 리플레이를 실패 결과로 중단하고 모든 소유권을 복원한다.</summary>
        public void RequestStop()
        {
            if (IsReplaying)
            {
                FailReplay("운영자가 리플레이를 중단했습니다.");
            }
        }

        /// <summary>
        /// 고정 시계가 요청한 논리 틱과 저장된 tickIndex가 일치할 때 행동 하나를 제공한다.
        /// 기록에 존재하지 않는 누락 틱에서는 false를 반환하여 직전 이동 ZOH를 유지한다.
        /// </summary>
        public bool TryGetAction(
            long tickIndex,
            double tickTimestampSeconds,
            out TeleopAction action)
        {
            action = TeleopAction.Zero;
            if (!IsReplaying || _nextActionIndex >= _actionSteps.Count)
            {
                return false;
            }

            TeleopStepRecord expectedStep = _actionSteps[_nextActionIndex];
            if (tickIndex < expectedStep.tickIndex)
            {
                return false;
            }

            if (tickIndex > expectedStep.tickIndex)
            {
                _sourceError =
                    $"저장 행동 틱을 건너뛰었습니다: expected={expectedStep.tickIndex}, actual={tickIndex}";
                return false;
            }

            _lastProvidedStep = expectedStep;
            _nextActionIndex++;
            action = expectedStep.action;
            return true;
        }

        private bool TryInitializeRuntime(out string error)
        {
            if (_recorder == null || _config == null || _roleBindings == null ||
                _humanInputSource == null || _bufferedActionSource == null ||
                _actionApplier == null || _interactionExecutor == null ||
                _inputOwnership == null || _cameraOwnership == null)
            {
                error = "Replay에 필요한 Config/Recorder/RoleBindings/입력·카메라 컴포넌트가 없습니다.";
                return false;
            }

            if (!_config.Validate(out error))
            {
                return false;
            }

            if (_recorder.IsRecording || _recorder.IsFinalizing ||
                _recorder.IsExternalControlActive)
            {
                error = "Recorder가 녹화·flush 또는 다른 외부 제어를 수행 중입니다.";
                return false;
            }

            if (_inputOwnership.IsOwned || _cameraOwnership.IsOwned ||
                _actionApplier.IsControlActive)
            {
                error = "입력·카메라·행동 적용 소유권이 이미 사용 중입니다.";
                return false;
            }

            if (_humanInputSource.IsSampling)
            {
                error = "사람 입력 샘플러가 활성 상태라 리플레이가 이를 선점할 수 없습니다.";
                return false;
            }

            _roleBindings.ApplyConsumerReferences();
            if (!_roleBindings.Validate(out error))
            {
                return false;
            }

            _teleopMovement = _roleBindings.TeleopWorkerRig;
            _teleopActor = _roleBindings.TeleopWorkerActor;
            UnityEngine.Camera teleopCamera = _roleBindings.TeleopCamera;
            _teleopCameraRig =
                teleopCamera != null
                    ? teleopCamera.GetComponent<TeleopFirstPersonCameraRig>()
                    : null;
            if (_teleopMovement == null || _teleopActor == null ||
                teleopCamera == null || _teleopCameraRig == null)
            {
                error = "TeleopWorkerRig, AIActor 또는 전용 카메라 바인딩이 누락되었습니다.";
                return false;
            }

            if (!_teleopMovement.enabled ||
                HasCompetingController(_roleBindings.CookRig) ||
                HasCompetingController(_teleopMovement))
            {
                error = "TeleopWorkerRig가 비활성 상태이거나 경쟁 AI 컨트롤러가 활성화되어 있습니다.";
                return false;
            }

            _characterController = _teleopMovement.GetComponent<CharacterController>();
            if (_characterController == null || !_characterController.enabled)
            {
                error = "TeleopWorkerRig의 활성 CharacterController가 필요합니다.";
                return false;
            }

            InteractionSystem interactionSystem = InteractionSystem.Instance;
            if (interactionSystem == null)
            {
                interactionSystem = FindFirstObjectByType<InteractionSystem>();
            }
            if (interactionSystem == null)
            {
                error = "InteractionSystem 인스턴스가 없습니다.";
                return false;
            }

            _teleopCameraRig.Initialize(
                _roleBindings.TeleopFirstPersonAnchor,
                _teleopCameraRig.PitchDegrees);
            _interactionExecutor.Initialize(
                _teleopMovement,
                _teleopActor,
                interactionSystem);
            _actionApplier.Initialize(
                _teleopMovement,
                _teleopCameraRig,
                _interactionExecutor);
            _bufferedActionSource.Initialize(_humanInputSource, _actionApplier);

            if (!ConfigureInputOwnership(out error) ||
                !ConfigureCameraOwnership(teleopCamera, out error))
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

        private bool ConfigureCameraOwnership(
            UnityEngine.Camera teleopCamera,
            out string error)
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

            AICameraRig legacyRig = teleopCamera.GetComponent<AICameraRig>();
            _cameraOwnership.Initialize(
                mainCamera,
                teleopCamera,
                _teleopCameraRig,
                legacyRig);
            error = string.Empty;
            return true;
        }

        private bool ValidateReplayControlContract(out string error)
        {
            if (_manifest.actionRegistryVersion != _config.ActionRegistryVersion ||
                _manifest.actorBindingVersion != _config.ActorBindingVersion ||
                _manifest.instructionTemplateVersion !=
                _config.InstructionTemplateVersion ||
                _manifest.cookRigStableId != "cook_rig" ||
                _manifest.teleopWorkerRigStableId != "teleop_worker_rig" ||
                _manifest.cameraStableId != "teleop_first_person_camera")
            {
                error = "manifest의 action/actor/instruction 또는 안정 역할 ID가 현재 설정과 다릅니다.";
                return false;
            }

            string currentProjectVersion =
                Application.productName + ":" + Application.version;
            if (_manifest.projectVersion != currentProjectVersion ||
                _manifest.buildVersion != Application.unityVersion)
            {
                error =
                    "manifest를 생성한 프로젝트/Unity 버전이 현재 실행 환경과 다릅니다.";
                return false;
            }

            if (!Approximately(_manifest.controlHz, _actionApplier.ControlHz) ||
                !Approximately(
                    _manifest.nominalControlDtSeconds,
                    _actionApplier.NominalControlDt))
            {
                error = "manifest와 TeleopActionApplier의 10Hz 제어 규약이 다릅니다.";
                return false;
            }

            if (!Approximately(
                    _manifest.maxYawDeltaDegreesPerTick,
                    _actionApplier.MaxYawDeltaPerTick) ||
                !Approximately(
                    _manifest.maxPitchDeltaDegreesPerTick,
                    _actionApplier.MaxPitchDeltaPerTick) ||
                !Approximately(
                    _manifest.minimumCameraPitchDegrees,
                    _actionApplier.MinPitch) ||
                !Approximately(
                    _manifest.maximumCameraPitchDegrees,
                    _actionApplier.MaxPitch))
            {
                error = "manifest와 행동 적용기의 yaw/pitch 스케일 또는 clamp 범위가 다릅니다.";
                return false;
            }

            if (_manifest.yawPositiveDirection != "right_clockwise" ||
                _manifest.pitchPositiveDirection != "up")
            {
                error = "manifest의 yaw/pitch 부호 규약이 현재 적용기와 다릅니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private bool ValidateReplayInitialActorState(out string error)
        {
            TeleopStepRecord initialStep = _steps.Count > 0 ? _steps[0] : null;
            if (initialStep == null)
            {
                error = "리플레이 첫 관측 스텝이 없습니다.";
                return false;
            }

            bool expectedHandOccupied =
                initialStep.observation != null &&
                initialStep.observation.handOccupied >= 0.5f;
            bool actualHandOccupied =
                _teleopActor != null && _teleopActor.HeldItem != null;
            if (expectedHandOccupied != actualHandOccupied)
            {
                error =
                    "현재 TeleopWorkerRig 손 상태가 기록 첫 관측과 다릅니다. " +
                    "동일한 초기 ServeMode 상태를 다시 로드한 뒤 재생해야 합니다.";
                return false;
            }

            if (expectedHandOccupied &&
                !string.IsNullOrWhiteSpace(initialStep.debugHeldItemType) &&
                !string.Equals(
                    initialStep.debugHeldItemType,
                    _teleopActor.HeldItem.name,
                    StringComparison.Ordinal))
            {
                error =
                    "현재 보유 아이템이 기록 첫 관측과 다릅니다. expected=" +
                    initialStep.debugHeldItemType +
                    ", actual=" + _teleopActor.HeldItem.name;
                return false;
            }

            string actualTrayState = DescribeCurrentHeldTrayState();
            if (!string.IsNullOrWhiteSpace(initialStep.debugTrayState) &&
                !string.Equals(
                    initialStep.debugTrayState,
                    actualTrayState,
                    StringComparison.Ordinal))
            {
                error =
                    "현재 보유 트레이 상태가 기록 첫 관측과 다릅니다. expected=" +
                    initialStep.debugTrayState +
                    ", actual=" + actualTrayState;
                return false;
            }

            error = string.Empty;
            return true;
        }

        private void SnapshotPreReplayPose()
        {
            _preReplayPosition = _teleopMovement.transform.position;
            _preReplayRotation = _teleopMovement.transform.rotation;
            _preReplayPitch = _teleopCameraRig.PitchDegrees;
            _preReplayMoveInput =
                ServeModeReflection.GetField<Vector2>(_teleopMovement, "_moveInput");
            _preReplayVerticalVelocity =
                ServeModeReflection.GetField<float>(
                    _teleopMovement,
                    "_verticalVelocity");
            _hasPreReplayPose = true;
        }

        private void RestoreStartPose()
        {
            _teleopMovement.SetMoveInput(Vector2.zero);

            // CharacterController를 잠깐 끄면 충돌 보정 없이 manifest 시작 자세를 정확히 복원할 수 있다.
            bool controllerWasEnabled = _characterController.enabled;
            try
            {
                _characterController.enabled = false;
                _teleopMovement.transform.SetPositionAndRotation(
                    new Vector3(
                        _manifest.startWorldPositionX,
                        _manifest.startWorldPositionY,
                        _manifest.startWorldPositionZ),
                    Quaternion.Euler(0f, _manifest.startWorldYaw, 0f));

                // AI_Movement의 중력 적분 잔여값이 첫 프레임 위치를 오염시키지 않게 한다.
                ServeModeReflection.SetField(
                    _teleopMovement,
                    "_verticalVelocity",
                    0f);
                _teleopCameraRig.SetPitchDegrees(
                    ToSemanticPitch(_manifest.startCameraPitch));
                _teleopCameraRig.SnapToAnchor();
            }
            finally
            {
                _characterController.enabled = controllerWasEnabled;
            }
        }

        /// <summary>
        /// 데이터셋의 `camera_pitch`(**양수 = 아래**, vla_spec §1.2.2)를 카메라 리그의 의미론적 pitch
        /// (**양수 = 위**, <see cref="TeleopFirstPersonCameraRig.PitchDegrees"/>)로 변환한다.
        /// </summary>
        /// <remarks>
        /// 두 규약의 부호가 반대다. 레코더는 `CameraRig.PitchDegrees`(양수=아래)를 기록하는데
        /// 리플레이가 구동하는 리그는 양수=위이므로, 시작 자세 복원과 종단 비교 양쪽에서 변환이 필요하다.
        /// 변환이 없던 동안 리플레이는 **재현이 완벽해도 pitch 오차를 2·|pitch|로 계산**했다 —
        /// 2026-07-30 실측에서 녹화분 367편 전량이 허용 오차 1°를 통과할 수 없었고(중앙값 47.8°),
        /// 재생 1편의 보고값 38.406°가 이 부호 오류만으로 소수점까지 재현됐다.
        /// </remarks>
        private static float ToSemanticPitch(float datasetCameraPitch)
        {
            return -datasetCameraPitch;
        }

        private void ResetReplayCounters()
        {
            _nextActionIndex = 0;
            _lastProvidedStep = null;
            _sourceError = string.Empty;
            _appliedActionMismatchCount = 0;
            _gameplayOutcomeMismatchCount = 0;
            _lastActualInteraction = default;
            _actualInteractTicks.Clear();
            _waitingForTerminalComparison = false;
            _terminalComparisonDueAt = double.PositiveInfinity;
            LastResult = default;
        }

        private void ApplyRecordedAction(
            long tickIndex,
            double tickTimestamp,
            TeleopAction requestedAction)
        {
            TeleopInteractionResult interaction =
                _actionApplier.Apply(
                    requestedAction,
                    tickTimestamp,
                    out TeleopAction appliedAction);
            _lastActualInteraction = interaction;
            if (!ActionsEqual(_lastProvidedStep.appliedAction, appliedAction))
            {
                _appliedActionMismatchCount++;
            }

            if (interaction.fired)
            {
                _actualInteractTicks.Add(tickIndex);
            }

            TeleopInteractionSample expectedInteraction = _lastProvidedStep.interaction;
            if (!InteractionsEqual(expectedInteraction, interaction))
            {
                _gameplayOutcomeMismatchCount++;
            }
        }

        private void BeginTerminalComparisonWait(double now)
        {
            // Recorder는 성공 판정 직후 같은 Update에서 EndControl을 호출한다.
            // 리플레이도 마지막 성공 행동 뒤 이동 ZOH를 즉시 0으로 만들어 렌더 FPS에 따른 추가 이동을 막는다.
            _actionApplier.EndControl();

            TeleopStepRecord lastAction = _actionSteps[_actionSteps.Count - 1];
            double recordedTerminalDelay = Math.Max(
                0d,
                _terminalStep.monotonicTimestampSeconds -
                lastAction.monotonicTimestampSeconds);
            _terminalComparisonDueAt = now + recordedTerminalDelay;
            _waitingForTerminalComparison = true;

            if (recordedTerminalDelay <= 0d)
            {
                CompleteReplay();
            }
        }

        private void CompleteReplay()
        {
            // Recorder와 동일하게 terminal 자세를 읽기 전에 이동 ZOH를 0으로 전환한다.
            _actionApplier.EndControl();

            Vector3 expectedPosition = new Vector3(
                _terminalStep.debugWorldPositionX,
                _terminalStep.debugWorldPositionY,
                _terminalStep.debugWorldPositionZ);
            Vector3 actualPosition = _teleopMovement.transform.position;
            float positionError = Vector3.Distance(expectedPosition, actualPosition);
            float yawError = Mathf.Abs(Mathf.DeltaAngle(
                _terminalStep.debugWorldYaw,
                _teleopMovement.transform.eulerAngles.y));
            float pitchError = Mathf.Abs(
                ToSemanticPitch(_terminalStep.observation.cameraPitch) -
                _teleopCameraRig.PitchDegrees);
            bool interactMatches = TickListsEqual(
                _expectedInteractTicks,
                _actualInteractTicks);
            bool terminalInteractionMatches = InteractionsEqual(
                _terminalStep.interaction,
                _lastActualInteraction);
            bool terminalActorStateMatches =
                TerminalActorStateMatches(_terminalStep);
            bool passed =
                positionError <= _positionToleranceMeters &&
                yawError <= _yawToleranceDegrees &&
                pitchError <= _pitchToleranceDegrees &&
                interactMatches &&
                _appliedActionMismatchCount == 0 &&
                _gameplayOutcomeMismatchCount == 0 &&
                terminalInteractionMatches &&
                terminalActorStateMatches;

            TeleopReplayResult result = new TeleopReplayResult
            {
                passed = passed,
                episodeDirectory = _episodeDirectory,
                failureReason = passed
                    ? string.Empty
                    : "terminal pose 또는 interact 발화 패턴이 허용 오차를 벗어났습니다.",
                positionErrorMeters = positionError,
                positionToleranceMeters = _positionToleranceMeters,
                yawErrorDegrees = yawError,
                yawToleranceDegrees = _yawToleranceDegrees,
                pitchErrorDegrees = pitchError,
                pitchToleranceDegrees = _pitchToleranceDegrees,
                expectedInteractCount = _expectedInteractTicks.Count,
                actualInteractCount = _actualInteractTicks.Count,
                expectedInteractTicks = JoinTicks(_expectedInteractTicks),
                actualInteractTicks = JoinTicks(_actualInteractTicks),
                appliedActionMismatchCount = _appliedActionMismatchCount,
                gameplayOutcomeMismatchCount = _gameplayOutcomeMismatchCount,
                terminalInteractionMatches = terminalInteractionMatches,
                terminalActorStateMatches = terminalActorStateMatches,
            };

            FinishReplay(result);
        }

        private void FailReplay(string reason)
        {
            TeleopReplayResult result = new TeleopReplayResult
            {
                passed = false,
                episodeDirectory = _episodeDirectory,
                failureReason = reason ?? "알 수 없는 리플레이 오류",
                positionToleranceMeters = _positionToleranceMeters,
                yawToleranceDegrees = _yawToleranceDegrees,
                pitchToleranceDegrees = _pitchToleranceDegrees,
                expectedInteractCount = _expectedInteractTicks.Count,
                actualInteractCount = _actualInteractTicks.Count,
                expectedInteractTicks = JoinTicks(_expectedInteractTicks),
                actualInteractTicks = JoinTicks(_actualInteractTicks),
                appliedActionMismatchCount = _appliedActionMismatchCount,
                gameplayOutcomeMismatchCount = _gameplayOutcomeMismatchCount,
                terminalInteractionMatches = false,
                terminalActorStateMatches = false,
            };
            FinishReplay(result);
        }

        private void FinishReplay(TeleopReplayResult result)
        {
            IsReplaying = false;
            _waitingForTerminalComparison = false;
            bool cleanupSucceeded = RestoreRuntimeOwnership();
            if (!cleanupSucceeded)
            {
                result.passed = false;
                result.failureReason = string.IsNullOrWhiteSpace(result.failureReason)
                    ? "리플레이 종료 후 소유권 또는 이전 자세 복원에 실패했습니다."
                    : result.failureReason +
                      " | 소유권 또는 이전 자세 복원에 실패했습니다.";
            }
            LastResult = result;

            string summary =
                $"episode={result.episodeDirectory}, " +
                $"position={result.positionErrorMeters:F3}/{result.positionToleranceMeters:F3}m, " +
                $"yaw={result.yawErrorDegrees:F3}/{result.yawToleranceDegrees:F3}deg, " +
                $"pitch={result.pitchErrorDegrees:F3}/{result.pitchToleranceDegrees:F3}deg, " +
                $"interactExpected=[{result.expectedInteractTicks}], " +
                $"interactActual=[{result.actualInteractTicks}], " +
                $"actionMismatch={result.appliedActionMismatchCount}, " +
                $"gameplayMismatch={result.gameplayOutcomeMismatchCount}, " +
                $"terminalInteractionMatch={result.terminalInteractionMatches}, " +
                $"terminalActorStateMatch={result.terminalActorStateMatches}";

            if (result.passed)
            {
                Debug.Log("[TeleopReplayPlayer] PASS — " + summary, this);
            }
            else
            {
                Debug.LogError(
                    "[TeleopReplayPlayer] FAIL — " +
                    result.failureReason + " — " + summary,
                    this);
            }

            try
            {
                ReplayCompleted?.Invoke(result);
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[TeleopReplayPlayer] ReplayCompleted 구독자 오류: " +
                    exception.Message,
                    this);
            }
        }

        private bool RestoreRuntimeOwnership()
        {
            bool succeeded = TryCleanup(
                () => _actionApplier?.EndControl(),
                "행동 적용기 종료");
            succeeded &= TryCleanup(
                RestorePreReplayPose,
                "리플레이 이전 자세 복원");
            succeeded &= TryCleanup(
                () => _cameraOwnership?.Restore(),
                "카메라 소유권 복원");
            succeeded &= TryCleanup(
                () => _inputOwnership?.Restore(),
                "입력 소유권 복원");

            if (_hasRecorderLease)
            {
                try
                {
                    _recorder?.ReleaseExternalControl(this);
                }
                catch (Exception exception)
                {
                    succeeded = false;
                    Debug.LogError(
                        "[TeleopReplayPlayer] Recorder lease 해제 오류: " +
                        exception.Message,
                        this);
                }
                finally
                {
                    _hasRecorderLease = false;
                }
            }
            return succeeded;
        }

        private void RestorePreReplayPose()
        {
            if (!_hasPreReplayPose ||
                _teleopMovement == null ||
                _teleopCameraRig == null)
            {
                _hasPreReplayPose = false;
                return;
            }

            bool controllerWasEnabled =
                _characterController != null && _characterController.enabled;
            try
            {
                _teleopMovement.SetMoveInput(Vector2.zero);
                if (_characterController != null)
                {
                    _characterController.enabled = false;
                }

                _teleopMovement.transform.SetPositionAndRotation(
                    _preReplayPosition,
                    _preReplayRotation);
                ServeModeReflection.SetField(
                    _teleopMovement,
                    "_verticalVelocity",
                    _preReplayVerticalVelocity);
                _teleopMovement.SetMoveInput(_preReplayMoveInput);
                _teleopCameraRig.SetPitchDegrees(_preReplayPitch);
                _teleopCameraRig.SnapToAnchor();
            }
            finally
            {
                if (_characterController != null)
                {
                    _characterController.enabled = controllerWasEnabled;
                }
                _hasPreReplayPose = false;
            }
        }

        private bool TryCleanup(Action cleanup, string label)
        {
            try
            {
                cleanup();
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    $"[TeleopReplayPlayer] {label} 오류: {exception.Message}",
                    this);
                return false;
            }
        }

        private void BuildReplayIndex()
        {
            _actionSteps.Clear();
            _expectedInteractTicks.Clear();
            for (int index = 0; index < _steps.Count; index++)
            {
                TeleopStepRecord step = _steps[index];
                if (step.hasAction)
                {
                    _actionSteps.Add(step);
                    if (step.action.interact >= 0.5f)
                    {
                        _expectedInteractTicks.Add(step.tickIndex);
                    }
                }
            }
            _terminalStep = _steps[_steps.Count - 1];
        }

        private void CacheLocalComponents()
        {
            _recorder = _recorder != null
                ? _recorder
                : GetComponent<TeleopEpisodeRecorder>();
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
        }

        private void OnDisable()
        {
            if (IsReplaying || _hasRecorderLease)
            {
                FailReplay("TeleopReplayPlayer가 비활성화되어 리플레이를 중단했습니다.");
            }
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

        private static string ResolveEpisodeDirectory(string episodeDirectory)
        {
            if (string.IsNullOrWhiteSpace(episodeDirectory))
            {
                throw new ArgumentException("에피소드 디렉터리가 비어 있습니다.", nameof(episodeDirectory));
            }

            string path = Path.IsPathRooted(episodeDirectory)
                ? episodeDirectory
                : Path.Combine(Application.persistentDataPath, episodeDirectory);
            return Path.GetFullPath(path);
        }

        private static bool ValidateCompletedFileEntries(
            string episodeDirectory,
            IReadOnlyList<TeleopFileEntry> entries,
            out string error)
        {
            if (entries == null || entries.Count == 0)
            {
                error = "manifest.files가 비어 있어 완료 데이터 해시를 검증할 수 없습니다.";
                return false;
            }

            string root = Path.GetFullPath(episodeDirectory);
            string rootPrefix =
                root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            var observedPaths = new HashSet<string>(StringComparer.Ordinal);

            for (int index = 0; index < entries.Count; index++)
            {
                TeleopFileEntry entry = entries[index];
                if (entry == null ||
                    string.IsNullOrWhiteSpace(entry.relativePath) ||
                    string.IsNullOrWhiteSpace(entry.sha256))
                {
                    error = $"manifest.files[{index}]의 경로 또는 SHA-256이 비어 있습니다.";
                    return false;
                }

                string fullPath = Path.GetFullPath(
                    Path.Combine(
                        root,
                        entry.relativePath.Replace(
                            '/',
                            Path.DirectorySeparatorChar)));
                if (!fullPath.StartsWith(
                        rootPrefix,
                        StringComparison.OrdinalIgnoreCase) ||
                    !observedPaths.Add(fullPath))
                {
                    error =
                        $"manifest.files[{index}] 경로가 에피소드 밖이거나 중복입니다.";
                    return false;
                }

                if (!File.Exists(fullPath))
                {
                    error = $"manifest.files 파일이 없습니다: {entry.relativePath}";
                    return false;
                }

                var fileInfo = new FileInfo(fullPath);
                if (fileInfo.Length != entry.byteLength)
                {
                    error = $"파일 크기가 manifest와 다릅니다: {entry.relativePath}";
                    return false;
                }

                string actualHash;
                using (FileStream stream = File.OpenRead(fullPath))
                using (SHA256 sha256 = SHA256.Create())
                {
                    actualHash = BitConverter.ToString(
                            sha256.ComputeHash(stream))
                        .Replace("-", string.Empty)
                        .ToLowerInvariant();
                }

                if (!string.Equals(
                        actualHash,
                        entry.sha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    error = $"SHA-256이 manifest와 다릅니다: {entry.relativePath}";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        private static bool ContainsNonFiniteLiteral(string json)
        {
            return json.IndexOf("NaN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   json.IndexOf("Infinity", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ActionsEqual(TeleopAction expected, TeleopAction actual)
        {
            return Approximately(expected.forward, actual.forward) &&
                   Approximately(expected.strafe, actual.strafe) &&
                   Approximately(expected.yaw, actual.yaw) &&
                   Approximately(expected.pitch, actual.pitch) &&
                   Approximately(expected.interact, actual.interact);
        }

        private bool TerminalActorStateMatches(TeleopStepRecord terminalStep)
        {
            if (terminalStep == null || terminalStep.observation == null)
            {
                return false;
            }

            bool expectedHandOccupied =
                terminalStep.observation.handOccupied >= 0.5f;
            bool actualHandOccupied =
                _teleopActor != null && _teleopActor.HeldItem != null;
            if (expectedHandOccupied != actualHandOccupied)
            {
                return false;
            }

            if (expectedHandOccupied &&
                !string.IsNullOrWhiteSpace(terminalStep.debugHeldItemType) &&
                !string.Equals(
                    terminalStep.debugHeldItemType,
                    _teleopActor.HeldItem.name,
                    StringComparison.Ordinal))
            {
                return false;
            }

            return string.IsNullOrWhiteSpace(terminalStep.debugTrayState) ||
                   string.Equals(
                       terminalStep.debugTrayState,
                       DescribeCurrentHeldTrayState(),
                       StringComparison.Ordinal);
        }

        private string DescribeCurrentHeldTrayState()
        {
            PickupableItem heldItem =
                _teleopActor != null ? _teleopActor.HeldItem : null;
            ServingTray tray =
                heldItem != null ? heldItem.GetComponent<ServingTray>() : null;
            if (tray == null)
            {
                return "not_holding_tray";
            }

            try
            {
                PickupableItem[] items =
                    ServeModeReflection.GetField<PickupableItem[]>(
                        tray,
                        "_loadedItems");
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

        private static bool InteractionsEqual(
            TeleopInteractionSample expected,
            TeleopInteractionResult actual)
        {
            if (expected == null)
            {
                return !actual.requested &&
                       !actual.fired &&
                       !actual.success &&
                       actual.kind == TeleopInteractionKind.None &&
                       string.IsNullOrEmpty(actual.failReason) &&
                       string.IsNullOrEmpty(actual.targetType) &&
                       string.IsNullOrEmpty(actual.targetId) &&
                       string.IsNullOrEmpty(actual.serveResult) &&
                       string.IsNullOrEmpty(actual.pickupResult) &&
                       string.IsNullOrEmpty(actual.returnResult) &&
                       !actual.requestsTermination;
            }

            string actualGameplayResult = actual.success
                ? "success"
                : Normalize(actual.failReason);
            return expected.requested == actual.requested &&
                   expected.fired == actual.fired &&
                   expected.succeeded == actual.success &&
                   Normalize(expected.interactionType) ==
                   ToWireInteractionKind(actual.kind) &&
                   Normalize(expected.failureReason) == Normalize(actual.failReason) &&
                   Normalize(expected.targetType) == Normalize(actual.targetType) &&
                   Normalize(expected.targetId) == Normalize(actual.targetId) &&
                   Normalize(expected.gameplayResult) == actualGameplayResult &&
                   Normalize(expected.serveResult) == Normalize(actual.serveResult) &&
                   Normalize(expected.pickupResult) == Normalize(actual.pickupResult) &&
                   Normalize(expected.returnResult) == Normalize(actual.returnResult) &&
                   expected.requestsTermination == actual.requestsTermination;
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

        private static string Normalize(string value)
        {
            return value ?? string.Empty;
        }

        private static bool Approximately(float left, float right)
        {
            return !float.IsNaN(left) && !float.IsInfinity(left) &&
                   !float.IsNaN(right) && !float.IsInfinity(right) &&
                   Mathf.Abs(left - right) <= ACTION_COMPARE_EPSILON;
        }

        private static bool TickListsEqual(
            IReadOnlyList<long> expected,
            IReadOnlyList<long> actual)
        {
            if (expected.Count != actual.Count)
            {
                return false;
            }

            for (int index = 0; index < expected.Count; index++)
            {
                if (expected[index] != actual[index])
                {
                    return false;
                }
            }
            return true;
        }

        private static string JoinTicks(IReadOnlyList<long> ticks)
        {
            if (ticks.Count == 0)
            {
                return string.Empty;
            }

            string[] values = new string[ticks.Count];
            for (int index = 0; index < ticks.Count; index++)
            {
                values[index] = ticks[index].ToString(CultureInfo.InvariantCulture);
            }
            return string.Join(",", values);
        }
    }
}
