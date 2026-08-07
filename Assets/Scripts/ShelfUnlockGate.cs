using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 선반 뼈대(구조물)를 지정 일차 전까지 창고에서 감추는 컴포넌트.
    /// 층별 재고·라벨·신청 목록 노출은 각 칸(ShelfSlot)이 자기 해금일로 처리하므로,
    /// 이 컴포넌트는 "선반이라는 구조물이 창고에 생기는 시점"만 책임진다 (SRP).
    ///
    /// GameObject 자체를 끄지 않고 렌더러/콜라이더만 끄는 이유:
    /// 오브젝트가 꺼져 있으면 자식 ShelfSlot의 Start가 돌지 않아 재고 자리표(앵커)를
    /// 기억하지 못한다. 켜 둔 채 보이지만 않게 해야 해금 순간 원래 배치 그대로 나타난다.
    /// </summary>
    public class ShelfUnlockGate : MonoBehaviour
    {
        [Tooltip("이 선반이 창고에 생기는 일차 — 보통 담긴 재료 중 가장 빠른 해금일 (1 = 처음부터)")]
        [SerializeField] private int _unlockDay = 5;

        private const float CHECK_INTERVAL = 0.5f; // ShelfSlot 재스캔과 같은 주기 — 세이브 복원 순서에 흔들리지 않게 한다

        // 뼈대 자체의 렌더러/콜라이더만 다룬다 (자식 재고는 ShelfSlot 몫이라 GetComponents로 한정)
        private Renderer[] _renderers;
        private Collider[] _colliders;
        private float _checkTimer;
        private bool _revealed = true;

        private void Start()
        {
            _renderers = GetComponents<Renderer>();
            _colliders = GetComponents<Collider>();
            ApplyUnlockState();
        }

        private void Update()
        {
            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f)
            {
                return;
            }
            _checkTimer = CHECK_INTERVAL;
            ApplyUnlockState();
        }

        /// <summary>해금 일차에 맞춰 뼈대의 표시/충돌을 켜고 끈다.</summary>
        private void ApplyUnlockState()
        {
            // 시간 시스템이 없는 씬에서는 항상 공개 — 기존 동작을 그대로 유지한다
            bool unlocked = _unlockDay <= 1 ||
                            Gameplay.TimeManager.Instance == null ||
                            Gameplay.TimeManager.Instance.Day >= _unlockDay;
            if (unlocked == _revealed)
            {
                return;
            }
            _revealed = unlocked;

            foreach (Renderer shelfRenderer in _renderers)
            {
                shelfRenderer.enabled = unlocked;
            }
            foreach (Collider shelfCollider in _colliders)
            {
                shelfCollider.enabled = unlocked;
            }
        }
    }
}
