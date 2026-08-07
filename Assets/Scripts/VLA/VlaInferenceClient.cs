using AI.Teleop;
using AI.Teleop.Core;
using Scripts.Camera;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Scripts.VLA
{
    /// <summary>
    /// VLA 추론 클라이언트 골격 (ai_prd.md FR-5, §4.6 비동기 구조).
    /// 관측(프레임+5차원 상태+지시문)을 WebSocket으로 서버(vla_server/serve_xvla.py)에 보내고,
    /// 행동 청크를 받아 Active/Next 이중 버퍼로 10Hz 소비한다. 메인 스레드는 서버 응답을
    /// 절대 기다리지 않는다 (동기 대기 fallback 금지 — §7 게이트).
    ///
    /// 데이터 계약은 텔레옵 레코더와 동일한 schema v3다:
    /// - state 5채널 [local_forward_velocity, local_strafe_velocity, yaw_angular_velocity,
    ///   hand_occupied, camera_pitch] — 단위는 m/s, m/s, deg/s, 0|1, deg의 <b>원시 물리값</b>.
    ///   정규화는 X-VLA 전처리기의 Normalizer가 데이터셋 통계로 수행하므로 여기서 미리 나누면
    ///   이중 정규화가 되어 학습 분포와 어긋난다.
    /// - action 5채널 [forward, strafe, yaw, pitch, interact] — 연속 4채널은 [-1, 1],
    ///   interact는 0.5 상향 돌파에서만 1회 발화.
    ///
    /// 동작 규약:
    /// - Active 버퍼 소진 중 잔여가 보충 임계값 이하로 떨어지면 새 관측을 전송(요청은 항상 1건만 in-flight)
    /// - 응답 청크는 Next 슬롯에 대기, Active 소진 시 스왑하며 캡처 후 경과 틱만큼 앞부분을 스킵(staleness 규칙)
    /// - 버퍼가 완전히 비면(언더플로) 이동 입력 0으로 정지하고 언더플로 틱을 집계, 보충되면 자동 재개
    /// - interact(a4)는 0.5 상승 에지에서만 TryInteract 발화 (§4.4 래치·쿨다운은 진입점이 담당)
    /// - 구간 타임스탬프(캡처→서버 수신→추론 완료→클라 수신→적용)를 기록해 주기 로그로 출력 (§4.6 계측)
    ///
    /// 골격 단계의 한계 (본 구현 전 TODO):
    /// - 언더플로 시 즉시 정지 — 감속 램프(§4.6 "감속 정지")로 교체 필요
    /// - 재접속·NaN 청크 방어 등 장애 주입 5종(§7) 대응은 미구현
    /// - 소비량 k·staleness 임계값 동결(§2.2)에 필요한 p99 통계 수집은 로그 수준
    /// </summary>
    public class VlaInferenceClient : MonoBehaviour
    {
        [Header("연결 (씬에서 배선)")]
        [SerializeField] private AI_Movement _movement;
        [SerializeField] private UnityEngine.Camera _observationCamera;

        [Header("서버")]
        [Tooltip("추론 서버 WebSocket 주소 (vla_server/serve_xvla.py)")]
        [SerializeField] private string _serverUrl = "ws://127.0.0.1:8766/infer";

        [Header("규격 (vla_spec.md — 레코더와 동일값 유지)")]
        [SerializeField] private float _tickHz = 10f;
        [SerializeField] private int _captureWidth = 512;
        [SerializeField] private int _captureHeight = 288;

        [Tooltip("yaw_action=±1의 각속도. ÷_tickHz = 18°/틱으로 TeleopActionApplier.MaxYawDeltaPerTick과 같다")]
        [SerializeField] private float _maxYawSpeedDegPerSec = 180f;

        [Tooltip("pitch_action=±1에 대응하는 틱당 각도 — TeleopActionApplier.MaxPitchDeltaPerTick과 동일값 유지")]
        [SerializeField] private float _maxPitchDeltaPerTick = 12f;

        [Range(1, 100)]
        [SerializeField] private int _jpgQuality = 85;

        [Header("추론 설정")]
        [Tooltip("서브태스크 지시문 (vla_spec.md §3 화이트리스트 문형 — 추후 Qwen 출력으로 대체)")]
        [SerializeField] private string _instruction =
            "serve customer 1 TASK_STAGE=ACQUIRE_SERVING_TRAY VLM_RESULT=TARGET_UNCLEAR";

        [Tooltip("Active 잔여 틱이 이 값 이하로 떨어지면 새 관측을 전송한다 (청크 32 기준 절반 제안)")]
        [SerializeField] private int _refillThreshold = 16;

        [Tooltip("청크가 도착하는 즉시 교체한다(권장). 끄면 액티브 소진 후 교체 — 낡은 계획을 끝까지 쓴다.")]
        [SerializeField] private bool _swapOnArrival = true;

        [Tooltip("추론 시작/정지 토글 키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.T;

        [Tooltip("계측 로그 출력 주기(초)")]
        [SerializeField] private float _statsLogInterval = 5f;

        [Header("FSM 상호작용 복구")]
        [Tooltip("VLA a4가 발화하지 않아도 FSM이 상호작용 단계에 머물면 검증된 TryInteract 경로를 재시도합니다.")]
        [SerializeField] private bool _enableFsmInteractionRecovery = true;

        [Tooltip("새 FSM 단계 진입 후 모델의 a4 발화를 먼저 기다리는 시간(초)")]
        [SerializeField, Min(0.1f)] private float _fsmInteractionRecoveryDelay = 0.45f;

        [Tooltip("FSM 복구 상호작용 재시도 간격(초)")]
        [SerializeField, Min(0.1f)] private float _fsmInteractionRetryInterval = 0.3f;

        /// <summary>추론 구동 중 여부.</summary>
        public bool IsRunning { get; private set; }
        public bool IsConnecting { get; private set; }
        public bool IsSuspendedForVlmVerification => _vlmVerificationSuspended;
        public int VlmVerificationSuspensionCount { get; private set; }
        public float VlmVerificationSuspendedSeconds { get; private set; }

        /// <summary>a4(interact)가 상승 에지로 발화한 누적 횟수 — 평가 계측용(§5.4.2).</summary>
        public int InteractFireCount { get; private set; }
        public int BlockedInteractEdgeCount { get; private set; }
        public int StaleChunkCount { get; private set; }
        public int InteractionRecoveryAttemptCount { get; private set; }
        public int InteractionRecoverySuccessCount { get; private set; }

        /// <summary>정책에 전달되는 서브태스크 지시문 (vla_spec §3 화이트리스트 문형).</summary>
        public string Instruction => _instruction;
        public string ServerUrl => _serverUrl;

        /// <summary>
        /// VLA 서버에 실제로 전송한 최신 관측 프레임을 VLM 검증기와 공유한다.
        /// 별도 카메라 회전/줌/재렌더링 없이 두 모델이 같은 JPG를 보게 하기 위한 계약이다.
        /// 반환한 바이트 배열은 새 관측 시 교체될 뿐 수정되지 않는다.
        /// </summary>
        public bool TryGetLatestObservationFrame(
            out byte[] jpeg,
            out int observationId,
            out float captureTime,
            out string instruction)
        {
            jpeg = _latestObservationJpeg;
            observationId = _latestObservationId;
            captureTime = _latestObservationCaptureTime;
            instruction = _latestObservationInstruction;
            return jpeg != null && jpeg.Length > 0 && observationId >= 0;
        }

        /// <summary>추론 시작 전에 일반/FSM 서버 주소를 명시적으로 선택한다.</summary>
        public bool TrySetServerUrl(string serverUrl)
        {
            if (IsRunning || IsConnecting)
            {
                Debug.LogWarning("[VlaInferenceClient] 실행 중에는 서버 주소를 바꿀 수 없습니다.", this);
                return false;
            }
            if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != "ws" && uri.Scheme != "wss"))
            {
                Debug.LogWarning($"[VlaInferenceClient] 잘못된 WebSocket 주소입니다: {serverUrl}", this);
                return false;
            }
            _serverUrl = uri.ToString();
            return true;
        }

        /// <summary>
        /// 지시문을 런타임에 교체한다. 평가 러너가 시드마다 타깃 번호를 바꿔야 하므로 필요하다(§5.4.2).
        /// 인스펙터 고정값만으로는 롤아웃마다 다른 타깃을 지정할 수 없다.
        /// </summary>
        /// <remarks>
        /// 화이트리스트 검증은 하지 않는다 — 문형 강제는 Qwen 출력 밸리데이터의 책임이다(§3).
        /// 구동 중 호출하면 진행 중인 관측 응답과 대기 액션 청크를 폐기하고 새 지시문 세대로 전환한다.
        /// </remarks>
        /// <returns>교체에 성공하면 true, 빈 값이라 거부하면 false.</returns>
        public bool TrySetInstruction(string instruction)
        {
            if (string.IsNullOrWhiteSpace(instruction))
            {
                Debug.LogWarning("[VlaInferenceClient] 빈 지시문은 무시합니다.", this);
                return false;
            }
            if (!instruction.Contains(" TASK_STAGE=") ||
                !instruction.Contains(" VLM_RESULT="))
            {
                Debug.LogWarning(
                    "[VlaInferenceClient] X-VLA-FSM 지시문에는 TASK_STAGE와 VLM_RESULT가 모두 필요합니다.",
                    this);
                return false;
            }

            string normalized = instruction.Trim();
            if (string.Equals(_instruction, normalized, StringComparison.Ordinal))
            {
                return true;
            }

            _instruction = normalized;
            _requestGate.InvalidateForInstructionChange();
            _requestInFlight = false;
            ClearLatestObservationFrame();
            _lastRequestSentTime = -1f;
            _activeChunk = null;
            _activeCursor = 0;
            _nextChunk = null;
            _prevInteractFiring = false;
            ResetInteractionRecoveryState(false);
            if (IsRunning && _movement != null)
            {
                _movement.SetMoveInput(Vector2.zero);
            }
            return true;
        }

        /// <summary>
        /// VLM이 현재 관측 프레임을 판정하는 동안 자세가 바뀌지 않도록 실행 중인
        /// 행동 청크와 요청을 모두 무효화하고 이동을 정지한다.
        /// </summary>
        public void SuspendForVlmVerification()
        {
            if (!IsRunning || _vlmVerificationSuspended)
            {
                return;
            }

            _vlmVerificationSuspended = true;
            _vlmVerificationStartedAt = Time.unscaledTime;
            VlmVerificationSuspensionCount++;
            _requestGate.InvalidateForInstructionChange();
            _requestInFlight = false;
            _lastRequestSentTime = -1f;
            _activeChunk = null;
            _activeCursor = 0;
            _nextChunk = null;
            _prevInteractFiring = false;
            ResetInteractionRecoveryState(false);
            _movement?.SetMoveInput(Vector2.zero);
        }

        /// <summary>VLM 판정 적용 뒤 최신 FSM 지시문으로 새 계획을 요청할 수 있게 한다.</summary>
        public void ResumeAfterVlmVerification()
        {
            if (!_vlmVerificationSuspended)
            {
                return;
            }

            VlmVerificationSuspendedSeconds += Mathf.Max(
                0f,
                Time.unscaledTime - _vlmVerificationStartedAt);
            _vlmVerificationSuspended = false;
            _vlmVerificationStartedAt = -1f;
            _requestGate.Reset();
            _requestInFlight = false;
            _lastRequestSentTime = -1f;
            _nextTickTime = Time.time;
            _movement?.SetMoveInput(Vector2.zero);
        }

        // ─── 통신 ───
        private ClientWebSocket _socket;
        private CancellationTokenSource _cancellation;
        private int _connectionGeneration;
        private readonly ConcurrentQueue<string> _receivedMessages = new ConcurrentQueue<string>();
        private bool _requestInFlight;
        private bool _vlmVerificationSuspended;
        private float _vlmVerificationStartedAt = -1f;
        private int _nextObsId;
        private byte[] _latestObservationJpeg;
        private int _latestObservationId = -1;
        private float _latestObservationCaptureTime;
        private string _latestObservationInstruction = string.Empty;
        private readonly VlaObservationRequestGate _requestGate =
            new VlaObservationRequestGate();

        // ─── 이중 버퍼 ───
        private ChunkMessage _activeChunk;
        private int _activeCursor;
        private ChunkMessage _nextChunk;

        // ─── 틱 상태 ───
        private float _nextTickTime;
        private float _prevYaw;
        private float _prevTickTime;
        private bool _prevInteractFiring;
        private string _interactionRecoverySignature = string.Empty;
        private float _nextInteractionRecoveryAt;
        private bool _interactionRecoverySucceeded;

        // ─── 캐싱된 참조 (Update에서 GetComponent 금지 — 팀 룰 3-1) ───
        private AICameraRig _cameraRig;
        private CharacterController _characterController;
        private VlaInferenceFSMInstructionBridge _fsmBridge;

        /// <summary>in-flight 요청을 방치로 판정하는 시간(초). 로컬 실측 RTT 0.7~1.0초의 3배 여유값이다.</summary>
        private const float REQUEST_TIMEOUT_SECONDS = 3f;

        // ─── 계측 ───
        private int _underflowTicks;
        private int _stalenessSkippedTicks;
        private float _lastRoundTripMs;
        private float _nextStatsLogTime;
        private float _lastRequestSentTime = -1f;
        private int _timedOutRequests;
        private int _chunksSinceLastLog;
        private bool _stalledLogEmitted;

        private ObservationFrameCapture _frameCapture;

        // ─────────────────────── 메시지 규약 (서버와 합의) ───────────────────────

        [Serializable]
        private class ObsMessage
        {
            public string type = "obs";
            public int obs_id;
            public float capture_time;
            public string image_jpg_b64;
            public float[] state;
            public string instruction;
        }

        [Serializable]
        private class ChunkMessage
        {
            public string type;
            public int obs_id;
            public float capture_time;   // 요청의 Unity 시계 반사 — staleness 판정 기준
            public float recv_time;      // 서버 단조 시계 (구간 계측용)
            public float infer_done_time;
            public float[] actions_flat; // [a0,a1,a2,a3,a4] × chunk_len 평탄화 (JsonUtility 제약)
            public int chunk_len;
            public int action_dim;       // schema v3에서 항상 5
        }

        private void Start()
        {
            // 이 프로젝트의 운영 경로는 X-VLA-FSM만 사용한다. 씬에 직렬화된 예전
            // 8765/V2 설정이 남아 있어도 브리지가 8766과 FSM 문자열로 덮어쓴다.
            _fsmBridge = GetComponent<VlaInferenceFSMInstructionBridge>();
            if (_fsmBridge == null)
            {
                _fsmBridge = gameObject.AddComponent<VlaInferenceFSMInstructionBridge>();
            }

            if (_movement == null || _observationCamera == null)
            {
                Debug.LogError("[VlaInferenceClient] AI_Movement/관측 카메라 배선이 비어 있어 비활성화합니다.", this);
                enabled = false;
                return;
            }

            // camera_pitch 상태 판독과 pitch 행동 적용에 모두 필요하다.
            // 관측 카메라에 이미 붙어 있는 리그를 그대로 쓴다 (씬 배선 추가 불필요).
            _cameraRig = _observationCamera.GetComponent<AICameraRig>();
            if (_cameraRig == null)
            {
                Debug.LogError(
                    "[VlaInferenceClient] 관측 카메라에 AICameraRig가 없어 pitch 채널을 다룰 수 없습니다. 비활성화합니다.",
                    this);
                enabled = false;
                return;
            }

            // 레코더와 동일하게 CharacterController.velocity로 상태를 만든다 (충돌·감속이 반영된 실현 속도)
            _characterController = _movement.GetComponent<CharacterController>();
            if (_characterController == null)
            {
                Debug.LogError("[VlaInferenceClient] AI_Movement에 CharacterController가 없습니다. 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            StopInference();
            if (_frameCapture != null)
            {
                _frameCapture.Dispose();
                _frameCapture = null;
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(_toggleKey))
            {
                if (IsRunning)
                {
                    StopInference();
                }
                else
                {
                    StartInference();
                }
            }

            if (!IsRunning)
            {
                return;
            }

            DrainReceivedMessages();

            if (_vlmVerificationSuspended)
            {
                _movement.SetMoveInput(Vector2.zero);
                if (Time.unscaledTime - _vlmVerificationStartedAt >
                    REQUEST_TIMEOUT_SECONDS + 22f)
                {
                    Debug.LogWarning(
                        "[VlaInferenceClient] VLM verification suspension watchdog resumed motion planning.",
                        this);
                    ResumeAfterVlmVerification();
                }
                else
                {
                    LogStatsPeriodically();
                    return;
                }
            }

            // 10Hz 고정 제어 틱 — 틱 사이는 직전 행동 유지(zero-order hold, §2.2)
            if (Time.time >= _nextTickTime)
            {
                // 틱 처리 예외를 여기서 격리한다. 격리하지 않으면 예외가 Update를 탈출해
                // 아래 TryRequestObservation이 영구히 실행되지 않고, 클라이언트가
                // "IsRunning=true인데 서버와 끊긴 채 언더플로만 쌓는" 상태로 굳는다
                // (2026-07-30 A/B 시도에서 22분간 정지한 실제 사례).
                try
                {
                    ApplyTick();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[VlaInferenceClient] 틱 적용 실패 — 청크를 폐기하고 정지합니다: {ex.Message}");
                    _activeChunk = null;
                    _activeCursor = 0;
                    EnterUnderflow();
                }

                float period = 1f / _tickHz;
                _nextTickTime += period;
                if (Time.time >= _nextTickTime)
                {
                    _nextTickTime = Time.time + period; // 프레임 급락 시 재동기화
                }
            }

            TryRecoverMissingInteraction();

            WatchdogRequestInFlight();
            TryRequestObservation();
            LogStatsPeriodically();
        }

        // ─────────────────────── 수명 주기 ───────────────────────

        /// <summary>서버에 접속하고 추론 구동을 시작한다.</summary>
        public async void StartInference()
        {
            if (IsRunning || IsConnecting)
            {
                return;
            }

            IsConnecting = true;
            int connectionGeneration = ++_connectionGeneration;

            // 발화 카운터는 **await 전에** 리셋한다. 이 메서드는 async라 아래 접속 대기 동안
            // 호출자(평가 러너)의 코루틴이 먼저 돌기 시작하는데, 리셋이 접속 뒤에 있으면 러너가
            // 직전 롤아웃의 잔여 카운트를 읽어 "t=0.0 유령 발화"로 오인하고, 그만큼 기준선이
            // 부풀어 이후 실제 발화 스냅샷을 놓친다 (2026-07-30 스모크에서 롤아웃 2~10 전부 관측).
            InteractFireCount = 0;
            BlockedInteractEdgeCount = 0;
            StaleChunkCount = 0;
            VlmVerificationSuspensionCount = 0;
            VlmVerificationSuspendedSeconds = 0f;
            _vlmVerificationSuspended = false;
            _vlmVerificationStartedAt = -1f;
            ResetInteractionRecoveryState(true);

            var socket = new ClientWebSocket();
            var cancellation = new CancellationTokenSource();
            _socket = socket;
            _cancellation = cancellation;
            try
            {
                await socket.ConnectAsync(new Uri(_serverUrl), cancellation.Token);
            }
            catch (Exception ex)
            {
                bool cancelled = cancellation.IsCancellationRequested ||
                    connectionGeneration != _connectionGeneration;
                if (!cancelled)
                {
                    Debug.LogError($"[VlaInferenceClient] 서버 접속 실패: {_serverUrl} — {ex.Message}");
                }
                if (ReferenceEquals(_socket, socket))
                {
                    _socket = null;
                    _cancellation = null;
                }
                socket.Dispose();
                cancellation.Dispose();
                if (connectionGeneration == _connectionGeneration)
                {
                    IsConnecting = false;
                }
                return;
            }

            // StopInference가 ConnectAsync 대기 중 호출됐거나 더 새 연결이 시작됐다면
            // 이 continuation은 현재 클라이언트 상태를 다시 살려서는 안 된다.
            if (connectionGeneration != _connectionGeneration ||
                !ReferenceEquals(_socket, socket) ||
                !ReferenceEquals(_cancellation, cancellation) ||
                cancellation.IsCancellationRequested ||
                socket.State != WebSocketState.Open)
            {
                socket.Dispose();
                cancellation.Dispose();
                return;
            }

            _activeChunk = null;
            _activeCursor = 0;
            _nextChunk = null;
            _requestInFlight = false;
            _requestGate.Reset();
            ClearLatestObservationFrame();
            while (_receivedMessages.TryDequeue(out _))
            {
            }
            _lastRequestSentTime = -1f;
            _timedOutRequests = 0;
            _chunksSinceLastLog = 0;
            _stalledLogEmitted = false;
            _underflowTicks = 0;
            _stalenessSkippedTicks = 0;
            _prevInteractFiring = false;
            _prevYaw = _movement.transform.eulerAngles.y;
            _prevTickTime = Time.time;
            _nextTickTime = Time.time;

            _movement.DebugControlSuppressed = true;   // 디버그 키보드와의 입력 충돌 방지
            _cameraRig.ExternalPitchControl = true;    // 마우스 pitch 억제 — a3 명령만 카메라를 움직인다

            // 관측 구간 등록 — 배지가 학습 때와 동일하게 확대되어야 한다 (vla_spec §1.1.4)
            ObservationCameraRegistry.Register(_observationCamera);
            IsConnecting = false;
            IsRunning = true;
            _ = ReceiveLoop(socket, cancellation.Token);
            Debug.Log($"[VlaInferenceClient] 추론 시작 — {_serverUrl}, instruction=\"{_instruction}\"");
        }

        /// <summary>추론을 멈추고 접속을 정리한다. AI는 정지 상태로 둔다.</summary>
        public void StopInference()
        {
            if (!IsRunning && !IsConnecting && _socket == null)
            {
                return;
            }

            bool wasRunning = IsRunning;
            ++_connectionGeneration;
            IsRunning = false;
            IsConnecting = false;
            ResumeAfterVlmVerification();
            ResetInteractionRecoveryState(false);
            _movement.SetMoveInput(Vector2.zero);
            _movement.DebugControlSuppressed = false;
            if (_cameraRig != null)
            {
                _cameraRig.ExternalPitchControl = false; // 마우스 pitch 제어권 반환
            }
            if (wasRunning)
            {
                ObservationCameraRegistry.Release(_observationCamera); // 관측 구간 해제
            }

            ClientWebSocket socket = _socket;
            CancellationTokenSource cancellation = _cancellation;
            _socket = null;
            _cancellation = null;

            try
            {
                cancellation?.Cancel();
                socket?.Dispose();
                cancellation?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VlaInferenceClient] 접속 정리 중 예외 (무시): {ex.Message}");
            }
            Debug.Log($"[VlaInferenceClient] 추론 정지 — 언더플로 {_underflowTicks}틱, staleness 스킵 {_stalenessSkippedTicks}틱");
        }

        // ─────────────────────── 틱 소비 (이중 버퍼) ───────────────────────

        /// <summary>한 제어 틱: Active에서 행동 1개를 적용하고, 필요 시 Next로 스왑한다.</summary>
        private void ApplyTick()
        {
            // 도착 즉시 교체 — 낡은 계획을 끝까지 소비하지 않는다 (§2.2 차단항목 #2).
            //
            // 기존 규칙(액티브 소진 후 교체)은 새 청크를 버퍼에 재워두는 동안 그 청크가 늙게 만든다:
            //   요청 → RTT 0.7초 → 도착 → 액티브 소진까지 대기 0.9초 → 스왑 시점에 1.6~2.3초 묵음
            //   → staleness 규칙이 앞 16~23틱을 버려 30틱 중 7~14틱만 쓰였다.
            // 2026-07-29 평가에서 초당 9틱이 폐기됐고, 정책은 약 2초 전 화면 기준으로 조작하고 있었다.
            // 도착 즉시 교체하면 폐기가 RTT분(약 7틱)으로 줄고 늘 가장 신선한 계획을 쓴다.
            if (_swapOnArrival && _nextChunk != null && HasUsableTicks(_nextChunk))
            {
                SwapToNextChunk();
            }

            if (_activeChunk == null || _activeCursor >= _activeChunk.chunk_len)
            {
                if (_nextChunk == null)
                {
                    // 언더플로: 정지 후 보충을 기다린다 (TODO: 감속 램프로 교체 — §4.6)
                    EnterUnderflow();
                    return;
                }

                SwapToNextChunk();

                // 스왑 뒤에도 범위 밖일 수 있다 — staleness 스킵이 청크를 통째로 삼키면
                // 커서가 chunk_len과 같아진다(`SwapToNextChunk`의 skip 상한이 chunk_len이다).
                // 이 상태로 At()을 부르면 ArgumentOutOfRangeException이 터진다(실제 발생).
                if (_activeChunk == null || _activeCursor >= _activeChunk.chunk_len)
                {
                    EnterUnderflow();
                    return;
                }
            }

            // 5채널 계약은 수신 시점(DrainReceivedMessages)에서 이미 전수 검증됐다
            ApplyAction(TeleopActionChunk.At(
                _activeChunk.actions_flat,
                _activeChunk.chunk_len,
                _activeCursor));
            _activeCursor++;
        }

        /// <summary>이동 입력을 0으로 만들고 언더플로 틱을 집계한다 (버퍼가 비었을 때의 유일한 처리).</summary>
        private void EnterUnderflow()
        {
            _movement.SetMoveInput(Vector2.zero);
            _underflowTicks++;
        }

        /// <summary>
        /// in-flight 요청이 응답 없이 방치되는 것을 감지해 재요청을 허용한다.
        ///
        /// `_requestInFlight`는 응답 수신(<see cref="DrainReceivedMessages"/>) 또는 전송 예외에서만
        /// 내려간다. 소켓이 조용히 죽거나 응답이 유실되면 두 경로 모두 발생하지 않아 플래그가 영구히
        /// true로 남고, 새 관측을 절대 보내지 않는 교착이 된다 — 2026-07-30 A/B 시도에서 RTT가
        /// 702ms에 고정된 채 언더플로만 1,560틱까지 쌓이고 서버 접촉이 22분간 0건이었다.
        /// </summary>
        private void WatchdogRequestInFlight()
        {
            if (!_requestInFlight || _lastRequestSentTime < 0f)
            {
                return;
            }

            if (Time.time - _lastRequestSentTime < REQUEST_TIMEOUT_SECONDS)
            {
                return;
            }

            Debug.LogWarning(
                $"[VlaInferenceClient] 요청 응답이 {REQUEST_TIMEOUT_SECONDS}초 넘게 없어 재요청을 허용합니다 " +
                $"(RTT 최근값 {_lastRoundTripMs:F0}ms, 언더플로 누적 {_underflowTicks}틱).");
            _requestInFlight = false;
            _requestGate.Reset();
            _timedOutRequests++;
        }

        /// <summary>
        /// 이 청크가 staleness 스킵을 적용하고도 실행할 틱이 남는지 — 남지 않으면 교체가 손해다
        /// (지금 액티브를 버리고 즉시 언더플로에 빠진다).
        /// </summary>
        private bool HasUsableTicks(ChunkMessage chunk)
        {
            float elapsed = Time.time - chunk.capture_time;
            int skip = Mathf.Clamp(Mathf.FloorToInt(elapsed * _tickHz), 0, chunk.chunk_len);
            return skip < chunk.chunk_len;
        }

        /// <summary>Next 청크를 Active로 올리며, 캡처 후 경과한 틱만큼 앞부분을 스킵한다 (staleness 규칙).</summary>
        private void SwapToNextChunk()
        {
            _activeChunk = _nextChunk;
            _nextChunk = null;

            float elapsed = Time.time - _activeChunk.capture_time;
            int skip = Mathf.Clamp(Mathf.FloorToInt(elapsed * _tickHz), 0, _activeChunk.chunk_len);
            _activeCursor = skip;
            _stalenessSkippedTicks += skip;
        }

        /// <summary>
        /// 행동 5채널을 AI_Movement와 카메라 리그에 적용한다 (schema v3, vla_spec.md §2.1 스케일 규약).
        /// a3(pitch)과 a4(interact)는 서로 다른 실행기로 분기하므로 인덱스를 혼동하면 안 된다.
        /// </summary>
        private void ApplyAction(TeleopAction action)
        {
            // TeleopAction 생성자가 연속 4채널을 [-1,1]로 클램프하고 interact를 0.5 기준 이진화해 둔 상태다
            _movement.SetMoveInput(new Vector2(action.strafe, action.forward));
            _movement.RotateBy(action.yaw * _maxYawSpeedDegPerSec / _tickHz);
            _cameraRig.ApplyPitchDelta(action.pitch * _maxPitchDeltaPerTick);

            // interact(a4)는 상승 에지에서만 1회 발화 — 쿨다운은 통합 진입점(TryInteract)이 담당
            bool firing = action.interact >= 0.5f;
            if (firing && !_prevInteractFiring)
            {
                TryExecuteInteractionEdge();
            }
            _prevInteractFiring = firing;
        }

        private void TryExecuteInteractionEdge()
        {
            VlaFsmInteractionKind interaction = GetPermittedInteraction();

            if (interaction == VlaFsmInteractionKind.Blocked)
            {
                BlockedInteractEdgeCount++;
                return;
            }

            ActionResult result = _movement.TryInteract();
            InteractFireCount++;
            if (result.Success)
            {
                _interactionRecoverySucceeded = true;
            }
        }

        /// <summary>
        /// FSM 단계와 보유 아이템 상태가 허용한 경우에만 공용 TryInteract 경로를 실행한다.
        /// VLA의 a4 미발화를 보완하지만 거리, 조준, 주문 번호 판정은 기존 게임 로직을 그대로 통과한다.
        /// </summary>
        public ActionResult TryExecuteFsmInteractionRecoveryNow()
        {
            if (!_enableFsmInteractionRecovery || _movement == null ||
                GetPermittedInteraction() == VlaFsmInteractionKind.Blocked)
            {
                return ActionResult.Fail(
                    ActionResult.REASON_UNKNOWN_ACTION,
                    "FSM stage does not permit interact recovery");
            }

            if (!_movement.IsHoldingItem)
            {
                _movement.RefreshFirstPersonPickupCandidate();
            }

            InteractionRecoveryAttemptCount++;
            ActionResult result = _movement.TryInteract();
            if (result.Success)
            {
                InteractionRecoverySuccessCount++;
                _interactionRecoverySucceeded = true;
            }
            return result;
        }

        private void TryRecoverMissingInteraction()
        {
            if (!_enableFsmInteractionRecovery || _fsmBridge == null ||
                _movement == null)
            {
                return;
            }

            string stage = _fsmBridge.CurrentStage;
            bool isConfirmedTerminalStage =
                (_fsmBridge.CurrentTask ==
                    FirstPersonFSMTaskStateMachine.TaskKind.Serve &&
                 stage == FirstPersonFSMTaskStateMachine.SERVE_INTERACT) ||
                (_fsmBridge.CurrentTask ==
                    FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray &&
                 stage == FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY);
            if (!isConfirmedTerminalStage ||
                GetPermittedInteraction() == VlaFsmInteractionKind.Blocked)
            {
                return;
            }

            int heldId = _movement.HeldItem != null
                ? _movement.HeldItem.GetInstanceID()
                : 0;
            string signature = $"{(int)_fsmBridge.CurrentTask}|{stage}|{heldId}";
            if (!string.Equals(
                    signature,
                    _interactionRecoverySignature,
                    StringComparison.Ordinal))
            {
                _interactionRecoverySignature = signature;
                _interactionRecoverySucceeded = false;
                _nextInteractionRecoveryAt =
                    Time.time + Mathf.Max(0.1f, _fsmInteractionRecoveryDelay);
                return;
            }

            if (_interactionRecoverySucceeded)
            {
                return;
            }

            if (Time.time < _nextInteractionRecoveryAt)
            {
                return;
            }

            _nextInteractionRecoveryAt =
                Time.time + Mathf.Max(0.1f, _fsmInteractionRetryInterval);
            TryExecuteFsmInteractionRecoveryNow();
        }

        private VlaFsmInteractionKind GetPermittedInteraction()
        {
            PickupableItem heldItem = _movement != null && _movement.IsHoldingItem
                ? _movement.HeldItem
                : null;
            ServingTray heldTray = heldItem != null
                ? heldItem.GetComponent<ServingTray>()
                : null;
            return _fsmBridge == null
                ? VlaFsmInteractionKind.Blocked
                : VlaFsmInteractionPolicy.Decide(
                    _fsmBridge.CurrentTask,
                    _fsmBridge.CurrentStage,
                    heldItem != null,
                    heldTray != null,
                    heldTray != null && heldTray.HasLoadedItems);
        }

        private void ResetInteractionRecoveryState(bool resetCounters)
        {
            _interactionRecoverySignature = string.Empty;
            _interactionRecoverySucceeded = false;
            _nextInteractionRecoveryAt =
                Time.time + Mathf.Max(0.1f, _fsmInteractionRecoveryDelay);
            if (resetCounters)
            {
                InteractionRecoveryAttemptCount = 0;
                InteractionRecoverySuccessCount = 0;
            }
        }

        // ─────────────────────── 관측 전송/수신 ───────────────────────

        /// <summary>보충이 필요하고 in-flight 요청이 없으면 현재 관측을 캡처해 전송한다.</summary>
        private void TryRequestObservation()
        {
            if (_requestInFlight || _nextChunk != null)
            {
                return;
            }

            ClientWebSocket socket = _socket;
            CancellationTokenSource cancellation = _cancellation;
            if (socket == null || socket.State != WebSocketState.Open ||
                cancellation == null || cancellation.IsCancellationRequested)
            {
                _requestInFlight = false;
                return;
            }

            // 도착 즉시 교체 모드에서는 **항상 요청 1건을 띄워둔다**(파이프라인). 버퍼 잔여를 보고
            // 미루면 그만큼 다음 계획이 늦게 도착해, 도착 시점에 이미 낡아 있다.
            if (!_swapOnArrival)
            {
                int remaining = _activeChunk != null ? _activeChunk.chunk_len - _activeCursor : 0;
                if (_activeChunk != null && remaining > _refillThreshold)
                {
                    return;
                }
            }

            if (_frameCapture == null)
            {
                _frameCapture = new ObservationFrameCapture(_captureWidth, _captureHeight);
            }

            // 5차원 상태 (schema v3) — 레코더(TeleopEpisodeRecorder.CaptureObservation)와 동일한
            // 원시 물리 단위로 만든다. 정규화는 X-VLA 전처리기의 Normalizer가 데이터셋 통계로 수행하므로
            // 여기서 미리 나누면 이중 정규화가 되어 학습 분포와 어긋난다.
            Transform aiTransform = _movement.transform;
            float now = Time.time;
            float dt = Mathf.Max(now - _prevTickTime, 1e-4f);

            // 명령값이 아닌 CharacterController의 실현 속도를 쓴다 — 충돌·감속이 그대로 반영된다
            Vector3 localVelocity = aiTransform.InverseTransformDirection(_characterController.velocity);
            float currentYaw = aiTransform.eulerAngles.y;
            var state = new[]
            {
                localVelocity.z,                                     // local_forward_velocity (m/s)
                localVelocity.x,                                     // local_strafe_velocity  (m/s)
                Mathf.DeltaAngle(_prevYaw, currentYaw) / dt,         // yaw_angular_velocity   (deg/s)
                _movement.IsHoldingItem ? 1f : 0f,                   // hand_occupied          (0|1)

                // 현재 600편 schema v3 녹화와 AICameraRig 모두 양수=위다.
                // 레코더가 저장한 값을 그대로 보내야 학습 상태 분포와 일치한다.
                _cameraRig.PitchDegrees,                             // camera_pitch           (deg, 양수=위)
            };
            _prevYaw = currentYaw;
            _prevTickTime = now;

            int observationId = _nextObsId++;
            byte[] observationJpeg =
                _frameCapture.CaptureJpg(_observationCamera, _jpgQuality);
            _latestObservationJpeg = observationJpeg;
            _latestObservationId = observationId;
            _latestObservationCaptureTime = now;
            _latestObservationInstruction = _instruction;
            var message = new ObsMessage
            {
                obs_id = observationId,
                capture_time = now,
                image_jpg_b64 = Convert.ToBase64String(observationJpeg),
                state = state,
                instruction = _instruction,
            };

            _requestGate.BeginRequest(observationId);
            _requestInFlight = true;
            _lastRequestSentTime = Time.time;   // 방치 감지 기준점 (WatchdogRequestInFlight)
            _ = SendAsync(
                socket,
                cancellation.Token,
                JsonUtility.ToJson(message),
                observationId);
        }

        private void ClearLatestObservationFrame()
        {
            _latestObservationJpeg = null;
            _latestObservationId = -1;
            _latestObservationCaptureTime = 0f;
            _latestObservationInstruction = string.Empty;
        }

        private async Task SendAsync(
            ClientWebSocket socket,
            CancellationToken cancellationToken,
            string json,
            int observationId)
        {
            try
            {
                byte[] payload = Encoding.UTF8.GetBytes(json);
                await socket.SendAsync(
                    new ArraySegment<byte>(payload),
                    WebSocketMessageType.Text,
                    true,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                if (IsRunning && ReferenceEquals(_socket, socket))
                {
                    Debug.LogError($"[VlaInferenceClient] 전송 실패: {ex.Message}");
                }
                if (_requestGate.TryCancel(observationId))
                {
                    _requestInFlight = false;
                }
            }
        }

        /// <summary>백그라운드 수신 루프 — 완성된 메시지를 큐에 넣고 메인 스레드(Update)가 소비한다.</summary>
        private async Task ReceiveLoop(
            ClientWebSocket socket,
            CancellationToken cancellationToken)
        {
            var buffer = new byte[1 << 20];
            try
            {
                while (socket.State == WebSocketState.Open &&
                       !cancellationToken.IsCancellationRequested)
                {
                    using (var stream = new MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await socket.ReceiveAsync(
                                new ArraySegment<byte>(buffer),
                                cancellationToken);
                            stream.Write(buffer, 0, result.Count);
                        }
                        while (!result.EndOfMessage);

                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            break;
                        }
                        _receivedMessages.Enqueue(Encoding.UTF8.GetString(stream.ToArray()));
                    }
                }
            }
            catch (Exception ex)
            {
                if (IsRunning && ReferenceEquals(_socket, socket))
                {
                    Debug.LogError($"[VlaInferenceClient] 수신 루프 종료: {ex.Message}");
                }
            }
        }

        /// <summary>수신 큐를 비우며 청크를 Next 슬롯에 올린다 (메인 스레드 전용).</summary>
        private void DrainReceivedMessages()
        {
            while (_receivedMessages.TryDequeue(out string json))
            {
                ChunkMessage chunk;
                try
                {
                    chunk = JsonUtility.FromJson<ChunkMessage>(json);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[VlaInferenceClient] 청크 파싱 실패 (폐기): {ex.Message}");
                    continue;
                }

                if (chunk == null || chunk.type != "chunk")
                {
                    Debug.LogWarning("[VlaInferenceClient] chunk 타입이 아닌 메시지 수신 (폐기)");
                    continue;
                }

                if (!_requestGate.IsCurrent(chunk.obs_id))
                {
                    StaleChunkCount++;
                    continue;
                }

                // 5채널 계약 위반은 부분 수용하지 않고 청크 전체를 버린다 —
                // 길이가 5의 배수가 아니면 pitch/interact가 밀려 해석될 수 있다
                if (!TeleopActionChunk.TryValidate(
                        chunk.actions_flat,
                        chunk.chunk_len,
                        chunk.action_dim,
                        out string chunkError))
                {
                    Debug.LogWarning($"[VlaInferenceClient] 규약에 어긋난 청크 수신 (폐기): {chunkError}");
                    continue;
                }

                _lastRoundTripMs = (Time.time - chunk.capture_time) * 1000f;
                _nextChunk = chunk;
                _requestGate.TryComplete(chunk.obs_id);
                _requestInFlight = false;
                _chunksSinceLastLog++;   // 정지 구간 판정용 (LogStatsPeriodically)
            }
        }

        private void LogStatsPeriodically()
        {
            if (Time.time < _nextStatsLogTime)
            {
                return;
            }
            _nextStatsLogTime = Time.time + _statsLogInterval;

            // 청크가 한 건도 오지 않는 구간은 **한 번만** 알리고 이후 침묵한다.
            // 배치 평가 중 이 로그가 5초마다 쌓여 Unity 콘솔 버퍼를 채우고 `[EvalBatch]` 진단
            // 라인을 밀어낸 적이 있다 (2026-07-30 — 롤아웃별 결과가 소실돼 추적이 불가능해졌다).
            // 언더플로 틱 수로 중복을 판정하면 안 된다 — 정지 중에는 그 값이 계속 증가하므로
            // 정작 도배가 필요 없는 구간에서 걸러지지 않는다.
            bool stalled = _chunksSinceLastLog == 0;
            if (stalled && _stalledLogEmitted)
            {
                return;
            }
            _stalledLogEmitted = stalled;
            _chunksSinceLastLog = 0;

            int remaining = _activeChunk != null ? _activeChunk.chunk_len - _activeCursor : 0;
            Debug.Log($"[VlaInferenceClient] RTT {_lastRoundTripMs:F0}ms | 버퍼 잔여 {remaining}틱 | " +
                      $"언더플로 누적 {_underflowTicks}틱 | staleness 스킵 누적 {_stalenessSkippedTicks}틱 | " +
                      $"요청 타임아웃 {_timedOutRequests}회");
        }
    }
}
