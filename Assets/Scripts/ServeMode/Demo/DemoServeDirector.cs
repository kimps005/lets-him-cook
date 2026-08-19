using System;
using System.Collections;
using System.Collections.Generic;
using Gameplay;
using AI.Teleop.Core;
using Scripts.Camera;
using Scripts.VLA;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Scripts.ServeMode.Demo
{
    /// <summary>
    /// 데모 트랙(트랙 1) 오케스트레이터 — "NavMesh가 데려다주고, 마지막 몇 미터는 VLA가 서빙한다".
    ///
    /// 흐름 (2026-08-03 확정 명세):
    ///   ① 감시     : 배선대(깔개)에 번호 트레이가 오르기를 기다린다 (평가 러너와 같은 신호).
    ///   ② NAVIGATE : NavMesh 경로를 따라 배선대 앞으로 이동 → 트레이 픽업(대본, 확정적)
    ///                → 타깃 손님 좌석 앞 핸드오프 앵커까지 이동. 전 구간 대본이 조종한다.
    ///   ③ HANDOFF  : 손님 정면 yaw 스냅 + pitch 초기값(의미론적 +10° 아래).
    ///   ④ VLM+VLA  : 실제 카메라를 VLM이 보고 FSM 지시문을 갱신하며, VLA가 행동을 실행한다.
    ///   ⑤ 수거     : 식사 후 빈 트레이와 반납 랙을 각각 VLM으로 확인해 수거·반납한다.
    ///   ⑥ 폴백     : 타임아웃 시 추론 정지 → 앵커 복귀 → 재시도.
    ///                재시도 실패 후의 최종 처리는 8/9 리허설 결과로 확정한다(현재는 실패 로그).
    ///
    /// 이동을 NavMeshAgent가 아니라 **경로 계산(NavMesh.CalculatePath) + AI_Movement 공개 API**로
    /// 수행하는 이유: NavMeshAgent와 CharacterController는 둘 다 위치를 소유하려 해 전환 시점에
    /// 충돌하는데(명세가 우려한 "핸드오프 전환 막힘"), 경로만 받아 AI_Movement로 걸으면
    /// 운전자(대본↔VLA)만 바뀌고 몸(CC·절차 애니메이션)은 그대로라 전환 문제가 원천 소멸한다.
    ///
    /// NavMesh는 **런타임 베이크**(NavMeshSurface.BuildNavMesh)를 쓴다 — ServeMode 씬은 본 수집 전
    /// 재복제 예정이라 씬에 구운 에디터 베이크는 유실된다(NormalizeTrayAnchors와 같은 관례).
    ///
    /// 본편 코드는 수정하지 않는다 — 좌석 등 private 상태는 ServeModeReflection으로 읽는다.
    /// </summary>
    [DisallowMultipleComponent]
    public class DemoServeDirector : MonoBehaviour
    {
        // ── FSM 지시문 규약 (vla_server/FSM_task_contract.py와 한 글자도 다르면 안 된다) ──
        //
        // ⚠️ 단계와 결과의 **짝**도 학습 라벨러(FirstPersonPipelineStateMachine)를 따라야 한다.
        // 계약이 허용하는 조합이라고 학습에 존재하는 것은 아니다 (2026-08-06 라벨러 실측):
        //   ACQUIRE_SERVING_TRAY : 항상 UNCLEAR — 라벨러가 이 단계에서는 가시성 판정을 아예 건너뛰고,
        //                          픽업 상호작용이 성공해야 다음 단계로 넘어간다.
        //   APPROACH_CUSTOMER / SERVE / DONE : CONFIRMED
        //   RECHECK_TARGET : UNCLEAR — 확정했던 타깃을 놓친 프레임은 이 단계로 표현된다.
        // 즉 `SERVE + UNCLEAR`나 `ACQUIRE + CONFIRMED`는 학습에 없는 조합이다.
        private const string STAGE_ACQUIRE_TRAY = "ACQUIRE_SERVING_TRAY";
        private const string RESULT_CONFIRMED = "TARGET_CONFIRMED";
        private const string RESULT_UNCLEAR = "TARGET_UNCLEAR";

        /// <summary>트레이 조준 높이(루트 기준) — 깔개 위 트레이는 낮아 오프셋이 작다.</summary>
        private const float TRAY_AIM_HEIGHT = 0.1f;

        // ── 배선대 규약 — TeleopEvalRunner와 동일 지점(학습 시작 분포)을 쓴다 ──
        private const string SERVING_MAT_NAME = "ServingMat";
        private static readonly Vector2 STAND_OFFSET_FROM_MAT = new Vector2(1.1f, -1.1f);

        [Header("연결")]
        [Tooltip("정책이 구동하는 리그(TeleopWorkerRig). 비우면 AI_Movement를 씬에서 탐색한다.")]
        [SerializeField] private Transform _policyRig;

        [SerializeField] private VlaInferenceClient _policy;

        [Tooltip("실제 관측 화면을 VLM에 보내 고객 관련 FSM 전이를 결정한다.")]
        [SerializeField] private TeleopEvalVlmFsmDriver _fsmDriver;

        [Tooltip("V2 힌트 지시문 모드 — FSM/VLM 대신 oracle 방향을 VISUAL_HINT로 공급한다 " +
                 "(plan_v2_track §5.3 '오라클 + V2' 기준선 측정용). 켜면 FSM 드라이버 없이 동작한다.")]
        [SerializeField] private bool _v2OracleHintMode;

        [Tooltip("V2 힌트 모드의 힌트 출처를 VLM으로 바꾼다 — 연결하면 서빙 시도에서 oracle 대신 " +
                 "VLM 방향 판정을 쓴다 (plan §4.2, 최종 목표 구성). 비우면 oracle 유지.")]
        [SerializeField] private V2VlmHintDriver _v2VlmDriver;

        [Tooltip("VLM 관측 및 픽업 진단용 카메라 — VLA가 보는 프레임과 같아야 한다. AICameraRig가 붙어 있어야 한다.")]
        [SerializeField] private UnityEngine.Camera _hintCamera;

        [Header("핸드오프 (2026-08-03 결정값)")]
        [Tooltip("좌석에서 핸드오프 앵커까지의 명목 거리(m). 리허설 성적에 따라 손님 쪽으로 당길 수 있는 조절 손잡이다.")]
        // 거리 사다리 실측(n=10씩): 4.5m 성공 1/10 → 3.0m 성공 3/10 → 2.5m(서빙 반경 턱밑, 최종 칸).
        // 2.5m에서 VLA의 몫은 사실상 "정면 발화"만 남는다 — V2가 검증받은 능력과 일치.
        [SerializeField] private float _handoffDistanceMeters = 2.5f;

        [Tooltip("핸드오프 순간 카메라를 아래로 숙일 각도(도, 의미론적 양수=아래). 학습 데이터 camera_pitch 평균 +10°에 맞춘 초기값.")]
        [SerializeField] private float _handoffPitchDownDegrees = 0f;

        [Tooltip("좌석별 앵커 수동 오버라이드 — 리허설에서 자동 산출 지점이 나쁜 좌석만 등록한다.")]
        [SerializeField] private AnchorOverride[] _anchorOverrides = Array.Empty<AnchorOverride>();

        [Tooltip("앵커 배치 전략 — 리허설 배치가 A/B 비교를 위해 사이클마다 바꿔 끼운다.")]
        [SerializeField] private AnchorStrategy _anchorStrategy = AnchorStrategy.AngleSearch;

        /// <summary>배치(리허설)가 사이클마다 전략을 바꿔 끼우는 통로.</summary>
        public AnchorStrategy ActiveAnchorStrategy
        {
            get => _anchorStrategy;
            set => _anchorStrategy = value;
        }

        [Header("폴백 (최종안은 8/9 리허설 후 확정)")]
        [Tooltip("VLA 1회 시도의 타임아웃(초).")]
        // 30 → 6 (2026-08-06): 80판 분석 결과 성공은 핸드오프 직후 짧은 창에서만 나온다
        // (성공 시도 소요 중앙값 3.0초·71%가 6초 이내, 반면 실패 시도는 30초 내내 타깃 미노출 92%).
        // 즉 긴 한 번의 기회보다 **짧은 여러 번의 기회**가 유리하다 — 재시도마다 앵커로 복귀하며
        // 시선을 다시 맞춰주므로 매번 새 창이 열린다. 6초 × 6창 구성.
        [SerializeField] private float _vlaTimeoutSeconds = 6f;

        [Tooltip("픽업(ACQUIRE_SERVING_TRAY) 단계를 모델에게 맡긴다. 끄면 종전처럼 대본이 건네준다.")]
        // true → false (2026-08-06): 랜덤 시작(2~5m) 조건 실측에서 0~2/10. 방향 분해상 트레이가
        // 화면에 거의 안 잡혀(NV 3300~3500/3450틱) 원거리 탐색 능력이 원인으로 확인됐다.
        // 판당 30초를 소모하면서 데모에 쓸 수 없는 성적이라 대본 픽업으로 되돌린다.
        // 구현·측정 경로는 그대로 보존 — 모델 갱신이나 빠른 GPU 확보 시 스위치만 켜면 재측정된다.
        [SerializeField] private bool _modelPickup;

        [Tooltip("V2 모델이 배지를 찾아 화면 중앙에 맞춘 뒤 후보 손님을 잠그고 NavMesh 보정을 사용합니다.")]
        [SerializeField] private bool _v2ModelTargetSearch;
        [SerializeField] private float _v2TargetSearchTimeoutSeconds = 20f;
        [SerializeField] private float _v2TrayNumberTimeoutSeconds = 20f;
        [SerializeField] private int _v2TrayNumberReadAttempts = 3;

        [Tooltip("모델 픽업 제한 시간(초). 초과하면 대본 폴백으로 넘어간다. 탐색·접근 시간을 포함한다.")]
        [SerializeField] private float _vlaPickupTimeoutSeconds = 30f;
        [SerializeField] private float _vlaPickupWindowSeconds = 6f;
        [SerializeField] private int _vlaPickupWindowCount = 5;

        [Tooltip("모델 픽업 시작점 랜덤화 반경(최소~최대, m). 배선대 앞 대기 지점 기준.")]
        [SerializeField] private float _pickupStartMinRadius = 2f;
        [SerializeField] private float _pickupStartMaxRadius = 5f;

        [Tooltip("픽업 오라클을 TARGET_CONFIRMED로 고정한다 (A/B 진단용). " +
                 "오라클이 계속 UNCLEAR를 말해 모델의 행동 자체를 억제하는지 가리는 스위치.")]
        [SerializeField] private bool _pickupOracleFixedConfirmed;

        [Tooltip("타임아웃 후 앵커 복귀 → 재시도 횟수.")]
        // 재시도 오프 실험(2026-08-05)은 1배치 만에 종료 — 오배달의 진범이 재시도가 아니라
        // 오배식 강제 전달 핸들러로 밝혀져 전제가 무너졌다. 핸들러 비활성 구성에서는 재시도가
        // 오배달 위험 없이 성공만 구제하는 순이득 옵션이다.
        // 1 → 5 (2026-08-06): 타임아웃 6초와 짝. 총 6번의 짧은 기회 = 종전 30초×2와 비슷한 시간.
        [SerializeField] private int _vlaRetryCount = 5;

        [Header("빈 트레이 VLM 수거")]
        [Tooltip("빈 트레이 탐색부터 반납까지의 제한 시간(초).")]
        [SerializeField] private float _collectTimeoutSeconds = 60f;
        [SerializeField] private float _collectApproachDistanceMeters = 3f;
        [SerializeField] private float _collectReturnApproachDistanceMeters = 2f;

        [Tooltip("수거용 VLA 서버 연결 대기 시간(초).")]
        [SerializeField] private float _vlaConnectTimeoutSeconds = 10f;

        [Header("대본 주행")]
        [Tooltip("경유점 재계산 주기(초) — 목적지는 정적이므로 막힘 복구용으로만 쓴다.")]
        [SerializeField] private float _repathIntervalSeconds = 2f;

        [SerializeField] private float _turnSpeedDegreesPerSecond = 240f;
        [SerializeField] private float _arriveRadiusMeters = 0.35f;
        [SerializeField] private float _navigateTimeoutSeconds = 30f;

        [Header("조작")]
        [Tooltip("데모 시작/정지 토글 키.")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.F9;

        /// <summary>리허설에서 자동 산출 앵커가 나쁜 좌석만 수동 지정하는 항목.</summary>
        [Serializable]
        public struct AnchorOverride
        {
            public string seatName;
            public Vector3 position;
        }

        /// <summary>핸드오프 앵커 배치 전략 — 리허설 A/B 비교용 (배치가 사이클마다 바꿔 끼운다).</summary>
        public enum AnchorStrategy
        {
            /// <summary>정면(배선대 방향) 기본 + 옆 손님 25° 원뿔 회피 각도 탐색.</summary>
            AngleSearch,
            /// <summary>단순 정면(배선대 방향) 고정 — 4차 리허설과 동일 조건.</summary>
            Frontal,
        }

        /// <summary>서빙 1사이클의 채점 결과 — 리허설 배치가 집계한다.</summary>
        [Serializable]
        public struct DemoCycleResult
        {
            public bool served;
            public bool wrongServe;
            public int targetOrderNumber;
            public float elapsedSeconds;
            public string anchorStrategy;

            /// <summary>success / wrong_serve / vla_timeout_exhausted / target_left / tray_lost /
            /// pickup_failed / mat_navigate_failed / anchor_navigate_failed / tray_wait_timeout</summary>
            public string detail;

            /// <summary>픽업을 누가 했는가 — model(모델 성공) / fallback(모델 실패 후 대본) /
            /// script(모델 픽업 꺼짐) / carried(직전 사이클에서 이미 들고 있었음).
            /// 서빙 성공률과 분리해 집계하려고 따로 남긴다.</summary>
            public string pickupMode;
        }

        /// <summary>현재 사이클에서 오배달이 확정됐는가 — ServeCycle이 구독으로 세우고 RunVlaAttempt가 읽는다.</summary>
        private bool _wrongServeThisCycle;
        private Customer _vlaLockedCustomer;

        private AI_Movement _movement;
        private AICameraRig _cameraRig;
        private NavMeshSurface _surface;

        // 이동 실패 복구용 기준 자세 (EnsureReady에서 1회 캡처)
        private bool _homePoseCaptured;
        private Vector3 _homePosition;
        private Quaternion _homeRotation;
        private Coroutine _loop;

        // 경유점 추종 상태 — NavigateTo 코루틴만 읽고 쓴다.
        // 필드 초기화식에서 만들면 안 된다: NavMeshPath 생성자는 유니티 API라 MonoBehaviour
        // 생성 타이밍에 호출이 금지된다(실측 UnityException). Awake에서 만든다.
        private NavMeshPath _path;
        private ServeModeSeatGuard _seatGuard;
        private TrayStation _trayStation;
        private readonly List<ServingTray> _collectibleTrayBuffer =
            new List<ServingTray>();

        public bool IsDemoRunning => _loop != null;

        private void StartTrayCollectionAuditInternal(int totalEpisodes, int trayAbsentEpisodes,
            Action<TrayCollectionAuditResult> onEpisode, Action<string> onComplete)
        {
            if (_loop != null)
            {
                Debug.LogWarning("[TrayCollectionAudit] 이미 다른 데모 실행 중입니다.");
                return;
            }
            _loop = StartCoroutine(RunTrayCollectionAudit(
                totalEpisodes, trayAbsentEpisodes, onEpisode, onComplete));
        }

        private IEnumerator RunTrayCollectionAudit(int totalEpisodes, int trayAbsentEpisodes,
            Action<TrayCollectionAuditResult> onEpisode, Action<string> onComplete)
        {
            if (!EnsureReady())
            {
                _loop = null;
                onComplete?.Invoke("setup_failed");
                yield break;
            }

            int success = 0;
            int falsePositive = 0;
            for (int index = 0; index < totalEpisodes; index++)
            {
                _seatGuard.FillCollectibleEmptyTrays(_collectibleTrayBuffer);
                ServingTray tray = _collectibleTrayBuffer.Count > 0
                    ? _collectibleTrayBuffer[0]
                    : null;
                bool absent = index < trayAbsentEpisodes;
                string group = absent ? "tray_absent" : "tray_present";
                Vector3 target = tray != null
                    ? tray.transform.position + (absent ? Vector3.right * 4f : Vector3.zero)
                    : _trayStation.transform.position + Vector3.right * 4f;
                TrayCollectionAuditResult result = default;
                yield return CollectEmptyTrayCycle(tray, target, group, r => result = r);
                result.episode = index + 1;
                result.group = group;
                result.trayExpected = !absent;
                success += result.returnConfirmed ? 1 : 0;
                falsePositive += result.falsePositiveFires;
                onEpisode?.Invoke(result);
                Debug.Log($"[TrayCollectionAudit] {index + 1}/{totalEpisodes} group={group}, " +
                    $"pickup={result.pickupConfirmed}, return={result.returnConfirmed}, " +
                    $"fires={result.interactFires}, heldTrayFires={result.heldTrayFires}, " +
                    $"falsePositive={result.falsePositiveFires}, detail={result.detail}");
                yield return null;
            }
            string summary = $"[TrayCollectionAudit] 완료 — total={totalEpisodes}, " +
                $"returnSuccess={success}, falsePositiveFires={falsePositive}";
            Debug.Log(summary);
            _loop = null;
            onComplete?.Invoke(summary);
        }

        /// <summary>트레이 수거 interact 감사 한 회차의 결과다.</summary>
        [Serializable]
        public struct TrayCollectionAuditResult
        {
            public int episode;
            public string group;
            public bool trayExpected;
            public int interactFires;
            public int heldTrayFires;
            public int falsePositiveFires;
            public bool pickupConfirmed;
            public bool returnConfirmed;
            public string detail;
        }

        /// <summary>트레이 있음 5회·트레이 없음 5회의 감사 실행을 시작한다.</summary>
        public void StartTrayCollectionAudit(int totalEpisodes, int trayAbsentEpisodes,
            Action<TrayCollectionAuditResult> onEpisode, Action<string> onComplete)
        {
            if (_loop != null)
            {
                Debug.LogWarning("[TrayCollectionAudit] 이미 다른 데모 실행 중입니다.");
                return;
            }

            _loop = StartCoroutine(RunTrayCollectionAudit(
                totalEpisodes, trayAbsentEpisodes, onEpisode, onComplete));
        }

        private void Awake()
        {
            _path = new NavMeshPath();
        }

        private void Update()
        {
            // 리허설·발표에서 한 키로 켜고 끈다. 편집기 인스펙터 없이도 동작해야 한다.
            if (Input.GetKeyDown(_toggleKey))
            {
                if (IsDemoRunning)
                {
                    StopDemo();
                }
                else
                {
                    StartDemo();
                }
            }
        }

        /// <summary>
        /// 배선 검증(_movement/_cameraRig 확보) + NavMesh 베이크. **사이클 실행 전 반드시 호출돼야 한다**
        /// — F9 루프는 StartDemo가, 리허설 배치는 StartBatch가 부른다. 리허설 경로가 이것을 건너뛰어
        /// _movement 널 참조로 죽은 실측(2026-08-03)이 이 메서드를 공용으로 분리한 이유다.
        /// </summary>
        /// <param name="alignRigToStart">
        /// 시작 시 리그를 배선대 앞 대기 지점으로 정렬할지 여부다.
        /// 기존 데모·리허설 호출은 기본값 true를 사용하고, 음성 서빙 경로는
        /// 현재 위치에서 이동을 시작하기 위해 false를 전달한다.
        /// </param>
        public bool EnsureReady(bool alignRigToStart = true)
        {
            if (!TryValidateSetup(out string error))
            {
                Debug.LogError($"[DemoServeDirector] 시작 불가: {error}");
                return false;
            }

            if (alignRigToStart)
            {
                // 기존 데모·리허설 경로는 배선대 앞 대기 지점에서 시작한다.
                // TeleopWorkerRig가 주방 안쪽에서 시작하는 씬 배치에서도 평가 규약과
                // 동일한 출발점을 보장하고, 해당 위치를 복구용 홈 포즈로 저장한다.
                Vector3 home = ResolveMatStand();
                TeleportRig(home, _movement.transform.rotation);
                _homePosition = home;
                _homeRotation = _movement.transform.rotation;
            }
            else
            {
                // 음성 서빙 경로는 VoiceRigLauncher가 이미 초기 배치를 완료했으므로
                // 현재 위치를 유지한다. 다만 이동 실패 시 복구할 기준 자세는 동일하게
                // 캡처해 기존 복구 파이프라인을 그대로 사용할 수 있게 한다.
                _homePosition = _movement.transform.position;
                _homeRotation = _movement.transform.rotation;
            }

            _homePoseCaptured = true;

            EnsureNavMeshBaked();
            DisableWrongServeForcedDelivery();
            return true;
        }

        /// <summary>데모 루프를 시작한다. 연결 검증에 실패하면 로그만 남기고 시작하지 않는다.</summary>
        public void StartDemo()
        {
            if (IsDemoRunning)
            {
                return;
            }

            if (!EnsureReady())
            {
                return;
            }

            _loop = StartCoroutine(DemoLoop());
            Debug.Log("[DemoServeDirector] 데모 시작 — 서빙 트레이와 수거 가능한 빈 트레이 감시 중.");
        }

        /// <summary>데모 루프를 정지하고 조종권·추론 상태를 정리한다.</summary>
        public void StopDemo()
        {
            if (_loop != null)
            {
                StopCoroutine(_loop);
                _loop = null;
            }

            // StopCoroutine은 finally를 실행하지 않으므로(러너 AbortRollout과 같은 이유)
            // 남은 소유권을 여기서 직접 정리한다 — 추론·이동 입력·디버그 조작 억제.
            if (_policy != null)
            {
                _policy.ActionsSuspended = false;
                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }
            }
            _fsmDriver?.EndRollout();
            _v2VlmDriver?.EndRollout();

            if (_movement != null)
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
            }

            Debug.Log("[DemoServeDirector] 데모 정지.");
        }

        private bool TryValidateSetup(out string error)
        {
            if (_movement == null)
            {
                _movement = _policyRig != null
                    ? _policyRig.GetComponentInChildren<AI_Movement>()
                    : FindFirstObjectByType<AI_Movement>(FindObjectsInactive.Exclude);
            }

            if (_movement == null) { error = "AI_Movement(정책 리그) 미발견"; return false; }
            if (_policy == null) { error = "VlaInferenceClient 미연결"; return false; }
            if (!_v2OracleHintMode && _fsmDriver == null) { error = "VLM FSM 드라이버 미연결"; return false; }
            if (_policy.IsRunning) { error = "이미 추론이 구동 중입니다"; return false; }
            if (_hintCamera == null) { error = "VLM 관측 카메라 미연결"; return false; }

            _cameraRig = _hintCamera.GetComponent<AICameraRig>();
            if (_cameraRig == null) { error = "VLM 관측 카메라에 AICameraRig 없음 — pitch 초기화 불가"; return false; }

            if (OrderManager.Instance == null) { error = "OrderManager가 씬에 없습니다"; return false; }
            if (GameObject.Find(SERVING_MAT_NAME) == null) { error = $"{SERVING_MAT_NAME} 미발견"; return false; }

            _seatGuard = FindFirstObjectByType<ServeModeSeatGuard>(FindObjectsInactive.Include);
            if (_seatGuard == null) { error = "ServeModeSeatGuard 미발견 — 빈 트레이 후보 판정 불가"; return false; }
            _trayStation = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            if (_trayStation == null) { error = "TrayStation 미발견 — 빈 트레이 반납 불가"; return false; }

            error = string.Empty;
            return true;
        }

        // ──────────────────────────── NavMesh ────────────────────────────

        // 아래 세 상수가 정의하는 "홀 박스"가 곧 **베이크 경계**다 (2026-08-07 홀 전용 회귀).
        // 한때 전역 베이크 + 홀 밖 고비용 영역 방식을 썼으나(주방 진입 시 복구 경로 확보 목적),
        // 주방·매장 밖에 메시가 깔리는 것 자체가 요구사항 위반이라 홀 전용으로 되돌렸다.
        // 리그가 VLA 창에 홀 밖으로 나가면 대본 이동이 실패하며, 배치의 RecoverActorToHome이 복구한다.

        /// <summary>홀 박스의 XZ 여유(미터) — 벽은 물리 콜라이더가 막아주므로 박스가 벽을 넘어도
        /// 무해하고, 실제 누출구는 주방·출입문 방향뿐이라 그 두 면만 절단면이 책임진다.
        /// 1.2→3.0 (2026-08-05): 1.2는 좌석 주변만 남겨 홀 가장자리·창가 통로가 잘렸다(사용자 확인).</summary>
        private const float HALL_BAKE_MARGIN = 3.0f;

        /// <summary>주방 방향 절단면이 배선대 앞 대기 지점 뒤로 남기는 여유(미터).</summary>
        private const float KITCHEN_CUT_SLACK = 0.6f;

        /// <summary>출입문(길) 방향 절단면이 최전방 좌석 앞으로 남기는 통행 여유(미터).
        /// 1.0→3.5 (2026-08-05): 홀 앞쪽 통로(좌석~출입문 사이)도 걷기 영역이어야 한다 — 3.5면
        /// 절단면이 z≈0.5로 전면 벽(z=0) 안쪽·출입문 문턱(z=1.2) 직전이라 길로는 안 샌다.</summary>
        private const float ENTRANCE_CUT_SLACK = 3.5f;

        /// <summary>홀(걷기 기본) 영역 마스크 — 목적지·후보 지점 샘플링에 쓴다. 홀 전용 베이크에서는
        /// 모든 메시가 이 영역이라 AllAreas와 사실상 같지만, 호출 규약을 흔들지 않으려 유지한다.</summary>
        private const int HALL_AREA_MASK = 1 << 0;

        /// <summary>길 방향 판별용 가로등 프랍 접두사 — DayNightVisuals의 자동 탐색 규약과 동일.</summary>
        private const string STREET_LAMP_PREFIX = "street lamp";

        /// <summary>
        /// 런타임 베이크 — 물리 콜라이더 기준. 손님이 스폰되기 전(데모 시작 시점)에
        /// 한 번만 굽는다: 움직이는 손님 콜라이더가 베이크에 섞이면 그 자리가 영구 구멍이 된다.
        ///
        /// **홀 전용 베이크** (2026-08-07 회귀). 볼륨 = 홀 박스(좌석 + 대기 지점 + 여유)에서
        /// 주방·출입문 방향을 절단면으로 자른 범위. 주방·매장 밖에는 메시를 아예 깔지 않는다 —
        /// 리그가 홀 밖에 서면 경로 계산이 실패하지만, 그 복구는 배치의 RecoverActorToHome이 맡는다.
        /// (한때 전역 베이크 + 고비용 영역 방식으로 이 실패를 없앴으나, 홀 밖 메시 자체가
        /// 요구사항 위반이라 되돌렸다 — 클래스 상단 홀 박스 상수 주석 참조.)
        ///
        /// 볼륨 **높이 1m는 그대로 유지**한다 — 이건 절약이 아니라 테이블 상판(~0.75m)·
        /// 배선대 상판(~0.9m)을 걷기 영역에서 빼는 장치다. 씬 전역(CollectObjects.All)으로
        /// 바꾸면 천장고가 충분한 실내에서 상판이 걷기 섬(island)이 되어 경로가 상판을 탄다.
        /// </summary>
        private void EnsureNavMeshBaked()
        {
            if (_surface != null)
            {
                return;
            }

            // 홀 경계 계산 — 씬 좌표 하드코딩 대신 실제 오브젝트 배치에서 유도한다.
            // 배선대 자체가 아니라 그 **앞 대기 지점**(ResolveMatStand)을 넣는다: 목적지는 어차피
            // 대기 지점이고(도착 샘플링 2m), 배선대 좌표를 넣으면 여유 마진이 주방까지 번진다.
            Vector3 stand = ResolveMatStand();
            var hall = new Bounds(_movement.transform.position, Vector3.zero);
            var seatBounds = new Bounds();
            Vector3 seatCentroid = Vector3.zero;
            int seatCount = 0;
            foreach (Seat seat in FindObjectsByType<Seat>(FindObjectsSortMode.None))
            {
                // SeatGuard의 더미 Seat는 실제 좌석이 아니라 원점(0,0,0)에 생성되는 재배정 차단용
                // 소품이다 — 경계에 섞이면 박스가 가게 앞-왼쪽 모서리까지 끌려가 길바닥이 걷기
                // 영역에 포함된다 (2026-08-05 베이크 진단 실측: seats=13개, min=(0,0,0)).
                if (seat.name.StartsWith("SeatGuard_", StringComparison.Ordinal))
                {
                    continue;
                }

                Vector3 seatPos = seat.transform.position;
                if (seatCount == 0) { seatBounds = new Bounds(seatPos, Vector3.zero); }
                else { seatBounds.Encapsulate(seatPos); }
                hall.Encapsulate(seatPos);
                seatCentroid += seatPos;
                seatCount++;
            }

            hall.Encapsulate(stand);
            hall.Expand(new Vector3(HALL_BAKE_MARGIN * 2f, 0f, HALL_BAKE_MARGIN * 2f));

            if (seatCount > 0)
            {
                seatCentroid /= seatCount;
                Vector3 min = hall.min;
                Vector3 max = hall.max;

                // ① 주방 차단 — "좌석 중심 → 대기 지점" 방향의 면을 대기 지점 바로 뒤에서 자른다.
                // 대기 지점은 걷기 영역에 남고, 그 너머(배선대·주방 바닥)는 볼륨 밖이 된다.
                Vector3 toMat = stand - seatCentroid;
                if (Mathf.Abs(toMat.x) >= Mathf.Abs(toMat.z))
                {
                    if (toMat.x > 0f) { max.x = stand.x + KITCHEN_CUT_SLACK; }
                    else { min.x = stand.x - KITCHEN_CUT_SLACK; }
                }
                else
                {
                    if (toMat.z > 0f) { max.z = stand.z + KITCHEN_CUT_SLACK; }
                    else { min.z = stand.z - KITCHEN_CUT_SLACK; }
                }

                // ② 출입문 차단 — 가로등 프랍(street lamp*, DayNightVisuals와 동일 규약)은 길을 따라
                // **일렬로** 늘어서 있으므로, 퍼짐이 작은 축이 "가게→길" 방향 축이다. 그쪽 면을
                // 최전방 좌석 + 여유에서 잘라 출입문 틈으로 볼륨이 새는 것을 막는다.
                // (중심 방향 판별은 가로등 열이 x로 100m+ 뻗어 있어 축을 오판했다 — 2026-08-05 씬 실측 후 교체)
                var lampBounds = new Bounds();
                Vector3 lampCentroid = Vector3.zero;
                int lampCount = 0;
                foreach (Transform prop in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if (prop.name.StartsWith(STREET_LAMP_PREFIX, StringComparison.OrdinalIgnoreCase))
                    {
                        if (lampCount == 0) { lampBounds = new Bounds(prop.position, Vector3.zero); }
                        else { lampBounds.Encapsulate(prop.position); }
                        lampCentroid += prop.position;
                        lampCount++;
                    }
                }

                if (lampCount > 0)
                {
                    lampCentroid /= lampCount;
                    if (lampBounds.size.x >= lampBounds.size.z)
                    {
                        // 가로등 열이 x축을 따라 뻗음 → 길은 z 방향 어느 한쪽에 있다.
                        if (lampCentroid.z > seatCentroid.z) { max.z = Mathf.Min(max.z, seatBounds.max.z + ENTRANCE_CUT_SLACK); }
                        else { min.z = Mathf.Max(min.z, seatBounds.min.z - ENTRANCE_CUT_SLACK); }
                    }
                    else
                    {
                        if (lampCentroid.x > seatCentroid.x) { max.x = Mathf.Min(max.x, seatBounds.max.x + ENTRANCE_CUT_SLACK); }
                        else { min.x = Mathf.Max(min.x, seatBounds.min.x - ENTRANCE_CUT_SLACK); }
                    }
                }

                hall.SetMinMax(min, max);

                // 진단 (볼륨이 기대와 다를 때 원인 특정용): 각 입력점과 절단 근거를 함께 남긴다.
                Debug.Log($"[DemoServeDirector] 베이크 진단 — rig={_movement.transform.position:F1}, " +
                          $"stand={stand:F1}, seats={seatCount}개 [{seatBounds.min:F1}~{seatBounds.max:F1}], " +
                          $"lamps={lampCount}개(span {lampBounds.size.x:F0}×{lampBounds.size.z:F0})");
            }
            else
            {
                Debug.LogWarning("[DemoServeDirector] 베이크 진단 — Seat을 하나도 찾지 못해 절단 없이 굽습니다.");
            }

            // 바닥 기준 y — 볼륨 높이 1m(±0.5m)로 바닥은 포함하되 상판류는 상단 밖으로 밀어낸다.
            float floorY = _movement.transform.position.y;

            var surfaceObject = new GameObject("DemoNavMeshSurface");
            surfaceObject.transform.position = new Vector3(hall.center.x, floorY, hall.center.z);

            _surface = surfaceObject.AddComponent<NavMeshSurface>();
            _surface.collectObjects = CollectObjects.Volume;
            _surface.center = Vector3.zero;
            _surface.size = new Vector3(hall.size.x, 1f, hall.size.z);
            _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            float started = Time.realtimeSinceStartup;
            _surface.BuildNavMesh();
            Debug.Log($"[DemoServeDirector] NavMesh 홀 전용 베이크 완료 ({Time.realtimeSinceStartup - started:F2}초) — " +
                      $"x[{hall.min.x:F1}..{hall.max.x:F1}] z[{hall.min.z:F1}..{hall.max.z:F1}]. " +
                      "기대값: 주방(절단면 뒤)·매장 밖에는 메시가 없어야 한다.");
        }

        /// <summary>
        /// 수집 모드용 오배식 강제 전달을 데모에서 끈다 — 본편 규칙(잘못된 트레이는 거절)으로 동작시킨다.
        /// 핸들러의 폴링은 Start 코루틴이라 enabled=false로는 멈추지 않으므로 컴포넌트를 파괴한다
        /// (런타임 전용 — 씬 파일·수집 모드는 무손상). ServeCycle의 구독 코드는 null을 허용한다.
        /// </summary>
        private void DisableWrongServeForcedDelivery()
        {
            ServeModeWrongServeHandler handler =
                FindFirstObjectByType<ServeModeWrongServeHandler>(FindObjectsInactive.Include);
            if (handler != null)
            {
                Destroy(handler);
                Debug.Log("[DemoServeDirector] 오배식 강제 전달 비활성화 — 잘못된 서빙은 본편 규칙대로 거절만 된다.");
            }
        }

        /// <summary>
        /// 이동 실패(문틀 끼임 등) 후 리그를 시작 자세로 복귀시킨다 — 낀 몸이 다음 판까지 이어져
        /// 배치 전체가 연쇄 실패하는 것을 한 판 손실로 끊는 보험. CharacterController가 켜진 채
        /// transform을 옮기면 내부 위치가 되돌리므로 잠시 끄고 옮긴다.
        /// </summary>
        public void RecoverActorToHome()
        {
            if (!_homePoseCaptured || _movement == null)
            {
                return;
            }

            TeleportRig(_homePosition, _homeRotation);
            Debug.LogWarning("[DemoServeDirector] 이동 실패 복구 — 리그를 배선대 앞 시작 지점으로 순간이동.");
        }

        /// <summary>CharacterController가 켜진 채 transform을 옮기면 내부 위치가 되돌리므로 잠시 끄고 옮긴다.</summary>
        private void TeleportRig(Vector3 position, Quaternion rotation)
        {
            var controller = _movement.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
            }

            _movement.transform.SetPositionAndRotation(position, rotation);

            if (controller != null)
            {
                controller.enabled = true;
            }
        }

        // ──────────────────────────── 메인 루프 ────────────────────────────

        private IEnumerator DemoLoop()
        {
            while (true)
            {
                // 식사를 마친 빈 트레이를 우선 처리한다. 후보 선택은 작업 디스패치용일 뿐,
                // 좌표·좌석·Transform은 VLM/FSM/VLA에 전달하지 않는다.
                // V2 힌트 모드에서는 건너뛴다 — 수거 지시문(COLLECT 계열)이 FSM/VLM 전용이다.
                if (!_v2OracleHintMode && TryGetCollectibleEmptyTray(out ServingTray emptyTray))
                {
                    yield return CollectEmptyTrayCycle(emptyTray);
                    continue;
                }

                ServingTray readyTray = FindReadyTrayOnMat(out int orderNumber);
                if (readyTray != null)
                {
                    Order order = FindActiveOrder(orderNumber);
                    if (order != null && TryGetSeatedCustomerSeat(order, out _))
                    {
                        yield return ServeCycle(order, readyTray, null);
                        continue;
                    }
                }

                yield return null;
            }
        }

        private bool TryGetCollectibleEmptyTray(out ServingTray tray)
        {
            tray = null;
            if (_seatGuard == null)
            {
                return false;
            }
            _seatGuard.FillCollectibleEmptyTrays(_collectibleTrayBuffer);
            for (int index = 0; index < _collectibleTrayBuffer.Count; index++)
            {
                ServingTray candidate = _collectibleTrayBuffer[index];
                if (candidate != null && !candidate.HasLoadedItems)
                {
                    tray = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 빈 트레이 1개를 수거·반납한다. 후보 집합은 성공/오집기 판정에만 쓰며 VLM과 VLA에는
        /// 오브젝트 참조나 위치를 넘기지 않는다. 두 모델은 실제 1인칭 화면과 FSM 문자열만 받는다.
        /// </summary>
        private IEnumerator CollectEmptyTrayCycle(ServingTray dispatchedTray)
        {
            Vector3 target = dispatchedTray != null
                ? dispatchedTray.transform.position
                : _movement.transform.position + _movement.transform.forward * 3f;
            yield return CollectEmptyTrayCycle(
                dispatchedTray, target, "tray_present", null);
        }

        private IEnumerator CollectEmptyTrayCycle(
            ServingTray dispatchedTray,
            Vector3 observationTarget,
            string auditGroup,
            Action<TrayCollectionAuditResult> onDone)
        {
            _seatGuard.FillCollectibleEmptyTrays(_collectibleTrayBuffer);
            var eligibleTrays = new HashSet<ServingTray>(_collectibleTrayBuffer);
            if (dispatchedTray != null && !eligibleTrays.Contains(dispatchedTray))
            {
                yield break;
            }
            if (_movement.IsHoldingItem)
            {
                Debug.LogWarning("[DemoServeDirector] 빈 트레이 수거 시작 시 손이 차 있어 이번 후보를 건너뜁니다.");
                yield break;
            }
            if (!_fsmDriver.TryBeginCollection(out string fsmError))
            {
                Debug.LogWarning("[DemoServeDirector] VLM 트레이 수거 시작 실패: " + fsmError);
                yield break;
            }

            bool approachedTray = false;
            bool approachedStation = false;
            bool pickupConfirmed = false;
            bool returnConfirmed = false;
            int firesBefore = 0;
            int heldTrayFires = 0;
            int falsePositiveFires = 0;
            void OnAuditInteraction(InteractionAuditEvent audit)
            {
                if (audit.HeldTray)
                {
                    heldTrayFires++;
                }
                // 트레이가 없는 조건에서는 FSM 단계와 관계없이 손에 트레이가 없는 interact 발화를 오탐으로 집계한다.
                // VLA가 RECHECK_EMPTY_TRAY에서도 interact를 출력할 수 있으므로 APPROACH 단계만 검사하면 누락된다.
                if (audit.AuditGroup == "tray_absent" && !audit.HeldTray)
                {
                    falsePositiveFires++;
                }
            }

            _policy.AuditGroup = auditGroup;
            _policy.AuditTargetPosition = observationTarget;
            _policy.HasAuditTarget = true;
            _policy.InteractionAudited += OnAuditInteraction;

            // 모든 회차가 같은 관측 계약을 사용하도록 먼저 3m 지점까지 NavMesh로 이동한다.
            Vector3 trayApproach = ResolveApproachPosition(observationTarget, _collectApproachDistanceMeters);
            bool trayArrived = false;
            yield return NavigateTo(trayApproach, ok => trayArrived = ok);
            if (!trayArrived)
            {
                onDone?.Invoke(new TrayCollectionAuditResult
                {
                    group = auditGroup,
                    trayExpected = dispatchedTray != null,
                    detail = "tray_approach_failed"
                });
                _policy.InteractionAudited -= OnAuditInteraction;
                yield break;
            }
            FaceTowardHorizontal(observationTarget);
            AimCameraAtTarget(observationTarget);
            approachedTray = true;

            _movement.DebugControlSuppressed = true;
            ServingTray pickedTray = null;
            string endReason = "timeout";
            try
            {
                _policy.StartInference();
                firesBefore = _policy.InteractFireCount;
                float connectDeadline = Time.unscaledTime + _vlaConnectTimeoutSeconds;
                while (!_policy.IsRunning && Time.unscaledTime < connectDeadline)
                {
                    yield return null;
                }
                if (!_policy.IsRunning)
                {
                    endReason = "vla_connect_failed";
                    yield break;
                }

                float started = Time.unscaledTime;
                while (Time.unscaledTime - started < _collectTimeoutSeconds)
                {
                    PickupableItem heldItem = _movement.HeldItem;
                    ServingTray heldTray = heldItem != null
                        ? heldItem.GetComponent<ServingTray>()
                        : null;
                    bool heldTrayIsEmpty = heldTray != null && !heldTray.HasLoadedItems;

                    if (heldItem != null && heldTray == null)
                    {
                        endReason = "wrong_object";
                        break;
                    }
                    if (heldTray != null &&
                        (!heldTrayIsEmpty || !eligibleTrays.Contains(heldTray)))
                    {
                        endReason = "wrong_or_loaded_tray";
                        break;
                    }
                if (pickedTray == null && heldTrayIsEmpty)
                {
                    pickedTray = heldTray;
                    pickupConfirmed = true;
                    Debug.Log($"[DemoServeDirector] VLM 빈 트레이 픽업 확인 — {pickedTray.name}");
                }

                if (pickedTray != null && !approachedStation && _trayStation != null)
                {
                    _policy.ActionsSuspended = true;
                    _policy.InteractionsSuspended = true;
                    Vector3 stationApproach = ResolveApproachPosition(
                        _trayStation.transform.position, _collectReturnApproachDistanceMeters);
                    bool stationArrived = false;
                    yield return NavigateTo(stationApproach, ok => stationArrived = ok);
                    if (!stationArrived)
                    {
                        endReason = "return_approach_failed";
                        break;
                    }
                    FaceTowardHorizontal(_trayStation.transform.position);
                    AimCameraAtTarget(_trayStation.transform.position);
                    _policy.InteractionsSuspended = false;
                    _policy.ActionsSuspended = false;
                    approachedStation = true;
                    Debug.Log(
                        $"[TrayCollectionAudit] 반납 스테이션 2m 선행 접근 완료 — group={auditGroup}");
                }

                    _fsmDriver.Tick(heldTray != null, heldTrayIsEmpty);

                    if (_fsmDriver.HasFatalVlmError)
                    {
                        endReason = "vlm_fatal";
                        break;
                    }

                    if (pickedTray != null && _trayStation != null &&
                        pickedTray.transform.IsChildOf(_trayStation.transform))
                    {
                        endReason = "success";
                        returnConfirmed = true;
                        break;
                    }
                    yield return null;
                }
            }
            finally
            {
                Debug.Log(
                    $"[DemoServeDirector] VLM 트레이 수거 종료 — 사유={endReason}, " +
                    $"발화={_policy.InteractFireCount - firesBefore}회, " +
                    $"FSM=\"{_fsmDriver.CurrentInstruction}\", " +
                    $"VLM=\"{_fsmDriver.LastVlmStatus}\"");
                _policy.InteractionAudited -= OnAuditInteraction;
                _policy.AuditGroup = string.Empty;
                _policy.HasAuditTarget = false;
                _fsmDriver.EndRollout();
                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
                if (endReason != "success" && _movement.IsHoldingItem)
                {
                    ReturnStaleHeldItem();
                }
                onDone?.Invoke(new TrayCollectionAuditResult
                {
                    group = auditGroup,
                    trayExpected = dispatchedTray != null,
                    interactFires = _policy.InteractFireCount - firesBefore,
                    heldTrayFires = heldTrayFires,
                    falsePositiveFires = falsePositiveFires,
                    pickupConfirmed = pickupConfirmed,
                    returnConfirmed = returnConfirmed,
                    detail = endReason + (approachedTray && approachedStation ? "_after_navmesh" : string.Empty)
                });
            }
        }

        /// <summary>
        /// 배선대 감시 → 서빙 1사이클의 단위 실행. F9 루프와 리허설 배치가 공유한다.
        /// 결과는 <paramref name="onDone"/>으로 보고한다 (배치 집계용, null 허용).
        /// </summary>
        public IEnumerator RunOneCycle(float trayWaitTimeoutSeconds, Action<DemoCycleResult> onDone)
        {
            float waitStarted = Time.time;
            while (true)
            {
                if (Time.time - waitStarted > trayWaitTimeoutSeconds)
                {
                    onDone?.Invoke(new DemoCycleResult { detail = "tray_wait_timeout" });
                    yield break;
                }

                // ① 배선대 감시 — 깔개 위에 번호 트레이가 올라오면 서빙 사이클 시작.
                ServingTray readyTray = FindReadyTrayOnMat(out int orderNumber);
                if (readyTray == null)
                {
                    yield return null;
                    continue;
                }

                if (_v2ModelTargetSearch)
                {
                    bool screenArrived = false;
                    yield return NavigateTo(ResolveMatStand(), ok => screenArrived = ok);
                    if (!screenArrived)
                    {
                        onDone?.Invoke(new DemoCycleResult
                        {
                            detail = "tray_number_observation_navigate_failed",
                            elapsedSeconds = Time.time - waitStarted
                        });
                        yield break;
                    }

                    AimCameraAtOrderScreen();
                    int vlmOrderNumber = 0;
                    yield return ReadTrayNumberFromVlm(number => vlmOrderNumber = number);
                    orderNumber = vlmOrderNumber;
                    if (orderNumber <= 0)
                    {
                        onDone?.Invoke(new DemoCycleResult
                        {
                            detail = "vlm_tray_number_unreadable",
                            elapsedSeconds = Time.time - waitStarted
                        });
                        yield break;
                    }
                }

                Order order = FindActiveOrder(orderNumber);
                if (order == null || !TryGetSeatedCustomerSeat(order, out _))
                {
                    // 트레이는 있는데 주문이 죽어 있거나 손님이 좌석에 없으면(취소·퇴장 중)
                    // 게임 쪽 회수를 기다린다 — 퇴장하는 손님에게 출발하면 안 된다.
                    yield return new WaitForSeconds(1f);
                    continue;
                }

                yield return ServeCycle(order, readyTray, onDone);
                yield break;
            }
        }

        /// <summary>서빙 1사이클: 픽업 → 앵커 이동 → 핸드오프 → VLA (+ 폴백). 결과는 finally에서 보고한다.</summary>
        private IEnumerator ServeCycle(Order order, ServingTray readyTray, Action<DemoCycleResult> onDone)
        {
            // 대본 주행 동안 디버그 키보드가 SetMoveInput을 덮어쓰지 않게 한다 (AIExecutor와 같은 규약).
            _movement.DebugControlSuppressed = true;

            var result = new DemoCycleResult
            {
                targetOrderNumber = order.Number,
                anchorStrategy = _anchorStrategy.ToString()
            };
            float cycleStarted = Time.time;

            // 진단: 사이클 시작 시 손 상태 — "빈손"이 아니면 이전 사이클의 상태 누수다.
            Debug.Log($"[DemoServeDirector] 사이클 시작 — 주문 #{order.Number}, 전략={_anchorStrategy}, " +
                      $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");

            // 오배달 신호는 사이클 전체에서 관찰한다 — RunVlaAttempt가 즉시 중단에 쓰고, 집계에 기록된다.
            _wrongServeThisCycle = false;
            ServeModeWrongServeHandler wrongServeHandler =
                FindFirstObjectByType<ServeModeWrongServeHandler>(FindObjectsInactive.Include);
            Action<ServeModeWrongServeEvidence> onWrongServe = _ => _wrongServeThisCycle = true;
            if (wrongServeHandler != null)
            {
                wrongServeHandler.WrongServeConfirmed += onWrongServe;
            }

            bool cycleDone = false;
            try
            {
                // ② NAVIGATE 1/2 — 픽업 출발점으로.
                //
                // 모델 픽업일 때는 대본이 배선대 앞까지 데려다주지 않는다. 수집 때 시작점·방향을
                // 랜덤화했으므로(사용자 확인, 2026-08-06) 평가도 같은 분포여야 한다 —
                // 대기 지점에 세우고 트레이까지 조준해 주면 픽업이 "발화 1회"로 축소돼
                // 측정이 무의미해진다(직전 배치 실측: 오라클 확정 127/1틱, 발화 0~1회, 9/9 성공).
                // 랜덤 시작에서는 탐색·접근·조준·집기가 모두 모델 몫이 된다.
                Vector3 matStand = ResolveMatStand();
                bool arrived = false;
                if (_modelPickup)
                {
                    ApplyRandomPickupStart(matStand);
                    arrived = true;   // 대본 이동이 없으므로 접근 실패도 없다
                }
                else
                {
                    yield return NavigateTo(matStand, ok => arrived = ok);
                    if (!arrived)
                    {
                        Debug.LogWarning("[DemoServeDirector] 배선대 접근 실패 — 사이클 중단.");
                        result.detail = "mat_navigate_failed";
                        yield break;
                    }
                }

                // 직전 사이클이 실패해 손에 낡은 트레이가 남아 있으면 게임의 반납 경로로 비운다 —
                // 손이 차 있으면 TryPickup이 영원히 실패해 데모 루프가 잠긴다 (러너 ResetHall과 같은 처리).
                if (_movement.IsHoldingItem && !IsTargetTray(_movement.HeldItem, order.Number))
                {
                    ReturnStaleHeldItem();
                }

                // 픽업 — ① 모델(FSM ACQUIRE_SERVING_TRAY) → ② 실패 시 대본 폴백.
                //
                // 모델에게 여는 이유: ACQUIRE_SERVING_TRAY는 FSM 계약·학습 데이터에 있는 단계이고,
                // 데모가 이를 대본으로 처리한 것은 V2 시절 "서빙 실력만 분리 측정" 목적의 한시 조치였다.
                // 폴백을 남기는 이유: 픽업 실패가 판을 죽이면 서빙 성공률이 픽업 실패에 오염된다 —
                // 두 능력을 한 배치에서 따로 재려고 픽업 결과는 pickupMode로 분리 집계한다.
                //
                // 대본 폴백은 TryPickup("2m 최근접")이 아니라 **타깃 트레이를 직접 건넨다**(TryReceiveItem,
                // 본편 Actor 규약). 최근접 방식은 10회 리허설에서 4회 실패했다(2026-08-03 실측):
                // 정지 위치 오차로 트레이가 2m 경계 밖이거나(3회), 옆의 다른 트레이를 집었다(1회).
                bool picked = IsTargetTray(_movement.HeldItem, order.Number);
                if (picked)
                {
                    // 직전 실패 사이클에서 이미 타깃 트레이를 들고 있으면 그대로 쓴다.
                    result.pickupMode = "carried";
                }
                else if (_modelPickup && readyTray != null)
                {
                    bool modelPicked = false;
                    yield return RunVlaPickupAttempt(order, readyTray, ok => modelPicked = ok);
                    picked = modelPicked;
                    result.pickupMode = modelPicked ? "model" : "model_failed";
                }

                // 모델 픽업 모드에서는 VLA가 실패해도 코드가 트레이를 대신 집지 않는다.
                if (!picked && readyTray != null && !_modelPickup)
                {
                    // 폴백 — 모델이 배선대에서 멀어졌을 수 있으므로 대기 지점으로 복귀 후 건넨다
                    // (TryReceiveItem 자체는 거리 제약이 없지만, 다음 단계 출발점을 학습 분포와 맞춘다).
                    yield return NavigateTo(matStand, _ => { });
                    FaceTowardHorizontal(readyTray.transform.position);
                    picked = _movement.TryReceiveItem(readyTray.GetComponent<PickupableItem>());
                    if (string.IsNullOrEmpty(result.pickupMode))
                    {
                        result.pickupMode = "script";
                    }
                }

                Debug.Log($"[DemoServeDirector] 픽업 결과 — 성공={picked}, 경로={result.pickupMode}, " +
                          $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");

                if (!picked || !IsTargetTray(_movement.HeldItem, order.Number))
                {
                    Debug.LogWarning($"[DemoServeDirector] 트레이 픽업 실패 (집은 것: " +
                        $"{(_movement.HeldItem != null ? _movement.HeldItem.name : "없음")}) — 사이클 중단.");
                    if (_movement.IsHoldingItem)
                    {
                        _movement.TryPlace();   // 엉뚱한 것을 집었으면 게임의 배치 경로로 되돌린다
                    }
                    result.detail = "pickup_failed";
                    yield break;
                }

                // ② NAVIGATE 2/2 — 좌석 앞 핸드오프 앵커로. (픽업 사이 손님이 사라졌거나
                // 퇴장 중일 수 있다 — 착석 검증 없이는 나가는 손님을 따라 매장 밖으로 간다)
                Customer navigationTarget = order.Customer;
                if (_v2ModelTargetSearch)
                {
                    navigationTarget = null;
                    yield return RunVlaCustomerTargetSearch(
                        order.Number,
                        target =>
                        {
                            navigationTarget = target;
                            _vlaLockedCustomer = target;
                        });
                    if (navigationTarget == null)
                    {
                        Debug.LogWarning("[DemoServeDirector] VLA가 손님 배지를 잠그지 못했습니다.");
                        result.detail = "vla_target_search_timeout";
                        yield break;
                    }
                }

                if (order.State == OrderState.Cancelled || navigationTarget == null)
                {
                    Debug.LogWarning("[DemoServeDirector] 탐색 대상 손님이 사라졌습니다.");
                    result.detail = "target_left";
                    yield break;
                }

                Seat targetSeat = ServeModeReflection.GetField<Seat>(navigationTarget, "_seat");
                if (targetSeat == null)
                {
                    result.detail = "target_left";
                    yield break;
                }

                Vector3 anchor = ResolveHandoffAnchor(targetSeat, navigationTarget);
                arrived = false;
                yield return NavigateTo(anchor, ok => arrived = ok);
                if (!arrived)
                {
                    Debug.LogWarning("[DemoServeDirector] 핸드오프 앵커 접근 실패 — 사이클 중단.");
                    result.detail = "anchor_navigate_failed";
                    yield break;
                }

                // ③④⑤ HANDOFF + VLA + 폴백 — 총 시도 수 = 1 + 재시도.
                for (int attempt = 0; attempt <= _vlaRetryCount && !cycleDone; attempt++)
                {
                    if (order.Customer == null || order.State == OrderState.Cancelled)
                    {
                        Debug.LogWarning("[DemoServeDirector] 타깃 손님이 사라져 사이클 중단.");
                        result.detail = "target_left";
                        yield break;
                    }

                    bool served = false;
                    yield return RunVlaAttempt(order, ok => served = ok);

                    if (served)
                    {
                        Debug.Log($"[DemoServeDirector] 주문 #{order.Number} 서빙 성공 (시도 {attempt + 1}회째).");
                        cycleDone = true;   // yield break가 아니라 플래그 — finally 뒤의 복귀 블록까지 진행한다
                        break;
                    }

                    // 폴백 — 트레이를 여전히 들고 있어야만 재시도가 성립한다
                    // (서빙 트레이 보유 중 interact는 서빙 판정뿐이라 손에서 떠날 일은 없지만, 방어적으로 확인).
                    if (!IsTargetTray(_movement.HeldItem, order.Number))
                    {
                        Debug.LogWarning("[DemoServeDirector] 타깃 트레이를 잃어 재시도 불가 — 사이클 중단.");
                        result.detail = _wrongServeThisCycle ? "wrong_serve" : "tray_lost";
                        yield break;
                    }

                    if (attempt < _vlaRetryCount)
                    {
                        Debug.LogWarning($"[DemoServeDirector] VLA 타임아웃 — 앵커 복귀 후 재시도 ({attempt + 1}/{_vlaRetryCount}).");
                        arrived = false;
                        yield return NavigateTo(anchor, ok => arrived = ok);
                        if (!arrived)
                        {
                            Debug.LogWarning("[DemoServeDirector] 앵커 복귀 실패 — 사이클 중단.");
                            result.detail = "anchor_navigate_failed";
                            yield break;
                        }
                    }
                }

                if (!cycleDone)
                {
                    // 재시도까지 소진 — 최종 처리(스크립트 마무리 vs 실패 처리)는 리허설 후 확정 예정.
                    Debug.LogWarning($"[DemoServeDirector] 주문 #{order.Number} 서빙 실패 (재시도 소진).");
                    result.detail = "vla_timeout_exhausted";
                }
            }
            finally
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;

                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }

                if (wrongServeHandler != null)
                {
                    wrongServeHandler.WrongServeConfirmed -= onWrongServe;
                }

                // 결과 보고는 어떤 경로로 끝나든(yield break 포함) 반드시 한 번 수행한다.
                result.served = cycleDone;
                result.wrongServe = _wrongServeThisCycle;
                result.elapsedSeconds = Time.time - cycleStarted;
                if (cycleDone)
                {
                    result.detail = "success";
                }
                onDone?.Invoke(result);
            }

            // 성공 시 배선대 앞 대기 위치로 복귀해 다음 트레이를 기다린다 (데모 연출 정리용).
            if (cycleDone)
            {
                _movement.DebugControlSuppressed = true;
                yield return NavigateTo(ResolveMatStand(), _ => { });
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
            }
        }

        // ──────────────────────────── FSM 지시문 + 오라클 ────────────────────────────

        /// <summary>FSM 계약 지시문 — `serve customer {N} TASK_STAGE=... VLM_RESULT=...`.</summary>
        private static string BuildFsmInstruction(int orderNumber, string stage, string vlmResult)
        {
            return $"serve customer {orderNumber} TASK_STAGE={stage} VLM_RESULT={vlmResult}";
        }

        /// <summary>
        /// 픽업 오라클 — 학습 라벨러가 ACQUIRE 단계를 **항상 UNCLEAR**로 기록했으므로 그대로 따른다
        /// (2026-08-06 정정: 화면 중앙 기준 CONFIRMED는 학습에 없는 조합이었다).
        /// `_pickupOracleFixedConfirmed`는 "확정 신호를 주면 모델이 집는가"를 보는 진단용 스위치다.
        /// </summary>
        private string ResolvePickupOracleResult()
        {
            return _pickupOracleFixedConfirmed ? RESULT_CONFIRMED : RESULT_UNCLEAR;
        }

        /// <summary>
        /// 픽업 시작 자세를 랜덤화한다 — 배선대 앞 대기 지점 기준 반경 안의 NavMesh 유효 지점 +
        /// 랜덤 yaw + 수평 pitch. 러너의 `ApplySeededStartPose`와 같은 취지(초기 조건 통제 + 분포
        /// 재현)이며, 위치까지 흩는 것은 수집 때의 랜덤 시작을 따른 것이다.
        /// </summary>
        private void ApplyRandomPickupStart(Vector3 matStand)
        {
            Vector3 start = matStand;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float angle = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float radius = UnityEngine.Random.Range(_pickupStartMinRadius, _pickupStartMaxRadius);
                var candidate = new Vector3(
                    matStand.x + Mathf.Cos(angle) * radius,
                    matStand.y,
                    matStand.z + Mathf.Sin(angle) * radius);

                // 홀 NavMesh 위의 지점만 채택한다 — 홀 전용 베이크라 벽 너머·주방은 메시가 없어 걸러진다.
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.6f, HALL_AREA_MASK))
                {
                    start = hit.position;
                    break;
                }
            }

            TeleportRig(start, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));

            // pitch는 수평으로 — 트레이를 조준해 주면 픽업이 발화 1회로 축소된다.
            _cameraRig.ExternalPitchControl = true;   // 마우스가 초기 pitch를 덮어쓰지 않게 선점
            _cameraRig.ApplyPitchDelta(-_cameraRig.PitchDegrees);

            Debug.Log($"[DemoServeDirector] 픽업 시작 자세 랜덤 — 위치={start:F1} " +
                      $"(대기 지점에서 {Vector3.Distance(start, matStand):F1}m), yaw 랜덤, pitch 수평.");
        }

        // ──────────────────────────── 픽업 (ACQUIRE_SERVING_TRAY) ────────────────────────────

        /// <summary>
        /// 모델 픽업 1회: 트레이 조준 스냅 → 오라클 지시문 → 추론 → 손에 타깃 트레이가 들어오면 성공.
        /// 실패해도 사이클을 죽이지 않는다 — 호출부가 대본 폴백으로 이어간다.
        /// </summary>
        private IEnumerator RunVlaPickupAttempt(Order order, ServingTray tray, Action<bool> onDone)
        {
            if (tray == null)
            {
                onDone(false);
                yield break;
            }

            // 시작 자세는 ApplyRandomPickupStart가 이미 랜덤화했다 — 여기서 조준해 주지 않는다.
            //
            // 지시문 규약은 서빙 시도(RunVlaAttempt)와 동일하게 갈린다:
            //   FSM 모드 : TASK_STAGE=ACQUIRE_SERVING_TRAY + 오라클 결과(라벨러 규약상 항상 UNCLEAR).
            //   V2  모드 : 트레이 방향 oracle을 VISUAL_HINT로 — 학습 라벨러가 획득 단계의 힌트
            //             조준 대상을 트레이로 삼았으므로(러너 ComputeOracleHint와 동일) 분포 안이다.
            Transform trayTransform = tray.transform;
            string pickupOracleResult = ResolvePickupOracleResult();
            string lastHint = null;
            string initialInstruction;
            if (_v2OracleHintMode)
            {
                lastHint = ServeModeOracleHint.ComputeVisibleDirection(
                    _hintCamera, trayTransform, TRAY_AIM_HEIGHT);
                initialInstruction = string.Format(
                    ServeModeOracleHint.TEMPLATE, order.Number, lastHint);
            }
            else
            {
                initialInstruction = BuildFsmInstruction(
                    order.Number, STAGE_ACQUIRE_TRAY, pickupOracleResult);
            }

            if (!_policy.TrySetInstruction(initialInstruction))
            {
                _cameraRig.ExternalPitchControl = false;
                Debug.LogWarning("[DemoServeDirector] 픽업 지시문 설정 실패 — 대본 폴백으로 넘어갑니다.");
                onDone(false);
                yield break;
            }

            bool picked = false;
            int confirmedTicks = 0, unclearTicks = 0;
            // 방향 분해 집계 — "확정 0틱"이 조준 실패(left/right)인지 아예 안 보인 것(not_visible)인지
            // 가른다. 전자면 모델의 조준 문제, 후자면 가림·화면 밖 등 기하 문제다.
            int dirLeft = 0, dirCenter = 0, dirRight = 0, dirNotVisible = 0;
            int firesBefore = _policy.InteractFireCount;
            string endReason = "timeout";
            try
            {
                string lastResult = pickupOracleResult;
                int windowCount = Mathf.Max(1, _vlaPickupWindowCount);
                float windowSeconds = Mathf.Min(
                    Mathf.Max(0.1f, _vlaPickupWindowSeconds),
                    Mathf.Max(0.1f, _vlaPickupTimeoutSeconds / windowCount));

                for (int window = 0; window < windowCount && !picked; window++)
                {
                    if (window > 0)
                    {
                        ApplyRandomPickupStart(ResolveMatStand());
                        Debug.Log($"[DemoServeDirector] 모델 픽업 창 재시작 — {window + 1}/{windowCount}, 창={windowSeconds:F1}초");
                    }

                    _policy.StartInference();
                    float started = Time.time;
                    try
                    {
                    while (Time.time - started < windowSeconds)
                    {
                    if (IsTargetTray(_movement.HeldItem, order.Number))
                    {
                        picked = true;
                        endReason = "success";
                        break;
                    }

                    if (tray == null)
                    {
                        endReason = "tray_lost";
                        break;
                    }

                    // 오라클을 매 프레임 갱신한다 — 값이 바뀔 때만 재조립(지시문 문자열 재생성 비용 절감).
                    string direction = ServeModeOracleHint.ComputeVisibleDirection(
                        _hintCamera, trayTransform, TRAY_AIM_HEIGHT);
                    if (direction == "left") dirLeft++;
                    else if (direction == "center") dirCenter++;
                    else if (direction == "right") dirRight++;
                    else dirNotVisible++;

                    if (_v2OracleHintMode)
                    {
                        if (direction != lastHint)
                        {
                            _policy.TrySetInstruction(
                                string.Format(ServeModeOracleHint.TEMPLATE, order.Number, direction));
                            lastHint = direction;
                        }
                    }
                    else
                    {
                        string current = ResolvePickupOracleResult();
                        if (current == RESULT_CONFIRMED) { confirmedTicks++; } else { unclearTicks++; }
                        if (current != lastResult)
                        {
                            _policy.TrySetInstruction(
                                BuildFsmInstruction(order.Number, STAGE_ACQUIRE_TRAY, current));
                            lastResult = current;
                        }
                    }

                        yield return null;
                    }
                    }
                    finally
                    {
                        _policy.StopInference();
                    }

                    if (endReason == "tray_lost" || picked)
                    {
                        break;
                    }

                    if (_movement.IsHoldingItem)
                    {
                        _movement.TryPlace();
                    }

                    endReason = window == windowCount - 1 ? "timeout" : "window_timeout";
                }
            }
            finally
            {
                Debug.Log($"[DemoServeDirector] 픽업 시도 종료 — 사유={endReason}, " +
                          $"발화={_policy.InteractFireCount - firesBefore}회, " +
                          (_v2OracleHintMode
                              ? $"힌트=VISUAL_HINT={lastHint}, "
                              : $"오라클(확정/미확정)={confirmedTicks}/{unclearTicks}틱" +
                                $"{(_pickupOracleFixedConfirmed ? "(고정 확정)" : "")}, ") +
                          $"트레이 방향(L/C/R/NV)={dirLeft}/{dirCenter}/{dirRight}/{dirNotVisible}, " +
                          $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");
                _policy.StopInference();   // ExternalPitchControl은 StopInference가 반환한다

                // 엉뚱한 것을 집었으면 게임의 배치 경로로 되돌린다 — 손이 차 있으면 폴백 픽업이 실패한다.
                if (!picked && _movement.IsHoldingItem)
                {
                    _movement.TryPlace();
                }
            }

            onDone(picked);
        }

        // ──────────────────────────── HANDOFF + VLA ────────────────────────────

        /// <summary>핸드오프 1회: 자세 스냅 → 실제 VLM-FSM → VLA 추론 → 성공/타임아웃 관찰.</summary>
        /// <summary>
        /// VLA가 화면 중앙으로 선택한 손님을 후보로 잠근다.
        /// 이 단계에서는 Unity가 배지 번호를 읽지 않고, 카메라 레이로 공간상의 손님만 찾는다.
        /// </summary>
        private IEnumerator RunVlaCustomerTargetSearch(int orderNumber, Action<Customer> onDone)
        {
            Customer lockedCustomer = null;
            int stableFrames = 0;
            float started = Time.time;

            _policy.InteractionsSuspended = true;
            _policy.TrySetInstruction($"serve customer {orderNumber} VISUAL_HINT=unavailable");
            _policy.StartInference();
            try
            {
                while (Time.time - started < _v2TargetSearchTimeoutSeconds)
                {
                    if (TryGetAimedCustomer(out Customer aimedCustomer))
                    {
                        if (aimedCustomer == lockedCustomer)
                        {
                            stableFrames++;
                        }
                        else
                        {
                            lockedCustomer = aimedCustomer;
                            stableFrames = 1;
                        }

                        // 같은 손님을 짧게 연속 조준했을 때만 NavMesh 보정으로 넘긴다.
                        if (stableFrames >= 3)
                        {
                            Debug.Log($"[DemoServeDirector] VLA 타깃 잠금 — {lockedCustomer.name}, " +
                                      $"주문=#{orderNumber}");
                            onDone(lockedCustomer);
                            yield break;
                        }
                    }
                    else
                    {
                        lockedCustomer = null;
                        stableFrames = 0;
                    }

                    yield return null;
                }

                onDone(null);
            }
            finally
            {
                _policy.InteractionsSuspended = false;
                _policy.StopInference();
            }
        }

        private bool TryGetAimedCustomer(out Customer customer)
        {
            customer = null;
            if (_hintCamera == null)
            {
                return false;
            }

            Ray ray = _hintCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(
                ray,
                8f,
                ~0,
                QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (left, right) => left.distance.CompareTo(right.distance));

            foreach (RaycastHit hit in hits)
            {
                Customer candidate = hit.collider.GetComponentInParent<Customer>();
                if (candidate != null && candidate.State != CustomerState.Leaving)
                {
                    customer = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 코드의 TrayOrderTag 번호를 사용하지 않고, 현재 카메라 프레임의 화면 번호를 VLM으로 판독한다.
        /// 판독 실패 시 코드 번호로 대체하지 않아 번호 인식 능력과 픽업 능력을 분리 측정한다.
        /// </summary>
        private IEnumerator ReadTrayNumberFromVlm(Action<int> onDone)
        {
            QwenVlmFsmClient vlm = _v2VlmDriver != null ? _v2VlmDriver.Vlm : null;
            if (vlm == null)
            {
                Debug.LogWarning("[DemoServeDirector] 화면 번호 VLM이 연결되지 않았습니다.");
                onDone(0);
                yield break;
            }

            float deadline = Time.unscaledTime + _v2TrayNumberTimeoutSeconds;
            var votes = new Dictionary<int, int>();
            int requiredVotes = Mathf.Max(2, (_v2TrayNumberReadAttempts + 1) / 2);
            int bestNumber = 0;
            int bestVotes = 0;

            for (int attempt = 0;
                 attempt < Mathf.Max(1, _v2TrayNumberReadAttempts) && Time.unscaledTime < deadline;
                 attempt++)
            {
                bool completed = false;
                VlmOrderNumberResult decision = null;
                if (!vlm.TryRequestOrderNumberByVlm(result =>
                    {
                        decision = result;
                        completed = true;
                    }))
                {
                    Debug.LogWarning($"[DemoServeDirector] 화면 번호 VLM 요청 시작 실패 ({attempt + 1}회차).");
                    break;
                }

                while (!completed && Time.unscaledTime < deadline)
                {
                    yield return null;
                }

                if (!completed)
                {
                    vlm.ResetSession();
                    break;
                }

                int number = decision != null && decision.Success ? decision.Number : 0;
                if (number > 0)
                {
                    votes[number] = votes.TryGetValue(number, out int count) ? count + 1 : 1;
                    if (votes[number] > bestVotes)
                    {
                        bestNumber = number;
                        bestVotes = votes[number];
                    }
                }

                Debug.Log($"[DemoServeDirector] 화면 번호 VLM 샘플 — {attempt + 1}/{_v2TrayNumberReadAttempts}, " +
                          $"번호={number}, 현재 최빈={bestNumber}({bestVotes}표)");
                if (bestVotes >= requiredVotes)
                {
                    break;
                }

                yield return new WaitForSecondsRealtime(0.2f);
            }

            if (bestVotes < requiredVotes)
            {
                vlm.ResetSession();
                Debug.LogWarning($"[DemoServeDirector] 화면 번호 VLM 다수결 실패 — 최빈={bestNumber}({bestVotes}/{requiredVotes}표).");
                onDone(0);
                yield break;
            }

            Debug.Log($"[DemoServeDirector] 화면 번호 VLM 판독 — 성공=True, 번호={bestNumber}, " +
                      $"다수결={bestVotes}/{requiredVotes}");
            onDone(bestNumber);
        }

        private Vector3 ResolveOrderScreenPosition()
        {
            if (Scripts.MonitorOrderDisplay.Instance != null)
            {
                Transform text = Scripts.MonitorOrderDisplay.Instance.transform.Find("OrderNumberText");
                if (text != null)
                {
                    return text.position;
                }

                return Scripts.MonitorOrderDisplay.Instance.transform.position;
            }

            return GameObject.Find(SERVING_MAT_NAME).transform.position;
        }

        private void AimCameraAtOrderScreen()
        {
            Vector3 target = ResolveOrderScreenPosition();
            FaceTowardHorizontal(target);

            // 런처가 주입한 카메라가 도메인 리로드 직후 바뀌었을 수 있으므로
            // 조준 직전에 리그 참조를 다시 확보한다. 참조가 없으면 OCR을 실행해도
            // 카메라가 화면을 향하지 않으므로 원인을 로그로 남기고 중단한다.
            if (_cameraRig == null && _hintCamera != null)
            {
                _cameraRig = _hintCamera.GetComponent<AICameraRig>();
            }

            if (_cameraRig == null || _hintCamera == null)
            {
                Debug.LogWarning($"[DemoServeDirector] 주문 화면 조준 불가 — camera={_hintCamera != null}, " +
                                 $"cameraRig={_cameraRig != null}, target={target}");
                return;
            }

            Vector3 delta = target - _hintCamera.transform.position;
            float horizontalDistance = new Vector2(delta.x, delta.z).magnitude;
            float desiredPitch = Mathf.Atan2(delta.y, Mathf.Max(0.01f, horizontalDistance)) * Mathf.Rad2Deg;
            _cameraRig.ExternalPitchControl = true;
            _cameraRig.ApplyPitchDelta(desiredPitch - _cameraRig.PitchDegrees);
            Debug.Log($"[DemoServeDirector] 주문 화면 조준 — 위치={target}, pitch={desiredPitch:F1}도");
        }

        private IEnumerator RunVlaAttempt(Order order, Action<bool> onDone)
        {
            Customer customer = _v2ModelTargetSearch
                ? _vlaLockedCustomer
                : order.Customer;
            if (customer == null)
            {
                onDone(false);
                yield break;
            }

            // HANDOFF 자세 스냅 (2026-08-03 결정값): yaw = 손님 정면, pitch = 의미론적 +10°(아래).
            // ApplyPitchDelta는 "위쪽 양수"이므로 목표(아래 10°)는 -_handoffPitchDownDegrees다.
            FaceTowardHorizontal(customer.transform.position);
            _cameraRig.ExternalPitchControl = true;   // 마우스가 초기 pitch를 덮어쓰지 않게 선점
            _cameraRig.ApplyPitchDelta(-_handoffPitchDownDegrees - _cameraRig.PitchDegrees);

            // 지시문 공급 시작 — 두 규약은 배타다 (러너와 동일한 이유: 서로 덮어쓰면 전 관측이 반려된다).
            //   FSM 모드      : VLM 드라이버가 실제 관측 화면에서 번호·준비 상태를 판정해 지시문을 만든다.
            //   V2 oracle 모드: oracle 방향을 VISUAL_HINT로 합성한다 — 지연 0이라 자세 고정 대기가 불필요하다.
            //   V2 VLM  모드  : V2VlmHintDriver가 VLM 방향 판정을 캐시하고, 여기서 지시문에 합성한다.
            //                  첫 판정 전에는 unavailable — "힌트 부재"의 학습 분포 내 표현이다(§4.7).
            string lastHint = null;
            bool v2VlmHint = _v2OracleHintMode && !_v2ModelTargetSearch && _v2VlmDriver != null;
            if (_v2OracleHintMode)
            {
                if (v2VlmHint)
                {
                    // 일치율(게이트 ②)의 기준 oracle은 요청 발사 순간의 화면 기하다.
                    if (!_v2VlmDriver.TryBeginRollout(
                            order.Number,
                            () => ComputeCustomerHint(order.Customer),
                            out string vlmError))
                    {
                        _cameraRig.ExternalPitchControl = false;
                        Debug.LogWarning("[DemoServeDirector] V2 VLM 힌트 시작 실패: " + vlmError);
                        onDone(false);
                        yield break;
                    }
                    lastHint = ServeModeOracleHint.UNAVAILABLE;
                }
                else
                {
                    lastHint = ServeModeOracleHint.UNAVAILABLE;
                }

                if (!_policy.TrySetInstruction(
                        string.Format(ServeModeOracleHint.TEMPLATE, order.Number, lastHint)))
                {
                    _v2VlmDriver?.EndRollout();
                    _cameraRig.ExternalPitchControl = false;
                    Debug.LogWarning("[DemoServeDirector] V2 힌트 지시문 설정 실패.");
                    onDone(false);
                    yield break;
                }
            }
            else if (!_fsmDriver.TryBeginRollout(order.Number, out string fsmError))
            {
                _cameraRig.ExternalPitchControl = false;
                Debug.LogWarning("[DemoServeDirector] VLM-FSM 시작 실패: " + fsmError);
                onDone(false);
                yield break;
            }

            bool served = false;
            int firesBefore = _policy.InteractFireCount;
            // 힌트 분포 집계 (V2 모드 진단) — 러너의 hintStats와 같은 취지로, 타임아웃 판에서
            // "타깃이 화면에 있긴 했는가"를 가른다.
            int hintLeft = 0, hintCenter = 0, hintRight = 0, hintNotVisible = 0;
            string endReason = "timeout";
            try
            {
                _policy.StartInference();

                // 자세 고정 (plan §4.3) — 첫 VLM 판정이 올 때까지 행동 적용만 보류한다(상한 4초).
                // VLM 왕복 1~2초 동안 모델이 움직이면 핸드오프가 잡아준 구도가 무너져, VLM이
                // 손님 등 뒤나 벽을 찍은 프레임을 판정하게 된다(FSM 트랙 실물 확인).
                // 창 타이머는 해제 **후** 시작한다 — 대기를 창 시간에서 빼지 않는다.
                if (v2VlmHint)
                {
                    _policy.ActionsSuspended = true;
                    float freezeDeadline = Time.unscaledTime + 4f;
                    while (!_v2VlmDriver.HasDirection &&
                           !_v2VlmDriver.HasFatalVlmError &&
                           Time.unscaledTime < freezeDeadline)
                    {
                        _v2VlmDriver.Tick();
                        yield return null;
                    }
                    _policy.ActionsSuspended = false;
                }

                float started = Time.time;
                while (Time.time - started < _vlaTimeoutSeconds)
                {
                    if (order.State == OrderState.Completed)
                    {
                        served = true;
                        endReason = "success";
                        break;
                    }

                    // 오배달 확정(ServeCycle이 구독) 즉시 시도를 끊는다 — 없으면 남은 타임아웃(수십 초)을
                    // 헛기다린 뒤에야 트레이 소실을 발견한다 (2026-08-03 실측: 오배달 후 30초 대기).
                    if (_wrongServeThisCycle)
                    {
                        Debug.LogWarning("[DemoServeDirector] 오배달 확정 — 시도 즉시 중단.");
                        endReason = "wrong_serve";
                        break;
                    }

                    if (order.Customer == null || order.State == OrderState.Cancelled)
                    {
                        endReason = "target_lost";
                        break;
                    }

                    if (_v2OracleHintMode)
                    {
                        // 분포 집계는 힌트 출처와 무관하게 **oracle 기준**으로 남긴다 —
                        // "타깃이 화면에 있긴 했는가"의 진단이고, VLM 지표는 드라이버가 따로 센다.
                        string oracleNow = ComputeCustomerHint(order.Customer);
                        if (oracleNow == "left") hintLeft++;
                        else if (oracleNow == "center") hintCenter++;
                        else if (oracleNow == "right") hintRight++;
                        else hintNotVisible++;

                        string hint;
                        if (v2VlmHint)
                        {
                            _v2VlmDriver.Tick();
                            if (_v2VlmDriver.HasFatalVlmError)
                            {
                                endReason = "vlm_fatal";
                                break;
                            }
                            hint = _v2VlmDriver.HasDirection
                                ? _v2VlmDriver.LastDirection
                                : ServeModeOracleHint.UNAVAILABLE;
                        }
                        else
                        {
                            hint = oracleNow;
                        }

                        // 값이 바뀔 때만 지시문을 재조립한다(러너와 동일 패턴).
                        if (hint != lastHint)
                        {
                            _policy.TrySetInstruction(
                                string.Format(ServeModeOracleHint.TEMPLATE, order.Number, hint));
                            lastHint = hint;
                        }
                    }
                    else
                    {
                        _fsmDriver.Tick(
                            _movement.HeldItem != null &&
                            _movement.HeldItem.GetComponent<ServingTray>() != null);

                        if (_fsmDriver.HasFatalVlmError)
                        {
                            endReason = "vlm_fatal";
                            break;
                        }
                    }

                    yield return null;
                }
            }
            finally
            {
                // 자세 고정이 예외·중단으로 안 풀린 채 남으면 다음 시도가 통째로 정지한다.
                _policy.ActionsSuspended = false;

                // 진단: 이 시도의 최종 지시문 상태와 VLA 발화를 함께 남긴다.
                if (_v2OracleHintMode)
                {
                    // 게이트 ②(§5.1): VLM 판정과 oracle의 일치율. 낮으면 프롬프트를 고쳐야 한다.
                    string vlmSummary = v2VlmHint
                        ? $"VLM 판정={_v2VlmDriver.JudgedCount}회(실패 {_v2VlmDriver.FailureCount}), " +
                          $"오라클 일치={_v2VlmDriver.AgreedCount}/{_v2VlmDriver.JudgedCount}, " +
                          $"평균지연={_v2VlmDriver.Vlm.AverageLatencyMs:F0}ms, " +
                          $"누적토큰={_v2VlmDriver.Vlm.TotalTokens}, "
                        : string.Empty;
                    Debug.Log($"[DemoServeDirector] VLA 시도 종료 — 사유={endReason}, " +
                              $"발화={_policy.InteractFireCount - firesBefore}회, " +
                              $"힌트=VISUAL_HINT={lastHint}, {vlmSummary}" +
                              $"오라클분포(L/C/R/NV)={hintLeft}/{hintCenter}/{hintRight}/{hintNotVisible}틱, " +
                              $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");
                    if (v2VlmHint)
                    {
                        _v2VlmDriver.EndRollout();
                    }
                }
                else
                {
                    Debug.Log($"[DemoServeDirector] VLA 시도 종료 — 사유={endReason}, " +
                              $"발화={_policy.InteractFireCount - firesBefore}회, " +
                              $"FSM=\"{_fsmDriver.CurrentInstruction}\", " +
                              $"VLM=\"{_fsmDriver.LastVlmStatus}\", " +
                              $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");
                    _fsmDriver.EndRollout();
                }
                _policy.StopInference();
            }

            onDone(served);
        }

        /// <summary>
        /// V2 힌트 — 손님 조준 oracle 방향. 판정 기하는 러너·레코더와 단일 출처
        /// (<see cref="ServeModeOracleHint"/>)를 공유해야 학습 때의 힌트 의미와 같다.
        /// </summary>
        private string ComputeCustomerHint(Customer customer)
        {
            return customer != null
                ? ServeModeOracleHint.ComputeVisibleDirection(
                    _hintCamera, customer.transform, ServeModeOracleHint.CUSTOMER_AIM_HEIGHT)
                : ServeModeOracleHint.NOT_VISIBLE;
        }

        // ──────────────────────────── 대본 주행 (NavMesh 경로 + AI_Movement) ────────────────────────────

        /// <summary>
        /// NavMesh 경로를 따라 목적지까지 걷는다. 도착하면 true, 경로 실패·막힘·타임아웃이면 false.
        /// NavMeshAgent를 쓰지 않고 경유점을 AI_Movement(RotateBy/SetMoveInput)로 추종한다 — 클래스 주석 참조.
        /// </summary>
        private IEnumerator NavigateTo(Vector3 destination, Action<bool> onDone)
        {
            Transform rig = _movement.transform;

            // 출발점 점검 — 홀 전용 베이크라 리그가 홀 밖(주방 등)에 서 있으면 메시 밖이다.
            // 그 경우 아래 경로 계산이 실패해 onDone(false)로 끝나고, 복구(시작점 순간이동)는
            // 배치의 RecoverActorToHome이 맡는다. 여기서는 진단 경고만 남긴다.
            if (!NavMesh.SamplePosition(rig.position, out _, 1f, NavMesh.AllAreas))
            {
                Debug.LogWarning($"[DemoServeDirector] 출발점이 NavMesh 밖 ({rig.position:F1}) — " +
                                 "리그가 홀 밖에 있습니다. 경로 실패 시 배치가 시작점으로 복구합니다.");
            }

            // 목적지를 홀 메시 위로 스냅한다 — 홀 전용 베이크라 홀 밖 목적지는 여기서 걸러진다.
            if (!TrySampleOnNavMesh(destination, out Vector3 goal, HALL_AREA_MASK))
            {
                Debug.LogWarning($"[TrayNavAudit] goal_sample_failed destination={destination:F2}, areaMask={HALL_AREA_MASK}");
                Debug.LogWarning($"[DemoServeDirector] 목적지 {destination:F1} 근처에 NavMesh가 없습니다.");
                onDone(false);
                yield break;
            }

            float started = Time.time;
            float lastRepath = float.NegativeInfinity;
            int cornerIndex = 1;                       // corners[0]은 현재 위치라 다음 것부터 추종한다

            Vector3 lastProgressPosition = rig.position;
            float lastProgressTime = Time.time;

            while (HorizontalDistance(rig.position, goal) > _arriveRadiusMeters)
            {
                if (Time.time - started > _navigateTimeoutSeconds)
                {
                    _movement.SetMoveInput(Vector2.zero);
                    onDone(false);
                    yield break;
                }

                // 경로 계산·재계산 — 목적지는 정적이므로 주기 재계산은 순전히 막힘 복구용이다.
                if (Time.time - lastRepath > _repathIntervalSeconds)
                {
                    lastRepath = Time.time;
                    // 출발점은 AllAreas로 스냅한다 (홀 전용 베이크에서는 HALL_AREA_MASK와 사실상 동일).
                    if (!TrySampleOnNavMesh(rig.position, out Vector3 from, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, _path) ||
                        _path.status == NavMeshPathStatus.PathInvalid ||
                        _path.corners.Length < 2)
                    {
                        _movement.SetMoveInput(Vector2.zero);
                        Debug.LogWarning($"[TrayNavAudit] path_failed from={rig.position:F2}, goal={goal:F2}, status={_path.status}, corners={_path.corners.Length}");
                        Debug.LogWarning("[DemoServeDirector] NavMesh 경로 계산 실패.");
                        onDone(false);
                        yield break;
                    }
                    cornerIndex = 1;
                }

                // 경유점 도달 시 다음 경유점으로 — 마지막 경유점은 goal 자체다.
                Vector3 corner = _path.corners[Mathf.Min(cornerIndex, _path.corners.Length - 1)];
                if (cornerIndex < _path.corners.Length - 1 &&
                    HorizontalDistance(rig.position, corner) < 0.4f)
                {
                    cornerIndex++;
                    corner = _path.corners[cornerIndex];
                }

                // 조향: 경유점을 향해 yaw를 돌리고, 대체로 정면일 때만 전진한다.
                Vector3 toCorner = corner - rig.position;
                toCorner.y = 0f;
                float yawError = Vector3.SignedAngle(rig.forward, toCorner, Vector3.up);
                float maxTurn = _turnSpeedDegreesPerSecond * Time.deltaTime;
                _movement.RotateBy(Mathf.Clamp(yawError, -maxTurn, maxTurn));
                _movement.SetMoveInput(Mathf.Abs(yawError) < 60f ? Vector2.up : Vector2.zero);

                // 막힘 감지 — 2초간 5cm도 못 나가면 경로를 강제 재계산한다 (CookNpc의 막힘 처리와 같은 발상).
                if (HorizontalDistance(rig.position, lastProgressPosition) > 0.05f)
                {
                    lastProgressPosition = rig.position;
                    lastProgressTime = Time.time;
                }
                else if (Time.time - lastProgressTime > 2f)
                {
                    lastRepath = float.NegativeInfinity;
                    lastProgressTime = Time.time;
                }

                yield return null;
            }

            _movement.SetMoveInput(Vector2.zero);
            onDone(true);
        }

        /// <summary>
        /// 지점을 NavMesh 위로 스냅한다. <paramref name="areaMask"/>가 어떤 영역을 인정할지 정한다 —
        /// 목적지·후보 지점은 <see cref="HALL_AREA_MASK"/>(홀만), 출발점은 <c>NavMesh.AllAreas</c>.
        /// </summary>
        private Vector3 ResolveApproachPosition(Vector3 target, float distanceMeters)
        {
            Vector3 away = _movement.transform.position - target;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f) away = Vector3.back;
            away.Normalize();
            Vector3 candidate = target + away * distanceMeters;
            bool sampled = TrySampleOnNavMesh(candidate, out Vector3 snapped, HALL_AREA_MASK);
            Vector3 resolved = sampled ? snapped : candidate;
            Debug.Log($"[TrayNavAudit] approach target={target:F2}, current={_movement.transform.position:F2}, candidate={candidate:F2}, sampled={sampled}, resolved={resolved:F2}, distance={distanceMeters:F1}");
            return resolved;
        }

        private void AimCameraAtTarget(Vector3 target)
        {
            if (_cameraRig == null || _hintCamera == null) return;
            Vector3 toTarget = target + Vector3.up * TRAY_AIM_HEIGHT - _hintCamera.transform.position;
            float desiredPitch = -Mathf.Atan2(toTarget.y,
                new Vector2(toTarget.x, toTarget.z).magnitude) * Mathf.Rad2Deg;
            _cameraRig.ExternalPitchControl = true;
            _cameraRig.ApplyPitchDelta(desiredPitch - _cameraRig.PitchDegrees);
            Debug.Log($"[TrayCollectionAudit] AI 카메라 조준 — target={target:F2}");
        }

        private static bool TrySampleOnNavMesh(Vector3 position, out Vector3 sampled, int areaMask)
        {
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, areaMask))
            {
                sampled = hit.position;
                return true;
            }

            sampled = position;
            return false;
        }

        // ──────────────────────────── 지점 계산 ────────────────────────────

        /// <summary>배선대 앞 대기·픽업 지점 — 평가 러너의 시작 지점과 동일 규약.</summary>
        private Vector3 ResolveMatStand()
        {
            GameObject mat = GameObject.Find(SERVING_MAT_NAME);
            Vector3 p = mat.transform.position;
            return new Vector3(
                p.x + STAND_OFFSET_FROM_MAT.x,
                _movement.transform.position.y,
                p.z + STAND_OFFSET_FROM_MAT.y);
        }

        /// <summary>
        /// 타깃 손님이 **좌석에 앉아 있는 상태**인지 검증한다 — 앵커 계산의 전제 조건.
        ///
        /// 필요한 이유(2026-08-03 실측): 오배식당한 손님이 화내며 퇴장하는 동안에도
        /// `order.Customer`는 null이 아니다. 이 검증 없이 손님 위치로 앵커를 잡으면
        /// **퇴장하는 손님을 따라 매장 밖까지 걸어간다** (실제 발생).
        /// 좌석↔손님 거리 2m 초과 = 좌석을 떠난 것으로 본다.
        /// </summary>
        private static bool TryGetSeatedCustomerSeat(Order order, out Seat seat)
        {
            seat = null;
            Customer customer = order.Customer;
            if (customer == null)
            {
                return false;
            }

            seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
            if (seat == null)
            {
                return false;
            }

            return HorizontalDistance(seat.transform.position, customer.transform.position) <= 2f;
        }

        /// <summary>
        /// 좌석 앞 핸드오프 앵커. 우선순위: ① 좌석 이름 오버라이드 → ② 자동 산출
        /// (좌석→배선대 방향으로 명목 거리만큼 — 서빙 동선 쪽이라 뚫려 있을 확률이 가장 높다)
        /// → NavMesh 위로 스냅. **좌석 기준으로만** 계산한다 — 손님 현재 위치 폴백은
        /// 퇴장 추적 버그의 원인이라 제거했다(TryGetSeatedCustomerSeat 주석 참조).
        /// </summary>
        private Vector3 ResolveHandoffAnchor(Seat seat, Customer target)
        {
            Vector3 seatPosition = seat.transform.position;

            // ① 리허설 수동 오버라이드가 있으면 그대로 쓴다.
            foreach (AnchorOverride entry in _anchorOverrides)
            {
                if (entry.seatName == seat.name)
                {
                    return entry.position;
                }
            }

            // ② 자동 산출 — **정면성 우선 + 조준 분리 각도 탐색**.
            //
            // 두 실측의 절충이다:
            //   · 배선대 방향(정면) 고정: 옆 손님이 같은 시야에 걸려 조준 혼선 오배달 5/10 (4차).
            //   · 최근접 타 손님 반대 방향: 타깃 등 뒤에 서는 배치가 생겨 모델이 발화 자체를
            //     안 함 — 학습 영상에 "등 뒤 서빙"이 없다 (5·6차 타임아웃 급증).
            // 따라서 배선대 방향(학습 접근 분포)을 0°로 두고, 옆 손님이 타깃과 25° 원뿔 안에
            // 겹치는 각도만 좌우로 비껴 선다. 후보는 정면에 가까운 순서로 검사한다.
            Vector3 mat = GameObject.Find(SERVING_MAT_NAME).transform.position;
            Vector3 baseDirection = mat - seatPosition;
            baseDirection.y = 0f;
            baseDirection = baseDirection.sqrMagnitude > 0.01f ? baseDirection.normalized : Vector3.forward;

            // A/B 비교용 단순 정면 전략(4차 리허설과 동일 조건) — 각도 탐색 없이 즉시 반환.
            if (_anchorStrategy == AnchorStrategy.Frontal)
            {
                Vector3 frontal = seatPosition + baseDirection * _handoffDistanceMeters;
                frontal.y = _movement.transform.position.y;
                Vector3 resolved = TrySampleOnNavMesh(frontal, out Vector3 frontalSnapped, HALL_AREA_MASK)
                    ? frontalSnapped : frontal;
                Debug.Log($"[DemoServeDirector] 앵커 선택 — 전략=Frontal, 위치={resolved:F1}");
                return resolved;
            }

            Customer[] customers = FindObjectsByType<Customer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            float[] candidateAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f };

            Vector3 bestAnchor = Vector3.zero;
            float bestClearance = float.NegativeInfinity;

            foreach (float angle in candidateAngles)
            {
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * baseDirection;
                Vector3 candidate = seatPosition + direction * _handoffDistanceMeters;
                candidate.y = _movement.transform.position.y;

                if (!TrySampleOnNavMesh(candidate, out Vector3 snapped, HALL_AREA_MASK))
                {
                    continue;   // 걸을 수 없는 자리(테이블 위 등)·홀 밖은 후보에서 제외
                }

                // 이 자리에서 봤을 때, 타깃 방향과 가장 가까운 타 손님 방향의 각도차(클리어런스).
                Vector3 toTarget = seatPosition - snapped;
                toTarget.y = 0f;
                float clearance = float.PositiveInfinity;
                foreach (Customer other in customers)
                {
                    if (other == null || other == target || other.CurrentOrder == null)
                    {
                        continue;
                    }
                    Vector3 toOther = other.transform.position - snapped;
                    toOther.y = 0f;
                    if (toOther.sqrMagnitude > 36f)
                    {
                        continue;   // 6m 밖 손님은 화면에서 작아 조준 혼선 위험이 낮다
                    }
                    clearance = Mathf.Min(clearance, Vector3.Angle(toTarget, toOther));
                }

                // 25° 이상 벌어지면 충분 — 정면에 가장 가까운 후보를 즉시 채택한다.
                if (clearance >= 25f)
                {
                    Debug.Log($"[DemoServeDirector] 앵커 선택 — 전략=AngleSearch, 각도={angle}°, " +
                              $"클리어런스={(float.IsInfinity(clearance) ? "∞" : $"{clearance:F0}°")}, 위치={snapped:F1}");
                    return snapped;
                }

                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    bestAnchor = snapped;
                }
            }

            // 충분한 각도의 후보가 없으면 그중 가장 벌어진 자리로 (없으면 정면 원안).
            if (bestClearance > float.NegativeInfinity)
            {
                Debug.Log($"[DemoServeDirector] 앵커 선택 — 전략=AngleSearch(타협), " +
                          $"최대 클리어런스={bestClearance:F0}°, 위치={bestAnchor:F1}");
                return bestAnchor;
            }

            Vector3 fallback = seatPosition + baseDirection * _handoffDistanceMeters;
            fallback.y = _movement.transform.position.y;
            return TrySampleOnNavMesh(fallback, out Vector3 fallbackSnapped, HALL_AREA_MASK)
                ? fallbackSnapped : fallback;
        }

        /// <summary>
        /// 손에 남은 낡은 아이템을 게임의 반납 절차로 되돌린다 — 파괴(Destroy)는 금지다:
        /// 트레이는 유한 풀이고 배식 디스패처가 참조를 쥔 채 돌고 있어 파괴하면 배식이 중단된다
        /// (TeleopEvalRunner.ResetHall에서 실측된 사고와 동일한 이유).
        /// </summary>
        private void ReturnStaleHeldItem()
        {
            var actor = _movement.GetComponent<AIActor>();
            TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);

            if (actor != null && station != null && station.ReturnTrayFrom(actor).Success)
            {
                return;
            }

            // 트레이가 아니거나 스택이 가득한 경우 — 게임의 배치 경로로 그 자리에 내려놓는다.
            if (_movement.TryPlace())
            {
                return;
            }

            // 최후 수단: 배치까지 실패하면 손만 비우고 씬 밖으로 치운다 (러너 ResetHall과 동일 폴백).
            // 손이 차 있는 채 다음 단계로 가면 픽업이 실패하고 사이클 간 상태가 오염된다(7차 실측 의심).
            PickupableItem stale = _movement.TakeHeldItem();
            if (stale != null)
            {
                stale.transform.SetParent(null, true);
                stale.transform.position = new Vector3(0f, -50f, 0f);
                Debug.LogWarning($"[DemoServeDirector] 낡은 아이템({stale.name}) 반납·배치 모두 실패 — 씬 밖으로 치움.");
            }
        }

        // ──────────────────────────── 공통 유틸 ────────────────────────────

        /// <summary>목표 지점을 수평면에서 정면으로 바라보게 yaw를 즉시 스냅한다.</summary>
        private void FaceTowardHorizontal(Vector3 target)
        {
            Transform rig = _movement.transform;
            Vector3 to = target - rig.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.0001f)
            {
                return;
            }
            _movement.RotateBy(Vector3.SignedAngle(rig.forward, to, Vector3.up));
        }

        /// <summary>깔개 위에 올라온 번호 트레이를 찾는다 — TeleopEvalRunner.FindReadyTray와 같은 신호.</summary>
        private static ServingTray FindReadyTrayOnMat(out int orderNumber)
        {
            orderNumber = -1;
            ServingMat[] mats = FindObjectsByType<ServingMat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (ServingMat mat in mats)
            {
                ServingTray tray = mat != null ? mat.CurrentTray : null;
                if (tray == null)
                {
                    continue;
                }

                TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
                if (tag != null)
                {
                    orderNumber = tag.Number;
                    return tray;
                }
            }
            return null;
        }

        private static Order FindActiveOrder(int orderNumber)
        {
            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order != null && order.Number == orderNumber)
                {
                    return order;
                }
            }
            return null;
        }

        /// <summary>손에 든 것이 타깃 번호의 서빙 트레이인지 — TryServeFrom이 서빙을 허용하는 유일한 손 상태.</summary>
        private static bool IsTargetTray(PickupableItem held, int targetOrderNumber)
        {
            if (held == null || held.GetComponent<ServingTray>() == null)
            {
                return false;
            }

            TrayOrderTag tag = held.GetComponent<TrayOrderTag>();
            return tag != null && tag.Number == targetOrderNumber;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
