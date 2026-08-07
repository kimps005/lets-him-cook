using System.Collections.Generic;
using Data;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 주문 큐를 관리하는 싱글턴.
    /// 손님이 주문을 넣고(CreateOrder), AI 직원이 순서대로 가져간다(TakeNextOrder).
    /// </summary>
    public class OrderManager : MonoBehaviour
    {
        public static OrderManager Instance { get; private set; }

        // FIFO 처리를 위해 Queue 사용 (선입선출, 삽입/삭제 O(1))
        private readonly Queue<Order> _pendingOrders = new Queue<Order>();

        // 역순 발급 모드의 시작 번호. 하루 최대 손님 수(CustomerSpawner._dailyMaxCustomers의 최댓값 15)와
        // 같은 값이어야 발급 번호가 1 아래로 내려가지 않는다 — 스포너 수치를 바꾸면 여기도 함께 바꾼다
        // (vla_spec §3이 명시한 설정-스펙 결합 지점).
        private const int REVERSE_START_NUMBER = 15;

        // 일반 게임의 기존 발급 규칙은 그대로 두고, 데이터 수집 씬에서만 명시적으로
        // 범위를 설정했을 때 번호를 그 안에서 순환시킨다.
        private bool _hasConfiguredNumberRange;
        private int _minimumOrderNumber = 1;
        private int _maximumOrderNumber = REVERSE_START_NUMBER;

        // 번호표 발급기. 정순이면 1부터 +1, 역순이면 15부터 -1
        private int _nextOrderNumber = 1;

        // 역순 발급 여부. 두 자릿수 번호 시연 데이터를 모으기 위한 수집 전용 모드다
        // (vla_spec §7.2 — 두 자릿수 비율 요건). 게임 규칙 자체는 바뀌지 않는다.
        private bool _reverseNumbering;

        // 접수됐지만 아직 완료/취소되지 않은 주문 수 — 마감 후 퇴근 가능 판정(TimeManager.CanSleep)에 사용
        private int _activeOrderCount;

        // 진행 중 주문 목록 (접수 순) — 트레이 번호 자동 배정(TrayOrderTag)이 조회한다
        private readonly List<Order> _activeOrders = new List<Order>();

        public int PendingCount => _pendingOrders.Count;

        /// <summary>완료도 취소도 되지 않은 진행 중 주문 수.</summary>
        public int ActiveOrderCount => _activeOrderCount;

        /// <summary>완료도 취소도 되지 않은 진행 중 주문 목록 (접수 순).</summary>
        public IReadOnlyList<Order> ActiveOrders => _activeOrders;

        /// <summary>새 주문이 접수될 때마다 발행되는 이벤트 — 주문서 HUD가 구독한다.</summary>
        public event System.Action<Order> OrderCreated;

        /// <summary>번호표를 설정된 최댓값부터 역순으로 발급하는 수집 전용 모드인지 여부.</summary>
        public bool ReverseNumbering => _reverseNumbering;

        /// <summary>
        /// 수집 씬용 번호 범위를 설정한다. 이후 번호는 범위 안에서 순환하며,
        /// 아직 끝나지 않은 주문이 쓰는 번호는 건너뛴다.
        /// </summary>
        public bool TryConfigureOrderNumberRange(int minimumInclusive, int maximumInclusive)
        {
            if (minimumInclusive < 1 || maximumInclusive < minimumInclusive)
            {
                return false;
            }

            foreach (Order order in _activeOrders)
            {
                if (order.Number < minimumInclusive || order.Number > maximumInclusive)
                {
                    return false;
                }
            }

            _minimumOrderNumber = minimumInclusive;
            _maximumOrderNumber = maximumInclusive;
            _hasConfiguredNumberRange = true;
            ResetOrderNumbering();
            return true;
        }

        /// <summary>
        /// 번호표 발급 방향을 바꾸고 발급기를 시작값으로 되돌린다.
        /// 진행 중 주문이 남아 있으면 이미 발급된 번호와 겹칠 수 있으므로 거부한다 —
        /// 같은 번호 손님이 둘이면 번호 대조 서빙 판정(vla_spec §5.2)이 깨진다.
        /// </summary>
        /// <returns>전환에 성공하면 true, 진행 중 주문이 있어 거부하면 false.</returns>
        public bool TrySetReverseNumbering(bool reverse)
        {
            if (_activeOrderCount > 0)
            {
                return false;
            }

            _reverseNumbering = reverse;
            ResetOrderNumbering();
            return true;
        }

        /// <summary>발급기를 현재 모드의 시작 번호로 되돌린다.</summary>
        private void ResetOrderNumbering()
        {
            _nextOrderNumber = _reverseNumbering
                ? (_hasConfiguredNumberRange ? _maximumOrderNumber : REVERSE_START_NUMBER)
                : (_hasConfiguredNumberRange ? _minimumOrderNumber : 1);
        }

        private int IssueNextOrderNumber()
        {
            if (!_hasConfiguredNumberRange)
            {
                int unboundedNumber = _nextOrderNumber;
                _nextOrderNumber += _reverseNumbering ? -1 : 1;
                return unboundedNumber;
            }

            int rangeSize = _maximumOrderNumber - _minimumOrderNumber + 1;
            for (int attempt = 0; attempt < rangeSize; attempt++)
            {
                int candidate = _nextOrderNumber;
                AdvanceConfiguredOrderNumber();

                bool alreadyActive = false;
                foreach (Order activeOrder in _activeOrders)
                {
                    if (activeOrder.Number == candidate)
                    {
                        alreadyActive = true;
                        break;
                    }
                }

                if (!alreadyActive)
                {
                    return candidate;
                }
            }

            // 수집 씬은 동시 손님 수가 16명보다 작아 이 경로에 들어오지 않는다.
            // 그래도 범위를 벗어난 번호를 만들지는 않고 원인을 명확히 남긴다.
            Debug.LogError(
                $"[OrderManager] 주문 번호 {_minimumOrderNumber}~{_maximumOrderNumber}가 모두 사용 중입니다.");
            int fallback = _nextOrderNumber;
            AdvanceConfiguredOrderNumber();
            return fallback;
        }

        private void AdvanceConfiguredOrderNumber()
        {
            if (_reverseNumbering)
            {
                _nextOrderNumber = _nextOrderNumber <= _minimumOrderNumber
                    ? _maximumOrderNumber
                    : _nextOrderNumber - 1;
            }
            else
            {
                _nextOrderNumber = _nextOrderNumber >= _maximumOrderNumber
                    ? _minimumOrderNumber
                    : _nextOrderNumber + 1;
            }
        }

        private void Awake()
        {
            // 싱글턴 중복 생성 방어
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            // 주문 번호는 날짜별로 독립 — 새 아침이 시작될 때마다 1번부터 다시 발급한다
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += HandleDayStarted;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= HandleDayStarted;
            }
        }

        /// <summary>새 아침: 번호표 발급기를 현재 범위의 시작 번호로 되돌린다.</summary>
        private void HandleDayStarted()
        {
            ResetOrderNumbering();
        }

        /// <summary>손님의 단품 주문을 접수하고 번호표를 발급해 큐에 넣는다.</summary>
        public Order CreateOrder(MenuItemData menu, Customer customer)
        {
            return CreateOrder(new[] { menu }, customer);
        }

        /// <summary>손님의 다품목 주문(세트메뉴 등)을 접수하고 번호표를 발급해 큐에 넣는다.</summary>
        public Order CreateOrder(IReadOnlyList<MenuItemData> items, Customer customer)
        {
            int issuedNumber = IssueNextOrderNumber();

            Order order = new Order(items, customer, issuedNumber);
            _pendingOrders.Enqueue(order);

            // 진행 중 주문 수/목록 추적: 완료/취소로 상태가 확정되는 순간 차감한다
            _activeOrderCount++;
            _activeOrders.Add(order);
            order.StateChanged += HandleOrderStateChanged;

            Debug.Log($"[OrderManager] 주문 접수: No.{order.Number:D2} {order.GetSummary()} (대기 {_pendingOrders.Count}건)");
            OrderCreated?.Invoke(order);
            return order;
        }

        private void HandleOrderStateChanged(Order order)
        {
            if (order.State == OrderState.Completed || order.State == OrderState.Cancelled)
            {
                order.StateChanged -= HandleOrderStateChanged;
                _activeOrderCount = Mathf.Max(0, _activeOrderCount - 1);
                _activeOrders.Remove(order);

                // 하루 정산 집계: 완료 = 성공한 주문, 취소 = 실패한 주문 (취침 정산서 표시용)
                if (order.State == OrderState.Completed)
                {
                    DailyStats.AddCompletedOrder();
                }
                else
                {
                    DailyStats.AddFailedOrder();
                }
            }
        }

        /// <summary>
        /// AI 직원이 다음 주문을 가져가 조리를 시작한다.
        /// 이미 취소된 주문(손님 퇴장 등)은 건너뛴다. 없으면 null.
        /// </summary>
        public Order TakeNextOrder()
        {
            while (_pendingOrders.Count > 0)
            {
                Order order = _pendingOrders.Dequeue();
                if (order.State == OrderState.Pending)
                {
                    order.StartCooking();
                    return order;
                }
            }
            return null;
        }
    }
}
