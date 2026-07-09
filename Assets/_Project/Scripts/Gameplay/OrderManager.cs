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

        public int PendingCount => _pendingOrders.Count;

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

        /// <summary>손님의 주문을 접수하고 큐에 넣는다.</summary>
        public Order CreateOrder(MenuItemData menu, Customer customer)
        {
            Order order = new Order(menu, customer);
            _pendingOrders.Enqueue(order);
            Debug.Log($"[OrderManager] 주문 접수: {menu.displayName} (대기 {_pendingOrders.Count}건)");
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
