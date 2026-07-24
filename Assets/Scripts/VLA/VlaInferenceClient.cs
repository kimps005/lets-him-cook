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
    /// 관측(프레임+4차원 상태+지시문)을 WebSocket으로 서버(vla_server/serve_xvla.py)에 보내고,
    /// 행동 청크를 받아 Active/Next 이중 버퍼로 10Hz 소비한다. 메인 스레드는 서버 응답을
    /// 절대 기다리지 않는다 (동기 대기 fallback 금지 — §7 게이트).
    ///
    /// 동작 규약:
    /// - Active 버퍼 소진 중 잔여가 보충 임계값 이하로 떨어지면 새 관측을 전송(요청은 항상 1건만 in-flight)
    /// - 응답 청크는 Next 슬롯에 대기, Active 소진 시 스왑하며 캡처 후 경과 틱만큼 앞부분을 스킵(staleness 규칙)
    /// - 버퍼가 완전히 비면(언더플로) 이동 입력 0으로 정지하고 언더플로 틱을 집계, 보충되면 자동 재개
    /// - interact(a3)는 임계값 상승 에지에서만 TryInteract 발화 (§4.4 래치·쿨다운은 진입점이 담당)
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
        [SerializeField] private float _maxYawSpeedDegPerSec = 180f;
        [SerializeField] private float _maxMoveSpeed = 3.5f;
        [Range(1, 100)]
        [SerializeField] private int _jpgQuality = 85;

        [Header("추론 설정")]
        [Tooltip("서브태스크 지시문 (vla_spec.md §3 화이트리스트 문형 — 추후 Qwen 출력으로 대체)")]
        [SerializeField] private string _instruction = "serve customer 1";

        [Tooltip("Active 잔여 틱이 이 값 이하로 떨어지면 새 관측을 전송한다 (청크 32 기준 절반 제안)")]
        [SerializeField] private int _refillThreshold = 16;

        [Tooltip("interact(a3) 발화 임계값 — sigmoid 출력 기준 (§2.1)")]
        [SerializeField] private float _interactThreshold = 0.5f;

        [Tooltip("추론 시작/정지 토글 키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.T;

        [Tooltip("계측 로그 출력 주기(초)")]
        [SerializeField] private float _statsLogInterval = 5f;

        /// <summary>추론 구동 중 여부.</summary>
        public bool IsRunning { get; private set; }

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
        private Vector3 _prevPosition;
        private float _prevYaw;
        private float _prevTickTime;
        private bool _prevInteractFiring;

        // ─── 계측 ───
        private int _underflowTicks;
        private int _stalenessSkippedTicks;
        private float _lastRoundTripMs;
        private float _nextStatsLogTime;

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
            public float[] actions_flat; // [a0,a1,a2,a3] × chunk_len 평탄화 (JsonUtility 제약)
            public int chunk_len;
            public int action_dim;
        }

        private void Start()
        {
            if (_movement == null || _observationCamera == null)
            {
                Debug.LogError("[VlaInferenceClient] AI_Movement/관측 카메라 배선이 비어 있어 비활성화합니다.", this);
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
                ApplyTick();
                float period = 1f / _tickHz;
                _nextTickTime += period;
                if (Time.time >= _nextTickTime)
                {
                    _nextTickTime = Time.time + period; // 프레임 급락 시 재동기화
                }
            }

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
            _nextChunk = null;
            _requestInFlight = false;
            _underflowTicks = 0;
            _stalenessSkippedTicks = 0;
            _prevInteractFiring = false;
            _prevPosition = _movement.transform.position;
            _prevYaw = _movement.transform.eulerAngles.y;
            _prevTickTime = Time.time;
            _nextTickTime = Time.time;

            _movement.DebugControlSuppressed = true; // 디버그 키보드와의 입력 충돌 방지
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

        /// <summary>한 제어 틱: Active에서 행동 1개를 적용하고, 소진 시 Next로 스왑한다.</summary>
        private void ApplyTick()
        {
            if (_activeChunk == null || _activeCursor >= _activeChunk.chunk_len)
            {
                if (_nextChunk != null)
                {
                    SwapToNextChunk();
                }
                else
                {
                    // 언더플로: 정지 후 보충을 기다린다 (TODO: 감속 램프로 교체 — §4.6)
                    _movement.SetMoveInput(Vector2.zero);
                    _underflowTicks++;
                    return;
                }
            }

            int offset = _activeCursor * _activeChunk.action_dim;
            ApplyAction(
                _activeChunk.actions_flat[offset],
                _activeChunk.actions_flat[offset + 1],
                _activeChunk.actions_flat[offset + 2],
                _activeChunk.actions_flat[offset + 3]);
            _activeCursor++;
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

        /// <summary>행동 4채널을 AI_Movement API로 적용한다 (vla_spec.md §2.1 스케일 규약).</summary>
        private void ApplyAction(float forward, float strafe, float yaw, float interact)
        {
            _movement.SetMoveInput(new Vector2(
                Mathf.Clamp(strafe, -1f, 1f),
                Mathf.Clamp(forward, -1f, 1f)));
            _movement.RotateBy(Mathf.Clamp(yaw, -1f, 1f) * _maxYawSpeedDegPerSec / _tickHz);

            // interact는 상승 에지에서만 1회 발화 — 쿨다운은 통합 진입점(TryInteract)이 담당
            bool firing = interact >= _interactThreshold;
            if (firing && !_prevInteractFiring)
            {
                _movement.TryInteract();
            }
            _prevInteractFiring = firing;
        }

        // ─────────────────────── 관측 전송/수신 ───────────────────────

        /// <summary>보충이 필요하고 in-flight 요청이 없으면 현재 관측을 캡처해 전송한다.</summary>
        private void TryRequestObservation()
        {
            if (_requestInFlight || _nextChunk != null)
            {
                return;
            }

            int remaining = _activeChunk != null ? _activeChunk.chunk_len - _activeCursor : 0;
            if (_activeChunk != null && remaining > _refillThreshold)
            {
                return;
            }

            if (_frameCapture == null)
            {
                _frameCapture = new ObservationFrameCapture(_captureWidth, _captureHeight);
            }

            // 4차원 상태: 직전 틱 구간의 실현 속도 (레코더와 동일 정의 — §1.2)
            Transform aiTransform = _movement.transform;
            float now = Time.time;
            float dt = Mathf.Max(now - _prevTickTime, 1e-4f);
            Vector3 delta = aiTransform.position - _prevPosition;
            delta.y = 0f;
            float yawDeltaDeg = Mathf.DeltaAngle(_prevYaw, aiTransform.eulerAngles.y);
            var state = new[]
            {
                Mathf.Clamp(Vector3.Dot(delta, aiTransform.forward) / dt / _maxMoveSpeed, -1f, 1f),
                Mathf.Clamp(Vector3.Dot(delta, aiTransform.right) / dt / _maxMoveSpeed, -1f, 1f),
                Mathf.Clamp(yawDeltaDeg / dt / _maxYawSpeedDegPerSec, -1f, 1f),
                _movement.IsHoldingItem ? 1f : 0f,
            };
            _prevPosition = aiTransform.position;
            _prevYaw = aiTransform.eulerAngles.y;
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
            _ = SendAsync(JsonUtility.ToJson(message));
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

                if (chunk == null || chunk.type != "chunk" || chunk.actions_flat == null ||
                    chunk.action_dim < 4 || chunk.actions_flat.Length < chunk.chunk_len * chunk.action_dim)
                {
                    Debug.LogWarning("[VlaInferenceClient] 규약에 어긋난 청크 수신 (폐기)");
                    continue;
                }

                _lastRoundTripMs = (Time.time - chunk.capture_time) * 1000f;
                _nextChunk = chunk;
                _requestInFlight = false;
            }
        }

        private void LogStatsPeriodically()
        {
            if (Time.time < _nextStatsLogTime)
            {
                return;
            }
            _nextStatsLogTime = Time.time + _statsLogInterval;

            int remaining = _activeChunk != null ? _activeChunk.chunk_len - _activeCursor : 0;
            Debug.Log($"[VlaInferenceClient] RTT {_lastRoundTripMs:F0}ms | 버퍼 잔여 {remaining}틱 | " +
                      $"언더플로 누적 {_underflowTicks}틱 | staleness 스킵 누적 {_stalenessSkippedTicks}틱");
        }
    }
}
