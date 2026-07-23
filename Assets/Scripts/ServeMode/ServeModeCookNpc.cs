using System.Collections.Generic;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 주방 요리사 NPC — 코너에 서 있던 AI rig(스킨 교체 후 요리사 차림)를 주방 스테이션
    /// (버거 조립대, 재료 조리기, 배선대) 사이로 계속 오가게 해 "요리하는 사람"을 연출한다.
    /// 실전이 "사람 요리 + AI 서빙" 구조이므로, 캡처 화면에 주방에서 움직이는 요리사가
    /// 보여야 학습 데이터가 실전과 같아진다.
    /// 이동은 본편 AI_Movement의 공개 API(SetMoveInput/RotateBy)만 사용 — 절차적 걷기
    /// 애니메이션(다리 스윙·호흡)이 함께 재생되므로 자연스럽다 (기존 코드 무수정).
    /// </summary>
    public class ServeModeCookNpc : MonoBehaviour
    {
        private const float ARRIVE_DISTANCE = 1.1f;   // 스테이션 앞 도착 판정 거리 (카운터 두께 고려)
        private const float TURN_SPEED = 240f;        // 초당 회전 각도 — 걷는 방향 조향용
        private const float STUCK_SECONDS = 2.5f;     // 이 시간 동안 제자리면 막힌 것으로 보고 다음 지점으로
        private const float PAUSE_MIN = 2f;           // 스테이션 앞 "조리 중" 정지 시간 범위
        private const float PAUSE_MAX = 5f;

        [Header("명시적 역할 바인딩")]
        [SerializeField] private AI_Movement _configuredCookRig;

        private AI_Movement _cook;
        private readonly List<Vector3> _waypoints = new List<Vector3>();
        private int _targetIndex = -1;
        private float _pauseTimer;
        private float _stuckTimer;
        private Vector3 _lastPosition;
        private bool _initialized;

        /// <summary>RoleBindings가 명시적으로 지정한 CookRig다. 녹화 검증은 이 참조를 사용한다.</summary>
        public AI_Movement ConfiguredCookRig => _configuredCookRig;

        /// <summary>
        /// 주방 순회에 사용할 AI를 명시적으로 연결한다.
        /// 이미 다른 CookRig를 제어 중이면 먼저 정지하고 다음 Update에서 경로를 다시 초기화한다.
        /// </summary>
        public void ConfigureCookRig(AI_Movement cookRig)
        {
            if (_configuredCookRig == cookRig)
            {
                if (cookRig != null && !enabled)
                {
                    _initialized = false;
                    enabled = true;
                }
                return;
            }

            if (_cook != null && _cook != cookRig)
            {
                _cook.SetMoveInput(Vector2.zero);
            }

            _configuredCookRig = cookRig;
            _cook = null;
            _waypoints.Clear();
            _targetIndex = -1;
            _pauseTimer = 0f;
            _stuckTimer = 0f;
            _initialized = false;
            if (cookRig != null)
            {
                enabled = true;
            }
        }

        private void Update()
        {
            // 스킨 교체(ServeModeCharacterSwap.Start)까지 끝난 뒤 시작하도록 첫 Update에서 초기화
            if (!_initialized ||
                _cook == null ||
                _targetIndex < 0 ||
                _targetIndex >= _waypoints.Count)
            {
                Initialize();
                return;
            }

            // 스테이션 앞 정지("조리 중") — 시간이 다 되면 다음 스테이션으로
            if (_pauseTimer > 0f)
            {
                _pauseTimer -= Time.deltaTime;
                if (_pauseTimer <= 0f)
                {
                    PickNextWaypoint();
                }
                return;
            }

            Vector3 toTarget = _waypoints[_targetIndex] - _cook.transform.position;
            toTarget.y = 0f;

            // 도착: 조리 연기 시작 (정지)
            if (toTarget.magnitude <= ARRIVE_DISTANCE)
            {
                _cook.SetMoveInput(Vector2.zero);
                _pauseTimer = Random.Range(PAUSE_MIN, PAUSE_MAX);
                return;
            }

            // 조향: 목표 방향으로 몸통을 돌리면서 전진 (많이 틀어져 있으면 감속)
            float angleToTarget = Vector3.SignedAngle(_cook.transform.forward, toTarget, Vector3.up);
            float turnStep = Mathf.Clamp(angleToTarget, -TURN_SPEED * Time.deltaTime, TURN_SPEED * Time.deltaTime);
            _cook.RotateBy(turnStep);
            _cook.SetMoveInput(new Vector2(0f, Mathf.Abs(angleToTarget) < 60f ? 1f : 0.25f));

            // 막힘 감지: 일정 시간 제자리걸음이면 목표를 포기하고 다음 지점으로
            if ((_cook.transform.position - _lastPosition).sqrMagnitude < 0.0004f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= STUCK_SECONDS)
                {
                    PickNextWaypoint();
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
            _lastPosition = _cook.transform.position;
        }

        private void OnDisable()
        {
            if (_cook != null)
            {
                _cook.SetMoveInput(Vector2.zero);
            }
        }

        /// <summary>AI rig와 주방 스테이션 위치들을 수집하고 순회를 시작한다.</summary>
        private void Initialize()
        {
            _initialized = true; // 실패해도 재시도 폭주를 막기 위해 1회만 시도한다
            _waypoints.Clear();
            _targetIndex = -1;
            _pauseTimer = 0f;
            _stuckTimer = 0f;

            _cook = ResolveCookRig();
            if (_cook == null)
            {
                Debug.LogWarning(
                    "[ServeModeCookNpc] 고유한 CookRig를 확인하지 못해 요리사 NPC를 비활성화합니다.",
                    this);
                enabled = false;
                return;
            }

            // 본편 디버그 키 조작이 요리사를 건드리지 않게 잠근다 (공개 프로퍼티)
            _cook.DebugControlSuppressed = true;

            // 주방 순회 지점: 버거 조립대 / 재료 조리기들 / 배선대 — 씬에서 실측 수집
            foreach (BurgerAssembler assembler in Object.FindObjectsByType<BurgerAssembler>(FindObjectsSortMode.None))
            {
                _waypoints.Add(assembler.transform.position);
            }
            foreach (IngredientProcessor processor in Object.FindObjectsByType<IngredientProcessor>(FindObjectsSortMode.None))
            {
                _waypoints.Add(processor.transform.position);
            }
            var station = Object.FindFirstObjectByType<TrayStation>();
            if (station != null)
            {
                _waypoints.Add(station.transform.position);
            }

            if (_waypoints.Count == 0)
            {
                Debug.LogWarning("[ServeModeCookNpc] 주방 스테이션을 찾지 못해 요리사 NPC를 비활성화합니다.", this);
                enabled = false;
                return;
            }

            _lastPosition = _cook.transform.position;
            PickNextWaypoint();
            Debug.Log($"[ServeModeCookNpc] 요리사 NPC 시작 — 순회 지점 {_waypoints.Count}곳");
        }

        /// <summary>
        /// 명시 참조를 우선 사용한다. 기존 단일 AI 씬만 안전한 legacy 폴백을 허용하며,
        /// AI가 둘 이상이면 계층 순서로 임의 선택하지 않는다.
        /// </summary>
        private AI_Movement ResolveCookRig()
        {
            if (_configuredCookRig != null)
            {
                return _configuredCookRig;
            }

            AI_Movement[] rigs = Object.FindObjectsByType<AI_Movement>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (rigs.Length == 1)
            {
                Debug.LogWarning(
                    "[ServeModeCookNpc] 명시 역할이 없어 단일 AI legacy 폴백을 사용합니다.",
                    this);
                return rigs[0];
            }

            if (rigs.Length > 1)
            {
                Debug.LogError(
                    "[ServeModeCookNpc] AI가 둘 이상이므로 CookRig를 명시적으로 ConfigureCookRig 해야 합니다.",
                    this);
            }
            return null;
        }

        /// <summary>지금 목표와 다른 지점을 무작위로 고른다 (지점이 1곳뿐이면 유지).</summary>
        private void PickNextWaypoint()
        {
            _pauseTimer = 0f;
            _stuckTimer = 0f;
            if (_waypoints.Count == 1)
            {
                _targetIndex = 0;
                return;
            }

            int next;
            do
            {
                next = Random.Range(0, _waypoints.Count);
            } while (next == _targetIndex);
            _targetIndex = next;
        }
    }
}
