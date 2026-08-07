using System;
using System.Collections.Generic;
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
        [SerializeField] private float _patienceSeconds = 120f; // 음식 대기 시간(인내심, 2분) — 소진되면 곧바로 화내며 퇴장
        [SerializeField] private float _eatingSeconds = 15f;    // 식사 시간 — 기획서 15초

        [Header("오답 서빙 반응")]
        [SerializeField] private float _wrongOrderPenaltySeconds = 30f; // 잘못된 주문을 받았을 때 차감되는 인내심
        [SerializeField] private float _angryFlashSeconds = 2f;        // 화남 리액션(배지 붉게)이 유지되는 시간

        [Header("먹튀 (경보기 있는 씬 전용)")]
        [Tooltip("먹튀가 시작되는 일차 — 이전 일차에는 절대 발생하지 않는다")]
        [SerializeField] private int _dineDashMinDay = 1; // ⚠ 테스트값 — 원복: 4

        [Tooltip("식사 완료 시 먹튀를 시도할 확률(0~1)")]
        [SerializeField] private float _dineDashChance = 1f; // ⚠ 테스트값 — 원복: 0.1f

        [Tooltip("먹튀 도주 속도 배율 (1 = 일반 손님과 동일)")]
        [SerializeField] private float _dineDashSpeedMultiplier = 1f;

        [Tooltip("검거에 필요한 대걸레 타격 수")]
        [SerializeField] private int _dineDashHitsRequired = 3;

        [Tooltip("먹튀범이 출구 지점 도착 후 사라지기까지 더 걷는 시간(초) — 길가 추격의 마지막 기회")]
        [SerializeField] private float _dineDashLingerSeconds = 1f;

        /// <summary>씬의 활성 손님 목록 — 대걸레 타격 판정(Player_MopCleaning)이 프레임당 Find 없이 조회한다.</summary>
        public static readonly List<Customer> Active = new List<Customer>();

        public CustomerState State { get; private set; }

        /// <summary>결제 없이 도주 중인지 — 대걸레 타격의 유효 대상 판정과 경보 종료 조건에 쓰인다.</summary>
        public bool IsDineDashing { get; private set; }

        private int _dineDashHitCount;   // 먹튀 도주 중 맞은 대걸레 타격 수
        private float _postExitLinger;   // 먹튀범이 출구 도착 후 추가로 걸은 시간
        private bool _isKnockedDown;     // 검거 타격에 넘어져 있는 동안 true — FSM 정지

        // 검거 넘어짐 연출 수치 — 쿵 넘어졌다가(0.22초) 1초 눕고, 일어나서(0.3초) 더 빨리 도망친다
        private const float KNOCKDOWN_FALL_SECONDS = 0.22f;
        private const float KNOCKDOWN_STAY_SECONDS = 1f;
        private const float KNOCKDOWN_RISE_SECONDS = 0.3f;
        private const float FLEE_SPEED_MULTIPLIER = 1.6f;
        public Order CurrentOrder { get; private set; }

        /// <summary>불만 표시 여부 — 오답 서빙 직후의 화남 리액션. 상태 UI가 구독한다.</summary>
        public bool IsGrumbling => _angryFlashTimer > 0f && State == CustomerState.WaitingForFood;

        /// <summary>인내심 소진으로 화가 나서 퇴장 중인지 — 상태 UI(화남 표시)가 구독한다.</summary>
        public bool IsAngryLeaving { get; private set; }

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
        private float _angryFlashTimer; // 오답 서빙 직후 화남 리액션(배지 붉게) 남은 시간
        private Vector3 _waitPoint; // 만석일 때 매장 밖 대기 지점 (스포너가 갱신)
        private Vector3 _seatApproachPoint; // 좌석 뒤 경유지 (입장/퇴장 공용)
        private bool _passedApproach;
        private Vector3[] _doorPath; // 정문 경유지 (길가→매장 안 순서, 입장은 순방향/퇴장은 역방향 통과)
        private int _doorIndex;
        private Vector3 _seatEntryPoint; // 좌석 진입 경유지 (통로→좌석 꺾임 지점, 입장/퇴장 공용)
        private bool _hasSeatEntry;
        private bool _passedSeatEntry;
        private GameObject _deliveredTray;          // 서빙된 트레이 — 식사 후에도 테이블에 남아 플레이어가 회수한다
        private List<GameObject> _deliveredFoods;   // 트레이 위 음식 모형들 — 식사가 끝나면 정리한다
        private float _setMenuChance;               // 세트메뉴(버거+감자튀김+콜라) 주문 확률 (스포너가 주입)
        private OrderCounter _orderCounter;   // 주문 계산대 (미설정 시 착석 후 주문하는 폴백 동선)
        private bool _hasCounterRoute;
        private Vector3 _counterGapPoint;     // 통로→계산대 앞으로 올라가는 경유지 (테이블 열 사이 갭)
        private bool _passedCounterGap;
        private Vector3[] _returnPath;        // 주문 후 계산대→통로 복귀 경유지 (갭 → 통로 진입점)
        private int _returnIndex;

        private void OnEnable()
        {
            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        /// <summary>
        /// 스포너가 생성 직후 호출해 좌석/출구/메뉴 후보/정문 경유지를 주입한다.
        /// seat이 null이면 만석 상태이므로 매장 밖 대기(WaitingOutside)에서 시작하며,
        /// 이후 스포너가 AssignSeat으로 좌석을 배정해야 입장한다 (기획서 §5-①).
        /// </summary>
        public void Initialize(Seat seat, Transform exitPoint, MenuItemData[] menuChoices, Action<Customer> onDespawn, Transform[] doorWaypoints = null, OrderCounter orderCounter = null, Transform counterGapWaypoint = null, float setMenuChance = 0f)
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
            _setMenuChance = setMenuChance;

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
        /// 서빙 시스템(ServingTray)이 테이블에 트레이째 놓은 식사를 등록한다.
        /// 식사가 끝나면 음식 모형만 정리되고, 트레이는 콜라이더가 되살아나 테이블에 남는다
        /// (플레이어가 빈손 F로 회수해 트레이 스테이션에 반납하는 동선).
        /// </summary>
        public void ReceiveMeal(GameObject tray, List<GameObject> foodModels)
        {
            _deliveredTray = tray;
            _deliveredFoods = foodModels;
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

            // 검거 타격에 넘어져 있는 동안은 모든 행동(이동 포함)을 멈춘다 — KnockdownRoutine이 되돌린다
            if (_isKnockedDown)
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

            // 주문 마감(17:30) 이후에는 신규 주문을 받지 않는다 — 줄에 서 있던 손님도 발길을 돌린다
            if (TimeManager.Instance != null && !TimeManager.Instance.IsOpenForOrders)
            {
                Debug.Log($"[Customer] {name}: 주문 마감 시간이라 그냥 돌아갑니다");
                _orderCounter.LeaveQueue(this);
                BeginLeaving();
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
            CurrentOrder = OrderManager.Instance.CreateOrder(ChooseOrderItems(), this);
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

            CurrentOrder = OrderManager.Instance.CreateOrder(ChooseOrderItems(), this);
            _stateTimer = _patienceSeconds;
            State = CustomerState.WaitingForFood;
        }

        /// <summary>
        /// 주문할 품목을 고른다. 세트 확률에 당첨되면 [무작위 버거, 감자튀김, 콜라] 3품목,
        /// 아니면 메뉴 목록에서 무작위 단품 1개를 반환한다.
        /// 버거(재료 레시피 있는 메뉴)/감자튀김/콜라 중 하나라도 목록에 없으면 단품으로 폴백한다.
        /// </summary>
        private IReadOnlyList<MenuItemData> ChooseOrderItems()
        {
            // 데모 일차 해금: 해금된 메뉴만 주문 후보로 삼는다 (전부 잠긴 예외 상황이면 원본 폴백)
            List<MenuItemData> candidates = new List<MenuItemData>(_menuChoices.Length);
            foreach (MenuItemData menu in _menuChoices)
            {
                if (MenuUnlocks.IsUnlocked(menu))
                {
                    candidates.Add(menu);
                }
            }
            if (candidates.Count == 0)
            {
                candidates.AddRange(_menuChoices);
            }

            if (UnityEngine.Random.value < _setMenuChance)
            {
                List<MenuItemData> burgers = null;
                MenuItemData fries = null;
                MenuItemData cola = null;

                foreach (MenuItemData menu in candidates)
                {
                    if (menu.ingredients != null && menu.ingredients.Count > 0)
                    {
                        (burgers ??= new List<MenuItemData>()).Add(menu);
                    }
                    else if (menu.menuId == "fries")
                    {
                        fries = menu;
                    }
                    else if (menu.menuId == "cola")
                    {
                        cola = menu;
                    }
                }

                if (burgers != null && fries != null && cola != null)
                {
                    MenuItemData burger = burgers[UnityEngine.Random.Range(0, burgers.Count)];
                    return new[] { burger, fries, cola };
                }
            }

            return new[] { candidates[UnityEngine.Random.Range(0, candidates.Count)] };
        }

        /// <summary>
        /// 서빙 시스템이 주문과 다른 구성의 트레이를 전달하려 했을 때 호출한다.
        /// 인내심을 차감하고 잠시 화난 표시(배지 붉게)를 띄운다 — 인내심이 바닥나면 화내며 퇴장한다.
        /// </summary>
        public void OnWrongOrderServed()
        {
            if (State != CustomerState.WaitingForFood)
            {
                return;
            }

            _stateTimer -= _wrongOrderPenaltySeconds;
            _angryFlashTimer = _angryFlashSeconds;
            Debug.Log($"[Customer] {name}: 주문과 다른 음식이 왔다! 인내심 {_wrongOrderPenaltySeconds}초 차감 (남은 {Mathf.Max(0f, _stateTimer):F0}초)");
        }

        private void UpdateWaitingForFood()
        {
            // 오답 서빙 화남 리액션 시간 감소 (표시는 IsGrumbling을 통해 상태 UI가 담당)
            if (_angryFlashTimer > 0f)
            {
                _angryFlashTimer -= Time.deltaTime;
            }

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
                Debug.Log($"[Customer] {name}: {CurrentOrder.GetSummary()} 받고 식사 시작");
                _stateTimer = _eatingSeconds;
                State = CustomerState.Eating;
                return;
            }

            _stateTimer -= Time.deltaTime;
            if (_stateTimer > 0f)
            {
                return;
            }

            // 인내심(2분) 소진: 주문 취소 후 곧바로 화내며 퇴장
            CurrentOrder.Cancel();
            BecomeAngry();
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

            // 결제 팝업 위치는 트레이 위 — FinishMeal이 트레이 참조를 정리하기 전에 잡아둔다
            Vector3 payPopupPosition = _deliveredTray != null
                ? _deliveredTray.transform.position + Vector3.up * 0.25f
                : transform.position + Vector3.up * 1.5f;
            FinishMeal();

            if (ShouldDineDash())
            {
                StartDineDash();
            }
            else
            {
                Debug.Log($"[Customer] {name}: 식사 완료, 결제하고 퇴장");
                PayForMeal(payPopupPosition);
            }
            BeginLeaving();
        }

        /// <summary>
        /// 식사값을 결제한다: 주문 품목 정가 합계(밸런스 문서 §3)를 지갑(MoneyManager)에 넣고,
        /// 테이블에 남은 트레이 위로 "+$" 팝업을 띄운다. 이탈 손님은 이 경로를 타지 않으므로 수입이 없다.
        /// </summary>
        private void PayForMeal(Vector3 popupPosition)
        {
            if (CurrentOrder == null)
            {
                return;
            }

            int total = 0;
            foreach (MenuItemData item in CurrentOrder.Items)
            {
                if (item != null)
                {
                    total += item.price;
                }
            }

            if (total <= 0)
            {
                return;
            }

            MoneyManager.Add(total);
            DailyStats.AddRevenue(total); // 취침 정산서의 "오늘 매출" 집계
            MoneyPopup.Show(popupPosition, total);
            GameSfx.PlayPayment(); // 돈 들어오는 효과음 (먹튀 검거 시 결제도 같은 경로)
        }

        /// <summary>
        /// 먹튀 발동 판정. 경보기(DineDashAlert)가 없는 씬에서는 전역 Random을 소비하지 않고
        /// 즉시 false — ServeMode 평가 하네스의 무작위 결정론(동일 시드 재현)을 깨지 않기 위함이다.
        /// </summary>
        private bool ShouldDineDash()
        {
            if (!DineDashAlert.Exists || TimeManager.Instance == null || TimeManager.Instance.Day < _dineDashMinDay)
            {
                return false;
            }
            return UnityEngine.Random.value < _dineDashChance;
        }

        /// <summary>
        /// 먹튀 시작: 결제를 건너뛰고 어두운 틴트 + 빠른 걸음으로 도주하며 경보를 울린다.
        /// 문에 도달하면 일반 퇴장과 같은 경로로 소멸한다 (그 밥값은 그대로 손실).
        /// </summary>
        private void StartDineDash()
        {
            IsDineDashing = true;
            _moveSpeed *= _dineDashSpeedMultiplier;

            // 수상한 손님 연출 — BecomeAngry와 같은 규약(MaterialPropertyBlock)으로 공유 머티리얼 오염 방지
            var sneakyTint = new MaterialPropertyBlock();
            sneakyTint.SetColor("_Color", new Color(0.55f, 0.5f, 0.7f));
            foreach (Renderer bodyRenderer in GetComponentsInChildren<Renderer>())
            {
                bodyRenderer.SetPropertyBlock(sneakyTint);
            }

            Debug.Log($"[Customer] {name}: 먹튀 도주 시작!");
            DineDashAlert.Trigger(this);
        }

        /// <summary>
        /// 대걸레 타격 반응 — 먹튀범은 필요 타수(_dineDashHitsRequired)를 채워야 검거된다.
        /// 검거되면 그 자리에서 밥값을 내고(결제음 포함) 빠른 걸음 그대로 도망치듯 퇴장한다.
        /// 일반 손님은 반응하지 않는다.
        /// </summary>
        public void OnMopWhacked()
        {
            if (!IsDineDashing)
            {
                return;
            }

            // 매 타격마다 붉게 번쩍 — 피드백. 코루틴이 끝날 때 상태에 맞는 틴트로 알아서 복귀한다
            StartCoroutine(FlashHitTint());
            GameSfx.PlayDineDashHurt(); // 맞을 때마다 비명 (2종 랜덤)

            _dineDashHitCount++;
            if (_dineDashHitCount < _dineDashHitsRequired)
            {
                Debug.Log($"[Customer] {name}: 먹튀범 타격 {_dineDashHitCount}/{_dineDashHitsRequired}");
                return;
            }

            IsDineDashing = false;
            PayForMeal(transform.position + Vector3.up * 1.7f);
            StartCoroutine(KnockdownRoutine());
            Debug.Log($"[Customer] {name}: 먹튀 검거 — 밥값 지불, 넘어짐");
        }

        /// <summary>
        /// 검거 넘어짐 연출: 뒤로 쿵 넘어졌다가 잠시 뻗은 뒤, 일어나서 더 빠른 걸음으로
        /// 후다닥 도망친다. 누워 있는 동안 Update(FSM)가 멈춰 이동하지 않는다.
        /// </summary>
        private System.Collections.IEnumerator KnockdownRoutine()
        {
            _isKnockedDown = true;
            Quaternion upright = transform.rotation;
            Quaternion fallen = upright * Quaternion.Euler(-90f, 0f, 0f); // 발을 축으로 뒤로 벌렁

            // 낙하 — 진행도를 제곱해 뒤로 갈수록 빨라지는 "힘 풀려 쓰러지는" 느낌
            float elapsed = 0f;
            while (elapsed < KNOCKDOWN_FALL_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / KNOCKDOWN_FALL_SECONDS);
                transform.rotation = Quaternion.Slerp(upright, fallen, progress * progress);
                yield return null;
            }
            transform.rotation = fallen;

            yield return new WaitForSeconds(KNOCKDOWN_STAY_SECONDS);

            // 기상 — easeOut으로 벌떡 일어난다
            elapsed = 0f;
            while (elapsed < KNOCKDOWN_RISE_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / KNOCKDOWN_RISE_SECONDS);
                transform.rotation = Quaternion.Slerp(fallen, upright, 1f - (1f - progress) * (1f - progress));
                yield return null;
            }
            transform.rotation = upright;

            _isKnockedDown = false;
            _moveSpeed *= FLEE_SPEED_MULTIPLIER; // 창피해서 후다닥 — 남은 퇴장 길을 더 빨리 걷는다
        }

        /// <summary>
        /// 타격 피드백 — 잠깐 붉게 물들었다가, 아직 도주 중이면 도주 틴트(어두운 보라)로,
        /// 검거됐으면 원래 색으로 돌아온다.
        /// </summary>
        private System.Collections.IEnumerator FlashHitTint()
        {
            var hitTint = new MaterialPropertyBlock();
            hitTint.SetColor("_Color", new Color(1f, 0.35f, 0.3f));
            foreach (Renderer bodyRenderer in GetComponentsInChildren<Renderer>())
            {
                bodyRenderer.SetPropertyBlock(hitTint);
            }

            yield return new WaitForSeconds(0.25f);

            var restoreTint = new MaterialPropertyBlock(); // 빈 블록 = 오버라이드 해제 (원래 색)
            if (IsDineDashing)
            {
                restoreTint.SetColor("_Color", new Color(0.55f, 0.5f, 0.7f)); // 아직 도주 중 — 수상한 틴트 유지
            }
            foreach (Renderer bodyRenderer in GetComponentsInChildren<Renderer>())
            {
                bodyRenderer.SetPropertyBlock(restoreTint);
            }
        }

        /// <summary>
        /// 식사를 마무리한다: 트레이 위 음식 모형만 정리하고, 트레이는 콜라이더를 되살려
        /// 테이블에 남긴다 — 이후 플레이어가 빈손 F로 회수할 수 있다.
        /// </summary>
        private void FinishMeal()
        {
            if (_deliveredFoods != null)
            {
                foreach (GameObject food in _deliveredFoods)
                {
                    if (food != null)
                    {
                        Destroy(food);
                    }
                }
                _deliveredFoods = null;
            }

            if (_deliveredTray != null)
            {
                // 서빙 시점(ServingTray)에 식사 중 회수를 막으려 꺼둔 콜라이더를 되살린다
                foreach (Collider trayCollider in _deliveredTray.GetComponentsInChildren<Collider>())
                {
                    trayCollider.enabled = true;
                }
                _deliveredTray = null;
            }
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

            // 먹튀범(미검거)은 소멸 지점에서 바로 사라지지 않고 잠깐 더 걸어간다 —
            // 매장 밖까지 쫓아가서 잡을 마지막 기회를 준다 (총 체감 약 2초)
            if (IsDineDashing && _postExitLinger < _dineDashLingerSeconds)
            {
                _postExitLinger += Time.deltaTime;
                transform.position += transform.forward * (_moveSpeed * Time.deltaTime);
                return;
            }

            // 길가 소멸 지점 도착: 스포너에게 정리를 위임한다
            _onDespawn?.Invoke(this);
        }

        /// <summary>
        /// 영업 마감 등 외부 사정으로 손님을 즉시 퇴장시킨다. 접수된 주문은 취소된다.
        /// (좌석 미배정 상태 — 밖 대기/입장 중 — 도 안전하게 처리한다)
        /// </summary>
        public void ForceLeave()
        {
            if (State == CustomerState.Leaving)
            {
                return;
            }

            if (CurrentOrder != null)
            {
                CurrentOrder.Cancel();
            }
            Debug.Log($"[Customer] {name}: 영업 마감으로 퇴장");
            BeginLeaving();
        }

        /// <summary>
        /// 화나서 퇴장하는 손님의 연출: 몸 전체를 붉게 물들이고 걸음을 빠르게 해
        /// "씩씩대며 나가는" 인상을 준다. 머리 위 화남 표시(!!)는 상태 UI가 IsAngryLeaving으로 띄운다.
        /// </summary>
        private void BecomeAngry()
        {
            IsAngryLeaving = true;

            // 공유 머티리얼을 건드리지 않도록 MaterialPropertyBlock으로 렌더러별 틴트만 입힌다
            var angryTint = new MaterialPropertyBlock();
            angryTint.SetColor("_Color", new Color(1f, 0.45f, 0.4f));
            foreach (Renderer bodyRenderer in GetComponentsInChildren<Renderer>())
            {
                bodyRenderer.SetPropertyBlock(angryTint);
            }

            _moveSpeed *= 1.6f; // 씩씩대며 빠르게 나간다
        }

        private void BeginLeaving()
        {
            // 방어: 계산대 줄에 서 있던 중 퇴장하는 경우 대기열에서 빠져 뒷사람이 막히지 않게 한다
            if (_orderCounter != null)
            {
                _orderCounter.LeaveQueue(this);
            }

            // 방어: 식사 정리(FinishMeal)를 거치지 않고 퇴장하는 예외 상황에도
            // 음식 모형이 남거나 트레이 콜라이더가 꺼진 채 방치되지 않게 한다
            FinishMeal();

            // 퇴장 시작 시점에 좌석을 반납해 다음 손님이 배정될 수 있게 한다
            // (마감 강제 퇴장 등 좌석을 배정받기 전에 나가는 손님은 반납할 좌석이 없다)
            if (_seat != null)
            {
                _seat.Release();
            }
            _passedApproach = _seat == null || _hasSeatEntry; // 좌석이 없으면 접근점 경유 없이 바로 정문으로 나간다
            _passedSeatEntry = false; // 좌석 진입 지점도 역방향으로 재사용
            // 정문 경유지를 역방향(매장 안→길가)으로 재사용한다. 아직 입장 중이던 손님
            // (마감 강제 퇴장 등)은 지나온 경유지까지만 되짚는다 — 매장 안까지 들어갔다
            // 나오는 동선(마감 후 입장처럼 보이는 문제)을 만들지 않는다.
            _doorIndex = Mathf.Min(_doorIndex, _doorPath.Length) - 1;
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
