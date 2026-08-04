using System;
using System.Collections;
using Gameplay;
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
    ///   ③ HANDOFF  : 손님 정면 yaw 스냅 + pitch 초기값(의미론적 +10° 아래) + 힌트 합성 지시문 설정.
    ///   ④ VLA      : 추론 시작, 매 프레임 oracle 힌트 갱신. 성공(주문 Completed)까지 관찰.
    ///   ⑤ 폴백     : 타임아웃(기본 30초) 시 추론 정지 → 앵커 복귀 → 재시도(기본 1회).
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
        // ── 배선대 규약 — TeleopEvalRunner와 동일 지점(학습 시작 분포)을 쓴다 ──
        private const string SERVING_MAT_NAME = "ServingMat";
        private static readonly Vector2 STAND_OFFSET_FROM_MAT = new Vector2(1.1f, -1.1f);

        [Header("연결")]
        [Tooltip("정책이 구동하는 리그(TeleopWorkerRig). 비우면 AI_Movement를 씬에서 탐색한다.")]
        [SerializeField] private Transform _policyRig;

        [SerializeField] private VlaInferenceClient _policy;

        [Tooltip("힌트 가시성 판정용 관측 카메라 — 레코더의 판정 기하와 동일해야 한다. AICameraRig가 붙어 있어야 한다.")]
        [SerializeField] private UnityEngine.Camera _hintCamera;

        [Header("핸드오프 (2026-08-03 결정값)")]
        [Tooltip("좌석에서 핸드오프 앵커까지의 명목 거리(m). 리허설 성적에 따라 손님 쪽으로 당길 수 있는 조절 손잡이다.")]
        // 거리 사다리 실측(n=10씩): 4.5m 성공 1/10 → 3.0m 성공 3/10 → 2.5m(서빙 반경 턱밑, 최종 칸).
        // 2.5m에서 VLA의 몫은 사실상 "정면 발화"만 남는다 — V2가 검증받은 능력과 일치.
        [SerializeField] private float _handoffDistanceMeters = 2.5f;

        [Tooltip("핸드오프 순간 카메라를 아래로 숙일 각도(도, 의미론적 양수=아래). 학습 데이터 camera_pitch 평균 +10°에 맞춘 초기값.")]
        [SerializeField] private float _handoffPitchDownDegrees = 10f;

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
        [SerializeField] private float _vlaTimeoutSeconds = 30f;

        [Tooltip("타임아웃 후 앵커 복귀 → 재시도 횟수.")]
        [SerializeField] private int _vlaRetryCount = 1;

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
        }

        /// <summary>현재 사이클에서 오배달이 확정됐는가 — ServeCycle이 구독으로 세우고 RunVlaAttempt가 읽는다.</summary>
        private bool _wrongServeThisCycle;

        private AI_Movement _movement;
        private AICameraRig _cameraRig;
        private NavMeshSurface _surface;
        private Coroutine _loop;

        // 경유점 추종 상태 — NavigateTo 코루틴만 읽고 쓴다.
        // 필드 초기화식에서 만들면 안 된다: NavMeshPath 생성자는 유니티 API라 MonoBehaviour
        // 생성 타이밍에 호출이 금지된다(실측 UnityException). Awake에서 만든다.
        private NavMeshPath _path;

        public bool IsDemoRunning => _loop != null;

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
        public bool EnsureReady()
        {
            if (!TryValidateSetup(out string error))
            {
                Debug.LogError($"[DemoServeDirector] 시작 불가: {error}");
                return false;
            }

            EnsureNavMeshBaked();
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
            Debug.Log("[DemoServeDirector] 데모 시작 — 배선대 감시 중.");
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
            if (_policy != null && _policy.IsRunning)
            {
                _policy.StopInference();
            }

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
            if (_policy.IsRunning) { error = "이미 추론이 구동 중입니다"; return false; }
            if (_hintCamera == null) { error = "힌트 카메라 미연결"; return false; }

            _cameraRig = _hintCamera.GetComponent<AICameraRig>();
            if (_cameraRig == null) { error = "힌트 카메라에 AICameraRig 없음 — pitch 초기화 불가"; return false; }

            if (OrderManager.Instance == null) { error = "OrderManager가 씬에 없습니다"; return false; }
            if (GameObject.Find(SERVING_MAT_NAME) == null) { error = $"{SERVING_MAT_NAME} 미발견"; return false; }

            error = string.Empty;
            return true;
        }

        // ──────────────────────────── NavMesh ────────────────────────────

        /// <summary>
        /// 런타임 베이크 — 물리 콜라이더 기준으로 씬 전체를 굽는다. 손님이 스폰되기 전(데모 시작 시점)에
        /// 한 번만 굽는다: 움직이는 손님 콜라이더가 베이크에 섞이면 그 자리가 영구 구멍이 된다.
        /// </summary>
        private void EnsureNavMeshBaked()
        {
            if (_surface != null)
            {
                return;
            }

            var surfaceObject = new GameObject("DemoNavMeshSurface");
            _surface = surfaceObject.AddComponent<NavMeshSurface>();
            _surface.collectObjects = CollectObjects.All;
            _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            float started = Time.realtimeSinceStartup;
            _surface.BuildNavMesh();
            Debug.Log($"[DemoServeDirector] NavMesh 런타임 베이크 완료 ({Time.realtimeSinceStartup - started:F2}초).");
        }

        // ──────────────────────────── 메인 루프 ────────────────────────────

        private IEnumerator DemoLoop()
        {
            while (true)
            {
                yield return RunOneCycle(float.PositiveInfinity, null);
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
                // ② NAVIGATE 1/2 — 배선대 앞(학습 시작 분포와 같은 지점)으로.
                Vector3 matStand = ResolveMatStand();
                bool arrived = false;
                yield return NavigateTo(matStand, ok => arrived = ok);
                if (!arrived)
                {
                    Debug.LogWarning("[DemoServeDirector] 배선대 접근 실패 — 사이클 중단.");
                    result.detail = "mat_navigate_failed";
                    yield break;
                }

                // 직전 사이클이 실패해 손에 낡은 트레이가 남아 있으면 게임의 반납 경로로 비운다 —
                // 손이 차 있으면 TryPickup이 영원히 실패해 데모 루프가 잠긴다 (러너 ResetHall과 같은 처리).
                if (_movement.IsHoldingItem && !IsTargetTray(_movement.HeldItem, order.Number))
                {
                    ReturnStaleHeldItem();
                }

                // 픽업 — TryPickup("2m 최근접")이 아니라 **타깃 트레이를 직접 건넨다**(TryReceiveItem,
                // 본편 Actor 규약). 최근접 방식은 10회 리허설에서 4회 실패했다(2026-08-03 실측):
                // 정지 위치 오차로 트레이가 2m 경계 밖이거나(3회), 옆의 다른 트레이를 집었다(1회).
                // 어느 트레이인지 코드가 정확히 알므로 추첨할 이유가 없다.
                // (직전 실패 사이클에서 이미 타깃 트레이를 들고 있으면 그대로 쓴다)
                FaceTowardHorizontal(readyTray.transform.position);
                bool picked = IsTargetTray(_movement.HeldItem, order.Number);
                if (!picked && readyTray != null)
                {
                    picked = _movement.TryReceiveItem(readyTray.GetComponent<PickupableItem>());
                }
                Debug.Log($"[DemoServeDirector] 픽업 결과 — 성공={picked}, " +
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
                if (order.State == OrderState.Cancelled ||
                    !TryGetSeatedCustomerSeat(order, out Seat targetSeat))
                {
                    Debug.LogWarning("[DemoServeDirector] 타깃 손님이 좌석에 없어 사이클 중단 (퇴장/취소).");
                    result.detail = "target_left";
                    yield break;
                }

                Vector3 anchor = ResolveHandoffAnchor(targetSeat, order.Customer);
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

        // ──────────────────────────── HANDOFF + VLA ────────────────────────────

        /// <summary>핸드오프 1회: 자세 스냅 → 힌트 지시문 설정 → 추론 → 성공/타임아웃 관찰.</summary>
        private IEnumerator RunVlaAttempt(Order order, Action<bool> onDone)
        {
            Customer customer = order.Customer;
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

            string hint = ComputeCustomerHint(customer);
            if (!_policy.TrySetInstruction(string.Format(ServeModeOracleHint.TEMPLATE, order.Number, hint)))
            {
                _cameraRig.ExternalPitchControl = false;
                Debug.LogWarning("[DemoServeDirector] 지시문 설정 실패.");
                onDone(false);
                yield break;
            }

            bool served = false;
            int hintLeft = 0, hintCenter = 0, hintRight = 0, hintNotVisible = 0;
            int firesBefore = _policy.InteractFireCount;
            string endReason = "timeout";
            try
            {
                _policy.StartInference();

                string lastHint = hint;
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

                    // 매 프레임 oracle 힌트 갱신 — V2는 힌트 90/10 학습이라 힌트 공급이 성능 전제다.
                    // 값이 바뀔 때만 재조립한다 (러너와 같은 패턴).
                    string current = ComputeCustomerHint(order.Customer);
                    if (current == "left") hintLeft++;
                    else if (current == "center") hintCenter++;
                    else if (current == "right") hintRight++;
                    else hintNotVisible++;
                    if (current != lastHint)
                    {
                        _policy.TrySetInstruction(
                            string.Format(ServeModeOracleHint.TEMPLATE, order.Number, current));
                        lastHint = current;
                    }

                    yield return null;
                }
            }
            finally
            {
                // 진단: 이 시도에서 모델이 실제로 뭘 했는지 — 발화 수·힌트 분포·종료 사유·손 상태.
                int totalHints = hintLeft + hintCenter + hintRight + hintNotVisible;
                Debug.Log($"[DemoServeDirector] VLA 시도 종료 — 사유={endReason}, " +
                          $"발화={_policy.InteractFireCount - firesBefore}회, " +
                          $"힌트(L/C/R/NV)={hintLeft}/{hintCenter}/{hintRight}/{hintNotVisible} (총 {totalHints}틱), " +
                          $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");
                _policy.StopInference();
            }

            onDone(served);
        }

        /// <summary>서빙 단계 힌트 — 조준 대상은 항상 손님(+2.0m)이다. 픽업은 대본이 끝냈으므로 획득 단계가 없다.</summary>
        private string ComputeCustomerHint(Customer customer)
        {
            return customer == null
                ? ServeModeOracleHint.NOT_VISIBLE
                : ServeModeOracleHint.ComputeVisibleDirection(
                    _hintCamera, customer.transform, ServeModeOracleHint.CUSTOMER_AIM_HEIGHT);
        }

        // ──────────────────────────── 대본 주행 (NavMesh 경로 + AI_Movement) ────────────────────────────

        /// <summary>
        /// NavMesh 경로를 따라 목적지까지 걷는다. 도착하면 true, 경로 실패·막힘·타임아웃이면 false.
        /// NavMeshAgent를 쓰지 않고 경유점을 AI_Movement(RotateBy/SetMoveInput)로 추종한다 — 클래스 주석 참조.
        /// </summary>
        private IEnumerator NavigateTo(Vector3 destination, Action<bool> onDone)
        {
            Transform rig = _movement.transform;

            if (!TrySampleOnNavMesh(destination, out Vector3 goal))
            {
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
                    if (!TrySampleOnNavMesh(rig.position, out Vector3 from) ||
                        !NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, _path) ||
                        _path.status == NavMeshPathStatus.PathInvalid ||
                        _path.corners.Length < 2)
                    {
                        _movement.SetMoveInput(Vector2.zero);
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

        private static bool TrySampleOnNavMesh(Vector3 position, out Vector3 sampled)
        {
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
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
                Vector3 resolved = TrySampleOnNavMesh(frontal, out Vector3 frontalSnapped) ? frontalSnapped : frontal;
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

                if (!TrySampleOnNavMesh(candidate, out Vector3 snapped))
                {
                    continue;   // 걸을 수 없는 자리(테이블 위 등)는 후보에서 제외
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
            return TrySampleOnNavMesh(fallback, out Vector3 fallbackSnapped) ? fallbackSnapped : fallback;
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
