using System;
using System.Collections.Generic;
using AI.Teleop.Core;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>사람 시연에서 모델 학습용 RGB를 가져올 카메라 시점이다.</summary>
    public enum TeleopObservationCameraMode
    {
        ThirdPerson = 0,
        FirstPerson = 1,
    }

    /// <summary>
    /// 런타임 손님 이름을 안정적인 외형 카탈로그 ID로 변환하는 직렬화 항목이다.
    /// Unity InstanceID나 생성 순서를 사용하지 않고 원본 프리팹 이름 규약만 사용한다.
    /// </summary>
    [Serializable]
    public sealed class ServeModeCustomerAppearanceEntry
    {
        [SerializeField] private string _sourcePrefabName = string.Empty;
        [SerializeField] private string _appearanceId = string.Empty;

        /// <summary>CustomerSpawner에 등록된 원본 프리팹 이름이다.</summary>
        public string SourcePrefabName => _sourcePrefabName;

        /// <summary>홀드아웃 메타데이터에 기록할 안정적인 외형 ID다.</summary>
        public string AppearanceId => _appearanceId;

        /// <summary>런타임 구성 또는 테스트에서 카탈로그 항목을 명시적으로 설정한다.</summary>
        public void Configure(string sourcePrefabName, string appearanceId)
        {
            _sourcePrefabName = sourcePrefabName?.Trim() ?? string.Empty;
            _appearanceId = appearanceId?.Trim() ?? string.Empty;
        }
    }

    /// <summary>
    /// 녹화방법 1의 제어 주기, 캡처 큐, 작업별 타임아웃 및 데이터 계약 버전을 보관한다.
    /// 설정값만 소유하며 게임플레이 판정이나 에피소드 상태 전이는 수행하지 않는다.
    /// </summary>
    [CreateAssetMenu(
        fileName = "ServeModeTeleopConfig",
        menuName = "AI/Teleop/ServeMode Teleop Config")]
    public sealed class ServeModeTeleopConfig : ScriptableObject
    {
        private const int REQUIRED_CONTROL_HZ = 10;

        [Header("제어 및 RGB")]
        [SerializeField] private int _controlHz = REQUIRED_CONTROL_HZ;
        [SerializeField] private int _captureWidth = 512;
        [SerializeField] private int _captureHeight = 288;
        [SerializeField] private TeleopObservationCameraMode _observationCameraMode =
            TeleopObservationCameraMode.ThirdPerson;

        [Header("1인칭 VLM-VLA 녹화")]
        [SerializeField] private bool _enableFirstPersonPipelineLabels;
        [SerializeField] private bool _preserveWorkerPoseBetweenEpisodes;
        [SerializeField] private bool _automateServeOnlyLoop;
        [SerializeField] private bool _automateCollectOnlyLoop;

        [Header("비동기 저장 큐")]
        [SerializeField] private int _maxPendingCaptures = 4;
        [SerializeField] private int _writerQueueCapacity = 32;
        [SerializeField] private float _writerFlushTimeoutSeconds = 15f;

        [Header("작업별 타임아웃")]
        [SerializeField] private float _serveTimeoutSeconds = 60f;
        [SerializeField] private float _collectTimeoutSeconds = 90f;

        [Header("데이터 계약")]
        [SerializeField] private string _datasetRootOverride = string.Empty;
        [SerializeField] private string _actorBindingVersion = "serve_mode_explicit_v1";
        [SerializeField] private string _instructionTemplateVersion = "serve_mode_en_v1";
        [SerializeField] private string _actionRegistryVersion = TeleopDatasetSchema.ACTION_REGISTRY_VERSION;
        [SerializeField] private string _holdoutPolicyVersion = "serve_mode_holdout_v1";

        [Header("손님 외형 카탈로그")]
        [SerializeField] private ServeModeCustomerAppearanceEntry[] _appearanceCatalog =
            Array.Empty<ServeModeCustomerAppearanceEntry>();

        [Header("명시적 홀드아웃 규칙")]
        [SerializeField] private TeleopHoldoutRule[] _holdoutRules = Array.Empty<TeleopHoldoutRule>();

        /// <summary>사람·추론·리플레이가 공유하는 고정 제어 주파수다.</summary>
        public int ControlHz => _controlHz;

        /// <summary>저장 RGB의 가로 픽셀 수다.</summary>
        public int CaptureWidth => _captureWidth;

        /// <summary>저장 RGB의 세로 픽셀 수다.</summary>
        public int CaptureHeight => _captureHeight;

        /// <summary>학습 프레임을 캡처할 단일 관측 시점이다.</summary>
        public TeleopObservationCameraMode ObservationCameraMode => _observationCameraMode;

        /// <summary>중앙 번호표를 녹화용 oracle로 자동 라벨링할지 나타낸다.</summary>
        public bool EnableFirstPersonPipelineLabels => _enableFirstPersonPipelineLabels;

        /// <summary>첫 편 이후 F4가 직전 직원 위치와 시선을 시작 자세로 유지할지 나타낸다.</summary>
        public bool PreserveWorkerPoseBetweenEpisodes =>
            _preserveWorkerPoseBetweenEpisodes;

        /// <summary>성공 편 뒤 트레이 회수와 다음 손님 생성을 녹화 씬에서 자동화할지 나타낸다.</summary>
        public bool AutomateServeOnlyLoop => _automateServeOnlyLoop;

        /// <summary>빈 트레이 준비와 수거 작업 선택을 녹화 씬에서 자동화할지 나타낸다.</summary>
        public bool AutomateCollectOnlyLoop => _automateCollectOnlyLoop;

        /// <summary>manifest에 기록할 관측 카메라의 안정 ID다.</summary>
        public string CameraStableId => _observationCameraMode == TeleopObservationCameraMode.FirstPerson
            ? TeleopDatasetSchema.CAMERA_FIRST_PERSON_STABLE_ID
            : TeleopDatasetSchema.CAMERA_THIRD_PERSON_STABLE_ID;

        /// <summary>GPU readback 대기열의 최대 캡처 수다.</summary>
        public int MaxPendingCaptures => _maxPendingCaptures;

        /// <summary>백그라운드 writer 작업 대기열의 최대 항목 수다.</summary>
        public int WriterQueueCapacity => _writerQueueCapacity;

        /// <summary>에피소드 종료 시 writer flush를 기다릴 최대 unscaled 초다.</summary>
        public float WriterFlushTimeoutSeconds => _writerFlushTimeoutSeconds;

        /// <summary>서빙 작업의 unscaled 타임아웃(초)이다.</summary>
        public float ServeTimeoutSeconds => _serveTimeoutSeconds;

        /// <summary>빈 트레이 수거·반납 작업의 unscaled 타임아웃(초)이다.</summary>
        public float CollectTimeoutSeconds => _collectTimeoutSeconds;

        /// <summary>
        /// 비어 있지 않으면 기본 데이터셋 루트를 대체한다.
        /// 상대 경로는 Application.persistentDataPath 아래에서 해석한다.
        /// </summary>
        public string DatasetRootOverride => _datasetRootOverride;

        /// <summary>manifest에 기록할 역할 바인딩 계약 버전이다.</summary>
        public string ActorBindingVersion => _actorBindingVersion;

        /// <summary>영어 정규형 instruction 템플릿 버전이다.</summary>
        public string InstructionTemplateVersion => _instructionTemplateVersion;

        /// <summary>5채널 X-VLA 행동 레지스트리 버전이다.</summary>
        public string ActionRegistryVersion => _actionRegistryVersion;

        /// <summary>명시적 train/validation/test 예약 정책 버전이다.</summary>
        public string HoldoutPolicyVersion => _holdoutPolicyVersion;

        /// <summary>직렬화 가능한 배열형 손님 외형 카탈로그다.</summary>
        public ServeModeCustomerAppearanceEntry[] AppearanceCatalog => _appearanceCatalog;

        /// <summary>Dictionary를 사용하지 않는 배열형 홀드아웃 예약 규칙이다.</summary>
        public TeleopHoldoutRule[] HoldoutRules => _holdoutRules;

        /// <summary>작업 종류에 대응하는 직렬화 타임아웃을 반환한다.</summary>
        public float GetTimeoutSeconds(TeleopTaskType taskType)
        {
            switch (taskType)
            {
                case TeleopTaskType.Serve:
                    return _serveTimeoutSeconds;
                case TeleopTaskType.CollectAndReturnTray:
                    return _collectTimeoutSeconds;
                default:
                    throw new ArgumentOutOfRangeException(nameof(taskType), taskType, "지원하지 않는 작업 종류입니다.");
            }
        }

        /// <summary>
        /// CustomerSpawner가 부여한 <c>Customer_프리팹이름</c> 규약을 카탈로그 ID로 변환한다.
        /// 찾지 못하면 false를 반환하며 임의의 생성 순서 ID로 폴백하지 않는다.
        /// </summary>
        public bool TryResolveAppearanceId(string runtimeCustomerName, out string appearanceId)
        {
            appearanceId = string.Empty;
            if (string.IsNullOrWhiteSpace(runtimeCustomerName))
            {
                return false;
            }

            const string runtimePrefix = "Customer_";
            string prefabName = runtimeCustomerName.StartsWith(runtimePrefix, StringComparison.Ordinal)
                ? runtimeCustomerName.Substring(runtimePrefix.Length)
                : runtimeCustomerName;

            for (int index = 0; index < _appearanceCatalog.Length; index++)
            {
                ServeModeCustomerAppearanceEntry entry = _appearanceCatalog[index];
                if (entry != null &&
                    string.Equals(entry.SourcePrefabName, prefabName, StringComparison.Ordinal))
                {
                    appearanceId = entry.AppearanceId;
                    return !string.IsNullOrWhiteSpace(appearanceId);
                }
            }

            return false;
        }

        /// <summary>
        /// Core의 배열 DTO를 사용해 홀드아웃 정책 객체를 만든다.
        /// 호출자는 반환 객체의 <c>Resolve</c>로 조합 누수 없는 split을 결정한다.
        /// </summary>
        public TeleopHoldoutPolicy CreateHoldoutPolicy()
        {
            return new TeleopHoldoutPolicy
            {
                policyVersion = _holdoutPolicyVersion,
                rules = _holdoutRules ?? Array.Empty<TeleopHoldoutRule>(),
            };
        }

        /// <summary>녹화 시작 전에 필수 범위와 데이터 계약 버전을 검증한다.</summary>
        public bool Validate(out string error)
        {
            if (_controlHz != REQUIRED_CONTROL_HZ ||
                _controlHz != TeleopDatasetSchema.CONTROL_HZ)
            {
                error = "control_hz는 사람·추론·리플레이 공통 10Hz여야 합니다.";
                return false;
            }

            if (_captureWidth <= 0 || _captureHeight <= 0)
            {
                error = "RGB 캡처 해상도는 양수여야 합니다.";
                return false;
            }

            if (_enableFirstPersonPipelineLabels &&
                _observationCameraMode != TeleopObservationCameraMode.FirstPerson)
            {
                error = "1인칭 파이프라인 자동 라벨은 1인칭 관측 카메라에서만 사용할 수 있습니다.";
                return false;
            }

            if (_automateServeOnlyLoop && _automateCollectOnlyLoop)
            {
                error = "서빙 전용 반복과 트레이 수거 전용 반복은 동시에 활성화할 수 없습니다.";
                return false;
            }

            if (_automateCollectOnlyLoop && _enableFirstPersonPipelineLabels)
            {
                error = "서빙 단계 전용 자동 라벨은 트레이 수거 전용 반복에서 사용할 수 없습니다.";
                return false;
            }

            if (_maxPendingCaptures <= 0 || _writerQueueCapacity <= 0 ||
                _writerFlushTimeoutSeconds <= 0f)
            {
                error = "캡처 큐, writer 큐 및 flush 타임아웃은 모두 양수여야 합니다.";
                return false;
            }

            if (_serveTimeoutSeconds <= 0f || _collectTimeoutSeconds <= 0f)
            {
                error = "작업별 타임아웃은 0초보다 커야 합니다.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(_actorBindingVersion) ||
                string.IsNullOrWhiteSpace(_instructionTemplateVersion) ||
                string.IsNullOrWhiteSpace(_actionRegistryVersion) ||
                string.IsNullOrWhiteSpace(_holdoutPolicyVersion))
            {
                error = "역할·instruction·action registry·holdout 버전은 비어 있을 수 없습니다.";
                return false;
            }

            if (_actionRegistryVersion != TeleopDatasetSchema.ACTION_REGISTRY_VERSION)
            {
                error = "action registry 버전이 Core의 5채널 schema와 일치하지 않습니다.";
                return false;
            }

            if (_appearanceCatalog == null || _holdoutRules == null)
            {
                error = "외형 카탈로그와 홀드아웃 규칙 배열은 null일 수 없습니다.";
                return false;
            }

            var appearanceIds = new HashSet<string>(StringComparer.Ordinal);
            var prefabNames = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < _appearanceCatalog.Length; index++)
            {
                ServeModeCustomerAppearanceEntry entry = _appearanceCatalog[index];
                if (entry == null ||
                    string.IsNullOrWhiteSpace(entry.SourcePrefabName) ||
                    string.IsNullOrWhiteSpace(entry.AppearanceId))
                {
                    error = $"손님 외형 카탈로그 {index}의 프리팹 이름 또는 appearance ID가 비어 있습니다.";
                    return false;
                }

                if (!prefabNames.Add(entry.SourcePrefabName) ||
                    !appearanceIds.Add(entry.AppearanceId))
                {
                    error = $"손님 외형 카탈로그 {index}에 중복 프리팹 이름 또는 appearance ID가 있습니다.";
                    return false;
                }
            }

            try
            {
                CreateHoldoutPolicy().ValidateOrThrow();
            }
            catch (Exception exception)
            {
                error = $"홀드아웃 정책이 유효하지 않습니다: {exception.Message}";
                return false;
            }

            error = string.Empty;
            return true;
        }
    }
}
