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
        WaitingOutside,     // 만석이라 매장 밖에서 자리가 나기를 대기 중
        MovingToRegister,   // 입장 후 계산대(주문 지점)로 이동 중
        OrderingAtRegister, // 계산대 앞에서 주문하는 중
        MovingToSeat,       // 주문 후 좌석으로 이동 중
        Ordering,           // (계산대 미설정 시 폴백) 착석 후 메뉴 고르는 중
        WaitingForFood,     // 주문 완료, 음식 대기 중 (인내심 감소)
        Eating,             // 식사 중
        Leaving             // 출구로 이동 중
    }

    /// <summary>
    /// 손님 한 명의 행동을 담당하는 FSM.
    /// 입장 → 계산대 주문 → 착석 → 대기 → 식사 → 퇴장 순서로 상태가 전이되며,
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

        [Header("타이밍 설정 (기획서 §5)")]
        [SerializeField] private float _orderingSeconds = 2f;   // 착석 후 주문까지 고민하는 시간
        [SerializeField] private float _patienceSeconds = 90f;  // 음식 기본 대기 시간(인내심) — 기획서 90초
        [SerializeField] private float _grumbleSeconds = 10f;   // 인내심 소진 후 불만 상태 추가 대기 — 기획서 10초
        [SerializeField] private float _eatingSeconds = 15f;    // 식사 시간 — 기획서 15초

        public CustomerState State { get; private set; }
        public Order CurrentOrder { get; private set; }

        /// <summary>기본 대기 시간을 초과해 불만 상태(추가 10초 대기)인지 여부. 상태 UI가 구독한다.</summary>
        public bool IsGrumbling => _isGrumbling && State == CustomerState.WaitingForFood;

        /// <summary>음식 대기 중 남은 인내심 비율(1→0). 대기 상태가 아니면 1을 반환한다.</summary>
        public float PatienceNormalized
        {
            get
            {
                if (State != CustomerState.WaitingForFood)
                {
                    return 1f;
                }
                // 불만 상태(추가 대기)는 인내심이 이미 바닥난 상태이므로 0으로 표시한다
                if (_isGrumbling)
                {
                    return 0f;
                }
                return Mathf.Clamp01(_stateTimer / _patienceSeconds);
            }
        }

        private Seat _seat;
        private Transform _exitPoint;
        private MenuItemData[] _menuChoices;
        private Action<Customer> _onDespawn;
        private TipSettings _tipSettings;
        private float _stateTimer;
        private bool _isInitialized;
        private bool _isGrumbling;  // 기본 대기 시간 초과 후 불만 상태로 추가 대기 중인지
        private Vector3 _waitPoint; // 만석일 때 매장 밖 대기 지점 (스포너가 갱신)
        private Vector3 _seatApproachPoint; // 좌석 뒤 경유지 (입장/퇴장 공용)
        private bool _passedApproach;
        private Vector3[] _doorPath; // 정문 경유지 (길가→매장 안 순서, 입장은 순방향/퇴장은 역방향 통과)
        private int _doorIndex;
        private Vector3 _seatEntryPoint; // 좌석 진입 경유지 (통로→좌석 꺾임 지점, 입장/퇴장 공용)
        private bool _hasSeatEntry;
        private bool _passedSeatEntry;
        private GameObject _deliveredFood; // 서빙된 음식 모형 — 손님이 떠날 때 함께 정리한다
        private OrderCounter _orderCounter;   // 주문 계산대 (미설정 시 착석 후 주문하는 폴백 동선)
        private bool _hasCounterRoute;
        private Vector3 _counterGapPoint;     // 통로→계산대 앞으로 올라가는 경유지 (테이블 열 사이 갭)
        private bool _passedCounterGap;
        private Vector3[] _returnPath;        // 주문 후 계산대→통로 복귀 경유지 (갭 → 통로 진입점)
        private int _returnIndex;

        /// <summary>
        /// 스포너가 생성 직후 호출해 좌석/출구/메뉴 후보/정문 경유지/팁 설정을 주입한다.
        /// seat이 null이면 만석 상태이므로 매장 밖 대기(WaitingOutside)에서 시작하며,
        /// 이후 스포너가 AssignSeat으로 좌석을 배정해야 입장한다 (기획서 §5-①).
        /// </summary>
        public void Initialize(Seat seat, Transform exitPoint, MenuItemData[] menuChoices, Action<Customer> onDespawn, Transform[] doorWaypoints = null, TipSettings tipSettings = null, OrderCounter orderCounter = null, Transform counterGapWaypoint = null)
        {
            // 방어적 검증: 필수 참조가 없으면 FSM이 동작할 수 없으므로 즉시 비활성화한다
            if (exitPoint == null || menuChoices == null || menuChoices.Length == 0)
            {
                Debug.LogError("[Customer] Initialize 인자가 유효하지 않습니다.", this);
                enabled = false;
                return;
            }

            _exitPoint = exitPoint;
            _menuChoices = menuChoices;
            _onDespawn = onDespawn;
            _tipSettings = tipSettings;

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

            // 계산대 동선(선택): 계산대와 갭 경유지가 모두 있어야 "입장 → 주문 → 착석" 동선을 쓴다.
            // 하나라도 없으면 기존처럼 착석 후 주문하는 폴백 동선으로 동작한다.
            _hasCounterRoute = orderCounter != null && counterGapWaypoint != null;
            if (_hasCounterRoute)
            {
                _orderCounter = orderCounter;
                _counterGapPoint = counterGapWaypoint.position;

                // 주문 후 복귀: 갭을 되짚어 내려와 통로 진입점(정문 경유지의 마지막 지점)으로 돌아온다
                _returnPath = _doorPath.Length > 0
                    ? new[] { _counterGapPoint, _doorPath[_doorPath.Length - 1] }
                    : new[] { _counterGapPoint };
            }
            _isInitialized = true;

            if (seat != null)
            {
                AssignSeat(seat);
            }
            else
            {
                // 만석: 스포너가 지정한 매장 밖 대기 지점으로 이동해 자리가 나기를 기다린다
                _waitPoint = transform.position;
                State = CustomerState.WaitingOutside;
            }
        }

        /// <summary>만석 대기 중 줄 서는 위치를 지정/갱신한다. (앞사람이 입장하면 스포너가 다시 호출한다)</summary>
        public void SetWaitPoint(Vector3 waitPoint)
        {
            _waitPoint = waitPoint;
        }

        /// <summary>
        /// 서빙 시스템(ServingTray)이 테이블에 놓은 음식 모형을 등록한다.
        /// 등록된 모형은 손님이 떠날 때(BeginLeaving) 테이블에서 함께 정리된다.
        /// </summary>
        public void ReceiveFood(GameObject foodModel)
        {
            _deliveredFood = foodModel;
        }

        /// <summary>
        /// 좌석을 배정하고 입장 동선을 계산한다. 밖에서 대기하던 손님도 이 호출로 입장을 시작한다.
        /// 호출 전에 스포너가 seat.Reserve()로 점유 처리를 해야 한다.
        /// </summary>
        public void AssignSeat(Seat seat)
        {
            if (seat == null)
            {
                Debug.LogError("[Customer] AssignSeat에 null 좌석이 전달되었습니다.", this);
                return;
            }

            _seat = seat;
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

            // 아직 주문 전이면 계산대에 먼저 들러 주문한다 (계산대 미설정 시 기존처럼 좌석 직행)
            if (CurrentOrder == null && _hasCounterRoute)
            {
                _orderCounter.JoinQueue(this);
                State = CustomerState.MovingToRegister;
            }
            else
            {
                State = CustomerState.MovingToSeat;
            }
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
                case CustomerState.WaitingOutside: UpdateWaitingOutside(); break;
                case CustomerState.MovingToRegister: UpdateMovingToRegister(); break;
                case CustomerState.OrderingAtRegister: UpdateOrderingAtRegister(); break;
                case CustomerState.MovingToSeat: UpdateMovingToSeat(); break;
                case CustomerState.Ordering: UpdateOrdering(); break;
                case CustomerState.WaitingForFood: UpdateWaitingForFood(); break;
                case CustomerState.Eating: UpdateEating(); break;
                case CustomerState.Leaving: UpdateLeaving(); break;
            }
        }

        private void UpdateWaitingOutside()
        {
            // 지정된 줄 위치까지 이동한 뒤 자리가 나기를 기다린다.
            // 좌석 배정(AssignSeat)은 스포너가 빈 좌석을 감지해 호출한다.
            MoveTowards(_waitPoint);
        }

        private void UpdateMovingToRegister()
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

            // 통로에서 계산대 앞 통로로 올라가는 갭 경유지를 먼저 지난다 (테이블 열 관통 방지)
            if (!_passedCounterGap)
            {
                if (MoveTowards(_counterGapPoint))
                {
                    _passedCounterGap = true;
                }
                return;
            }

            // 대기 줄 내 자기 자리로 이동한다. 앞사람이 빠지면 목표 지점이 자동으로 당겨진다
            bool arrived = MoveTowards(_orderCounter.GetStandPosition(this));
            if (arrived && _orderCounter.IsFront(this))
            {
                // 줄 맨 앞 도착: 계산대를 바라보고 주문(메뉴 고민)을 시작한다
                transform.rotation = _orderCounter.FacingRotation;
                _stateTimer = _orderingSeconds;
                State = CustomerState.OrderingAtRegister;
            }
        }

        private void UpdateOrderingAtRegister()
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
                _orderCounter.LeaveQueue(this);
                BeginLeaving();
                return;
            }

            // 주문 접수: 번호표를 받고 자리로 이동한다 (인내심 타이머는 착석 시점부터 시작)
            MenuItemData menu = _menuChoices[UnityEngine.Random.Range(0, _menuChoices.Length)];
            CurrentOrder = OrderManager.Instance.CreateOrder(menu, this);
            _orderCounter.LeaveQueue(this);
            _returnIndex = 0;
            State = CustomerState.MovingToSeat;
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

            // 계산대에서 주문을 마친 손님은 갭→통로 복귀 경유지를 먼저 되짚는다 (테이블 열 관통 방지)
            if (_returnPath != null && _returnIndex < _returnPath.Length)
            {
                if (MoveTowards(_returnPath[_returnIndex]))
                {
                    _returnIndex++;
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

            // 착석: 좌석이 바라보는 방향으로 정렬한다
            transform.rotation = _seat.transform.rotation;
            if (CurrentOrder != null)
            {
                // 계산대에서 이미 주문을 마친 손님: 곧바로 음식 대기(인내심 카운트다운)로 들어간다
                _stateTimer = _patienceSeconds;
                State = CustomerState.WaitingForFood;
            }
            else
            {
                // 폴백(계산대 미설정): 기존처럼 자리에서 메뉴를 고민한 뒤 주문한다
                _stateTimer = _orderingSeconds;
                State = CustomerState.Ordering;
            }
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

            // 음식이 도착했으면 식사 시작 (불만 상태였더라도 음식이 나오면 해소된다)
            if (CurrentOrder.State == OrderState.Completed)
            {
                Debug.Log($"[Customer] {name}: {CurrentOrder.Menu.displayName} 받고 식사 시작");
                _isGrumbling = false;
                _stateTimer = _eatingSeconds;
                State = CustomerState.Eating;
                return;
            }

            _stateTimer -= Time.deltaTime;
            if (_stateTimer > 0f)
            {
                return;
            }

            // 기본 대기 시간(90초) 소진: 곧바로 나가지 않고 불만 표정으로 10초 더 기다린다 (기획서 §5-④)
            if (!_isGrumbling)
            {
                _isGrumbling = true;
                _stateTimer = _grumbleSeconds;
                Debug.Log($"[Customer] {name}: 기본 대기 시간 초과 — 불만 상태로 {_grumbleSeconds}초 추가 대기");
                return;
            }

            // 추가 대기까지 소진: 주문 취소 후 화내며 퇴장
            _isGrumbling = false;
            CurrentOrder.Cancel();
            Debug.Log($"[Customer] {name}: 너무 오래 기다려서 화내며 퇴장!");
            BeginLeaving();
        }

        private void UpdateEating()
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer > 0f)
            {
                return;
            }

            Debug.Log($"[Customer] {name}: 식사 완료, 팁을 남기고 퇴장");
            SpawnTip();
            BeginLeaving();
        }

        /// <summary>
        /// 식사를 마친 테이블 위에 팁(달러)을 생성한다 (기획서 §5-⑥).
        /// 쉬운 주문은 낱장, 어려운 주문(재료 수 기준)은 뭉치 프리팹을 사용하며,
        /// 팁이 수거될 때까지 좌석(테이블)은 새 손님에게 배정되지 않는다.
        /// </summary>
        private void SpawnTip()
        {
            // 팁 설정이 주입되지 않았거나(구버전 호출) 주문 정보가 없으면 조용히 생략한다
            if (_tipSettings == null || CurrentOrder == null || CurrentOrder.Menu == null)
            {
                return;
            }

            bool isHardOrder = CurrentOrder.Menu.ingredients != null &&
                               CurrentOrder.Menu.ingredients.Count >= _tipSettings.hardOrderIngredientCount;
            GameObject prefab = isHardOrder ? _tipSettings.hardTipPrefab : _tipSettings.easyTipPrefab;
            if (prefab == null)
            {
                return;
            }

            // 좌석 앞(테이블 중심)의 상판 높이를 레이캐스트로 감지하고, 실패 시 폴백 높이를 쓴다
            Vector3 tableCenter = _seat.transform.position + _seat.transform.forward * _tipSettings.tableDistance;
            float surfaceY = _seat.transform.position.y + _tipSettings.fallbackTableHeight;
            Vector3 rayOrigin = new Vector3(tableCenter.x, _seat.transform.position.y + 1.5f, tableCenter.z);
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                surfaceY = hit.point.y;
            }

            Vector3 tipPosition = new Vector3(tableCenter.x, surfaceY + 0.005f, tableCenter.z);
            GameObject tipGo = Instantiate(prefab, tipPosition, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            tipGo.name = prefab.name;

            Tip tip = tipGo.GetComponent<Tip>();
            if (tip != null)
            {
                tip.Initialize(_seat, _tipSettings.lifetimeSeconds);
            }
            _seat.PlaceTip();
            Debug.Log($"[Customer] {name}: 팁 생성 ({(isHardOrder ? "어려운 주문 — 달러 뭉치" : "쉬운 주문 — 달러 낱장")})");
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
            // 방어: 계산대 줄에 서 있던 중 퇴장하는 경우 대기열에서 빠져 뒷사람이 막히지 않게 한다
            if (_orderCounter != null)
            {
                _orderCounter.LeaveQueue(this);
            }

            // 식사를 마친(또는 취소된) 테이블 위 음식 모형을 정리한다
            if (_deliveredFood != null)
            {
                Destroy(_deliveredFood);
                _deliveredFood = null;
            }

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
