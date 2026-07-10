using Data;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 손님 머리 위 상태 표시 담당 — 주문 말풍선(메뉴 아이콘)과 인내심 게이지.
    /// 월드 스페이스 캔버스를 코드로 조립하며, 매 프레임 Customer 상태를 폴링해 갱신한다.
    /// 아이콘은 팀 공용 유틸(ItemIconGenerator)로 촬영/캐싱한다.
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

        [Header("말풍선 색상 (불만 상태 표시)")]
        [SerializeField] private Color _bubbleNormalColor = new Color(1f, 1f, 1f, 0.85f);
        [SerializeField] private Color _bubbleGrumbleColor = new Color(1f, 0.45f, 0.4f, 0.9f);

        private Customer _customer;
        private UnityEngine.Camera _mainCamera;
        private Transform _canvasRoot;
        private GameObject _bubbleRoot;
        private Image _bubbleBackground;
        private RawImage _menuIcon;
        private GameObject _patienceRoot;
        private RectTransform _patienceFill;
        private Image _patienceFillImage;
        private bool _iconAssigned;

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
            // 말풍선/게이지는 음식 대기 중에만 표시한다
            bool showStatus = _customer.State == CustomerState.WaitingForFood && _customer.CurrentOrder != null;
            SetVisible(showStatus);
            if (!showStatus)
            {
                return;
            }

            // 주문 확정 후 최초 1회만 아이콘을 촬영/할당한다 (이후는 캐시 조회)
            if (!_iconAssigned)
            {
                MenuItemData menu = _customer.CurrentOrder.Menu;
                if (menu != null && menu.resultPrefab != null)
                {
                    _menuIcon.texture = Scripts.UI.ItemIconGenerator.GetIcon(menu.resultPrefab);
                }
                _iconAssigned = true;
            }

            // 불만 상태(기본 대기 초과 후 추가 10초)면 말풍선을 붉게 물들여 표정 변화를 표현한다 (기획서 §5-④)
            _bubbleBackground.color = _customer.IsGrumbling ? _bubbleGrumbleColor : _bubbleNormalColor;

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

            // 말풍선: 반투명 흰 배경 + 메뉴 아이콘 (불만 상태에서는 붉게 틴트)
            _bubbleRoot = CreateUiElement("Bubble", canvasRect, new Vector2(0f, 32f), new Vector2(90f, 90f));
            _bubbleBackground = _bubbleRoot.AddComponent<Image>();
            _bubbleBackground.color = _bubbleNormalColor;

            GameObject iconGo = CreateUiElement(
                "MenuIcon", _bubbleRoot.GetComponent<RectTransform>(), Vector2.zero, new Vector2(78f, 78f));
            _menuIcon = iconGo.AddComponent<RawImage>();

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
            if (_bubbleRoot.activeSelf != visible)
            {
                _bubbleRoot.SetActive(visible);
                _patienceRoot.SetActive(visible);
            }
        }
    }
}
