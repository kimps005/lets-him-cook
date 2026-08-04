using System;
using System.Collections.Generic;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 녹화방법 1이 지원하는 작업 종류다.
    /// </summary>
    public enum TeleopTaskType
    {
        Unknown = 0,
        Serve = 1,
        CollectAndReturnTray = 2,
    }

    /// <summary>
    /// 에피소드가 끝난 원인을 나타낸다.
    /// </summary>
    public enum TeleopTerminationReason
    {
        None = 0,
        Success = 1,
        ManualAbort = 2,
        Timeout = 3,
        WrongServe = 4,
        InvalidTarget = 5,
        TargetSwitch = 6,
        InteractionFailed = 7,
        RoleBindingInvalid = 8,
        CameraBindingInvalid = 9,
        InputOwnershipInvalid = 10,
        LegacyRecorderConflict = 11,
        RecorderError = 12,
        UnexpectedGameplayFailure = 13,
    }

    /// <summary>
    /// 홀드아웃 조합에 배정할 데이터 분할이다.
    /// </summary>
    public enum TeleopSplitAssignment
    {
        Unassigned = 0,
        Train = 1,
        Validation = 2,
        Test = 3,
    }

    /// <summary>
    /// Unity 수집기부터 변환·학습·추론·리플레이까지 공유하는 데이터 계약이다.
    /// </summary>
    public static class TeleopDatasetSchema
    {
        public const int SCHEMA_VERSION = 3;
        public const int STATE_DIM = 5;
        public const int ACTION_DIM = TeleopAction.ACTION_DIM;
        public const int CONTROL_HZ = 10;
        public const float NOMINAL_CONTROL_DT_SECONDS = 0.1f;

        public const string ACTION_REGISTRY_VERSION = "unity_serve_teleop_v2";
        public const string CAMERA_FIRST_PERSON_STABLE_ID = "teleop_first_person_camera";
        public const string CAMERA_THIRD_PERSON_STABLE_ID = "teleop_third_person_camera";
        public const string ROTATION_APPLICATION_MODE = "angle_delta_per_tick";
        public const string TERMINAL_ALIGNMENT_POLICY = "terminal_observation_without_action";
        public const string INSTRUCTION_LANGUAGE = "en";

        // 수거·반납 지시문. vla_spec §3의 동결된 화이트리스트 문형과 **글자 단위로 같아야 한다** —
        // 변환기가 이 문자열을 LeRobot task로 그대로 쓰므로, 화이트리스트와 어긋나면
        // Qwen이 생성한 문형이 정책에게 "처음 보는 지시문"이 된다(§3.1).
        // 레코더와 TaskTracker 두 곳에서 쓰이므로 상수로 묶어 재발을 막는다.
        public const string INSTRUCTION_COLLECT_AND_RETURN_TRAY = "collect and return the tray";
        public const string NOT_APPLICABLE = "not_applicable";
        public const string IMAGE_FORMAT_RGB24 = "rgb24";
        public const string IMAGE_ROW_ORIGIN_BOTTOM_LEFT = "bottom_left";
        public const string COLOR_SPACE_SRGB = "sRGB";
        public const string INPUT_DEVICE_KEYBOARD_MOUSE = "keyboard_mouse";
        public const float STEP_REWARD = 0f;
        public const float SUCCESS_REWARD = 1f;
        public const float FAILURE_REWARD = -1f;

        public const string TASK_SERVE = "serve";
        public const string TASK_COLLECT_AND_RETURN_TRAY = "collect_and_return_tray";

        public const string VLM_RESULT_CONFIRMED = "TARGET_CONFIRMED";
        public const string VLM_RESULT_NOT_CONFIRMED = "TARGET_NOT_CONFIRMED";
        public const string VLM_RESULT_UNCLEAR = "TARGET_UNCLEAR";

        public const string SPLIT_TRAIN = "train";
        public const string SPLIT_VALIDATION = "validation";
        public const string SPLIT_TEST = "test";
        public const string SPLIT_UNASSIGNED = "unassigned";

        public const string TERMINATION_NONE = "none";
        public const string TERMINATION_SUCCESS = "success";
        public const string TERMINATION_MANUAL_ABORT = "manual_abort";
        public const string TERMINATION_TIMEOUT = "timeout";
        public const string TERMINATION_WRONG_SERVE = "wrong_serve";
        public const string TERMINATION_INVALID_TARGET = "invalid_target";
        public const string TERMINATION_TARGET_SWITCH = "target_switch";
        public const string TERMINATION_INTERACTION_FAILED = "interaction_failed";
        public const string TERMINATION_ROLE_BINDING_INVALID = "role_binding_invalid";
        public const string TERMINATION_CAMERA_BINDING_INVALID = "camera_binding_invalid";
        public const string TERMINATION_INPUT_OWNERSHIP_INVALID = "input_ownership_invalid";
        public const string TERMINATION_LEGACY_RECORDER_CONFLICT = "legacy_recorder_conflict";
        public const string TERMINATION_RECORDER_ERROR = "recorder_error";
        public const string TERMINATION_UNEXPECTED_GAMEPLAY_FAILURE = "unexpected_gameplay_failure";

        /// <summary>
        /// 상태 벡터의 고정 채널 순서를 새 배열로 반환한다.
        /// </summary>
        public static string[] CreateStateOrder()
        {
            return new[]
            {
                "local_forward_velocity",
                "local_strafe_velocity",
                "yaw_angular_velocity",
                "hand_occupied",
                "camera_pitch",
            };
        }

        /// <summary>
        /// 상태 벡터 채널별 단위를 새 배열로 반환한다.
        /// </summary>
        public static string[] CreateStateUnits()
        {
            return new[]
            {
                "m/s",
                "m/s",
                "deg/s",
                "binary",
                "deg",
            };
        }

        /// <summary>
        /// 행동 벡터의 고정 채널 순서를 새 배열로 반환한다.
        /// </summary>
        public static string[] CreateActionOrder()
        {
            return new[]
            {
                "forward_action",
                "strafe_action",
                "yaw_action",
                "pitch_action",
                "interact_action",
            };
        }

        /// <summary>
        /// 작업 enum을 JSON 데이터 계약의 문자열로 변환한다.
        /// </summary>
        public static string ToWireValue(TeleopTaskType taskType)
        {
            switch (taskType)
            {
                case TeleopTaskType.Serve:
                    return TASK_SERVE;
                case TeleopTaskType.CollectAndReturnTray:
                    return TASK_COLLECT_AND_RETURN_TRAY;
                default:
                    throw new ArgumentOutOfRangeException(nameof(taskType), taskType, "지원하지 않는 작업 종류입니다.");
            }
        }

        /// <summary>
        /// 종료 원인 enum을 JSON 데이터 계약의 문자열로 변환한다.
        /// </summary>
        public static string ToWireValue(TeleopTerminationReason reason)
        {
            switch (reason)
            {
                case TeleopTerminationReason.None:
                    return TERMINATION_NONE;
                case TeleopTerminationReason.Success:
                    return TERMINATION_SUCCESS;
                case TeleopTerminationReason.ManualAbort:
                    return TERMINATION_MANUAL_ABORT;
                case TeleopTerminationReason.Timeout:
                    return TERMINATION_TIMEOUT;
                case TeleopTerminationReason.WrongServe:
                    return TERMINATION_WRONG_SERVE;
                case TeleopTerminationReason.InvalidTarget:
                    return TERMINATION_INVALID_TARGET;
                case TeleopTerminationReason.TargetSwitch:
                    return TERMINATION_TARGET_SWITCH;
                case TeleopTerminationReason.InteractionFailed:
                    return TERMINATION_INTERACTION_FAILED;
                case TeleopTerminationReason.RoleBindingInvalid:
                    return TERMINATION_ROLE_BINDING_INVALID;
                case TeleopTerminationReason.CameraBindingInvalid:
                    return TERMINATION_CAMERA_BINDING_INVALID;
                case TeleopTerminationReason.InputOwnershipInvalid:
                    return TERMINATION_INPUT_OWNERSHIP_INVALID;
                case TeleopTerminationReason.LegacyRecorderConflict:
                    return TERMINATION_LEGACY_RECORDER_CONFLICT;
                case TeleopTerminationReason.RecorderError:
                    return TERMINATION_RECORDER_ERROR;
                case TeleopTerminationReason.UnexpectedGameplayFailure:
                    return TERMINATION_UNEXPECTED_GAMEPLAY_FAILURE;
                default:
                    throw new ArgumentOutOfRangeException(nameof(reason), reason, "지원하지 않는 종료 원인입니다.");
            }
        }

        /// <summary>
        /// 분할 enum을 JSON 데이터 계약의 문자열로 변환한다.
        /// </summary>
        public static string ToWireValue(TeleopSplitAssignment assignment)
        {
            switch (assignment)
            {
                case TeleopSplitAssignment.Train:
                    return SPLIT_TRAIN;
                case TeleopSplitAssignment.Validation:
                    return SPLIT_VALIDATION;
                case TeleopSplitAssignment.Test:
                    return SPLIT_TEST;
                case TeleopSplitAssignment.Unassigned:
                    return SPLIT_UNASSIGNED;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(assignment),
                        assignment,
                        "지원하지 않는 데이터 분할입니다.");
            }
        }
    }

    /// <summary>
    /// 렌더 프레임에서 모으되 10Hz 경계에서만 행동으로 소비하는 원시 입력 표본이다.
    /// </summary>
    [Serializable]
    public sealed class TeleopRawInputSample
    {
        public bool wHeld;
        public bool aHeld;
        public bool sHeld;
        public bool dHeld;
        public bool interactPressed;
        public bool interactHeld;
        public bool interactReleased;
        public float accumulatedMouseDeltaX;
        public float accumulatedMouseDeltaY;
        public float mouseSensitivity;
        public bool invertY;
        public float normalizedForward;
        public float normalizedStrafe;
        public float normalizedYaw;
        public float normalizedPitch;
        public float yawDegreesBeforeClamp;
        public float pitchDegreesBeforeClamp;
        public float yawDegreesAfterClamp;
        public float pitchDegreesAfterClamp;
        public bool movementWasClamped;
        public bool yawWasClamped;
        public bool pitchWasClamped;
        public double intervalStartedAtSeconds;
        public double intervalEndedAtSeconds;
        public double lastInputEventAtSeconds;
        public int renderSampleCount;
        public string inputDevice = TeleopDatasetSchema.INPUT_DEVICE_KEYBOARD_MOUSE;

        /// <summary>
        /// 원시 입력과 정규화 전후 값이 유한수·범위·시간 순서 규약을 만족하는지 검사한다.
        /// </summary>
        public bool IsValid(out string error)
        {
            if (!TeleopAction.IsFinite(accumulatedMouseDeltaX) ||
                !TeleopAction.IsFinite(accumulatedMouseDeltaY) ||
                !TeleopAction.IsFinite(mouseSensitivity) ||
                !TeleopAction.IsFinite(normalizedForward) ||
                !TeleopAction.IsFinite(normalizedStrafe) ||
                !TeleopAction.IsFinite(normalizedYaw) ||
                !TeleopAction.IsFinite(normalizedPitch) ||
                !TeleopAction.IsFinite(yawDegreesBeforeClamp) ||
                !TeleopAction.IsFinite(pitchDegreesBeforeClamp) ||
                !TeleopAction.IsFinite(yawDegreesAfterClamp) ||
                !TeleopAction.IsFinite(pitchDegreesAfterClamp) ||
                !IsFinite(intervalStartedAtSeconds) ||
                !IsFinite(intervalEndedAtSeconds) ||
                !IsFinite(lastInputEventAtSeconds))
            {
                error = "원시 입력에 NaN 또는 Infinity가 포함되어 있습니다.";
                return false;
            }

            if (mouseSensitivity < 0f)
            {
                error = "마우스 감도는 0 이상이어야 합니다.";
                return false;
            }

            if (!IsSignedNormalized(normalizedForward) ||
                !IsSignedNormalized(normalizedStrafe) ||
                !IsSignedNormalized(normalizedYaw) ||
                !IsSignedNormalized(normalizedPitch))
            {
                error = "정규화된 원시 입력 채널은 [-1, 1] 범위여야 합니다.";
                return false;
            }

            if (intervalEndedAtSeconds < intervalStartedAtSeconds)
            {
                error = "원시 입력 구간 종료 시각이 시작 시각보다 빠릅니다.";
                return false;
            }

            if (renderSampleCount < 0)
            {
                error = "renderSampleCount는 음수일 수 없습니다.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(inputDevice))
            {
                error = "inputDevice 필수 값이 없습니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private static bool IsSignedNormalized(float value)
        {
            return value >= -1f && value <= 1f;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    /// <summary>
    /// 모델에 허용된 5차원 로컬 상태 관측이다.
    /// </summary>
    [Serializable]
    public sealed class TeleopObservation
    {
        public float localForwardVelocity;
        public float localStrafeVelocity;
        public float yawAngularVelocity;
        public float handOccupied;
        public float cameraPitch;

        /// <summary>
        /// X-VLA 상태 레지스트리의 고정 순서로 새 배열을 반환한다.
        /// </summary>
        public float[] ToOrderedVector()
        {
            return new[]
            {
                localForwardVelocity,
                localStrafeVelocity,
                yawAngularVelocity,
                handOccupied,
                cameraPitch,
            };
        }

        /// <summary>
        /// 상태가 유한수와 손 점유 이진 규약을 만족하는지 검사한다.
        /// </summary>
        public bool IsValid(out string error)
        {
            if (!TeleopAction.IsFinite(localForwardVelocity) ||
                !TeleopAction.IsFinite(localStrafeVelocity) ||
                !TeleopAction.IsFinite(yawAngularVelocity) ||
                !TeleopAction.IsFinite(handOccupied) ||
                !TeleopAction.IsFinite(cameraPitch))
            {
                error = "상태 벡터에 NaN 또는 Infinity가 포함되어 있습니다.";
                return false;
            }

            if (handOccupied != 0f && handOccupied != 1f)
            {
                error = "hand_occupied 상태는 0 또는 1이어야 합니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }
    }

    /// <summary>
    /// RGB 관측과 같은 논리 시점에 기록한 카메라의 월드 좌표계 자세다.
    /// 위치 3축과 단위 사원수 회전 4축을 함께 저장한다.
    /// </summary>
    [Serializable]
    public sealed class TeleopCameraPose
    {
        public float positionX;
        public float positionY;
        public float positionZ;
        public float rotationX;
        public float rotationY;
        public float rotationZ;
        public float rotationW = 1f;

        /// <summary>
        /// 위치·회전이 유한수이고 회전 사원수가 단위 길이인지 검사한다.
        /// </summary>
        public bool IsValid(out string error)
        {
            if (!TeleopAction.IsFinite(positionX) ||
                !TeleopAction.IsFinite(positionY) ||
                !TeleopAction.IsFinite(positionZ) ||
                !TeleopAction.IsFinite(rotationX) ||
                !TeleopAction.IsFinite(rotationY) ||
                !TeleopAction.IsFinite(rotationZ) ||
                !TeleopAction.IsFinite(rotationW))
            {
                error = "카메라 자세에 NaN 또는 Infinity가 포함되어 있습니다.";
                return false;
            }

            float rotationMagnitudeSquared =
                (rotationX * rotationX) +
                (rotationY * rotationY) +
                (rotationZ * rotationZ) +
                (rotationW * rotationW);
            if (Math.Abs(rotationMagnitudeSquared - 1f) > 1e-3f)
            {
                error = "카메라 회전 사원수는 단위 길이여야 합니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }
    }

    /// <summary>
    /// 한 제어 틱에서 시도한 상호작용과 실제 게임 판정 결과다.
    /// </summary>
    [Serializable]
    public sealed class TeleopInteractionSample
    {
        public bool requested;
        public bool fired;
        public bool succeeded;
        public string interactionType = string.Empty;
        public string failureReason = string.Empty;
        public string targetType = string.Empty;
        public string targetId = string.Empty;
        public string gameplayResult = string.Empty;
        public string serveResult = string.Empty;
        public string pickupResult = string.Empty;
        public string returnResult = string.Empty;
        public bool requestsTermination;
    }

    /// <summary>
    /// 빈 트레이 목표 확정 전후를 추적하는 후보 메타데이터다. 모델 입력에는 포함하지 않는다.
    /// </summary>
    [Serializable]
    public sealed class TeleopTrayCandidateRecord
    {
        public string stableTrayId = string.Empty;
        public bool visible;
        public string screenDirection = string.Empty;
        public bool isEmpty;
        public bool canCollect;
    }

    /// <summary>
    /// manifest에 기록할 파일과 무결성 요약이다.
    /// </summary>
    [Serializable]
    public sealed class TeleopFileEntry
    {
        public string relativePath = string.Empty;
        public long byteLength;
        public string sha256 = string.Empty;
    }

    /// <summary>
    /// 한 10Hz 논리 시점의 RGB·관측·행동·원시 입력·판정 묶음이다.
    /// terminal observation은 hasAction=false로 명시한다.
    /// </summary>
    [Serializable]
    public sealed class TeleopStepRecord
    {
        public int schemaVersion = TeleopDatasetSchema.SCHEMA_VERSION;
        public string sessionId = string.Empty;
        public string episodeId = string.Empty;
        public int frameIndex;
        public long tickIndex;
        public double monotonicTimestampSeconds;
        public float gameTimeSeconds;
        public int unityFrameCount;

        public float controlHz = TeleopDatasetSchema.CONTROL_HZ;
        public float controlDtSeconds = TeleopDatasetSchema.NOMINAL_CONTROL_DT_SECONDS;
        public bool zeroOrderHold = true;
        public bool rotationZeroOrderHold;
        public string rotationApplicationMode = TeleopDatasetSchema.ROTATION_APPLICATION_MODE;
        public double tickTimestampSeconds;
        public int droppedTickCountBeforeStep;

        public string rgbRelativePath = string.Empty;
        public int rgbFrameIndex;
        public double rgbCaptureTimestampSeconds;
        public float rgbCaptureLatencyMilliseconds;
        public int imageWidth = 512;
        public int imageHeight = 288;
        public bool rgbDropped;

        public int observationFrameIndex;
        public TeleopObservation observation = new TeleopObservation();
        public TeleopCameraPose cameraPose = new TeleopCameraPose();
        public int actionFrameIndex;
        public TeleopAction action = TeleopAction.Zero;
        public TeleopAction appliedAction = TeleopAction.Zero;
        public bool hasAction = true;
        public float reward = TeleopDatasetSchema.STEP_REWARD;
        public int rawInputFrameIndex;
        public TeleopRawInputSample rawInput = new TeleopRawInputSample();
        public bool isTerminalObservation;

        public string taskType = string.Empty;
        public string normalizedInstruction = string.Empty;
        public string instructionLanguage = TeleopDatasetSchema.INSTRUCTION_LANGUAGE;
        public string taskStage = string.Empty;
        public string vlmResult = string.Empty;

        public string hint = "not_visible";
        public bool targetVisible;
        public string annotationSource = "online";

        public TeleopInteractionSample interaction = new TeleopInteractionSample();
        public bool targetLocked;
        public TeleopTrayCandidateRecord[] candidateOracle = Array.Empty<TeleopTrayCandidateRecord>();
        public string resolvedTargetTray = string.Empty;
        public bool targetSwitch;

        public string actorBindingVersion = string.Empty;
        public bool rigsAreSeparated;
        public bool cameraIsBoundToTeleopWorker;
        public bool recorderTargetsTeleopWorker;

        // 아래 필드는 디버깅 전용이며 LeRobot 변환기의 모델 입력 허용 목록에서 제외한다.
        public float debugWorldPositionX;
        public float debugWorldPositionY;
        public float debugWorldPositionZ;
        public float debugWorldYaw;
        public string debugHeldItemType = string.Empty;
        public string debugTrayState = string.Empty;
        public float debugTargetDistance;
        public int captureQueueLength;
    }

    /// <summary>
    /// 성공·오배식·상호작용 실패처럼 스텝 외의 판정 이벤트를 보존한다.
    /// </summary>
    [Serializable]
    public sealed class TeleopEventRecord
    {
        public int schemaVersion = TeleopDatasetSchema.SCHEMA_VERSION;
        public string sessionId = string.Empty;
        public string episodeId = string.Empty;
        public int frameIndex = -1;
        public double monotonicTimestampSeconds;
        public string eventType = string.Empty;
        public bool succeeded;
        public string result = string.Empty;
        public string evidence = string.Empty;
    }

    /// <summary>
    /// 데이터 파일들의 교차 검증 결과다.
    /// </summary>
    [Serializable]
    public sealed class TeleopIntegrityResult
    {
        public bool isValid;
        public string[] errors = Array.Empty<string>();
        public int observedStepCount;
        public int observedActionCount;
        public int observedDroppedFrameCount;
        public int observedDroppedTickCount;
    }

    /// <summary>
    /// 에피소드 재현과 학습 포함 여부를 결정하는 최상위 manifest DTO다.
    /// Unity 객체 참조 없이 JSON으로 직렬화 가능한 값만 보유한다.
    /// </summary>
    [Serializable]
    public sealed class TeleopEpisodeManifest
    {
        public int schemaVersion = TeleopDatasetSchema.SCHEMA_VERSION;
        public string actionRegistryVersion = TeleopDatasetSchema.ACTION_REGISTRY_VERSION;
        public string sessionId = string.Empty;
        public string episodeId = string.Empty;
        public string taskType = string.Empty;
        public string normalizedInstruction = string.Empty;
        public string instructionLanguage = TeleopDatasetSchema.INSTRUCTION_LANGUAGE;
        public string instructionTemplateVersion = string.Empty;

        public string startedAtUtcIso8601 = string.Empty;
        public string endedAtUtcIso8601 = string.Empty;
        public double startedAtMonotonicSeconds;
        public double elapsedSeconds;
        public float timeoutSeconds;
        public bool success;
        public string terminationReason = TeleopDatasetSchema.TERMINATION_NONE;
        public bool validForBc;
        public bool isComplete;

        public int imageWidth = 512;
        public int imageHeight = 288;
        public string imageFormat = TeleopDatasetSchema.IMAGE_FORMAT_RGB24;
        public string imageRowOrigin = TeleopDatasetSchema.IMAGE_ROW_ORIGIN_BOTTOM_LEFT;
        public string colorSpace = TeleopDatasetSchema.COLOR_SPACE_SRGB;
        public float cameraFieldOfViewDegrees;
        public float controlHz = TeleopDatasetSchema.CONTROL_HZ;
        public float nominalControlDtSeconds = TeleopDatasetSchema.NOMINAL_CONTROL_DT_SECONDS;
        public bool zeroOrderHold = true;
        public bool rotationZeroOrderHold;
        public string rotationApplicationMode = TeleopDatasetSchema.ROTATION_APPLICATION_MODE;
        public string terminalAlignmentPolicy = TeleopDatasetSchema.TERMINAL_ALIGNMENT_POLICY;
        public float maxYawDeltaDegreesPerTick;
        public float maxPitchDeltaDegreesPerTick;
        public string yawPositiveDirection = string.Empty;
        public string pitchPositiveDirection = string.Empty;
        public float minimumCameraPitchDegrees;
        public float maximumCameraPitchDegrees;

        public string[] actionOrder = TeleopDatasetSchema.CreateActionOrder();
        public string[] stateOrder = TeleopDatasetSchema.CreateStateOrder();
        public string[] stateUnits = TeleopDatasetSchema.CreateStateUnits();

        public int randomSeed;
        public float startWorldPositionX;
        public float startWorldPositionY;
        public float startWorldPositionZ;
        public float startWorldYaw;
        public float startCameraPitch;

        public string actorBindingVersion = string.Empty;
        public string cookRigStableId = string.Empty;
        public string teleopWorkerRigStableId = string.Empty;
        public string cameraStableId = string.Empty;

        public string holdoutCombinationId = string.Empty;
        public string holdoutPolicyVersion = string.Empty;
        public string splitAssignment = TeleopDatasetSchema.SPLIT_UNASSIGNED;
        public string orderNumber = TeleopDatasetSchema.NOT_APPLICABLE;
        public string customerAppearanceId = TeleopDatasetSchema.NOT_APPLICABLE;
        public string seatId = TeleopDatasetSchema.NOT_APPLICABLE;
        public int layoutSeed;
        public bool evaluationOnlyCombination;

        public TeleopFileEntry[] files = Array.Empty<TeleopFileEntry>();
        public int stepCount;
        public int actionCount;
        public int eventCount;
        public int droppedFrameCount;
        public int droppedTickCount;
        public TeleopIntegrityResult integrity = new TeleopIntegrityResult();
        public string projectVersion = string.Empty;
        public string buildVersion = string.Empty;
    }

    /// <summary>
    /// schema v3 manifest와 스텝 묶음의 시간 정렬·차원·필수 필드를 검증한다.
    /// </summary>
    public static class TeleopDatasetValidator
    {
        private const float FLOAT_TOLERANCE = 1e-5f;

        /// <summary>
        /// 완료된 에피소드 전체를 검사하고 저장 가능한 무결성 결과를 반환한다.
        /// </summary>
        public static TeleopIntegrityResult ValidateEpisode(
            TeleopEpisodeManifest manifest,
            IReadOnlyList<TeleopStepRecord> steps)
        {
            var errors = new List<string>();
            int observedActionCount = 0;
            int observedDroppedFrameCount = 0;
            int observedDroppedTickCount = 0;

            ValidateManifest(manifest, errors);

            if (steps == null)
            {
                errors.Add("스텝 목록이 없습니다.");
                return CreateResult(errors, 0, 0, 0, 0);
            }

            long previousTickIndex = -1L;
            double previousTimestampSeconds = double.NegativeInfinity;

            for (int index = 0; index < steps.Count; index++)
            {
                TeleopStepRecord step = steps[index];
                ValidateStep(step, manifest, index, steps.Count, errors);

                if (step == null)
                {
                    continue;
                }

                if (step.hasAction)
                {
                    observedActionCount++;
                }

                if (step.rgbDropped)
                {
                    observedDroppedFrameCount++;
                }

                observedDroppedTickCount += Math.Max(0, step.droppedTickCountBeforeStep);

                if (step.tickIndex <= previousTickIndex)
                {
                    errors.Add($"frame_index={index}: tick_index가 단조 증가하지 않습니다.");
                }
                else if (previousTickIndex >= 0L)
                {
                    long skippedTicks = step.tickIndex - previousTickIndex - 1L;
                    if (skippedTicks != step.droppedTickCountBeforeStep)
                    {
                        errors.Add(
                            $"frame_index={index}: tick 간격의 누락 수({skippedTicks})와 " +
                            $"droppedTickCountBeforeStep({step.droppedTickCountBeforeStep})가 다릅니다.");
                    }
                }

                if (step.monotonicTimestampSeconds < previousTimestampSeconds)
                {
                    errors.Add($"frame_index={index}: monotonicTimestampSeconds가 역행합니다.");
                }

                previousTickIndex = step.tickIndex;
                previousTimestampSeconds = step.monotonicTimestampSeconds;
            }

            if (manifest != null)
            {
                if (manifest.stepCount != steps.Count)
                {
                    errors.Add($"manifest stepCount({manifest.stepCount})와 실제 스텝 수({steps.Count})가 다릅니다.");
                }

                if (manifest.actionCount != observedActionCount)
                {
                    errors.Add(
                        $"manifest actionCount({manifest.actionCount})와 실제 행동 수({observedActionCount})가 다릅니다.");
                }

                if (manifest.droppedFrameCount != observedDroppedFrameCount)
                {
                    errors.Add(
                        $"manifest droppedFrameCount({manifest.droppedFrameCount})와 " +
                        $"실제 누락 프레임 수({observedDroppedFrameCount})가 다릅니다.");
                }

                if (manifest.droppedTickCount != observedDroppedTickCount)
                {
                    errors.Add(
                        $"manifest droppedTickCount({manifest.droppedTickCount})와 " +
                        $"실제 누락 틱 수({observedDroppedTickCount})가 다릅니다.");
                }
            }

            return CreateResult(
                errors,
                steps.Count,
                observedActionCount,
                observedDroppedFrameCount,
                observedDroppedTickCount);
        }

        private static void ValidateManifest(TeleopEpisodeManifest manifest, ICollection<string> errors)
        {
            if (manifest == null)
            {
                errors.Add("manifest가 없습니다.");
                return;
            }

            if (manifest.schemaVersion != TeleopDatasetSchema.SCHEMA_VERSION)
            {
                errors.Add($"지원하지 않는 schemaVersion입니다: {manifest.schemaVersion}");
            }

            if (manifest.actionRegistryVersion != TeleopDatasetSchema.ACTION_REGISTRY_VERSION)
            {
                errors.Add("X-VLA 5채널 action registry 버전이 일치하지 않습니다.");
            }

            RequireText(manifest.sessionId, "manifest.sessionId", errors);
            RequireText(manifest.episodeId, "manifest.episodeId", errors);
            RequireText(manifest.taskType, "manifest.taskType", errors);
            RequireText(manifest.normalizedInstruction, "manifest.normalizedInstruction", errors);
            RequireText(manifest.instructionTemplateVersion, "manifest.instructionTemplateVersion", errors);
            RequireText(manifest.terminationReason, "manifest.terminationReason", errors);
            RequireText(manifest.holdoutCombinationId, "manifest.holdoutCombinationId", errors);
            RequireText(manifest.holdoutPolicyVersion, "manifest.holdoutPolicyVersion", errors);
            RequireText(manifest.actorBindingVersion, "manifest.actorBindingVersion", errors);

            if (!manifest.isComplete)
            {
                errors.Add("완료 manifest의 isComplete가 false입니다.");
            }

            if (manifest.instructionLanguage != TeleopDatasetSchema.INSTRUCTION_LANGUAGE)
            {
                errors.Add("학습 지시문 언어는 en이어야 합니다.");
            }

            if (!IsSupportedTask(manifest.taskType))
            {
                errors.Add($"지원하지 않는 taskType입니다: {manifest.taskType}");
            }

            if (!IsFinite(manifest.elapsedSeconds) || manifest.elapsedSeconds < 0d)
            {
                errors.Add("manifest.elapsedSeconds는 0 이상의 유한수여야 합니다.");
            }

            if (!IsFinite(manifest.startedAtMonotonicSeconds) ||
                !TeleopAction.IsFinite(manifest.startWorldPositionX) ||
                !TeleopAction.IsFinite(manifest.startWorldPositionY) ||
                !TeleopAction.IsFinite(manifest.startWorldPositionZ) ||
                !TeleopAction.IsFinite(manifest.startWorldYaw) ||
                !TeleopAction.IsFinite(manifest.startCameraPitch) ||
                !TeleopAction.IsFinite(manifest.minimumCameraPitchDegrees) ||
                !TeleopAction.IsFinite(manifest.maximumCameraPitchDegrees))
            {
                errors.Add("manifest의 시작 자세 또는 pitch 범위에 NaN/Infinity가 있습니다.");
            }

            if (manifest.minimumCameraPitchDegrees >= manifest.maximumCameraPitchDegrees)
            {
                errors.Add("최소 camera pitch는 최대 camera pitch보다 작아야 합니다.");
            }

            if (!TeleopAction.IsFinite(manifest.timeoutSeconds) || manifest.timeoutSeconds <= 0f)
            {
                errors.Add("manifest.timeoutSeconds는 0보다 큰 유한수여야 합니다.");
            }

            if (manifest.imageWidth <= 0 || manifest.imageHeight <= 0)
            {
                errors.Add("이미지 해상도는 양수여야 합니다.");
            }

            if (manifest.imageFormat != TeleopDatasetSchema.IMAGE_FORMAT_RGB24)
            {
                errors.Add("원본 이미지 형식은 외부 의존성 없는 lossless rgb24여야 합니다.");
            }

            if (manifest.imageRowOrigin != TeleopDatasetSchema.IMAGE_ROW_ORIGIN_BOTTOM_LEFT)
            {
                errors.Add("RGB24 행 원점 규약은 bottom_left여야 합니다.");
            }

            if (manifest.colorSpace != TeleopDatasetSchema.COLOR_SPACE_SRGB)
            {
                errors.Add("원본 RGB 색 공간은 sRGB여야 합니다.");
            }

            if (!TeleopAction.IsFinite(manifest.cameraFieldOfViewDegrees) ||
                manifest.cameraFieldOfViewDegrees <= 0f ||
                manifest.cameraFieldOfViewDegrees >= 180f)
            {
                errors.Add("cameraFieldOfViewDegrees는 0도 초과 180도 미만의 유한수여야 합니다.");
            }

            if (!TeleopAction.IsFinite(manifest.maxYawDeltaDegreesPerTick) ||
                manifest.maxYawDeltaDegreesPerTick <= 0f ||
                !TeleopAction.IsFinite(manifest.maxPitchDeltaDegreesPerTick) ||
                manifest.maxPitchDeltaDegreesPerTick <= 0f)
            {
                errors.Add("틱당 최대 yaw/pitch 각도 변화량은 0보다 큰 유한수여야 합니다.");
            }

            ValidateControlContract(
                manifest.controlHz,
                manifest.nominalControlDtSeconds,
                manifest.zeroOrderHold,
                manifest.rotationZeroOrderHold,
                manifest.rotationApplicationMode,
                "manifest",
                errors);

            if (manifest.terminalAlignmentPolicy != TeleopDatasetSchema.TERMINAL_ALIGNMENT_POLICY)
            {
                errors.Add("terminal observation 정렬 정책이 schema v3와 일치하지 않습니다.");
            }

            ValidateStringArray(
                manifest.actionOrder,
                TeleopDatasetSchema.CreateActionOrder(),
                "manifest.actionOrder",
                errors);
            ValidateStringArray(
                manifest.stateOrder,
                TeleopDatasetSchema.CreateStateOrder(),
                "manifest.stateOrder",
                errors);
            ValidateStringArray(
                manifest.stateUnits,
                TeleopDatasetSchema.CreateStateUnits(),
                "manifest.stateUnits",
                errors);

            if (!IsSupportedSplit(manifest.splitAssignment))
            {
                errors.Add($"지원하지 않는 splitAssignment입니다: {manifest.splitAssignment}");
            }

            if (manifest.evaluationOnlyCombination &&
                manifest.splitAssignment == TeleopDatasetSchema.SPLIT_TRAIN)
            {
                errors.Add("평가 전용 홀드아웃 조합을 train에 배정할 수 없습니다.");
            }

            if (manifest.success != (manifest.terminationReason == TeleopDatasetSchema.TERMINATION_SUCCESS))
            {
                errors.Add("success와 terminationReason의 의미가 일치하지 않습니다.");
            }

            if (manifest.validForBc != manifest.success)
            {
                errors.Add("기본 정책에서 validForBc는 정상 성공 에피소드에만 true여야 합니다.");
            }
        }

        private static void ValidateStep(
            TeleopStepRecord step,
            TeleopEpisodeManifest manifest,
            int expectedFrameIndex,
            int stepCount,
            ICollection<string> errors)
        {
            if (step == null)
            {
                errors.Add($"frame_index={expectedFrameIndex}: 스텝이 null입니다.");
                return;
            }

            string prefix = $"frame_index={expectedFrameIndex}";

            if (step.schemaVersion != TeleopDatasetSchema.SCHEMA_VERSION)
            {
                errors.Add($"{prefix}: schemaVersion이 일치하지 않습니다.");
            }

            if (step.frameIndex != expectedFrameIndex)
            {
                errors.Add($"{prefix}: 저장된 frameIndex({step.frameIndex})가 연속적이지 않습니다.");
            }

            if (step.observationFrameIndex != step.frameIndex ||
                step.rawInputFrameIndex != step.frameIndex ||
                step.rgbFrameIndex != step.frameIndex)
            {
                errors.Add($"{prefix}: RGB·관측·원시 입력 frameIndex가 서로 다릅니다.");
            }

            if (step.hasAction)
            {
                if (step.actionFrameIndex != step.frameIndex)
                {
                    errors.Add($"{prefix}: 행동 frameIndex가 스텝과 다릅니다.");
                }
            }
            else if (step.actionFrameIndex != -1)
            {
                errors.Add($"{prefix}: 행동 없는 terminal observation의 actionFrameIndex는 -1이어야 합니다.");
            }

            bool isLastStep = expectedFrameIndex == stepCount - 1;
            if (step.isTerminalObservation != isLastStep)
            {
                errors.Add($"{prefix}: terminal observation은 에피소드의 마지막 스텝에만 있어야 합니다.");
            }

            if (step.isTerminalObservation == step.hasAction)
            {
                errors.Add($"{prefix}: terminal observation에는 행동이 없어야 하고 일반 스텝에는 행동이 있어야 합니다.");
            }

            if (manifest != null)
            {
                if (step.sessionId != manifest.sessionId || step.episodeId != manifest.episodeId)
                {
                    errors.Add($"{prefix}: sessionId 또는 episodeId가 manifest와 다릅니다.");
                }

                if (step.taskType != manifest.taskType ||
                    step.normalizedInstruction != manifest.normalizedInstruction ||
                    step.instructionLanguage != manifest.instructionLanguage)
                {
                    errors.Add($"{prefix}: 작업 문장 메타데이터가 manifest와 다릅니다.");
                }

                if (step.imageWidth != manifest.imageWidth || step.imageHeight != manifest.imageHeight)
                {
                    errors.Add($"{prefix}: 이미지 해상도가 manifest와 다릅니다.");
                }
            }

            if (!IsFinite(step.monotonicTimestampSeconds) ||
                !IsFinite(step.tickTimestampSeconds) ||
                !IsFinite(step.rgbCaptureTimestampSeconds) ||
                !TeleopAction.IsFinite(step.gameTimeSeconds) ||
                !TeleopAction.IsFinite(step.rgbCaptureLatencyMilliseconds) ||
                !TeleopAction.IsFinite(step.debugWorldPositionX) ||
                !TeleopAction.IsFinite(step.debugWorldPositionY) ||
                !TeleopAction.IsFinite(step.debugWorldPositionZ) ||
                !TeleopAction.IsFinite(step.debugWorldYaw) ||
                !TeleopAction.IsFinite(step.debugTargetDistance))
            {
                errors.Add($"{prefix}: 시각·캡처 지연 또는 디버깅 수치에 NaN/Infinity가 있습니다.");
            }

            if (step.rgbCaptureLatencyMilliseconds < 0f)
            {
                errors.Add($"{prefix}: RGB 캡처 지연은 음수일 수 없습니다.");
            }

            if (step.droppedTickCountBeforeStep < 0)
            {
                errors.Add($"{prefix}: droppedTickCountBeforeStep은 음수일 수 없습니다.");
            }

            ValidateControlContract(
                step.controlHz,
                step.controlDtSeconds,
                step.zeroOrderHold,
                step.rotationZeroOrderHold,
                step.rotationApplicationMode,
                prefix,
                errors);

            if (!step.rgbDropped && string.IsNullOrWhiteSpace(step.rgbRelativePath))
            {
                errors.Add($"{prefix}: RGB가 누락되지 않았는데 이미지 경로가 없습니다.");
            }
            else if (!step.rgbDropped &&
                     !step.rgbRelativePath.EndsWith(".rgb", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"{prefix}: 원본 프레임 경로는 .rgb 확장자를 사용해야 합니다.");
            }

            if (step.observation == null)
            {
                errors.Add($"{prefix}: 관측이 없습니다.");
            }
            else if (!step.observation.IsValid(out string observationError))
            {
                errors.Add($"{prefix}: {observationError}");
            }

            if (step.hasAction && !step.action.IsValid(out string actionError))
            {
                errors.Add($"{prefix}: {actionError}");
            }

            if (step.hasAction &&
                !step.appliedAction.IsValid(out string appliedActionError))
            {
                errors.Add($"{prefix}: 적용 행동이 유효하지 않습니다. {appliedActionError}");
            }

            if (step.cameraPose == null)
            {
                errors.Add($"{prefix}: 카메라 자세가 없습니다.");
            }
            else if (!step.cameraPose.IsValid(out string cameraPoseError))
            {
                errors.Add($"{prefix}: {cameraPoseError}");
            }

            if (!TeleopAction.IsFinite(step.reward))
            {
                errors.Add($"{prefix}: reward에 NaN 또는 Infinity가 포함되어 있습니다.");
            }
            else if (!step.isTerminalObservation &&
                     !Approximately(step.reward, TeleopDatasetSchema.STEP_REWARD))
            {
                errors.Add($"{prefix}: 일반 스텝 reward는 0이어야 합니다.");
            }
            else if (step.isTerminalObservation && manifest != null)
            {
                float expectedReward = manifest.success
                    ? TeleopDatasetSchema.SUCCESS_REWARD
                    : TeleopDatasetSchema.FAILURE_REWARD;
                if (!Approximately(step.reward, expectedReward))
                {
                    errors.Add(
                        $"{prefix}: terminal reward({step.reward})가 " +
                        $"에피소드 결과의 기대값({expectedReward})과 다릅니다.");
                }
            }

            if (step.rawInput == null)
            {
                errors.Add($"{prefix}: 원시 입력 표본이 없습니다.");
            }
            else if (!step.rawInput.IsValid(out string rawInputError))
            {
                errors.Add($"{prefix}: {rawInputError}");
            }
        }

        private static void ValidateControlContract(
            float controlHz,
            float controlDtSeconds,
            bool zeroOrderHold,
            bool rotationZeroOrderHold,
            string rotationApplicationMode,
            string prefix,
            ICollection<string> errors)
        {
            if (!Approximately(controlHz, TeleopDatasetSchema.CONTROL_HZ))
            {
                errors.Add($"{prefix}: controlHz가 10Hz가 아닙니다.");
            }

            if (!Approximately(controlDtSeconds, TeleopDatasetSchema.NOMINAL_CONTROL_DT_SECONDS))
            {
                errors.Add($"{prefix}: controlDtSeconds가 0.1초가 아닙니다.");
            }

            if (!zeroOrderHold)
            {
                errors.Add($"{prefix}: forward/strafe 이동 ZOH가 비활성화되어 있습니다.");
            }

            if (rotationZeroOrderHold)
            {
                errors.Add($"{prefix}: 방식 A에서는 yaw/pitch를 ZOH로 적분하면 안 됩니다.");
            }

            if (rotationApplicationMode != TeleopDatasetSchema.ROTATION_APPLICATION_MODE)
            {
                errors.Add($"{prefix}: yaw/pitch 적용 규약이 schema v3와 다릅니다.");
            }
        }

        private static void ValidateStringArray(
            string[] actual,
            string[] expected,
            string fieldName,
            ICollection<string> errors)
        {
            if (actual == null || actual.Length != expected.Length)
            {
                errors.Add($"{fieldName} 차원이 {expected.Length}가 아닙니다.");
                return;
            }

            for (int index = 0; index < expected.Length; index++)
            {
                if (actual[index] != expected[index])
                {
                    errors.Add(
                        $"{fieldName}[{index}]가 '{expected[index]}'이 아닙니다. 실제 값: '{actual[index]}'");
                }
            }
        }

        private static TeleopIntegrityResult CreateResult(
            List<string> errors,
            int stepCount,
            int actionCount,
            int droppedFrameCount,
            int droppedTickCount)
        {
            return new TeleopIntegrityResult
            {
                isValid = errors.Count == 0,
                errors = errors.ToArray(),
                observedStepCount = stepCount,
                observedActionCount = actionCount,
                observedDroppedFrameCount = droppedFrameCount,
                observedDroppedTickCount = droppedTickCount,
            };
        }

        private static void RequireText(string value, string fieldName, ICollection<string> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add($"{fieldName} 필수 값이 없습니다.");
            }
        }

        private static bool IsSupportedTask(string taskType)
        {
            return taskType == TeleopDatasetSchema.TASK_SERVE ||
                   taskType == TeleopDatasetSchema.TASK_COLLECT_AND_RETURN_TRAY;
        }

        private static bool IsSupportedSplit(string split)
        {
            return split == TeleopDatasetSchema.SPLIT_TRAIN ||
                   split == TeleopDatasetSchema.SPLIT_VALIDATION ||
                   split == TeleopDatasetSchema.SPLIT_TEST ||
                   split == TeleopDatasetSchema.SPLIT_UNASSIGNED;
        }

        private static bool Approximately(float left, float right)
        {
            return TeleopAction.IsFinite(left) &&
                   TeleopAction.IsFinite(right) &&
                   Math.Abs(left - right) <= FLOAT_TOLERANCE;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
