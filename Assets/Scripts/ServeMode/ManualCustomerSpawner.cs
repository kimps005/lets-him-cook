using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 수동 손님 생성기 — 자동 스폰 없이 Canvas_Operator의 '손님 생성' 버튼으로만
    /// 손님을 생성한다 (요구사항 2). 기존 자동 스포너(Gameplay.CustomerSpawner)와 별개 클래스.
    /// TODO(통합 단계): 기존 Customer 프리팹/입장 동선(입구→자리 배정)과 연결한다.
    /// </summary>
    public class ManualCustomerSpawner : MonoBehaviour
    {
        [Header("생성 설정")]
        [Tooltip("생성할 손님 프리팹 — 기존 게임의 Customer 프리팹을 그대로 연결한다")]
        [SerializeField] private GameObject _customerPrefab;

        [Tooltip("손님이 생성되는 위치 (매장 입구) — 비워두면 이 오브젝트 위치 사용")]
        [SerializeField] private Transform _spawnPoint;

        /// <summary>
        /// 손님 1명을 생성한다 — '손님 생성' 버튼이 호출.
        /// 마감 상태(18:00 이후)에는 생성하지 않는다.
        /// </summary>
        public void SpawnCustomer()
        {
            // 방어: 마감 시간에는 손님을 받지 않는다
            if (BusinessHoursManager.Instance != null && !BusinessHoursManager.Instance.IsOpen)
            {
                Debug.LogWarning("[ManualCustomerSpawner] 마감 상태라 손님을 생성하지 않습니다.");
                return;
            }

            // 방어: 프리팹 미연결 상태에서 눌러도 죽지 않고 원인을 알려준다
            if (_customerPrefab == null)
            {
                Debug.LogWarning("[ManualCustomerSpawner] 손님 프리팹이 연결되지 않았습니다. 인스펙터에서 연결하세요.", this);
                return;
            }

            Transform spawnAt = _spawnPoint != null ? _spawnPoint : transform;
            Instantiate(_customerPrefab, spawnAt.position, spawnAt.rotation);

            // TODO(통합 단계): 생성 직후 자리 배정·주문 접수 등 기존 Customer 흐름에 연결
        }
    }
}
