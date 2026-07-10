using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 대걸레 청소 상호작용 (기획서 §4: 플레이어가 직접 대걸레로 오염 제거).
    /// 대걸레를 손에 든 채 오염(Contamination) 근처에서 F를 꾹 누르면
    /// 오염이 점점 줄어들다가 제거된다. 도마 썰기(F 홀드)와 동일한 조작 규약이다.
    /// </summary>
    [RequireComponent(typeof(Player_ItemPickup))]
    public class Player_MopCleaning : MonoBehaviour
    {
        [Header("청소 설정")]
        [SerializeField] private KeyCode _cleanKey = KeyCode.F;
        [SerializeField] private float _cleanRange = 1.5f;

        [Tooltip("F를 꾹 누르고 있어야 하는 시간(초)")]
        [SerializeField] private float _cleanHoldSeconds = 1f;

        [Tooltip("이 접두사로 시작하는 아이템을 들고 있어야 청소할 수 있다")]
        [SerializeField] private string _mopNamePrefix = "Mop";

        private Player_ItemPickup _itemPickup;
        private Gameplay.Contamination _target;
        private Vector3 _targetOriginalScale;
        private float _cleanTimer;

        private void Awake()
        {
            _itemPickup = GetComponent<Player_ItemPickup>();
        }

        private void Update()
        {
            // 대걸레를 들고 있지 않으면 청소 불가 — 진행 중이던 오염은 원상 복구한다
            if (!IsHoldingMop())
            {
                ResetProgress();
                return;
            }

            Gameplay.Contamination nearest = FindNearestContamination();
            if (nearest == null)
            {
                ResetProgress();
                return;
            }

            // 청소 대상이 바뀌면 진행도를 리셋한다 (이전 대상 크기 복구 포함)
            if (nearest != _target)
            {
                ResetProgress();
                _target = nearest;
                _targetOriginalScale = nearest.transform.localScale;
            }

            if (!Input.GetKey(_cleanKey))
            {
                // 키를 뗐으면 진행도만 리셋하고 대상 추적은 유지한다
                _cleanTimer = 0f;
                _target.transform.localScale = _targetOriginalScale;
                return;
            }

            // F 홀드 진행: 닦이는 연출로 오염을 점점 축소한다
            _cleanTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(_cleanTimer / _cleanHoldSeconds);
            _target.transform.localScale = _targetOriginalScale * (1f - progress * 0.8f);

            if (_cleanTimer >= _cleanHoldSeconds)
            {
                FinishCleaning(_target);
            }
        }

        /// <summary>손에 든 아이템이 대걸레인지 판정한다.</summary>
        private bool IsHoldingMop()
        {
            if (_itemPickup == null || !_itemPickup.IsHoldingItem)
            {
                return false;
            }

            PickupableItem held = _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex);
            return held != null && held.name.StartsWith(_mopNamePrefix);
        }

        /// <summary>청소 범위 내 최근접 오염을 찾는다. 오염 수가 적으므로 선형 탐색 O(n)으로 충분하다.</summary>
        private Gameplay.Contamination FindNearestContamination()
        {
            Gameplay.Contamination nearest = null;
            float nearestSqrDistance = _cleanRange * _cleanRange;

            for (int i = 0; i < Gameplay.Contamination.Active.Count; i++)
            {
                Gameplay.Contamination candidate = Gameplay.Contamination.Active[i];
                if (candidate == null)
                {
                    continue;
                }

                Vector3 delta = candidate.transform.position - transform.position;
                delta.y = 0f; // 바닥 오염이므로 수평 거리로만 판정한다
                if (delta.sqrMagnitude <= nearestSqrDistance)
                {
                    nearestSqrDistance = delta.sqrMagnitude;
                    nearest = candidate;
                }
            }

            return nearest;
        }

        /// <summary>청소 완료: 오염을 제거하고 진행 상태를 초기화한다.</summary>
        private void FinishCleaning(Gameplay.Contamination target)
        {
            Debug.Log($"[Player_MopCleaning] 오염 제거: {target.name}");
            Destroy(target.gameObject);
            _target = null;
            _cleanTimer = 0f;
        }

        /// <summary>진행도를 리셋하고, 축소 중이던 오염이 있으면 원래 크기로 복구한다.</summary>
        private void ResetProgress()
        {
            if (_target != null)
            {
                _target.transform.localScale = _targetOriginalScale;
            }
            _target = null;
            _cleanTimer = 0f;
        }
    }
}
