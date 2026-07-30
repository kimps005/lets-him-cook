using System;
using System.Collections;
using Gameplay;
using Scripts.VLA;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>롤아웃 1회의 채점 결과 (vla_spec §5.1 / §5.2 기준).</summary>
    public struct TeleopEvalResult
    {
        public int seed;
        public int targetOrderNumber;
        public string targetSeatId;

        /// <summary>도달 성공 — 타깃까지 수평 거리가 반경 이내로 들어온 적이 있는가 (§5.1, 게임 서빙 반경과 별개 지표).</summary>
        public bool reached;
        public float minDistanceMeters;

        /// <summary>서빙 성공 — 타깃 주문이 Completed로 전이했는가 (§5.2).</summary>
        public bool served;

        /// <summary>오배달 — 다른 손님 대상 서빙이 확정됐는가 (§5.2).</summary>
        public bool wrongServe;

        public float elapsedSeconds;

        // ── 단계 진단 계측 (§5.4.2) — "도달은 하는데 서빙이 0"일 때 어디서 막히는지 가른다
        /// <summary>트레이를 한 번이라도 손에 넣었는가. false면 획득 단계에서 막힌 것이다.</summary>
        public bool everHeldItem;

        /// <summary>트레이를 처음 든 시각(초). 못 들었으면 -1.</summary>
        public float firstHoldSeconds;

        /// <summary>배선대까지 최소 수평 거리 — 트레이를 가지러 가긴 했는지 본다.</summary>
        public float minDistanceToServingMat;

        /// <summary>a4가 상승 에지로 발화한 횟수 — 상호작용 시도 자체가 없는지 본다.</summary>
        public int interactFires;

        /// <summary>조리 완료를 기다린 시간(초). 정책 성능이 아니라 게임 진행 대기이므로 채점에서 제외한다.</summary>
        public float cookWaitSeconds;

        /// <summary>success / timeout / wrong_serve / target_lost / setup_failed</summary>
        public string terminationReason;
        public string detail;
    }

    /// <summary>
    /// 평가 러너 — 시드를 고정해 동일 조건 롤아웃을 돌리고 게이트 지표를 채점한다(vla_spec §5.4.2).
    ///
    /// 판정을 <see cref="AI.Teleop.TeleopTaskTracker"/>에 의존하지 않는 이유(§5.4.3 A안):
    /// 레코더/TaskTracker는 <c>Player</c> 리그를 관찰하는데 정책은 <c>TeleopWorkerRig</c>(AI_Movement)를
    /// 구동하므로 판정이 성립하지 않는다. 또한 <c>AI_Movement.TryInteract</c>는 teleop executor를 거치지
    /// 않아 TaskTracker가 상호작용을 볼 수도 없다. 따라서 **게임 쪽 신호로 직접 채점**한다.
    ///   도달   = 리그↔타깃 손님 수평 거리 최소값
    ///   서빙   = 타깃 <see cref="Order"/>의 State == Completed
    ///   오배달 = <see cref="ServeModeWrongServeHandler.WrongServeConfirmed"/>
    ///
    /// 본편 코드는 수정하지 않는다 — 리셋·스폰은 <see cref="ServeModeReflection"/>/
    /// <see cref="ManualCustomerSpawner"/>를 경유하는 기존 ServeMode 규약을 따른다.
    /// </summary>
    [DisallowMultipleComponent]
    public class TeleopEvalRunner : MonoBehaviour
    {
        [Header("판정 규격 (vla_spec §5.1)")]
        [Tooltip("도달 판정 반경(m). 게임 서빙 반경 2.5m와 별개 지표다.")]
        /// <summary>개점 시각 — §5.4.4 조명 고정값. `TimeManager.OPEN_HOUR`가 private이라 여기서 복제한다.</summary>
        private const float OPEN_HOUR = 10f;

        /// <summary>배선대 이름과 그 앞 시작 오프셋(x, z). 홀 쪽으로 한 걸음 물러난 지점이다.</summary>
        private const string SERVING_MAT_NAME = "ServingMat";
        private static readonly Vector2 START_OFFSET_FROM_MAT = new Vector2(1.1f, -1.1f);

        [SerializeField] private float _reachRadiusMeters = 1.2f;

        [Tooltip("에피소드 타임아웃(초).")]
        [SerializeField] private float _timeoutSeconds = 60f;

        [Header("롤아웃 구성")]
        [Tooltip("롤아웃마다 소환할 손님 수 — 방해꾼을 포함한 홀 구성을 만든다.")]
        [SerializeField] private int _customersPerRollout = 5;

        [Tooltip("손님이 착석·주문할 때까지 기다리는 상한(초).")]
        [SerializeField] private float _orderWaitTimeoutSeconds = 20f;

        [Tooltip("요리사 NPC가 음식을 배선대에 올릴 때까지 기다리는 상한(초). 이 대기는 채점에서 제외된다.")]
        [SerializeField] private float _cookWaitTimeoutSeconds = 90f;

        [Header("연결")]
        [SerializeField] private ManualCustomerSpawner _spawner;
        [SerializeField] private VlaInferenceClient _policy;

        [Tooltip("정책이 구동하는 리그(TeleopWorkerRig). 도달 거리 계산의 기준점이다.")]
        [SerializeField] private Transform _policyRig;

        [SerializeField] private ServeModeWrongServeHandler _wrongServeHandler;

        [Tooltip("선택 — 지정하면 롤아웃 시작 시 리그를 이 지점으로 옮긴다(yaw는 시드로 정한다).")]
        [SerializeField] private Transform _startAnchor;

        private bool _wrongServeObserved;
        private string _wrongServeDetail;

        /// <summary>롤아웃 1회를 수행한다. 코루틴이므로 <c>StartCoroutine</c>으로 호출한다.</summary>
        public IEnumerator RunRollout(int seed, Action<TeleopEvalResult> onDone)
        {
            var result = new TeleopEvalResult
            {
                seed = seed,
                minDistanceMeters = float.PositiveInfinity,
                minDistanceToServingMat = float.PositiveInfinity,
                firstHoldSeconds = -1f
            };

            if (!TryValidateSetup(out string setupError))
            {
                result.terminationReason = "setup_failed";
                result.detail = setupError;
                onDone?.Invoke(result);
                yield break;
            }

            ResetHall();

            // 시드 주입 — 좌석 배정·손님 외형이 전역 UnityEngine.Random이므로 이 한 줄로 결정론화된다(§5.4.1).
            // 이후 소비 순서가 흔들리지 않도록 스폰을 **연속 동기 호출**한다.
            UnityEngine.Random.InitState(seed);

            ApplySeededStartPose();

            for (int i = 0; i < _customersPerRollout; i++)
            {
                _spawner.SpawnCustomer();
            }

            // 주문 번호는 착석 후 발급되므로 대기한다. 타깃은 Random에 의존하지 않는
            // 결정론적 규칙(가장 작은 주문 번호)으로 고른다 — 주문 생성 순서는 비동기라 미검증이다(§5.4.1).
            Order target = null;
            float waitStarted = Time.time;
            while (target == null && Time.time - waitStarted < _orderWaitTimeoutSeconds)
            {
                target = PickTargetOrder();
                if (target == null)
                {
                    yield return null;
                }
            }

            if (target == null)
            {
                result.terminationReason = "setup_failed";
                result.detail = $"{_orderWaitTimeoutSeconds}초 안에 주문이 발급되지 않았습니다.";
                onDone?.Invoke(result);
                yield break;
            }

            result.targetOrderNumber = target.Number;
            result.targetSeatId = ResolveSeatName(target);

            // ── 조리 완료 대기 ──────────────────────────────────────────
            // 서빙은 "음식이 배선대에 올라온 뒤"에 시작하는 태스크다. 주문 접수 직후에는 가져갈
            // 트레이가 없어서, 그 시점에 정책을 돌리면 학습에 없던 "빈 배선대" 상황이 된다
            // (2026-07-29 스모크: 배선대 1.3m까지 접근했으나 트레이 획득 0회·상호작용 0회).
            // 레코더도 같은 조건에서 시작했다 — `TeleopTaskTracker.BeginServe`가 타깃 번호를 받고
            // `TrayOrderTag.Number`가 일치하는 트레이를 집었을 때 접근 단계로 넘어간다.
            float cookWaitStarted = Time.time;
            while (FindReadyTray(target.Number) == null)
            {
                if (Time.time - cookWaitStarted >= _cookWaitTimeoutSeconds)
                {
                    result.terminationReason = "setup_failed";
                    result.detail = $"{_cookWaitTimeoutSeconds}초 안에 주문 #{target.Number}의 음식이 배선대에 오르지 않았습니다.";
                    onDone?.Invoke(result);
                    yield break;
                }
                if (target.State == OrderState.Cancelled || target.Customer == null)
                {
                    result.terminationReason = "target_lost";
                    result.detail = "조리 대기 중 타깃 주문이 취소되었습니다.";
                    onDone?.Invoke(result);
                    yield break;
                }
                yield return null;
            }
            result.cookWaitSeconds = Time.time - cookWaitStarted;

            if (!_policy.TrySetInstruction($"serve customer {target.Number}"))
            {
                result.terminationReason = "setup_failed";
                result.detail = "지시문 설정에 실패했습니다.";
                onDone?.Invoke(result);
                yield break;
            }

            _wrongServeObserved = false;
            _wrongServeDetail = string.Empty;
            _wrongServeHandler.WrongServeConfirmed += HandleWrongServe;

            // 단계 진단용 참조 — 매 프레임 찾지 않도록 루프 밖에서 한 번만 확보한다.
            AI_Movement movement = _policyRig.GetComponentInChildren<AI_Movement>();
            GameObject servingMat = GameObject.Find(SERVING_MAT_NAME);

            try
            {
                _policy.StartInference();

                float started = Time.time;
                while (true)
                {
                    float elapsed = Time.time - started;
                    result.elapsedSeconds = elapsed;

                    // 트레이 획득 여부 — 서빙이 안 될 때 "못 집은 것"인지 "집고도 못 준 것"인지 가른다
                    if (movement != null && movement.IsHoldingItem && !result.everHeldItem)
                    {
                        result.everHeldItem = true;
                        result.firstHoldSeconds = elapsed;
                    }

                    if (servingMat != null)
                    {
                        float matDistance = HorizontalDistance(_policyRig.position, servingMat.transform.position);
                        if (matDistance < result.minDistanceToServingMat)
                        {
                            result.minDistanceToServingMat = matDistance;
                        }
                    }

                    // 도달 거리: 카메라 높이(2.35m) 영향을 배제하기 위해 **수평 거리**로 재고,
                    // 최소값을 누적한다 — 지나쳐 갔더라도 한 번 들어왔으면 도달로 본다(§5.1 접근 게이트).
                    Customer customer = target.Customer;
                    if (customer != null)
                    {
                        float d = HorizontalDistance(_policyRig.position, customer.transform.position);
                        if (d < result.minDistanceMeters)
                        {
                            result.minDistanceMeters = d;
                        }
                    }

                    if (_wrongServeObserved)
                    {
                        result.wrongServe = true;
                        result.terminationReason = "wrong_serve";
                        result.detail = _wrongServeDetail;
                        break;
                    }

                    if (target.State == OrderState.Completed)
                    {
                        result.served = true;
                        result.terminationReason = "success";
                        break;
                    }

                    // 타깃 손님이 인내심을 소진해 퇴장한 경우(§5.5) — 정책이 학습한 적 없는 상태다.
                    if (customer == null || target.State == OrderState.Cancelled)
                    {
                        result.terminationReason = "target_lost";
                        result.detail = "타깃 주문이 취소되었거나 손님이 사라졌습니다.";
                        break;
                    }

                    if (elapsed >= _timeoutSeconds)
                    {
                        result.terminationReason = "timeout";
                        break;
                    }

                    yield return null;
                }
            }
            finally
            {
                result.interactFires = _policy.InteractFireCount;   // 정지 전에 읽어야 0으로 초기화되지 않는다
                _wrongServeHandler.WrongServeConfirmed -= HandleWrongServe;
                _policy.StopInference();
            }

            result.reached = result.minDistanceMeters <= _reachRadiusMeters;
            onDone?.Invoke(result);
        }

        private bool TryValidateSetup(out string error)
        {
            if (_spawner == null) { error = "ManualCustomerSpawner 미연결"; return false; }
            if (_policy == null) { error = "VlaInferenceClient 미연결"; return false; }
            if (_policyRig == null) { error = "정책 리그(_policyRig) 미연결"; return false; }
            if (_wrongServeHandler == null) { error = "ServeModeWrongServeHandler 미연결"; return false; }
            if (OrderManager.Instance == null) { error = "OrderManager가 씬에 없습니다"; return false; }
            if (_policy.IsRunning) { error = "이미 추론이 구동 중입니다"; return false; }
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 홀을 롤아웃 시작 상태로 되돌린다 — 잔여 손님·트레이 정리와 손님 상한 리셋.
        /// <c>DayStarted</c>를 직접 발행하는 이유: <see cref="ServeModeTimeBridge.JumpToOpen"/>은
        /// 마감 상태에서만 이 이벤트를 올리므로, 영업 중 롤아웃 경계로는 쓸 수 없다.
        /// </summary>
        private void ResetHall()
        {
            TimeManager tm = TimeManager.Instance;
            if (tm == null)
            {
                return;
            }

            // 스포너가 이 이벤트를 구독해 잔여 손님을 despawn하고 _spawnedToday를 0으로 되돌린다.
            ServeModeReflection.RaiseEvent(tm, "DayStarted");

            // 시각을 **무조건** 개점 시각으로 되돌린다 (§5.4.4 — 조명 조건 고정).
            // `ServeModeTimeBridge.JumpToOpen()`을 쓰지 않는 이유: 그 함수는 `Phase != Open`일 때만
            // 시계를 건드린다. 배치가 길어져 영업 중 시계가 17:30(주문 마감)을 넘기면 아무 일도 하지
            // 않아, 이후 모든 롤아웃이 주문을 못 받고 setup_failed가 된다(2026-07-29 스모크에서 관측).
            ServeModeReflection.SetAutoProperty(tm, "CurrentHour", OPEN_HOUR);
            ServeModeReflection.SetAutoProperty(tm, "Phase", DayPhase.Open);
            ServeModeReflection.SetField(tm, "_lastOrderNotified", false);

            // 손에 든 트레이를 버린다 — 직전 롤아웃이 트레이를 든 채 끝나면 다음 롤아웃이
            // "이미 트레이를 든 상태"로 시작해 학습 분포(빈손 시작)와 어긋난다.
            AI_Movement movement = _policyRig != null ? _policyRig.GetComponentInChildren<AI_Movement>() : null;
            if (movement != null && movement.IsHoldingItem)
            {
                PickupableItem held = movement.TakeHeldItem();
                if (held != null)
                {
                    Destroy(held.gameObject);
                }
            }
        }

        /// <summary>
        /// 시드로 시작 yaw를 정하고 위치를 시작 지점으로 되돌린다.
        ///
        /// **위치 복귀는 필수다.** 이전에는 앵커 미지정 시 현재 위치를 그대로 썼는데, 그러면 롤아웃이
        /// 직전 롤아웃이 끝난 자리에서 시작한다. 정책이 홀 밖으로 벗어나면 그 이탈이 누적돼
        /// 초기 조건이 통제되지 않는다(2026-07-29 스모크: 최소거리 2.47m → 37.51m로 단조 증가).
        /// 기본 시작 지점은 **배선대 앞** — 학습 에피소드가 트레이 획득에서 시작하는 것과 같은 분포다.
        /// </summary>
        private void ApplySeededStartPose()
        {
            float yaw = UnityEngine.Random.Range(0f, 360f);
            Vector3 position = _startAnchor != null ? _startAnchor.position : ResolveDefaultStart();

            // CharacterController가 붙어 있으면 직접 transform을 옮기기 전에 비활성화해야 위치가 반영된다.
            CharacterController controller = _policyRig.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
            }

            _policyRig.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            if (controller != null)
            {
                controller.enabled = true;
            }
        }

        /// <summary>
        /// 기본 시작 지점 — 배선대(`ServingMat`) 앞 홀 쪽으로 한 걸음. 씬 좌표를 하드코딩하지 않고
        /// 배선대에서 유도해, 씬이 재배치돼도 따라간다. 못 찾으면 현재 위치를 쓰되 경고를 남긴다.
        /// </summary>
        private Vector3 ResolveDefaultStart()
        {
            GameObject mat = GameObject.Find(SERVING_MAT_NAME);
            if (mat == null)
            {
                Debug.LogWarning(
                    $"[EvalRunner] {SERVING_MAT_NAME}을 찾지 못해 현재 위치에서 시작합니다 — " +
                    "롤아웃 간 초기 조건이 통제되지 않습니다.");
                return _policyRig.position;
            }

            Vector3 p = mat.transform.position;
            return new Vector3(p.x + START_OFFSET_FROM_MAT.x, _policyRig.position.y, p.z + START_OFFSET_FROM_MAT.y);
        }

        /// <summary>
        /// 타깃 주문 번호가 붙은 트레이가 **배선대(빨간 매트) 위에** 올라와 있으면 반환한다 — 서빙 시작 신호다.
        ///
        /// 씬 전체에서 번호만 맞는 트레이를 찾으면 안 된다. 조리 전 트레이는 트레이 스테이션의
        /// 슬롯(`Counter/TrayStation/ServingTray_*`)에 놓여 있고, 그것까지 세면 음식이 나오기 전에
        /// 롤아웃이 시작된다 — 정확히 이전에 겪은 "빈 배선대" 문제의 재발이다.
        /// `ServingMat.CurrentTray`가 매트에 실제로 올라온 트레이를 알려주므로 그것만 본다.
        /// </summary>
        private static ServingTray FindReadyTray(int orderNumber)
        {
            ServingMat[] mats = FindObjectsByType<ServingMat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (ServingMat mat in mats)
            {
                ServingTray tray = mat != null ? mat.CurrentTray : null;
                if (tray == null)
                {
                    continue;
                }

                TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
                if (tag != null && tag.Number == orderNumber)
                {
                    return tray;
                }
            }
            return null;
        }

        /// <summary>진행 중 주문 가운데 번호가 가장 작은 것을 타깃으로 삼는다(Random 비의존 결정론적 규칙).</summary>
        private Order PickTargetOrder()
        {
            Order best = null;
            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order == null || order.Customer == null)
                {
                    continue;
                }
                if (order.State != OrderState.Pending && order.State != OrderState.Cooking)
                {
                    continue;
                }
                if (best == null || order.Number < best.Number)
                {
                    best = order;
                }
            }
            return best;
        }

        private static string ResolveSeatName(Order order)
        {
            // 손님이 **배정받은** 좌석 이름을 기록한다. 실패해도 채점에는 영향이 없다.
            //
            // 이전 구현은 "손님과 가장 가까운 좌석"을 찾았는데, 타깃을 고르는 시점에 손님은 아직
            // 주문대 앞에 서 있어 매번 주문대에서 가장 가까운 좌석(Seat_04_West)이 나왔다.
            // 그 탓에 "시드가 좌석을 못 바꾼다"는 잘못된 결론을 냈다(2026-07-29).
            // 배정 좌석은 Customer의 private 필드라 프로젝트 관례대로 리플렉션으로 읽는다.
            Customer customer = order.Customer;
            if (customer == null)
            {
                return "unknown";
            }

            Seat assigned = ServeModeReflection.GetField<Seat>(customer, "_seat");
            if (assigned != null)
            {
                return assigned.name;
            }

            // 좌석 미배정(대기 줄) 손님은 위치 기준으로 물러선다 — 기록용이므로 근사치로 충분하다.

            Seat[] seats = FindObjectsByType<Seat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Seat nearest = null;
            float bestSqr = float.PositiveInfinity;
            foreach (Seat seat in seats)
            {
                float sqr = (seat.transform.position - customer.transform.position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    nearest = seat;
                }
            }
            return nearest != null ? nearest.name : "unknown";
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void HandleWrongServe(ServeModeWrongServeEvidence evidence)
        {
            _wrongServeObserved = true;
            _wrongServeDetail = evidence.ToString();
        }
    }
}
