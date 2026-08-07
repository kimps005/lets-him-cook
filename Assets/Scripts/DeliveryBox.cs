using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 아침에 가게 앞에 배달되는 택배 상자.
    /// 조준-F로 집어 들고(줍기는 Player_ItemPickup 규약), 들고 창고(선반 근처)로 가서
    /// F를 누르면 신청했던 재료가 각 선반 칸(ShelfSlot)에 입고되고 상자는 사라진다.
    /// (SupplyKiosk가 상자 생성 시 Initialize로 내용물 — 재료명별 수량 — 을 주입한다)
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F(줍기)를 먼저 처리한 뒤 동작한다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class DeliveryBox : MonoBehaviour
    {
        private const KeyCode INTERACT_KEY = KeyCode.F;
        private const float UNLOAD_RANGE = 6f; // 입고 대상 선반 칸과 이 거리(수평) 안이면 "창고에 왔다"고 판정

        private Dictionary<string, int> _contents; // 재료명 → 수량
        private Player_ItemPickup _itemPickup;
        private PickupableItem _pickupable;

        /// <summary>상자에 담긴 재료 내역(재료명별 수량)을 주입한다 (생성 직후 1회).</summary>
        public void Initialize(Dictionary<string, int> contents)
        {
            _contents = contents;
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();

            // 조준-F로 집어 들 수 있게 한다 — 줍기 자체는 Player_ItemPickup이 처리한다
            _pickupable = GetComponent<PickupableItem>();
            if (_pickupable == null)
            {
                _pickupable = gameObject.AddComponent<PickupableItem>();
            }
            _pickupable.IsStackable = false;
            _pickupable.OriginReturnEnabled = false; // 들고 있을 때의 F는 "창고 입고" 전용으로 쓴다
        }

        private void Update()
        {
            // 레시피 북이 펼쳐진 동안에는 F 상호작용을 받지 않는다
            if (_itemPickup == null || _contents == null || !Input.GetKeyDown(KeyBindings.ResolveInteract(INTERACT_KEY)) ||
                Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            // 상자를 손에 들고 있을 때만 반응한다 — 집기 전의 F는 Player_ItemPickup의 줍기가 담당
            if (!IsHeldByPlayer())
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 (스테이션 공통 가드)
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return;
            }

            if (IsNearStorage())
            {
                UnloadToShelves();
            }
            else
            {
                Debug.Log("[DeliveryBox] 창고(선반) 근처로 가져가서 F를 누르면 입고됩니다");
            }
        }

        /// <summary>플레이어가 지금 이 상자를 손에 들고 있는지 판정한다.</summary>
        private bool IsHeldByPlayer()
        {
            return _itemPickup.IsHoldingItem &&
                   _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex) == _pickupable;
        }

        /// <summary>입고 대상 재료의 선반 칸 중 하나와 충분히 가까운지(창고에 왔는지) 판정한다.</summary>
        private bool IsNearStorage()
        {
            foreach (ShelfSlot slot in ShelfSlot.All)
            {
                if (!_contents.ContainsKey(slot.IngredientName))
                {
                    continue;
                }

                Vector3 delta = slot.transform.position - _itemPickup.transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude <= UNLOAD_RANGE * UNLOAD_RANGE)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>입고: 내용물을 선반 칸들에 채우고 상자를 정리한다. 칸이 가득 차 못 들어간 초과분은 버려진다.</summary>
        private void UnloadToShelves()
        {
            var summary = new StringBuilder();
            foreach (KeyValuePair<string, int> entry in _contents)
            {
                int added = ShelfSlot.AddToSlots(entry.Key, entry.Value);
                summary.Append($"{entry.Key} +{added}  ");
            }

            Debug.Log($"[DeliveryBox] 택배 입고 완료: {summary}");
            _itemPickup.TakeHeldItem(); // 손/인벤토리에서 소유권을 회수한 뒤 정리한다
            Destroy(gameObject);
        }
    }
}
