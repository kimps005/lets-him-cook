using System.Collections.Generic;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 배선대 관리 — 손님이 주문하면 배선대 슬롯에 차례대로
    /// "완제품 트레이"(트레이 + 완성된 음식)를 자동 생성한다 (요구사항 3).
    /// 본편과 달리 플레이어가 조리하지 않으므로, 주문 즉시 완제품이 나오는 구조다.
    /// TODO(통합 단계): 기존 ServingMat/TrayOrderTag와 연결해 번호표 표시 규약을 재사용한다.
    /// </summary>
    public class ServingCounterManager : MonoBehaviour
    {
        [Header("배선대 구성")]
        [Tooltip("트레이가 놓일 슬롯 위치들 — 왼쪽부터 차례대로 채워진다")]
        [SerializeField] private Transform[] _slots;

        [Tooltip("완제품 트레이 프리팹 (트레이 + 음식) — 통합 단계에서 메뉴별 프리팹으로 확장 예정")]
        [SerializeField] private GameObject _completedTrayPrefab;

        // 슬롯 인덱스 → 현재 놓인 트레이 (비어 있으면 미등록)
        private readonly Dictionary<int, GameObject> _occupied = new Dictionary<int, GameObject>();

        /// <summary>
        /// 주문 1건에 대한 완제품 트레이를 빈 슬롯에 생성한다 — 손님 주문 접수 시 호출.
        /// </summary>
        /// <param name="serveCase">OrderNumberManager가 생성한 배식 케이스 (번호·오류 여부)</param>
        /// <returns>생성 성공 여부 — 빈 슬롯이 없으면 false</returns>
        public bool SpawnCompletedTray(ServeCase serveCase)
        {
            // 방어: 슬롯/프리팹 미설정 상태를 조기에 알려준다
            if (_slots == null || _slots.Length == 0 || _completedTrayPrefab == null)
            {
                Debug.LogWarning("[ServingCounterManager] 슬롯 또는 트레이 프리팹이 설정되지 않았습니다.", this);
                return false;
            }

            int slotIndex = FindEmptySlot();
            if (slotIndex < 0)
            {
                Debug.LogWarning("[ServingCounterManager] 배선대가 가득 차서 트레이를 내보낼 수 없습니다.");
                return false;
            }

            Transform slot = _slots[slotIndex];
            GameObject tray = Instantiate(_completedTrayPrefab, slot.position, slot.rotation);
            _occupied[slotIndex] = tray;

            // TODO(통합 단계): tray에 TrayOrderTag를 붙이고 serveCase.displayedNumber를 표시,
            //                  serveCase.isWrongFood면 주문과 다른 음식 프리팹으로 교체
            return true;
        }

        /// <summary>플레이어가 트레이를 집어갔을 때 슬롯을 비운다 — 상호작용 로직이 호출.</summary>
        public void ReleaseSlot(GameObject tray)
        {
            foreach (var pair in _occupied)
            {
                if (pair.Value == tray)
                {
                    _occupied.Remove(pair.Key);
                    return;
                }
            }
        }

        /// <summary>왼쪽부터 첫 번째 빈 슬롯 인덱스를 찾는다. 없으면 -1.</summary>
        private int FindEmptySlot()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_occupied.ContainsKey(i) || _occupied[i] == null)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
