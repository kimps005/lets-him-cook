using AI.Teleop.Core;
using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Scripts.VLA
{
    /// <summary>VLM이 판정할 서빙 단계의 문맥.</summary>
    public enum VlmServePhase
    {
        Search = 0,
        Approach = 1,
    }

    /// <summary>트레이 수거 작업에서 VLM이 현재 찾아야 하는 대상.</summary>
    public enum VlmCollectionTarget
    {
        EmptyServingTray = 0,
        TrayReturnStation = 1,
    }

    /// <summary>검증이 끝난 VLM 판정. 호출자는 이 값으로만 FSM을 전이한다.</summary>
    public sealed class VlmFsmDecisionResult
    {
        public bool Success;
        public string Decision = FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
        public string ProposedStage = FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
        public bool ReadyToInteract;
        public float Confidence;
        public float[] BoundingBox = Array.Empty<float>();
        public string Reason = string.Empty;
        public string Error = string.Empty;
        public float CapturedAtRealtime;
        public float LatencyMs;

        /// <summary>
        /// 배선대 번호 판독(<see cref="QwenVlmFsmClient.TryRequestOrderNumber"/>) 전용 결과.
        /// 0이면 미판독 — 읽지 못했거나 신뢰도가 문턱 미만이다. 다른 도메인에서는 항상 0이다.
        /// </summary>
        public int ReadOrderNumber;
    }

    /// <summary>
    /// Qwen3-VL의 OpenAI 호환 API에 실제 AICamera 프레임을 보내 FSM 판정을 받는다.
    /// API 키는 씬이나 저장소에 직렬화하지 않고 프로세스 환경 변수에서만 읽는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QwenVlmFsmClient : MonoBehaviour
    {
        private enum DecisionDomain
        {
            Serve = 0,
            EmptyServingTray = 1,
            TrayReturnStation = 2,

            /// <summary>
            /// 배선대 모니터·주문 태그에서 주문 번호를 판독한다 (PRD §2.1: "N은 Qwen이 배선대
            /// 스크린을 카메라로 읽어 채운다"). CONFIRMED/UNCLEAR 판정이 아니라 숫자를 돌려주므로
            /// 정규화 규약이 다르다 — <see cref="NormalizeOrderNumber"/>가 따로 처리한다.
            /// </summary>
            OrderNumberBoard = 3,
        }

        /// <summary>
        /// 판독 결과의 위생 범위 — 이 밖의 값은 오독으로 보고 미판독(0) 처리한다.
        /// **게임의 주문 번호 범위(1~15)와 일치시켜야 한다.** 넓게 두면 명백한 오독(예: 87)이
        /// 그대로 통과해 엉뚱한 손님을 타깃으로 잡는다.
        /// </summary>
        private const int MIN_READABLE_ORDER_NUMBER = 1;
        private const int MAX_READABLE_ORDER_NUMBER = 15;

        public const string ApiKeyEnvironmentVariable = "DASHSCOPE_API_KEY";
        public const string BaseUrlEnvironmentVariable = "QWEN_VLM_BASE_URL";
        public const string ModelEnvironmentVariable = "QWEN_VLM_MODEL";
        public const string DefaultBaseUrl =
            "https://dashscope-intl.aliyuncs.com/compatible-mode/v1";
        public const string DefaultModel = "qwen3-vl-flash";

        [Header("Qwen3-VL")]
        [SerializeField] private string _defaultBaseUrl = DefaultBaseUrl;
        [SerializeField] private string _defaultModel = DefaultModel;
        [SerializeField, Min(2)] private int _timeoutSeconds = 20;
        [SerializeField, Min(0.25f)] private float _requestIntervalSeconds = 0.75f;
        [SerializeField, Range(0f, 1f)] private float _minimumConfidence = 0.65f;

        [Header("관측")]
        [SerializeField] private UnityEngine.Camera _observationCamera;
        // 512×288 → 1024×576 (2026-08-07): VLM 판독률이 최대 병목이었다 — 시도 47회 중 확정 12회(26%)로,
        // 74%가 "배지를 못 읽어서" 증발했다. 배지가 프레임 안에 들어와도(pitch 0으로 해결) 512×288에서는
        // 숫자가 몇 픽셀이라 판독이 안 된다.
        //
        // **VLA 입력에는 영향이 없다** — VlaInferenceClient가 자체 캡처(512×288)를 쓰고 서버가 256×256으로
        // 다시 줄이므로, 학습 분포를 건드리지 않고 VLM 쪽만 개선한다.
        //
        // 1024×576 → 512×288 되돌림 (2026-08-07): **무료 토큰으로 감당이 안 된다.**
        // 실측 소모 — 11사이클 / VLM 호출 249회 / 토큰 334K → 호출당 약 1.3K, 사이클당 약 31K.
        // 픽셀을 4배로 올리면 호출당 약 5K가 되어 남은 495K로 **4판**밖에 못 돈다(결론 불가).
        // 같은 토큰으로 512×288이면 약 16판 — 판수가 훨씬 값지다.
        //
        // 판독률 개선(확정률 26%가 최대 병목)은 유료 키 확보 후 재시도할 것. 그때의 근거:
        // 배지가 프레임 안에 들어와도(pitch 0으로 해결) 512×288에서는 숫자가 몇 픽셀뿐이다.
        // ⚠ 대안으로 배지 관측 확대(_aiObservationScale ×2→×3)는 토큰 비용이 0이지만
        // **같은 카메라를 VLA도 보므로 학습 분포(×2)에서 벗어난다** — 함부로 쓰지 말 것.
        [SerializeField] private int _captureWidth = 512;
        [SerializeField] private int _captureHeight = 288;
        [SerializeField, Range(1, 100)] private int _jpgQuality = 85;
        [SerializeField] private bool _showOverlay = true;

        private string _apiKey = string.Empty;
        private string _endpoint = string.Empty;
        private string _resolvedModel = DefaultModel;
        private ObservationFrameCapture _frameCapture;
        private int _sessionGeneration;
        private double _latencyTotalMs;
        private string _configuredBaseUrl = string.Empty;
        private string _fatalConfigurationError = string.Empty;

        public bool IsConfigured { get; private set; }
        public string ConfigurationError { get; private set; } = string.Empty;
        public bool HasFatalConfigurationError =>
            !string.IsNullOrWhiteSpace(_fatalConfigurationError);
        public string FatalConfigurationError => _fatalConfigurationError;
        public bool IsRequestInFlight { get; private set; }

        /// <summary>직전에 찍은 요청 거부 사유 — 같은 사유가 매 프레임 반복 출력되는 것을 막는 진단용 필드다.</summary>
        private string _lastRefusalReason;

        [Tooltip("VLM에 보낸 관측 프레임을 파일로 남긴다 (진단용). persistentDataPath/vlm_frames/")]
        // 기본 off — 켜면 실행마다 JPEG이 쌓인다. "VLM이 뭘 보고 있나"를 확인해야 할 때만 켠다.
        // 2026-08-07 임시 ON: 픽업을 켠 뒤 VLM 확정률이 26% → 0.6%로 무너졌는데, VLM은 정상
        // 호출·응답 중이고("배지가 안 보인다"고 답함) 관측 등록 논리도 코드상 정상이라 원인이 안 갈린다.
        // 저장된 프레임의 배지가 **관측 규격(네모·확대·게이지 없음)**인지 눈으로 확인해야 한다.
        // 파일 저장은 API 토큰을 쓰지 않는다 — 어차피 나가는 호출의 이미지를 디스크에 복사할 뿐이다.
        // 배지 렌더링 결함을 잡은 뒤 다시 OFF (2026-08-07). 필요할 때만 켤 것.
        //
        // 다시 ON (2026-08-10): 배선대 번호 판독이 0/15인 원인을 가른다. VLM은 화면을 보고도
        // 'monitor shows green vertical bar only'라고만 답했다. 저장된 프레임에서
        // **사람 눈에 숫자가 읽히는가**가 갈림길이다:
        //   읽힌다   → 프롬프트 문제 (맥락 부족) — 프롬프트 보강으로 해결 가능
        //   안 읽힌다 → 해상도·글자 크기 문제 — 프롬프트로는 불가, 512×288 상향 필요
        // 확인 완료 후 다시 OFF (2026-08-10). 결론: 모니터가 화면 상단으로 잘려 픽셀이
        // 들어오지 않았다(표시 자체는 켜져 있었다 — 로그의 모니터표시="1"로 확인).
        // 조준 pitch 수정 + 프롬프트 맥락 보강으로 3/3 판독 성공.
        [SerializeField] private bool _debugDumpFrames;
        [SerializeField] private int _debugDumpFrameLimit = 20;
        private int _debugDumpCount;

        public string ModelName => _resolvedModel;
        public float RequestIntervalSeconds => Mathf.Max(0.25f, _requestIntervalSeconds);
        public int RequestCount { get; private set; }
        public int FailureCount { get; private set; }
        public int ConfirmedCount { get; private set; }
        public int RejectedCount { get; private set; }
        public int UnclearCount { get; private set; }
        public int InputTokens { get; private set; }
        public int OutputTokens { get; private set; }
        public int TotalTokens { get; private set; }
        public float AverageLatencyMs => RequestCount > 0
            ? (float)(_latencyTotalMs / RequestCount)
            : 0f;
        public string LastDecision { get; private set; } =
            FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
        public string LastStage { get; private set; } =
            FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
        public string LastStatus { get; private set; } = string.Empty;

        private void Awake()
        {
            ReloadConfiguration();
        }

        public void Configure(UnityEngine.Camera observationCamera)
        {
            _observationCamera = observationCamera;
            ReloadConfiguration();
        }

        public void ReloadConfiguration()
        {
            string apiKey = (Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable) ??
                string.Empty).Trim();
            string baseUrl = (Environment.GetEnvironmentVariable(BaseUrlEnvironmentVariable) ??
                _defaultBaseUrl ?? string.Empty).Trim();
            string model = (Environment.GetEnvironmentVariable(ModelEnvironmentVariable) ??
                _defaultModel ?? DefaultModel).Trim();

            bool settingsChanged = !string.Equals(_apiKey, apiKey, StringComparison.Ordinal) ||
                !string.Equals(_configuredBaseUrl, baseUrl, StringComparison.Ordinal) ||
                !string.Equals(_resolvedModel, model, StringComparison.Ordinal);
            _apiKey = apiKey;
            _configuredBaseUrl = baseUrl;
            _resolvedModel = model;
            if (settingsChanged)
            {
                _fatalConfigurationError = string.Empty;
            }

            IsConfigured = false;
            ConfigurationError = string.Empty;
            if (string.IsNullOrWhiteSpace(_apiKey))
            {
                ConfigurationError =
                    "VLM API 키가 없습니다. Tools > VLM > FSM 연결 설정에서 입력하세요.";
                return;
            }
            if (string.IsNullOrWhiteSpace(_resolvedModel))
            {
                ConfigurationError = "VLM 모델명이 비어 있습니다.";
                return;
            }

            // 401/403은 같은 키·엔드포인트로 즉시 재시도해도 회복되지 않는다. 데모가 매 프레임
            // 같은 외부 요청을 반복하지 않도록 설정이 바뀌거나 사용자가 명시적으로 재시도할 때까지 막는다.
            if (HasFatalConfigurationError)
            {
                ConfigurationError = _fatalConfigurationError;
                LastStatus = _fatalConfigurationError;
                return;
            }

            _endpoint = NormalizeEndpoint(baseUrl);
            if (!Uri.TryCreate(_endpoint, UriKind.Absolute, out Uri uri) ||
                uri.Scheme != Uri.UriSchemeHttps)
            {
                ConfigurationError = "VLM Base URL은 유효한 HTTPS 주소여야 합니다.";
                return;
            }
            IsConfigured = true;
            LastStatus = $"{_resolvedModel} 준비됨";
        }

        /// <summary>API 키·결제·권한을 외부에서 수정한 뒤 영구 오류 잠금을 풀고 다시 검사한다.</summary>
        public void RetryConfiguration()
        {
            _fatalConfigurationError = string.Empty;
            ReloadConfiguration();
        }

        /// <summary>이전 롤아웃의 늦은 응답을 무효화한다.</summary>
        public void ResetSession(bool resetMetrics = false)
        {
            _sessionGeneration++;

            // 버그 수정(2026-08-07): 세대만 올리고 진행 중이던 요청은 그대로 뒀기 때문에, 응답이
            // 끝내 안 오는 요청이 하나라도 생기면 IsRequestInFlight가 true로 박혀 **이후 모든 요청이
            // 조용히 거부**됐다(TryStartDecisionRequest의 첫 게이트). 실측: 드라이버 경유 판정 0/12,
            // 에러 로그도 0회 — FSM이 SEARCH_CUSTOMER+UNCLEAR에서 고정돼 VLA가 발화 0회로 전부 타임아웃.
            // 이 메서드의 취지가 "이전 롤아웃의 응답 무효화"이므로, 진행 중이던 요청도 여기서 끊는다.
            // 코루틴은 요청용 하나뿐이라(StartCoroutine 호출 지점 1곳) StopAllCoroutines가 안전하다.
            if (IsRequestInFlight)
            {
                StopAllCoroutines();
                IsRequestInFlight = false;
                LastStatus = "이전 요청 취소됨";
                Debug.LogWarning(
                    "[QwenVlm] 롤아웃 종료 시점에 응답이 안 온 요청을 취소하고 잠금을 해제했습니다.",
                    this);
            }

            if (!resetMetrics)
            {
                return;
            }
            RequestCount = 0;
            FailureCount = 0;
            ConfirmedCount = 0;
            RejectedCount = 0;
            UnclearCount = 0;
            InputTokens = 0;
            OutputTokens = 0;
            TotalTokens = 0;
            _latencyTotalMs = 0d;
            LastDecision = FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            LastStage = FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
            LastStatus = string.Empty;
        }

        /// <summary>요청을 시작했다면 true. 중복 요청·미설정 상태에서는 false.</summary>
        public bool TryRequestServeDecision(
            int targetOrderNumber,
            VlmServePhase phase,
            Action<VlmFsmDecisionResult> completed)
        {
            if (targetOrderNumber <= 0)
            {
                return false;
            }

            return TryStartDecisionRequest(
                BuildServePrompt(targetOrderNumber, phase),
                DecisionDomain.Serve,
                completed);
        }

        /// <summary>빈 트레이 또는 반납 스테이션을 현재 화면에서 판정한다.</summary>
        public bool TryRequestCollectionDecision(
            VlmCollectionTarget target,
            Action<VlmFsmDecisionResult> completed)
        {
            DecisionDomain domain = target == VlmCollectionTarget.EmptyServingTray
                ? DecisionDomain.EmptyServingTray
                : DecisionDomain.TrayReturnStation;
            return TryStartDecisionRequest(
                BuildCollectionPrompt(target),
                domain,
                completed);
        }

        /// <summary>
        /// 배선대 앞 화면에서 주문 번호를 판독한다 (PRD §2.1 원설계 복원).
        /// 성공 시 <see cref="VlmFsmDecisionResult.ReadOrderNumber"/>에 1 이상의 값이 들어가고,
        /// 읽지 못했으면 0이다. 호출자는 0을 받으면 재시도하거나 게임 값으로 폴백해야 한다.
        /// </summary>
        public bool TryRequestOrderNumber(Action<VlmFsmDecisionResult> completed)
        {
            return TryStartDecisionRequest(
                BuildOrderNumberPrompt(),
                DecisionDomain.OrderNumberBoard,
                completed);
        }

        private bool TryStartDecisionRequest(
            string prompt,
            DecisionDomain domain,
            Action<VlmFsmDecisionResult> completed)
        {
            ReloadConfiguration();
            if (IsRequestInFlight || !IsConfigured || _observationCamera == null)
            {
                if (!IsConfigured)
                {
                    LastStatus = ConfigurationError;
                }

                // 진단(2026-08-07): 이 거부 경로가 완전히 조용해서, 드라이버 경유 시 판정이 0회인
                // 원인을 로그만으로 가릴 수 없었다(요청 실패도 아니고 응답 폐기도 아닌 "요청 미발생").
                // Tick이 매 프레임 부르므로 사유가 바뀔 때만 찍는다 — 안 그러면 콘솔이 잠긴다.
                string reason = IsRequestInFlight ? "이전 요청이 아직 진행 중(IsRequestInFlight)"
                    : !IsConfigured ? ("설정 미완료: " + ConfigurationError)
                    : "관측 카메라 미연결(_observationCamera == null)";
                if (reason != _lastRefusalReason)
                {
                    _lastRefusalReason = reason;
                    Debug.LogWarning($"[QwenVlm] 요청 거부 — {reason}", this);
                }
                return false;
            }

            _lastRefusalReason = null;

            int generation = _sessionGeneration;
            IsRequestInFlight = true;
            StartCoroutine(RequestDecision(
                prompt,
                domain,
                generation,
                completed));
            return true;
        }

        private IEnumerator RequestDecision(
            string prompt,
            DecisionDomain domain,
            int generation,
            Action<VlmFsmDecisionResult> completed)
        {
            // 버그 수정(2026-08-07): WaitForEndOfFrame → null.
            //
            // WaitForEndOfFrame은 **Game 뷰가 실제로 렌더링될 때만** 재개된다. 에디터에서 Console이나
            // Scene 탭을 앞에 두면 Game 뷰가 그려지지 않아 이 코루틴이 첫 줄에서 영구히 멈췄고,
            // IsRequestInFlight가 true로 남아 이후 모든 요청이 조용히 거부됐다(실측: 판정 0/12,
            // 매 시도 "응답 안 온 요청 취소" 발동). 로그를 보려고 Console을 띄우는 순간 VLM이 멎는,
            // 재현 조건이 관측 행위와 얽힌 형태였다.
            //
            // 이 대기는 애초에 불필요하다 — ObservationFrameCapture.CaptureJpg는 화면 백버퍼가 아니라
            // camera.Render()로 전용 RenderTexture에 직접 그린 뒤 ReadPixels한다. 프레임 종료를
            // 기다릴 이유가 없고, 한 프레임 양보(yield return null)면 충분하다.
            yield return null;

            var result = new VlmFsmDecisionResult
            {
                CapturedAtRealtime = Time.realtimeSinceStartup,
            };

            byte[] jpeg;
            try
            {
                if (_frameCapture == null)
                {
                    _frameCapture = new ObservationFrameCapture(
                        Mathf.Max(64, _captureWidth),
                        Mathf.Max(64, _captureHeight));
                }
                jpeg = _frameCapture.CaptureJpg(
                    _observationCamera,
                    Mathf.Clamp(_jpgQuality, 1, 100));
            }
            catch (Exception exception)
            {
                CompleteFailure(
                    result,
                    "VLM 관측 캡처 실패: " + exception.Message,
                    generation,
                    completed);
                yield break;
            }

            // 진단(2026-08-07): VLM이 "배지 숫자를 못 읽겠다"고 답하는 원인을 눈으로 확인하기 위해
            // 실제로 보낸 프레임을 그대로 저장한다. 배지가 관측 규격(확대·게이지 링 제거)으로
            // 그려졌는지, 숫자가 몇 픽셀인지가 이 파일 하나로 결정된다.
            // 앞의 _debugDumpFrameLimit장만 남긴다 — 판당 수십 장이라 무제한이면 디스크가 찬다.
            if (_debugDumpFrames && _debugDumpCount < _debugDumpFrameLimit)
            {
                try
                {
                    string dumpDir = System.IO.Path.Combine(Application.persistentDataPath, "vlm_frames");
                    System.IO.Directory.CreateDirectory(dumpDir);
                    string dumpPath = System.IO.Path.Combine(
                        dumpDir, $"vlm_{_debugDumpCount:D3}_{domain}.jpg");
                    System.IO.File.WriteAllBytes(dumpPath, jpeg);
                    _debugDumpCount++;
                    Debug.Log($"[QwenVlm] 관측 프레임 저장 — {dumpPath} ({jpeg.Length / 1024}KB, " +
                              $"관측모드={AI.Teleop.ObservationCameraRegistry.IsObservation(_observationCamera)})", this);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[QwenVlm] 관측 프레임 저장 실패: " + exception.Message, this);
                }
            }

            string dataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(jpeg);
            var body = new QwenRequestBody
            {
                model = _resolvedModel,
                messages = new[]
                {
                    new QwenMessage
                    {
                        role = "user",
                        content = new[]
                        {
                            QwenContent.CreateImage(dataUrl),
                            QwenContent.CreateText(prompt),
                        },
                    },
                },
            };

            byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(body));
            double started = Time.realtimeSinceStartupAsDouble;
            string responseText;
            bool succeeded;
            long responseCode;

            using (var request = new UnityWebRequest(_endpoint, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(payload);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = Mathf.Max(2, _timeoutSeconds);
                request.SetRequestHeader("Authorization", "Bearer " + _apiKey);
                request.SetRequestHeader("Content-Type", "application/json");
                yield return request.SendWebRequest();

                responseCode = request.responseCode;
                responseText = request.downloadHandler != null
                    ? request.downloadHandler.text
                    : string.Empty;
                succeeded = request.result == UnityWebRequest.Result.Success;
            }

            RequestCount++;
            result.LatencyMs = (float)(
                (Time.realtimeSinceStartupAsDouble - started) * 1000d);
            _latencyTotalMs += result.LatencyMs;

            if (!succeeded)
            {
                string httpError =
                    $"VLM HTTP {responseCode}: {Truncate(responseText, 320)}";
                if (responseCode == 401 || responseCode == 403)
                {
                    _fatalConfigurationError = httpError;
                    IsConfigured = false;
                    ConfigurationError = httpError;
                }
                CompleteFailure(
                    result,
                    httpError,
                    generation,
                    completed);
                yield break;
            }

            if (!TryParseDecision(
                    responseText,
                    out VlmFsmDecisionPayload decision,
                    out QwenUsage usage,
                    out string parseError))
            {
                RegisterUsage(usage);
                CompleteFailure(result, parseError, generation, completed);
                yield break;
            }

            RegisterUsage(usage);
            NormalizeDecision(decision, domain, result);
            result.Success = true;
            LastDecision = result.Decision;
            LastStage = result.ProposedStage;
            LastStatus = result.Reason;
            if (result.Decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
            {
                ConfirmedCount++;
            }
            else if (result.Decision ==
                     FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED)
            {
                RejectedCount++;
            }
            else
            {
                UnclearCount++;
            }

            IsRequestInFlight = false;
            if (generation == _sessionGeneration)
            {
                completed?.Invoke(result);
            }
        }

        private void CompleteFailure(
            VlmFsmDecisionResult result,
            string error,
            int generation,
            Action<VlmFsmDecisionResult> completed)
        {
            result.Success = false;
            result.Error = error ?? "VLM 요청 실패";
            result.Reason = result.Error;
            FailureCount++;
            LastStatus = result.Error;
            IsRequestInFlight = false;
            Debug.LogWarning("[QwenVLM] " + result.Error, this);
            if (generation == _sessionGeneration)
            {
                completed?.Invoke(result);
            }
        }

        private void NormalizeDecision(
            VlmFsmDecisionPayload source,
            DecisionDomain domain,
            VlmFsmDecisionResult target)
        {
            // 배선대 번호 판독은 FSM 판정 규약(decision·stage·bbox)을 쓰지 않는다.
            // 아래 공통 경로는 CONFIRMED에 bbox를 요구하므로 그대로 태우면 전부 UNCLEAR로 떨어진다.
            if (domain == DecisionDomain.OrderNumberBoard)
            {
                NormalizeOrderNumber(source, target);
                return;
            }

            string decision = (source.decision ?? string.Empty).Trim().ToUpperInvariant();
            bool supported = decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED ||
                decision == FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED ||
                decision == FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            float confidence = Mathf.Clamp01(source.confidence);
            bool bboxValid = IsValidBoundingBox(source.bbox);

            if (!supported || confidence < _minimumConfidence ||
                (decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED && !bboxValid))
            {
                decision = FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            }

            target.Decision = decision;
            target.Confidence = confidence;
            target.BoundingBox = bboxValid ? source.bbox : Array.Empty<float>();
            target.ReadyToInteract =
                decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED &&
                source.ready_to_interact;
            target.ProposedStage = ResolveStage(
                domain,
                decision,
                target.ReadyToInteract,
                source.proposed_stage);
            target.Reason = string.IsNullOrWhiteSpace(source.reason)
                ? $"{decision}, confidence={confidence:F2}"
                : source.reason.Trim();
        }

        /// <summary>
        /// 배선대 번호 판독 응답을 정규화한다. 위생 검사를 통과하지 못하면 미판독(0)으로 떨어뜨려
        /// 호출자가 재시도·폴백을 타게 한다 — 애매한 숫자를 통과시키면 곧바로 오배달이 된다.
        /// </summary>
        private void NormalizeOrderNumber(
            VlmFsmDecisionPayload source,
            VlmFsmDecisionResult target)
        {
            float confidence = Mathf.Clamp01(source.confidence);
            int number = source.order_number;
            bool inRange = number >= MIN_READABLE_ORDER_NUMBER &&
                number <= MAX_READABLE_ORDER_NUMBER;
            bool trusted = inRange && confidence >= _minimumConfidence;

            target.ReadOrderNumber = trusted ? number : 0;
            target.Decision = trusted
                ? FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED
                : FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
            target.Confidence = confidence;
            target.BoundingBox = Array.Empty<float>();
            target.ReadyToInteract = false;
            // 이 도메인은 FSM 단계를 제안하지 않는다 — 지시문에 실리지 않도록 중립값을 둔다.
            target.ProposedStage = FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
            target.Reason = string.IsNullOrWhiteSpace(source.reason)
                ? $"order_number={number}, confidence={confidence:F2}"
                : source.reason.Trim();
        }

        private static string ResolveStage(
            DecisionDomain domain,
            string decision,
            bool readyToInteract,
            string proposedStage)
        {
            if (domain == DecisionDomain.EmptyServingTray)
            {
                return decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED
                    ? FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY
                    : FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_EMPTY_TRAY;
            }
            if (domain == DecisionDomain.TrayReturnStation)
            {
                return decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED
                    ? FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY
                    : FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION;
            }

            string proposed = (proposedStage ?? string.Empty).Trim().ToUpperInvariant();
            if (decision == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED)
            {
                if (readyToInteract && proposed == FirstPersonFSMTaskStateMachine.SERVE_INTERACT)
                {
                    return FirstPersonFSMTaskStateMachine.SERVE_INTERACT;
                }
                return FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER;
            }
            return FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
        }

        private static bool TryParseDecision(
            string responseText,
            out VlmFsmDecisionPayload decision,
            out QwenUsage usage,
            out string error)
        {
            decision = null;
            usage = null;
            error = string.Empty;
            QwenResponse response;
            try
            {
                response = JsonUtility.FromJson<QwenResponse>(responseText);
            }
            catch (Exception exception)
            {
                error = "VLM 응답 JSON 파싱 실패: " + exception.Message;
                return false;
            }

            usage = response != null ? response.usage : null;
            if (response?.choices == null || response.choices.Length == 0 ||
                response.choices[0]?.message == null ||
                string.IsNullOrWhiteSpace(response.choices[0].message.content))
            {
                error = "VLM 응답에 choices[0].message.content가 없습니다.";
                return false;
            }

            string content = StripCodeFence(response.choices[0].message.content.Trim());
            try
            {
                decision = JsonUtility.FromJson<VlmFsmDecisionPayload>(content);
            }
            catch (Exception exception)
            {
                error = "VLM 판정 JSON 파싱 실패: " + exception.Message;
                return false;
            }
            if (decision == null)
            {
                error = "VLM 판정 JSON이 비어 있습니다.";
                return false;
            }
            return true;
        }

        private void RegisterUsage(QwenUsage usage)
        {
            if (usage == null)
            {
                return;
            }
            InputTokens += Mathf.Max(0, usage.prompt_tokens);
            OutputTokens += Mathf.Max(0, usage.completion_tokens);
            int total = Mathf.Max(0, usage.total_tokens);
            TotalTokens += total > 0
                ? total
                : Mathf.Max(0, usage.prompt_tokens) + Mathf.Max(0, usage.completion_tokens);
        }

        /// <summary>
        /// 배선대 번호 판독 프롬프트. 서빙 판정과 달리 단계·bbox 개념이 없고 숫자 하나만 받는다.
        /// **추측 금지를 명시한다** — 오독이 그대로 오배달로 이어지므로, 확신이 없으면 0을 돌려받아
        /// 재시도·폴백 경로로 보내는 편이 안전하다.
        /// </summary>
        private static string BuildOrderNumberPrompt()
        {
            return
                "You are the vision module of a restaurant robot. This is the unmodified " +
                "first-person frame used by its action model. " +
                // 맥락 ①: 사진이 아니라 게임 렌더다. 사진 기준의 선명도를 기대하지 않게 한다.
                "This is a rendered 3D game frame, not a photograph. " +
                // 맥락 ②: 어디에 무엇이 어떤 모습으로 나오는지 알려준다. 실측에서 모델은
                // 화면을 보고도 'green vertical bar'로만 묘사했다 — 그것이 글자라는 사전
                // 지식이 없으면 숫자로 해석할 근거가 없다.
                "The robot is standing at the serving counter. A wall-mounted monitor above " +
                "the counter displays the order number as bright text on a dark screen. " +
                // 맥락 ③: 후보 공간을 좁힌다. 게임의 주문 번호 범위는 1~15이므로 **두 자리도 나온다** —
                // "한 자리"로 못 박으면 10~15에서 앞자리를 놓치거나 통째로 오독한다.
                // '1'과 '11'은 세로 획만으로 이뤄져 저해상도에서 막대처럼 보인다.
                "The number is between 1 and 15, so it may have one or two digits. " +
                "Read every digit you can see — do not drop a leading digit. " +
                "Thin numerals made of vertical strokes ('1', '11') can look like plain bars " +
                "at this resolution; judge by stroke count and spacing. " +
                // 맥락 ④: 저해상도를 정상으로 알리고, 형태 기반 판단을 허용한다.
                "The frame is low resolution by design; identify the digit from its overall " +
                "shape rather than from crisp edges. " +
                // 추측 금지는 유지한다 — 오독이 곧 오배달이다. 다만 '형태로 식별 가능하면
                // 보고하라'로 완화해, 정보를 보고도 규칙 때문에 0을 내는 경우를 줄인다.
                "Report the digit when you can identify its shape. If the screen is blank, " +
                "off, not visible, or shows no text-like mark at all, report order_number=0. " +
                "Do not invent a number that you cannot see. " +
                "Return JSON only: {\"order_number\":<integer>,\"confidence\":<0..1>," +
                "\"reason\":\"<short explanation of what you see on the monitor>\"}";
        }

        private static string BuildServePrompt(int targetOrderNumber, VlmServePhase phase)
        {
            string phaseInstruction = phase == VlmServePhase.Search
                ? "Find and verify the customer/order badge."
                : "Verify the tracked customer and judge whether serving interaction is visually ready.";
            return
                "You are the vision module of a restaurant robot. This is the unmodified " +
                "first-person frame used by its action model. The task is to serve customer number " +
                targetOrderNumber + ". " + phaseInstruction + " " +
                // ── 맥락 블록 (2026-08-11, 배선대 판독에서 검증된 방법의 배지판) ──
                // 판정 규칙은 아래에 그대로 두고 씬 사실만 앞에 더한다. 규칙을 맨 끝에 유지하는
                // 것도 의도다 — 마지막 지시의 준수율이 높아 핵심 규칙이 맥락에 희석되지 않는다.
                // 유도 편향 방어: "있을 것"류 문장 없이 검증 가능한 씬 사실만 서술한다.
                "This is a rendered 3D game frame, not a photograph. " +
                // 배지의 위치·생김새 (코드 사실: 머리 위 0.72m, 관측 규격 어두운 사각 판 + 흰 숫자)
                "Each seated customer has an order badge floating directly above their head - " +
                "a dark rectangular panel showing a white number. " +
                // 번호 범위·두 자리 대응 (번호 무작위화로 1~13이 실제로 나온다)
                "The number is between 1 and 15 and may have two digits. Read every digit - " +
                "do not drop a leading digit. Thin numerals ('1', '11') can look like plain bars " +
                "at this resolution; judge by stroke count and spacing. " +
                // 저해상도 형태 판단 허용 (배선대 검증분)
                "The frame is low resolution by design; identify digits by overall shape " +
                "rather than crisp edges. " +
                // 혼동원 배제 — 실측 오판("ceiling signage") + 배선대 모니터 초록 숫자(실존 혼동원)
                "Numbers on ceiling signs, wall posters, menu boards, or the green number on " +
                "the counter monitor are NOT customer badges - ignore them. " +
                // 오배달 시도 직후 재판정 대응 (OnWrongOrderServed가 배지를 붉게 점멸시킨다)
                "A badge's background may briefly turn red when the customer is upset; " +
                "it is still the same badge. " +
                // 배지-사람 결속 (방해꾼 손님 2~3명 동석 조건)
                "When several customers are visible, each badge belongs to the person " +
                "directly beneath it. " +
                // ── 이하 판정 규칙·JSON 스키마: 무변경 (학습·FSM 계약 보호) ──
                "TARGET_CONFIRMED only when customer/order badge " + targetOrderNumber +
                " is clearly readable and belongs to the visible target. " +
                "TARGET_NOT_CONFIRMED only when a different number is clearly readable on the " +
                "candidate. Use TARGET_UNCLEAR when the badge, customer, or association is ambiguous. " +
                "Set ready_to_interact=true only when the confirmed target is centered, visibly close, " +
                "and reachable for serving now. proposed_stage must be RECHECK_TARGET, " +
                "APPROACH_CUSTOMER, or SERVE. For confirmed targets include bbox=[x1,y1,x2,y2] " +
                "in normalized 0..1 image coordinates; otherwise use [0,0,0,0]. " +
                "Return JSON only: {\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|" +
                "TARGET_UNCLEAR\",\"proposed_stage\":\"RECHECK_TARGET|APPROACH_CUSTOMER|SERVE\"," +
                "\"ready_to_interact\":false,\"confidence\":0.0," +
                "\"bbox\":[0.0,0.0,0.0,0.0],\"reason\":\"short visual evidence\"}.";
        }

        private static string BuildCollectionPrompt(VlmCollectionTarget target)
        {
            if (target == VlmCollectionTarget.EmptyServingTray)
            {
                return
                    "You are the vision module of a restaurant robot collecting used trays. " +
                    "Inspect this unmodified first-person frame. The target is a small portable " +
                    "tan/brown rectangular serving tray with a raised rim, resting on a dining " +
                    "table and visibly containing no food. Large colored table tops, counters, " +
                    "chairs, boxes, loaded trays, and vague flat surfaces are not targets. " +
                    "TARGET_CONFIRMED only when an empty serving tray is clearly visible and is " +
                    "the primary centered target. TARGET_NOT_CONFIRMED when a wrong object or a " +
                    "tray containing food is clearly centered. Use TARGET_UNCLEAR when evidence " +
                    "is ambiguous. Set ready_to_interact=true only when the empty tray is close " +
                    "and reachable now. proposed_stage must be APPROACH_EMPTY_TRAY or " +
                    "RECHECK_EMPTY_TRAY. For confirmed targets include bbox=[x1,y1,x2,y2] in " +
                    "normalized 0..1 coordinates; otherwise [0,0,0,0]. Return JSON only: " +
                    "{\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|TARGET_UNCLEAR\"," +
                    "\"proposed_stage\":\"APPROACH_EMPTY_TRAY|RECHECK_EMPTY_TRAY\"," +
                    "\"ready_to_interact\":false,\"confidence\":0.0," +
                    "\"bbox\":[0.0,0.0,0.0,0.0],\"reason\":\"short visual evidence\"}.";
            }

            return
                "You are the vision module of a restaurant robot returning an empty tray. " +
                "Inspect this unmodified first-person frame. The target is the gray/black tray " +
                "return rack at the restaurant service counter, recognizable by its holder or " +
                "stack of matching serving trays; a text label is not required. Dining tables, " +
                "chairs, food counter surfaces, and other workstations are not the target. " +
                "TARGET_CONFIRMED only when the return rack is clearly visible as the primary " +
                "centered target. TARGET_NOT_CONFIRMED when a different fixture is clearly " +
                "centered. Use TARGET_UNCLEAR when ambiguous. Set ready_to_interact=true only " +
                "when the rack is close and reachable now. proposed_stage must be RETURN_TRAY " +
                "or RECHECK_TRAY_STATION. For confirmed targets include bbox=[x1,y1,x2,y2] " +
                "in normalized 0..1 coordinates; otherwise [0,0,0,0]. Return JSON only: " +
                "{\"decision\":\"TARGET_CONFIRMED|TARGET_NOT_CONFIRMED|TARGET_UNCLEAR\"," +
                "\"proposed_stage\":\"RETURN_TRAY|RECHECK_TRAY_STATION\"," +
                "\"ready_to_interact\":false,\"confidence\":0.0," +
                "\"bbox\":[0.0,0.0,0.0,0.0],\"reason\":\"short visual evidence\"}.";
        }

        private static bool IsValidBoundingBox(float[] bbox)
        {
            return bbox != null && bbox.Length == 4 &&
                bbox[0] >= 0f && bbox[0] <= 1f &&
                bbox[1] >= 0f && bbox[1] <= 1f &&
                bbox[2] >= 0f && bbox[2] <= 1f &&
                bbox[3] >= 0f && bbox[3] <= 1f &&
                bbox[2] > bbox[0] && bbox[3] > bbox[1];
        }

        private static string NormalizeEndpoint(string baseUrl)
        {
            string value = (baseUrl ?? string.Empty).Trim().TrimEnd('/');
            return value.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? value
                : value + "/chat/completions";
        }

        private static string StripCodeFence(string value)
        {
            if (!value.StartsWith("```", StringComparison.Ordinal))
            {
                return value;
            }
            int firstNewline = value.IndexOf('\n');
            int lastFence = value.LastIndexOf("```", StringComparison.Ordinal);
            return firstNewline >= 0 && lastFence > firstNewline
                ? value.Substring(firstNewline + 1, lastFence - firstNewline - 1).Trim()
                : value;
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value ?? string.Empty;
            }
            return value.Substring(0, maxLength) + "...";
        }

        private void OnGUI()
        {
            if (!_showOverlay)
            {
                return;
            }
            GUI.Box(new Rect(16f, 16f, 610f, 112f), string.Empty);
            GUI.Label(new Rect(28f, 22f, 586f, 22f),
                $"VLM {_resolvedModel} — {(IsConfigured ? (IsRequestInFlight ? "요청 중" : "준비") : "미설정")}");
            GUI.Label(new Rect(28f, 48f, 586f, 22f),
                $"판정={LastDecision}  단계={LastStage}  C/R/U={ConfirmedCount}/{RejectedCount}/{UnclearCount}");
            GUI.Label(new Rect(28f, 74f, 586f, 44f),
                Truncate(IsConfigured ? LastStatus : ConfigurationError, 100));
        }

        private void OnDestroy()
        {
            _frameCapture?.Dispose();
            _frameCapture = null;
        }

        [Serializable]
        private sealed class QwenRequestBody
        {
            public string model;
            public QwenMessage[] messages;
            public QwenResponseFormat response_format = new QwenResponseFormat();
            public bool enable_thinking = false;
            public float temperature = 0f;
            public int max_tokens = 160;
        }

        [Serializable]
        private sealed class QwenResponseFormat
        {
            public string type = "json_object";
        }

        [Serializable]
        private sealed class QwenMessage
        {
            public string role;
            public QwenContent[] content;
        }

        [Serializable]
        private sealed class QwenContent
        {
            public string type;
            public string text;
            public QwenImageUrl image_url;

            public static QwenContent CreateText(string value)
            {
                return new QwenContent { type = "text", text = value };
            }

            public static QwenContent CreateImage(string value)
            {
                return new QwenContent
                {
                    type = "image_url",
                    image_url = new QwenImageUrl { url = value },
                };
            }
        }

        [Serializable]
        private sealed class QwenImageUrl
        {
            public string url;
        }

        [Serializable]
        private sealed class QwenResponse
        {
            public QwenChoice[] choices;
            public QwenUsage usage;
        }

        [Serializable]
        private sealed class QwenChoice
        {
            public QwenResponseMessage message;
        }

        [Serializable]
        private sealed class QwenResponseMessage
        {
            public string content;
        }

        [Serializable]
        private sealed class QwenUsage
        {
            public int prompt_tokens;
            public int completion_tokens;
            public int total_tokens;
        }

        [Serializable]
        private sealed class VlmFsmDecisionPayload
        {
            public string decision;
            public string proposed_stage;
            public bool ready_to_interact;
            public float confidence;
            public float[] bbox;
            public string reason;

            /// <summary>OrderNumberBoard 도메인에서만 채워진다. 0 = 판독 불가.</summary>
            public int order_number;
        }
    }
}
