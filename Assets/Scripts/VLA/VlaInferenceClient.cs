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
    /// <summary>VLA interact 상승 에지 한 번의 런타임 감사 정보다.</summary>
    public readonly struct InteractionAuditEvent
    {
        public readonly int FireIndex;
        public readonly string AuditGroup;
        public readonly string Stage;
        public readonly bool HeldTray;
        public readonly string HeldItemName;
        public readonly bool ActionSucceeded;
        public readonly string FailureReason;
        public readonly string Detail;
        public readonly Vector3 ActorPosition;
        public readonly float TargetDistanceMeters;

        public InteractionAuditEvent(
            int fireIndex,
            string auditGroup,
            string stage,
            bool heldTray,
            string heldItemName,
            ActionResult result,
            Vector3 actorPosition,
            float targetDistanceMeters)
        {
            FireIndex = fireIndex;
            AuditGroup = auditGroup;
            Stage = stage;
            HeldTray = heldTray;
            HeldItemName = heldItemName ?? string.Empty;
            ActionSucceeded = result.Success;
            FailureReason = result.FailReason ?? string.Empty;
            Detail = result.Detail ?? string.Empty;
            ActorPosition = actorPosition;
            TargetDistanceMeters = targetDistanceMeters;
        }
    }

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
        [SerializeField] private string _serverUrl = "ws://127.0.0.1:8765/infer";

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
        [SerializeField] private string _instruction = "serve customer 1";

        [Tooltip("Active 잔여 틱이 이 값 이하로 떨어지면 새 관측을 전송한다 (청크 32 기준 절반 제안)")]
        [SerializeField] private int _refillThreshold = 16;

        [Tooltip("청크가 도착하는 즉시 교체한다(권장). 끄면 액티브 소진 후 교체 — 낡은 계획을 끝까지 쓴다.")]
        [SerializeField] private bool _swapOnArrival = true;

        [Tooltip("추론 시작/정지 토글 키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.T;

        [Tooltip("계측 로그 출력 주기(초)")]
        [SerializeField] private float _statsLogInterval = 5f;

        /// <summary>추론 구동 중 여부.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>
        /// 켜면 추론·수신은 그대로 돌면서 **행동 적용만 건너뛴다** — 자세가 그대로 유지된다.
        ///
        /// 쓰임(2026-08-07): VLM이 첫 판정을 내리는 데 0.86~2.1초가 걸리는데, 그동안 정책은
        /// `SEARCH_CUSTOMER + TARGET_UNCLEAR`("아직 못 찾았으니 계속 찾아라")를 듣고 움직인다.
        /// 그 결과 핸드오프가 잡아준 구도(배지가 화면 중앙에 오는 자세)가 판정이 도착하기 전에
        /// 무너져, VLM은 손님 등 뒤나 벽을 찍은 프레임을 보고 판정하게 된다(관측 프레임 실물 확인).
        /// 판정이 올 때까지 자세를 얼려두면 VLM이 좋은 프레임을 보고, 정책도 처음부터
        /// `SERVE + TARGET_CONFIRMED` 상태에서 시작해 학습 분포와 맞는다.
        ///
        /// 기본값 false — 켜는 쪽이 명시적으로 책임진다. 기존 호출자의 동작은 바뀌지 않는다.
        /// 대기 중 쌓인 청크는 지시문이 바뀌는 순간 클라이언트가 폐기하므로 낡은 계획이 새지 않는다.
        /// </summary>
        public bool ActionsSuspended { get; set; }

        /// <summary>a4(interact)가 상승 에지로 발화한 누적 횟수 — 평가 계측용(§5.4.2).</summary>
        public int InteractFireCount { get; private set; }

        /// <summary>감사 테스트가 회차별 발화 상태를 수집하는 이벤트다.</summary>
        public event Action<InteractionAuditEvent> InteractionAudited;

        /// <summary>현재 감사 회차의 그룹명이다. 감사 러너가 설정하며 일반 실행에서는 비어 있다.</summary>
        public string AuditGroup { get; set; } = string.Empty;

        /// <summary>현재 감사 대상 위치다. 유효하지 않으면 거리를 -1로 기록한다.</summary>
        public Vector3 AuditTargetPosition { get; set; }

        /// <summary>감사 대상 위치가 설정됐는지 나타낸다.</summary>
        public bool HasAuditTarget { get; set; }

        /// <summary>
        /// 타깃 탐색 단계에서 VLA의 이동·회전만 적용하고 interact는 잠근다.
        /// 화면 중앙에 타깃을 맞춘 뒤 NavMesh 보정 이동으로 넘길 때 사용한다.
        /// </summary>
        public bool InteractionsSuspended { get; set; }

        /// <summary>
        /// interact 상승 에지 기억값을 다음 틱에 저장할지 판정한다.
        /// 상호작용이 차단된 동안에는 입력이 계속 1이어도 에지를 기억하지 않아,
        /// 차단 해제 시 같은 입력을 새 발화로 재생성할 수 있게 한다.
        /// </summary>
        /// <param name="interactionsSuspended">현재 interact 실행이 차단됐는지 여부.</param>
        /// <param name="firing">현재 정책의 interact 입력이 상승 상태인지 여부.</param>
        /// <returns>다음 틱에 기억할 interact 상태.</returns>
        public static bool ShouldLatchInteractFiring(
            bool interactionsSuspended,
            bool firing)
        {
            return !interactionsSuspended && firing;
        }

        /// <summary>정책에 전달되는 서브태스크 지시문 (vla_spec §3 화이트리스트 문형).</summary>
        public string Instruction => _instruction;

        /// <summary>
        /// 서빙 트레이 픽업 단계에서 사용할 전진 통로의 목표 위치와 정지 거리를 설정한다.
        /// </summary>
        /// <param name="targetPosition">초기 트레이 정렬 시 조회한 트레이 목표 위치.</param>
        /// <param name="stopDistanceMeters">이 거리 안에서 연속 이동을 정지할 기준 거리.</param>
        public void ConfigurePickupMotionConstraint(
            Vector3 targetPosition,
            float stopDistanceMeters)
        {
            _pickupMotionTargetPosition = targetPosition;
            _pickupMotionStopDistanceMeters = Mathf.Max(0f, stopDistanceMeters);
            _pickupMotionConstraintEnabled = true;
        }

        /// <summary>새 평가 런을 시작할 때 픽업 단계 전용 이동 제약을 초기화한다.</summary>
        public void ClearPickupMotionConstraint()
        {
            _pickupMotionConstraintEnabled = false;
            _pickupMotionTargetPosition = Vector3.zero;
            _pickupMotionStopDistanceMeters = 0f;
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

            string normalized = instruction.Trim();
            if (string.Equals(_instruction, normalized, StringComparison.Ordinal))
            {
                return true;
            }

            _instruction = normalized;
            _orderMonitorPitchDiagnosticCount = 0;
            _pickupActionDiagnosticCount = 0;
            if (IsRunning)
            {
                // FSM 단계가 바뀌었는데 이전 단계에서 받은 행동을 계속 실행하면 VLM의 결정이
                // 실제 제어에 반영되기 전에 낡은 접근/상호작용이 발화한다. 이미 보낸 요청은
                // 취소할 수 없으므로 그 obs_id까지 폐기하고, 새 지시문의 관측부터 다시 채운다.
                _minimumAcceptedObsId = _nextObsId;
                _activeChunk = null;
                _activeCursor = 0;
                _nextChunk = null;
                _prevInteractFiring = false;
                _movement?.SetMoveInput(Vector2.zero);
            }
            return true;
        }

        /// <summary>
        /// 씬 프리팹을 런타임에 조립하는 MAPS 경로가 현재 AI 직원과 관측 카메라를 연결한다.
        /// Start 이전에만 허용해 ServeMode 평가에서 인스펙터 배선 계약이 바뀌지 않도록 한다.
        /// </summary>
        /// <param name="movement">VLA 행동을 적용할 AI 직원 이동기.</param>
        /// <param name="observationCamera">학습 규격 프레임을 캡처할 AICamera.</param>
        /// <returns>배선에 성공하면 true, 이미 실행 중이거나 참조가 비어 있으면 false.</returns>
        public bool ConfigureRuntimeBindings(
            AI_Movement movement,
            UnityEngine.Camera observationCamera)
        {
            if (IsRunning || movement == null || observationCamera == null)
            {
                return false;
            }

            _movement = movement;
            _observationCamera = observationCamera;
            return true;
        }

        // ─── 통신 ───
        private ClientWebSocket _socket;
        private CancellationTokenSource _cancellation;
        private readonly ConcurrentQueue<string> _receivedMessages = new ConcurrentQueue<string>();
        private bool _requestInFlight;
        private int _nextObsId;
        private int _inFlightObsId = -1;
        private int _minimumAcceptedObsId;

        // ─── 이중 버퍼 ───
        private ChunkMessage _activeChunk;
        private int _activeCursor;
        private ChunkMessage _nextChunk;

        // ─── 틱 상태 ───
        private float _nextTickTime;
        private float _prevYaw;
        private float _prevTickTime;
        private bool _prevInteractFiring;

        // ─── 캐싱된 참조 (Update에서 GetComponent 금지 — 팀 룰 3-1) ───
        private AICameraRig _cameraRig;
        private CharacterController _characterController;
        private VlaInferenceFSMInstructionBridge _fsmBridge;
        private bool _pickupMotionConstraintEnabled;
        private Vector3 _pickupMotionTargetPosition;
        private float _pickupMotionStopDistanceMeters;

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
        private int _orderMonitorPitchDiagnosticCount;
        private int _pickupActionDiagnosticCount;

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
            _fsmBridge = GetComponent<VlaInferenceFSMInstructionBridge>();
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
            if (IsRunning)
            {
                return;
            }

            // 발화 카운터는 **await 전에** 리셋한다. 이 메서드는 async라 아래 접속 대기 동안
            // 호출자(평가 러너)의 코루틴이 먼저 돌기 시작하는데, 리셋이 접속 뒤에 있으면 러너가
            // 직전 롤아웃의 잔여 카운트를 읽어 "t=0.0 유령 발화"로 오인하고, 그만큼 기준선이
            // 부풀어 이후 실제 발화 스냅샷을 놓친다 (2026-07-30 스모크에서 롤아웃 2~10 전부 관측).
            InteractFireCount = 0;
            _pickupActionDiagnosticCount = 0;

            _socket = new ClientWebSocket();
            _cancellation = new CancellationTokenSource();
            try
            {
                await _socket.ConnectAsync(new Uri(_serverUrl), _cancellation.Token);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VlaInferenceClient] 서버 접속 실패: {_serverUrl} — {ex.Message}");
                _socket.Dispose();
                _socket = null;
                return;
            }

            _activeChunk = null;
            _activeCursor = 0;
            _nextChunk = null;
            _requestInFlight = false;
            _inFlightObsId = -1;
            _minimumAcceptedObsId = _nextObsId;
            while (_receivedMessages.TryDequeue(out _)) { }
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
            IsRunning = true;
            _ = ReceiveLoop(); // 백그라운드 수신 — 메인 스레드는 대기하지 않는다
            Debug.Log($"[VlaInferenceClient] 추론 시작 — {_serverUrl}, instruction=\"{_instruction}\"");
        }

        /// <summary>추론을 멈추고 접속을 정리한다. AI는 정지 상태로 둔다.</summary>
        public void StopInference()
        {
            if (!IsRunning && _socket == null)
            {
                return;
            }

            IsRunning = false;
            _movement.SetMoveInput(Vector2.zero);
            _movement.DebugControlSuppressed = false;
            if (_cameraRig != null)
            {
                _cameraRig.ExternalPitchControl = false; // 마우스 pitch 제어권 반환
            }
            ObservationCameraRegistry.Release(_observationCamera); // 관측 구간 해제

            try
            {
                _cancellation?.Cancel();
                _socket?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[VlaInferenceClient] 접속 정리 중 예외 (무시): {ex.Message}");
            }
            _socket = null;
            _cancellation = null;
            Debug.Log($"[VlaInferenceClient] 추론 정지 — 언더플로 {_underflowTicks}틱, staleness 스킵 {_stalenessSkippedTicks}틱");
        }

        // ─────────────────────── 틱 소비 (이중 버퍼) ───────────────────────

        /// <summary>한 제어 틱: Active에서 행동 1개를 적용하고, 필요 시 Next로 스왑한다.</summary>
        private void ApplyTick()
        {
            // 행동 보류 — 자세를 얼려 VLM 판정을 기다린다(ActionsSuspended 주석 참조).
            // 청크 수신·버퍼링은 계속 돌아가므로, 해제되는 순간 최신 계획으로 바로 이어진다.
            // 커서를 진행시키지 않는 이유: 보류 구간을 "소비된 시간"으로 세면 해제 직후
            // staleness 규칙이 남은 틱을 통째로 버려 정지 상태가 이어진다.
            if (ActionsSuspended)
            {
                return;
            }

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
            if (_inFlightObsId >= 0)
            {
                _minimumAcceptedObsId = Mathf.Max(
                    _minimumAcceptedObsId,
                    _inFlightObsId + 1);
            }
            _requestInFlight = false;
            _inFlightObsId = -1;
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
            bool isPickupStage =
                _fsmBridge != null &&
                _fsmBridge.CurrentStage ==
                FirstPersonFSMTaskStateMachine.SERVE_PICKUP_SERVING_TRAY;
            TeleopAction rawAction = action;
            float horizontalDistance = -1f;
            if (_pickupMotionConstraintEnabled && isPickupStage)
            {
                horizontalDistance = HorizontalDistance(
                    _movement.transform.position,
                    _pickupMotionTargetPosition);
                action = VlaPickupMotionConstraint.Apply(
                    action,
                    horizontalDistance,
                    _pickupMotionStopDistanceMeters);
            }

            // 픽업 실패 원인 분리를 위한 진단 로그다. raw/applied interact와
            // 상승 에지·차단 상태를 함께 기록하지만, 실제 제어값은 변경하지 않는다.
            if (isPickupStage && _pickupActionDiagnosticCount < 64)
            {
                Debug.Log(
                    $"[VlaInferenceClient][PickupAction] sample={_pickupActionDiagnosticCount}, " +
                    $"rawInteract={rawAction.interact:F3}, appliedInteract={action.interact:F3}, " +
                    $"rawFiring={rawAction.interact >= 0.5f}, " +
                    $"prevFiring={_prevInteractFiring}, suspended={InteractionsSuspended}, " +
                    $"constraint={_pickupMotionConstraintEnabled}, " +
                    $"horizontalDistance={horizontalDistance:F3}, " +
                    $"stopDistance={_pickupMotionStopDistanceMeters:F3}", this);
                _pickupActionDiagnosticCount++;
            }

            _movement.SetMoveInput(new Vector2(action.strafe, action.forward));
            _movement.RotateBy(action.yaw * _maxYawSpeedDegPerSec / _tickHz);
            float pitchBefore = _cameraRig != null ? _cameraRig.PitchDegrees : 0f;
            _cameraRig.ApplyPitchDelta(action.pitch * _maxPitchDeltaPerTick);
            if (_instruction.IndexOf("look at order monitor", StringComparison.OrdinalIgnoreCase) >= 0 &&
                _orderMonitorPitchDiagnosticCount < 12)
            {
                Debug.Log(
                    $"[VlaInferenceClient][OrderMonitorPitch] tick={_orderMonitorPitchDiagnosticCount}, " +
                    $"actionPitch={action.pitch:F3}, delta={action.pitch * _maxPitchDeltaPerTick:F2}deg, " +
                    $"before={pitchBefore:F2}deg, after={_cameraRig.PitchDegrees:F2}deg (양수=위)", this);
                _orderMonitorPitchDiagnosticCount++;
            }

            // interact(a4)는 상승 에지에서만 1회 발화 — 쿨다운은 통합 진입점(TryInteract)이 담당
            bool firing = action.interact >= 0.5f;
            if (!InteractionsSuspended && firing && !_prevInteractFiring)
            {
                InteractFireCount++;
                PickupableItem heldBefore = _movement.HeldItem;
                ServingTray heldTray = heldBefore != null
                    ? heldBefore.GetComponent<ServingTray>()
                    : null;
                ActionResult result = ExecuteFsmAwareInteraction();
                float targetDistance = HasAuditTarget
                    ? Vector3.Distance(_movement.transform.position, AuditTargetPosition)
                    : -1f;
                var auditEvent = new InteractionAuditEvent(
                    InteractFireCount,
                    AuditGroup,
                    _fsmBridge != null ? _fsmBridge.CurrentStage : string.Empty,
                    heldTray != null,
                    heldBefore != null ? heldBefore.name : string.Empty,
                    result,
                    _movement.transform.position,
                    targetDistance);
                Debug.Log(
                    $"[VlaInferenceClient] INTERACT_AUDIT fire={auditEvent.FireIndex}, " +
                    $"group={auditEvent.AuditGroup}, stage={auditEvent.Stage}, " +
                    $"heldTray={auditEvent.HeldTray}, heldItem={auditEvent.HeldItemName}, " +
                    $"success={auditEvent.ActionSucceeded}, reason={auditEvent.FailureReason}, " +
                    $"distance={auditEvent.TargetDistanceMeters:F2}m");
                InteractionAudited?.Invoke(auditEvent);
            }
            // 픽업 기준 실행에서는 기존처럼 픽업 단계의 상승 에지를 그대로 기억한다.
            // 서빙 단계는 고객 반경 재진입 후 재발화를 위해 현재의 차단 해제 에지 정책을 유지한다.
            _prevInteractFiring = isPickupStage
                ? firing
                : ShouldLatchInteractFiring(InteractionsSuspended, firing);
        }

        /// <summary>
        /// 수거 FSM에서 빈 트레이를 든 동안에는 일반 서빙 분기를 차단하고, VLM이 반납 랙을
        /// 확정한 RETURN_TRAY 단계에서만 본편 TrayStation 반납 API를 호출한다.
        /// </summary>
        private ActionResult ExecuteFsmAwareInteraction()
        {
            if (_fsmBridge == null)
            {
                _fsmBridge = GetComponent<VlaInferenceFSMInstructionBridge>();
            }

            if (_fsmBridge == null || _fsmBridge.CurrentTask !=
                FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray)
            {
                return _movement.TryInteract();
            }

            PickupableItem held = _movement.HeldItem;
            ServingTray heldTray = held != null ? held.GetComponent<ServingTray>() : null;
            if (heldTray == null)
            {
                // 탐색 중 우발적인 줍기를 막고, VLM이 빈 트레이를 확정한 접근 단계에서만 허용한다.
                return _fsmBridge.CurrentStage ==
                        FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY
                    ? _movement.TryInteract()
                    : ActionResult.Fail(
                        ActionResult.REASON_UNKNOWN_ACTION,
                        "VLM 빈 트레이 확정 전 interact 차단");
            }

            if (_fsmBridge.CurrentStage !=
                FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY)
            {
                return ActionResult.Fail(
                    ActionResult.REASON_UNKNOWN_ACTION,
                    "VLM 반납 스테이션 확정 전 interact 차단");
            }
            if (heldTray.HasLoadedItems)
            {
                return ActionResult.Fail(
                    ActionResult.REASON_WRONG_ITEM,
                    "음식이 남은 트레이는 수거 반납할 수 없음");
            }

            AIActor actor = _movement.GetComponent<AIActor>();
            return actor != null && InteractionSystem.Instance != null
                ? InteractionSystem.Instance.ReturnTray(actor)
                : ActionResult.Fail(
                    ActionResult.REASON_NOT_FOUND,
                    "AIActor 또는 InteractionSystem 없음");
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

                // camera_pitch — 데이터셋 규약은 **양수 = 아래쪽**이다 (vla_spec §1.2.2).
                // 2026-07-30 실측: 녹화 33,901프레임 전량에서 기록값 = −(실제 카메라 앙각),
                // 회귀 기울기 −1.0000 / 상관 −1.0000으로 오차 없이 확인했다.
                // 레코더는 `CameraRig.PitchDegrees`(양수=아래)를 기록하는데 `AICameraRig.PitchDegrees`는
                // 양수=위로 노출하므로, 부호를 뒤집지 않으면 학습과 반대 방향의 상태가 들어간다.
                // a3(pitch 행동)는 양수=위가 데이터와 일치하므로(상관 +0.74) 여기서만 정렬한다.
                -_cameraRig.PitchDegrees,                            // camera_pitch           (deg, 양수=아래)
            };
            _prevYaw = currentYaw;
            _prevTickTime = now;

            var message = new ObsMessage
            {
                obs_id = _nextObsId++,
                capture_time = now,
                image_jpg_b64 = Convert.ToBase64String(_frameCapture.CaptureJpg(_observationCamera, _jpgQuality)),
                state = state,
                instruction = _instruction,
            };

            _requestInFlight = true;
            _inFlightObsId = message.obs_id;
            _lastRequestSentTime = Time.time;   // 방치 감지 기준점 (WatchdogRequestInFlight)
            _ = SendAsync(JsonUtility.ToJson(message), message.obs_id);
        }

        private async Task SendAsync(string json, int obsId)
        {
            try
            {
                // 픽업 창 재시작과 비동기 전송이 겹치면 StopInference가 소켓을 먼저
                // 해제할 수 있다. 이때 이전 전송이 null 소켓을 참조하지 않도록
                // 전송에 사용할 인스턴스를 먼저 캡처하고 상태를 확인한다.
                ClientWebSocket socket = _socket;
                CancellationTokenSource cancellation = _cancellation;
                if (socket == null || cancellation == null || socket.State != WebSocketState.Open)
                {
                    if (_inFlightObsId == obsId)
                    {
                        _requestInFlight = false;
                        _inFlightObsId = -1;
                    }
                    return;
                }

                byte[] payload = Encoding.UTF8.GetBytes(json);
                await socket.SendAsync(
                    new ArraySegment<byte>(payload),
                    WebSocketMessageType.Text,
                    true,
                    cancellation.Token);
            }
            catch (Exception ex)
            {
                if (IsRunning)
                {
                    Debug.LogError($"[VlaInferenceClient] 전송 실패: {ex.Message}");
                }
                if (_inFlightObsId == obsId)
                {
                    _requestInFlight = false;
                    _inFlightObsId = -1;
                }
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

                if (chunk.obs_id < _minimumAcceptedObsId)
                {
                    if (chunk.obs_id == _inFlightObsId)
                    {
                        _requestInFlight = false;
                        _inFlightObsId = -1;
                    }
                    Debug.Log(
                        $"[VlaInferenceClient] 이전 FSM 지시문의 청크 obs_id={chunk.obs_id} 폐기 " +
                        $"(최소 허용={_minimumAcceptedObsId}).");
                    continue;
                }

                if (_inFlightObsId >= 0 && chunk.obs_id != _inFlightObsId)
                {
                    Debug.LogWarning(
                        $"[VlaInferenceClient] 현재 요청({_inFlightObsId})과 다른 청크 " +
                        $"obs_id={chunk.obs_id} 수신 (폐기).");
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
                _minimumAcceptedObsId = Mathf.Max(
                    _minimumAcceptedObsId,
                    chunk.obs_id + 1);
                _requestInFlight = false;
                _inFlightObsId = -1;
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
        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
