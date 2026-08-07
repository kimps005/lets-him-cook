using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 창고 선반의 재료 칸 하나 (ShelfLabel 오브젝트에 부착 — 이름 끝의 재료명으로 자동 설정).
    /// 씬에 배치된 원래 재고 배치를 절대 건드리지 않고, 그 자리들을 "자리표(앵커)"로 기억만 한다.
    /// - 꺼내기: 조준한 세로줄(스택)의 가장 높은 아이템부터 꺼내진다 — 줄마다 독립 (Player_ItemPickup이 RedirectToTop 호출)
    /// - 되돌려놓기(F): 같은 줄의 가장 낮은 빈 자리부터 다시 쌓인다 — 공중에 뜨는 배치 방지 (RedirectReturnToBottom)
    /// - 입고: 택배(DeliveryBox)가 AddToSlots로 비어 있는 자리에 복제 생성해 원래 모양대로 채운다
    /// - 신청: SupplyKiosk가 재료명/재고/원가를 집계해 주문 UI를 구성한다 (수용량 = 원래 자리 수)
    /// </summary>
    public class ShelfSlot : MonoBehaviour
    {
        private const float MAX_LABEL_DISTANCE = 0.45f; // 같은 층 판정 최대 거리 (라벨 y 기준 — 실측 최대 이격 0.281에 여유를 둠)
        private const float SAME_LEVEL_EPSILON = 0.05f; // 한 층에 라벨이 둘 이상일 때의 동일 층 판정 오차 (쿠키/브라우니처럼 좌우로 나눈 칸)
        private const int BUNDLE_SIZE = 5;            // 묶음 진열 재료의 묶음 단위 (썰린 치즈 묶음과 동일)
        private const float BUNDLE_STACK_GAP = 0.002f; // 묶음 조각 사이 세로 간격
        private const float RESCAN_INTERVAL = 0.5f;   // 들려나간/돌아온 아이템 동기화 주기
        private const float ANCHOR_MATCH_RADIUS = 0.2f; // 돌아온 아이템을 자리에 다시 연결하는 허용 거리
        private const float COLUMN_MATCH_RADIUS = 0.25f; // 같은 세로줄(스택) 판정 수평 거리 (줄 간격 0.6의 절반 이하)

        // 낱개 원가($) — 밸런스 문서 §2 기준가(묶음 5개 가격 ÷ 5)의 3배.
        // 고정 지출(일세·직원 일급) 도입에 맞춰 재료 마진을 조여 난이도를 올린 값이다.
        private static readonly Dictionary<string, float> UNIT_COSTS = new Dictionary<string, float>
        {
            { "밑 빵", 0.3f }, { "윗 빵", 0.3f },
            { "패티", 1.2f }, { "치즈", 1.2f }, { "생베이컨", 1.2f },
            { "새우", 1.2f }, { "치킨", 1.5f },
            { "쿠키", 1.2f }, { "브라우니", 1.5f },
            { "양상추", 0.6f }, { "토마토", 0.6f }, { "양파", 0.6f }, { "피클", 0.6f },
            { "감자", 1.5f }, { "음료", 1.5f },
        };

        // 가공 없이 재료통으로 직행하는 재료 — 선반에 5개 묶음 단위로 진열되고 묶음째 운반된다
        private static readonly HashSet<string> BUNDLE_INGREDIENT_NAMES = new HashSet<string> { "양상추", "피클" };

        [Header("해금")]
        [Tooltip("이 칸의 재료가 창고에 생기는 일차 — 그 전에는 재고·라벨·신청 목록에서 모두 감춘다 (1 = 처음부터 공개)")]
        [SerializeField] private int _unlockDay = 1;

        private static readonly List<ShelfSlot> _allSlots = new List<ShelfSlot>();

        /// <summary>씬의 모든 선반 칸. 키오스크(신청 집계)와 택배(입고)가 사용한다.</summary>
        public static IReadOnlyList<ShelfSlot> All => _allSlots;

        /// <summary>이 칸의 재료 이름 (예: "ShelfLabel_2_감자" → 감자).</summary>
        public string IngredientName { get; private set; }

        /// <summary>현재 자리에 남아 있는 재고 낱개 수 (묶음이면 조각 수만큼 센다).</summary>
        public int Count
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _occupants.Count; i++)
                {
                    if (IsOnShelf(_occupants[i]))
                    {
                        count += _occupants[i].UnitCount;
                    }
                }
                return count;
            }
        }

        /// <summary>칸의 최대 보관 낱개 수 — 묶음 칸은 묶음 자리 수 × 5, 일반 칸은 원래 자리 수.</summary>
        public int MaxCount => IsBundleSlot ? _anchorPositions.Count * BUNDLE_SIZE : _anchorPositions.Count;

        /// <summary>이 칸이 5개 묶음 단위로 진열되는 재료(양상추·피클)인지 여부.</summary>
        private bool IsBundleSlot => BUNDLE_INGREDIENT_NAMES.Contains(IngredientName);

        /// <summary>이 칸 재료의 낱개 원가($).</summary>
        public float UnitCost => GetUnitCost(IngredientName);

        private Transform _shelf; // 부모 선반 (아이템들의 부모)
        // 자리표: 씬에 원래 놓여 있던 위치/회전 (월드 y 오름차순 — 낮은 자리부터 채우고, 높은 자리부터 꺼낸다)
        private readonly List<Vector3> _anchorPositions = new List<Vector3>();
        private readonly List<Quaternion> _anchorRotations = new List<Quaternion>();
        private readonly List<PickupableItem> _occupants = new List<PickupableItem>(); // 자리표와 1:1, 빈 자리는 null
        private GameObject _template; // 입고 시 복제할 원본 (비활성으로 보관)
        private readonly List<Vector3> _siblingLabelPositions = new List<Vector3>(); // 같은 선반의 다른 라벨 위치 (최근접 라벨 판정용)
        private float _rescanTimer;
        private bool _revealed = true; // 현재 노출(해금) 상태 — OnEnable이 목록에 넣은 직후 기준값

        /// <summary>재료명으로 낱개 원가를 조회한다. 미등록 재료는 $0.6 폴백(기준가 $0.2의 3배).</summary>
        public static float GetUnitCost(string ingredientName)
        {
            return UNIT_COSTS.TryGetValue(ingredientName, out float cost) ? cost : 0.6f;
        }

        /// <summary>
        /// 이 칸을 대표하는 재고 실물 하나를 돌려준다 (아이콘 촬영용 — 주문 UI 썸네일 폴백).
        /// 진열된 재고가 없으면 입고용 템플릿(비활성 원본)을 준다. 둘 다 없으면 null.
        /// </summary>
        public GameObject GetDisplaySample()
        {
            for (int i = 0; i < _occupants.Count; i++)
            {
                if (_occupants[i] != null && IsOnShelf(_occupants[i]))
                {
                    return _occupants[i].gameObject;
                }
            }
            return _template != null ? _template : null;
        }

        /// <summary>
        /// 조준된 아이템이 어느 선반 칸의 재고라면, 그 아이템이 속한 세로줄(스택)에서
        /// 가장 높은 자리에 남아 있는 아이템으로 바꿔 돌려준다 — "각 줄은 위에서부터 꺼낸다" 규칙의 진입점.
        /// </summary>
        public static PickupableItem RedirectToTop(PickupableItem aimed)
        {
            if (aimed == null)
            {
                return null;
            }

            foreach (ShelfSlot slot in _allSlots)
            {
                int aimedIndex = slot._occupants.IndexOf(aimed);
                if (aimedIndex < 0)
                {
                    continue;
                }

                // 자리표는 y 오름차순이므로 뒤(높은 자리)에서부터, 조준한 줄에 속한 아이템만 찾는다
                Vector3 aimedAnchor = slot._anchorPositions[aimedIndex];
                for (int i = slot._occupants.Count - 1; i >= 0; i--)
                {
                    if (slot.IsOnShelf(slot._occupants[i]) && IsSameColumn(slot._anchorPositions[i], aimedAnchor))
                    {
                        return slot._occupants[i];
                    }
                }
                return aimed;
            }
            return aimed;
        }

        /// <summary>
        /// F 되돌려놓기 직전 호출: 아이템의 원위치가 선반 칸의 자리라면, 같은 줄의 가장 낮은
        /// 빈 자리로 원위치를 옮긴다 — 중간이 빈 채 위에 얹혀 공중에 뜨는 배치를 막는다.
        /// 선반 재고가 아닌 아이템이면 아무것도 하지 않는다.
        /// </summary>
        public static void RedirectReturnToBottom(PickupableItem item)
        {
            if (item == null)
            {
                return;
            }

            foreach (ShelfSlot slot in _allSlots)
            {
                // 아이템의 원위치와 일치하는 자리표를 찾는다 (없으면 이 칸의 재고가 아니다)
                int originIndex = -1;
                for (int i = 0; i < slot._anchorPositions.Count; i++)
                {
                    if ((item.OriginPosition - slot._anchorPositions[i]).sqrMagnitude <=
                        ANCHOR_MATCH_RADIUS * ANCHOR_MATCH_RADIUS)
                    {
                        originIndex = i;
                        break;
                    }
                }
                if (originIndex < 0)
                {
                    continue;
                }

                // 같은 줄의 가장 낮은 빈 자리(y 오름차순 앞에서부터)로 원위치를 갱신한다
                Vector3 column = slot._anchorPositions[originIndex];
                for (int i = 0; i < slot._anchorPositions.Count; i++)
                {
                    bool isEmpty = slot._occupants[i] == null || !slot.IsOnShelf(slot._occupants[i]);
                    if (isEmpty && IsSameColumn(slot._anchorPositions[i], column))
                    {
                        item.SetOrigin(slot._anchorPositions[i], slot._anchorRotations[i], slot._shelf);
                        return;
                    }
                }
                return; // 빈 자리가 없으면 원위치 유지 (Update 재스캔이 자리를 다시 연결한다)
            }
        }

        /// <summary>두 자리표가 같은 세로줄(스택)인지 수평(XZ) 거리로 판정한다.</summary>
        private static bool IsSameColumn(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return (a - b).sqrMagnitude <= COLUMN_MATCH_RADIUS * COLUMN_MATCH_RADIUS;
        }

        /// <summary>재료명이 일치하는 칸들의 빈 자리에 순서대로 입고한다. 실제 입고된 수를 반환한다 (택배 전용).</summary>
        public static int AddToSlots(string ingredientName, int count)
        {
            int remaining = count;
            foreach (ShelfSlot slot in _allSlots)
            {
                if (remaining <= 0)
                {
                    break;
                }
                if (slot.IngredientName == ingredientName)
                {
                    remaining -= slot.AddStock(remaining);
                }
            }
            return count - remaining;
        }

        private void OnEnable()
        {
            _allSlots.Add(this);
        }

        private void OnDisable()
        {
            _allSlots.Remove(this);
        }

        private void Start()
        {
            _shelf = transform.parent;
            int splitIndex = name.LastIndexOf('_');
            IngredientName = splitIndex >= 0 ? name.Substring(splitIndex + 1) : name;

            // 같은 선반의 다른 층 라벨 위치를 기억한다 — 층 경계의 아이템을 "더 가까운 라벨" 쪽에 배정하기 위함
            // (고정 범위 판정은 밑 빵 맨 윗줄(y=1.940)이 윗 빵 층 하한(1.94)에 걸려 잘못 등록되는 버그가 있었다)
            foreach (Transform sibling in _shelf)
            {
                if (sibling != transform && sibling.GetComponent<ShelfSlot>() != null)
                {
                    _siblingLabelPositions.Add(sibling.localPosition);
                }
            }

            // 같은 층의 낱개 아이템을 찾아, 씬에 배치된 "지금 그 자리"를 자리표로 기억한다 (이동 없음)
            var zoneItems = new List<PickupableItem>();
            foreach (Transform child in _shelf)
            {
                if (child == transform)
                {
                    continue;
                }
                PickupableItem item = child.GetComponent<PickupableItem>();
                if (item != null && IsInZone(child))
                {
                    zoneItems.Add(item);
                }
            }

            // 방어: 시작 재고가 없으면 자리표/복제 원본을 잡을 수 없다
            if (zoneItems.Count == 0)
            {
                Debug.LogWarning($"[ShelfSlot] '{name}' 층에서 재고 아이템을 못 찾아 비활성화합니다.", this);
                enabled = false;
                return;
            }

            // 낮은 자리부터 채우고 높은 자리부터 꺼내도록 y 오름차순으로 정렬해 기억한다
            zoneItems.Sort((a, b) => a.transform.position.y.CompareTo(b.transform.position.y));

            _template = Instantiate(zoneItems[0].gameObject, _shelf);
            _template.name = zoneItems[0].name;
            _template.SetActive(false);

            // 묶음 재료(양상추·피클)는 씬의 낱개 배치를 5개 묶음 스택으로 재편성해 진열한다
            if (IsBundleSlot)
            {
                BuildInitialBundles(zoneItems);
            }
            else
            {
                foreach (PickupableItem item in zoneItems)
                {
                    _anchorPositions.Add(item.transform.position);
                    _anchorRotations.Add(item.transform.rotation);
                    _occupants.Add(item);
                }
            }

            // 해금 전이면 여기서 감춘다 — 자리표는 위에서 이미 기억했으므로 해금 시 원래 배치 그대로 나타난다
            ApplyUnlockState();
        }

        /// <summary>
        /// 해금 일차에 맞춰 이 칸의 노출을 조정한다 — 재고 실물·라벨·신청 목록(All) 세 곳을 한 번에 처리한다.
        /// 세이브 이어하기로 일차가 나중에 복원되는 순서에도 흔들리지 않도록 재스캔 주기마다 다시 평가한다.
        /// </summary>
        private void ApplyUnlockState()
        {
            // 시간 시스템이 없는 씬(ServeMode 등)에서는 항상 공개 — 기존 동작을 그대로 유지한다
            bool unlocked = _unlockDay <= 1 ||
                            Gameplay.TimeManager.Instance == null ||
                            Gameplay.TimeManager.Instance.Day >= _unlockDay;

            if (unlocked != _revealed)
            {
                _revealed = unlocked;

                // 라벨(TextMesh) 숨기기 — 컴포넌트는 살려 둬야 해금 시점을 계속 감시할 수 있다
                Renderer labelRenderer = GetComponent<Renderer>();
                if (labelRenderer != null)
                {
                    labelRenderer.enabled = unlocked;
                }

                foreach (PickupableItem occupant in _occupants)
                {
                    if (occupant != null)
                    {
                        occupant.gameObject.SetActive(unlocked);
                    }
                }
            }

            // 신청 목록(SupplyKiosk 집계) 등록 상태를 항상 실제 해금 상태와 맞춘다
            bool listed = _allSlots.Contains(this);
            if (unlocked && !listed)
            {
                _allSlots.Add(this);
            }
            else if (!unlocked && listed)
            {
                _allSlots.Remove(this);
            }
        }

        private void Update()
        {
            _rescanTimer -= Time.deltaTime;
            if (_rescanTimer > 0f)
            {
                return;
            }
            _rescanTimer = RESCAN_INTERVAL;

            ApplyUnlockState();

            // 잠긴 동안에는 재스캔하지 않는다 — 숨겨 둔 재고가 "들려나간 것"으로 오인돼 자리에서 지워지는 것을 막는다
            if (!_revealed)
            {
                return;
            }

            // 들려나간 아이템은 자리에서 지운다 (자리표 자체는 유지 — 입고가 다시 채운다)
            for (int i = 0; i < _occupants.Count; i++)
            {
                if (_occupants[i] != null && !IsOnShelf(_occupants[i]))
                {
                    _occupants[i] = null;
                }
            }

            // F 되돌려놓기로 제자리에 돌아온 아이템을 자리에 다시 연결한다
            foreach (Transform child in _shelf)
            {
                if (child == transform || !child.gameObject.activeInHierarchy || child.gameObject == _template)
                {
                    continue;
                }

                PickupableItem item = child.GetComponent<PickupableItem>();
                if (item == null || _occupants.Contains(item) || !IsInZone(child))
                {
                    continue;
                }

                for (int i = 0; i < _anchorPositions.Count; i++)
                {
                    if (_occupants[i] == null &&
                        (child.position - _anchorPositions[i]).sqrMagnitude <= ANCHOR_MATCH_RADIUS * ANCHOR_MATCH_RADIUS)
                    {
                        _occupants[i] = item;
                        break;
                    }
                }
            }
        }

        /// <summary>택배 입고: 비어 있는 자리(낮은 곳부터)에 원본을 복제해 채운다. 실제 입고된 낱개 수를 반환.</summary>
        /// <summary>
        /// 쥐 도둑질 전용: 가장 높은 자리의 재고 실물을 자리에서 떼어 반환한다 (없으면 null).
        /// 자리표는 유지되므로 입고가 다시 채울 수 있고, 재스캔 규약과도 충돌하지 않는다.
        /// </summary>
        public PickupableItem TakeTopForTheft()
        {
            // 자리표는 월드 y 오름차순 — 높은 자리부터 꺼내는 기존 규약을 따른다
            for (int i = _occupants.Count - 1; i >= 0; i--)
            {
                if (_occupants[i] != null && IsOnShelf(_occupants[i]))
                {
                    PickupableItem taken = _occupants[i];
                    _occupants[i] = null;
                    return taken;
                }
            }
            return null;
        }

        public int AddStock(int count)
        {
            if (_template == null)
            {
                return 0;
            }

            if (IsBundleSlot)
            {
                return AddBundleStock(count);
            }

            int added = 0;
            for (int i = 0; i < _occupants.Count && added < count; i++)
            {
                if (_occupants[i] != null && IsOnShelf(_occupants[i]))
                {
                    continue;
                }

                GameObject clone = Instantiate(_template, _anchorPositions[i], _anchorRotations[i], _shelf);
                clone.name = _template.name;
                clone.SetActive(true);

                PickupableItem pickupable = clone.GetComponent<PickupableItem>();
                // 복제본의 원위치를 이 자리로 잡아 F 되돌려놓기가 제자리에 꽂히게 한다
                pickupable.SetOrigin(_anchorPositions[i], _anchorRotations[i], _shelf);
                _occupants[i] = pickupable;
                added++;
            }
            return added;
        }

        /// <summary>
        /// 씬에 낱개로 배치된 시작 재고를 "실물 5조각이 쌓인 묶음"으로 재편성한다.
        /// 5조각이 한 자리에 실제로 쌓여 보이고, 통째로 하나의 줍기 대상이라 조준 시 묶음
        /// 전체가 하이라이트된다. 보이는 조각 수 = 실제 낱개 수 (부분 소진 시 조각도 줄어든다).
        /// </summary>
        private void BuildInitialBundles(List<PickupableItem> zoneItems)
        {
            // 세로줄(XZ) 바닥 자리 수집 — y 오름차순 입력이므로 줄의 첫 등장 위치가 곧 바닥 자리다
            var columnBases = new List<Vector3>();
            var columnTops = new List<float>();
            foreach (PickupableItem item in zoneItems)
            {
                bool known = false;
                for (int c = 0; c < columnBases.Count; c++)
                {
                    if (IsSameColumn(columnBases[c], item.transform.position))
                    {
                        known = true;
                        break;
                    }
                }
                if (!known)
                {
                    columnBases.Add(item.transform.position);
                    columnTops.Add(item.transform.position.y);
                }
            }

            // 5개씩 잘라 실물 조각 그대로 묶음을 만들고, 줄을 순환하며 바닥부터 쌓는다 (마지막은 나머지 수)
            int unitIndex = 0;
            for (int bundleIndex = 0; unitIndex < zoneItems.Count; bundleIndex++)
            {
                int size = Mathf.Min(BUNDLE_SIZE, zoneItems.Count - unitIndex);
                var pieces = new List<GameObject>();
                for (int i = 0; i < size; i++)
                {
                    pieces.Add(zoneItems[unitIndex + i].gameObject);
                }
                unitIndex += size;

                int column = bundleIndex % columnBases.Count;
                Vector3 anchor = new Vector3(columnBases[column].x, columnTops[column], columnBases[column].z);

                float topY;
                PickupableItem bundle = CreateBundle(anchor, pieces, out topY);
                columnTops[column] = topY;
                _anchorPositions.Add(anchor);
                _anchorRotations.Add(Quaternion.identity);
                _occupants.Add(bundle);
            }
        }

        /// <summary>
        /// 조각들을 지정 자리에 세로로 쌓아 하나의 묶음 아이템으로 만든다 — 썰린 치즈 묶음과 동일
        /// 규약(UnitCount = 조각 수, 묶음 루트가 유일한 조준/줍기 대상). F 되돌려놓기로 복귀 가능.
        /// </summary>
        private PickupableItem CreateBundle(Vector3 anchor, List<GameObject> pieces, out float topY)
        {
            GameObject root = new GameObject(pieces[0].name); // 이름 유지 — 재료통 접두사 매칭 규약의 기준
            root.transform.position = anchor;
            root.transform.SetParent(_shelf);

            var unitVisuals = new List<GameObject>();
            topY = anchor.y;
            foreach (GameObject piece in pieces)
            {
                PickupableItem pieceItem = piece.GetComponent<PickupableItem>();
                if (pieceItem != null)
                {
                    Destroy(pieceItem); // 낱개 컴포넌트 제거 — 조준 레이가 항상 묶음 루트로 해석되게 한다
                }
                piece.transform.SetParent(root.transform);
                topY = AlignOnStack(piece, anchor, topY);
                unitVisuals.Add(piece);
            }

            PickupableItem bundle = root.AddComponent<PickupableItem>();
            bundle.IsStackable = true; // 가공 산출 묶음과 동일 규약
            bundle.SetAsBundle(unitVisuals);
            bundle.SetOrigin(anchor, Quaternion.identity, _shelf);
            return bundle;
        }

        /// <summary>아이템의 수평 중심을 자리에, 밑면을 baseY에 맞춘다 (바운드 기준). 꼭대기 y를 반환.</summary>
        private static float AlignOnStack(GameObject item, Vector3 anchor, float baseY)
        {
            item.transform.rotation = Quaternion.identity;
            Renderer itemRenderer = item.GetComponentInChildren<Renderer>();
            if (itemRenderer == null)
            {
                item.transform.position = new Vector3(anchor.x, baseY, anchor.z);
                return baseY + 0.05f; // 렌더러가 없으면 높이를 알 수 없다 — 고정 간격 폴백
            }

            // 피벗-바운드중심 편차를 반영해, 바운드 중심이 자리(anchor) 위에 오도록 수평 이동한다
            Vector3 boundsOffset = itemRenderer.bounds.center - item.transform.position;
            item.transform.position = new Vector3(
                anchor.x - boundsOffset.x, item.transform.position.y, anchor.z - boundsOffset.z);
            item.transform.position += Vector3.up * (baseY + BUNDLE_STACK_GAP - itemRenderer.bounds.min.y);
            return itemRenderer.bounds.max.y + BUNDLE_STACK_GAP;
        }

        /// <summary>
        /// 묶음 칸 입고: 선반 위 부분 묶음(5개 미만) 위에 조각부터 채우고, 남으면 빈 자리(낮은 곳부터)에
        /// 새 묶음을 만든다. 실제 입고된 낱개 수를 반환.
        /// </summary>
        private int AddBundleStock(int count)
        {
            int remaining = count;

            // ① 부분 묶음 채우기 — 5개 미만으로 남은 묶음(부분 소진 후 반납분 등)부터 채운다
            for (int i = 0; i < _occupants.Count && remaining > 0; i++)
            {
                if (!IsOnShelf(_occupants[i]))
                {
                    continue;
                }
                while (_occupants[i].UnitCount < BUNDLE_SIZE && remaining > 0)
                {
                    AddPieceToBundle(_occupants[i]);
                    remaining--;
                }
            }

            // ② 빈 자리에 새 묶음 생성 (원본 복제 조각으로)
            for (int i = 0; i < _occupants.Count && remaining > 0; i++)
            {
                if (_occupants[i] != null && IsOnShelf(_occupants[i]))
                {
                    continue;
                }

                int size = Mathf.Min(BUNDLE_SIZE, remaining);
                var pieces = new List<GameObject>();
                for (int p = 0; p < size; p++)
                {
                    GameObject piece = Instantiate(_template, _anchorPositions[i], Quaternion.identity, _shelf);
                    piece.name = _template.name;
                    piece.SetActive(true);
                    pieces.Add(piece);
                }

                float topY;
                _occupants[i] = CreateBundle(_anchorPositions[i], pieces, out topY);
                remaining -= size;
            }
            return count - remaining;
        }

        /// <summary>부분 묶음 맨 위에 원본 복제 조각 하나를 더 쌓는다.</summary>
        private void AddPieceToBundle(PickupableItem bundle)
        {
            // 새 조각을 만들기 전에 현재 묶음 꼭대기 높이를 먼저 잰다
            float topY = bundle.transform.position.y;
            foreach (Renderer pieceRenderer in bundle.GetComponentsInChildren<Renderer>())
            {
                topY = Mathf.Max(topY, pieceRenderer.bounds.max.y + BUNDLE_STACK_GAP);
            }

            GameObject piece = Instantiate(_template, bundle.transform.position, Quaternion.identity, bundle.transform);
            piece.name = _template.name;
            piece.SetActive(true);
            PickupableItem pieceItem = piece.GetComponent<PickupableItem>();
            if (pieceItem != null)
            {
                Destroy(pieceItem);
            }
            AlignOnStack(piece, bundle.transform.position, topY);
            bundle.AddUnit(piece);
        }

        /// <summary>아이템이 아직 선반 위 자기 자리에 있는 상태인지 판정한다.</summary>
        private bool IsOnShelf(PickupableItem item)
        {
            return item != null && item.gameObject.activeInHierarchy && item.transform.parent == _shelf;
        }

        /// <summary>
        /// 아이템이 이 칸의 재고인지 판정한다 — 이 라벨이 같은 선반의 라벨 중 가장 가깝고,
        /// 라벨과의 y 거리가 허용 범위 안이어야 한다. (층 경계에 걸친 아이템도 정확히 배정된다)
        /// 한 층을 좌우로 나눠 쓰는 경우(쿠키/브라우니)는 y가 같으므로 가로 거리로 한 번 더 가른다.
        /// </summary>
        private bool IsInZone(Transform itemTransform)
        {
            float myDistance = Mathf.Abs(itemTransform.localPosition.y - transform.localPosition.y);
            if (myDistance > MAX_LABEL_DISTANCE)
            {
                return false;
            }

            for (int i = 0; i < _siblingLabelPositions.Count; i++)
            {
                float siblingDistance = Mathf.Abs(itemTransform.localPosition.y - _siblingLabelPositions[i].y);

                // 다른 층 라벨이 더 가까우면 그 층의 재고다
                if (siblingDistance < myDistance - SAME_LEVEL_EPSILON)
                {
                    return false;
                }

                // 같은 층에 라벨이 둘 이상 — 가로로 더 가까운 라벨이 그 재고를 가져간다
                if (Mathf.Abs(siblingDistance - myDistance) <= SAME_LEVEL_EPSILON &&
                    Mathf.Abs(itemTransform.localPosition.x - _siblingLabelPositions[i].x) <
                    Mathf.Abs(itemTransform.localPosition.x - transform.localPosition.x))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
