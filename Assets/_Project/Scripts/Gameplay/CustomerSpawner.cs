using System.Collections.Generic;
using Data;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 일정 간격으로 손님을 생성해 빈 좌석에 배정하고, 퇴장한 손님을 정리하는 스포너.
    /// 만석이면 손님이 매장 밖(정문 앞)에서 줄을 서서 대기하다가 자리가 나면 입장한다 (기획서 §5-①).
    /// </summary>
    public class CustomerSpawner : MonoBehaviour
    {
        [Header("손님 구성")]
        [Tooltip("손님 외형으로 사용할 캐릭터 프리팹 목록 (랜덤 선택)")]
        [SerializeField] private GameObject[] _customerPrefabs;

        [Tooltip("손님이 주문할 수 있는 메뉴 목록")]
        [SerializeField] private MenuItemData[] _menuChoices;

        [Tooltip("세트메뉴(버거 1종 + 감자튀김 + 콜라)를 주문할 확률 (0~1)")]
        [Range(0f, 1f)]
        [SerializeField] private float _setMenuChance = 0.3f;

        [Header("동선 지점")]
        [SerializeField] private Transform _spawnPoint;
        [SerializeField] private Transform _exitPoint;

        [Tooltip("정문 경유지 (길가→매장 안 순서). 비워두면 스폰 지점에서 좌석으로 직행한다")]
        [SerializeField] private Transform[] _doorWaypoints;

        [SerializeField] private Seat[] _seats;

        [Header("주문 계산대")]
        [Tooltip("손님이 입장 후 먼저 들러 주문하는 계산대 지점. 비워두면 착석 후 주문하는 기존 동선으로 동작한다")]
        [SerializeField] private OrderCounter _orderCounter;

        [Tooltip("통로에서 계산대 앞으로 올라가는 경유지 (테이블 열 사이 갭)")]
        [SerializeField] private Transform _counterGapWaypoint;

        [Header("스폰 규칙 (일차별)")]
        [Tooltip("일차별 손님 생성 간격(초). 배열 길이를 넘는 일차는 마지막 원소를 재사용한다 (데모: 1~3일차 = 90/45/30)")]
        [SerializeField] private float[] _dailySpawnIntervals = { 90f, 45f, 30f };

        [Tooltip("일차별 하루 최대 손님 수 — 채우면 다음 날 아침까지 스폰이 멈춘다 (데모: 1~3일차 = 5/10/15)")]
        [SerializeField] private int[] _dailyMaxCustomers = { 5, 10, 15 };

        [SerializeField] private float _firstSpawnDelaySeconds = 3f;

        [Header("만석 시 매장 밖 대기 (기획서 §5-①)")]
        [Tooltip("매장 밖에서 동시에 줄 설 수 있는 최대 인원 — 초과분은 스폰을 건너뛴다")]
        [SerializeField] private int _maxWaitingOutside = 3;

        [Tooltip("대기 줄에서 손님 사이의 간격(m)")]
        [SerializeField] private float _waitingSpacing = 1.2f;

        private readonly List<Customer> _activeCustomers = new List<Customer>();
        private readonly List<Customer> _waitingCustomers = new List<Customer>(); // 매장 밖 대기 줄 (선착순)
        private float _spawnTimer;
        private int _spawnedToday; // 오늘 스폰된 손님 수 — 하루 상한 판정용, 아침마다 리셋

        private void Start()
        {
            // 방어적 검증: 필수 설정 누락은 스폰 자체가 불가능하므로 시작 시 한 번만 검사한다
            if (_customerPrefabs == null || _customerPrefabs.Length == 0 ||
                _menuChoices == null || _menuChoices.Length == 0 ||
                _spawnPoint == null || _exitPoint == null ||
                _seats == null || _seats.Length == 0 ||
                _dailySpawnIntervals == null || _dailySpawnIntervals.Length == 0 ||
                _dailyMaxCustomers == null || _dailyMaxCustomers.Length == 0)
            {
                Debug.LogError("[CustomerSpawner] 필수 설정(프리팹/메뉴/지점/좌석/일차별 스폰 규칙)이 비어 있습니다.", this);
                enabled = false;
                return;
            }

            _spawnTimer = _firstSpawnDelaySeconds;

            // 시간 시스템이 있으면 주문 마감/영업 종료/기상 시각에 손님을 정리한다 (없으면 상시 영업 폴백)
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.LastOrderReached += HandleLastOrderReached;
                TimeManager.Instance.BusinessClosed += HandleLastOrderReached; // 18:00에도 미주문 손님만 정리 — 주문 손님은 다 처리해야 퇴근 가능
                TimeManager.Instance.DayStarted += HandleDayStarted;
            }
        }

        private void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.LastOrderReached -= HandleLastOrderReached;
                TimeManager.Instance.BusinessClosed -= HandleLastOrderReached;
                TimeManager.Instance.DayStarted -= HandleDayStarted;
            }
        }

        /// <summary>
        /// 주문 마감(17:30)/영업 종료(18:00): 아직 주문하지 못한 손님(밖 대기 포함)만 돌려보낸다.
        /// 접수된 주문의 손님은 남는다 — 전부 서빙해야 퇴근(취침)할 수 있다.
        /// </summary>
        private void HandleLastOrderReached()
        {
            _waitingCustomers.Clear(); // 대기 줄은 전원 미주문이므로 목록째 비운다 (아래에서 개별 퇴장 처리)
            foreach (Customer customer in _activeCustomers)
            {
                if (customer != null && customer.CurrentOrder == null)
                {
                    customer.ForceLeave();
                }
            }
        }

        /// <summary>새 아침(취침 후): 어제의 잔여 손님(식사 중/퇴장 중)을 모두 정리하고 하루를 깨끗하게 시작한다.</summary>
        private void HandleDayStarted()
        {
            _spawnedToday = 0; // 하루 손님 상한 리셋
            _waitingCustomers.Clear();
            // ForceLeave가 아닌 즉시 제거 — 밤 사이 손님이 매장에 남아 있는 상태를 만들지 않는다
            for (int i = _activeCustomers.Count - 1; i >= 0; i--)
            {
                Customer customer = _activeCustomers[i];
                if (customer != null)
                {
                    customer.ForceLeave();      // 좌석 반납/주문 취소 등 정리 절차를 거친 뒤
                    HandleCustomerDespawn(customer); // 곧바로 오브젝트를 제거한다 (밤 스킵이라 걸어 나갈 시간이 없음)
                }
            }
        }

        private void Update()
        {
            // 자리가 나면 밖에서 기다리던 손님을 선착순으로 입장시킨다
            TrySeatWaitingCustomers();

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f)
            {
                return;
            }

            _spawnTimer = GetTodayValue(_dailySpawnIntervals);

            // 주문 가능 시간(영업 중 & 17:30 이전)에만 새 손님이 온다 (시간 시스템 없으면 상시 영업)
            if (TimeManager.Instance != null && !TimeManager.Instance.IsOpenForOrders)
            {
                return;
            }

            TrySpawnCustomer();
        }

        /// <summary>
        /// 일차별 배열에서 오늘(TimeManager.Day)에 해당하는 값을 돌려준다.
        /// 배열 길이를 넘는 일차는 마지막 원소를 재사용하고, 시간 시스템이 없으면 1일차 값을 쓴다.
        /// </summary>
        private static T GetTodayValue<T>(T[] values)
        {
            int day = TimeManager.Instance != null ? TimeManager.Instance.Day : 1;
            int index = Mathf.Clamp(day - 1, 0, values.Length - 1);
            return values[index];
        }

        private void TrySpawnCustomer()
        {
            // 하루 손님 상한(일차별) — 채웠으면 다음 날 아침(리셋)까지 새 손님이 오지 않는다
            if (_spawnedToday >= GetTodayValue(_dailyMaxCustomers))
            {
                return;
            }

            Seat freeSeat = FindFreeSeat();

            // 만석: 대기 줄에 여유가 있으면 매장 밖에서 기다리는 손님으로 스폰한다
            if (freeSeat == null && _waitingCustomers.Count >= _maxWaitingOutside)
            {
                return; // 대기 줄까지 가득 참
            }

            if (freeSeat != null)
            {
                freeSeat.Reserve();
            }

            GameObject prefab = _customerPrefabs[Random.Range(0, _customerPrefabs.Length)];
            GameObject instance = Instantiate(prefab, _spawnPoint.position, _spawnPoint.rotation, transform);
            instance.name = $"Customer_{prefab.name}";

            // 외부 아트 에셋 프리팹 원본을 수정하지 않기 위해(팀 룰 4-2) Customer를 런타임에 부착한다
            Customer customer = instance.AddComponent<Customer>();
            customer.Initialize(freeSeat, _exitPoint, _menuChoices, HandleCustomerDespawn, _doorWaypoints, _orderCounter, _counterGapWaypoint, _setMenuChance);
            instance.AddComponent<CustomerAnimator>(); // 걷기/착석 프로시저럴 애니메이션
            instance.AddComponent<CustomerStatusUI>(); // 주문번호 배지 + 인내심 게이지
            _activeCustomers.Add(customer);
            _spawnedToday++;
            DailyStats.AddCustomer(); // 취침 정산서의 "오늘 온 손님" 집계

            if (freeSeat == null)
            {
                _waitingCustomers.Add(customer);
                customer.SetWaitPoint(GetWaitPoint(_waitingCustomers.Count - 1));
                Debug.Log($"[CustomerSpawner] 만석 — 손님 매장 밖 대기: {instance.name} (대기 {_waitingCustomers.Count}명)");
            }
            else
            {
                Debug.Log($"[CustomerSpawner] 손님 입장: {instance.name} (현재 {_activeCustomers.Count}명)");
            }
        }

        /// <summary>빈 좌석이 생기면 대기 줄 맨 앞 손님부터 입장시키고, 남은 줄을 앞으로 당긴다.</summary>
        private void TrySeatWaitingCustomers()
        {
            while (_waitingCustomers.Count > 0)
            {
                Seat freeSeat = FindFreeSeat();
                if (freeSeat == null)
                {
                    return;
                }

                Customer next = _waitingCustomers[0];
                _waitingCustomers.RemoveAt(0);
                freeSeat.Reserve();
                next.AssignSeat(freeSeat);
                Debug.Log($"[CustomerSpawner] 대기 손님 입장: {next.name} (남은 대기 {_waitingCustomers.Count}명)");

                // 줄 당기기: 남은 대기 손님들의 목표 지점을 한 칸씩 앞으로 갱신한다
                for (int i = 0; i < _waitingCustomers.Count; i++)
                {
                    _waitingCustomers[i].SetWaitPoint(GetWaitPoint(i));
                }
            }
        }

        /// <summary>
        /// 대기 줄 n번째 위치를 계산한다. 정문 바깥 경유지를 기준으로 스폰 지점(길가) 방향으로 늘어선다.
        /// </summary>
        private Vector3 GetWaitPoint(int queueIndex)
        {
            Vector3 anchor = _doorWaypoints != null && _doorWaypoints.Length > 0
                ? _doorWaypoints[0].position
                : _spawnPoint.position;

            Vector3 lineDirection = _spawnPoint.position - anchor;
            lineDirection.y = 0f;
            lineDirection = lineDirection.sqrMagnitude > 0.001f ? lineDirection.normalized : Vector3.back;

            return anchor + lineDirection * (_waitingSpacing * (queueIndex + 1));
        }

        private Seat FindFreeSeat()
        {
            // 좌석 수가 적으므로 선형 탐색 O(n)으로 충분하다.
            // 배열 앞쪽 테이블부터 채워지는 편향을 없애기 위해 빈 좌석 중 하나를 무작위로 고른다.
            int availableCount = 0;
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && _seats[i].IsAvailable)
                {
                    availableCount++;
                }
            }

            if (availableCount == 0)
            {
                return null;
            }

            // 두 번째 순회에서 무작위 순번(pick)에 해당하는 빈 좌석을 찾는다 — 추가 할당 없이 O(n)
            int pick = Random.Range(0, availableCount);
            for (int i = 0; i < _seats.Length; i++)
            {
                if (_seats[i] != null && _seats[i].IsAvailable)
                {
                    if (pick == 0)
                    {
                        return _seats[i];
                    }
                    pick--;
                }
            }
            return null;
        }

        private void HandleCustomerDespawn(Customer customer)
        {
            _activeCustomers.Remove(customer);
            _waitingCustomers.Remove(customer); // 방어: 대기 중 파괴되는 예외 상황 대비
            Destroy(customer.gameObject);
        }
    }
}
