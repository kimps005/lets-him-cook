using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 한 건의 주문에 대해 배선대에 실제로 나갈 "배식 케이스".
    /// AI 학습 데이터에 정상 케이스뿐 아니라 오류 케이스(잘못된 번호표/잘못된 음식)도
    /// 섞여야 하므로(요구사항 4), 배식 시점에 케이스 종류를 함께 결정한다.
    /// </summary>
    public struct ServeCase
    {
        /// <summary>손님이 실제로 받은 주문 번호 (정답 — OrderManager가 발급).</summary>
        public int correctNumber;

        /// <summary>트레이 번호표에 실제로 표시될 번호 — 오입력 케이스면 정답과 다르다.</summary>
        public int displayedNumber;

        /// <summary>음식이 주문과 다르게 나온 케이스 여부 (오배식).</summary>
        public bool isWrongFood;

        /// <summary>번호표가 잘못 표시된 케이스 여부 (오입력).</summary>
        public bool IsWrongNumber => correctNumber != displayedNumber;
    }

    /// <summary>
    /// 서빙 모드 오류 케이스 생성기 — 주문 번호 자체는 본편 OrderManager가 발급하므로,
    /// 여기서는 "요리사의 실수"를 확률로 시뮬레이션한다: 번호표 오입력 / 음식 오배식.
    /// 케이스 정보는 DatasetCapture의 상태 로그에 정답 라벨로 기록될 수 있다.
    /// 씬에 1개만 존재한다고 가정한다 (싱글턴 규약).
    /// </summary>
    public class OrderNumberManager : MonoBehaviour
    {
        private const int MINIMUM_ORDER_NUMBER = 1;
        private const int MAXIMUM_ORDER_NUMBER = 16;

        /// <summary>씬 어디서나 접근하는 싱글턴 인스턴스.</summary>
        public static OrderNumberManager Instance { get; private set; }

        [Header("오류 케이스 생성 확률 (0~1)")]
        [Tooltip("번호표가 정답과 다른 번호로 표시될 확률 — 오입력 케이스")]
        [Range(0f, 1f)]
        [SerializeField] private float _wrongNumberChance = 0f;

        [Tooltip("주문과 다른 음식이 나올 확률 — 오배식 케이스")]
        [Range(0f, 1f)]
        [SerializeField] private float _wrongFoodChance = 0f;

        private void Awake()
        {
            // 싱글턴 중복 생성 방어
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[OrderNumberManager] 중복 인스턴스를 무시합니다.", this);
                return;
            }
            Instance = this;

            OrderManager orders = OrderManager.Instance != null
                ? OrderManager.Instance
                : FindFirstObjectByType<OrderManager>();
            if (orders == null ||
                !orders.TryConfigureOrderNumberRange(
                    MINIMUM_ORDER_NUMBER,
                    MAXIMUM_ORDER_NUMBER))
            {
                Debug.LogError(
                    "[OrderNumberManager] 수집 모드 주문 번호 범위(1~16)를 설정하지 못했습니다.",
                    this);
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
        /// 주문 1건에 대한 배식 케이스를 생성한다 — 배선대 배식 시점에 호출.
        /// </summary>
        /// <param name="correctNumber">본편 OrderManager가 발급한 실제 주문 번호</param>
        public ServeCase CreateServeCase(int correctNumber)
        {
            var serveCase = new ServeCase
            {
                correctNumber = correctNumber,
                displayedNumber = correctNumber,
                isWrongFood = Random.value < _wrongFoodChance,
            };

            // 오입력 케이스: 정답과 겹치지 않는 번호를 골라 표시 번호를 바꾼다
            if (Random.value < _wrongNumberChance)
            {
                serveCase.displayedNumber = PickWrongNumber(correctNumber);
            }

            return serveCase;
        }

        /// <summary>정답과 다른 그럴듯한 번호를 고른다 (±1~3 범위, 1~16 순환).</summary>
        private int PickWrongNumber(int correct)
        {
            int offset = Random.Range(1, 4) * (Random.value < 0.5f ? -1 : 1);
            int rangeSize = MAXIMUM_ORDER_NUMBER - MINIMUM_ORDER_NUMBER + 1;
            int wrong = correct + offset;
            while (wrong < MINIMUM_ORDER_NUMBER)
            {
                wrong += rangeSize;
            }
            while (wrong > MAXIMUM_ORDER_NUMBER)
            {
                wrong -= rangeSize;
            }

            return wrong;
        }
    }
}
