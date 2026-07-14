using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 손님 머리 위 상태 표시 담당 — 주문번호 배지와 인내심 게이지.
    /// 월드 스페이스 캔버스를 코드로 조립하며, 매 프레임 Customer 상태를 폴링해 갱신한다.
    /// </summary>
    [RequireComponent(typeof(Customer))]
    public class CustomerStatusUI : MonoBehaviour
    {
        /// <summary>게이지 채움 바의 최대 폭(px).</summary>
        private const float FILL_MAX_WIDTH = 86f;

        [Header("배치")]
        [Tooltip("캔버스 기준 높이 (머리 위)")]
        [SerializeField] private float _headHeight = 2.7f;

        [Header("인내심 게이지 색상")]
        [SerializeField] private Color _patienceFullColor = new Color(0.3f, 0.85f, 0.3f);
        [SerializeField] private Color _patienceEmptyColor = new Color(0.9f, 0.25f, 0.2f);

        [Header("주문번호 배지 색상 (불만 상태 표시)")]
        [SerializeField] private Color _badgeNormalColor = new Color(0.12f, 0.12f, 0.14f, 0.85f);
        [SerializeField] private Color _badgeGrumbleColor = new Color(0.85f, 0.22f, 0.20f, 0.9f);

        private Customer _customer;
        private UnityEngine.Camera _mainCamera;
        private Transform _canvasRoot;
        private GameObject _patienceRoot;
        private RectTransform _patienceFill;
        private Image _patienceFillImage;
        private GameObject _numberBadgeRoot;
        private Image _numberBadgeBackground;
        private Text _numberText;
        private bool _numberAssigned;

        private void Awake()
        {
            _customer = GetComponent<Customer>();
            BuildCanvas();
        }

        private void Start()
        {
            // 매 프레임 Camera.main 탐색을 피하기 위해 1회 캐싱한다
            _mainCamera = UnityEngine.Camera.main;
        }

        private void Update()
        {
            // 배지/게이지는 음식 대기 중에만 표시한다
            bool showStatus = _customer.State == CustomerState.WaitingForFood && _customer.CurrentOrder != null;
            SetVisible(showStatus);
            if (!showStatus)
            {
                return;
            }

            // 주문 확정 후 최초 1회만 주문번호를 할당한다
            if (!_numberAssigned)
            {
                _numberText.text = _customer.CurrentOrder.Number.ToString();
                _numberAssigned = true;
            }

            // 불만 상태(기본 대기 초과 후 추가 10초)면 배지를 붉게 물들여 표정 변화를 표현한다 (기획서 §5-④)
            _numberBadgeBackground.color = _customer.IsGrumbling ? _badgeGrumbleColor : _badgeNormalColor;

            // 인내심 비율에 따라 바 길이와 색(초록→빨강)을 갱신한다
            float ratio = _customer.PatienceNormalized;
            Vector2 fillSize = _patienceFill.sizeDelta;
            fillSize.x = FILL_MAX_WIDTH * ratio;
            _patienceFill.sizeDelta = fillSize;
            _patienceFillImage.color = Color.Lerp(_patienceEmptyColor, _patienceFullColor, ratio);
        }

        private void LateUpdate()
        {
            // 어느 각도에서든 정면으로 보이도록 카메라와 같은 방향을 바라보는 빌보드 처리
            if (_mainCamera == null || _canvasRoot == null)
            {
                return;
            }
            _canvasRoot.rotation = _mainCamera.transform.rotation;
        }

        /// <summary>월드 스페이스 캔버스(말풍선 + 게이지)를 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("StatusCanvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, _headHeight, 0f);
            _canvasRoot = canvasGo.transform;

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform canvasRect = canvas.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(100f, 130f);
            canvasRect.localScale = Vector3.one * 0.01f; // 100px ≈ 1m

            // 주문번호 배지: 어두운 배경 + 큰 흰색 번호 텍스트 (착석 후 어떤 주문인지 식별용, 불만 상태에서는 붉게 틴트)
            // 머리에 가리지 않도록 캔버스 기준 위쪽(+72px ≈ +0.72m)에 띄운다
            _numberBadgeRoot = CreateUiElement("OrderNumberBadge", canvasRect, new Vector2(0f, 72f), new Vector2(56f, 48f));
            _numberBadgeBackground = _numberBadgeRoot.AddComponent<Image>();
            _numberBadgeBackground.color = _badgeNormalColor;

            GameObject numberGo = CreateUiElement(
                "Number", _numberBadgeRoot.GetComponent<RectTransform>(), Vector2.zero, new Vector2(56f, 48f));
            _numberText = numberGo.AddComponent<Text>();
            _numberText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _numberText.fontSize = 34;
            _numberText.fontStyle = FontStyle.Bold;
            _numberText.color = Color.white;
            _numberText.alignment = TextAnchor.MiddleCenter;
            _numberText.horizontalOverflow = HorizontalWrapMode.Overflow; // 세 자리 이상 번호도 잘리지 않게

            // 인내심 게이지: 어두운 배경 바 + 색상 채움 바 (왼쪽 기준으로 줄어듦)
            _patienceRoot = CreateUiElement("PatienceBar", canvasRect, new Vector2(0f, -28f), new Vector2(90f, 12f));
            Image barBackground = _patienceRoot.AddComponent<Image>();
            barBackground.color = new Color(0f, 0f, 0f, 0.6f);

            GameObject fillGo = CreateUiElement(
                "Fill", _patienceRoot.GetComponent<RectTransform>(), Vector2.zero, new Vector2(FILL_MAX_WIDTH, 8f));
            _patienceFillImage = fillGo.AddComponent<Image>();
            _patienceFillImage.color = _patienceFullColor;
            _patienceFill = fillGo.GetComponent<RectTransform>();
            _patienceFill.pivot = new Vector2(0f, 0.5f);
            _patienceFill.anchoredPosition = new Vector2(-FILL_MAX_WIDTH * 0.5f, 0f);

            SetVisible(false);
        }

        /// <summary>RectTransform 기본 설정을 마친 UI 요소를 생성한다.</summary>
        private GameObject CreateUiElement(string elementName, RectTransform parent, Vector2 anchoredPosition, Vector2 size)
        {
            GameObject go = new GameObject(elementName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return go;
        }

        private void SetVisible(bool visible)
        {
            // SetActive는 비용이 있으므로 상태가 바뀔 때만 호출한다
            if (_numberBadgeRoot.activeSelf != visible)
            {
                _numberBadgeRoot.SetActive(visible);
                _patienceRoot.SetActive(visible);
            }
        }
    }
}
