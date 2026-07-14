using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 계산대 앞 주문 지점. 손님이 입장하면 먼저 이곳에 줄을 서서 주문한다.
    /// transform 위치가 줄 맨 앞(주문 위치), forward가 계산대를 바라보는 방향이며,
    /// 대기 줄은 transform.right 방향(주방 통로를 따라 동쪽)으로 한 칸씩 늘어난다.
    /// </summary>
    public class OrderCounter : MonoBehaviour
    {
        [Tooltip("대기 줄에서 손님 사이의 간격(m)")]
        [SerializeField] private float _queueSpacing = 1.1f;

        // 선착순 대기열 — 손님 수가 적으므로 List의 선형 탐색 O(n)으로 충분하다
        private readonly List<Customer> _queue = new List<Customer>();

        /// <summary>줄 맨 앞에서 주문할 때 계산대를 바라보는 회전.</summary>
        public Quaternion FacingRotation => transform.rotation;

        /// <summary>대기열에 합류한다. 이미 서 있으면 무시된다.</summary>
        public void JoinQueue(Customer customer)
        {
            if (customer != null && !_queue.Contains(customer))
            {
                _queue.Add(customer);
            }
        }

        /// <summary>주문을 마쳤거나 퇴장하는 손님을 대기열에서 제거한다. 뒷사람은 자동으로 한 칸씩 당겨진다.</summary>
        public void LeaveQueue(Customer customer)
        {
            _queue.Remove(customer);
        }

        /// <summary>해당 손님이 줄 맨 앞(주문 차례)인지 여부.</summary>
        public bool IsFront(Customer customer)
        {
            return _queue.Count > 0 && _queue[0] == customer;
        }

        /// <summary>
        /// 해당 손님이 서 있어야 할 줄 위치를 반환한다.
        /// 줄에 없으면(방어) 맨 뒤 칸을 반환해 자연스럽게 합류하도록 한다.
        /// </summary>
        public Vector3 GetStandPosition(Customer customer)
        {
            int index = _queue.IndexOf(customer);
            if (index < 0)
            {
                index = _queue.Count;
            }
            return transform.position + transform.right * (_queueSpacing * index);
        }
    }
}
