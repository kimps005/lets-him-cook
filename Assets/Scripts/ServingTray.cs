using System.Collections.Generic;
using Data;
using Gameplay;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 서빙 트레이 (버거 조립대 옆 카운터).
    /// - 적재: 완성된 음식(조립 버거 / 포장 감자튀김 / 콜라)을 손에 들고 트레이를 조준해 F를 누르면
    ///   트레이 위 빈 슬롯에 놓인다. 빈손 F로 조준하면 음식을 트레이에서 다시 집을 수 있다.
    /// - 서빙: 트레이를 손에 들고(빈손 F로 트레이 줍기) 음식을 기다리는 손님 근처에서 F를 누르면,
    ///   주문의 모든 품목(세트면 버거+감자튀김+콜라)이 트레이 위에 있을 때 트레이째 손님 앞
    ///   테이블에 놓이고 주문이 완료되어 식사가 시작된다. 식사가 끝나면 음식만 사라지고
    ///   트레이는 테이블에 남아 빈손 F로 회수할 수 있다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작해
    /// 이중 처리를 방지한다. (BurgerAssembler / IngredientBin과 동일 규약)
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(PickupableItem))]
    public class ServingTray : MonoBehaviour
    {
        /// <summary>수거 FSM이 적재 트레이를 빈 트레이로 오인해 반납하지 않도록 쓰는 손 상태.</summary>
        public bool HasLoadedItems => _loadedItems != null && HasAnyLoadedItem();

        /// <summary>재료 조립이 없는 기계 조리 메뉴(감자튀김/콜라)의 주문 ↔ 완성품 이름 매핑 한 쌍.</summary>
        [System.Serializable]
        public struct MachineMenuMapping
        {
            [Tooltip("MenuItemData.menuId (예: fries, cola)")]
            public string menuId;

            [Tooltip("해당 메뉴 완성품 오브젝트의 이름 접두사 (예: Packed_Fries, Filled_Cola)")]
            public string itemNamePrefix;
        }

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        [Header("적재 설정")]
        [Tooltip("음식이 놓일 트레이 위 지점들 — 개수가 곧 동시 적재 용량이다")]
        [SerializeField] private Transform[] _slotAnchors;

        [Header("서빙 설정")]
        [Tooltip("트레이를 들고 F를 눌렀을 때 음식을 받을 손님을 찾는 반경")]
        [SerializeField] private float _serveRange = 2.5f;

        [Tooltip("카메라 정면과 손님 모델 또는 손님 앞 테이블 사이에 허용할 최대 에임 각도")]
        [Range(1f, 30f)]
        [SerializeField] private float _serveAimMaxAngle = 30f;

        [Tooltip("손님 모델 바운드 바깥까지 에임으로 인정할 추가 여유 반경")]
        [Min(0f)]
        [SerializeField] private float _customerAimPadding = 0.25f;

        [Tooltip("손님 앞 테이블 배치 지점을 중심으로 에임으로 인정할 가상 영역 반경")]
        [Min(0.1f)]
        [SerializeField] private float _tableAimRadius = 0.8f;

        [Tooltip("손님 앞 테이블 중심까지의 거리 — 음식이 놓일 지점 (팁 생성 규칙과 동일한 방식)")]
        [SerializeField] private float _tableDistance = 0.82f;

        [Tooltip("테이블 상판 감지(레이캐스트) 실패 시 손님 발밑 기준으로 사용할 폴백 높이")]
        [SerializeField] private float _fallbackTableHeight = 0.75f;

        [Header("메뉴 매핑")]
        [Tooltip("기계 조리 메뉴(재료 없음)의 완성품 이름 매핑 — 버거 메뉴는 'Burger_+메뉴 이름' 규칙으로 자동 매칭된다")]
        [SerializeField] private MachineMenuMapping[] _machineMenus;

        /// <summary>
        /// 서빙 깔개(ServingMat)에서 집어온 트레이인지 여부.
        /// AI 서빙(InteractionSystem.Serve)은 이 표시가 있는 트레이만 허용한다.
        /// 깔개가 집어가는 순간 true로, 트레이 스테이션(스택/자리)이나 깔개에 다시 놓이면 false로 만든다.
        /// </summary>
        public bool TakenFromServingMat { get; set; }

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(TryLoadFrom/TryServeFrom)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera;
        private PickupableItem _trayPickupable;

        // 트레이에 적재된 음식들 — 슬롯 앵커 인덱스와 1:1 대응 (빈 슬롯은 null)
        private PickupableItem[] _loadedItems;

        // 조립 예약 슬롯 — BurgerAssembler가 이 트레이 위에서 조립 중이면 해당 슬롯 인덱스, 아니면 -1.
        // 예약된 슬롯은 완성 음식 적재(FindFreeSlotIndex) 대상에서 제외된다.
        private int _assemblyReservedSlot = -1;

        // 슬롯 앵커의 기준 로컬 x(Awake 캐싱)와 현재 반전 상태 — 트레이가 돌아간 채 놓여도
        // "주방(홀을 보는 방향) 기준 오른쪽 = 버거"가 유지되도록 앵커 x를 월드 기준으로 맞춘다
        private float[] _anchorBaseX;
        private bool _anchorsFlipped;

        private void Awake()
        {
            _trayPickupable = GetComponent<PickupableItem>();

            // 음식을 든 채 트레이를 조준-F 하면 "트레이 줍기"가 아니라 "트레이에 적재"가 되도록,
            // 트레이는 빈손일 때만 에임 줍기 대상이 되게 표시한다 (Player_ItemPickup이 참조).
            _trayPickupable.AimPickupRequiresEmptyHand = true;

            _loadedItems = new PickupableItem[_slotAnchors != null ? _slotAnchors.Length : 0];

            _anchorBaseX = new float[_loadedItems.Length];
            for (int i = 0; i < _anchorBaseX.Length; i++)
            {
                _anchorBaseX[i] = _slotAnchors[i].localPosition.x;
            }
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱

            // 방어적 검증: 슬롯 앵커가 없으면 적재가 불가능하므로 경고 후 비활성화한다
            if (_slotAnchors == null || _slotAnchors.Length == 0)
            {
                Debug.LogWarning("[ServingTray] 슬롯 앵커가 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            ReleaseRemovedItems();

            // 레시피 북이 펼쳐진 동안에는 F 상호작용을 받지 않는다
            if (_itemPickup == null || !Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            // 플레이어가 이 트레이를 들고 있으면: 근처의 기다리는 손님에게 서빙을 시도한다
            // (로직 본문은 AI와 같은 공용 함수를 호출한다 — F는 조준으로 대상을 정한 뒤 위임만 한다)
            if (IsTrayHeldBy(_playerActor))
            {
                // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 서빙하지 않는다
                if (_itemPickup.CurrentPickupCandidate == null)
                {
                    TryServeFrom(_playerActor);
                }
                return;
            }

            // 트레이가 카운터 위에 있을 때: 손에 든 완성 음식을 조준-F로 적재한다.
            // 같은 프레임의 F가 "트레이 위 음식 줍기"로 소비된 직후라면 관여하지 않는다 —
            // 방금 집은 음식이 곧바로 트레이에 재적재되는 이중 처리를 막는다. (서빙 가드와 동일 규약)
            if (_itemPickup.CurrentPickupCandidate == null &&
                _playerActor.IsHoldingItem && IsActorInRange(_playerActor, transform.position) && IsAimedAt())
            {
                TryLoadFrom(_playerActor);
            }
        }

        /// <summary>
        /// 플레이어가 빈손 F로 트레이 위 음식을 다시 집어간 경우(부모가 슬롯에서 벗어남)
        /// 해당 슬롯을 비워 다음 적재를 허용한다. (BurgerAssembler의 완성 버거 감시와 동일 방식)
        /// </summary>
        private void ReleaseRemovedItems()
        {
            for (int i = 0; i < _loadedItems.Length; i++)
            {
                if (_loadedItems[i] != null && _loadedItems[i].transform.parent != _slotAnchors[i])
                {
                    _loadedItems[i] = null;
                }
            }
        }

        /// <summary>행위자가 이 트레이를 지금 손에 들고 있는지 판정한다.</summary>
        private bool IsTrayHeldBy(Actor actor)
        {
            return actor.IsHoldingItem && actor.HeldItem == _trayPickupable;
        }

        /// <summary>화면 중앙 레이가 트레이(또는 트레이 위 음식)에 닿는지 판정한다.</summary>
        private bool IsAimedAt()
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.IsChildOf(transform);
        }

        /// <summary>
        /// 행위자가 손에 든 완성 음식을 빈 슬롯에 적재한다 — F키/AI 공용 진입점.
        /// 실패 사유: hand_empty / not_food(완성 음식 아님) / tray_full.
        /// </summary>
        public ActionResult TryLoadFrom(Actor actor)
        {
            if (!actor.IsHoldingItem)
            {
                return ActionResult.Fail(ActionResult.REASON_HAND_EMPTY);
            }

            PickupableItem held = actor.HeldItem;
            if (!IsServableName(held.name))
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOOD,
                    held.name + "은(는) 완성 음식이 아님 — 버거/포장 감자튀김/콜라만 적재 가능");
            }

            int slotIndex = FindSlotIndexFor(held.name);
            if (slotIndex < 0)
            {
                return ActionResult.Fail(ActionResult.REASON_TRAY_FULL, "슬롯 " + _loadedItems.Length + "칸 모두 사용 중");
            }

            PickupableItem item = actor.TakeHeldItem();
            item.transform.SetParent(_slotAnchors[slotIndex], true);
            item.transform.rotation = Quaternion.identity;
            AlignToAnchor(item, _slotAnchors[slotIndex].position);

            // 트레이 위 음식은 같은 종류 쌓기 대상에서 제외하고, 빈손 F로만 다시 집을 수 있게 한다
            // (음식을 든 채 트레이를 조준하는 "적재 F"와 겹치지 않도록)
            item.IsStackable = false;
            item.AimPickupRequiresEmptyHand = true;

            // 줍기 시점에 꺼졌던 콜라이더를 되살려 빈손 줍기(트레이에서 꺼내기) 조준 대상이 되게 한다
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }

            _loadedItems[slotIndex] = item;
            Debug.Log($"[ServingTray] 적재: {item.name} (슬롯 {slotIndex + 1}/{_loadedItems.Length})");
            return ActionResult.Ok(item.name + " 적재 (슬롯 " + (slotIndex + 1) + "/" + _loadedItems.Length + ")", transform);
        }

        /// <summary>
        /// 행위자(이 트레이를 든 사람)의 화면 중앙 에임이 가리키는 손님이 서빙 반경 안에 있고,
        /// 주문의 모든 품목이 트레이 위에 있으며 트레이 번호표(TrayOrderTag)와 주문 번호가
        /// 일치하면 그 손님에게 트레이째 전달한다 — F키/AI 공용 진입점
        /// (번호 일치는 팀 결정, ai_prd.md §13-2).
        /// 번호표가 없는 트레이(태그 시스템 밖 — ServeMode 등)는 번호 검사를 생략하고,
        /// 번호 미배정(NUMBER_NONE)은 어떤 주문 번호와도 불일치로 본다 (번호 지정이 서빙의 전제).
        /// 트레이는 손에서 떠나 손님 앞 테이블 위에 놓이고, 식사가 끝나면 음식만 사라지고
        /// 트레이만 남는다 (Customer.FinishMeal이 콜라이더를 되살린다).
        /// 실패 사유: no_customer(반경 내 품목·번호 일치 대기 손님 없음) / wrong_item(오답 서빙).
        /// (호출 시에만 탐색하므로 매 프레임 비용 없음)
        /// </summary>
        public ActionResult TryServeFrom(Actor actor)
        {
            // 번호 대조 기준 — TrayStation이 런타임 부착하므로 본편 트레이는 항상 갖고 있다
            TrayOrderTag orderTag = GetComponent<TrayOrderTag>();

            Customer aimedCustomer = FindAimedWaitingCustomer(actor);
            if (aimedCustomer == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NO_CUSTOMER,
                    "에임이 가리키는 서빙 반경 " + _serveRange + "m 내 대기 손님 없음");
            }

            // 에임한 손님 한 명만 주문 번호와 트레이 구성을 검사한다.
            // 같은 테이블의 다른 손님이 더 가까워도 자동으로 대상을 바꾸지 않는다.
            if ((orderTag != null && orderTag.Number != aimedCustomer.CurrentOrder.Number)
                || !TryMatchOrderSlots(aimedCustomer.CurrentOrder, out int[] targetSlots))
            {
                // 음식을 실은 채 에임한 손님에게 서빙을 시도했지만 주문과 다르면: 그 손님이 화를 낸다
                // (인내심 차감 + 화남 리액션 — 트레이와 음식은 손에 그대로 유지된다)
                if (HasAnyLoadedItem())
                {
                    // 실패 원인 구분(구성/번호)을 로그에 남긴다 — 번호 미배정도 불일치로 표기된다
                    string numberInfo = orderTag == null
                        ? ""
                        : " [트레이 번호=" + (orderTag.Number == TrayOrderTag.NUMBER_NONE ? "미배정" : orderTag.Number.ToString())
                          + ", 손님 번호=" + aimedCustomer.CurrentOrder.Number + "]";
                    aimedCustomer.OnWrongOrderServed();
                    return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                        aimedCustomer.name + "의 주문(" + aimedCustomer.CurrentOrder.GetSummary() + ")과 트레이 구성 또는 번호가 다름"
                        + numberInfo + " — 손님이 화남");
                }

                return ActionResult.Fail(ActionResult.REASON_NO_CUSTOMER,
                    "에임한 손님의 주문 전 품목(세트면 3개)과 번호가 트레이와 일치하지 않음");
            }

            Customer target = aimedCustomer;

            // 트레이를 손에서 내려놓고 통째로 손님 앞 테이블에 배치한다 — 음식은 슬롯 앵커의
            // 자식이므로 함께 이동한다. 콜라이더는 배치 전에 꺼서(식사 중 회수 방지)
            // 상판 감지 레이캐스트가 트레이 자신에 막히지 않게 한다.
            actor.TakeHeldItem();
            foreach (Collider trayCollider in GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = false;
            }
            PlaceTrayOnTable(target);

            // 주문과 일치한 음식들은 장식 모형이 된다 — 마커를 제거해 다시 집을 수 없게 한다
            var servedFoods = new List<GameObject>(targetSlots.Length);
            foreach (int slotIndex in targetSlots)
            {
                PickupableItem food = _loadedItems[slotIndex];
                _loadedItems[slotIndex] = null;
                servedFoods.Add(food.gameObject);
                Destroy(food); // PickupableItem 컴포넌트만 제거 (모형은 식사가 끝나면 정리)
            }

            target.CurrentOrder.Complete();
            target.ReceiveMeal(gameObject, servedFoods);
            Debug.Log($"[ServingTray] 서빙 완료: 트레이째 {servedFoods.Count}품목 → {target.name} ({target.CurrentOrder.GetSummary()})");
            return ActionResult.Ok("서빙 완료: 트레이째 " + servedFoods.Count + "품목 → " + target.CurrentOrder.GetSummary(), target.transform);
        }

        /// <summary>
        /// 행위자의 1인칭 카메라 중앙선에 가장 가까운 대기 손님을 반환한다.
        /// AI 직원은 자신의 관측 카메라를, 플레이어는 메인 카메라를 사용한다.
        /// 손님 프리팹에는 콜라이더가 없으므로 물리 레이캐스트 대신 실제 렌더러 중심과
        /// 카메라 정면 사이의 각도를 비교한다.
        /// </summary>
        private Customer FindAimedWaitingCustomer(Actor actor)
        {
            if (actor == null)
            {
                return null;
            }

            AI_Movement aiMovement = actor.GetComponent<AI_Movement>();
            UnityEngine.Camera aimCamera = aiMovement != null ? aiMovement.AimCamera : _camera;
            if (aimCamera == null)
            {
                return null;
            }

            Customer aimedCustomer = null;
            float bestAimAngle = _serveAimMaxAngle;
            float bestCenterAngle = float.PositiveInfinity;
            float serveRangeSqr = _serveRange * _serveRange;

            foreach (Customer customer in FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer.State != CustomerState.WaitingForFood ||
                    customer.CurrentOrder == null)
                {
                    continue;
                }

                Vector3 horizontalDelta = customer.transform.position - actor.transform.position;
                horizontalDelta.y = 0f;
                if (horizontalDelta.sqrMagnitude > serveRangeSqr)
                {
                    continue;
                }

                float aimAngle = float.PositiveInfinity;
                float centerAngle = float.PositiveInfinity;
                if (TryGetCustomerAimBounds(customer, out Bounds customerBounds))
                {
                    float customerAimRadius =
                        customerBounds.extents.magnitude + _customerAimPadding;
                    aimAngle = GetForgivingAimAngle(
                        aimCamera,
                        customerBounds.center,
                        customerAimRadius,
                        out centerAngle);
                }

                // 테이블은 한 점이 아니라 배치 지점 주변의 넓은 가상 구체로 판정한다.
                // 단, 판정 중심은 테이블 중앙이 아니라 "손님 쪽 절반" 지점을 쓴다 —
                // 테이블 중앙(_tableDistance)을 그대로 쓰면 마주 앉은 두 손님의 판정점이
                // 사실상 같은 자리가 되어, 테이블을 조준한 서빙이 반대편 손님에게 꽂혀
                // 정답 트레이가 오답 처리되는 버그가 있었다. 절반 지점이면 손님별 구역이
                // 분리되고, 겹치는 중앙부는 중심각 타이브레이크가 가까운 쪽을 고른다.
                // (실제 트레이 배치 위치는 PlaceTrayOnTable의 기존 계산 그대로다)
                Vector3 tableAimPoint =
                    customer.transform.position +
                    customer.transform.forward * (_tableDistance * 0.5f) +
                    Vector3.up * _fallbackTableHeight;
                float tableAimAngle = GetForgivingAimAngle(
                    aimCamera,
                    tableAimPoint,
                    _tableAimRadius,
                    out float tableCenterAngle);
                if (tableAimAngle < aimAngle ||
                    (Mathf.Approximately(tableAimAngle, aimAngle) &&
                     tableCenterAngle < centerAngle))
                {
                    aimAngle = tableAimAngle;
                    centerAngle = tableCenterAngle;
                }

                if (aimAngle < bestAimAngle ||
                    (Mathf.Approximately(aimAngle, bestAimAngle) &&
                     centerAngle < bestCenterAngle))
                {
                    bestAimAngle = aimAngle;
                    bestCenterAngle = centerAngle;
                    aimedCustomer = customer;
                }
            }

            return aimedCustomer;
        }

        /// <summary>
        /// 카메라 정면과 구형 판정 영역의 가장 가까운 가장자리 사이 각도를 반환한다.
        /// 중심점 하나가 아니라 손님·테이블의 실제 크기를 반영해 에임 판정을 완화한다.
        /// </summary>
        private static float GetForgivingAimAngle(
            UnityEngine.Camera aimCamera,
            Vector3 center,
            float radius,
            out float centerAngle)
        {
            Vector3 cameraToCenter = center - aimCamera.transform.position;
            float centerDistance = cameraToCenter.magnitude;
            if (centerDistance <= Mathf.Epsilon ||
                Vector3.Dot(aimCamera.transform.forward, cameraToCenter) <= 0f)
            {
                centerAngle = float.PositiveInfinity;
                return float.PositiveInfinity;
            }

            centerAngle = Vector3.Angle(aimCamera.transform.forward, cameraToCenter);
            float angularRadius = Mathf.Asin(
                Mathf.Clamp(radius / centerDistance, 0f, 1f)) * Mathf.Rad2Deg;
            return Mathf.Max(0f, centerAngle - angularRadius);
        }

        /// <summary>손님의 활성 렌더러를 모두 감싸는 월드 바운드를 에임 판정 영역으로 계산한다.</summary>
        private static bool TryGetCustomerAimBounds(Customer customer, out Bounds bounds)
        {
            Renderer[] renderers = customer.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return true;
        }

        /// <summary>트레이(위 음식 포함)를 손님 앞 테이블 상판 위에 놓는다. (팁 생성과 동일한 상판 감지 방식)</summary>
        private void PlaceTrayOnTable(Customer customer)
        {
            Vector3 tableCenter = customer.transform.position + customer.transform.forward * _tableDistance;
            float surfaceY = customer.transform.position.y + _fallbackTableHeight;

            // 시작점은 스탠딩 테이블 상판(약 1.76m)보다 확실히 높게 잡는다
            Vector3 rayOrigin = new Vector3(tableCenter.x, customer.transform.position.y + 3f, tableCenter.z);
            // 테이블에 콜라이더가 없으면 레이가 바닥에 맞으므로, 발밑 높이 수준의 히트는
            // 상판이 아닌 것으로 보고 폴백 높이를 유지한다
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                && hit.point.y > customer.transform.position.y + 0.2f)
            {
                surfaceY = hit.point.y;
            }

            transform.SetParent(null);
            // 슬롯 나열(로컬 x)이 손님이 보기에 좌우(가로)로 눕도록 손님이 바라보는 방향에 맞춰 회전한다
            transform.rotation = Quaternion.Euler(0f, customer.transform.eulerAngles.y, 0f);
            transform.position = new Vector3(tableCenter.x, surfaceY, tableCenter.z);

            // 음식이 위에 쌓여 있어도 트레이 밑면이 상판에 밀착되도록, 자식 렌더러 전체를
            // 합산한 바운드 기준으로 수평 중심과 바닥 높이를 보정한다
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
                Vector3 boundsOffset = bounds.center - transform.position;
                transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                transform.position += Vector3.up * (surfaceY + 0.002f - bounds.min.y);
            }
        }

        /// <summary>
        /// 주문의 모든 품목이 트레이 위에 있는지 판정한다 (세트메뉴 대응).
        /// 성공 시 품목별로 배정된 슬롯 인덱스 배열을 반환한다 — 같은 슬롯이 두 품목에
        /// 중복 배정되지 않도록 사용 여부를 추적한다.
        /// </summary>
        private bool TryMatchOrderSlots(Order order, out int[] slotIndices)
        {
            slotIndices = new int[order.Items.Count];
            bool[] usedSlots = new bool[_loadedItems.Length];

            for (int i = 0; i < order.Items.Count; i++)
            {
                int slotIndex = FindLoadedItemIndex(order.Items[i], usedSlots);
                if (slotIndex < 0)
                {
                    slotIndices = null;
                    return false;
                }
                usedSlots[slotIndex] = true;
                slotIndices[i] = slotIndex;
            }
            return true;
        }

        /// <summary>주문 품목과 일치하는 트레이 위 음식의 슬롯 인덱스를 찾는다 (이미 배정된 슬롯은 제외). 없으면 -1.</summary>
        private int FindLoadedItemIndex(MenuItemData menu, bool[] usedSlots)
        {
            string expectedPrefix = GetExpectedItemPrefix(menu);
            if (expectedPrefix == null)
            {
                return -1;
            }

            for (int i = 0; i < _loadedItems.Length; i++)
            {
                if (!usedSlots[i] && _loadedItems[i] != null && _loadedItems[i].name.StartsWith(expectedPrefix))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// 주문 메뉴가 기대하는 완성품 이름 접두사를 반환한다.
        /// 재료 레시피가 있는 메뉴(버거 6종)는 조립대 산출 규약 "Burger_ + 메뉴 이름"을 따르고,
        /// 재료가 없는 기계 조리 메뉴(감자튀김/콜라)는 직렬화된 매핑에서 찾는다.
        /// </summary>
        private string GetExpectedItemPrefix(MenuItemData menu)
        {
            if (menu.ingredients != null && menu.ingredients.Count > 0)
            {
                return BurgerAssembler.BURGER_NAME_PREFIX + menu.displayName;
            }

            foreach (MachineMenuMapping mapping in _machineMenus)
            {
                if (mapping.menuId == menu.menuId)
                {
                    return mapping.itemNamePrefix;
                }
            }
            return null;
        }

        /// <summary>아이템 이름이 트레이에 올릴 수 있는 완성 음식인지 판정한다.</summary>
        private bool IsServableName(string itemName)
        {
            if (itemName.StartsWith(BurgerAssembler.BURGER_NAME_PREFIX))
            {
                return true;
            }

            foreach (MachineMenuMapping mapping in _machineMenus)
            {
                if (!string.IsNullOrEmpty(mapping.itemNamePrefix) && itemName.StartsWith(mapping.itemNamePrefix))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>트레이에 음식이 하나라도 실려 있는지 판정한다. (오답 서빙 판정용 — 빈 트레이는 화냄 대상 아님)</summary>
        private bool HasAnyLoadedItem()
        {
            for (int i = 0; i < _loadedItems.Length; i++)
            {
                if (_loadedItems[i] != null)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>비어 있는 슬롯 앵커 인덱스를 찾는다 (조립 예약 슬롯 제외). 가득 찼으면 -1.</summary>
        private int FindFreeSlotIndex()
        {
            for (int i = 0; i < _loadedItems.Length; i++)
            {
                if (_loadedItems[i] == null && i != _assemblyReservedSlot)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// 트레이가 어느 방향으로 놓여 있든(Q 내려놓기는 플레이어 방향을 따라 회전됨)
        /// "주방에서 바라본 기준"의 좌우가 유지되도록 슬롯 앵커의 x를 맞춘다.
        /// 주방(홀을 바라보는 방향)에서의 오른쪽은 월드 −x — 버거 슬롯(로컬 +x)이 월드 −x를
        /// 향하도록, 반대면 앵커 x를 반전한다. 실린 음식은 앵커의 자식이라 함께 움직인다.
        /// </summary>
        private void EnsureKitchenOrientation()
        {
            if (_anchorBaseX == null)
            {
                return;
            }

            bool flipped = Vector3.Dot(transform.right, Vector3.right) > 0f;
            if (flipped == _anchorsFlipped)
            {
                return;
            }

            _anchorsFlipped = flipped;
            for (int i = 0; i < _slotAnchors.Length; i++)
            {
                Vector3 anchorLocal = _slotAnchors[i].localPosition;
                anchorLocal.x = flipped ? -_anchorBaseX[i] : _anchorBaseX[i];
                _slotAnchors[i].localPosition = anchorLocal;
            }
        }

        /// <summary>
        /// 음식이 실릴 슬롯을 정한다 — 폭이 넓은 버거는 항상 마지막 슬롯(주방 기준 오른쪽 끝) 지정석,
        /// 나머지(콜라/감튀)는 버거 옆(가운데)부터 바깥쪽(왼쪽 끝)으로 먼저 실은 순서대로 채운다.
        /// 지정석·순서 자리가 모두 차 있으면 기존 방식(빈 슬롯 순서대로)으로 폴백해 용량을 유지한다.
        /// </summary>
        private int FindSlotIndexFor(string itemName)
        {
            EnsureKitchenOrientation();

            if (itemName.StartsWith(BurgerAssembler.BURGER_NAME_PREFIX))
            {
                int last = _loadedItems.Length - 1;
                if (_loadedItems[last] == null && last != _assemblyReservedSlot)
                {
                    return last;
                }
                return FindFreeSlotIndex();
            }

            // 버거 자리를 제외한 뒤쪽(가운데)부터 앞쪽(왼쪽 끝) 순서로 — 먼저 둔 것이 버거 옆에 붙는다
            for (int i = _loadedItems.Length - 2; i >= 0; i--)
            {
                if (_loadedItems[i] == null && i != _assemblyReservedSlot)
                {
                    return i;
                }
            }
            return FindFreeSlotIndex();
        }

        // ─────────────────────── 버거 조립 지원 (BurgerAssembler 전용) ───────────────────────

        /// <summary>조립을 시작할 빈 슬롯이 있는지 (이미 이 트레이에서 조립 중이면 false).</summary>
        public bool CanReserveAssemblySlot
        {
            get { return _assemblyReservedSlot < 0 && FindFreeSlotIndex() >= 0; }
        }

        /// <summary>조립용으로 빈 슬롯 하나를 예약한다. 트레이당 동시 조립은 1건이다.</summary>
        public bool TryReserveAssemblySlot(out int slotIndex)
        {
            slotIndex = -1;
            if (_assemblyReservedSlot >= 0)
            {
                return false;
            }

            // 조립 산출물은 버거이므로 버거 지정 슬롯(오른쪽)을 우선 예약한다
            slotIndex = FindSlotIndexFor(BurgerAssembler.BURGER_NAME_PREFIX);
            if (slotIndex < 0)
            {
                return false;
            }

            _assemblyReservedSlot = slotIndex;
            return true;
        }

        /// <summary>지정 슬롯의 앵커 트랜스폼 — 조립 중 재료가 이 아래에 붙어 트레이와 함께 움직인다.</summary>
        public Transform GetSlotAnchor(int slotIndex)
        {
            return _slotAnchors[slotIndex];
        }

        /// <summary>진행 중이던 조립이 비워졌을 때(층을 전부 도로 집어감) 슬롯 예약만 해제한다.</summary>
        /// <summary>반납 전에 적재 음식과 슬롯 장식 오브젝트를 제거해 빈 트레이로 만든다.</summary>
        public void ClearLoadedItems()
        {
            if (_loadedItems != null)
            {
                for (int i = 0; i < _loadedItems.Length; i++)
                {
                    _loadedItems[i] = null;
                }
            }

            if (_slotAnchors != null)
            {
                foreach (Transform anchor in _slotAnchors)
                {
                    if (anchor == null)
                    {
                        continue;
                    }

                    for (int child = anchor.childCount - 1; child >= 0; child--)
                    {
                        Destroy(anchor.GetChild(child).gameObject);
                    }
                }
            }

            _assemblyReservedSlot = -1;
        }

        public void CancelAssembly()
        {
            _assemblyReservedSlot = -1;
        }

        /// <summary>완성된 조립품을 예약 슬롯에 적재하고 예약을 해제한다.</summary>
        public void CompleteAssembly(PickupableItem finished)
        {
            int slotIndex = _assemblyReservedSlot;
            _assemblyReservedSlot = -1;
            if (slotIndex < 0 || finished == null)
            {
                return;
            }

            finished.transform.SetParent(_slotAnchors[slotIndex], true);
            finished.IsStackable = false;
            finished.AimPickupRequiresEmptyHand = true; // 트레이 위 음식 규약: 빈손 F로만 집기
            _loadedItems[slotIndex] = finished;
        }

        /// <summary>
        /// 프리팹 피벗이 메시 중심/모서리에 있어도 음식이 트레이 표면에 딱 붙도록,
        /// 렌더러 바운드 기준으로 수평 중심과 바닥 높이를 앵커에 맞춘다. (가공대와 동일한 정렬 방식)
        /// </summary>
        private void AlignToAnchor(PickupableItem item, Vector3 anchor)
        {
            // 여러 메시로 구성된 음식(버거 묶음 등)도 전체 중심 기준으로 정렬되도록 합산 바운드를 쓴다
            item.transform.position = anchor;
            if (!PickupableItem.TryGetCombinedBounds(item.transform, out Bounds bounds))
            {
                return;
            }

            item.transform.position += new Vector3(
                anchor.x - bounds.center.x,
                anchor.y - bounds.min.y,
                anchor.z - bounds.center.z);
        }

        /// <summary>행위자가 지정 지점의 상호작용 범위(수평) 안에 있는지 판정한다.</summary>
        private bool IsActorInRange(Actor actor, Vector3 point)
        {
            Vector3 delta = actor.transform.position - point;
            delta.y = 0f;
            return delta.sqrMagnitude <= _interactRange * _interactRange;
        }
    }
}
