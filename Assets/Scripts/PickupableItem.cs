using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어가 상호작용 키(F)로 주울 수 있는 아이템임을 표시하는 마커 컴포넌트.
    /// 손 뼈대에 부착될 때 적용할 로컬 위치/회전 오프셋을 아이템별로 보정할 수 있다.
    /// </summary>
    public class PickupableItem : MonoBehaviour
    {
        [Header("손에 쥐었을 때의 로컬 오프셋")]
        [SerializeField] private Vector3 _heldLocalPosition = Vector3.zero;
        [SerializeField] private Vector3 _heldLocalEulerAngles = Vector3.zero;

        /// <summary>손 뼈대 기준 로컬 위치 오프셋.</summary>
        public Vector3 HeldLocalPosition => _heldLocalPosition;

        /// <summary>손 뼈대 기준 로컬 회전 오프셋.</summary>
        public Quaternion HeldLocalRotation => Quaternion.Euler(_heldLocalEulerAngles);
    }
}
