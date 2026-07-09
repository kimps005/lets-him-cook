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

        /// <summary>스포너가 생성 직후 호출해 좌석/출구/메뉴 후보를 주입한다.</summary>
        public void Initialize(Seat seat, Transform exitPoint, MenuItemData[] menuChoices, Action<Customer> onDespawn)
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

            if (!MoveTowards(_exitPoint.position))
            {
                return;
            }

            // 출구 도착: 스포너에게 정리를 위임한다
            _onDespawn?.Invoke(this);
        }

        private void BeginLeaving()
        {
            // 퇴장 시작 시점에 좌석을 반납해 다음 손님이 배정될 수 있게 한다
            _seat.Release();
            _passedApproach = false; // 퇴장 시 경유지 재사용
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
