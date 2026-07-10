using System;
using Data;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 손님의 생애주기 상태.
    /// </summary>
    public enum CustomerState
    {
        MovingToSeat,   // 입장 후 좌석으로 이동 중
        Ordering,       // 착석 후 메뉴 고르는 중
        WaitingForFood, // 주문 완료, 음식 대기 중 (인내심 감소)
        Eating,         // 식사 중
        Leaving         // 출구로 이동 중
    }

    /// <summary>
    /// 손님 한 명의 행동을 담당하는 FSM.
    /// 입장 → 착석 → 주문 → 대기 → 식사 → 퇴장 순서로 상태가 전이되며,
    /// 음식 대기 중 인내심이 소진되면 주문을 취소하고 퇴장한다.
    /// </summary>
    public class Customer : MonoBehaviour
    {
        [Header("이동 설정")]
        [SerializeField] private float _moveSpeed = 2.0f;
        [SerializeField] private float _turnSpeedDegrees = 720f;
        [SerializeField] private float _arriveDistance = 0.05f;

        [Tooltip("좌석 뒤쪽 접근 지점까지의 거리 — 테이블/이웃 의자 관통 방지용 경유지")]
        [SerializeField] private float _seatApproachDistance = 1.2f;

        [Header("타이밍 설정")]
        [SerializeField] private float _orderingSeconds = 2f;   // 착석 후 주문까지 고민하는 시간
        [SerializeField] private float _patienceSeconds = 60f;  // 음식 대기 한계 시간(인내심)
        [SerializeField] private float _eatingSeconds = 8f;     // 식사 시간

        public CustomerState State { get; private set; }
        public Order CurrentOrder { get; private set; }

        /// <summary>음식 대기 중 남은 인내심 비율(1→0). 대기 상태가 아니면 1을 반환한다.</summary>
        public float PatienceNormalized
        {
            get
            {
                if (State != CustomerState.WaitingForFood)
                {
                    return 1f;
                }
                return Mathf.Clamp01(_stateTimer / _patienceSeconds);
            }
        }

        private Seat _seat;
        private Transform _exitPoint;
        private MenuItemData[] _menuChoices;
        private Action<Customer> _onDespawn;
        private float _stateTimer;
        private bool _isInitialized;
        private Vector3 _seatApproachPoint; // 좌석 뒤 경유지 (입장/퇴장 공용)
        private bool _passedApproach;
        private Vector3[] _doorPath; // 정문 경유지 (길가→매장 안 순서, 입장은 순방향/퇴장은 역방향 통과)
        private int _doorIndex;
        private Vector3 _seatEntryPoint; // 좌석 진입 경유지 (통로→좌석 꺾임 지점, 입장/퇴장 공용)
        private bool _hasSeatEntry;
        private bool _passedSeatEntry;

        /// <summary>스포너가 생성 직후 호출해 좌석/출구/메뉴 후보/정문 경유지를 주입한다.</summary>
        public void Initialize(Seat seat, Transform exitPoint, MenuItemData[] menuChoices, Action<Customer> onDespawn, Transform[] doorWaypoints = null)
        {
            // 방어적 검증: 필수 참조가 없으면 FSM이 동작할 수 없으므로 즉시 비활성화한다
            if (seat == null || exitPoint == null || menuChoices == null || menuChoices.Length == 0)
            {
                Debug.LogError("[Customer] Initialize 인자가 유효하지 않습니다.", this);
                enabled = false;
                return;
            }

            _seat = seat;
            _exitPoint = exitPoint;
            _menuChoices = menuChoices;
            _onDespawn = onDespawn;
            // 좌석이 바라보는 방향(테이블)의 반대편, 즉 의자 뒤쪽을 경유지로 삼는다
            _seatApproachPoint = seat.transform.position - seat.transform.forward * _seatApproachDistance;

            // 좌석 진입 경유지(선택): 통로에서 좌석 쪽으로 꺾어 들어오는 지점 — 테이블/의자 대각선 관통 방지.
            // 진입 경유지는 좌석과 같은 x선상(통로 위)에 두므로, 여기서 좌석까지는 의자 옆면으로
            // 미끄러져 들어가는 직선이 된다. 이 경우 등받이 뒤 접근점을 거치면 오히려 등받이를
            // 관통하게 되므로 접근점 단계를 건너뛴다.
            _hasSeatEntry = seat.EntryWaypoint != null;
            if (_hasSeatEntry)
            {
                _seatEntryPoint = seat.EntryWaypoint.position;
                _passedApproach = true; // 등받이 뒤 접근점 생략 (옆면 진입)
            }

            // 정문 경유지는 선택 사항 — 없으면(빈 배열/null) 기존처럼 스폰 지점→좌석 직행 동선으로 동작한다
            if (doorWaypoints != null && doorWaypoints.Length > 0)
            {
                _doorPath = new Vector3[doorWaypoints.Length];
                for (int i = 0; i < doorWaypoints.Length; i++)
                {
                    _doorPath[i] = doorWaypoints[i].position;
                }
            }
            else
            {
                _doorPath = new Vector3[0];
            }
            _doorIndex = 0;

            State = CustomerState.MovingToSeat;
            _isInitialized = true;
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            // 상태별 처리 분기 (FSM의 전이 로직은 각 Update* 메서드 내부에 있다)
            switch (State)
            {
                case CustomerState.MovingToSeat: UpdateMovingToSeat(); break;
                case CustomerState.Ordering: UpdateOrdering(); break;
                case CustomerState.WaitingForFood: UpdateWaitingForFood(); break;
                case CustomerState.Eating: UpdateEating(); break;
                case CustomerState.Leaving: UpdateLeaving(); break;
            }
        }

        private void UpdateMovingToSeat()
        {
            // 길가에서 스폰된 경우: 정문 경유지(밖→안 순서)를 차례로 지나 매장에 들어온다
            if (_doorIndex < _doorPath.Length)
            {
                if (MoveTowards(_doorPath[_doorIndex]))
                {
                    _doorIndex++;
                }
                return;
            }

            // 통로에서 좌석 쪽으로 꺾어 들어오는 진입 지점을 먼저 지난다 (테이블/의자 대각선 관통 방지)
            if (_hasSeatEntry && !_passedSeatEntry)
            {
                if (MoveTowards(_seatEntryPoint))
                {
                    _passedSeatEntry = true;
                }
                return;
            }

            // 테이블을 가로지르지 않도록 의자 뒤 경유지를 먼저 지난다
            if (!_passedApproach)
            {
                if (MoveTowards(_seatApproachPoint))
                {
                    _passedApproach = true;
                }
                return;
            }

            if (!MoveTowards(_seat.transform.position))
            {
                return;
            }

            // 착석: 좌석이 바라보는 방향으로 정렬하고 주문 고민 시작
            transform.rotation = _seat.transform.rotation;
            _stateTimer = _orderingSeconds;
            State = CustomerState.Ordering;
        }

        private void UpdateOrdering()
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer > 0f)
            {
                return;
            }

            // OrderManager 부재 시 주문이 불가능하므로 손님을 그냥 퇴장시킨다
            if (OrderManager.Instance == null)
            {
                Debug.LogError("[Customer] OrderManager가 씬에 없습니다. 퇴장합니다.", this);
                BeginLeaving();
                return;
            }

            MenuItemData menu = _menuChoices[UnityEngine.Random.Range(0, _menuChoices.Length)];
            CurrentOrder = OrderManager.Instance.CreateOrder(menu, this);
            _stateTimer = _patienceSeconds;
            State = CustomerState.WaitingForFood;
        }

        private void UpdateWaitingForFood()
        {
            // 방어: 주문 참조가 유실된 경우(에디터 도메인 리로드 등) 매 프레임 예외를 던지는 대신 퇴장시킨다
            if (CurrentOrder == null)
            {
                Debug.LogWarning($"[Customer] {name}: 대기 중 주문 참조가 유실되어 퇴장합니다.", this);
                BeginLeaving();
                return;
            }

            // 음식이 도착했으면 식사 시작
            if (CurrentOrder.State == OrderState.Completed)
            {
                Debug.Log($"[Customer] {name}: {CurrentOrder.Menu.displayName} 받고 식사 시작");
                _stateTimer = _eatingSeconds;
                State = CustomerState.Eating;
                return;
            }

            // 인내심 감소, 소진 시 주문 취소 후 화내며 퇴장
            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                CurrentOrder.Cancel();
                Debug.Log($"[Customer] {name}: 너무 오래 기다려서 화내며 퇴장!");
                BeginLeaving();
            }
        }

        private void UpdateEating()
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer > 0f)
            {
                return;
            }

            Debug.Log($"[Customer] {name}: 식사 완료, 퇴장");
            BeginLeaving();
        }

        private void UpdateLeaving()
        {
            // 퇴장도 의자 뒤 경유지를 먼저 지나 테이블 관통을 방지한다
            if (!_passedApproach)
            {
                if (MoveTowards(_seatApproachPoint))
                {
                    _passedApproach = true;
                }
                return;
            }

            // 좌석 진입 지점을 역방향으로 지나 통로로 복귀한다
            if (_hasSeatEntry && !_passedSeatEntry)
            {
                if (MoveTowards(_seatEntryPoint))
                {
                    _passedSeatEntry = true;
                }
                return;
            }

            // 정문 경유지를 입장의 역순(안→밖)으로 지나 길가로 나간다
            if (_doorIndex >= 0 && _doorIndex < _doorPath.Length)
            {
                if (MoveTowards(_doorPath[_doorIndex]))
                {
                    _doorIndex--;
                }
                return;
            }

            if (!MoveTowards(_exitPoint.position))
            {
                return;
            }

            // 길가 소멸 지점 도착: 스포너에게 정리를 위임한다
            _onDespawn?.Invoke(this);
        }

        private void BeginLeaving()
        {
            // 퇴장 시작 시점에 좌석을 반납해 다음 손님이 배정될 수 있게 한다
            _seat.Release();
            _passedApproach = _hasSeatEntry; // 옆면 진입 좌석은 등받이 뒤 접근점을 생략하고 바로 진입 지점으로 나간다
            _passedSeatEntry = false; // 좌석 진입 지점도 역방향으로 재사용
            _doorIndex = _doorPath.Length - 1; // 정문 경유지를 역방향(매장 안→길가)으로 재사용
            State = CustomerState.Leaving;
        }

        /// <summary>목표 지점을 향해 수평 이동/회전한다. 도착했으면 true를 반환한다.</summary>
        private bool MoveTowards(Vector3 target)
        {
            Vector3 toTarget = target - transform.position;
            toTarget.y = 0f; // 수평면 이동만 처리 (평지 전제)

            // 제곱 거리 비교로 sqrt 연산 회피
            if (toTarget.sqrMagnitude <= _arriveDistance * _arriveDistance)
            {
                return true;
            }

            Vector3 direction = toTarget.normalized;
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                Quaternion.LookRotation(direction),
                _turnSpeedDegrees * Time.deltaTime);
            transform.position += direction * (_moveSpeed * Time.deltaTime);
            return false;
        }
    }
}
