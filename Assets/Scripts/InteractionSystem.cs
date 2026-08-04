using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 모든 상호작용의 공용 진입점 — 플레이어 F키와 AI 직원 명령이 같은 함수를 호출한다.
    /// 대상은 조준(레이캐스트)이 아니라 오브젝트 ID로 찾고(FindObjectById), 행위자와의
    /// 거리(IsNear, 반경 1.5m)로만 판정한다. AI 경로에는 조준·시선 조건이 일절 없다 —
    /// 시선은 성공 확정 후 AIExecutor가 연출로만 처리한다.
    /// 반환하는 ActionResult(실패 사유 포함)는 AI 재계획·학습 데이터 라벨의 원천이다.
    /// - 스테이션 ID: InteractableId 마커로 등록된 고정 설비 (grill, cutting_board, bin_* 등)
    /// - 아이템 ID: 이름 접두사 카테고리 (patty, cheese_sliced 등) — 반경 내 최근접 실물로 해석
    /// </summary>
    public class InteractionSystem : MonoBehaviour
    {
        /// <summary>씬 어디서나 접근하는 싱글턴 인스턴스. (OrderManager와 동일 규약)</summary>
        public static InteractionSystem Instance { get; private set; }

        [Header("판정 설정")]
        [Tooltip("상호작용 가능 반경(m) — 대상 콜라이더 표면 기준 수평 거리")]
        [SerializeField] private float _interactRadius = 1.5f;

        // ─── 고정 스테이션 ID (씬의 InteractableId 값과 일치해야 한다) ───
        public const string ID_CUTTING_BOARD = "cutting_board";
        public const string ID_GRILL = "grill";
        public const string ID_FRYER = "fryer";
        public const string ID_SODA_DISPENSER = "soda_dispenser";
        public const string ID_HEATER = "heater";
        public const string ID_ASSEMBLY_TABLE = "assembly_table";
        public const string ID_TRAY_STATION = "tray_station";

        // ─── 아이템/특수 대상 ID ───
        public const string ID_FLOOR = "floor";       // PutDown: 발밑에 내려놓기
        public const string ID_TRAY = "tray";         // 최근접 배치 트레이
        public const string ID_TRAY_SPOT = "tray_spot"; // 트레이 배치 자리

        /// <summary>
        /// 아이템 카테고리 ID → 씬 오브젝트 이름 접두사 매핑 (이름 규약의 단일 통역 지점).
        /// 접미사 없는 ID = 원물/기본 상태, _sliced/_cooked/_fried/_packed = 가공 상태.
        /// </summary>
        private static readonly (string id, string namePrefix)[] ITEM_TABLE =
        {
            ("patty", "SI_Food_Ingredients_Patty"),
            ("patty_cooked", "Cooked_meat-patty"),
            ("bacon", "BaconRaw"),
            ("bacon_cooked", "Cooked_Bacon"),
            ("shrimp", "ShrimpRaw"),
            ("shrimp_cooked", "Cooked_Shrimp"),
            ("chicken", "ChickenRaw"),
            ("chicken_fried", "Fried_Chicken"),
            ("cheese", "cheese"),
            ("cheese_sliced", "Sliced_SI_Food_Ingredients_Cheese"),
            ("tomato", "SI_Food_Organic_Tomato"),
            ("tomato_sliced", "Sliced_SI_Food_Ingredients_Tomato"),
            ("onion", "onion"),
            ("onion_sliced", "Sliced_SI_Food_Ingredients_Onion"),
            ("lettuce", "SI_Food_Ingredients_Lettuce"),
            ("pickle", "SI_Food_Ingredients_Gerkin"),
            ("bun_top", "SI_Food_Ingredients_BunTop"),
            ("bun_bottom", "SI_Food_Ingredients_BunBottom"),
            ("potato", "Potato"),
            ("potato_cut", "Sliced_PotatoCut"),
            ("potato_fried", "Fried_PotatoFried"),
            ("fries", "Fried_PotatoFried"), // 튀긴 치킨(Fried_Chicken)과 겹치지 않도록 감자튀김으로 한정
            ("fries_packed", "Packed_Fries"),
            ("cup_empty", "CupEmpty"),
            ("cola", "Filled_Cola"),
            ("burger", BurgerAssembler.BURGER_NAME_PREFIX),
            ("tray", "ServingTray"),
        };

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        // ─────────────────────────── 공용 액션 API ───────────────────────────

        /// <summary>
        /// 대상을 집는다. objectId가 재료통(bin_*)이면 하나 꺼내 들고, 트레이 모음(tray_station)이면
        /// 맨 위 트레이를 빼고, 아이템 카테고리(patty 등)면 반경 내 최근접 실물을 든다.
        /// </summary>
        public ActionResult PickUp(string objectId, Actor actor)
        {
            // ① 등록된 고정 설비에서 꺼내기
            InteractableId registered = InteractableId.Find(objectId);
            if (registered != null)
            {
                if (!IsNear(actor, registered.gameObject, out float distance))
                {
                    return ActionResult.Fail(ActionResult.REASON_TOO_FAR, DistanceDetail(distance), registered.transform);
                }

                IngredientBin bin = registered.GetComponent<IngredientBin>();
                if (bin != null)
                {
                    return WithTarget(bin.TakeFrom(actor), registered.transform);
                }

                TrayStation station = registered.GetComponent<TrayStation>();
                if (station != null)
                {
                    return WithTarget(station.TakeTrayFrom(actor), registered.transform);
                }

                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM, "집을 수 없는 대상: " + objectId);
            }

            // ② 아이템 카테고리 — 반경 내 최근접 실물
            if (!TryGetNamePrefix(objectId, out string prefix))
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "미등록 ID: " + objectId);
            }

            PickupableItem item = FindNearestItemWithPrefix(prefix, actor.transform.position, _interactRadius);
            if (item == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "반경 내에 " + objectId + " 없음");
            }

            if (!actor.TryReceiveItem(item))
            {
                return ActionResult.Fail(ActionResult.REASON_HANDS_FULL,
                    actor.HeldItem != null ? "이미 든 것: " + actor.HeldItem.name : null);
            }

            return ActionResult.Ok("집음: " + item.name, item.transform);
        }

        /// <summary>
        /// 손에 든 것을 내려놓는다/투입한다. objectId에 따라 분기:
        /// null·"floor"=발밑, bin_*=통에 넣기, 가공대 ID=가공 투입, assembly_table=조립,
        /// "tray"=최근접 트레이 적재, "tray_spot"=트레이 배치, "tray_station"=트레이 반납.
        /// </summary>
        public ActionResult PutDown(string objectId, Actor actor)
        {
            if (!actor.IsHoldingItem)
            {
                return ActionResult.Fail(ActionResult.REASON_HAND_EMPTY);
            }

            if (string.IsNullOrEmpty(objectId) || objectId == ID_FLOOR)
            {
                return DropAtFeet(actor);
            }

            if (objectId == ID_TRAY)
            {
                return LoadTray(null, actor);
            }

            if (objectId == ID_TRAY_SPOT)
            {
                return PlaceTray(actor);
            }

            InteractableId registered = InteractableId.Find(objectId);
            if (registered == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "미등록 ID: " + objectId);
            }

            if (!IsNear(actor, registered.gameObject, out float distance))
            {
                return ActionResult.Fail(ActionResult.REASON_TOO_FAR, DistanceDetail(distance), registered.transform);
            }

            IngredientBin bin = registered.GetComponent<IngredientBin>();
            if (bin != null)
            {
                return WithTarget(bin.InsertFrom(actor), registered.transform);
            }

            IngredientProcessor processor = registered.GetComponent<IngredientProcessor>();
            if (processor != null)
            {
                return WithTarget(processor.TryPlaceFrom(actor), registered.transform);
            }

            BurgerAssembler assembler = registered.GetComponent<BurgerAssembler>();
            if (assembler != null)
            {
                return WithTarget(assembler.TryPlaceIngredientFrom(actor), registered.transform);
            }

            TrayStation trayStation = registered.GetComponent<TrayStation>();
            if (trayStation != null)
            {
                return WithTarget(trayStation.ReturnTrayFrom(actor), registered.transform);
            }

            return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM, "내려놓을 수 없는 대상: " + objectId);
        }

        /// <summary>도마에 썰 재료를 올린다. itemId는 손에 든 것과 일치해야 한다 (null이면 검사 생략).</summary>
        public ActionResult Cut(string itemId, Actor actor) => PlaceOnProcessor(ID_CUTTING_BOARD, itemId, actor);

        /// <summary>그릴에 구울 재료(생패티/생베이컨)를 올린다.</summary>
        public ActionResult Grill(string itemId, Actor actor) => PlaceOnProcessor(ID_GRILL, itemId, actor);

        /// <summary>튀김기에 썰린 감자를 넣는다.</summary>
        public ActionResult Fry(string itemId, Actor actor) => PlaceOnProcessor(ID_FRYER, itemId, actor);

        /// <summary>음료 디스펜서에 빈 컵을 올려 콜라를 채운다.</summary>
        public ActionResult FillDrink(string itemId, Actor actor) => PlaceOnProcessor(ID_SODA_DISPENSER, itemId, actor);

        /// <summary>
        /// 히터 포장: 튀긴 감자를 들고 있으면 히터에 투입하고, 빈손이면 가장 오래된 것부터
        /// 즉시 포장한다(재입력 모드의 F 규약과 동일한 이중 의미).
        /// </summary>
        public ActionResult Pack(string itemId, Actor actor)
        {
            InteractableId registered = InteractableId.Find(ID_HEATER);
            if (registered == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "스테이션 미등록: " + ID_HEATER);
            }

            if (!IsNear(actor, registered.gameObject, out float distance))
            {
                return ActionResult.Fail(ActionResult.REASON_TOO_FAR, DistanceDetail(distance), registered.transform);
            }

            IngredientProcessor processor = registered.GetComponent<IngredientProcessor>();
            if (actor.IsHoldingItem)
            {
                ActionResult match = CheckHeldMatches(itemId, actor);
                if (!match.Success)
                {
                    return match;
                }
                return WithTarget(processor.TryPlaceFrom(actor), registered.transform);
            }

            return WithTarget(processor.TryProcessOldest(), registered.transform);
        }

        /// <summary>
        /// 조립대에 손에 든 버거 재료를 쌓는다. 실패 시 무엇이 부족한지(가공 안 된 재료 등)를 반환한다.
        /// 번(위)을 올리면 그 즉시 조립이 완성된다.
        /// </summary>
        public ActionResult Assemble(string itemId, Actor actor)
        {
            InteractableId registered = InteractableId.Find(ID_ASSEMBLY_TABLE);
            if (registered == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "스테이션 미등록: " + ID_ASSEMBLY_TABLE);
            }

            if (!IsNear(actor, registered.gameObject, out float distance))
            {
                return ActionResult.Fail(ActionResult.REASON_TOO_FAR, DistanceDetail(distance), registered.transform);
            }

            ActionResult match = CheckHeldMatches(itemId, actor);
            if (!match.Success)
            {
                return match;
            }

            BurgerAssembler assembler = registered.GetComponent<BurgerAssembler>();
            return WithTarget(assembler.TryPlaceIngredientFrom(actor), registered.transform);
        }

        /// <summary>손에 든 완성 음식을 반경 내 최근접 배치 트레이에 올린다.</summary>
        public ActionResult LoadTray(string itemId, Actor actor)
        {
            ActionResult match = CheckHeldMatches(itemId, actor);
            if (!match.Success)
            {
                return match;
            }

            ServingTray tray = FindNearestLoadableTray(actor);
            if (tray == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "반경 내에 배치된 트레이 없음");
            }

            return WithTarget(tray.TryLoadFrom(actor), tray.transform);
        }

        /// <summary>트레이를 든 채, 반경 내 주문이 일치하는 대기 손님에게 음식을 전달한다.</summary>
        public ActionResult Serve(Actor actor)
        {
            ServingTray heldTray = actor.HeldItem != null ? actor.HeldItem.GetComponent<ServingTray>() : null;
            if (heldTray == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_A_TRAY, "트레이를 들고 있어야 서빙 가능");
            }

            // AI 서빙 규칙: 서빙 깔개(ServingMat)에서 집어온 트레이만 서빙할 수 있다
            if (!heldTray.TakenFromServingMat)
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    "서빙 깔개에서 집어온 트레이만 서빙 가능 — 트레이를 깔개에 올렸다가 가져올 것");
            }

            return heldTray.TryServeFrom(actor);
        }

        /// <summary>트레이 모음에서 맨 위 트레이를 빼서 든다.</summary>
        public ActionResult TakeTray(Actor actor)
        {
            return PickUp(ID_TRAY_STATION, actor);
        }

        /// <summary>손에 든 트레이를 배치 자리(왼쪽부터, 최대 3)에 놓는다.</summary>
        public ActionResult PlaceTray(Actor actor)
        {
            InteractableId registered = InteractableId.Find(ID_TRAY_STATION);
            if (registered == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "스테이션 미등록: " + ID_TRAY_STATION);
            }

            if (!IsNear(actor, registered.gameObject, out float distance))
            {
                return ActionResult.Fail(ActionResult.REASON_TOO_FAR, DistanceDetail(distance), registered.transform);
            }

            return WithTarget(registered.GetComponent<TrayStation>().PlaceTrayFrom(actor), registered.transform);
        }

        /// <summary>손에 든 트레이를 트레이 모음 맨 위에 반납한다.</summary>
        public ActionResult ReturnTray(Actor actor)
        {
            return PutDown(ID_TRAY_STATION, actor);
        }

        // ─────────────────────────── 조회 헬퍼 (AIExecutor의 move_to 등) ───────────────────────────

        /// <summary>
        /// objectId를 대상 Transform으로 해석한다 — 등록 설비는 그 자체, 아이템 카테고리는
        /// 씬 전체에서 최근접 실물(반경 제한 없음, 이동 목적지이므로). 해석 실패 시 false.
        /// </summary>
        public bool TryResolveTarget(string objectId, Vector3 from, out Transform target)
        {
            InteractableId registered = InteractableId.Find(objectId);
            if (registered != null)
            {
                target = registered.transform;
                return true;
            }

            if (TryGetNamePrefix(objectId, out string prefix))
            {
                PickupableItem item = FindNearestItemWithPrefix(prefix, from, float.PositiveInfinity);
                if (item != null)
                {
                    target = item.transform;
                    return true;
                }
            }

            target = null;
            return false;
        }

        // ─────────────────────────── 내부 로직 ───────────────────────────

        /// <summary>verb 계열 공통 처리: 스테이션 조회 → 거리 → 손/아이템 일치 → 가공대 투입.</summary>
        private ActionResult PlaceOnProcessor(string stationId, string itemId, Actor actor)
        {
            InteractableId registered = InteractableId.Find(stationId);
            if (registered == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "스테이션 미등록: " + stationId);
            }

            if (!IsNear(actor, registered.gameObject, out float distance))
            {
                return ActionResult.Fail(ActionResult.REASON_TOO_FAR, DistanceDetail(distance), registered.transform);
            }

            ActionResult match = CheckHeldMatches(itemId, actor);
            if (!match.Success)
            {
                return match;
            }

            IngredientProcessor processor = registered.GetComponent<IngredientProcessor>();
            if (processor == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, stationId + "에 가공대 없음");
            }

            return WithTarget(processor.TryPlaceFrom(actor), registered.transform);
        }

        /// <summary>손에 든 아이템이 요청한 카테고리와 일치하는지 검사한다. itemId가 null이면 통과.</summary>
        private ActionResult CheckHeldMatches(string itemId, Actor actor)
        {
            if (!actor.IsHoldingItem)
            {
                return ActionResult.Fail(ActionResult.REASON_HAND_EMPTY);
            }

            if (string.IsNullOrEmpty(itemId))
            {
                return ActionResult.Ok();
            }

            if (!TryGetNamePrefix(itemId, out string prefix))
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "미등록 아이템 ID: " + itemId);
            }

            if (!actor.HeldItem.name.StartsWith(prefix))
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    "요청=" + itemId + ", 실제 든 것=" + actor.HeldItem.name);
            }

            return ActionResult.Ok();
        }

        /// <summary>손에 든 아이템을 행위자 전방 0.6m 발밑에 내려놓는다 (조준 없이 결정적으로).</summary>
        private ActionResult DropAtFeet(Actor actor)
        {
            PickupableItem item = actor.TakeHeldItem();
            Vector3 dropPosition = actor.transform.position + actor.transform.forward * 0.6f;
            float surfaceY = actor.transform.position.y;

            item.transform.rotation = Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f);
            item.transform.position = dropPosition;

            // 렌더러 바운즈 기준으로 밑면이 바닥에 밀착되도록 보정 (Player_ItemPickup.DropHeldItem과 동일 규칙)
            Renderer itemRenderer = item.GetComponentInChildren<Renderer>();
            if (itemRenderer != null)
            {
                float bottomOffset = itemRenderer.bounds.min.y - item.transform.position.y;
                item.transform.position = new Vector3(
                    dropPosition.x, surfaceY - bottomOffset + 0.001f, dropPosition.z);
            }

            // 줍기 시 꺼두었던 콜라이더를 다시 활성화하여 상태 대칭 유지
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }

            return ActionResult.Ok("바닥에 내려놓음: " + item.name);
        }

        /// <summary>아이템 카테고리 ID를 이름 접두사로 변환한다.</summary>
        private static bool TryGetNamePrefix(string itemId, out string prefix)
        {
            foreach ((string id, string namePrefix) in ITEM_TABLE)
            {
                if (id == itemId)
                {
                    prefix = namePrefix;
                    return true;
                }
            }

            prefix = null;
            return false;
        }

        /// <summary>
        /// 지정 반경 내에서 이름 접두사가 일치하는 최근접 PickupableItem을 찾는다.
        /// 손에 들린 것(Actor의 자식), 비활성(수납), 콜라이더 전부 꺼짐(가공 중/스택 관리 중)은 제외 —
        /// "지금 자유롭게 집을 수 있는 실물"만 대상으로 한다.
        /// </summary>
        private static PickupableItem FindNearestItemWithPrefix(string prefix, Vector3 from, float radius)
        {
            PickupableItem nearest = null;
            float nearestSqrDistance = float.IsPositiveInfinity(radius) ? float.MaxValue : radius * radius;

            foreach (PickupableItem item in Object.FindObjectsByType<PickupableItem>(FindObjectsSortMode.None))
            {
                if (!item.name.StartsWith(prefix) || !item.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (item.GetComponentInParent<Actor>() != null || !HasEnabledCollider(item))
                {
                    continue;
                }

                // 피벗이 아닌 콜라이더 바운드 최근접점 기준 — 조리대 위 아이템도 몸이 닿는 거리면 성립한다 (IsNear와 동일 규약)
                float sqrDistance = HorizontalSqrDistanceToBounds(from, item.gameObject);
                if (sqrDistance <= nearestSqrDistance)
                {
                    nearestSqrDistance = sqrDistance;
                    nearest = item;
                }
            }

            return nearest;
        }

        /// <summary>반경 내에서 적재 가능한(배치 상태의) 최근접 서빙 트레이를 찾는다.</summary>
        private ServingTray FindNearestLoadableTray(Actor actor)
        {
            ServingTray nearest = null;
            float nearestSqrDistance = _interactRadius * _interactRadius;

            foreach (ServingTray tray in Object.FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                // 누군가 들고 있거나(손 안), 스택에 수납 중(콜라이더 꺼짐)인 트레이는 적재 대상이 아니다
                if (tray.GetComponentInParent<Actor>() != null ||
                    !HasEnabledCollider(tray.GetComponent<PickupableItem>()))
                {
                    continue;
                }

                Vector3 delta = tray.transform.position - actor.transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude <= nearestSqrDistance)
                {
                    nearestSqrDistance = delta.sqrMagnitude;
                    nearest = tray;
                }
            }

            return nearest;
        }

        /// <summary>켜져 있는 콜라이더가 하나라도 있는지 검사한다.</summary>
        private static bool HasEnabledCollider(Component root)
        {
            if (root == null)
            {
                return false;
            }

            foreach (Collider itemCollider in root.GetComponentsInChildren<Collider>())
            {
                if (itemCollider.enabled)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 행위자가 대상의 상호작용 반경 안에 있는지 판정한다. 대상 콜라이더 바운드의
        /// 최근접점 기준 수평 거리 — 칸이 깊거나 설비가 길어도 가까운 면 기준으로 성립한다.
        /// (플레이어 조준 경로의 hit.point 거리 판정과 등가인 결정적 규칙)
        /// </summary>
        private bool IsNear(Actor actor, GameObject target, out float distance)
        {
            float sqrDistance = HorizontalSqrDistanceToBounds(actor.transform.position, target);
            distance = Mathf.Sqrt(sqrDistance);
            return sqrDistance <= _interactRadius * _interactRadius;
        }

        /// <summary>
        /// 지점에서 대상까지의 수평 제곱 거리 — 켜진 콜라이더 바운드 최근접점 기준, 없으면 피벗 폴백.
        /// AIExecutor의 도착 판정도 같은 규칙을 쓴다 (거리 규약의 단일화).
        /// </summary>
        public static float HorizontalSqrDistanceToBounds(Vector3 from, GameObject target)
        {
            float bestSqr = float.MaxValue;

            foreach (Collider targetCollider in target.GetComponentsInChildren<Collider>())
            {
                if (!targetCollider.enabled)
                {
                    continue;
                }

                Vector3 point = targetCollider.ClosestPointOnBounds(from);
                Vector3 delta = point - from;
                delta.y = 0f;
                if (delta.sqrMagnitude < bestSqr)
                {
                    bestSqr = delta.sqrMagnitude;
                }
            }

            if (bestSqr == float.MaxValue)
            {
                // 콜라이더가 없는 대상은 피벗 기준으로 폴백
                Vector3 delta = target.transform.position - from;
                delta.y = 0f;
                bestSqr = delta.sqrMagnitude;
            }

            return bestSqr;
        }

        /// <summary>스테이션이 만든 결과에 시선 연출용 대상을 채워 넣는다 (미지정 시에만).</summary>
        private static ActionResult WithTarget(ActionResult result, Transform target)
        {
            if (result.Target == null)
            {
                result.Target = target;
            }
            return result;
        }

        private static string DistanceDetail(float distance)
        {
            return "거리 " + distance.ToString("F2") + "m > 1.5m";
        }
    }
}
