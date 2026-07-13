using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// AI 직원을 상호작용 행위자(Actor)로 노출하는 어댑터.
    /// AI는 계산 단순화를 위해 인벤토리 없이 한 손에 하나만 든다 — AI_Movement의 손 API에 위임한다.
    /// </summary>
    [RequireComponent(typeof(AI_Movement))]
    public class AIActor : Actor
    {
        private AI_Movement _movement;

        private void Awake()
        {
            _movement = GetComponent<AI_Movement>();
        }

        public override bool IsHoldingItem => _movement.IsHoldingItem;

        public override PickupableItem HeldItem => _movement.HeldItem;

        public override PickupableItem TakeHeldItem() => _movement.TakeHeldItem();

        public override bool TryReceiveItem(PickupableItem item) => _movement.TryReceiveItem(item);
    }
}
