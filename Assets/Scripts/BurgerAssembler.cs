using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 버거 조립 관리자 — 카운터에 놓인 서빙 트레이 위에서 조립한다.
    /// 재료를 손에 들고 트레이를 조준해 F를 누르면 그 트레이의 빈 슬롯 위에 차례로 쌓인다.
    /// 트레이마다 동시에 하나의 조립이 진행될 수 있고, 번(위)을 올리는 순간 조립이 완성되어
    /// 완성 버거가 그 트레이의 슬롯에 적재된다 (이후 서빙 흐름은 기존 트레이 적재와 동일).
    /// 번(아래)는 한 조립에 하나만 — 같은 류의 번이 겹쳐 쌓이는 것을 막는다.
    /// 완성 시 번 사이 속재료의 구성(종류·개수)을 레시피 7종과 대조해 일치하면 해당 버거 이름,
    /// 아니면 "이상한버거"가 되고 (속재료 순서는 무관, 번은 아래/위 규격 필수),
    /// 스택 전체가 하나의 PickupableItem으로 합쳐져 F 한 번에 햄버거 하나로 들 수 있다.
    /// 자기 구역 콜라이더는 트레이 조준을 가로채므로 시작 시 전부 끈다 —
    /// 이 오브젝트는 AI 진입점(TryPlaceIngredientFrom)과 레시피 관리자로만 남는다.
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

        /// <summary>완성된 버거 오브젝트 이름에 붙는 접두사. 주문 판정 등 외부 시스템의 매칭 기준.</summary>
        public const string BURGER_NAME_PREFIX = "Burger_";

        /// <summary>레시피 6종 어디에도 없는 순서로 완성됐을 때의 버거 이름.</summary>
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
            ("Cooked_Bacon", "베이컨"),
            ("Cooked_Shrimp", "새우"),
            ("Sliced_SI_Food_Ingredients_Cheese", "치즈"),
            ("Sliced_SI_Food_Ingredients_Tomato", "토마토"),
            ("SI_Food_Ingredients_Lettuce", "양상추"),
            ("Sliced_SI_Food_Ingredients_Onion", "양파"),
            ("SI_Food_Ingredients_Gerkin", "피클"),
        };

        // 버거 이름 → 번 사이에 들어가는 속재료 구성.
        // 완성 스택은 "번아래 + 속재료 + 번위" 규격에, 속재료의 종류·개수가 일치하면 해당 버거로 판정된다.
        // (쌓는 순서는 자유 — 종류만 맞으면 같은 버거로 인정)
        // (메뉴 7종 — 6일차 해금 새우버거 포함)
        private static readonly (string burgerName, string[] fillings)[] RECIPES =
        {
            ("햄버거", new[] { "패티", "양상추" }),
            ("어니언버거", new[] { "패티", "양파", "피클" }),
            ("클래식버거", new[] { "패티", "양상추", "양파", "피클" }),
            ("베이컨버거", new[] { "패티", "베이컨", "양상추", "토마토" }),
            ("치즈버거", new[] { "패티", "양상추", "양파", "피클", "치즈" }),
            ("올인원버거", new[] { "패티", "치즈", "토마토", "양상추", "양파", "피클" }),
            ("새우버거", new[] { "새우", "패티", "양상추", "양파", "피클" }),
        };

        // 원물(가공 전) 재료 접두사 → 어떤 가공이 부족한지 매핑 — Assemble 실패 사유의 정밀화에 사용.
        // AI가 "생패티를 조립하려다 실패"했을 때 재계획(굽기부터)에 필요한 단서를 준다.
        private static readonly (string namePrefix, string reason, string hint)[] RAW_INGREDIENT_TABLE =
        {
            ("SI_Food_Ingredients_Patty", ActionResult.REASON_INGREDIENT_NOT_COOKED, "생패티는 그릴(grill)에 먼저 구워야 함"),
            ("BaconRaw", ActionResult.REASON_INGREDIENT_NOT_COOKED, "생베이컨은 그릴(grill)에 먼저 구워야 함"),
            ("ShrimpRaw", ActionResult.REASON_INGREDIENT_NOT_COOKED, "생새우는 그릴(grill)에 먼저 구워야 함"),
            ("cheese", ActionResult.REASON_INGREDIENT_NOT_CUT, "치즈는 도마(cutting_board)에 먼저 썰어야 함"),
            ("SI_Food_Organic_Tomato", ActionResult.REASON_INGREDIENT_NOT_CUT, "토마토는 도마(cutting_board)에 먼저 썰어야 함"),
            ("onion", ActionResult.REASON_INGREDIENT_NOT_CUT, "양파는 도마(cutting_board)에 먼저 썰어야 함"),
        };

        /// <summary>트레이 하나에서 진행 중인 조립 상태 — 예약 슬롯과 재료 스택(아래→위).</summary>
        private class AssemblyState
        {
            public int SlotIndex;
            public readonly List<PickupableItem> Items = new List<PickupableItem>();
            public readonly List<string> Keys = new List<string>();
        }

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(TryPlaceIngredientFrom)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera;

        // 트레이별 진행 중 조립 — 완성되면 항목이 제거된다
        private readonly Dictionary<ServingTray, AssemblyState> _assemblies = new Dictionary<ServingTray, AssemblyState>();

        // SyncAssemblies에서 비워진 조립을 사전 순회 중 제거하기 위한 재사용 버퍼
        private readonly List<ServingTray> _emptiedAssemblies = new List<ServingTray>();

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱

            // 조립은 트레이 위에서 이뤄진다 — 구역 자체 콜라이더가 트레이/배치 구역 조준을
            // 가로채 "특정 트레이만 안 집히는" 문제를 만들었으므로 전부 끈다
            foreach (Collider zoneCollider in GetComponents<Collider>())
            {
                zoneCollider.enabled = false;
            }
        }

        private void Update()
        {
            // 빈손 F로 도로 집어간 층을 조립 상태에서 걷어낸다 (다시 깔기가 막히지 않도록)
            SyncAssemblies();

            // 빈손 F(완성된 버거/트레이/맨 위 층 줍기)는 Player_ItemPickup의 에임 줍기가 담당한다
            // 레시피 북이 펼쳐진 동안에는 F 상호작용을 받지 않는다
            if (_itemPickup == null || !_itemPickup.IsHoldingItem || !Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) ||
                Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 (스테이션 공통 가드)
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return;
            }

            ServingTray tray = FindAimedTray(out Vector3 aimPoint);
            if (tray == null)
            {
                return;
            }

            // 거리 판정은 조준 지점 기준 — 트레이가 카운터 어디에 놓여 있든 동작한다
            Vector3 toPlayer = _itemPickup.transform.position - aimPoint;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _interactRange * _interactRange)
            {
                return;
            }

            // 로직 본문은 AI와 같은 공용 함수를 호출한다 — F는 조준으로 대상 트레이를 정한 뒤 위임만 한다
            TryPlaceIngredientFrom(_playerActor, tray);
        }

        /// <summary>화면 중앙 레이가 맞힌 서빙 트레이(또는 그 위 물체)를 반환한다. 없으면 null.</summary>
        private ServingTray FindAimedTray(out Vector3 aimPoint)
        {
            aimPoint = Vector3.zero;
            if (_camera == null)
            {
                return null;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            aimPoint = hit.point;
            return hit.collider.GetComponentInParent<ServingTray>();
        }

        /// <summary>
        /// AI 공용 진입점 — 진행 중인 조립 트레이가 있으면 거기에, 없으면 카운터에 놓인
        /// 사용 가능한 트레이 중 가장 가까운 곳에 쌓는다.
        /// 실패 사유: not_found(조립할 트레이 없음) 외 트레이 지정 버전과 동일.
        /// </summary>
        public ActionResult TryPlaceIngredientFrom(Actor actor)
        {
            ServingTray tray = FindDefaultTray();
            if (tray == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND,
                    "조립할 트레이가 카운터에 없음 — 트레이를 먼저 놓아야 함");
            }
            return TryPlaceIngredientFrom(actor, tray);
        }

        /// <summary>
        /// 행위자가 손에 든 버거 재료를 지정 트레이의 조립 스택 맨 위에 쌓는다 — F키/AI 공용 본문.
        /// 첫 재료를 올릴 때 트레이의 빈 슬롯 하나를 조립 자리로 예약하고,
        /// 번(위)을 올렸다면 그 즉시 조립을 완성해 그 슬롯에 적재한다.
        /// 실패 사유: hand_empty / ingredient_not_cooked·ingredient_not_cut(가공 안 된 원물)
        /// / not_ingredient(버거 재료 아님) / wrong_item(번 규칙 위반) / tray_full(빈 슬롯 없음).
        /// </summary>
        public ActionResult TryPlaceIngredientFrom(Actor actor, ServingTray tray)
        {
            if (tray == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "조립 대상 트레이가 없음");
            }

            SyncAssemblies(); // AI 경로도 최신 상태에서 판정하도록 집어간 층을 먼저 걷어낸다

            if (!actor.IsHoldingItem)
            {
                return ActionResult.Fail(ActionResult.REASON_HAND_EMPTY);
            }

            PickupableItem held = actor.HeldItem;
            string key = FindIngredientKey(held.name);
            if (key == null)
            {
                // 가공 전 원물이면 "무슨 가공이 부족한지"를 정확히 알려준다 (AI 재계획 단서)
                foreach ((string namePrefix, string reason, string hint) in RAW_INGREDIENT_TABLE)
                {
                    if (held.name.StartsWith(namePrefix))
                    {
                        return ActionResult.Fail(reason, hint);
                    }
                }

                return ActionResult.Fail(ActionResult.REASON_NOT_INGREDIENT,
                    held.name + "은(는) 버거 재료가 아님 — 허용: 번위/번아래/구운패티/구운베이컨/구운새우/썰린치즈/썰린토마토/양상추/썰린양파/피클");
            }

            _assemblies.TryGetValue(tray, out AssemblyState state);

            // 조립은 반드시 번(아래)로 시작한다 — 속재료가 트레이 바닥에 바로 깔리는 것을 막는다
            if (state == null && key != BOTTOM_BUN_KEY)
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    "재료는 번(아래) 위에만 올릴 수 있음 — 번(아래)부터 깔아야 함");
            }

            // 같은 류의 번 겹침 방지: 번(아래)는 조립 시작 한 번만
            if (key == BOTTOM_BUN_KEY && state != null)
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    "번(아래)는 이미 올라가 있음 — 같은 번을 겹쳐 쌓을 수 없음");
            }

            // 번(위)은 마무리 전용 — 번(아래) + 속재료가 1개 이상 쌓인 뒤에만 올릴 수 있다
            // (올리는 즉시 완성으로 합쳐지므로 번(위)끼리의 겹침도 원천 차단된다)
            if (key == TOP_BUN_KEY && (state == null || state.Keys.Count < 2 || state.Keys[0] != BOTTOM_BUN_KEY))
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    "번(위)은 번(아래)와 속재료를 쌓은 뒤 마지막에만 올릴 수 있음");
            }

            // 첫 재료면 트레이의 빈 슬롯 하나를 조립 자리로 예약한다
            if (state == null)
            {
                if (!tray.TryReserveAssemblySlot(out int slotIndex))
                {
                    return ActionResult.Fail(ActionResult.REASON_TRAY_FULL, "트레이에 조립할 빈 슬롯이 없음");
                }
                state = new AssemblyState { SlotIndex = slotIndex };
                _assemblies.Add(tray, state);
            }

            // 묶음(썰린 양파 여러 장 등)은 맨 위 한 장만 분리해 올린다 — 나머지는 손에 그대로 남는다
            PickupableItem item;
            GameObject detachedUnit = held.UnitCount > 1 ? held.DetachTopUnit() : null;
            if (detachedUnit != null)
            {
                detachedUnit.name = held.name; // 이름 규약 유지 (층 판별/재료통 규약과 동일 근거)
                item = detachedUnit.AddComponent<PickupableItem>();
            }
            else
            {
                item = actor.TakeHeldItem();
            }

            Transform anchor = tray.GetSlotAnchor(state.SlotIndex);
            item.transform.SetParent(anchor, true); // 트레이를 옮겨도 조립 중 재료가 함께 따라간다
            item.transform.rotation = anchor.rotation;
            AlignToStackTop(item, state, anchor.position);
            item.AimPickupRequiresEmptyHand = true; // 재료를 든 채 층을 조준-F 하면 줍기가 아니라 "이어 쌓기"

            state.Items.Add(item);
            state.Keys.Add(key);

            // 맨 위 층만 콜라이더를 켠다 — 빈손 F로 맨 위 층을 도로 집을 수 있고,
            // 아래 층/중간 층은 조준되지 않아 스택 무결성이 유지된다
            UpdateLayerColliders(state);

            if (key == TOP_BUN_KEY)
            {
                string burgerName = FinishAssembly(tray, state);
                return ActionResult.Ok("조립 완성: " + burgerName, tray.transform);
            }

            return ActionResult.Ok("쌓음(" + state.Keys.Count + "층): " + string.Join("→", state.Keys), tray.transform);
        }

        /// <summary>
        /// AI가 쓸 기본 조립 트레이를 고른다 — 진행 중 조립이 있으면 그 트레이,
        /// 없으면 카운터에 놓여 있고(콜라이더 활성) 누가 들고 있지 않은, 슬롯 여유가 있는 최근접 트레이.
        /// </summary>
        private ServingTray FindDefaultTray()
        {
            foreach (KeyValuePair<ServingTray, AssemblyState> entry in _assemblies)
            {
                if (entry.Key != null)
                {
                    return entry.Key;
                }
            }

            ServingTray best = null;
            float bestSqrDistance = float.MaxValue;
            foreach (ServingTray tray in FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                if (tray.GetComponentInParent<Actor>() != null)
                {
                    continue; // 누군가 손에 든 트레이
                }
                if (!HasEnabledCollider(tray))
                {
                    continue; // 트레이 모음(스택)에 보관 중 — 콜라이더가 꺼져 있다
                }
                if (!tray.CanReserveAssemblySlot)
                {
                    continue; // 빈 슬롯 없음
                }

                float sqrDistance = (tray.transform.position - transform.position).sqrMagnitude;
                if (sqrDistance < bestSqrDistance)
                {
                    bestSqrDistance = sqrDistance;
                    best = tray;
                }
            }
            return best;
        }

        /// <summary>
        /// 집어가거나 파괴된 조립 층을 상태에서 걷어낸다 — 맨 위 층을 빈손 F로 도로 집는 흐름 지원.
        /// 층이 전부 사라진 조립은 상태를 지우고 트레이의 슬롯 예약도 해제해,
        /// 같은 재료를 다시 깔거나 다른 음식 적재가 막히지 않게 한다.
        /// </summary>
        private void SyncAssemblies()
        {
            _emptiedAssemblies.Clear();
            foreach (KeyValuePair<ServingTray, AssemblyState> entry in _assemblies)
            {
                ServingTray tray = entry.Key;
                AssemblyState state = entry.Value;
                if (tray == null)
                {
                    _emptiedAssemblies.Add(tray);
                    continue;
                }

                Transform anchor = tray.GetSlotAnchor(state.SlotIndex);
                bool changed = false;
                for (int i = state.Items.Count - 1; i >= 0; i--)
                {
                    // 앵커를 벗어났으면(손/인벤토리로 이동) 집어간 것이다 — 파괴된 층도 함께 정리
                    if (state.Items[i] == null || state.Items[i].transform.parent != anchor)
                    {
                        state.Items.RemoveAt(i);
                        state.Keys.RemoveAt(i);
                        changed = true;
                    }
                }

                if (state.Items.Count == 0)
                {
                    tray.CancelAssembly();
                    _emptiedAssemblies.Add(tray);
                }
                else if (changed)
                {
                    UpdateLayerColliders(state); // 새 맨 위 층이 다시 조준 대상이 되도록
                }
            }

            foreach (ServingTray emptied in _emptiedAssemblies)
            {
                _assemblies.Remove(emptied);
            }
        }

        /// <summary>맨 위 층만 콜라이더를 켜고 아래 층은 꺼서, 빈손 F 줍기가 항상 맨 위 층을 잡게 한다.</summary>
        private static void UpdateLayerColliders(AssemblyState state)
        {
            for (int i = 0; i < state.Items.Count; i++)
            {
                bool isTop = i == state.Items.Count - 1;
                foreach (Collider layerCollider in state.Items[i].GetComponentsInChildren<Collider>())
                {
                    layerCollider.enabled = isTop;
                }
            }
        }

        /// <summary>트레이에 켜진 콜라이더가 하나라도 있는지 — 스택 보관 중(전부 꺼짐)과의 구분.</summary>
        private static bool HasEnabledCollider(ServingTray tray)
        {
            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                if (trayCollider.enabled)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 프리팹 피벗이 메시 중심/모서리에 있어도 재료가 스택 꼭대기에 딱 붙도록,
        /// 렌더러 바운드 기준으로 수평 중심과 바닥 높이를 정렬한다. (IngredientBin의 재고 쌓기와 동일 방식)
        /// </summary>
        private void AlignToStackTop(PickupableItem item, AssemblyState state, Vector3 anchor)
        {
            // 새 재료의 바닥이 현재 스택 꼭대기(비었으면 슬롯 앵커 높이)에 오도록 기준 높이를 잡는다
            float baseY = anchor.y;
            if (state.Items.Count > 0 &&
                PickupableItem.TryGetCombinedBounds(state.Items[state.Items.Count - 1].transform, out Bounds topBounds))
            {
                baseY = topBounds.max.y;
            }

            item.transform.position = new Vector3(anchor.x, baseY, anchor.z);

            // 베이컨(스트립 2개)처럼 메시가 여러 개인 재료도 "전체 중심"이 앵커에 오도록 합산 바운드로 정렬한다
            if (PickupableItem.TryGetCombinedBounds(item.transform, out Bounds itemBounds))
            {
                Vector3 boundsOffset = itemBounds.center - item.transform.position;
                item.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                item.transform.position += Vector3.up * (baseY + 0.002f - itemBounds.min.y);
            }
        }

        /// <summary>
        /// 조립 완성: 쌓인 구성으로 버거 이름을 판정하고, 스택 전체를 하나의 묶음 오브젝트로 합쳐
        /// 트레이의 예약 슬롯에 적재한다. 각 층의 PickupableItem 컴포넌트는 제거해
        /// 버거가 "한 덩어리"로만 조준/줍기되게 한다. 판정된 버거 이름을 반환한다.
        /// </summary>
        private string FinishAssembly(ServingTray tray, AssemblyState state)
        {
            string burgerName = MatchRecipeName(state.Keys);
            int layerCount = state.Keys.Count;

            GameObject burger = new GameObject(BURGER_NAME_PREFIX + burgerName);
            Transform anchor = tray.GetSlotAnchor(state.SlotIndex);
            burger.transform.SetPositionAndRotation(anchor.position, anchor.rotation);

            foreach (PickupableItem layer in state.Items)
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

            _assemblies.Remove(tray);

            PickupableItem pickupable = burger.AddComponent<PickupableItem>();
            pickupable.OriginReturnEnabled = false; // 조립 자리로 '되돌려놓기'는 새 조립과 겹치므로 차단
            tray.CompleteAssembly(pickupable);      // 예약 슬롯에 적재 (IsStackable/빈손 줍기 규약 설정 포함)

            Debug.Log($"[BurgerAssembler] 버거 완성: {burger.name} ({layerCount}층) — {tray.name} 슬롯 적재");
            return burgerName;
        }

        /// <summary>
        /// 쌓인 재료 구성을 레시피 7종과 대조해 버거 이름을 반환한다.
        /// 맨 아래 번(아래), 맨 위 번(위) 규격을 지키지 못했거나 어떤 레시피와도 구성이 다르면 "이상한버거".
        /// </summary>
        private static string MatchRecipeName(List<string> stackedKeys)
        {
            // 스택 규격 검사: 최소 3층(번아래 + 속재료 1개 이상 + 번위)이어야 정식 버거 후보다
            if (stackedKeys.Count < 3 ||
                stackedKeys[0] != BOTTOM_BUN_KEY ||
                stackedKeys[stackedKeys.Count - 1] != TOP_BUN_KEY)
            {
                return UNKNOWN_BURGER_NAME;
            }

            foreach ((string burgerName, string[] fillings) in RECIPES)
            {
                if (MatchesFillings(stackedKeys, fillings))
                {
                    return burgerName;
                }
            }

            return UNKNOWN_BURGER_NAME;
        }

        /// <summary>
        /// 번 사이의 속재료 구성(종류·개수)이 지정한 레시피와 일치하는지 판정한다.
        /// 쌓은 순서는 보지 않는다 — 같은 재료 조합이면 어떤 순서로 쌓아도 같은 버거다.
        /// </summary>
        private static bool MatchesFillings(List<string> stackedKeys, string[] fillings)
        {
            // 번아래(1층) + 속재료 + 번위(꼭대기) 이므로 전체 층수는 속재료 수 + 2여야 한다
            if (stackedKeys.Count != fillings.Length + 2)
            {
                return false;
            }

            // 속재료(번 제외 중간 층)의 종류별 개수를 집계한다
            var stackedCounts = new Dictionary<string, int>();
            for (int i = 1; i < stackedKeys.Count - 1; i++)
            {
                string key = stackedKeys[i];
                stackedCounts[key] = stackedCounts.TryGetValue(key, out int count) ? count + 1 : 1;
            }

            // 레시피 재료를 하나씩 차감 — 없는 재료가 나오면 불일치 (전체 개수가 같으므로 잉여 검사는 불필요)
            foreach (string filling in fillings)
            {
                if (!stackedCounts.TryGetValue(filling, out int remain) || remain == 0)
                {
                    return false;
                }
                stackedCounts[filling] = remain - 1;
            }

            return true;
        }

        /// <summary>아이템 이름 접두사로 레시피 대조용 재료 키를 찾는다. 버거 재료가 아니면 null.</summary>
        private static string FindIngredientKey(string itemName)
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
    }
}
