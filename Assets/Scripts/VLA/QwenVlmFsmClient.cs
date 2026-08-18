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
    }

    /// <summary>V2 힌트용 방향 판정 결과 — 어휘는 left/center/right/not_visible뿐이다.</summary>
    public sealed class VlmDirectionResult
    {
        public bool Success;
        public string Direction = "not_visible";
        public float Confidence;
        public string Reason = string.Empty;
        public string Error = string.Empty;
        public float LatencyMs;
    }

    /// <summary>화면의 주문 번호 판독 결과.</summary>
    public sealed class VlmOrderNumberResult
    {
        public bool Success;
        public int Number;
        public float Confidence;
        public string Reason = string.Empty;
        public string Error = string.Empty;
        public float LatencyMs;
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
        }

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
        [SerializeField] private bool _debugDumpFrames;
        [SerializeField] private int _debugDumpFrameLimit = 12;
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
        /// V2 힌트용 방향 판정을 요청한다 — "배지 번호가 확인된 손님이 화면 어느 쪽인가".
        /// FSM 판정과 같은 요청 슬롯·세션 무효화·치명 오류 잠금을 공유한다.
        /// </summary>
        public bool TryRequestDirectionDecision(
            int targetOrderNumber,
            Action<VlmDirectionResult> completed)
        {
            if (targetOrderNumber <= 0)
            {
                return false;
            }
            if (!TryAcquireRequestSlot())
            {
                return false;
            }

            int generation = _sessionGeneration;
            IsRequestInFlight = true;
            StartCoroutine(RequestDirection(
                BuildDirectionPrompt(targetOrderNumber),
                generation,
                completed));
            return true;
        }

        /// <summary>현재 관측 프레임에 보이는 주문 번호를 VLM에 판독시킨다.</summary>
        public bool TryRequestOrderNumberByVlm(Action<VlmOrderNumberResult> completed)
        {
            if (!TryAcquireRequestSlot())
            {
                return false;
            }

            int generation = _sessionGeneration;
            IsRequestInFlight = true;
            StartCoroutine(RequestOrderNumberByVlm(
                BuildOrderNumberPrompt(),
                generation,
                completed));
            return true;
        }

        private bool TryStartDecisionRequest(
            string prompt,
            DecisionDomain domain,
            Action<VlmFsmDecisionResult> completed)
        {
            if (!TryAcquireRequestSlot())
            {
                return false;
            }

            int generation = _sessionGeneration;
            IsRequestInFlight = true;
            StartCoroutine(RequestDecision(
                prompt,
                domain,
                generation,
                completed));
            return true;
        }

        /// <summary>요청 시작 가능 여부를 검사한다 — FSM 판정과 방향 판정이 공유하는 단일 게이트.</summary>
        private bool TryAcquireRequestSlot()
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
            return true;
        }

        /// <summary>캡처→HTTP 1회 왕복의 공용 결과 — FSM 판정과 방향 판정 코루틴이 공유한다.</summary>
        private sealed class VlmExchange
        {
            public bool Succeeded;
            public string ResponseText = string.Empty;
            /// <summary>캡처·HTTP 단계의 실패 사유. 성공 시 빈 문자열.</summary>
            public string Error = string.Empty;
            public float LatencyMs;
        }

        /// <summary>
        /// 관측 캡처 → 프레임 덤프 → HTTP 왕복까지의 공용 구간. 요청 수·지연 누적과
        /// 401/403 치명 오류 잠금도 여기서 처리한다 — 판정 스키마 해석만 호출자 몫이다.
        /// </summary>
        private IEnumerator ExecuteVisionExchange(
            string prompt,
            string dumpLabel,
            VlmExchange exchange)
        {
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
                exchange.Error = "VLM 관측 캡처 실패: " + exception.Message;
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
                        dumpDir, $"vlm_{_debugDumpCount:D3}_{dumpLabel}.jpg");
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
            exchange.LatencyMs = (float)(
                (Time.realtimeSinceStartupAsDouble - started) * 1000d);
            _latencyTotalMs += exchange.LatencyMs;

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
                exchange.Error = httpError;
                yield break;
            }

            exchange.Succeeded = true;
            exchange.ResponseText = responseText;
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

            var exchange = new VlmExchange();
            yield return ExecuteVisionExchange(prompt, domain.ToString(), exchange);
            result.LatencyMs = exchange.LatencyMs;

            if (!exchange.Succeeded)
            {
                CompleteFailure(result, exchange.Error, generation, completed);
                yield break;
            }

            if (!TryParseDecision(
                    exchange.ResponseText,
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

        private IEnumerator RequestDirection(
            string prompt,
            int generation,
            Action<VlmDirectionResult> completed)
        {
            yield return null;   // RequestDecision과 같은 이유 — WaitForEndOfFrame 금지(위 주석 참조)

            var result = new VlmDirectionResult();
            var exchange = new VlmExchange();
            yield return ExecuteVisionExchange(prompt, "Direction", exchange);
            result.LatencyMs = exchange.LatencyMs;

            if (!exchange.Succeeded)
            {
                CompleteDirectionFailure(result, exchange.Error, generation, completed);
                yield break;
            }

            if (!TryParseEnvelope(
                    exchange.ResponseText,
                    out string content,
                    out QwenUsage usage,
                    out string envelopeError))
            {
                RegisterUsage(usage);
                CompleteDirectionFailure(result, envelopeError, generation, completed);
                yield break;
            }
            RegisterUsage(usage);

            VlmDirectionPayload payload;
            try
            {
                payload = JsonUtility.FromJson<VlmDirectionPayload>(content);
            }
            catch (Exception exception)
            {
                CompleteDirectionFailure(
                    result,
                    "VLM 방향 JSON 파싱 실패: " + exception.Message,
                    generation,
                    completed);
                yield break;
            }
            if (payload == null)
            {
                CompleteDirectionFailure(
                    result, "VLM 방향 JSON이 비어 있습니다.", generation, completed);
                yield break;
            }

            NormalizeDirection(payload, result);
            result.Success = true;
            LastStatus = $"direction={result.Direction}, conf={result.Confidence:F2}";
            IsRequestInFlight = false;
            if (generation == _sessionGeneration)
            {
                completed?.Invoke(result);
            }
        }

        private IEnumerator RequestOrderNumberByVlm(
            string prompt,
            int generation,
            Action<VlmOrderNumberResult> completed)
        {
            yield return null;

            var result = new VlmOrderNumberResult();
            var exchange = new VlmExchange();
            yield return ExecuteVisionExchange(prompt, "OrderNumberVLM", exchange);
            result.LatencyMs = exchange.LatencyMs;

            if (!exchange.Succeeded)
            {
                result.Error = exchange.Error;
                result.Reason = result.Error;
                IsRequestInFlight = false;
                if (generation == _sessionGeneration) completed?.Invoke(result);
                yield break;
            }

            if (!TryParseEnvelope(exchange.ResponseText, out string content, out QwenUsage usage, out string envelopeError))
            {
                RegisterUsage(usage);
                result.Error = envelopeError;
                result.Reason = result.Error;
                IsRequestInFlight = false;
                if (generation == _sessionGeneration) completed?.Invoke(result);
                yield break;
            }
            RegisterUsage(usage);

            VlmOrderNumberPayload payload;
            try
            {
                payload = JsonUtility.FromJson<VlmOrderNumberPayload>(content);
            }
            catch (Exception exception)
            {
                result.Error = "주문 번호 JSON 파싱 실패: " + exception.Message;
                result.Reason = result.Error;
                IsRequestInFlight = false;
                if (generation == _sessionGeneration) completed?.Invoke(result);
                yield break;
            }

            float confidence = Mathf.Clamp01(payload != null ? payload.confidence : 0f);
            int number = payload != null ? payload.number : 0;
            Debug.Log(
                $"[QwenVlm][OrderNumberRaw] content={content}, parsedNumber={number}, " +
                $"confidence={confidence:F2}, latency={result.LatencyMs:F0}ms", this);
            // 번호를 잘못 읽었더라도 1~15 범위의 판독값은 그대로 외부 메모리에 기록한다.
            // 신뢰도 임계값으로 다른 번호로 교정하거나 추정하지 않는다.
            if (number <= 0)
            {
                number = 0;
            }

            result.Number = number;
            result.Confidence = confidence;
            result.Reason = payload != null && !string.IsNullOrWhiteSpace(payload.reason)
                ? payload.reason.Trim()
                : (number > 0 ? $"number={number}, confidence={confidence:F2}" : "번호를 확인할 수 없음");
            result.Success = number > 0;
            IsRequestInFlight = false;
            if (generation == _sessionGeneration) completed?.Invoke(result);
        }

        private void CompleteDirectionFailure(
            VlmDirectionResult result,
            string error,
            int generation,
            Action<VlmDirectionResult> completed)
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

        /// <summary>
        /// 방향 응답 정규화 — 어휘 밖·저신뢰 방향은 not_visible로 강제한다.
        /// not_visible은 V2 학습에 존재하는 정상 입력이라 FSM의 UNCLEAR 교착 같은 문제가 없다(plan §3.3).
        /// 어휘 문자열은 convert_to_lerobot.py의 힌트 어휘(unavailable 제외)와 한 글자도 다르면 안 된다.
        /// </summary>
        private void NormalizeDirection(VlmDirectionPayload source, VlmDirectionResult target)
        {
            string direction = (source.direction ?? string.Empty).Trim().ToLowerInvariant();
            bool supported = direction == "left" || direction == "center" ||
                direction == "right" || direction == "not_visible";
            float confidence = Mathf.Clamp01(source.confidence);

            if (!supported ||
                (direction != "not_visible" && confidence < _minimumConfidence))
            {
                direction = "not_visible";
            }

            target.Direction = direction;
            target.Confidence = confidence;
            target.Reason = string.IsNullOrWhiteSpace(source.reason)
                ? $"{direction}, confidence={confidence:F2}"
                : source.reason.Trim();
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
            if (!TryParseEnvelope(responseText, out string content, out usage, out error))
            {
                return false;
            }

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

        /// <summary>OpenAI 호환 응답 봉투에서 content 문자열과 usage를 꺼낸다 — 판정 스키마 해석 전 공용 단계.</summary>
        private static bool TryParseEnvelope(
            string responseText,
            out string content,
            out QwenUsage usage,
            out string error)
        {
            content = string.Empty;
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

            content = StripCodeFence(response.choices[0].message.content.Trim());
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

        private static string BuildServePrompt(int targetOrderNumber, VlmServePhase phase)
        {
            string phaseInstruction = phase == VlmServePhase.Search
                ? "Find and verify the customer/order badge."
                : "Verify the tracked customer and judge whether serving interaction is visually ready.";
            return
                "You are the vision module of a restaurant robot. This is the unmodified " +
                "first-person frame used by its action model. The task is to serve customer number " +
                targetOrderNumber + ". " + phaseInstruction + " " +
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

        /// <summary>
        /// V2 힌트용 방향 프롬프트 — 출력을 4어휘로 강제한다. 화면 가로 3분할 기준은
        /// oracle(뷰포트 x 0.4/0.6, ServeModeOracleHint)과 정렬돼 있어 일치율 비교가 성립한다.
        /// 배지 번호가 확인된 손님에게만 방향을 답하게 한다 — 못 읽은 손님의 방향을 추측하면
        /// 다른 손님 쪽으로 유도해 오배달로 이어질 수 있다(oracle 의미론과 동일한 보수성).
        /// </summary>
        private static string BuildDirectionPrompt(int targetOrderNumber)
        {
            return
                "You are the vision module of a restaurant serving robot. This is the unmodified " +
                "first-person frame of its camera. The robot is carrying a food tray to the customer " +
                "whose overhead badge shows the number " + targetOrderNumber + ". " +
                "Report where that customer is in this frame using the horizontal thirds of the " +
                "image: 'left' if the customer is mostly in the left third, 'center' if around the " +
                "horizontal middle, 'right' if mostly in the right third. " +
                "Answer 'not_visible' when no customer whose badge reads " + targetOrderNumber +
                " can be identified — including when badges are unreadable, cut off, or show other " +
                "numbers. Never guess a direction for a customer whose badge number you cannot read. " +
                "Return JSON only: {\"direction\":\"left|center|right|not_visible\"," +
                "\"confidence\":0.0,\"reason\":\"short visual evidence\"}.";
        }

        private static string BuildOrderNumberPrompt()
        {
            return
                "You are the vision module of a restaurant serving robot. Inspect the unmodified " +
                "first-person camera frame and read the large numeric order number rendered on the " +
                "physical order monitor attached to the serving counter. Read only that monitor display. " +
                "Ignore customer head badges, tray labels, wall signs, table labels, and any other " +
                "numbers. Do not infer the answer from tray appearance, object names, or prior context. " +
                "Return the integer number only when it is clearly readable on the serving monitor; " +
                "otherwise return number 0. " +
                "Return JSON only: {\"number\":0,\"confidence\":0.0,\"reason\":\"short visual evidence\"}.";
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
        }

        [Serializable]
        private sealed class VlmDirectionPayload
        {
            public string direction;
            public float confidence;
            public string reason;
        }

        [Serializable]
        private sealed class VlmOrderNumberPayload
        {
            public int number;
            public float confidence;
            public string reason;
        }
    }
}
