using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어 주변의 PickupableItem을 감지하고, 상호작용 키(F) 입력 시 인벤토리(최대 5칸)에 수납한다.
    /// 숫자 키(1~5) 또는 마우스 휠로 슬롯을 선택해 아이템을 오른손 뼈대(Hand_Right_jnt)에 들거나 다시 집어넣고,
    /// 버리기 키(Q)로 손에 든 아이템을 인벤토리에서 빼서 바닥에 내려놓는다.
    /// 실행 순서 150: 팔을 마지막으로 움직이는 Player_FirstPersonHand(100)보다 뒤에 LateUpdate가 돌아야
    /// 손에 든 아이템 세우기 보정이 최종 팔 포즈 기준으로 적용된다.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public class Player_ItemPickup : MonoBehaviour
    {
        [Header("줍기 설정")]
        [SerializeField] private KeyCode _pickupKey = KeyCode.F;
        [SerializeField] private float _pickupRange = 3f;

        [Tooltip("화면 중앙 조준 레이의 최대 사거리 — 3인칭 카메라가 뒤에 있어도 닿도록 여유를 둔다")]
        [SerializeField] private float _aimRayDistance = 8f;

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
        private int _selectedSlotIndex;
        private PickupableItem _pickupCandidate;

        /// <summary>현재 아이템을 손에 들고 있는지 여부. 1인칭 손 연출 등 외부 시스템이 구독한다.</summary>
        public bool IsHoldingItem => _heldSlotIndex >= 0;

        /// <summary>현재 손에 들고 있는 슬롯 인덱스(0~4). 아무것도 들지 않았으면 -1. 인벤토리 UI가 구독한다.</summary>
        public int HeldSlotIndex => _heldSlotIndex;

        /// <summary>현재 선택된 슬롯 인덱스(0~4). 손이 비어 있어도 1~5키로 이동한다. 인벤토리 UI가 구독한다.</summary>
        public int SelectedSlotIndex => _selectedSlotIndex;

        /// <summary>지금 F키를 누르면 집게 될 줍기 후보. 없으면 null. 하이라이터가 구독한다.</summary>
        public PickupableItem CurrentPickupCandidate => _pickupCandidate;

        /// <summary>아이템이 부착되는 오른손 뼈대. 대걸레 파지(Player_MopCleaning)가 3인칭 기준점으로 사용한다.</summary>
        public Transform HandBone => _handBone;

        // 이 프레임의 F를 줍기가 가져갔는지 기록한다.
        // 방(RoomDecor)은 실행 순서가 뒤(200)라, 방금 집어 손에 들린 가구를 같은 프레임의 F로
        // 곧바로 도로 배치해 버린다 — "F를 눌러도 아무 일도 안 일어나는" 것처럼 보이는 원인이다.
        // 프레임 번호를 남겨 "이미 소비된 F"임을 알린다. (RoomDecor.InteractConsumedThisFrame의 반대 방향)
        private static int _pickupConsumedFrame = -1;

        /// <summary>이번 프레임의 F를 줍기가 이미 소비했는지 — 방 꾸미기가 배치를 양보하는 기준.</summary>
        public static bool PickupConsumedThisFrame
        {
            get { return _pickupConsumedFrame == Time.frameCount; }
        }

        /// <summary>
        /// 외부 시스템(재료통 등)이 아이템을 인벤토리에 직접 지급하고 손에 들려준다.
        /// 인벤토리가 가득 차면 받지 않고 false를 반환한다(호출자가 아이템을 정리해야 한다).
        /// </summary>
        public bool TryGiveItem(PickupableItem item)
        {
            if (item == null)
            {
                return false;
            }

            int emptySlotIndex = System.Array.IndexOf(_inventory, null);
            if (emptySlotIndex < 0)
            {
                return false;
            }

            _inventory[emptySlotIndex] = item;

            // 손 안에서 물리 충돌을 일으키지 않도록 콜라이더를 비활성화한다 (줍기와 동일한 규약)
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = false;
            }

            Equip(emptySlotIndex);
            return true;
        }

        /// <summary>
        /// 손에 든 아이템을 인벤토리에서 꺼내 소유권을 넘긴다(반환값). 들고 있지 않으면 null.
        /// 도마 등 외부 시스템이 아이템을 가져가 배치할 때 사용한다. 콜라이더 상태는 꺼진 채 유지된다.
        /// </summary>
        public PickupableItem TakeHeldItem()
        {
            if (_heldSlotIndex < 0)
            {
                return null;
            }

            PickupableItem item = _inventory[_heldSlotIndex];
            _inventory[_heldSlotIndex] = null;
            _heldSlotIndex = -1;

            item.transform.SetParent(null);
            return item;
        }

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

        // 폴더 네임스페이스(Scripts.Camera)와의 충돌을 피하기 위해 UnityEngine.Camera로 명시한다
        private UnityEngine.Camera _camera;

        private void Start()
        {
            // 매 프레임 탐색 비용을 피하기 위해 씬에 존재하는 줍기 가능 아이템을 시작 시 1회 캐싱한다.
            _itemsInScene = FindObjectsByType<PickupableItem>(FindObjectsSortMode.None);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
        }

        private void Update()
        {
            // 방어: 에디터 도메인 리로드 등으로 손 슬롯이 유실/파괴된 아이템을 가리키면
            // 매 프레임 예외를 던지는 대신 손 상태를 초기화한다 (Customer의 주문 유실 방어와 동일 규약)
            if (_heldSlotIndex >= 0 && _inventory[_heldSlotIndex] == null)
            {
                Debug.LogWarning("[Player_ItemPickup] 손에 든 아이템 참조가 유실되어 손 상태를 초기화합니다.", this);
                _inventory[_heldSlotIndex] = null;
                _heldSlotIndex = -1;
            }

            // 설정창(ESC)이 열려 있는 동안에는 줍기/버리기(Resolve*가 차단)뿐 아니라
            // KeyBindings를 거치지 않는 슬롯 선택(1~5)·휠 전환도 받지 않는다
            if (KeyBindings.GameplayInputLocked)
            {
                return;
            }

            UpdatePickupCandidate();

            // F 줍기를 양보하는 경우 (슬롯 선택·휠은 그대로 둔다):
            //  - 레시피 북이 펼쳐져 있을 때
            //  - 방에서 가구를 배치 중일 때 — F는 배치 몫이다
            //  - 이번 프레임의 F를 이미 방 꾸미기가 소비했을 때 — 방금 놓은 가구를 도로 집는 것을 막는다
            if (Input.GetKeyDown(KeyBindings.ResolveInteract(_pickupKey)) &&
                !Player_Sitting.ConsumedThisFrame &&
                !Gameplay.RecipeBookUI.IsBookOpen &&
                !Gameplay.RoomDecor.IsPlacingFurniture &&
                !Gameplay.RoomDecor.InteractConsumedThisFrame)
            {
                // 펫 사료를 들고 그릇/펫을 조준한 F는 급식(RoomDecor) 몫이다 —
                // 여기서 줍기로 새면 밥을 주려던 F가 그릇을 도로 집어 버린다
                if (_heldSlotIndex >= 0 &&
                    _inventory[_heldSlotIndex].name.StartsWith(Gameplay.RoomDecor.PET_FOOD_NAME) &&
                    !_inventory[_heldSlotIndex].name.StartsWith(Gameplay.RoomDecor.FOOD_BOWL_PREFIX) &&
                    IsAimingAtFeedTarget())
                {
                    return;
                }
                // 우선순위: ① 원래 자리에 되돌려놓기 → ② 줍기
                // (같은 종류 위에 쌓기는 재료가 겹쳐 보이는 문제로 제거 — 재료는 보관함에만 모은다)
                // 단, 가공대/재료통 등 설비(InteractableId)를 조준한 F는 해당 설비 스크립트에 양보한다
                // — 음료 디스펜서가 가득할 때 F가 되돌려놓기로 새어, 컵이 근처 창고 선반의
                //   원위치로 순간이동해 사라져 보이는 문제 방지
                if (IsAimingAtStation() || !TryReturnHeldItem())
                {
                    TryPickup();
                }
                return;
            }

            if (Input.GetKeyDown(KeyBindings.ResolveDrop(_dropKey)))
            {
                DropHeldItem();
                return;
            }

            HandleSlotSelection();

            // 가구 배치 미리보기 중에는 휠이 "가구 회전" 몫이다 — 슬롯 전환에 쓰지 않는다
            if (!Gameplay.RoomDecor.IsPlacingFurniture)
            {
                HandleScrollSelection();
            }
        }

        // 절차적 팔 애니메이션(Player_Movement)이 Update에서 손 뼈대를 회전시키므로,
        // 그 뒤(LateUpdate)에 아이템을 월드 기준으로 다시 세워 항상 자연스럽게 들도록 한다.
        private void LateUpdate()
        {
            KeepHeldItemUpright();
        }

        /// <summary>
        /// 손에 든 아이템을 손 뼈대의 축 방향과 무관하게 월드 기준으로 똑바로 세운다.
        /// (손 축을 그대로 따르면 콜라 등이 가로로 눕는 문제가 생긴다)
        /// </summary>
        private void KeepHeldItemUpright()
        {
            if (_heldSlotIndex < 0)
            {
                return;
            }

            Quaternion uprightFacing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            _inventory[_heldSlotIndex].transform.rotation = uprightFacing * _inventory[_heldSlotIndex].HeldLocalRotation;
        }

        /// <summary>
        /// 매 프레임 줍기 후보(F키의 대상 아이템)를 갱신한다.
        /// 손에 든 아이템을 원위치에 되돌릴 수 있는 상황이면 F가 '정리'로 동작하므로 후보를 비운다.
        /// </summary>
        private void UpdatePickupCandidate()
        {
            _pickupCandidate = FindAimedItem();

            // 배치형 가구·펫은 가구 키(B)로만 회수한다 — F 줍기 후보에서 제외 (RoomDecor 규약)
            if (_pickupCandidate != null && Gameplay.RoomDecor.IsGhostPlaceable(_pickupCandidate.name))
            {
                _pickupCandidate = null;
            }

            if (_heldSlotIndex < 0)
            {
                return;
            }

            if (HorizontalSqrDistance(_inventory[_heldSlotIndex].OriginPosition) <= _pickupRange * _pickupRange)
            {
                _pickupCandidate = null;
            }
        }

        /// <summary>
        /// 화면 중앙(십자 에임)에서 레이를 쏘아 조준한 아이템을 찾는다.
        /// 다른 물체에 가려졌거나 줍기 범위(수평) 밖이면 null을 반환한다.
        /// </summary>
        private PickupableItem FindAimedItem()
        {
            // 카메라가 없는 예외 상황에서는 기존 최근접 방식으로 폴백한다
            if (_camera == null)
            {
                return FindNearestItemInRange();
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            PickupableItem item = hit.collider.GetComponentInParent<PickupableItem>();
            if (item == null)
            {
                return null;
            }

            // 창고 선반 칸의 재고를 조준했으면 그 칸의 맨 위 아이템으로 바꾼다 — 위에서부터 꺼내기
            item = ShelfSlot.RedirectToTop(item);

            // 빈손 전용 줍기 대상(서빙 트레이 등)은 아이템을 든 동안 조준 대상에서 제외한다
            // — 음식을 든 채 트레이를 조준한 F가 "트레이 줍기"가 아닌 "트레이에 적재"로 동작하게 한다
            if (item.AimPickupRequiresEmptyHand && _heldSlotIndex >= 0)
            {
                return null;
            }

            // 이미 인벤토리에 있거나, 조준은 됐지만 플레이어에게서 너무 먼 아이템은 제외
            if (System.Array.IndexOf(_inventory, item) >= 0 ||
                HorizontalSqrDistance(item.transform.position) > _pickupRange * _pickupRange)
            {
                return null;
            }

            return item;
        }

        /// <summary>
        /// 숫자 키(1~5) 입력을 감지해 해당 슬롯을 선택한다. 손이 비어 있어도 선택 커서는 이동한다.
        /// 아이템이 있는 슬롯이면 손에 들고, 이미 들고 있는 슬롯의 키를 다시 누르면 집어넣는다.
        /// 빈 슬롯을 선택하면 손을 비운다.
        /// </summary>
        private void HandleSlotSelection()
        {
            for (int slotIndex = 0; slotIndex < SLOT_KEYS.Length; slotIndex++)
            {
                if (!Input.GetKeyDown(SLOT_KEYS[slotIndex]))
                {
                    continue;
                }

                SelectSlot(slotIndex);
                return;
            }
        }

        /// <summary>
        /// 마우스 휠로 선택 슬롯을 이전/다음으로 순환 이동한다. (숫자 키 선택과 동일한 동작)
        /// </summary>
        private void HandleScrollSelection()
        {
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Approximately(scroll, 0f))
            {
                return;
            }

            // 휠 위로 = 이전 슬롯, 아래로 = 다음 슬롯 (양 끝에서 반대편으로 순환)
            int direction = scroll > 0f ? -1 : 1;
            int newIndex = (_selectedSlotIndex + direction + INVENTORY_SIZE) % INVENTORY_SIZE;
            SelectSlot(newIndex);
        }

        /// <summary>
        /// 슬롯을 선택한다. 손에 든 것이 없어도 선택 커서는 항상 이동하며,
        /// 아이템이 있는 슬롯이면 손에 들고, 빈 슬롯이거나 이미 들고 있는 슬롯이면 손을 비운다.
        /// </summary>
        private void SelectSlot(int slotIndex)
        {
            _selectedSlotIndex = slotIndex;

            if (_inventory[slotIndex] == null || slotIndex == _heldSlotIndex)
            {
                Unequip();
                return;
            }

            Equip(slotIndex);
        }

        /// <summary>
        /// 화면 중앙 레이가 급식 대상(사료 그릇)을 조준 중인지 판정한다.
        /// 사료를 든 F를 급식 처리(RoomDecor)에 양보할지 정하는 기준이다.
        /// </summary>
        private bool IsAimingAtFeedTarget()
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            PickupableItem aimedItem = hit.collider.GetComponentInParent<PickupableItem>();
            return aimedItem != null && aimedItem.name.StartsWith(Gameplay.RoomDecor.FOOD_BOWL_PREFIX);
        }

        /// <summary>
        /// 화면 중앙 레이가 상호작용 설비(InteractableId — 가공대/재료통/조립대 등)를 조준 중인지 판정한다.
        /// 설비를 조준한 F는 해당 설비 스크립트가 처리하므로, 되돌려놓기가 끼어들면 안 된다.
        /// </summary>
        private bool IsAimingAtStation()
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore) &&
                   hit.collider.GetComponentInParent<InteractableId>() != null;
        }

        /// <summary>
        /// 손에 든 아이템의 원위치가 상호작용 범위 안이면 그 자리에 되돌려놓는다(선반 정리).
        /// 되돌려놓기에 성공하면 true를 반환한다.
        /// </summary>
        private bool TryReturnHeldItem()
        {
            if (_heldSlotIndex < 0)
            {
                return false;
            }

            PickupableItem item = _inventory[_heldSlotIndex];
            if (!item.OriginReturnEnabled ||
                HorizontalSqrDistance(item.OriginPosition) > _pickupRange * _pickupRange)
            {
                return false;
            }

            _inventory[_heldSlotIndex] = null;
            _heldSlotIndex = -1;

            // 창고 선반 재고라면 같은 줄의 가장 낮은 빈 자리로 돌아가게 한다 (공중 배치 방지)
            ShelfSlot.RedirectReturnToBottom(item);
            item.ReturnToOrigin();

            // 줍기 시 꺼두었던 콜라이더를 다시 활성화하여 상태 대칭을 유지한다.
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }

            return true;
        }

        /// <summary>
        /// 줍기 범위 내 최근접 아이템을 인벤토리의 첫 빈 슬롯에 수납하고, 곧바로 손에 들어준다.
        /// 인벤토리가 가득 차면 줍지 않는다.
        /// </summary>
        private void TryPickup()
        {
            // 같은 프레임에 갱신된 줍기 후보를 그대로 사용해 하이라이트 표시와 실제 줍기 대상을 일치시킨다
            PickupableItem target = _pickupCandidate;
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
            _pickupConsumedFrame = Time.frameCount; // 이 F는 줍기가 썼다 — 같은 프레임의 가구 배치를 막는다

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

                // 선반 위쪽 칸(높이 2m 이상)의 아이템도 집을 수 있도록 수평 거리로만 판정한다
                float sqrDistance = HorizontalSqrDistance(item.transform.position);
                if (sqrDistance <= nearestSqrDistance)
                {
                    nearestSqrDistance = sqrDistance;
                    nearest = item;
                }
            }

            return nearest;
        }

        /// <summary>플레이어와 지정 지점 사이의 수평(XZ) 제곱 거리를 반환한다.</summary>
        private float HorizontalSqrDistance(Vector3 point)
        {
            Vector3 delta = point - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude;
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
            _selectedSlotIndex = slotIndex; // 줍기 등으로 장착되면 선택 커서도 따라간다

            item.gameObject.SetActive(true);
            item.transform.SetParent(_handBone);
            item.transform.localPosition = item.HeldLocalPosition;
            // 회전은 LateUpdate에서 매 프레임 월드 기준으로 세워준다 (아래 KeepHeldItemUpright 참고)
        }

        /// <summary>
        /// 손에 든 아이템을 인벤토리에서 완전히 제거하고 내려놓는다.
        /// 화면 중앙으로 조준한 지점이 상호작용 범위 안의 윗면(테이블 상판 등)이면 그 위에 올려놓고,
        /// 아니면 기존처럼 플레이어 전방 발밑 바닥에 놓는다.
        /// </summary>
        private void DropHeldItem()
        {
            // 손에 든 아이템이 없으면 버릴 것도 없다.
            if (_heldSlotIndex < 0)
            {
                return;
            }

            // 쓰레기통을 조준한 Q는 내려놓기가 아니라 폐기다.
            // (서빙 트레이는 개수가 정해진 비품이므로 폐기 대상에서 제외 — 일반 내려놓기로 넘어간다)
            if (_camera != null && _inventory[_heldSlotIndex].GetComponent<ServingTray>() == null)
            {
                Ray trashRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(trashRay, out RaycastHit trashHit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore) &&
                    trashHit.collider.GetComponentInParent<TrashBin>() != null &&
                    HorizontalSqrDistance(trashHit.point) <= _pickupRange * _pickupRange)
                {
                    // 생명은 쓰레기가 아니다 — 펫(강아지/고양이)은 폐기할 수 없다
                    if (_inventory[_heldSlotIndex].GetComponent<Gameplay.Pet>() != null)
                    {
                        Gameplay.ScreenToast.Show("펫은 버릴 수 없습니다");
                        return;
                    }

                    PickupableItem trashedItem = _inventory[_heldSlotIndex];
                    _inventory[_heldSlotIndex] = null;
                    _heldSlotIndex = -1;
                    Destroy(trashedItem.gameObject);
                    Debug.Log($"[Player_ItemPickup] 쓰레기통에 폐기: {trashedItem.name}");
                    return;
                }
            }

            PickupableItem item = _inventory[_heldSlotIndex];
            _inventory[_heldSlotIndex] = null;
            _heldSlotIndex = -1;

            item.transform.SetParent(null);

            // 기본값: 플레이어의 발 높이(루트 y)를 바닥 기준으로 전방 0.6m 지점
            Vector3 dropPosition = transform.position + transform.forward * 0.6f;
            float surfaceY = transform.position.y;

            // 조준 지점이 범위 안의 "위를 향한 면"이면 그 표면 위에 놓는다 (테이블/카운터 등)
            bool aimedSurfaceFound = false;
            if (_camera != null)
            {
                Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (TryFindDropSurface(aimRay, _aimRayDistance, out RaycastHit hit) &&
                    HorizontalSqrDistance(hit.point) <= _pickupRange * _pickupRange)
                {
                    dropPosition = hit.point;
                    surfaceY = hit.point.y;
                    aimedSurfaceFound = true;
                }
            }

            // 조준 표면이 없으면(측면을 봤거나 범위 밖) 전방 지점 위에서 아래로 레이를 쏴
            // 실제 표면 높이에 맞춘다 — 키 큰 테이블 옆에서 아이템이 발 높이로 계산돼
            // 테이블 속에 파묻히는 문제를 막는다.
            if (!aimedSurfaceFound)
            {
                Ray downRay = new Ray(dropPosition + Vector3.up * 2.5f, Vector3.down);
                if (TryFindDropSurface(downRay, 3f, out RaycastHit downHit))
                {
                    dropPosition = downHit.point;
                    surfaceY = downHit.point.y;
                }
            }

            item.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            item.transform.position = dropPosition;

            // 렌더러 바운즈 기준으로 아이템의 밑면이 표면에 밀착되도록 y를 보정한다.
            // 첫 렌더러(몸통)만 보면 그보다 아래 달린 파츠(펫의 다리 등)가 바닥에 파묻히므로
            // 전체 렌더러를 합산한 바운드의 최저점을 쓴다.
            Renderer[] itemRenderers = item.GetComponentsInChildren<Renderer>();
            if (itemRenderers.Length > 0)
            {
                Bounds combined = itemRenderers[0].bounds;
                for (int i = 1; i < itemRenderers.Length; i++)
                {
                    combined.Encapsulate(itemRenderers[i].bounds);
                }
                float bottomOffset = combined.min.y - item.transform.position.y;
                item.transform.position = new Vector3(
                    dropPosition.x, surfaceY - bottomOffset + 0.001f, dropPosition.z);
            }

            // 줍기 시 꺼두었던 콜라이더를 다시 활성화하여 상태 대칭을 유지한다.
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }
        }

        /// <summary>
        /// 레이 경로에서 내려놓기 표면으로 유효한(위를 향한) 히트를 찾는다.
        /// 플레이어 자신과 서빙 트레이는 무시하고 투과한다 — 트레이 위 적재는 완성 음식
        /// F 규약 전용이라, 자유 내려놓기가 트레이 테두리에 걸치는 것을 막는다.
        /// 트레이가 아닌 것이 먼저 막으면(벽/측면 등) 그대로 실패해, 벽 너머 바닥에
        /// 놓이는 통과 배치가 일어나지 않게 한다.
        /// </summary>
        private bool TryFindDropSurface(Ray ray, float maxDistance, out RaycastHit surfaceHit)
        {
            surfaceHit = default(RaycastHit);

            RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(transform))
                {
                    continue; // 플레이어 자신의 콜라이더 — 투과
                }
                if (hit.collider.GetComponentInParent<ServingTray>() != null)
                {
                    continue; // 서빙 트레이 — 자유 내려놓기 대상 아님, 투과
                }
                if (hit.normal.y <= 0.5f)
                {
                    return false; // 벽/측면이 먼저 막음 — 표면 없음 (폴백으로)
                }

                surfaceHit = hit;
                return true;
            }
            return false;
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
