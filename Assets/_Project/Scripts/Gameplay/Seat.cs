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

        /// <summary>테이블 위에 수거되지 않은 팁이 남아 있는지 여부 (기획서 §5-⑥: 수거 전까지 테이블 사용 불가).</summary>
        public bool HasTip { get; private set; }

        /// <summary>새 손님을 배정할 수 있는 상태인지 여부 — 비어 있고 팁도 치워져 있어야 한다.</summary>
        public bool IsAvailable => !IsOccupied && !HasTip;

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

        /// <summary>손님이 팁을 놓고 갈 때 테이블을 잠근다.</summary>
        public void PlaceTip()
        {
            HasTip = true;
        }

        /// <summary>팁이 수거되거나 소멸했을 때 테이블 잠금을 푼다.</summary>
        public void ClearTip()
        {
            HasTip = false;
        }
    }
}
