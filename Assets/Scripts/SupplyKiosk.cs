using System.Collections.Generic;
using Gameplay;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 재료 신청 키오스크 (카운터 옆 단말기).
    /// 조준-F로 신청 UI(SupplyOrderUI)를 열어 재료별 수량을 정해 확정하면,
    /// 다음날 아침(TimeManager.DayStarted) 가게 앞에 택배 상자(DeliveryBox)로 배달된다.
    /// 마감 후 아직 신청하지 않았다면 단말기가 깜빡여(BlinkHighlight) 다음 할 일을 알린다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작한다. (스테이션 공통 규약)
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(SupplyOrderUI))]
    public class SupplyKiosk : MonoBehaviour
    {
        /// <summary>씬의 키오스크 (마감 안내 문구가 신청 여부를 조회한다). 여러 대를 두는 설계가 아니다.</summary>
        public static SupplyKiosk Instance { get; private set; }

        // 마감 후 안내용 깜빡임 색 — 다른 튜토리얼 강조와 같은 노란색으로 통일한다
        private static readonly Color BLINK_COLOR = new Color(1f, 0.85f, 0.25f);

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2.5f;
        [SerializeField] private float _aimRayDistance = 8f;

        [Header("배달 설정")]
        [Tooltip("다음날 아침 가게 앞에 생성할 택배 상자 프리팹")]
        [SerializeField] private GameObject _deliveryBoxPrefab;

        [Tooltip("택배 상자가 놓일 지점 (가게 앞)")]
        [SerializeField] private Transform _deliveryPoint;

        private Player_ItemPickup _itemPickup;
        private UnityEngine.Camera _camera;
        private SupplyOrderUI _orderUi;

        // 확정된 신청 내역 (재료명 → 수량) — 다음날 아침 배달로 소진된다
        private readonly Dictionary<string, int> _pendingOrder = new Dictionary<string, int>();
        private float _paidTotal; // 현재 신청 내역에 대해 이미 결제된 금액 — 재확정 시 차액만 청구/환불한다
        private bool _isBlinking;  // 깜빡임 상태 — 매 프레임 Apply/Remove를 반복하지 않기 위한 캐시

        /// <summary>내일 배달될 신청 내역이 있는지 — 마감 후 안내 문구/깜빡임의 종료 조건이다.</summary>
        public bool HasPendingOrder => _pendingOrder.Count > 0;

        /// <summary>재료 신청 태블릿이 열려 있는지 — 뒤쪽 안내 UI를 숨기는 조건으로 사용한다.</summary>
        public bool IsOrderUiOpen => _orderUi != null && _orderUi.IsOpen;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
            _orderUi = GetComponent<SupplyOrderUI>();

            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += DeliverPendingOrder;
            }

            // 방어적 검증: 배달 설정이 없으면 신청해도 배달이 불가능하므로 경고한다
            if (_deliveryBoxPrefab == null || _deliveryPoint == null)
            {
                Debug.LogWarning("[SupplyKiosk] 배달 프리팹/지점이 비어 있습니다 — 신청은 되지만 배달이 생략됩니다.", this);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= DeliverPendingOrder;
            }
        }

        private void Update()
        {
            UpdateBlink();

            if (_orderUi.IsOpen)
            {
                // 열려 있는 동안 F/ESC로 닫기 (확정 없이 닫으면 신청 내역은 바뀌지 않는다)
                if (Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Input.GetKeyDown(KeyCode.Escape))
                {
                    _orderUi.Close();
                }
                return;
            }

            // 레시피 북이 펼쳐진 동안에는 F로 신청 창을 열지 않는다.
            // (위쪽 닫기 분기는 그대로 둔다 — 창이 떠 있는 상태를 되돌릴 길은 항상 열어 둔다)
            if (!Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || _itemPickup == null || RecipeBookUI.IsBookOpen)
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 (스테이션 공통 가드)
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return;
            }

            if (IsPlayerInRange() && IsAimedAt())
            {
                OpenOrderUi();
            }
        }

        /// <summary>
        /// 마감 후 아직 신청하지 않았으면 단말기를 깜빡여 다음 할 일을 알린다.
        /// 신청 창이 열려 있는 동안에는 이미 눈길이 여기 있으므로 끈다.
        /// 상태가 바뀔 때만 강조를 붙였다 떼어 매 프레임 재질 인스턴스가 생기지 않게 한다.
        /// </summary>
        private void UpdateBlink()
        {
            bool shouldBlink = TimeManager.Instance != null
                               && TimeManager.Instance.Phase == DayPhase.Closed
                               && !HasPendingOrder
                               && !_orderUi.IsOpen;

            if (shouldBlink == _isBlinking)
            {
                return;
            }

            _isBlinking = shouldBlink;
            if (shouldBlink)
            {
                BlinkHighlight.Apply(gameObject, BLINK_COLOR);
            }
            else
            {
                BlinkHighlight.Remove(gameObject);
            }
        }

        /// <summary>창고 선반 칸(ShelfSlot)들을 재료명으로 집계해 신청 UI를 연다.</summary>
        private void OpenOrderUi()
        {
            var rowsByName = new Dictionary<string, SupplyOrderUI.RowInfo>();
            foreach (ShelfSlot slot in ShelfSlot.All)
            {
                if (!rowsByName.TryGetValue(slot.IngredientName, out SupplyOrderUI.RowInfo row))
                {
                    row = new SupplyOrderUI.RowInfo { Name = slot.IngredientName, UnitCost = slot.UnitCost };
                    rowsByName[slot.IngredientName] = row;
                }
                row.Stock += slot.Count;
                row.MaxCount += slot.MaxCount;
            }

            if (rowsByName.Count == 0)
            {
                Debug.LogWarning("[SupplyKiosk] 창고 선반 칸(ShelfSlot)이 씬에 없어 신청 UI를 열 수 없습니다.", this);
                return;
            }

            var rows = new List<SupplyOrderUI.RowInfo>(rowsByName.Values);
            rows.Sort((a, b) => string.Compare(a.Name, b.Name, System.StringComparison.Ordinal));
            _orderUi.Open(rows, _pendingOrder, HandleOrderConfirmed, _paidTotal);
        }

        /// <summary>
        /// 확정된 신청 내역을 결제하고 저장한다 — 다음날 아침 배달된다.
        /// 재확정이면 기결제액과의 차액만 청구(부족 시 false)하거나 환불한다.
        /// </summary>
        private bool HandleOrderConfirmed(Dictionary<string, int> order)
        {
            // 재료비 합계 계산 (밸런스 문서 §2: 낱개 원가 × 수량)
            float newTotal = 0f;
            int count = 0;
            foreach (KeyValuePair<string, int> entry in order)
            {
                if (entry.Value > 0)
                {
                    newTotal += entry.Value * ShelfSlot.GetUnitCost(entry.Key);
                    count += entry.Value;
                }
            }

            // 결제: 늘어난 만큼만 청구, 줄었으면 환불 — 잔액이 부족하면 신청 자체를 취소한다
            float delta = newTotal - _paidTotal;
            if (delta > 0f && !MoneyManager.TrySpend(delta))
            {
                Debug.Log($"[SupplyKiosk] 잔액 부족 — 추가 결제 ${delta:0.##} 필요 (보유 ${MoneyManager.Balance:0.##})");
                return false;
            }
            if (delta < 0f)
            {
                MoneyManager.Add(-delta); // 수량을 줄인 만큼 환불
            }
            _paidTotal = newTotal;

            _pendingOrder.Clear();
            foreach (KeyValuePair<string, int> entry in order)
            {
                if (entry.Value > 0)
                {
                    _pendingOrder[entry.Key] = entry.Value;
                }
            }
            Debug.Log($"[SupplyKiosk] 재료 신청 확정: {_pendingOrder.Count}종 {count}개, 결제 ${newTotal:0.##} — 내일 아침 배달");
            return true;
        }

        /// <summary>새 아침(DayStarted): 신청 내역이 있으면 가게 앞에 택배 상자를 놓는다.</summary>
        private void DeliverPendingOrder()
        {
            if (_pendingOrder.Count == 0 || _deliveryBoxPrefab == null || _deliveryPoint == null)
            {
                return;
            }

            GameObject boxGo = Instantiate(_deliveryBoxPrefab, _deliveryPoint.position, _deliveryPoint.rotation);
            boxGo.name = "DeliveryBox";
            if (boxGo.GetComponentInChildren<Collider>() == null)
            {
                boxGo.AddComponent<BoxCollider>(); // 조준(F 개봉) 대상이 되도록 보장
            }

            DeliveryBox box = boxGo.AddComponent<DeliveryBox>();
            box.Initialize(new Dictionary<string, int>(_pendingOrder));
            _pendingOrder.Clear();
            _paidTotal = 0f; // 결제분이 배달로 소진됐다 — 다음 신청은 0부터 다시 계산
            Debug.Log("[SupplyKiosk] 택배 도착 — 가게 앞 상자를 확인하세요");
        }

        /// <summary>화면 중앙 레이가 이 키오스크에 닿는지 판정한다.</summary>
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

        /// <summary>플레이어가 상호작용 범위(수평) 안에 있는지 판정한다.</summary>
        private bool IsPlayerInRange()
        {
            Vector3 delta = _itemPickup.transform.position - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= _interactRange * _interactRange;
        }
    }
}
