using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어 주변의 PickupableItem을 감지하고, 상호작용 키(F) 입력 시
    /// 오른손 뼈대(Hand_Right_jnt)에 부착하여 손에 들게 하는 스크립트.
    /// </summary>
    public class Player_ItemPickup : MonoBehaviour
    {
        [Header("줍기 설정")]
        [SerializeField] private KeyCode _pickupKey = KeyCode.F;
        [SerializeField] private float _pickupRange = 2f;

        [Header("아이템을 부착할 손 뼈대 (비워두면 자동 탐색)")]
        [SerializeField] private Transform _handBone;

        private PickupableItem[] _itemsInScene;
        private PickupableItem _heldItem;

        /// <summary>현재 아이템을 손에 들고 있는지 여부. 1인칭 손 연출 등 외부 시스템이 구독한다.</summary>
        public bool IsHoldingItem => _heldItem != null;

        private void Awake()
        {
            if (_handBone == null)
            {
                _handBone = transform.Find(
                    "Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt/Forearm_Right_jnt/Hand_Right_jnt");
            }
        }

        private void Start()
        {
            // 매 프레임 탐색 비용을 피하기 위해 씬에 존재하는 줍기 가능 아이템을 시작 시 1회 캐싱한다.
            _itemsInScene = FindObjectsByType<PickupableItem>(FindObjectsSortMode.None);
        }

        private void Update()
        {
            if (!Input.GetKeyDown(_pickupKey))
            {
                return;
            }

            // 이미 들고 있으면 내려놓고, 아니면 범위 내 아이템을 줍는다.
            if (_heldItem != null)
            {
                Drop();
                return;
            }

            PickupableItem target = FindNearestItemInRange();
            if (target != null)
            {
                Equip(target);
            }
        }

        /// <summary>
        /// 줍기 범위 내에서 가장 가까운 아이템을 찾는다. 아이템 수가 적으므로 선형 탐색 O(n)으로 충분하다.
        /// </summary>
        private PickupableItem FindNearestItemInRange()
        {
            PickupableItem nearest = null;
            float nearestSqrDistance = _pickupRange * _pickupRange;

            foreach (PickupableItem item in _itemsInScene)
            {
                // 이미 파괴되었거나 비활성화된 아이템은 건너뛴다.
                if (item == null || !item.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float sqrDistance = (item.transform.position - transform.position).sqrMagnitude;
                if (sqrDistance <= nearestSqrDistance)
                {
                    nearestSqrDistance = sqrDistance;
                    nearest = item;
                }
            }

            return nearest;
        }

        /// <summary>
        /// 아이템을 오른손 뼈대의 자식으로 부착하고, 아이템별 그립 오프셋을 적용한다.
        /// </summary>
        private void Equip(PickupableItem item)
        {
            if (_handBone == null)
            {
                Debug.LogWarning("Player_ItemPickup: 손 뼈대(Hand_Right_jnt)를 찾지 못해 아이템을 장착할 수 없습니다.");
                return;
            }

            _heldItem = item;

            // 콜라이더가 있는 아이템이라면 손 안에서 물리 충돌을 일으키지 않도록 비활성화한다.
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = false;
            }

            item.transform.SetParent(_handBone);
            item.transform.localPosition = item.HeldLocalPosition;
            item.transform.localRotation = item.HeldLocalRotation;
        }

        /// <summary>
        /// 들고 있는 아이템을 손에서 분리하여 플레이어 전방 발밑 바닥에 내려놓는다.
        /// </summary>
        private void Drop()
        {
            PickupableItem item = _heldItem;
            _heldItem = null;

            item.transform.SetParent(null);

            // 플레이어의 발 높이(루트 y)를 바닥 기준으로 삼아 전방 0.6m 지점에 수평으로 놓는다.
            Vector3 dropPosition = transform.position + transform.forward * 0.6f;
            item.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            item.transform.position = dropPosition;

            // 렌더러 바운즈 기준으로 아이템의 밑면이 바닥에 밀착되도록 y를 보정한다.
            Renderer itemRenderer = item.GetComponentInChildren<Renderer>();
            if (itemRenderer != null)
            {
                float bottomOffset = itemRenderer.bounds.min.y - item.transform.position.y;
                item.transform.position = new Vector3(
                    dropPosition.x, transform.position.y - bottomOffset + 0.001f, dropPosition.z);
            }

            // 줍기 시 꺼두었던 콜라이더를 다시 활성화한다.
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }
        }
    }
}
