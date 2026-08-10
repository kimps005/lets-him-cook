using System;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 하루의 단계.
    /// </summary>
    public enum DayPhase
    {
        Preparation, // 08:00~10:00 — 재고 정리/재료 손질 (손님 없음)
        Open,        // 10:00~18:00 — 영업 (17:30 주문 마감)
        Closed       // 18:00~      — 마감 (시계 정지, 재료 신청 후 집에서 취침 → 다음날)
    }

    /// <summary>
    /// 게임 내 하루 시계를 관리하는 싱글턴.
    /// 준비(08→10시)는 현실 5분, 영업(10→18시)은 현실 10분으로 단계마다 배속이 다르며,
    /// 18시에 시계가 멈추고(마감) 집에서 자면(SleepToNextDay) 다음날 08시로 넘어간다.
    /// 스포너/조명/HUD 등은 이벤트와 CurrentHour를 구독한다.
    /// </summary>
    public class TimeManager : MonoBehaviour
    {
        public static TimeManager Instance { get; private set; }

        // 하루 일정 상수 (기획: 준비 08~10시, 영업 10~18시, 주문 마감 17:30)
        private const float DAY_START_HOUR = 8f;
        private const float OPEN_HOUR = 10f;
        private const float LAST_ORDER_HOUR = 17.5f;
        private const float CLOSE_HOUR = 18f;
        private const float MIDNIGHT_HOUR = 24f;
        private const float HOME_MORNING_HOUR = 32f; // 다음 날 08:00을 연속 시간축으로 표현

        /// <summary>
        /// 플레이 분량의 마지막 날. 이 날의 영업을 마치고 잠들면 한 판이 끝난다.
        /// 하루가 현실 15분(준비 5 + 영업 10)이므로 10일 = 약 2시간 30분.
        /// </summary>
        public const int FINAL_DAY = 10;

        [Header("단계별 현실 소요 시간(분)")]
        [Tooltip("준비 시간(08~10시)이 현실에서 걸리는 분")]
        [SerializeField] private float _preparationRealMinutes = 5f;

        [Tooltip("영업 시간(10~18시)이 현실에서 걸리는 분")]
        [SerializeField] private float _openRealMinutes = 10f;

        [Tooltip("마감 후 시간(18~24시)이 현실에서 걸리는 분 — 24시까지 귀가하지 않으면 길에서 쓰러진다")]
        [SerializeField] private float _closedRealMinutes = 5f;

        [Header("테스트 키")]
        [Tooltip("준비 단계에서 누르면 즉시 10:00 오픈으로 점프 (테스트용)")]
        [SerializeField] private KeyCode _debugOpenKey = KeyCode.F8;

        [Tooltip("꾹 누르는 동안 월드 전체(시계·손님·차량·조리 등)가 배속으로 흐른다 (테스트용)")]
        [SerializeField] private KeyCode _debugFastKey = KeyCode.F9;

        [Tooltip("월드 배속 배율 (Time.timeScale) — 너무 높으면 물리/이동이 불안정해진다")]
        [SerializeField] private float _debugFastMultiplier = 5f;

        [Tooltip("꾹 누르는 동안 게임 시계만 배속으로 흐른다 — 월드(손님/조리 등)는 정상 속도 (테스트용)")]
        [SerializeField] private KeyCode _debugClockFastKey = KeyCode.F7;

        [Tooltip("시계 전용 배속 배율 — 시계만 빨라지므로 높게 잡아도 안전하다")]
        [SerializeField] private float _debugClockFastMultiplier = 50f;

        /// <summary>현재 게임 시각 (시 단위, 예: 17.5 = 17시 30분).</summary>
        public float CurrentHour { get; private set; } = DAY_START_HOUR;

        /// <summary>1일차부터 시작하는 날짜.</summary>
        public int Day { get; private set; } = 1;

        /// <summary>오늘이 마지막 날인지 — 오늘 밤 취침하면 한 판이 끝난다.</summary>
        public bool IsFinalDay => Day >= FINAL_DAY;

        /// <summary>현재 하루 단계.</summary>
        public DayPhase Phase { get; private set; } = DayPhase.Preparation;

        /// <summary>신규 손님 주문을 받을 수 있는 시간대인지 (영업 중 & 17:30 이전).</summary>
        public bool IsOpenForOrders => Phase == DayPhase.Open && CurrentHour < LAST_ORDER_HOUR;

        /// <summary>
        /// 퇴근(취침) 가능 여부 — 마감 시간이 지났고, 접수된 주문이 전부 처리(완료/취소)된 상태.
        /// 마감 전에 받은 주문은 다 처리해야 집에 갈 수 있다.
        /// </summary>
        public bool CanSleep => Phase == DayPhase.Closed &&
            (OrderManager.Instance == null || OrderManager.Instance.ActiveOrderCount == 0);

        /// <summary>영업 시작(10:00) 시각에 1회 발행 — OPEN 안내 표시 등이 구독한다.</summary>
        public event Action BusinessOpened;

        /// <summary>주문 마감(17:30) 시각에 1회 발행 — 스포너가 미주문 손님을 정리한다.</summary>
        public event Action LastOrderReached;

        /// <summary>영업 종료(18:00) 시각에 1회 발행 — 스포너가 남은 손님을 정리한다.</summary>
        public event Action BusinessClosed;

        /// <summary>취침 후 새로운 날(08:00)이 시작될 때 발행 — 택배 배달 등이 구독한다.</summary>
        public event Action DayStarted;

        /// <summary>자정(24:00) 도달 시 1회 발행 — 귀가 실패(노숙 쓰러짐) 연출이 구독한다.</summary>
        public event Action MidnightReached;

        /// <summary>집에서 야간 시간이 다음 날 08:00에 도달했을 때 1회 발행.</summary>
        public event Action HomeMorningReached;

        private bool _lastOrderNotified;
        private bool _midnightNotified;
        private bool _isClockPaused;
        private bool _isHomeOvernight;
        private Scripts.Home_Entrance _home;

        /// <summary>마감 후 집 안에서 다음 날 아침까지 시간이 흐르는 상태.</summary>
        public bool IsHomeOvernight => _isHomeOvernight;

        /// <summary>귀가한 플레이어의 야간 시계를 다음 날 08:00까지 연속 진행시킨다.</summary>
        public void BeginHomeOvernight()
        {
            if (Phase != DayPhase.Closed)
            {
                return;
            }

            _isHomeOvernight = true;
            _midnightNotified = false;
            _isClockPaused = false;
        }

        /// <summary>
        /// 시계를 멈춘다/재개한다 — 취침 정산서를 띄운 동안처럼 "플레이어가 조작할 수 없는
        /// 구간"에서 시각이 흘러가지 않게 한다. Time.timeScale과 달리 시계만 멈추므로
        /// 정산서의 인쇄 연출·카운트업은 그대로 진행된다.
        /// </summary>
        public void SetClockPaused(bool paused)
        {
            _isClockPaused = paused;
        }

        private void Awake()
        {
            // 싱글턴 중복 생성 방어
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // 이어하기(Continue)로 진입했다면 저장된 진행도를 복원한다.
            // 새 게임이면 PendingLoad 가 false 이므로 기본값(1일차 08:00 준비 단계)으로 시작한다.
            if (SaveManager.PendingLoad)
            {
                RestoreFromSave();
                SaveManager.PendingLoad = false; // 복원은 1회만 수행
            }

            // 게임 씬을 시작할 때(새 게임/이어하기 모두) 오늘 통계를 항상 0에서 시작한다 —
            // 메인 메뉴로 나갔다가 다시 들어와도 이전 세션의 집계(정적 상태)가 이월되어
            // 정산서 손님 수가 실제보다 많게 표시되는 문제를 막는다.
            // (손님·주문 실물은 저장/복원 대상이 아니므로 통계도 씬 시작 기준이 맞다)
            DailyStats.ResetDay();
        }

        private void Start()
        {
            _home = FindFirstObjectByType<Scripts.Home_Entrance>();
        }

        /// <summary>
        /// SaveManager 에 저장된 진행도(며칠차/시각/단계)를 현재 상태에 주입한다.
        /// 값만 복원하며, 저장 시점의 손님·주문 등 씬 오브젝트 상태는 복원 대상이 아니다.
        /// </summary>
        private void RestoreFromSave()
        {
            if (!SaveManager.TryGetSavedProgress(SaveManager.CurrentSlot, out int day, out float hour, out int phaseInt))
            {
                return; // 세이브가 없으면 기본값 유지
            }

            Day = Mathf.Max(1, day);
            CurrentHour = hour;
            // 보유 현금도 함께 되살린다 — 일세·일급이 매일 누적되는 구조라 잔액이 이어지지 않으면
            // 이어하기가 사실상 새 게임이 된다 (방 상태는 RoomDecor가 스스로 복원한다)
            MoneyManager.RestoreBalance(SaveManager.GetSavedMoney(SaveManager.CurrentSlot));
            // 저장된 정수가 정의되지 않은 enum 값이 되지 않도록 유효 범위로 방어
            Phase = (DayPhase)Mathf.Clamp(phaseInt, (int)DayPhase.Preparation, (int)DayPhase.Closed);

            // 영업 단계에서 이미 주문 마감(17:30)을 지난 시점에 저장했다면,
            // 복원 직후 Update 가 마감 이벤트를 중복 발행하지 않도록 플래그를 맞춰둔다.
            _lastOrderNotified = Phase == DayPhase.Open && CurrentHour >= LAST_ORDER_HOUR;

            Debug.Log($"[TimeManager] 이어하기 — {Day}일차 {GetClockText()} ({Phase}) 복원");
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f; // F9를 누른 채 씬이 바뀌어도 배속이 남지 않게 복원
            }
        }

        private void Update()
        {
            // 테스트 키: F9 — 꾹 누르는 동안 월드 전체 배속 (Time.timeScale).
            // 시계·손님 이동·인내심·차량·조리 등 deltaTime/물리 기반의 모든 시스템이 같은 배율로 빨라진다.
            // 마감 단계에서 키를 떼도 1배로 복원돼야 하므로 아래 Closed 조기 반환보다 먼저 처리한다.
            float targetTimeScale = Input.GetKey(_debugFastKey) ? Mathf.Max(1f, _debugFastMultiplier) : 1f;
            if (!Mathf.Approximately(Time.timeScale, targetTimeScale))
            {
                Time.timeScale = targetTimeScale;
            }

            // 시계 정지 구간(정산서 표시 중, 집 안에 있는 동안)에서는 시각을 진행시키지 않는다 —
            // 플레이어가 정산서를 닫지 않고 있는 사이에 혼자 아침이 지나 영업이 시작되던 버그 방지.
            // 배속 키 처리 뒤에 두어야 정지 중에 F9를 떼도 timeScale이 정상 복원된다.
            if (_isClockPaused)
            {
                return;
            }

            // 마감 단계: 자정까지 시계가 계속 흐른다 — 24시 전에 취침(SleepToNextDay)하지 않으면
            // MidnightReached가 발행되어 노숙 쓰러짐 연출로 이어진다
            if (Phase == DayPhase.Closed)
            {
                UpdateClosedClock();
                return;
            }

            // 테스트 키: F8 — 준비 단계를 건너뛰고 즉시 10:00으로 점프 (아래 전이 판정이 곧바로 오픈 처리한다)
            if (Phase == DayPhase.Preparation && (_home == null || !_home.IsInRoom)
                && Input.GetKeyDown(_debugOpenKey))
            {
                CurrentHour = OPEN_HOUR;
                Debug.Log("[TimeManager] (테스트) F8 — 10:00으로 점프");
            }

            // 단계별 배속: (게임 시간 폭) / (현실 소요 초)
            float hoursPerSecond = Phase == DayPhase.Preparation
                ? (OPEN_HOUR - DAY_START_HOUR) / (_preparationRealMinutes * 60f)
                : (CLOSE_HOUR - OPEN_HOUR) / (_openRealMinutes * 60f);

            // 테스트 키: F7 — 꾹 누르는 동안 게임 시계만 배속 (월드는 정상 속도)
            if (Input.GetKey(_debugClockFastKey))
            {
                hoursPerSecond *= Mathf.Max(1f, _debugClockFastMultiplier);
            }

            // F9 배속은 Time.timeScale로 적용되므로 deltaTime 기반인 시계도 자동으로 함께 빨라진다
            CurrentHour += hoursPerSecond * Time.deltaTime;

            // 단계 전이 판정 (경계 시각을 지나치면 정확히 경계로 스냅)
            if (Phase == DayPhase.Preparation && CurrentHour >= OPEN_HOUR)
            {
                Phase = DayPhase.Open;
                Debug.Log($"[TimeManager] {Day}일차 영업 시작 (10:00)");
                BusinessOpened?.Invoke();
            }
            else if (Phase == DayPhase.Open)
            {
                if (!_lastOrderNotified && CurrentHour >= LAST_ORDER_HOUR)
                {
                    _lastOrderNotified = true;
                    Debug.Log($"[TimeManager] 주문 마감 (17:30) — 신규 주문 접수 중지");
                    LastOrderReached?.Invoke();
                }

                if (CurrentHour >= CLOSE_HOUR)
                {
                    CurrentHour = CLOSE_HOUR;
                    Phase = DayPhase.Closed;
                    Debug.Log($"[TimeManager] 영업 종료 (18:00)");
                    BusinessClosed?.Invoke();
                }
            }
        }

        /// <summary>
        /// 마감(18~24시) 동안 시계를 진행시킨다. 자정에 도달하면 시계를 24:00에 고정하고
        /// MidnightReached를 1회 발행한다 — 이후 취침 처리로만 다음날로 넘어간다.
        /// </summary>
        private void UpdateClosedClock()
        {
            if (_midnightNotified)
            {
                return; // 자정 도달 후에는 쓰러짐 연출(강제 취침)을 기다린다
            }

            float endHour = _isHomeOvernight ? HOME_MORNING_HOUR : MIDNIGHT_HOUR;
            float hoursPerSecond = (endHour - CLOSE_HOUR) / (Mathf.Max(0.1f, _closedRealMinutes) * 60f);
            if (Input.GetKey(_debugClockFastKey))
            {
                hoursPerSecond *= Mathf.Max(1f, _debugClockFastMultiplier); // F7 시계 배속은 마감 시간대에도 동작
            }
            CurrentHour += hoursPerSecond * Time.deltaTime;

            if (CurrentHour >= endHour)
            {
                CurrentHour = endHour;
                _midnightNotified = true;
                if (_isHomeOvernight)
                {
                    _isClockPaused = true;
                    Debug.Log("[TimeManager] 귀가 후 다음 날 아침(08:00) 도달 — 시계 정지");
                    HomeMorningReached?.Invoke();
                }
                else
                {
                    Debug.Log("[TimeManager] 자정(24:00) — 플레이어 귀가 실패, 노숙 쓰러짐");
                    MidnightReached?.Invoke();
                }
            }
        }

        /// <summary>
        /// 취침 처리: 다음날 08:00으로 넘어간다 (Home_Entrance의 암전 중에 호출된다).
        /// 마감 전이거나 처리 안 된 주문이 남아 있으면 무시한다 — 받은 주문은 다 처리해야 퇴근할 수 있다.
        /// 단, 자정 강제 취침(force)은 이 조건을 건너뛴다 — 남은 주문은 호출부가 미리 취소한다.
        /// </summary>
        public void SleepToNextDay(bool force = false)
        {
            if (!force && !CanSleep)
            {
                if (Phase == DayPhase.Closed)
                {
                    Debug.Log($"[TimeManager] 아직 처리할 주문이 {OrderManager.Instance.ActiveOrderCount}건 남아 퇴근할 수 없습니다");
                }
                return;
            }

            Day++;
            CurrentHour = DAY_START_HOUR;
            Phase = DayPhase.Preparation;
            _lastOrderNotified = false;
            _midnightNotified = false;
            _isHomeOvernight = false;

            // 하루 통계 리셋 — 취침 정산서(Home_Entrance)는 이 호출 "전"에 오늘 값을 읽어 표시한다
            DailyStats.ResetDay();

            // 하루 단위 자동 저장: 하루를 마치고 다음날 아침으로 넘어온 시점이 저장 지점이다.
            // (스타듀 밸리 방식 — 수시 저장을 없애고 취침 = 저장으로 통일)
            SaveManager.SaveCurrentGame();

            Debug.Log($"[TimeManager] {Day}일차 아침 (08:00) — 재고 정리 시간");
            DayStarted?.Invoke();
        }

        /// <summary>HUD 표기용 "HH:MM" 문자열.</summary>
        public string GetClockText()
        {
            float displayHour = CurrentHour >= MIDNIGHT_HOUR ? CurrentHour - MIDNIGHT_HOUR : CurrentHour;
            int hour = Mathf.FloorToInt(displayHour);
            int minute = Mathf.FloorToInt((displayHour - hour) * 60f);
            return $"{hour:D2}:{minute:D2}";
        }
    }
}
