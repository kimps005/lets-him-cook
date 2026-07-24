using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Scripts.VLA
{
    /// <summary>
    /// VLA 텔레옵 레코더 골격 (ai_prd.md FR-1, 규격은 vla_spec.md §1~2).
    /// 사람이 디버그 키보드(WASD+마우스+F)로 AI를 조종하는 동안, 10Hz 고정 틱으로
    /// (관측 프레임 JPG, 4차원 상태, 4채널 행동)을 기록해 에피소드 폴더로 저장한다.
    /// 저장 구조: TeleopData/episode_시각/ 아래 frames/000000.jpg + data.jsonl + meta.json
    /// (TeleopData는 Assets 밖 프로젝트 루트 — 유니티 임포트/깃 추적 대상이 아니다.)
    ///
    /// 라벨 정렬 규약: 레코드 t = (관측 obs_t, 행동 action_t) 이며 action_t는 [t, t+1) 동안
    /// 사람이 가한 조작이다. 따라서 틱마다 "직전 레코드의 행동을 확정 → 새 관측 캡처" 순서로
    /// 진행하고, 마지막 관측(행동 라벨 없음)은 버린다.
    ///
    /// 골격 단계의 한계 (본 구현 전 TODO):
    /// - 시각 힌트 자동 어노테이션(§4.7)은 meta에 자리만 있음 — 목표 손님 참조 배선 후 구현
    /// - 프레임 인코딩·파일 쓰기는 에피소드 종료 시 일괄 처리 — 장시간 녹화 시 스트리밍 쓰기로 교체
    /// - a0/a1은 틱 종료 시점의 입력 스냅샷 — 틱 내 입력 변화는 다음 틱에 반영된다
    /// </summary>
    public class TeleopRecorder : MonoBehaviour
    {
        [Header("연결 (씬에서 배선)")]
        [Tooltip("텔레옵으로 조종되는 AI — 이동 입력·interact 발화 시각을 행동 라벨로 읽는다")]
        [SerializeField] private AI_Movement _movement;

        [Tooltip("관측 프레임을 렌더링할 AI 관측 카메라 (AICameraRig가 붙은 카메라)")]
        [SerializeField] private UnityEngine.Camera _observationCamera;

        [Header("규격 (vla_spec.md — 동결 전 제안값)")]
        [Tooltip("제어·기록 틱 주파수(Hz). 학습·추론과 동일해야 한다 (§2.2)")]
        [SerializeField] private float _tickHz = 10f;

        [Tooltip("관측 프레임 해상도 — §1.1 제안 512px(장변), 16:9")]
        [SerializeField] private int _captureWidth = 512;
        [SerializeField] private int _captureHeight = 288;

        [Tooltip("yaw 정규화 기준 최대 각속도(도/초) — 행동 a2·상태 s2 공용 (§2.1)")]
        [SerializeField] private float _maxYawSpeedDegPerSec = 180f;

        [Tooltip("이동 속도 정규화 기준(m/s) — AI_Movement._moveSpeed와 동일값 유지 (§1.2)")]
        [SerializeField] private float _maxMoveSpeed = 3.5f;

        [Header("에피소드")]
        [Tooltip("녹화 시작/종료 토글 키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.R;

        [Tooltip("이 에피소드의 정규화 서브태스크 라벨 (vla_spec.md §3 화이트리스트 문형)")]
        [SerializeField] private string _subtaskLabel = "serve customer 1";

        [Tooltip("JPG 인코딩 품질 (1~100)")]
        [Range(1, 100)]
        [SerializeField] private int _jpgQuality = 85;

        /// <summary>녹화 중 여부 — 외부(디버그 UI 등)에서 상태 표시용으로 조회한다.</summary>
        public bool IsRecording { get; private set; }

        // ─── 틱 루프 상태 ───
        private float _nextTickTime;
        private int _droppedTicks;

        // ─── 행동/상태 측정용 직전 틱 포즈 ───
        private Vector3 _prevPosition;
        private float _prevYaw;
        private float _prevTickTime;

        // ─── 에피소드 버퍼 (종료 시 일괄 저장) ───
        private readonly List<byte[]> _frameBuffer = new List<byte[]>();
        private readonly List<TickRecord> _records = new List<TickRecord>();
        private bool _hasPendingRecord; // 마지막 캡처된 관측이 행동 확정을 기다리는 중인지
        private TickRecord _pendingRecord;
        private string _episodeStartedAt;

        // 프레임 캡처 공용 헬퍼 — 추론 클라이언트(FR-5)와 동일 경로로 관측을 일치시킨다
        private ObservationFrameCapture _frameCapture;

        /// <summary>한 틱의 기록 — data.jsonl의 한 줄로 직렬화된다.</summary>
        [System.Serializable]
        private struct TickRecord
        {
            public int index;       // 에피소드 내 틱 번호 (0부터)
            public float gameTime;  // 캡처 시각 (Time.time)
            public float[] state;   // [s0 전후속도, s1 좌우속도, s2 yaw rate, s3 손 점유] — 정규화값 (§1.2)
            public float[] action;  // [a0 forward, a1 strafe, a2 yaw, a3 interact] — 정규화값 (§2.1)
            public string frame;    // frames/ 밑 상대 경로
        }

        [System.Serializable]
        private struct EpisodeMeta
        {
            public string subtask;
            public string startedAt;
            public float tickHz;
            public int captureWidth;
            public int captureHeight;
            public float maxYawSpeedDegPerSec;
            public float maxMoveSpeed;
            public int tickCount;
            public int droppedTicks;
            public string specVersion;
            public string hintAnnotation; // TODO(§4.7): 프레임별 정답 힌트 자동 어노테이션 배선 후 교체
        }

        private void Start()
        {
            // 방어적 검증: 배선 누락 시 녹화가 불가능하므로 시작 시 한 번만 검사한다
            if (_movement == null || _observationCamera == null)
            {
                Debug.LogError("[TeleopRecorder] AI_Movement/관측 카메라 배선이 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            ReleaseCaptureBuffers();
        }

        private void Update()
        {
            if (Input.GetKeyDown(_toggleKey))
            {
                if (IsRecording)
                {
                    StopEpisode();
                }
                else
                {
                    StartEpisode();
                }
            }

            if (!IsRecording || Time.time < _nextTickTime)
            {
                return;
            }

            CaptureTick();

            // 다음 틱 예약 — 프레임 급락으로 주기를 놓쳤으면 밀린 틱은 버리고 재동기화한다
            // (한 화면에서 같은 관측을 여러 번 기록하는 것보다 결손 집계가 데이터 품질에 낫다)
            float period = 1f / _tickHz;
            _nextTickTime += period;
            if (Time.time >= _nextTickTime)
            {
                int missed = Mathf.FloorToInt((Time.time - _nextTickTime) / period) + 1;
                _droppedTicks += missed;
                _nextTickTime = Time.time + period;
            }
        }

        // ─────────────────────── 에피소드 수명 주기 ───────────────────────

        /// <summary>새 에피소드 녹화를 시작한다 (버퍼 초기화 + 첫 틱 예약).</summary>
        public void StartEpisode()
        {
            _frameBuffer.Clear();
            _records.Clear();
            _hasPendingRecord = false;
            _droppedTicks = 0;
            _episodeStartedAt = System.DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);

            _prevPosition = _movement.transform.position;
            _prevYaw = _movement.transform.eulerAngles.y;
            _prevTickTime = Time.time;
            _nextTickTime = Time.time; // 이번 프레임부터 즉시 첫 틱

            IsRecording = true;
            Debug.Log($"[TeleopRecorder] 녹화 시작 — subtask=\"{_subtaskLabel}\" ({_tickHz}Hz, {_captureWidth}x{_captureHeight})");
        }

        /// <summary>녹화를 끝내고 에피소드를 디스크에 저장한다. 행동 라벨이 없는 마지막 관측은 버린다.</summary>
        public void StopEpisode()
        {
            IsRecording = false;
            _hasPendingRecord = false; // 마지막 관측은 행동 미확정이므로 폐기

            if (_records.Count == 0)
            {
                Debug.LogWarning("[TeleopRecorder] 기록된 틱이 없어 저장을 건너뜁니다.");
                return;
            }

            string episodeDir = SaveEpisode();
            Debug.Log($"[TeleopRecorder] 녹화 종료 — {_records.Count}틱 (결손 {_droppedTicks}) → {episodeDir}");
        }

        // ─────────────────────── 틱 처리 ───────────────────────

        /// <summary>
        /// 한 틱: ① 직전 관측 레코드의 행동을 [직전 틱, 지금] 구간 측정으로 확정하고
        /// ② 지금 시점의 관측(프레임+상태)을 새 레코드로 캡처한다.
        /// </summary>
        private void CaptureTick()
        {
            Transform aiTransform = _movement.transform;
            float now = Time.time;
            float dt = Mathf.Max(now - _prevTickTime, 1e-4f);

            // ① 실현된 운동(위치·yaw 차분)으로 직전 레코드의 행동을 확정한다.
            //    a0/a1은 입력 명령 스냅샷(SetMoveInput 규약과 동일 [-1,1]), a2는 실측 yaw rate
            //    (추론 시 RotateBy(a2×최대각속도×틱)와 정확히 호환), a3는 구간 내 발화 여부.
            Vector3 delta = aiTransform.position - _prevPosition;
            delta.y = 0f;
            float yawDeltaDeg = Mathf.DeltaAngle(_prevYaw, aiTransform.eulerAngles.y);

            if (_hasPendingRecord)
            {
                Vector2 moveInput = _movement.CurrentMoveInput;
                bool interactFired = _movement.LastInteractTime > _prevTickTime && _movement.LastInteractTime <= now;
                _pendingRecord.action = new[]
                {
                    Mathf.Clamp(moveInput.y, -1f, 1f),
                    Mathf.Clamp(moveInput.x, -1f, 1f),
                    Mathf.Clamp(yawDeltaDeg / dt / _maxYawSpeedDegPerSec, -1f, 1f),
                    interactFired ? 1f : 0f,
                };
                _records.Add(_pendingRecord);
            }

            // ② 새 관측: 상태는 직전 구간의 실현 속도(캐릭터 로컬 투영, §1.2), 프레임은 관측 카메라 렌더
            float forwardVel = Vector3.Dot(delta, aiTransform.forward) / dt;
            float strafeVel = Vector3.Dot(delta, aiTransform.right) / dt;
            _pendingRecord = new TickRecord
            {
                index = _records.Count,
                gameTime = now,
                state = new[]
                {
                    Mathf.Clamp(forwardVel / _maxMoveSpeed, -1f, 1f),
                    Mathf.Clamp(strafeVel / _maxMoveSpeed, -1f, 1f),
                    Mathf.Clamp(yawDeltaDeg / dt / _maxYawSpeedDegPerSec, -1f, 1f),
                    _movement.IsHoldingItem ? 1f : 0f,
                },
                frame = $"frames/{_records.Count:D6}.jpg",
            };
            _frameBuffer.Add(CaptureFrameJpg());
            _hasPendingRecord = true;

            _prevPosition = aiTransform.position;
            _prevYaw = aiTransform.eulerAngles.y;
            _prevTickTime = now;
        }

        /// <summary>관측 카메라 프레임을 JPG 바이트로 캡처한다 (공용 헬퍼 경유).</summary>
        private byte[] CaptureFrameJpg()
        {
            if (_frameCapture == null)
            {
                _frameCapture = new ObservationFrameCapture(_captureWidth, _captureHeight);
            }
            return _frameCapture.CaptureJpg(_observationCamera, _jpgQuality);
        }

        // ─────────────────────── 저장 ───────────────────────

        /// <summary>버퍼의 레코드·프레임·메타를 에피소드 폴더에 쓴다. 생성된 폴더 경로를 반환한다.</summary>
        private string SaveEpisode()
        {
            string rootDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TeleopData"));
            string episodeDir = Path.Combine(rootDir, "episode_" + _episodeStartedAt);
            string framesDir = Path.Combine(episodeDir, "frames");
            Directory.CreateDirectory(framesDir);

            for (int i = 0; i < _records.Count; i++)
            {
                File.WriteAllBytes(Path.Combine(episodeDir, _records[i].frame), _frameBuffer[i]);
            }

            var jsonl = new StringBuilder();
            foreach (TickRecord record in _records)
            {
                jsonl.AppendLine(JsonUtility.ToJson(record));
            }
            File.WriteAllText(Path.Combine(episodeDir, "data.jsonl"), jsonl.ToString());

            var meta = new EpisodeMeta
            {
                subtask = _subtaskLabel,
                startedAt = _episodeStartedAt,
                tickHz = _tickHz,
                captureWidth = _captureWidth,
                captureHeight = _captureHeight,
                maxYawSpeedDegPerSec = _maxYawSpeedDegPerSec,
                maxMoveSpeed = _maxMoveSpeed,
                tickCount = _records.Count,
                droppedTicks = _droppedTicks,
                specVersion = "vla_spec v0.1",
                hintAnnotation = "TODO",
            };
            File.WriteAllText(Path.Combine(episodeDir, "meta.json"), JsonUtility.ToJson(meta, true));

            return episodeDir;
        }

        private void ReleaseCaptureBuffers()
        {
            if (_frameCapture != null)
            {
                _frameCapture.Dispose();
                _frameCapture = null;
            }
        }
    }
}
