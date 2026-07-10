using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 버거 조립대 (카운터의 회색 조립 구역).
    /// 재료를 손에 들고 조립대를 조준해 F를 누르면 조립대 위에 차례로 쌓인다.
    /// 재료는 어떤 순서로든 자유롭게 쌓을 수 있으며, 번(위)을 올리는 순간 조립이 완성된다.
    /// 완성 시 쌓인 순서(아래→위)를 레시피 11종과 대조해 일치하면 해당 버거 이름, 아니면 "이상한버거"가 되고,
    /// 스택 전체가 하나의 PickupableItem으로 합쳐져 F 한 번에 햄버거 하나로 들 수 있다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작해
    /// "놓자마자 같은 프레임에 다시 처리되는" 이중 처리를 방지한다. (IngredientBin과 동일 규약)
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(BoxCollider))]
    public class BurgerAssembler : MonoBehaviour
    {
        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        [Header("배치 설정")]
        [Tooltip("재료가 쌓이기 시작할 지점 (비워두면 조립대 콜라이더 윗면 중앙)")]
        [SerializeField] private Transform _itemAnchor;

        /// <summary>완성된 버거 오브젝트 이름에 붙는 접두사. 주문 판정 등 외부 시스템의 매칭 기준.</summary>
        public const string BURGER_NAME_PREFIX = "Burger_";

        /// <summary>레시피 11종 어디에도 없는 순서로 완성됐을 때의 버거 이름.</summary>
        private const string UNKNOWN_BURGER_NAME = "이상한버거";

        // 조립 완성의 트리거가 되는 재료 키 — 번(위)을 올리는 순간 버거가 완성된다
        private const string TOP_BUN_KEY = "번위";
        private const string BOTTOM_BUN_KEY = "번아래";

        // 재료 아이템 이름 접두사 → 레시피 대조용 재료 키 매핑
        // (이름 규약은 재료통 IngredientBin / 가공대 IngredientProcessor가 산출하는 이름 기준)
        private static readonly (string namePrefix, string key)[] INGREDIENT_TABLE =
        {
            ("SI_Food_Ingredients_BunBottom", BOTTOM_BUN_KEY),
            ("SI_Food_Ingredients_BunTop", TOP_BUN_KEY),
            ("Cooked_meat-patty", "패티"),
            ("Sliced_SI_Food_Ingredients_Cheese", "치즈"),
            ("Sliced_SI_Food_Ingredients_Tomato", "토마토"),
            ("SI_Food_Ingredients_Lettuce", "양상추"),
            ("Sliced_SI_Food_Ingredients_Onion", "양파"),
            ("SI_Food_Ingredients_Gerkin", "피클"),
        };

        // 버거 이름 → 번 사이에 들어가는 속재료 순서 (아래→위).
        // 완성 스택은 "번아래 + 속재료 목록 + 번위"와 정확히 일치해야 해당 버거로 판정된다.
        // ⚠ 스페셜버거와 올인원버거는 레시피 구성이 동일해, 먼저 정의된 스페셜버거로 판정된다.
        private static readonly (string burgerName, string[] fillings)[] RECIPES =
        {
            ("기본햄버거", new[] { "패티" }),
            ("치즈버거", new[] { "패티", "치즈" }),
            ("야채버거", new[] { "패티", "양상추", "토마토" }),
            ("클래식버거", new[] { "패티", "양상추", "양파", "피클" }),
            ("토마토버거", new[] { "패티", "토마토", "양상추" }),
            ("어니언버거", new[] { "패티", "양파", "피클" }),
            ("피클버거", new[] { "패티", "피클" }),
            ("더블치즈버거", new[] { "패티", "치즈", "치즈" }),
            ("치즈클래식버거", new[] { "패티", "치즈", "양상추", "양파", "피클" }),
            ("스페셜버거", new[] { "패티", "치즈", "토마토", "양상추", "양파", "피클" }),
            ("올인원버거", new[] { "패티", "치즈", "토마토", "양상추", "양파", "피클" }),
        };

        private Player_ItemPickup _itemPickup;
        private UnityEngine.Camera _camera;
        private Collider _aimCollider;

        // 조립 중인 재료 스택 (아래→위) — 아이템 실물과 재료 키 두 리스트는 항상 같은 길이를 유지한다
        private readonly List<PickupableItem> _stackedItems = new List<PickupableItem>();
        private readonly List<string> _stackedKeys = new List<string>();

        // 완성 후 아직 조립대 위에 남아 있는 버거 — 치워지기 전까지 새 조립을 막는다
        private PickupableItem _finishedBurger;

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
            _aimCollider = GetComponent<BoxCollider>();
        }

        private void Update()
        {
            // 완성된 버거가 플레이어 손 등 다른 곳으로 옮겨졌으면 참조를 비워 다음 조립을 허용한다
            if (_finishedBurger != null && _finishedBurger.transform.parent != transform)
            {
                _finishedBurger = null;
            }

            // 빈손 F(완성된 버거 줍기)는 Player_ItemPickup의 에임 줍기가 담당하므로 여기서는 관여하지 않는다
            if (_itemPickup == null || !_itemPickup.IsHoldingItem || !Input.GetKeyDown(_interactKey))
            {
                return;
            }

            // 플레이어가 조립대 근처에 있고, 화면 중앙 에임이 이 조립대를 조준하고 있을 때만 반응한다
            Vector3 toPlayer = _itemPickup.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _interactRange * _interactRange || !IsAimedAt())
            {
                return;
            }

            TryPlaceIngredient();
        }

        /// <summary>화면 중앙 레이가 이 조립대의 콜라이더에 먼저 닿는지 판정한다. (IngredientBin과 동일 방식)</summary>
        private bool IsAimedAt()
        {
            if (_camera == null || _aimCollider == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider == _aimCollider;
        }

        /// <summary>
        /// 손에 든 아이템이 버거 재료이면 스택 맨 위에 쌓는다.
        /// 번(위)을 올렸다면 그 즉시 조립을 완성 처리한다.
        /// </summary>
        private void TryPlaceIngredient()
        {
            if (_finishedBurger != null)
            {
                return; // 완성된 버거를 먼저 치워야 다음 조립을 시작할 수 있다
            }

            PickupableItem held = _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex);
            string key = FindIngredientKey(held.name);
            if (key == null)
            {
                return; // 버거 재료가 아닌 아이템은 쌓을 수 없다
            }

            PickupableItem item = _itemPickup.TakeHeldItem();
            item.transform.SetParent(transform);
            item.transform.rotation = Quaternion.identity;
            AlignToStackTop(item);
            // 콜라이더는 줍기 시점에 꺼진 상태를 유지한다 — 에임 레이가 조립대 콜라이더에 계속 닿아
            // 다음 재료를 이어서 쌓을 수 있다. (완성 시점에 일괄 재활성화)

            _stackedItems.Add(item);
            _stackedKeys.Add(key);

            if (key == TOP_BUN_KEY)
            {
                FinishAssembly();
            }
        }

        /// <summary>
        /// 프리팹 피벗이 메시 중심/모서리에 있어도 재료가 스택 꼭대기에 딱 붙도록,
        /// 렌더러 바운드 기준으로 수평 중심과 바닥 높이를 정렬한다. (IngredientBin의 재고 쌓기와 동일 방식)
        /// </summary>
        private void AlignToStackTop(PickupableItem item)
        {
            Vector3 anchor = GetAnchorPosition();

            // 새 재료의 바닥이 현재 스택 꼭대기(비었으면 조립대 표면)에 오도록 기준 높이를 잡는다
            float baseY = anchor.y;
            if (_stackedItems.Count > 0)
            {
                Renderer topRenderer = _stackedItems[_stackedItems.Count - 1].GetComponentInChildren<Renderer>();
                if (topRenderer != null)
                {
                    baseY = topRenderer.bounds.max.y;
                }
            }

            item.transform.position = new Vector3(anchor.x, baseY, anchor.z);

            Renderer itemRenderer = item.GetComponentInChildren<Renderer>();
            if (itemRenderer != null)
            {
                Vector3 boundsOffset = itemRenderer.bounds.center - item.transform.position;
                item.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                item.transform.position += Vector3.up * (baseY + 0.002f - itemRenderer.bounds.min.y);
            }
        }

        /// <summary>
        /// 조립 완성: 쌓인 순서로 버거 이름을 판정하고, 스택 전체를 하나의 묶음 오브젝트로 합친다.
        /// 각 층의 PickupableItem 컴포넌트는 제거해 버거가 "한 덩어리"로만 조준/줍기되게 한다.
        /// </summary>
        private void FinishAssembly()
        {
            string burgerName = MatchRecipeName();
            int layerCount = _stackedKeys.Count;

            GameObject burger = new GameObject(BURGER_NAME_PREFIX + burgerName);
            burger.transform.position = GetAnchorPosition();
            burger.transform.SetParent(transform, true);

            foreach (PickupableItem layer in _stackedItems)
            {
                layer.transform.SetParent(burger.transform, true);

                // 층 오브젝트의 PickupableItem을 제거 — 에임 줍기가 층 하나가 아닌 버거 전체를 잡게 한다
                Destroy(layer);

                // 줍기 시점에 꺼두었던 콜라이더를 되살려 완성된 버거가 에임 조준 대상이 되게 한다
                foreach (Collider layerCollider in layer.GetComponentsInChildren<Collider>())
                {
                    layerCollider.enabled = true;
                }
            }

            _stackedItems.Clear();
            _stackedKeys.Clear();

            PickupableItem pickupable = burger.AddComponent<PickupableItem>();
            pickupable.IsStackable = false;         // 완성품은 같은 종류끼리 쌓기 대상이 아니다
            pickupable.OriginReturnEnabled = false; // 조립대 자리로 '되돌려놓기'는 새 조립과 겹치므로 차단

            _finishedBurger = pickupable;

            Debug.Log($"[BurgerAssembler] 버거 완성: {burger.name} ({layerCount}층)");
        }

        /// <summary>
        /// 쌓인 재료 키 순서를 레시피 11종과 대조해 버거 이름을 반환한다.
        /// 맨 아래 번(아래), 맨 위 번(위) 규격을 지키지 못했거나 어떤 레시피와도 다르면 "이상한버거".
        /// </summary>
        private string MatchRecipeName()
        {
            // 스택 규격 검사: 최소 3층(번아래 + 속재료 1개 이상 + 번위)이어야 정식 버거 후보다
            if (_stackedKeys.Count < 3 ||
                _stackedKeys[0] != BOTTOM_BUN_KEY ||
                _stackedKeys[_stackedKeys.Count - 1] != TOP_BUN_KEY)
            {
                return UNKNOWN_BURGER_NAME;
            }

            foreach ((string burgerName, string[] fillings) in RECIPES)
            {
                if (MatchesFillings(fillings))
                {
                    return burgerName;
                }
            }

            return UNKNOWN_BURGER_NAME;
        }

        /// <summary>번 사이의 속재료 순서가 지정한 레시피와 정확히 일치하는지 판정한다.</summary>
        private bool MatchesFillings(string[] fillings)
        {
            // 번아래(1층) + 속재료 + 번위(꼭대기) 이므로 전체 층수는 속재료 수 + 2여야 한다
            if (_stackedKeys.Count != fillings.Length + 2)
            {
                return false;
            }

            for (int i = 0; i < fillings.Length; i++)
            {
                if (_stackedKeys[i + 1] != fillings[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>아이템 이름 접두사로 레시피 대조용 재료 키를 찾는다. 버거 재료가 아니면 null.</summary>
        private string FindIngredientKey(string itemName)
        {
            foreach ((string namePrefix, string key) in INGREDIENT_TABLE)
            {
                if (itemName.StartsWith(namePrefix))
                {
                    return key;
                }
            }

            return null;
        }

        /// <summary>재료가 쌓이기 시작하는 지점. 앵커가 없으면 조립대 콜라이더 윗면 중앙.</summary>
        private Vector3 GetAnchorPosition()
        {
            if (_itemAnchor != null)
            {
                return _itemAnchor.position;
            }

            Bounds bounds = _aimCollider.bounds;
            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }
    }
}
