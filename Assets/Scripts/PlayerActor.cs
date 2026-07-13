using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어를 상호작용 행위자(Actor)로 노출하는 어댑터.
    /// 인벤토리(5칸)를 가진 Player_ItemPickup의 공개 API에 위임만 하고 자체 로직은 갖지 않는다.
    /// </summary>
    [RequireComponent(typeof(Player_ItemPickup))]
    public class PlayerActor : Actor
    {
        private Player_ItemPickup _pickup;

        private void Awake()
        {
            _pickup = GetComponent<Player_ItemPickup>();
        }

        public override bool IsHoldingItem => _pickup.IsHoldingItem;

        public override PickupableItem HeldItem => _pickup.GetItemInSlot(_pickup.HeldSlotIndex);

        public override PickupableItem TakeHeldItem() => _pickup.TakeHeldItem();

        public override bool TryReceiveItem(PickupableItem item) => _pickup.TryGiveItem(item);

        /// <summary>
        /// 스테이션들이 플레이어 어댑터를 얻는 헬퍼 — 씬에 미부착이어도 자동 부착해
        /// 구버전 씬(Player.unity 등)에서도 플레이어 상호작용이 끊기지 않게 한다.
        /// </summary>
        public static Actor GetOrAttach(Player_ItemPickup pickup)
        {
            if (pickup == null)
            {
                return null;
            }

            Actor actor = pickup.GetComponent<Actor>();
            return actor != null ? actor : pickup.gameObject.AddComponent<PlayerActor>();
        }
    }
}
