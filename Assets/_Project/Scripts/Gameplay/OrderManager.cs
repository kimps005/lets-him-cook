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

        // 번호표는 1번부터 순차 발급한다
        private int _nextOrderNumber = 1;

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

        /// <summary>새 아침: 번호표 발급기를 1번으로 되돌린다.</summary>
        private void HandleDayStarted()
        {
            _nextOrderNumber = 1;
        }

        /// <summary>손님의 단품 주문을 접수하고 번호표를 발급해 큐에 넣는다.</summary>
        public Order CreateOrder(MenuItemData menu, Customer customer)
        {
            return CreateOrder(new[] { menu }, customer);
        }

        /// <summary>손님의 다품목 주문(세트메뉴 등)을 접수하고 번호표를 발급해 큐에 넣는다.</summary>
        public Order CreateOrder(IReadOnlyList<MenuItemData> items, Customer customer)
        {
            Order order = new Order(items, customer, _nextOrderNumber++);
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
