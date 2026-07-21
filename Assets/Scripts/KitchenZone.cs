using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 주방 영역 판정용 존 — 트레이 번호 라벨의 "주방에서만 보이기" 기준.
    /// 씬에 BoxCollider(트리거)와 함께 1개만 배치하고, 정적 Contains(위치)로 영역 안 여부를 판정한다.
    /// 방어적 폴백: 존이 씬에 없으면 항상 true(어디서나 표시)를 반환해 기능이 조용히 죽지 않게 한다.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KitchenZone : MonoBehaviour
    {
        private static KitchenZone _instance;

        private BoxCollider _bounds;

        private void Awake()
        {
            _instance = this;
            _bounds = GetComponent<BoxCollider>();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>지정 위치가 주방 영역 안인지 판정한다. 존이 씬에 없으면 항상 true.</summary>
        public static bool Contains(Vector3 position)
        {
            if (_instance == null || _instance._bounds == null)
            {
                return true;
            }

            return _instance._bounds.bounds.Contains(position);
        }
    }
}
