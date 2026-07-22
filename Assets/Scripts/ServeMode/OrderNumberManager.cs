using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 한 건의 주문에 대해 배선대에 실제로 나갈 "배식 케이스".
    /// AI 학습 데이터에 정상 케이스뿐 아니라 오류 케이스(잘못된 번호표/잘못된 음식)도
    /// 섞여야 하므로(요구사항 4), 생성 시점에 케이스 종류를 함께 결정한다.
    /// </summary>
    public struct ServeCase
    {
        /// <summary>손님이 실제로 받은 주문 번호 (정답).</summary>
        public int correctNumber;

        /// <summary>트레이 번호표에 실제로 표시될 번호 — 오입력 케이스면 정답과 다르다.</summary>
        public int displayedNumber;

        /// <summary>음식이 주문과 다르게 나온 케이스 여부 (오배식).</summary>
        public bool isWrongFood;

        /// <summary>번호표가 잘못 표시된 케이스 여부 (오입력).</summary>
        public bool IsWrongNumber => correctNumber != displayedNumber;
    }

    /// <summary>
    /// 서빙 모드 주문번호 관리 — 손님이 주문하면 번호를 자동 발급하고,
    /// 설정된 확률에 따라 오입력(번호 틀림)/오배식(음식 틀림) 케이스를 섞어 생성한다.
    /// 케이스 정보는 DatasetCapture의 상태 로그에 정답 라벨로 기록된다.
    /// 씬에 1개만 존재한다고 가정한다 (싱글턴 규약).
    /// </summary>
    public class OrderNumberManager : MonoBehaviour
    {
        /// <summary>씬 어디서나 접근하는 싱글턴 인스턴스.</summary>
        public static OrderNumberManager Instance { get; private set; }

        [Header("오류 케이스 생성 확률 (0~1)")]
        [Tooltip("번호표가 정답과 다른 번호로 표시될 확률 — 오입력 케이스")]
        [Range(0f, 1f)]
        [SerializeField] private float _wrongNumberChance = 0.1f;

        [Tooltip("주문과 다른 음식이 나올 확률 — 오배식 케이스")]
        [Range(0f, 1f)]
        [SerializeField] private float _wrongFoodChance = 0.1f;

        // 다음에 발급할 주문 번호 (하루 단위로 1부터 다시 시작)
        private int _nextNumber = 1;

        private void Awake()
        {
            // 싱글턴 중복 생성 방어
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[OrderNumberManager] 중복 인스턴스를 무시합니다.", this);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            // 다음날로 넘어가면 주문 번호를 1부터 다시 발급한다
            if (BusinessHoursManager.Instance != null)
            {
                BusinessHoursManager.Instance.OnClosingTime += () => _nextNumber = 1;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// 새 주문에 대한 배식 케이스를 생성한다 — 손님 주문 접수 시 호출.
        /// 정답 번호는 순차 발급하고, 확률에 따라 오입력/오배식을 섞는다.
        /// </summary>
        public ServeCase CreateServeCase()
        {
            int correct = _nextNumber++;

            var serveCase = new ServeCase
            {
                correctNumber = correct,
                displayedNumber = correct,
                isWrongFood = Random.value < _wrongFoodChance,
            };

            // 오입력 케이스: 정답과 겹치지 않는 번호를 골라 표시 번호를 바꾼다
            if (Random.value < _wrongNumberChance)
            {
                serveCase.displayedNumber = PickWrongNumber(correct);
            }

            return serveCase;
        }

        /// <summary>정답과 다른 그럴듯한 번호를 고른다 (±1~3 범위, 1 미만 방지).</summary>
        private int PickWrongNumber(int correct)
        {
            int offset = Random.Range(1, 4) * (Random.value < 0.5f ? -1 : 1);
            return Mathf.Max(1, correct + offset);
        }
    }
}
