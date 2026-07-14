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

        public int PendingCount => _pendingOrders.Count;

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

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>손님의 주문을 접수하고 번호표를 발급해 큐에 넣는다.</summary>
        public Order CreateOrder(MenuItemData menu, Customer customer)
        {
            Order order = new Order(menu, customer, _nextOrderNumber++);
            _pendingOrders.Enqueue(order);
            Debug.Log($"[OrderManager] 주문 접수: No.{order.Number:D2} {menu.displayName} (대기 {_pendingOrders.Count}건)");
            OrderCreated?.Invoke(order);
            return order;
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
