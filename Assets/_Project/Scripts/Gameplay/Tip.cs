using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 팁 생성 규칙 설정 (기획서 §5-⑥).
    /// 손님을 런타임에 AddComponent로 부착하는 구조라 직렬화 필드를 쓸 수 없으므로,
    /// 스포너가 이 설정을 들고 있다가 Initialize로 손님에게 주입한다.
    /// </summary>
    [System.Serializable]
    public class TipSettings
    {
        [Tooltip("쉬운 주문 팁 프리팹 (달러 낱장)")]
        public GameObject easyTipPrefab;

        [Tooltip("어려운 주문 팁 프리팹 (달러 뭉치)")]
        public GameObject hardTipPrefab;

        [Tooltip("레시피 재료 수가 이 값 이상이면 어려운 주문으로 판정한다")]
        public int hardOrderIngredientCount = 5;

        [Tooltip("팁이 수거되지 않았을 때 자동 소멸까지의 시간(초)")]
        public float lifetimeSeconds = 60f;

        [Tooltip("좌석에서 테이블 중심(팁 놓는 지점)까지의 수평 거리")]
        public float tableDistance = 0.7f;

        [Tooltip("테이블 상판 감지(레이캐스트) 실패 시 사용할 폴백 높이")]
        public float fallbackTableHeight = 0.8f;
    }

    /// <summary>
    /// 테이블 위에 놓인 팁 1개 (기획서 §5-⑥).
    /// 수거 전까지 좌석(테이블)을 사용 불가로 잠그며, 60초가 지나면 스스로 소멸한다.
    /// 플레이어가 F키로 주우면(PickupableItem이 손 뼈대에 부착되면) 수거로 판정한다.
    /// </summary>
    public class Tip : MonoBehaviour
    {
        private Seat _seat;
        private float _remainingSeconds = 60f;
        private bool _isResolved; // 수거 또는 소멸 처리가 끝났는지 (이중 해제 방지)

        /// <summary>손님이 팁을 생성한 직후 호출해 좌석 잠금과 소멸 타이머를 설정한다.</summary>
        public void Initialize(Seat seat, float lifetimeSeconds)
        {
            _seat = seat;
            _remainingSeconds = lifetimeSeconds;
        }

        private void Update()
        {
            if (_isResolved)
            {
                return;
            }

            // 수거되지 않은 팁은 일정 시간 후 소멸하고 테이블을 반납한다
            _remainingSeconds -= Time.deltaTime;
            if (_remainingSeconds <= 0f)
            {
                ReleaseSeat();
                Destroy(gameObject);
            }
        }

        // 플레이어 픽업 시스템(Player_ItemPickup)이 아이템을 손 뼈대의 자식으로 부착하는 것을
        // 수거 신호로 사용한다 — 부모가 생기면 팁이 회수된 것으로 판정한다.
        private void OnTransformParentChanged()
        {
            if (_isResolved || transform.parent == null)
            {
                return;
            }

            ReleaseSeat();
            Debug.Log($"[Tip] 팁 수거 완료: {name}");
            // 수거 후에는 일반 소지 아이템으로 동작해야 하므로 팁 로직(소멸 타이머)만 제거한다
            Destroy(this);
        }

        /// <summary>좌석의 팁 잠금을 해제한다. (수거/소멸 공통 처리)</summary>
        private void ReleaseSeat()
        {
            _isResolved = true;
            if (_seat != null)
            {
                _seat.ClearTip();
            }
        }
    }
}
