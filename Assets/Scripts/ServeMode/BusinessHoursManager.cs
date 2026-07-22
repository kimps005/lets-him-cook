using System;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 영업시간 관리 — 게임 내 시계를 10:00에서 18:00까지 진행시킨다.
    /// - 18:00에 도달하면 시계가 멈추고(마감), Canvas_Operator의 '다음날' 버튼으로만
    ///   다음날 10:00으로 넘어간다 (요구사항: 자동 진행 없음, 수동 버튼).
    /// - 시계는 데이터 수집자(운영자)용 정보이므로 AI 캡처 화면에는 노출하지 않는다.
    /// 씬에 1개만 존재한다고 가정한다 (OrderManager와 동일한 싱글턴 규약).
    /// </summary>
    public class BusinessHoursManager : MonoBehaviour
    {
        /// <summary>씬 어디서나 접근하는 싱글턴 인스턴스.</summary>
        public static BusinessHoursManager Instance { get; private set; }

        private const int OPEN_HOUR = 10;   // 영업 시작 10:00
        private const int CLOSE_HOUR = 18;  // 영업 종료 18:00

        [Header("시간 진행 설정")]
        [Tooltip("현실 1초당 흐르는 게임 내 분(minute) — 예: 8이면 하루(8시간)가 현실 1분에 끝난다")]
        [SerializeField] private float _gameMinutesPerRealSecond = 1f;

        /// <summary>현재 일차 (1일차부터 시작).</summary>
        public int Day { get; private set; } = 1;

        /// <summary>영업 중 여부 — 18:00 도달 시 false (마감 상태).</summary>
        public bool IsOpen { get; private set; } = true;

        /// <summary>18:00 도달(마감) 순간 1회 발생하는 이벤트.</summary>
        public event Action OnClosingTime;

        // 영업 시작 이후 흐른 게임 내 분 (0 = 10:00, 480 = 18:00)
        private float _elapsedGameMinutes;

        /// <summary>운영자 UI 시계 표시용 문자열 (예: "1일차 13:42").</summary>
        public string CurrentTimeText
        {
            get
            {
                int totalMinutes = Mathf.FloorToInt(_elapsedGameMinutes);
                int hour = OPEN_HOUR + totalMinutes / 60;
                int minute = totalMinutes % 60;
                return $"{Day}일차 {hour:00}:{minute:00}";
            }
        }

        private void Awake()
        {
            // 싱글턴 중복 생성 방어
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[BusinessHoursManager] 중복 인스턴스를 무시합니다.", this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            // 마감 상태에서는 시계가 흐르지 않는다 — '다음날' 버튼만 상태를 되돌릴 수 있다
            if (!IsOpen)
            {
                return;
            }

            _elapsedGameMinutes += _gameMinutesPerRealSecond * Time.deltaTime;

            // 18:00 도달 → 마감 처리 (경계값을 넘지 않도록 클램프)
            float closeMinutes = (CLOSE_HOUR - OPEN_HOUR) * 60f;
            if (_elapsedGameMinutes >= closeMinutes)
            {
                _elapsedGameMinutes = closeMinutes;
                IsOpen = false;
                OnClosingTime?.Invoke();
            }
        }

        /// <summary>
        /// 다음날 10:00으로 전환한다 — Canvas_Operator의 '다음날' 버튼이 호출.
        /// 마감(18:00) 상태가 아니면 무시한다 (영업 중 실수로 하루를 날리는 것 방지).
        /// </summary>
        public void AdvanceToNextDay()
        {
            if (IsOpen)
            {
                Debug.LogWarning("[BusinessHoursManager] 아직 영업 중이라 다음날로 넘어갈 수 없습니다.");
                return;
            }

            Day++;
            _elapsedGameMinutes = 0f;
            IsOpen = true;
        }
    }
}
