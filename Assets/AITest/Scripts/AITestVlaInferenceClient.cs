using AI.Teleop;
using AI.Teleop.Core;
using Scripts;
using Scripts.VLA;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AITest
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
    public class AITestVlaInferenceClient : MonoBehaviour
    {
        [Header("연결 (씬에서 배선)")]
        [SerializeField] private AI_Movement _movement;
        [SerializeField] private UnityEngine.Camera _observationCamera;
        [SerializeField] private TeleopFirstPersonCameraRig _cameraRig;
        [SerializeField] private TeleopActionApplier _actionApplier;
        [SerializeField] private TeleopInputOwnership _inputOwnership;
        [SerializeField] private TeleopCameraOwnership _cameraOwnership;
        [SerializeField] private TeleopEpisodeRecorder _recorder;

        [Header("AI 테스트 관전 모드")]
        [Tooltip("켜면 화면과 플레이어 입력은 주방장에게 남기고, AI 관측 카메라는 모델 입력용으로만 렌더합니다.")]
        [SerializeField] private bool _keepPlayerViewAndControl = true;

        [Header("서버")]
        [Tooltip("추론 서버 WebSocket 주소 (vla_server/serve_xvla.py)")]
        [SerializeField] private string _serverUrl = "ws://127.0.0.1:8765/infer";

        [Header("규격 (vla_spec.md — 레코더와 동일값 유지)")]
        [SerializeField] private float _tickHz = 10f;
        [SerializeField] private int _captureWidth = 512;
        [SerializeField] private int _captureHeight = 288;

        [Range(1, 100)]
        [SerializeField] private int _jpgQuality = 85;

        [Header("추론 설정")]
        [Tooltip("서브태스크 지시문 (vla_spec.md §3 화이트리스트 문형 — 추후 Qwen 출력으로 대체)")]
        [SerializeField] private string _instruction = "serve customer 1 VISUAL_HINT=unavailable";

        [Tooltip("Active 잔여 틱이 이 값 이하로 떨어지면 새 관측을 전송한다 (청크 32 기준 절반 제안)")]
        [SerializeField] private int _refillThreshold = 16;

        [Tooltip("청크가 도착하는 즉시 교체한다(권장). 끄면 액티브 소진 후 교체 — 낡은 계획을 끝까지 쓴다.")]
        [SerializeField] private bool _swapOnArrival = true;

        [Tooltip("추론 시작/정지 토글 키. ServeMode에서는 Bootstrap이 T키와 목표 주문 번호를 함께 관리한다.")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.None;

        [Tooltip("계측 로그 출력 주기(초)")]
        [SerializeField] private float _statsLogInterval = 5f;

        /// <summary>추론 구동 중 여부.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>로컬 WebSocket 서버에 접속 중인지 여부.</summary>
        public bool IsConnecting { get; private set; }

        /// <summary>ServeMode 운영 UI에 표시할 현재 상태.</summary>
        public string StatusMessage { get; private set; } = "AI: 대기";

        /// <summary>a4(interact)가 상승 에지로 발화한 누적 횟수 — 평가 계측용(§5.4.2).</summary>
        public int InteractFireCount { get; private set; }

        /// <summary>
        /// 직전 틱에 적용한 a4 원값(sigmoid 후 확률, 0~1). 발화 임계는 0.5다.
        ///
        /// 진단 목적: 2026-08-01 평가에서 손님 2.5m 안 발화가 20회 롤아웃 전부 0회였는데,
        /// 그 원인이 "확신이 임계에 못 미침"인지 "어디서나 포화"인지 구분할 수단이 없었다.
        /// 발화 횟수만으로는 임계를 넘지 못한 근접 시도가 통째로 보이지 않는다.
        /// </summary>
        public float LastInteractProbability { get; private set; }

        /// <summary>행동을 적용한 누적 틱 수 — 평가 러너가 프레임 루프에서 새 틱만 표집하는 데 쓴다.</summary>
        public int AppliedTickCount { get; private set; }

        /// <summary>직전 틱의 a2(yaw) 원값. 부호 규약은 **양수 = 오른쪽(시계 방향)** 이다.</summary>
        public float LastYawAction { get; private set; }

        /// <summary>직전 틱의 a0(forward) 원값. 양수 = 전진.</summary>
        public float LastForwardAction { get; private set; }

        /// <summary>
        /// 낡아서 버린 틱 누적 수. 청크는 관측 시각 기준으로 만들어지므로, 왕복 지연만큼의
        /// 앞부분은 이미 지난 시각이라 건너뛴다. 이 값이 크면 정책이 **과거 화면을 보고**
        /// 조작하는 셈이라, 목표를 지나치거나 근접 정렬이 흔들리는 원인이 된다.
        /// 지금까지 콘솔 로그에만 남아 평가 리포트에서 추적할 수 없었다.
        /// </summary>
        public int StalenessSkippedTicks => _stalenessSkippedTicks;

        /// <summary>버퍼가 비어 행동을 적용하지 못한 틱 누적 수. 서버가 못 따라올 때 늘어난다.</summary>
        public int UnderflowTicks => _underflowTicks;

        /// <summary>정책에 전달되는 서브태스크 지시문 (vla_spec §3 화이트리스트 문형).</summary>
        public string Instruction => _instruction;
        public string ServerUrl => _serverUrl;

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
        /// 구동 중 호출하면 **다음 관측 전송분부터** 반영된다(이미 보낸 관측의 응답에는 영향 없음).
        /// </remarks>
        /// <returns>교체에 성공하면 true, 빈 값이라 거부하면 false.</returns>
        public bool TrySetInstruction(string instruction)
        {
            if (string.IsNullOrWhiteSpace(instruction))
            {
                Debug.LogWarning("[VlaInferenceClient] 빈 지시문은 무시합니다.", this);
                return false;
            }

            _instruction = instruction.Trim();
            return true;
        }

        /// <summary>
        /// ServeMode가 이미 검증해 둔 공용 텔레옵 제어 경로를 VLA 클라이언트에 연결한다.
        /// VLA가 AI_Movement를 직접 우회하지 않고 사람 녹화·리플레이와 같은 상호작용 규칙을 쓰게 한다.
        /// </summary>
        public void Configure(
            AI_Movement movement,
            UnityEngine.Camera observationCamera,
            TeleopFirstPersonCameraRig cameraRig,
            TeleopActionApplier actionApplier,
            TeleopInputOwnership inputOwnership,
            TeleopCameraOwnership cameraOwnership,
            TeleopEpisodeRecorder recorder)
        {
            _movement = movement;
            _observationCamera = observationCamera;
            _cameraRig = cameraRig;
            _actionApplier = actionApplier;
            _inputOwnership = inputOwnership;
            _cameraOwnership = cameraOwnership;
            _recorder = recorder;
            enabled = true;
        }

        // ─── 통신 ───
        private ClientWebSocket _socket;
        private CancellationTokenSource _cancellation;
        private readonly ConcurrentQueue<string> _receivedMessages = new ConcurrentQueue<string>();
        private bool _requestInFlight;
        private int _nextObsId;

        // ─── 이중 버퍼 ───
        private ChunkMessage _activeChunk;
        private int _activeCursor;
        private ChunkMessage _nextChunk;

        // ─── 틱 상태 ───
        private float _nextTickTime;
        private float _prevYaw;
        private float _prevTickTime;
        // ─── 캐싱된 참조 (Update에서 GetComponent 금지 — 팀 룰 3-1) ───
        private CharacterController _characterController;
        private bool _observationRegistered;
        private bool _controlAcquired;
        private bool _spectatorIsolationActive;
        private bool _aiDebugSuppressedBefore;
        private bool _observationRigEnabledBefore;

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
        private bool _debugFrameSaved;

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
            if (_movement == null || _observationCamera == null ||
                _cameraRig == null || _actionApplier == null ||
                _inputOwnership == null || _cameraOwnership == null ||
                _recorder == null)
            {
                Debug.LogError(
                    "[VlaInferenceClient] ServeMode 공용 텔레옵 제어 경로의 배선이 비어 있어 비활성화합니다.",
                    this);
                StatusMessage = "AI: 씬 배선 오류";
                enabled = false;
                return;
            }

            if (!Mathf.Approximately(_actionApplier.ControlHz, _tickHz))
            {
                Debug.LogError(
                    $"[VlaInferenceClient] 제어 주파수가 서로 다릅니다: " +
                    $"client={_tickHz}Hz, applier={_actionApplier.ControlHz}Hz.",
                    this);
                StatusMessage = "AI: 제어 주파수 불일치";
                enabled = false;
                return;
            }

            // 레코더와 동일하게 CharacterController.velocity로 상태를 만든다 (충돌·감속이 반영된 실현 속도)
            _characterController = _movement.GetComponent<CharacterController>();
            if (_characterController == null)
            {
                Debug.LogError("[VlaInferenceClient] AI_Movement에 CharacterController가 없습니다. 비활성화합니다.", this);
                StatusMessage = "AI: CharacterController 없음";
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
            StatusMessage = "AI: 로컬 서버 연결 중";

            // 발화 카운터는 **await 전에** 리셋한다. 이 메서드는 async라 아래 접속 대기 동안
            // 호출자(평가 러너)의 코루틴이 먼저 돌기 시작하는데, 리셋이 접속 뒤에 있으면 러너가
            // 직전 롤아웃의 잔여 카운트를 읽어 "t=0.0 유령 발화"로 오인하고, 그만큼 기준선이
            // 부풀어 이후 실제 발화 스냅샷을 놓친다 (2026-07-30 스모크에서 롤아웃 2~10 전부 관측).
            InteractFireCount = 0;
            LastInteractProbability = 0f;
            LastYawAction = 0f;
            LastForwardAction = 0f;
            AppliedTickCount = 0;

            _socket = new ClientWebSocket();
            _cancellation = new CancellationTokenSource();
            try
            {
                await _socket.ConnectAsync(new Uri(_serverUrl), _cancellation.Token);
            }
            catch (Exception ex)
            {
                bool cancelled = _cancellation != null && _cancellation.IsCancellationRequested;
                if (!cancelled)
                {
                    Debug.LogError($"[VlaInferenceClient] 서버 접속 실패: {_serverUrl} — {ex.Message}");
                }
                DisposeSocket();
                IsConnecting = false;
                StatusMessage = cancelled ? "AI: 대기" : "AI: 로컬 서버 연결 실패";
                return;
            }

            if (!TryAcquireControl(out string controlError))
            {
                Debug.LogError($"[VlaInferenceClient] ServeMode 제어권 획득 실패: {controlError}", this);
                DisposeSocket();
                IsConnecting = false;
                StatusMessage = "AI: 제어권 획득 실패";
                return;
            }

            _activeChunk = null;
            _activeCursor = 0;
            _nextChunk = null;
            _requestInFlight = false;
            _lastRequestSentTime = -1f;
            _timedOutRequests = 0;
            _chunksSinceLastLog = 0;
            _stalledLogEmitted = false;
            _underflowTicks = 0;
            _stalenessSkippedTicks = 0;
            _prevYaw = _movement.transform.eulerAngles.y;
            _prevTickTime = Time.time;
            _nextTickTime = Time.time;

            // 관측 구간 등록 — 배지가 학습 때와 동일하게 확대되어야 한다 (vla_spec §1.1.4)
            ObservationCameraRegistry.Register(_observationCamera);
            _observationRegistered = true;
            IsConnecting = false;
            IsRunning = true;
            StatusMessage = "AI: 추론 실행 중";
            _ = ReceiveLoop(); // 백그라운드 수신 — 메인 스레드는 대기하지 않는다
            Debug.Log($"[VlaInferenceClient] 추론 시작 — {_serverUrl}, instruction=\"{_instruction}\"");
        }

        /// <summary>추론을 멈추고 접속을 정리한다. AI는 정지 상태로 둔다.</summary>
        public void StopInference()
        {
            if (!IsRunning && !IsConnecting && _socket == null)
            {
                return;
            }

            IsConnecting = false;
            IsRunning = false;
            if (_controlAcquired)
            {
                _actionApplier.EndControl();
                if (_spectatorIsolationActive)
                {
                    RestoreSpectatorIsolation();
                }
                else
                {
                    _cameraOwnership.Restore();
                    _inputOwnership.Restore();
                }
                _recorder.ReleaseExternalControl(this);
                _controlAcquired = false;
            }
            if (_observationRegistered)
            {
                ObservationCameraRegistry.Release(_observationCamera);
                _observationRegistered = false;
            }

            try
            {
                _cancellation?.Cancel();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VlaInferenceClient] 접속 정리 중 예외 (무시): {ex.Message}");
            }
            DisposeSocket();
            StatusMessage = "AI: 대기";
            Debug.Log($"[VlaInferenceClient] 추론 정지 — 언더플로 {_underflowTicks}틱, staleness 스킵 {_stalenessSkippedTicks}틱");
        }

        private bool TryAcquireControl(out string error)
        {
            if (!_recorder.TryAcquireExternalControl(this, out error))
            {
                return false;
            }

            if (_keepPlayerViewAndControl)
            {
                // 공용 TeleopInputOwnership/TeleopCameraOwnership은 녹화자가 AI를 직접 조작할 때
                // 플레이어 카메라와 입력을 끄는 구성이다. AIModelTest에서는 플레이어가 주방장으로
                // 남아 AI 직원을 관전해야 하므로, AI의 디버그 입력만 차단하고 숨은 관측 rig만 켠다.
                _aiDebugSuppressedBefore = _movement.DebugControlSuppressed;
                _observationRigEnabledBefore = _cameraRig.enabled;
                _movement.DebugControlSuppressed = true;
                _cameraRig.enabled = true;
                _cameraRig.SnapToAnchor();
                _spectatorIsolationActive = true;

                if (!_actionApplier.TryBeginControl(out error))
                {
                    RestoreSpectatorIsolation();
                    _recorder.ReleaseExternalControl(this);
                    return false;
                }

                _controlAcquired = true;
                return true;
            }

            if (!_inputOwnership.TryAcquire(out error))
            {
                _recorder.ReleaseExternalControl(this);
                return false;
            }

            if (!_cameraOwnership.TryAcquire(out error))
            {
                _inputOwnership.Restore();
                _recorder.ReleaseExternalControl(this);
                return false;
            }

            if (!_actionApplier.TryBeginControl(out error))
            {
                _cameraOwnership.Restore();
                _inputOwnership.Restore();
                _recorder.ReleaseExternalControl(this);
                return false;
            }

            _controlAcquired = true;
            return true;
        }

        private void RestoreSpectatorIsolation()
        {
            if (!_spectatorIsolationActive)
            {
                return;
            }

            _spectatorIsolationActive = false;
            if (_movement != null)
            {
                _movement.DebugControlSuppressed = _aiDebugSuppressedBefore;
            }
            if (_cameraRig != null)
            {
                _cameraRig.enabled = _observationRigEnabledBefore;
            }
        }

        private void DisposeSocket()
        {
            try
            {
                _socket?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VlaInferenceClient] 소켓 폐기 중 예외 (무시): {ex.Message}", this);
            }
            _socket = null;
            _cancellation?.Dispose();
            _cancellation = null;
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
            if (_actionApplier != null && _actionApplier.IsControlActive)
            {
                _actionApplier.Apply(
                    TeleopAction.Zero,
                    Time.realtimeSinceStartupAsDouble,
                    out _);
            }
            else
            {
                _movement.SetMoveInput(Vector2.zero);
            }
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
            // 진단 계측 — 실행기에 넘기기 전에 원값을 남긴다. 0.5 임계를 넘지 못한 시도는
            // `InteractFireCount`에 흔적이 남지 않으므로, 여기서 잡지 않으면 영영 관측할 수 없다.
            LastInteractProbability = action.interact;
            LastYawAction = action.yaw;
            LastForwardAction = action.forward;
            AppliedTickCount++;

            TeleopInteractionResult interaction = _actionApplier.Apply(
                action,
                Time.realtimeSinceStartupAsDouble,
                out _);
            if (interaction.fired)
            {
                InteractFireCount++;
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

                // 현재 600편 schema v3 녹화와 TeleopFirstPersonCameraRig 모두 양수=위다.
                _cameraRig.PitchDegrees,                             // camera_pitch           (deg, 양수=위)
            };
            _prevYaw = currentYaw;
            _prevTickTime = now;

            byte[] imageBytes = _frameCapture.CaptureJpg(_observationCamera, _jpgQuality);
            SaveDebugFrameOnce(imageBytes);

            var message = new ObsMessage
            {
                obs_id = _nextObsId++,
                capture_time = now,
                image_jpg_b64 = Convert.ToBase64String(imageBytes),
                state = state,
                instruction = _instruction,
            };

            _requestInFlight = true;
            _lastRequestSentTime = Time.time;   // 방치 감지 기준점 (WatchdogRequestInFlight)
            _ = SendAsync(JsonUtility.ToJson(message));
        }

        /// <summary>
        /// 학습 RGB와 추론 JPEG의 상하 방향·카메라 배선을 육안 대조할 수 있도록
        /// 플레이 세션의 첫 관측 한 장만 프로젝트 Logs에 남긴다. 모델 입력과 같은 바이트다.
        /// </summary>
        private void SaveDebugFrameOnce(byte[] imageBytes)
        {
            if (_debugFrameSaved || imageBytes == null || imageBytes.Length == 0)
            {
                return;
            }
            _debugFrameSaved = true;

            try
            {
                string directory = Path.GetFullPath(
                    Path.Combine(Application.dataPath, "..", "Logs", "VlaEvaluation"));
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, "latest_observation.jpg"), imageBytes);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[VlaInferenceClient] 디버그 관측 저장 실패(추론은 계속): {exception.Message}");
            }
        }

        private async Task SendAsync(string json)
        {
            try
            {
                byte[] payload = Encoding.UTF8.GetBytes(json);
                await _socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, _cancellation.Token);
            }
            catch (Exception ex)
            {
                if (IsRunning)
                {
                    Debug.LogError($"[VlaInferenceClient] 전송 실패: {ex.Message}");
                }
                _requestInFlight = false;
            }
        }

        /// <summary>백그라운드 수신 루프 — 완성된 메시지를 큐에 넣고 메인 스레드(Update)가 소비한다.</summary>
        private async Task ReceiveLoop()
        {
            var buffer = new byte[1 << 20];
            try
            {
                while (_socket != null && _socket.State == WebSocketState.Open && !_cancellation.IsCancellationRequested)
                {
                    using (var stream = new MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), _cancellation.Token);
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
                if (IsRunning)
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
