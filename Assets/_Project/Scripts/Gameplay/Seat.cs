using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 손님이 앉을 수 있는 좌석.
    /// transform의 위치가 착석 지점, forward 방향이 앉았을 때 바라보는 방향이다.
    /// </summary>
    public class Seat : MonoBehaviour
    {
        public bool IsOccupied { get; private set; }

        /// <summary>손님 배정 시 점유 처리한다.</summary>
        public void Reserve()
        {
            IsOccupied = true;
        }

        /// <summary>손님 퇴장 시 좌석을 반납한다.</summary>
        public void Release()
        {
            IsOccupied = false;
        }
    }
}
