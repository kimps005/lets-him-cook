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

        // 내부 오브젝트 이름 접두사 → 화면 표시용 한글 이름 매핑.
        // StartsWith로 앞에서부터 대조하므로 더 긴(구체적인) 접두사가 반드시 먼저 와야 한다.
        // (버거는 "Burger_" 뒤가 이미 한글 이름이라 접두사만 잘라 그대로 쓴다)
        private static readonly (string namePrefix, string displayName)[] DISPLAY_NAME_TABLE =
        {
            ("Packed_Fries", "감자튀김"),
            ("Filled_Cola", "콜라"),
            ("Cooked_meat-patty", "구운 패티"),
            ("Cooked_Bacon", "구운 베이컨"),
            ("Sliced_SI_Food_Ingredients_Cheese", "썰린 치즈"),
            ("Sliced_SI_Food_Ingredients_Onion", "썰린 양파"),
            ("Sliced_SI_Food_Ingredients_Tomato", "썰린 토마토"),
            ("Sliced_PotatoCut", "썰린 감자"),
            ("SI_Food_Ingredients_BunBottom", "빵(아래)"),
            ("SI_Food_Ingredients_BunTop", "빵(위)"),
            ("SI_Food_Ingredients_Cheese", "치즈"),
            ("SI_Food_Ingredients_Gerkin", "피클"),
            ("SI_Food_Ingredients_Lettuce", "양상추"),
            ("SI_Food_Ingredients_Onion", "양파"),
            ("SI_Food_Ingredients_Patty", "생패티"),
            ("SI_Food_Ingredients_Tomato", "토마토"),
            ("SI_Food_Organic_Tomato", "토마토"),
            ("cheese", "치즈"),
            ("onion", "양파"),
            ("BaconRaw", "생베이컨"),
            ("Bacon", "베이컨"),
            ("PotatoFried", "감자튀김"),
            ("PotatoCut", "썰린 감자"),
            ("Potato", "감자"),
            ("Fried_", "감자튀김"),
            ("Fries", "감자튀김"),
            ("CupEmpty", "빈 컵"),
            ("ServingTray", "트레이"),
            ("Mop", "대걸레"),
            ("Furniture_Wallpaper", "벽지"),
            ("Furniture_Floor", "바닥재"),
            ("Furniture_Bed", "침대"),
            ("Furniture_Desk", "책상"),
            ("Furniture_Plant", "화분"),
            ("Furniture_Rug", "러그"),
            ("Furniture_TV", "TV"),
            ("Furniture_Sofa", "소파"),
            ("Furniture_Chair", "의자"),
            ("Furniture_Bookshelf", "책장"),
            ("Furniture_DiningTable", "식탁"),
            // 커튼은 색상별 접미사가 붙는다 — 구체적인 색 항목이 먼저, 맨 뒤의 일반 항목은
            // 나중에 색이 추가돼도 영어 이름이 새지 않게 하는 안전망이다
            ("Furniture_CurtainRed", "커튼 (빨강)"),
            ("Furniture_CurtainBlue", "커튼 (파랑)"),
            ("Furniture_CurtainYellow", "커튼 (노랑)"),
            ("Furniture_CurtainPurple", "커튼 (보라)"),
            ("Furniture_Curtain", "커튼"),
            ("Furniture_Window", "창문"),
            ("Furniture_TrashBin", "쓰레기통"),
            ("Furniture_PetNote", "쪽지"),
            // 품종 항목은 반드시 기본 항목(Pet_Dog/Pet_Cat)보다 앞에 온다 — 뒤에 두면
            // 접두사가 먼저 걸려 웰시코기가 "강아지"로 표시된다
            ("Pet_DogCorgi", "웰시코기"),
            ("Pet_Dog", "강아지"),
            ("Pet_CatBlack", "까만 고양이"),
            ("Pet_Cat", "고양이"),
            ("Pet_FoodBowl", "사료 그릇"),
            ("Pet_Food", "펫 사료"),
            ("Pet_Bed", "펫 침대"),
        };

        private VisualElement[] _slots;
        private VisualElement[] _itemIcons;
        private Label[] _itemNameLabels;
        private Font _koreanFont; // UI Toolkit 기본 폰트에는 한글 글리프가 없어 OS 폰트를 지정한다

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
            _itemNameLabels = new Label[Player_ItemPickup.INVENTORY_SIZE];

            // 한글 표시용 OS 폰트를 1회만 생성해 모든 라벨이 공유한다 (재료통 라벨과 동일 규약)
            if (_koreanFont == null)
            {
                _koreanFont = Font.CreateDynamicFontFromOSFont("Malgun Gothic", 12);
            }

            for (int slotIndex = 0; slotIndex < Player_ItemPickup.INVENTORY_SIZE; slotIndex++)
            {
                _slots[slotIndex] = root.Q<VisualElement>("slot-" + slotIndex);
                _itemIcons[slotIndex] = root.Q<VisualElement>("slot-" + slotIndex + "-icon");
                _itemNameLabels[slotIndex] = CreateNameLabel(_slots[slotIndex], _koreanFont);
            }
        }

        /// <summary>슬롯 하단에 아이템 이름을 표시할 라벨을 코드로 만들어 붙인다.</summary>
        private static Label CreateNameLabel(VisualElement slot, Font koreanFont)
        {
            if (slot == null)
            {
                return null;
            }

            var label = new Label(string.Empty);
            label.pickingMode = PickingMode.Ignore; // 클릭 판정에 관여하지 않는 순수 표시용
            label.style.position = Position.Absolute;
            label.style.left = 0;
            label.style.right = 0;
            label.style.bottom = 2;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.fontSize = 11;
            label.style.color = Color.white;
            label.style.textShadow = new TextShadow { offset = new Vector2(1f, 1f), color = new Color(0f, 0f, 0f, 0.8f) };
            if (koreanFont != null)
            {
                label.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(koreanFont));
            }
            slot.Add(label);
            return label;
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

                // 슬롯 하단에 아이템의 한글 이름을 표시해 무엇을 들고 있는지 알 수 있게 한다
                if (_itemNameLabels[slotIndex] != null)
                {
                    _itemNameLabels[slotIndex].text = item != null ? GetDisplayName(item.name) : string.Empty;
                }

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

        /// <summary>내부 오브젝트 이름을 화면 표시용 한글 이름으로 바꾼다. 매핑에 없으면 원래 이름 그대로.</summary>
        private static string GetDisplayName(string itemName)
        {
            // 완성 버거는 "Burger_" 뒤가 이미 한글 이름(치즈버거 등)이므로 접두사만 잘라낸다
            if (itemName.StartsWith("Burger_"))
            {
                return itemName.Substring("Burger_".Length);
            }

            foreach ((string namePrefix, string displayName) in DISPLAY_NAME_TABLE)
            {
                if (itemName.StartsWith(namePrefix))
                {
                    return displayName;
                }
            }
            return itemName;
        }
    }
}
