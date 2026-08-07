using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 구매 시 플레이어가 고른 색이 적용된 가구임을 표시하는 데이터 마커.
    /// 방 세이브(RoomDecor)가 이 값을 저장/복원한다. 실제 색 적용은 RoomDecor.ApplyItemTint.
    /// </summary>
    public class ItemTint : MonoBehaviour
    {
        public Color Value = Color.white;
    }
}
