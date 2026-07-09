using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어 주변의 PickupableItem을 감지하고, 상호작용 키(F) 입력 시 인벤토리(최대 5칸)에 수납한다.
    /// 숫자 키(1~5)로 해당 슬롯의 아이템을 오른손 뼈대(Hand_Right_jnt)에 들거나 다시 집어넣고,
    /// 버리기 키(Q)로 손에 든 아이템을 인벤토리에서 빼서 바닥에 내려놓는다.
    /// </summary>
    public class Player_ItemPickup : MonoBehaviour
    {
        [Header("줍기 설정")]
        [SerializeField] private KeyCode _pickupKey = KeyCode.F;
        [SerializeField] private float _pickupRange = 2f;

        [Header("버리기 설정")]
        [SerializeField] private KeyCode _dropKey = KeyCode.Q;

        [Header("아이템을 부착할 손 뼈대 (비워두면 자동 탐색)")]
        [SerializeField] private Transform _handBone;

        /// <summary>인벤토리 슬롯 수. 슬롯 선택 키(1~5)와 개수가 일치해야 한다.</summary>
        public const int INVENTORY_SIZE = 5;

        /// <summary>슬롯 인덱스(0~4)와 1:1 대응하는 선택 키.</summary>
        private static readonly KeyCode[] SLOT_KEYS =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5
        };

        private PickupableItem[] _itemsInScene;
        private readonly PickupableItem[] _inventory = new PickupableItem[INVENTORY_SIZE];
        private int _heldSlotIndex = -1;

        /// <summary>현재 아이템을 손에 들고 있는지 여부. 1인칭 손 연출 등 외부 시스템이 구독한다.</summary>
        public bool IsHoldingItem => _heldSlotIndex >= 0;

        /// <summary>현재 손에 들고 있는 슬롯 인덱스(0~4). 아무것도 들지 않았으면 -1. 인벤토리 UI가 구독한다.</summary>
        public int HeldSlotIndex => _heldSlotIndex;

        /// <summary>
        /// 지정한 슬롯에 수납된 아이템을 반환한다. 빈 슬롯이거나 범위를 벗어나면 null.
        /// </summary>
        public PickupableItem GetItemInSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= INVENTORY_SIZE)
            {
                return null;
            }

            return _inventory[slotIndex];
        }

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
            if (Input.GetKeyDown(_pickupKey))
            {
                TryPickup();
                return;
            }

            if (Input.GetKeyDown(_dropKey))
            {
                DropHeldItem();
                return;
            }

            HandleSlotSelection();
        }

        /// <summary>
        /// 숫자 키(1~5) 입력을 감지해 해당 슬롯의 아이템을 든다.
        /// 이미 들고 있는 슬롯의 키를 다시 누르면 아이템을 인벤토리에 집어넣는다.
        /// </summary>
        private void HandleSlotSelection()
        {
            for (int slotIndex = 0; slotIndex < SLOT_KEYS.Length; slotIndex++)
            {
                if (!Input.GetKeyDown(SLOT_KEYS[slotIndex]))
                {
                    continue;
                }

                // 빈 슬롯을 선택하면 아무 일도 하지 않는다.
                if (_inventory[slotIndex] == null)
                {
                    return;
                }

                if (slotIndex == _heldSlotIndex)
                {
                    Unequip();
                }
                else
                {
                    Equip(slotIndex);
                }

                return;
            }
        }

        /// <summary>
        /// 줍기 범위 내 최근접 아이템을 인벤토리의 첫 빈 슬롯에 수납하고, 곧바로 손에 들어준다.
        /// 인벤토리가 가득 차면 줍지 않는다.
        /// </summary>
        private void TryPickup()
        {
            PickupableItem target = FindNearestItemInRange();
            if (target == null)
            {
                return;
            }

            int emptySlotIndex = System.Array.IndexOf(_inventory, null);
            if (emptySlotIndex < 0)
            {
                Debug.Log("Player_ItemPickup: 인벤토리가 가득 차서 아이템을 주울 수 없습니다.");
                return;
            }

            _inventory[emptySlotIndex] = target;

            // 손 안이나 인벤토리 안에서 물리 충돌을 일으키지 않도록 콜라이더를 비활성화한다.
            foreach (Collider itemCollider in target.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = false;
            }

            Equip(emptySlotIndex);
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
                // 파괴되었거나 비활성화(인벤토리 수납 포함)되었거나 이미 인벤토리에 있는 아이템은 건너뛴다.
                if (item == null || !item.gameObject.activeInHierarchy || System.Array.IndexOf(_inventory, item) >= 0)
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
        /// 지정한 슬롯의 아이템을 오른손 뼈대의 자식으로 부착한다. 이미 다른 아이템을 들고 있었다면 먼저 집어넣는다.
        /// </summary>
        private void Equip(int slotIndex)
        {
            if (_handBone == null)
            {
                Debug.LogWarning("Player_ItemPickup: 손 뼈대(Hand_Right_jnt)를 찾지 못해 아이템을 장착할 수 없습니다.");
                return;
            }

            if (_heldSlotIndex >= 0)
            {
                Unequip();
            }

            PickupableItem item = _inventory[slotIndex];
            _heldSlotIndex = slotIndex;

            item.gameObject.SetActive(true);
            item.transform.SetParent(_handBone);
            item.transform.localPosition = item.HeldLocalPosition;
            item.transform.localRotation = item.HeldLocalRotation;
        }

        /// <summary>
        /// 손에 든 아이템을 인벤토리에서 완전히 제거하고, 플레이어 전방 발밑 바닥에 내려놓는다.
        /// </summary>
        private void DropHeldItem()
        {
            // 손에 든 아이템이 없으면 버릴 것도 없다.
            if (_heldSlotIndex < 0)
            {
                return;
            }

            PickupableItem item = _inventory[_heldSlotIndex];
            _inventory[_heldSlotIndex] = null;
            _heldSlotIndex = -1;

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

            // 줍기 시 꺼두었던 콜라이더를 다시 활성화하여 상태 대칭을 유지한다.
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }
        }

        /// <summary>
        /// 손에 든 아이템을 손에서 분리해 비활성화(인벤토리 보관 상태)한다.
        /// </summary>
        private void Unequip()
        {
            if (_heldSlotIndex < 0)
            {
                return;
            }

            PickupableItem item = _inventory[_heldSlotIndex];
            _heldSlotIndex = -1;

            item.transform.SetParent(null);
            item.gameObject.SetActive(false);
        }
    }
}
