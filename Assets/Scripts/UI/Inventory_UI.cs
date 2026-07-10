using UnityEngine;
using UnityEngine.UIElements;

namespace Scripts.UI
{
    /// <summary>
    /// 화면 하단의 인벤토리 HUD(슬롯 1~5)를 갱신하는 스크립트.
    /// Player_ItemPickup의 인벤토리 상태를 매 프레임 읽어(폴링) 각 슬롯에 아이템 썸네일 이미지를 표시하고,
    /// 현재 선택된 슬롯(손이 비어 있어도 1~5키로 이동)을 강조 스타일(slot--held)로 표시한다.
    /// 썸네일은 ItemIconGenerator가 아이템별로 1회 촬영 후 캐싱한다.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class Inventory_UI : MonoBehaviour
    {
        [Header("참조 (비워두면 자동 탐색)")]
        [SerializeField] private Player_ItemPickup _itemPickup;

        /// <summary>손에 든 슬롯 강조용 USS 클래스 이름.</summary>
        private const string HELD_CLASS = "slot--held";

        private VisualElement[] _slots;
        private VisualElement[] _itemIcons;

        private void Awake()
        {
            if (_itemPickup == null)
            {
                _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            }
        }

        private void OnEnable()
        {
            // UIDocument의 비주얼 트리에서 슬롯 요소들을 이름 규칙(slot-N)으로 1회 캐싱한다.
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            _slots = new VisualElement[Player_ItemPickup.INVENTORY_SIZE];
            _itemIcons = new VisualElement[Player_ItemPickup.INVENTORY_SIZE];

            for (int slotIndex = 0; slotIndex < Player_ItemPickup.INVENTORY_SIZE; slotIndex++)
            {
                _slots[slotIndex] = root.Q<VisualElement>("slot-" + slotIndex);
                _itemIcons[slotIndex] = root.Q<VisualElement>("slot-" + slotIndex + "-icon");
            }
        }

        private void Update()
        {
            if (_itemPickup == null)
            {
                return;
            }

            for (int slotIndex = 0; slotIndex < _slots.Length; slotIndex++)
            {
                // UXML 구조가 예상과 다르면(요소 누락) 해당 슬롯은 건너뛴다.
                if (_slots[slotIndex] == null || _itemIcons[slotIndex] == null)
                {
                    continue;
                }

                PickupableItem item = _itemPickup.GetItemInSlot(slotIndex);

                // 아이콘은 아이템별로 최초 1회만 촬영되고 이후에는 캐시 조회라 매 프레임 호출해도 저렴하다.
                Texture2D icon = item != null ? ItemIconGenerator.GetIcon(item) : null;
                _itemIcons[slotIndex].style.backgroundImage =
                    icon != null ? new StyleBackground(icon) : new StyleBackground(StyleKeyword.None);

                if (slotIndex == _itemPickup.SelectedSlotIndex)
                {
                    _slots[slotIndex].AddToClassList(HELD_CLASS);
                }
                else
                {
                    _slots[slotIndex].RemoveFromClassList(HELD_CLASS);
                }
            }
        }
    }
}
