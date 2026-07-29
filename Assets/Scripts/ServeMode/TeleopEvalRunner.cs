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
        [SerializeField] private float _reachRadiusMeters = 1.2f;

        [Tooltip("에피소드 타임아웃(초).")]
        [SerializeField] private float _timeoutSeconds = 60f;

        [Header("롤아웃 구성")]
        [Tooltip("롤아웃마다 소환할 손님 수 — 방해꾼을 포함한 홀 구성을 만든다.")]
        [SerializeField] private int _customersPerRollout = 5;

        [Tooltip("손님이 착석·주문할 때까지 기다리는 상한(초).")]
        [SerializeField] private float _orderWaitTimeoutSeconds = 20f;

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
            var result = new TeleopEvalResult { seed = seed, minDistanceMeters = float.PositiveInfinity };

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

            try
            {
                _policy.StartInference();

                float started = Time.time;
                while (true)
                {
                    float elapsed = Time.time - started;
                    result.elapsedSeconds = elapsed;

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

            // 시각을 고정해 조명 조건을 롤아웃 간 동일하게 만든다.
            // 주의: 시드가 고정하는 항목 목록(§5.4)에 조명·시각이 빠져 있다 — 여기서 상수로 고정한다.
            ServeModeTimeBridge.JumpToOpen();
        }

        /// <summary>시드로 시작 yaw를 정한다. 앵커가 지정돼 있으면 위치도 함께 맞춘다.</summary>
        private void ApplySeededStartPose()
        {
            float yaw = UnityEngine.Random.Range(0f, 360f);
            Vector3 position = _startAnchor != null ? _startAnchor.position : _policyRig.position;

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
            // 손님이 착석한 좌석 이름을 기록용으로 남긴다. 실패해도 채점에는 영향이 없다.
            Customer customer = order.Customer;
            if (customer == null)
            {
                return "unknown";
            }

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
