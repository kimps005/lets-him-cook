using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어가 상호작용 키(F)로 주울 수 있는 아이템임을 표시하는 마커 컴포넌트.
    /// 손 뼈대에 부착될 때 적용할 로컬 위치/회전 오프셋을 아이템별로 보정할 수 있다.
    /// </summary>
    public class PickupableItem : MonoBehaviour
    {
        [Header("손에 쥐었을 때의 오프셋")]
        [SerializeField] private Vector3 _heldLocalPosition = Vector3.zero;
        [SerializeField] private Vector3 _heldLocalEulerAngles = Vector3.zero;

        /// <summary>손 뼈대 기준 로컬 위치 오프셋.</summary>
        public Vector3 HeldLocalPosition => _heldLocalPosition;

        /// <summary>"똑바로 세워 든 자세(월드 기준)"에 곱해질 회전 오프셋. 기본값이면 아이템이 수직으로 선다.</summary>
        public Quaternion HeldLocalRotation => Quaternion.Euler(_heldLocalEulerAngles);

        // 게임 시작 시점의 원위치(선반 자리 등) — "다시 정리하기"의 복귀 지점
        private Vector3 _originPosition;
        private Quaternion _originRotation;
        private Transform _originParent;

        /// <summary>원위치(월드 좌표). 되돌려놓기 거리 판정에 사용한다.</summary>
        public Vector3 OriginPosition => _originPosition;

        private void Awake()
        {
            _originPosition = transform.position;
            _originRotation = transform.rotation;
            _originParent = transform.parent;
        }

        /// <summary>아이템을 게임 시작 시점의 자리(부모/위치/회전)로 되돌려놓는다.</summary>
        public void ReturnToOrigin()
        {
            transform.SetParent(_originParent);
            transform.SetPositionAndRotation(_originPosition, _originRotation);
            gameObject.SetActive(true);
        }
    }
}
