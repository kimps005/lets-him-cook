using System;
using Data;

namespace Gameplay
{
    /// <summary>
    /// 주문의 처리 상태.
    /// </summary>
    public enum OrderState
    {
        Pending,   // 접수됨, 조리 대기 중
        Cooking,   // AI 직원이 조리 중
        Completed, // 음식 전달 완료
        Cancelled  // 손님 인내심 소진 등으로 취소됨
    }

    /// <summary>
    /// 손님 한 명이 발행한 주문 1건.
    /// 손님(발행자)과 AI 직원(처리자)이 공유하는 런타임 데이터이다.
    /// </summary>
    public class Order
    {
        public MenuItemData Menu { get; private set; }
        public Customer Customer { get; private set; }
        public OrderState State { get; private set; }

        /// <summary>접수 순서대로 발급되는 주문 번호(번호표). HUD 주문서와 손님 머리 위 배지에 표시된다.</summary>
        public int Number { get; private set; }

        /// <summary>상태가 실제로 바뀔 때마다 발행되는 이벤트 — 주문서 HUD가 구독한다.</summary>
        public event Action<Order> StateChanged;

        public Order(MenuItemData menu, Customer customer, int number)
        {
            Menu = menu;
            Customer = customer;
            Number = number;
            State = OrderState.Pending;
        }

        /// <summary>AI 직원이 조리를 시작할 때 호출한다.</summary>
        public void StartCooking()
        {
            if (State == OrderState.Pending)
            {
                State = OrderState.Cooking;
                StateChanged?.Invoke(this);
            }
        }

        /// <summary>음식이 손님에게 전달됐을 때 호출한다.</summary>
        public void Complete()
        {
            // 이미 취소된 주문은 완료 처리하지 않는다 (손님이 떠난 뒤 음식이 나온 경우)
            if (State != OrderState.Cancelled && State != OrderState.Completed)
            {
                State = OrderState.Completed;
                StateChanged?.Invoke(this);
            }
        }

        /// <summary>손님이 기다리다 떠나는 등 주문이 무효화될 때 호출한다.</summary>
        public void Cancel()
        {
            // 이미 완료된 주문은 취소할 수 없다
            if (State != OrderState.Completed && State != OrderState.Cancelled)
            {
                State = OrderState.Cancelled;
                StateChanged?.Invoke(this);
            }
        }
    }
}
