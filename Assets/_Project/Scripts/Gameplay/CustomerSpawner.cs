using System.Collections.Generic;
using Data;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 일정 간격으로 손님을 생성해 빈 좌석에 배정하고, 퇴장한 손님을 정리하는 스포너.
    /// 만석이면 해당 주기의 스폰은 건너뛴다.
    /// </summary>
    public class CustomerSpawner : MonoBehaviour
    {
        [Header("손님 구성")]
        [Tooltip("손님 외형으로 사용할 캐릭터 프리팹 목록 (랜덤 선택)")]
        [SerializeField] private GameObject[] _customerPrefabs;

        [Tooltip("손님이 주문할 수 있는 메뉴 목록")]
        [SerializeField] private MenuItemData[] _menuChoices;

        [Header("동선 지점")]
        [SerializeField] private Transform _spawnPoint;
        [SerializeField] private Transform _exitPoint;

        [Tooltip("정문 경유지 (길가→매장 안 순서). 비워두면 스폰 지점에서 좌석으로 직행한다")]
        [SerializeField] private Transform[] _doorWaypoints;

        [SerializeField] private Seat[] _seats;

        [Header("스폰 규칙")]
        [SerializeField] private float _spawnIntervalSeconds = 15f;
        [SerializeField] private float _firstSpawnDelaySeconds = 3f;

        private readonly List<Customer> _activeCustomers = new List<Customer>();
        private float _spawnTimer;

        private void Start()
        {
            // 방어적 검증: 필수 설정 누락은 스폰 자체가 불가능하므로 시작 시 한 번만 검사한다
            if (_customerPrefabs == null || _customerPrefabs.Length == 0 ||
                _menuChoices == null || _menuChoices.Length == 0 ||
                _spawnPoint == null || _exitPoint == null ||
                _seats == null || _seats.Length == 0)
            {
                Debug.LogError("[CustomerSpawner] 필수 설정(프리팹/메뉴/지점/좌석)이 비어 있습니다.", this);
                enabled = false;
                return;
            }

            _spawnTimer = _firstSpawnDelaySeconds;
        }

        private void Update()
        {
            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f)
            {
                return;
            }

            _spawnTimer = _spawnIntervalSeconds;
            TrySpawnCustomer();
        }

        private void TrySpawnCustomer()
        {
            Seat freeSeat = FindFreeSeat();
            if (freeSeat == null)
            {
                return; // 만석
            }

            freeSeat.Reserve();

            GameObject prefab = _customerPrefabs[Random.Range(0, _customerPrefabs.Length)];
            GameObject instance = Instantiate(prefab, _spawnPoint.position, _spawnPoint.rotation, transform);
            instance.name = $"Customer_{prefab.name}";

            // 외부 아트 에셋 프리팹 원본을 수정하지 않기 위해(팀 룰 4-2) Customer를 런타임에 부착한다
            Customer customer = instance.AddComponent<Customer>();
            customer.Initialize(freeSeat, _exitPoint, _menuChoices, HandleCustomerDespawn, _doorWaypoints);
            instance.AddComponent<CustomerAnimator>(); // 걷기/착석 프로시저럴 애니메이션
            instance.AddComponent<CustomerStatusUI>(); // 주문 말풍선 + 인내심 게이지
            _activeCustomers.Add(customer);
            Debug.Log($"[CustomerSpawner] 손님 입장: {instance.name} (현재 {_activeCustomers.Count}명)");
        }

        private Seat FindFreeSeat()
        {
            // 좌석 수가 적으므로 선형 탐색 O(n)으로 충분하다
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && !_seats[i].IsOccupied)
                {
                    return _seats[i];
                }
            }
            return null;
        }

        private void HandleCustomerDespawn(Customer customer)
        {
            _activeCustomers.Remove(customer);
            Destroy(customer.gameObject);
        }
    }
}
