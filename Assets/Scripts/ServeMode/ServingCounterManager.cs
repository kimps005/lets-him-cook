using System.Collections;
using System.Collections.Generic;
using Data;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 배선대 관리 — 손님이 주문하면(OrderCreated) 조리 시간 후 완제품 트레이
    /// (트레이 + 완성 음식 + 번호표)를 만들어 선입선출 큐로 내보낸다 (요구사항 3·4).
    ///
    /// 큐 구조 (총 4자리): [배선대 깔개(ServingMat) 1] ← [배치 자리(TrayStation) 3]
    /// - 새 트레이는 배치 자리 뒤쪽부터 채워지고, 깔개가 비면 맨 앞 트레이가 깔개로 이동,
    ///   나머지가 한 칸씩 앞으로 밀린다 (먼저 주문한 순서 유지).
    /// - 본편 표시 규약 그대로: 배치 자리에서는 트레이 위 번호 배지(주방 구역 안에서만 보임),
    ///   깔개에 오르면 배지를 잠그고 모니터 스크린에 번호를 띄운다.
    ///
    /// 기존 코드 무수정 원칙: 공개 API(OnPlacedOnSpot/LockOnServingMat/MonitorOrderDisplay)를
    /// 우선 쓰고, private 상태(스택/자리 배열/깔개 앵커)만 리플렉션으로 접근한다.
    /// </summary>
    public class ServingCounterManager : MonoBehaviour
    {
        [Header("배식 설정")]
        [Tooltip("주문한 손님이 자리에 앉은 뒤 음식이 배선대에 나오기까지의 시간(초)")]
        [SerializeField] private float _serveDelayAfterSeated = 3f;

        [Tooltip("서빙 모드에서 필요한 총 트레이 수 — 씬 스택이 부족하면 시작 시 복제해 채운다 (큐 4 + 순환분)")]
        [SerializeField] private int _targetTrayCount = 8;

        [Tooltip("깔개(빨간 매트)가 빈 뒤 다음 트레이가 깔개로 올라가기까지의 지연(초)")]
        [SerializeField] private float _matAdvanceDelay = 5f;

        [Tooltip("트레이 슬롯 앵커(TraySlot_1~3)의 표준 로컬 위치 — 프리팹 기준값. " +
                 "씬의 일부 트레이(프리팹 인스턴스)에 어긋난 위치 오버라이드가 저장되어 있어 " +
                 "트레이마다 담김새가 달라지므로, 시작 시 전 트레이를 이 값으로 통일한다")]
        [SerializeField] private Vector3[] _canonicalSlotPositions =
        {
            new Vector3(-0.34f, 0.068749934f, 0f), // TraySlot_1 (사이드 둘째 자리)
            new Vector3(-0.06f, 0.068749934f, 0f), // TraySlot_2 (사이드 첫째 자리)
            new Vector3(0.28f, 0.068749934f, 0f),  // TraySlot_3 (버거 지정석)
        };

        private TrayStation _station;
        private ServingMat _mat;
        private CustomerSpawner _menuSource; // 오배식 케이스에서 '다른 메뉴'를 고를 때 쓰는 메뉴 목록의 출처

        // 본편 내부 상태 캐시 — 배열/리스트 객체 자체는 재할당되지 않으므로 시작 시 1회만 리플렉션으로 얻는다
        // (매 프레임 리플렉션 탐색 방지 — 성능 규칙 3-1과 같은 취지)
        private List<PickupableItem> _stackedTrays;
        private Transform[] _spots;
        private PickupableItem[] _placedTrays;

        // 버거 조립용 재료 카탈로그: 재료 키("패티" 등) → 실물 프리팹/산출 이름 — 씬의 재료통·가공대에서 1회 수집
        private readonly Dictionary<string, GameObject> _ingredientPrefabs = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, string> _ingredientNames = new Dictionary<string, string>();
        private bool _ingredientCatalogBuilt;

        // 기계 조리 산출물 카탈로그: 산출 이름("Packed_...", "Filled_...") → 실물 프리팹 —
        // 메뉴의 범용 resultPrefab이 아니라 본편 기계가 실제로 내놓는 모델을 써야 담김새가 본편과 같다
        private readonly List<(string name, GameObject prefab)> _machineOutputs = new List<(string, GameObject)>();

        // 주방 배식 대기열 — 주문 접수 순서를 그대로 보존한다 (단일 디스패처가 순서대로 처리)
        private readonly Queue<Order> _pendingServeOrders = new Queue<Order>();
        private Coroutine _dispatcher;

        // 깔개 이동 지연 타이머 — '깔개 비어 있음 + 맨 앞 트레이 대기'가 시작된 시각 (미충족이면 -1)
        private float _matReadySince = -1f;

        private void Start()
        {
            _station = Object.FindFirstObjectByType<TrayStation>();
            _mat = Object.FindFirstObjectByType<ServingMat>();
            _menuSource = Object.FindFirstObjectByType<CustomerSpawner>();
            if (_station == null || _mat == null)
            {
                Debug.LogError("[ServingCounterManager] TrayStation 또는 ServingMat을 씬에서 찾지 못했습니다.", this);
                enabled = false;
                return;
            }

            try
            {
                _stackedTrays = ServeModeReflection.GetField<List<PickupableItem>>(_station, "_stackedTrays");
                _spots = ServeModeReflection.GetField<Transform[]>(_station, "_placementSpots");
                _placedTrays = ServeModeReflection.GetField<PickupableItem[]>(_station, "_placedTrays");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServingCounterManager] 배선대 내부 상태 접근 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                enabled = false;
                return;
            }

            // 트레이 슬롯 정규화는 복제(TopUpTrays)보다 먼저 — 복제본이 어긋난 값을 물려받지 않게
            NormalizeTrayAnchors();

            // 씬의 트레이가 부족하면(현재 Maps 기준 3개) 복제해서 채운다 —
            // 큐 4자리 + 손님 식사/회수 순환분을 감당하려면 여유 트레이가 필요하다
            TopUpTrays();

            // 인벤토리 아이콘 캐시 예열: 아이콘은 오브젝트별 최초 1회만 촬영·영구 캐싱되는데,
            // 서빙 모드는 트레이를 '음식 실린 상태'로 처음 집게 되므로 그 사진이 굳어버린다 —
            // 본편처럼 전부 빈 트레이인 지금 미리 촬영해 "빈 트레이" 아이콘을 캐시에 넣어둔다
            foreach (PickupableItem tray in _stackedTrays)
            {
                Scripts.UI.ItemIconGenerator.GetIcon(tray);
            }

            // 손님이 주문하는 순간을 구독한다 — OrderManager의 공개 이벤트 (기존 코드 무수정)
            if (OrderManager.Instance != null)
            {
                OrderManager.Instance.OrderCreated += HandleOrderCreated;
            }
            else
            {
                Debug.LogError("[ServingCounterManager] OrderManager가 씬에 없습니다.", this);
            }
        }

        private void OnDestroy()
        {
            if (OrderManager.Instance != null)
            {
                OrderManager.Instance.OrderCreated -= HandleOrderCreated;
            }
        }

        /// <summary>
        /// 배선대 모니터가 표시하는 현재 음식 트레이의 주문 번호를 반환한다.
        /// UI 문자열을 역으로 읽지 않고, 모니터와 동일한 원본인 TrayOrderTag를 조회한다.
        /// </summary>
        /// <param name="orderNumber">배선대 위 트레이에 잠긴 주문 번호.</param>
        /// <param name="error">번호를 가져올 수 없을 때 운영자에게 표시할 원인.</param>
        /// <returns>유효한 주문 번호를 가져왔으면 true.</returns>
        public bool TryGetCurrentTrayOrderNumber(out int orderNumber, out string error)
        {
            orderNumber = TrayOrderTag.NUMBER_NONE;

            if (_mat == null)
            {
                error = "배선대가 준비되지 않았습니다.";
                return false;
            }

            ServingTray currentTray = _mat.CurrentTray;
            if (currentTray == null)
            {
                error = "배선대 위에 음식 트레이가 없습니다.";
                return false;
            }

            TrayOrderTag orderTag = currentTray.GetComponent<TrayOrderTag>();
            if (orderTag == null || orderTag.Number <= 0)
            {
                error = "배선대 트레이에 유효한 번호가 없습니다.";
                return false;
            }

            orderNumber = orderTag.Number;
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// AAA 핵심 단계 수집용 완성 트레이를 손님·주문·조리 대기 없이 배선대에 즉시 준비한다.
        /// 실제 스택, ServingMat, 음식 적재 API를 그대로 사용해 본게임과 같은 픽업 대상이 된다.
        /// </summary>
        public bool TryPrepareCoreStageTrainingTray(
            AIActor actor,
            int orderNumber,
            out ServingTray preparedTray,
            out string error)
        {
            preparedTray = null;
            if (orderNumber < 1 || orderNumber > 16)
            {
                error = "핵심 단계 수집 주문 번호는 1~16이어야 합니다.";
                return false;
            }

            if (actor == null || _station == null || _mat == null ||
                _stackedTrays == null || _menuSource == null)
            {
                error = "AIActor, TrayStation, ServingMat, 트레이 스택 또는 메뉴 원본이 준비되지 않았습니다.";
                return false;
            }

            // 직전 성공 편의 트레이가 손에 남아 있으면 소유권부터 분리한 뒤 정상 스택으로 되돌린다.
            if (actor.HeldItem != null)
            {
                ServingTray heldTray = actor.HeldItem.GetComponent<ServingTray>();
                if (heldTray == null)
                {
                    error = "AI 직원이 트레이가 아닌 물체를 들고 있습니다.";
                    return false;
                }

                actor.TakeHeldItem();
                if (!RecycleServedTrayToStack(heldTray))
                {
                    error = "직전 핵심 단계 트레이를 스택으로 되돌리지 못했습니다.";
                    return false;
                }
            }

            CollectAllTraysToStack();
            ActionResult takeResult = _station.TakeTrayFrom(actor);
            if (!takeResult.Success)
            {
                error = "핵심 단계 트레이를 스택에서 꺼내지 못했습니다: " +
                    takeResult.FailReason;
                return false;
            }

            PickupableItem trayItem = actor.HeldItem;
            preparedTray = trayItem != null
                ? trayItem.GetComponent<ServingTray>()
                : null;
            if (preparedTray == null)
            {
                error = "트레이 스택에서 꺼낸 물체가 ServingTray가 아닙니다.";
                return false;
            }

            TrayOrderTag tag = trayItem.GetComponent<TrayOrderTag>();
            if (tag == null)
            {
                tag = trayItem.gameObject.AddComponent<TrayOrderTag>();
            }
            tag.ResetTag();
            ServeModeReflection.SetAutoProperty(tag, "Number", orderNumber);

            MenuItemData[] choices = ServeModeReflection.GetField<MenuItemData[]>(
                _menuSource,
                "_menuChoices");
            var validMenus = new List<MenuItemData>();
            if (choices != null)
            {
                foreach (MenuItemData choice in choices)
                {
                    if (choice != null &&
                        GetExpectedItemPrefix(choice, preparedTray) != null)
                    {
                        validMenus.Add(choice);
                    }
                }
            }

            if (validMenus.Count == 0)
            {
                actor.TakeHeldItem();
                RecycleServedTrayToStack(preparedTray);
                preparedTray = null;
                error = "핵심 단계 트레이에 실을 수 있는 완성 메뉴가 없습니다.";
                return false;
            }

            LoadFoods(
                preparedTray,
                new List<MenuItemData>
                {
                    validMenus[Random.Range(0, validMenus.Count)],
                });

            ActionResult placeResult = _mat.PlaceTrayFrom(actor);
            if (!placeResult.Success)
            {
                actor.TakeHeldItem();
                RecycleServedTrayToStack(preparedTray);
                preparedTray = null;
                error = "완성 트레이를 배선대에 올리지 못했습니다: " +
                    placeResult.FailReason;
                return false;
            }

            Physics.SyncTransforms();
            if (_mat.CurrentTray != preparedTray || tag.Number != orderNumber)
            {
                RecycleServedTrayToStack(preparedTray);
                preparedTray = null;
                error = "배선대 트레이 또는 모니터 번호의 최종 상태가 일치하지 않습니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private void Update()
        {
            AdvanceQueue();
        }

        /// <summary>
        /// 씬의 모든 트레이 슬롯 앵커를 표준 위치로 통일한다.
        /// 원인: 씬/Maps의 프리팹 인스턴스 트레이(ServingTray_1~8) 일부에 슬롯을 옮긴
        /// 오버라이드(예: TraySlot_3 x=-0.525)가 저장되어 있어, 어떤 트레이가 배식에
        /// 쓰이느냐에 따라 음식이 겹치는 간헐 문제가 생긴다. ServeMode 씬은 Maps에서
        /// 재복제될 예정이라 씬 데이터를 고쳐도 되돌아오므로 시작 시 런타임에 바로잡는다.
        /// 본편 ServingTray가 Awake에 캐싱한 좌우 반전 기준값(_anchorBaseX)도 함께 갱신한다
        /// — 위치만 바꾸면 반전 로직이 캐싱된 어긋난 값으로 도로 덮어쓴다.
        /// </summary>
        private void NormalizeTrayAnchors()
        {
            int fixedCount = 0;
            foreach (ServingTray tray in Object.FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                Transform[] anchors;
                float[] anchorBaseX;
                try
                {
                    anchors = ServeModeReflection.GetField<Transform[]>(tray, "_slotAnchors");
                    anchorBaseX = ServeModeReflection.GetField<float[]>(tray, "_anchorBaseX");
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"[ServingCounterManager] 슬롯 정규화 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                    return;
                }

                if (anchors == null || anchors.Length != _canonicalSlotPositions.Length)
                {
                    continue; // 슬롯 구성이 다른 트레이(예외 케이스)는 건드리지 않는다
                }

                bool deviated = false;
                for (int i = 0; i < anchors.Length; i++)
                {
                    if ((anchors[i].localPosition - _canonicalSlotPositions[i]).sqrMagnitude > 0.0001f)
                    {
                        deviated = true;
                    }
                    anchors[i].localPosition = _canonicalSlotPositions[i];
                    anchorBaseX[i] = _canonicalSlotPositions[i].x;
                }

                // 표준값(비반전 기준)으로 넣었으므로 반전 상태 캐시도 초기값으로 되돌린다
                ServeModeReflection.SetField(tray, "_anchorsFlipped", false);

                if (deviated)
                {
                    fixedCount++;
                    Debug.Log($"[ServingCounterManager] 슬롯 정규화: {tray.name}의 어긋난 앵커를 표준값으로 교정");
                }
            }

            if (fixedCount > 0)
            {
                Debug.Log($"[ServingCounterManager] 슬롯 정규화 완료 — 어긋난 트레이 {fixedCount}개 교정 (간헐 겹침 원인)");
            }
        }

        /// <summary>
        /// 트레이 수를 목표치까지 채운다 — 스택 맨 위 트레이를 원본으로 복제하고 스택에 추가.
        /// 복제 시점은 전부 빈 상태라 번호표만 본편 API(ResetTag)로 초기화하면 된다.
        /// </summary>
        private void TopUpTrays()
        {
            if (_stackedTrays.Count == 0 || _stackedTrays.Count >= _targetTrayCount)
            {
                return;
            }

            PickupableItem template = _stackedTrays[_stackedTrays.Count - 1];
            int cloneCount = _targetTrayCount - _stackedTrays.Count;
            for (int i = 0; i < cloneCount; i++)
            {
                PickupableItem clone = Instantiate(template, template.transform.parent);
                clone.name = template.name + "_Extra" + (i + 1);
                clone.OriginReturnEnabled = false; // 원본과 동일: 반납은 스택 조준-F로만 (본편 규약)

                TrayOrderTag cloneTag = clone.GetComponent<TrayOrderTag>();
                if (cloneTag != null)
                {
                    cloneTag.ResetTag(); // 복제 시 묻어온 번호/잠금 상태 초기화
                }
                _stackedTrays.Add(clone);
            }

            ServeModeReflection.Invoke(_station, "RestackAll"); // 늘어난 스택 높이 재정렬
            Debug.Log($"[ServingCounterManager] 트레이 {cloneCount}개 복제 — 총 {_stackedTrays.Count}개 확보");
        }

        /// <summary>
        /// 다음날 전환 시 잔여물 정리 — 배선대/깔개/테이블에 남은 모든 트레이를
        /// 비우고(음식 제거) 스택에 반납한다. 플레이어 인벤토리의 트레이는 건드리지 않는다.
        /// </summary>
        public void CollectAllTraysToStack()
        {
            // 어제 주문의 배식 대기열·디스패처를 전부 정리한다 (주인 없는 배식 방지)
            StopAllCoroutines();
            _pendingServeOrders.Clear();
            _dispatcher = null;

            // 플레이어가 들고 있는 아이템들은 회수 대상에서 제외한다
            var playerItems = new HashSet<PickupableItem>();
            var itemPickup = Object.FindFirstObjectByType<Player_ItemPickup>();
            if (itemPickup != null)
            {
                for (int i = 0; i < Player_ItemPickup.INVENTORY_SIZE; i++)
                {
                    PickupableItem slotItem = itemPickup.GetItemInSlot(i);
                    if (slotItem != null)
                    {
                        playerItems.Add(slotItem);
                    }
                }
            }

            int collected = 0;
            foreach (ServingTray tray in Object.FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                PickupableItem trayPickup = tray.GetComponent<PickupableItem>();
                if (trayPickup == null || _stackedTrays.Contains(trayPickup) || playerItems.Contains(trayPickup))
                {
                    continue;
                }

                // 트레이 위 음식 제거: 적재 목록 + 슬롯 앵커에 남은 장식 모형(식사 잔여물)까지
                var loadedItems = ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
                for (int i = 0; i < loadedItems.Length; i++)
                {
                    loadedItems[i] = null;
                    Transform anchor = tray.GetSlotAnchor(i);
                    if (anchor == null)
                    {
                        continue;
                    }
                    for (int c = anchor.childCount - 1; c >= 0; c--)
                    {
                        Destroy(anchor.GetChild(c).gameObject);
                    }
                }

                // 본편 스택 반납 규약과 동일한 상태 리셋 (번호/잠금 해제, 서빙 표시 해제, 콜라이더 복원)
                tray.TakenFromServingMat = false;
                TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
                if (tag != null)
                {
                    tag.ResetTag();
                }
                foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
                {
                    trayCollider.enabled = true;
                }

                trayPickup.transform.SetParent(_station.transform, true);
                _stackedTrays.Add(trayPickup);
                collected++;
            }

            // 배치 자리·깔개 점유 해제 + 모니터 표시 제거
            for (int i = 0; i < _placedTrays.Length; i++)
            {
                _placedTrays[i] = null;
            }
            ServeModeReflection.SetAutoProperty(_mat, "CurrentTray", (ServingTray)null);
            if (MonitorOrderDisplay.Instance != null)
            {
                MonitorOrderDisplay.Instance.Clear();
            }

            ServeModeReflection.Invoke(_station, "RestackAll");
            Debug.Log($"[ServingCounterManager] 다음날 정리 — 트레이 {collected}개 회수 (총 {_stackedTrays.Count}개 스택)");
        }

        /// <summary>
        /// 녹화 성공 편에서 방금 서빙한 트레이 하나만 비워 스택으로 되돌린다.
        /// 다른 손님, 다른 주문 트레이와 배식 대기열은 건드리지 않는다.
        /// </summary>
        public bool RecycleServedTrayToStack(ServingTray tray)
        {
            if (tray == null || _station == null || _mat == null ||
                _stackedTrays == null || _placedTrays == null)
            {
                return false;
            }

            PickupableItem trayPickup = tray.GetComponent<PickupableItem>();
            if (trayPickup == null)
            {
                return false;
            }

            if (_stackedTrays.Contains(trayPickup))
            {
                return true;
            }

            var loadedItems =
                ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
            for (int index = 0; index < loadedItems.Length; index++)
            {
                loadedItems[index] = null;
                Transform anchor = tray.GetSlotAnchor(index);
                if (anchor == null)
                {
                    continue;
                }

                for (int child = anchor.childCount - 1; child >= 0; child--)
                {
                    Destroy(anchor.GetChild(child).gameObject);
                }
            }

            for (int index = 0; index < _placedTrays.Length; index++)
            {
                if (_placedTrays[index] == trayPickup)
                {
                    _placedTrays[index] = null;
                }
            }

            if (_mat.CurrentTray == tray)
            {
                ServeModeReflection.SetAutoProperty(
                    _mat,
                    "CurrentTray",
                    (ServingTray)null);
                if (MonitorOrderDisplay.Instance != null)
                {
                    MonitorOrderDisplay.Instance.Clear();
                }
            }

            tray.TakenFromServingMat = false;
            TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
            if (tag != null)
            {
                tag.ResetTag();
            }
            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = true;
            }

            trayPickup.transform.SetParent(_station.transform, true);
            _stackedTrays.Add(trayPickup);
            ServeModeReflection.Invoke(_station, "RestackAll");
            Debug.Log(
                $"[ServingCounterManager] 녹화 편 사이 트레이 자동 회수: {tray.name}",
                this);
            return true;
        }

        // ─────────────────────── 선입선출 큐 이동 ───────────────────────

        /// <summary>
        /// 깔개가 비어 있으면 맨 앞 배치 자리의 트레이를 깔개로 올리고, 뒤 트레이들을 한 칸씩 당긴다.
        /// 플레이어가 중간 트레이를 집어가 구멍이 생긴 경우에도 매 프레임 압축해 순서를 유지한다.
        /// </summary>
        private void AdvanceQueue()
        {
            // 1) 깔개가 비었고 맨 앞자리에 트레이가 있으면 깔개로 이동 (선입선출의 '출구').
            //    단, 조건 충족 시점부터 지연 시간(_matAdvanceDelay)이 지나야 올라간다 —
            //    메뉴가 깔개(빨간 매트)에 너무 빨리 올라오지 않게 하는 요구사항
            if (_mat.CurrentTray == null && _placedTrays.Length > 0 && _placedTrays[0] != null)
            {
                if (_matReadySince < 0f)
                {
                    _matReadySince = Time.time; // 지연 카운트 시작
                }
                else if (Time.time - _matReadySince >= _matAdvanceDelay)
                {
                    _matReadySince = -1f;
                    PickupableItem front = _placedTrays[0];
                    _placedTrays[0] = null;
                    try
                    {
                        PlaceTrayOnMat(front);
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogError($"[ServingCounterManager] 깔개 이동 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                    }
                }
            }
            else
            {
                _matReadySince = -1f; // 조건이 깨지면(깔개 사용 중/대기 트레이 없음) 타이머 리셋
            }

            // 2) 빈 자리를 앞으로 당겨 압축한다 — 순서(먼저 주문한 트레이가 앞)는 그대로 유지된다
            int writeIndex = 0;
            for (int readIndex = 0; readIndex < _placedTrays.Length; readIndex++)
            {
                if (_placedTrays[readIndex] == null)
                {
                    continue;
                }
                if (writeIndex != readIndex)
                {
                    _placedTrays[writeIndex] = _placedTrays[readIndex];
                    _placedTrays[readIndex] = null;
                    _placedTrays[writeIndex].transform.position = _spots[writeIndex].position;
                }
                writeIndex++;
            }
        }

        /// <summary>
        /// 트레이를 배선대 깔개(ServingMat)에 올린다 — 본편 PlaceTrayFrom과 동일한 절차를
        /// 행위자(Actor) 없이 수행한다: 앵커에 부착 → 위치 정렬 → 번호 잠금 + 모니터 표시.
        /// </summary>
        private void PlaceTrayOnMat(PickupableItem trayPickup)
        {
            ServingTray servingTray = trayPickup.GetComponent<ServingTray>();
            Transform anchor = ServeModeReflection.GetField<Transform>(_mat, "_trayAnchor");
            Collider aimCollider = ServeModeReflection.GetField<Collider>(_mat, "_aimCollider");

            trayPickup.transform.SetParent(anchor, true);
            trayPickup.transform.rotation = _mat.transform.rotation;
            trayPickup.transform.position = new Vector3(
                aimCollider.bounds.center.x, aimCollider.bounds.max.y, aimCollider.bounds.center.z);

            // 조준(빈손 회수) 대상이 되도록 콜라이더를 살려둔다 — 본편 규약과 동일
            foreach (Collider trayCollider in trayPickup.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = true;
            }

            servingTray.TakenFromServingMat = false; // 아직 깔개 위 — 집어가는 순간 본편이 표시한다
            ServeModeReflection.SetAutoProperty(_mat, "CurrentTray", servingTray);

            // 본편 표시 규약: 깔개에 오르면 배지를 잠그고 모니터 스크린에 번호를 띄운다
            TrayOrderTag tag = trayPickup.GetComponent<TrayOrderTag>();
            if (tag != null)
            {
                tag.LockOnServingMat();
                if (MonitorOrderDisplay.Instance != null)
                {
                    MonitorOrderDisplay.Instance.Show(tag.Number);
                }
            }

            Debug.Log($"[ServingCounterManager] 깔개 이동: {trayPickup.name} (No.{(tag != null ? tag.Number : -1)})");
        }

        // ─────────────────────── 주문 → 배식 ───────────────────────

        private void HandleOrderCreated(Order order)
        {
            // 주문은 접수 순서대로 대기열에 쌓이고, 단일 디스패처가 순서를 보장하며 처리한다
            _pendingServeOrders.Enqueue(order);
            if (_dispatcher == null)
            {
                _dispatcher = StartCoroutine(DispatchOrdersInSequence());
            }
        }

        /// <summary>
        /// 주방 디스패처 — 주문 대기열을 "주문 순서 그대로" 하나씩 처리한다 (요구사항 3: 차례대로).
        /// 각 주문은 해당 손님이 착석한 뒤 일정 시간 후 배식되며, 뒤 손님이 먼저 앉아도
        /// 앞 주문이 나갈 때까지 기다린다 (착석 시점 차이로 인한 순서 역전 방지).
        /// </summary>
        private IEnumerator DispatchOrdersInSequence()
        {
            while (_pendingServeOrders.Count > 0)
            {
                Order order = _pendingServeOrders.Peek();

                // 손님이 착석해 음식 대기 상태가 될 때까지 대기 — 앉기 전에 떠나면(인내심 소진 등) 이 주문만 건너뛴다
                bool cancelled = false;
                while (true)
                {
                    Customer customer = order.Customer;
                    if (customer == null || customer.State == CustomerState.Leaving)
                    {
                        cancelled = true;
                        break;
                    }
                    if (customer.State == CustomerState.WaitingForFood)
                    {
                        break;
                    }
                    yield return null;
                }

                if (!cancelled)
                {
                    yield return new WaitForSeconds(_serveDelayAfterSeated);

                    // 자리와 트레이 스택이 모두 준비될 때까지 기다린다 (2026-07-31 대칭화).
                    // 종전에는 자리만 기다리고 스택 고갈은 기다리지 않아, 빈 스택에서
                    // SpawnCompletedTray가 조기 반환하는데도 아래 Dequeue가 주문을 소비했다
                    // — 그 주문은 영구 스킵되어 "번호 건너뛰기"로 관측되던 결함.
                    // 손님이 떠나면 자원 대기를 접는다 — 아래 최종 확인이 배식을 건너뛰고
                    // 큐는 계속 흐른다 (빈 스택 하나가 뒤 주문 전체를 볼모로 잡지 않게).
                    if (_stackedTrays.Count == 0)
                    {
                        Debug.Log($"[ServingCounterManager] 트레이 스택이 비어 주문 #{order.Number} 배식을 보류합니다 — 빈 트레이를 회수해 주세요.");
                    }
                    while (System.Array.IndexOf(_placedTrays, null) < 0 || _stackedTrays.Count == 0)
                    {
                        Customer waiting = order.Customer;
                        if (waiting == null || waiting.State != CustomerState.WaitingForFood)
                        {
                            break;
                        }
                        yield return null;
                    }

                    // 조리 대기 중 손님이 떠났으면 배식하지 않는다 (주인 없는 트레이 예방)
                    Customer finalCheck = order.Customer;
                    if (finalCheck != null && finalCheck.State == CustomerState.WaitingForFood)
                    {
                        try
                        {
                            SpawnCompletedTray(order);
                        }
                        catch (System.Exception e)
                        {
                            // 본편 코드 구조가 바뀌어 리플렉션이 실패한 경우 — 원인을 그대로 알려준다
                            Debug.LogError($"[ServingCounterManager] 배식 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                        }
                    }
                }

                _pendingServeOrders.Dequeue();
            }
            _dispatcher = null;
        }

        /// <summary>
        /// 주문 1건의 완제품 트레이를 만든다: 스택에서 트레이 확보 → 빈 배치 자리에 놓기
        /// → 번호표 표시(오입력 케이스 반영) → 음식 적재(오배식 케이스 반영).
        /// </summary>
        private void SpawnCompletedTray(Order order)
        {
            // 오류 케이스 결정 (요구사항 4): 번호표 오입력 / 음식 오배식
            ServeCase serveCase = OrderNumberManager.Instance != null
                ? OrderNumberManager.Instance.CreateServeCase(order.Number)
                : new ServeCase { correctNumber = order.Number, displayedNumber = order.Number };

            // 1) 본편 트레이 스택에서 맨 위 트레이를 꺼낸다 (요리사가 트레이를 집는 것에 해당)
            if (_stackedTrays.Count == 0)
            {
                Debug.LogWarning("[ServingCounterManager] 트레이 스택이 비어 배식할 수 없습니다 — 빈 트레이를 회수해 주세요.");
                return;
            }

            // 2) 빈 배치 자리를 확보한다 (압축 큐라 뒤쪽부터 채워지는 효과)
            int spotIndex = System.Array.FindIndex(_placedTrays, tray => tray == null);
            if (spotIndex < 0)
            {
                Debug.LogWarning("[ServingCounterManager] 배선대 배치 자리가 가득 차 배식할 수 없습니다 — 트레이를 서빙해 주세요.");
                return;
            }

            PickupableItem trayPickup = _stackedTrays[_stackedTrays.Count - 1];
            _stackedTrays.RemoveAt(_stackedTrays.Count - 1);
            ServeModeReflection.Invoke(_station, "RestackAll"); // 남은 스택 높이 재정렬

            // 3) 배치 자리에 놓고 스테이션 점유 상태를 일치시킨다.
            //    본편 PlaceTrayFrom 규약과 동일: 부모는 스테이션 자신, 위치만 자리에 맞춘다 —
            //    부모가 스테이션이 아니면 ReleaseTakenTrays가 "집어간 트레이"로 오인해 자리를 비워버린다
            _placedTrays[spotIndex] = trayPickup;
            trayPickup.transform.SetParent(_station.transform, true);
            trayPickup.transform.rotation = Quaternion.identity;
            trayPickup.transform.position = _spots[spotIndex].position;

            // 4) 번호표 — 본편 공개 API로 자리 배치를 알린다 (배지 표시 상태 + 본편 방식 번호 자동 배정).
            //    openEditor=false: AI(요리사) 배치라 플레이어 입력칸을 열지 않는다 — 본편 주석의 규약 그대로
            TrayOrderTag tag = trayPickup.GetComponent<TrayOrderTag>();
            if (tag == null)
            {
                tag = trayPickup.gameObject.AddComponent<TrayOrderTag>();
            }
            tag.OnPlacedOnSpot(false);

            // 오입력 케이스(또는 자동 배정이 이 주문과 다른 번호를 골랐을 때)는 표시 번호를 강제한다
            if (tag.Number != serveCase.displayedNumber)
            {
                ServeModeReflection.SetAutoProperty(tag, "Number", serveCase.displayedNumber);
            }

            // 5) 음식 적재 — 오배식 케이스면 주문 품목 중 하나가 다른 메뉴로 바뀐다
            List<MenuItemData> menus = BuildServeMenus(order, serveCase.isWrongFood);
            LoadFoods(trayPickup.GetComponent<ServingTray>(), menus);

            // 6) 대기줄(배치 자리) 트레이 잠금 — 콜라이더를 꺼서 플레이어 조준(레이캐스트)과
            //    AI 탐색(HasEnabledCollider 검사) 양쪽에서 집기 대상에서 제외한다.
            //    깔개(빨간 매트)로 올라갈 때 PlaceTrayOnMat이 콜라이더를 되살리므로,
            //    결과적으로 깔개 위 트레이만 집을 수 있다 (요구사항: 빨간 부분만 AI 접근 허용)
            foreach (Collider trayCollider in trayPickup.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = false;
            }

            Debug.Log($"[ServingCounterManager] 배식 완료: 주문 #{order.Number} → 자리 {spotIndex + 1}번, " +
                      $"표시 번호 {serveCase.displayedNumber}" +
                      (serveCase.IsWrongNumber ? " (오입력!)" : "") +
                      (serveCase.isWrongFood ? " (오배식!)" : ""));
        }

        /// <summary>실제로 트레이에 올릴 메뉴 목록을 만든다 — 오배식이면 품목 하나를 다른 메뉴로 교체.</summary>
        private List<MenuItemData> BuildServeMenus(Order order, bool isWrongFood)
        {
            var menus = new List<MenuItemData>(order.Items);
            if (!isWrongFood || menus.Count == 0 || _menuSource == null)
            {
                return menus;
            }

            // 스포너의 메뉴 목록에서 교체 대상과 "같은 계열의 다른 메뉴"를 고른다 —
            // 버거는 다른 버거로, 기계 메뉴(감튀/콜라)는 다른 기계 메뉴로.
            // (요리사가 버거 종류를 잘못 만드는 실수가 현실적이고, 버거 2개가 트레이에서 겹치는 것도 방지)
            var allMenus = ServeModeReflection.GetField<MenuItemData[]>(_menuSource, "_menuChoices");
            int replaceIndex = Random.Range(0, menus.Count);
            bool targetIsBurger = menus[replaceIndex].ingredients != null && menus[replaceIndex].ingredients.Count > 0;
            var candidates = new List<MenuItemData>();
            foreach (MenuItemData candidate in allMenus)
            {
                if (candidate == null || candidate.menuId == menus[replaceIndex].menuId)
                {
                    continue;
                }
                bool candidateIsBurger = candidate.ingredients != null && candidate.ingredients.Count > 0;
                if (candidateIsBurger == targetIsBurger)
                {
                    candidates.Add(candidate);
                }
            }

            if (candidates.Count > 0)
            {
                menus[replaceIndex] = candidates[Random.Range(0, candidates.Count)];
            }
            return menus;
        }

        /// <summary>완성 음식들을 트레이 슬롯에 싣는다 — 본편 적재 규약(슬롯 앵커 + _loadedItems)과 동일.</summary>
        private void LoadFoods(ServingTray servingTray, List<MenuItemData> menus)
        {
            if (servingTray == null)
            {
                Debug.LogWarning("[ServingCounterManager] 트레이에 ServingTray 컴포넌트가 없습니다.");
                return;
            }

            var loadedItems = ServeModeReflection.GetField<PickupableItem[]>(servingTray, "_loadedItems");

            for (int i = 0; i < menus.Count && i < loadedItems.Length; i++)
            {
                MenuItemData menu = menus[i];
                string namePrefix = GetExpectedItemPrefix(menu, servingTray);
                if (namePrefix == null)
                {
                    Debug.LogWarning($"[ServingCounterManager] 메뉴 '{menu.displayName}'의 완성품 규약을 찾지 못해 건너뜁니다.");
                    continue;
                }

                // 슬롯 배정은 본편 규칙(FindSlotIndexFor)에 위임 — 버거는 오른쪽 끝 지정석,
                // 사이드(감튀/콜라)는 버거 옆부터 채워져 사람이 담은 것과 같은 배치가 된다
                int slotIndex = (int)ServeModeReflection.Invoke(servingTray, "FindSlotIndexFor", namePrefix);
                if (slotIndex < 0 || loadedItems[slotIndex] != null)
                {
                    Debug.LogWarning($"[ServingCounterManager] '{menu.displayName}'을(를) 실을 빈 슬롯이 없습니다.");
                    continue;
                }

                // 겹침 원인 추적용 진단 로그 — 배정 슬롯과 앵커 로컬 x를 남긴다 (겹침 재현 시 이 로그로 판별)
                Debug.Log($"[ServingCounterManager] 적재: {menu.displayName} → {servingTray.name} 슬롯 {slotIndex} " +
                          $"(앵커 x={servingTray.GetSlotAnchor(slotIndex).localPosition.x:F2})");

                Transform anchor = servingTray.GetSlotAnchor(slotIndex);
                if (anchor == null)
                {
                    continue;
                }

                // 버거류는 본편 조립대와 동일하게 실제 재료를 층층이 쌓아 만든다 — 겉모습이 본편과 일치
                if (menu.ingredients != null && menu.ingredients.Count > 0)
                {
                    GameObject burger = BuildAssembledBurger(menu, anchor);
                    if (burger != null)
                    {
                        burger.transform.SetParent(anchor, true); // 적층 정렬(월드 기준)을 유지한 채 부착
                        RemoveFoodColliders(burger);
                        loadedItems[slotIndex] = burger.GetComponent<PickupableItem>();
                        continue;
                    }
                    Debug.LogWarning($"[ServingCounterManager] '{menu.displayName}' 조립 실패 — 완성품 프리팹으로 대체합니다.");
                }

                // 기계 조리 메뉴(감자튀김/콜라): 본편 기계가 실제 내놓는 산출물 프리팹을 우선 사용한다 —
                // 메뉴의 범용 resultPrefab과 모델·크기가 달라 담김새가 어긋나는 문제 방지
                BuildIngredientCatalogOnce();
                GameObject sourcePrefab = null;
                string foodName = namePrefix + "_Auto";
                foreach ((string outputName, GameObject outputPrefab) in _machineOutputs)
                {
                    if (outputName.StartsWith(namePrefix))
                    {
                        sourcePrefab = outputPrefab;
                        foodName = outputName + "_Auto";
                        break;
                    }
                }
                if (sourcePrefab == null)
                {
                    sourcePrefab = menu.resultPrefab; // 기계 산출물을 못 찾으면 메뉴 프리팹 폴백
                }
                if (sourcePrefab == null)
                {
                    Debug.LogWarning($"[ServingCounterManager] 메뉴 '{menu.displayName}'의 완성품 프리팹을 찾지 못해 건너뜁니다.");
                    continue;
                }

                GameObject food = Instantiate(sourcePrefab, anchor, false);
                food.name = foodName;
                food.transform.localPosition = Vector3.zero;
                food.transform.localRotation = Quaternion.identity;
                RemoveFoodColliders(food);

                PickupableItem foodPickup = food.GetComponent<PickupableItem>();
                if (foodPickup == null)
                {
                    foodPickup = food.AddComponent<PickupableItem>();
                }

                // 본편 수동 적재(TryLoadFrom)와 동일한 바운드 정렬을 재사용한다 — 피벗이 메시
                // 중심과 어긋난 프리팹도 렌더러 바운드 기준으로 앵커에 수평 중심·바닥이 맞는다.
                // (피벗 기준으로 놓으면 어긋난 만큼 옆 슬롯 쪽으로 밀려 겹침이 생길 수 있다)
                ServeModeReflection.Invoke(servingTray, "AlignToAnchor", foodPickup, anchor.position);

                loadedItems[slotIndex] = foodPickup;
            }

            LogTrayLayout(servingTray, loadedItems);
        }

        /// <summary>
        /// 적재 완료 직후 배치 결과를 검증한다 — 각 품목의 슬롯/앵커 x/실제 바운드 중심·반너비를
        /// 한 줄로 남기고, 품목 바운드가 서로 침범하면 겹침 경고를 찍는다. (겹침 원인 추적용)
        /// </summary>
        private static void LogTrayLayout(ServingTray servingTray, PickupableItem[] loadedItems)
        {
            var report = new System.Text.StringBuilder($"[ServingCounterManager] 배치 결과 {servingTray.name}:");
            var bounds = new List<(string name, Bounds b)>();

            for (int i = 0; i < loadedItems.Length; i++)
            {
                if (loadedItems[i] == null)
                {
                    continue;
                }
                Renderer[] renderers = loadedItems[i].GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    continue;
                }
                Bounds itemBounds = renderers[0].bounds;
                for (int r = 1; r < renderers.Length; r++)
                {
                    itemBounds.Encapsulate(renderers[r].bounds);
                }
                bounds.Add((loadedItems[i].name, itemBounds));

                Transform anchor = servingTray.GetSlotAnchor(i);
                report.Append($" | {loadedItems[i].name}→슬롯{i} 앵커x={anchor.localPosition.x:F2} " +
                              $"중심어긋남=({itemBounds.center.x - anchor.position.x:F3},{itemBounds.center.z - anchor.position.z:F3}) " +
                              $"반너비={itemBounds.extents.x:F3}");
            }
            Debug.Log(report.ToString());

            // 품목끼리 실제 바운드가 침범하면 즉시 경고 — 재현 시 이 줄만 봐도 겹침 확정
            for (int a = 0; a < bounds.Count; a++)
            {
                for (int b = a + 1; b < bounds.Count; b++)
                {
                    if (bounds[a].b.Intersects(bounds[b].b))
                    {
                        Debug.LogWarning($"[ServingCounterManager] ⚠ 겹침 감지: {bounds[a].name} ↔ {bounds[b].name} " +
                                         $"({servingTray.name}) — 위 배치 결과 로그를 확인하세요");
                    }
                }
            }
        }

        /// <summary>
        /// 자동 배식 음식의 콜라이더를 제거한다 — 음식이 조준(레이캐스트) 대상이 되면
        /// 트레이 대신 음식만 따로 집히는 문제(예: 감자튀김)가 생기므로, 트레이+음식이
        /// 항상 한 덩어리로 들리도록 조준은 트레이 자신의 콜라이더에만 맞게 한다.
        /// </summary>
        private static void RemoveFoodColliders(GameObject food)
        {
            foreach (Collider foodCollider in food.GetComponentsInChildren<Collider>(true))
            {
                Destroy(foodCollider);
            }
        }

        /// <summary>
        /// 본편 조립대(BurgerAssembler)와 동일한 방식으로 버거를 조립한다:
        /// 번아래 → 레시피 속재료 → 번위 순서로 실제 재료 모델을 바운드 정렬로 적층하고,
        /// 층의 PickupableItem은 제거해 "한 덩어리"로 만든다 (FinishAssembly 규약).
        /// 재료·레시피를 찾지 못하면 null을 반환한다 (호출부가 완성품 프리팹으로 폴백).
        /// </summary>
        private GameObject BuildAssembledBurger(MenuItemData menu, Transform anchor)
        {
            BuildIngredientCatalogOnce();

            string[] fillings = FindRecipeFillings(menu.displayName);
            if (fillings == null)
            {
                return null;
            }

            // 스택 구성: 번아래 + 속재료들 + 번위 (키 상수는 본편 조립대의 것을 그대로 읽는다)
            string bottomKey = ServeModeReflection.GetStaticField<string>(typeof(BurgerAssembler), "BOTTOM_BUN_KEY");
            string topKey = ServeModeReflection.GetStaticField<string>(typeof(BurgerAssembler), "TOP_BUN_KEY");
            var stackKeys = new List<string> { bottomKey };
            stackKeys.AddRange(fillings);
            stackKeys.Add(topKey);

            foreach (string key in stackKeys)
            {
                if (!_ingredientPrefabs.ContainsKey(key))
                {
                    Debug.LogWarning($"[ServingCounterManager] 재료 '{key}'의 프리팹을 씬에서 찾지 못했습니다.");
                    return null;
                }
            }

            GameObject burger = new GameObject(BurgerAssembler.BURGER_NAME_PREFIX + menu.displayName);
            burger.transform.SetPositionAndRotation(anchor.position, anchor.rotation);

            float stackTopY = anchor.position.y;
            foreach (string key in stackKeys)
            {
                GameObject layer = Instantiate(_ingredientPrefabs[key]);
                layer.name = _ingredientNames[key];
                layer.transform.SetParent(burger.transform, true);

                // 층은 개별로 잡히면 안 된다 — 버거 루트만 조준/줍기 대상 (본편 규약)
                PickupableItem layerPickup = layer.GetComponent<PickupableItem>();
                if (layerPickup != null)
                {
                    Destroy(layerPickup);
                }

                // 본편 AlignToStackTop과 동일한 바운드 정렬: 수평 중심 맞추고 바닥을 스택 꼭대기에
                layer.transform.position = new Vector3(anchor.position.x, stackTopY, anchor.position.z);
                Renderer layerRenderer = layer.GetComponentInChildren<Renderer>();
                if (layerRenderer != null)
                {
                    Vector3 boundsOffset = layerRenderer.bounds.center - layer.transform.position;
                    layer.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                    layer.transform.position += Vector3.up * (stackTopY + 0.002f - layerRenderer.bounds.min.y);
                    stackTopY = layerRenderer.bounds.max.y;
                }

                // 층 콜라이더는 켜지 않는다 — 적재 직후 RemoveFoodColliders가 제거한다 (트레이째 픽업 규약)
            }

            PickupableItem burgerPickup = burger.AddComponent<PickupableItem>();
            burgerPickup.OriginReturnEnabled = false; // 본편 완성 버거와 동일 설정
            return burger;
        }

        /// <summary>
        /// 씬의 재료통(IngredientBin)·가공대(IngredientProcessor)에서 재료 키 → 프리팹 카탈로그를 1회 수집한다.
        /// 이름 규약(접두사→키)은 본편 조립대의 INGREDIENT_TABLE을 그대로 읽어 사용한다.
        /// </summary>
        private void BuildIngredientCatalogOnce()
        {
            if (_ingredientCatalogBuilt)
            {
                return;
            }
            _ingredientCatalogBuilt = true;

            var prefixToKey = new List<(string prefix, string key)>();
            var table = ServeModeReflection.GetStaticField<object>(typeof(BurgerAssembler), "INGREDIENT_TABLE") as IEnumerable;
            if (table == null)
            {
                Debug.LogWarning("[ServingCounterManager] 조립대 재료 표를 읽지 못했습니다.");
                return;
            }
            foreach (object entry in table)
            {
                prefixToKey.Add(((string, string))entry);
            }

            // 산출 이름이 접두사와 일치하는 재료를 카탈로그에 등록한다 (키당 최초 1개)
            void Register(string itemName, GameObject prefab)
            {
                if (string.IsNullOrEmpty(itemName) || prefab == null)
                {
                    return;
                }
                foreach ((string prefix, string key) in prefixToKey)
                {
                    if (itemName.StartsWith(prefix) && !_ingredientPrefabs.ContainsKey(key))
                    {
                        _ingredientPrefabs[key] = prefab;
                        _ingredientNames[key] = itemName;
                    }
                }
            }

            // 재료통: 원물 그대로 쓰는 재료 (번, 양상추, 피클 등)
            foreach (IngredientBin bin in Object.FindObjectsByType<IngredientBin>(FindObjectsSortMode.None))
            {
                string itemName = ServeModeReflection.GetField<string>(bin, "_dispensedItemName");
                if (string.IsNullOrEmpty(itemName))
                {
                    itemName = ServeModeReflection.GetField<string>(bin, "_acceptedNamePrefix");
                }
                Register(itemName, ServeModeReflection.GetField<GameObject>(bin, "_itemPrefab"));
            }

            // 가공대: 구운/썬 재료(버거용) + 기계 산출물(포장 감튀·콜라 등)을 함께 수집한다
            foreach (IngredientProcessor processor in Object.FindObjectsByType<IngredientProcessor>(FindObjectsSortMode.None))
            {
                string resultPrefix = ServeModeReflection.GetField<string>(processor, "_resultNamePrefix");
                var recipes = ServeModeReflection.GetField<IngredientProcessor.Recipe[]>(processor, "_recipes");
                if (recipes == null)
                {
                    continue;
                }
                foreach (IngredientProcessor.Recipe recipe in recipes)
                {
                    if (recipe.resultPrefab != null)
                    {
                        string outputName = resultPrefix + recipe.resultPrefab.name;
                        Register(outputName, recipe.resultPrefab);
                        _machineOutputs.Add((outputName, recipe.resultPrefab));
                    }
                }
            }

            Debug.Log($"[ServingCounterManager] 재료 카탈로그 수집 — {_ingredientPrefabs.Count}종 확보");
        }

        /// <summary>본편 조립대의 레시피 표(RECIPES)에서 버거 이름에 해당하는 속재료 구성을 찾는다.</summary>
        private static string[] FindRecipeFillings(string burgerName)
        {
            var recipes = ServeModeReflection.GetStaticField<object>(typeof(BurgerAssembler), "RECIPES") as IEnumerable;
            if (recipes == null)
            {
                return null;
            }
            foreach (object entry in recipes)
            {
                (string name, string[] fillings) = ((string, string[]))entry;
                if (name == burgerName)
                {
                    return fillings;
                }
            }
            return null;
        }

        /// <summary>
        /// 주문 메뉴가 기대하는 완성품 이름 접두사 — 본편 ServingTray.GetExpectedItemPrefix와 동일 규약.
        /// 버거류(재료 있음)는 "Burger_ + 메뉴 이름", 기계 조리 메뉴는 트레이의 매핑 테이블에서 찾는다.
        /// </summary>
        private static string GetExpectedItemPrefix(MenuItemData menu, ServingTray servingTray)
        {
            if (menu.ingredients != null && menu.ingredients.Count > 0)
            {
                return BurgerAssembler.BURGER_NAME_PREFIX + menu.displayName;
            }

            var mappings = ServeModeReflection.GetField<object>(servingTray, "_machineMenus") as IEnumerable;
            if (mappings != null)
            {
                foreach (object entry in mappings)
                {
                    if (entry is ServingTray.MachineMenuMapping mapping && mapping.menuId == menu.menuId)
                    {
                        return mapping.itemNamePrefix;
                    }
                }
            }
            return null;
        }
    }
}
