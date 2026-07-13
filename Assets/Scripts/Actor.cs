using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 상호작용 행위자(플레이어/AI 직원) 추상화.
    /// 스테이션·InteractionSystem의 공용 함수는 "누가 하는지"를 이 타입으로 받으므로,
    /// 함수 내부에서 플레이어를 직접 참조하지 않고도 플레이어와 AI가 같은 로직을 공유한다.
    /// </summary>
    public abstract class Actor : MonoBehaviour
    {
        /// <summary>지금 손에 아이템을 들고 있는지 여부.</summary>
        public abstract bool IsHoldingItem { get; }

        /// <summary>현재 손에 든 아이템. 없으면 null.</summary>
        public abstract PickupableItem HeldItem { get; }

        /// <summary>
        /// 손에 든 아이템의 소유권을 꺼내 넘긴다(반환값). 들고 있지 않으면 null.
        /// 콜라이더는 줍기 시점에 꺼진 상태가 유지된다 — 받는 쪽(스테이션)이 필요 시 되살린다.
        /// </summary>
        public abstract PickupableItem TakeHeldItem();

        /// <summary>
        /// 아이템을 이 행위자의 손에 들려준다. 받을 수 없으면(손/인벤토리 가득) false —
        /// 호출자가 아이템을 정리(원위치/파괴)해야 한다.
        /// </summary>
        public abstract bool TryReceiveItem(PickupableItem item);
    }
}
