using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 손님이 앉을 수 있는 좌석.
    /// transform의 위치가 착석 지점, forward 방향이 앉았을 때 바라보는 방향이다.
    /// </summary>
    public class Seat : MonoBehaviour
    {
        [Tooltip("좌석 진입 경유지(선택) — 통로에서 좌석으로 꺾어 들어오는 지점. 비워두면 접근점으로 직행한다")]
        [SerializeField] private Transform _entryWaypoint;

        public bool IsOccupied { get; private set; }

        /// <summary>새 손님을 배정할 수 있는 상태인지 여부.</summary>
        public bool IsAvailable => !IsOccupied;

        /// <summary>좌석 진입 경유지. 없으면 null — 호출부에서 직행 동선으로 처리한다.</summary>
        public Transform EntryWaypoint => _entryWaypoint;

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
