using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 상호작용 대상 오브젝트에 고유 ID(snake_case)를 부여하는 마커.
    /// InteractionSystem의 FindObjectById가 이 정적 레지스트리에서 O(1)로 대상을 찾는다.
    /// 씬의 고정 설비(가공대·재료통·조립대·트레이 모음)에 부착한다 —
    /// 동적 아이템(패티/치즈 등)은 ID 대신 이름 접두사 카테고리로 찾으므로 부착하지 않는다.
    /// </summary>
    public class InteractableId : MonoBehaviour
    {
        [Tooltip("고유 ID (snake_case, 예: grill, cutting_board, bin_cheese_sliced)")]
        [SerializeField] private string _id;

        /// <summary>이 오브젝트의 고유 ID.</summary>
        public string Id => _id;

        // ID → 컴포넌트 정적 레지스트리 — 등록/해제는 활성 상태를 따라간다
        private static readonly Dictionary<string, InteractableId> REGISTRY = new Dictionary<string, InteractableId>();

        private void OnEnable()
        {
            if (string.IsNullOrEmpty(_id))
            {
                Debug.LogWarning("[InteractableId] ID가 비어 있어 등록하지 않습니다.", this);
                return;
            }

            // 방어적 검증: 중복 ID는 조회 결과를 비결정적으로 만들므로 경고하고 선점자를 유지한다
            if (REGISTRY.TryGetValue(_id, out InteractableId existing) && existing != null && existing != this)
            {
                Debug.LogWarning($"[InteractableId] 중복 ID '{_id}' — {existing.name}이(가) 이미 사용 중입니다.", this);
                return;
            }

            REGISTRY[_id] = this;
        }

        private void OnDisable()
        {
            if (!string.IsNullOrEmpty(_id) && REGISTRY.TryGetValue(_id, out InteractableId current) && current == this)
            {
                REGISTRY.Remove(_id);
            }
        }

        /// <summary>ID로 등록된 오브젝트를 찾는다. 없으면 null.</summary>
        public static InteractableId Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            REGISTRY.TryGetValue(id, out InteractableId found);
            return found;
        }
    }
}
