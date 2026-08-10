using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 화면 중앙 아래에 "지금 무엇을 해야 하는지"를 계속 띄워 두는 안내 팝업.
    /// 잠깐 떴다 사라지는 ScreenToast와 달리, 조건이 풀릴 때까지 유지되는 상시 안내다
    /// (마감 후 재고 신청 안내, 1일차 튜토리얼 단계 등).
    ///
    /// 팝업 위에는 한 줄짜리 작은 힌트를 따로 띄운다 — 준비 시간의 [F8] 안내처럼
    /// "본 안내를 가리지 않는 보조 정보"를 두는 자리다.
    ///
    /// ScreenToast와 같은 규약으로, 첫 호출 시 스스로 생성되는 싱글턴이다.
    /// 화면 정중앙이 아니라 살짝 아래에 두는 이유: 정중앙은 십자 에임/조준 시야라
    /// 안내가 조작을 방해한다.
    /// </summary>
    public class GuidePopupUI : MonoBehaviour
    {
        private const float PANEL_Y = -250f;   // 화면 중앙 기준 팝업 y (아래쪽)
        private const float HINT_Y = -196f;    // 팝업 바로 위 작은 힌트 줄 y

        private static GuidePopupUI _instance;

        private Canvas _canvas;
        private Image _panel;
        private Text _guideText;
        private Text _hintText;

        /// <summary>상시 안내 문구를 띄운다. 빈 문자열/null이면 숨긴다.</summary>
        public static void SetGuide(string message)
        {
            GetOrCreate().ApplyGuide(message);
        }

        /// <summary>팝업 위 작은 힌트 한 줄을 띄운다. 빈 문자열/null이면 숨긴다.</summary>
        public static void SetHint(string message)
        {
            GetOrCreate().ApplyHint(message);
        }

        /// <summary>
        /// 태블릿처럼 우선순위가 높은 UI가 열렸을 때 안내 전체를 임시로 숨긴다.
        /// 자식 활성 상태와 문구는 유지하므로 해제하면 이전 안내가 그대로 복구된다.
        /// </summary>
        public static void SetSuppressed(bool suppressed)
        {
            GuidePopupUI popup = GetOrCreate();
            popup._canvas.enabled = !suppressed;
        }

        private static GuidePopupUI GetOrCreate()
        {
            if (_instance == null)
            {
                var go = new GameObject("GuidePopup");
                _instance = go.AddComponent<GuidePopupUI>();
            }
            return _instance;
        }

        private void Awake()
        {
            _instance = this;
            BuildCanvas();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void ApplyGuide(string message)
        {
            bool visible = !string.IsNullOrEmpty(message);
            if (visible)
            {
                _guideText.text = message;
                // 문구 길이에 맞춰 패널 폭을 맞춘다 (짧은 안내에 넓은 띠가 남지 않게)
                _panel.rectTransform.sizeDelta = new Vector2(Mathf.Max(520f, _guideText.preferredWidth + 72f), 76f);
            }

            if (_panel.gameObject.activeSelf != visible)
            {
                _panel.gameObject.SetActive(visible);
            }
        }

        private void ApplyHint(string message)
        {
            bool visible = !string.IsNullOrEmpty(message);
            if (visible)
            {
                _hintText.text = message;
            }

            if (_hintText.gameObject.activeSelf != visible)
            {
                _hintText.gameObject.SetActive(visible);
            }
        }

        /// <summary>안내 팝업(반투명 패널 + 문구)과 그 위 작은 힌트 줄을 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 700; // 십자 에임/키 안내 위, 토스트(800) 아래

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasRect = GetComponent<RectTransform>();

            // 안내 패널
            var panelGo = new GameObject("GuidePanel");
            _panel = panelGo.AddComponent<Image>();
            _panel.color = new Color(0.09f, 0.10f, 0.14f, 0.88f);
            _panel.raycastTarget = false;
            SetCentered(_panel.rectTransform, canvasRect, new Vector2(520f, 76f), PANEL_Y);

            var guideGo = new GameObject("GuideText");
            _guideText = guideGo.AddComponent<Text>();
            _guideText.font = font;
            _guideText.fontSize = 30;
            _guideText.fontStyle = FontStyle.Bold;
            _guideText.color = new Color(1f, 0.96f, 0.86f);
            _guideText.alignment = TextAnchor.MiddleCenter;
            _guideText.raycastTarget = false;
            _guideText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _guideText.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform guideRect = _guideText.rectTransform;
            guideRect.SetParent(_panel.rectTransform, false);
            guideRect.anchorMin = Vector2.zero;
            guideRect.anchorMax = Vector2.one;
            guideRect.offsetMin = Vector2.zero;
            guideRect.offsetMax = Vector2.zero;

            // 팝업 위 작은 힌트 줄 (패널과 독립 — 팝업이 없어도 혼자 뜰 수 있어야 한다)
            var hintGo = new GameObject("HintText");
            _hintText = hintGo.AddComponent<Text>();
            _hintText.font = font;
            _hintText.fontSize = 22;
            _hintText.fontStyle = FontStyle.Bold;
            _hintText.color = new Color(0.78f, 0.86f, 0.96f, 0.95f);
            _hintText.alignment = TextAnchor.MiddleCenter;
            _hintText.raycastTarget = false;
            _hintText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _hintText.verticalOverflow = VerticalWrapMode.Overflow;
            SetCentered(_hintText.rectTransform, canvasRect, new Vector2(900f, 30f), HINT_Y);

            Shadow hintShadow = hintGo.AddComponent<Shadow>();
            hintShadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
            hintShadow.effectDistance = new Vector2(1f, -1f);

            panelGo.SetActive(false);
            hintGo.SetActive(false);
        }

        private static void SetCentered(RectTransform rect, RectTransform parent, Vector2 size, float y)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = size;
        }
    }
}
