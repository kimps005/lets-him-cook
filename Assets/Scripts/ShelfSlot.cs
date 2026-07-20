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
        private const float RESCAN_INTERVAL = 0.5f;   // 들려나간/돌아온 아이템 동기화 주기
        private const float ANCHOR_MATCH_RADIUS = 0.2f; // 돌아온 아이템을 자리에 다시 연결하는 허용 거리
        private const float COLUMN_MATCH_RADIUS = 0.25f; // 같은 세로줄(스택) 판정 수평 거리 (줄 간격 0.6의 절반 이하)

        // 낱개 원가($) — 밸런스 문서 §2 (묶음 5개 가격 ÷ 5). 감자·음료는 정가 $5의 마진 90% 역산($0.5)
        private static readonly Dictionary<string, float> UNIT_COSTS = new Dictionary<string, float>
        {
            { "밑 빵", 0.1f }, { "윗 빵", 0.1f },
            { "패티", 0.4f }, { "치즈", 0.4f }, { "생베이컨", 0.4f },
            { "양상추", 0.2f }, { "토마토", 0.2f }, { "양파", 0.2f }, { "피클", 0.2f },
            { "감자", 0.5f }, { "음료", 0.5f },
        };

        private static readonly List<ShelfSlot> _allSlots = new List<ShelfSlot>();

        /// <summary>씬의 모든 선반 칸. 키오스크(신청 집계)와 택배(입고)가 사용한다.</summary>
        public static IReadOnlyList<ShelfSlot> All => _allSlots;

        /// <summary>이 칸의 재료 이름 (예: "ShelfLabel_2_감자" → 감자).</summary>
        public string IngredientName { get; private set; }

        /// <summary>현재 자리에 남아 있는 재고 수.</summary>
        public int Count
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _occupants.Count; i++)
                {
                    if (IsOnShelf(_occupants[i]))
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        /// <summary>칸의 최대 보관 수 = 씬에 원래 배치돼 있던 자리 수.</summary>
        public int MaxCount => _anchorPositions.Count;

        /// <summary>이 칸 재료의 낱개 원가($).</summary>
        public float UnitCost => GetUnitCost(IngredientName);

        private Transform _shelf; // 부모 선반 (아이템들의 부모)
        // 자리표: 씬에 원래 놓여 있던 위치/회전 (월드 y 오름차순 — 낮은 자리부터 채우고, 높은 자리부터 꺼낸다)
        private readonly List<Vector3> _anchorPositions = new List<Vector3>();
        private readonly List<Quaternion> _anchorRotations = new List<Quaternion>();
        private readonly List<PickupableItem> _occupants = new List<PickupableItem>(); // 자리표와 1:1, 빈 자리는 null
        private GameObject _template; // 입고 시 복제할 원본 (비활성으로 보관)
        private readonly List<float> _siblingLabelYs = new List<float>(); // 같은 선반의 다른 층 라벨 y (최근접 층 판정용)
        private float _rescanTimer;

        /// <summary>재료명으로 낱개 원가를 조회한다. 미등록 재료는 $0.2 폴백.</summary>
        public static float GetUnitCost(string ingredientName)
        {
            return UNIT_COSTS.TryGetValue(ingredientName, out float cost) ? cost : 0.2f;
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
                    _siblingLabelYs.Add(sibling.localPosition.y);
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
            foreach (PickupableItem item in zoneItems)
            {
                _anchorPositions.Add(item.transform.position);
                _anchorRotations.Add(item.transform.rotation);
                _occupants.Add(item);
            }

            _template = Instantiate(zoneItems[0].gameObject, _shelf);
            _template.name = zoneItems[0].name;
            _template.SetActive(false);
        }

        private void Update()
        {
            _rescanTimer -= Time.deltaTime;
            if (_rescanTimer > 0f)
            {
                return;
            }
            _rescanTimer = RESCAN_INTERVAL;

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

        /// <summary>택배 입고: 비어 있는 자리(낮은 곳부터)에 원본을 복제해 채운다. 실제 입고된 수를 반환.</summary>
        public int AddStock(int count)
        {
            if (_template == null)
            {
                return 0;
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

        /// <summary>아이템이 아직 선반 위 자기 자리에 있는 상태인지 판정한다.</summary>
        private bool IsOnShelf(PickupableItem item)
        {
            return item != null && item.gameObject.activeInHierarchy && item.transform.parent == _shelf;
        }

        /// <summary>
        /// 아이템이 이 칸(층)의 재고인지 판정한다 — 이 라벨이 같은 선반의 라벨 중 가장 가깝고,
        /// 라벨과의 y 거리가 허용 범위 안이어야 한다. (층 경계에 걸친 아이템도 정확히 배정된다)
        /// </summary>
        private bool IsInZone(Transform itemTransform)
        {
            float myDistance = Mathf.Abs(itemTransform.localPosition.y - transform.localPosition.y);
            if (myDistance > MAX_LABEL_DISTANCE)
            {
                return false;
            }

            // 다른 층 라벨이 더 가까우면 그 층의 재고다
            for (int i = 0; i < _siblingLabelYs.Count; i++)
            {
                if (Mathf.Abs(itemTransform.localPosition.y - _siblingLabelYs[i]) < myDistance)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
