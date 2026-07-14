using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 화면 왼쪽 위에 "N일차 HH:MM · 단계"를 표시하는 HUD.
    /// 프로젝트의 다른 UI(OrderTicketUI)와 동일하게 캔버스를 코드로 조립하고 매 프레임 폴링한다.
    /// </summary>
    public class TimeHudUI : MonoBehaviour
    {
        [Header("표시 색상")]
        [SerializeField] private Color _backgroundColor = new Color(0f, 0f, 0f, 0.55f);
        [SerializeField] private Color _openColor = new Color(0.55f, 0.9f, 0.55f);      // 영업중 — 초록
        [SerializeField] private Color _lastOrderColor = new Color(1f, 0.75f, 0.3f);    // 주문마감 — 주황
        [SerializeField] private Color _closedColor = new Color(0.95f, 0.45f, 0.4f);    // 마감 — 빨강
        [SerializeField] private Color _prepColor = new Color(0.6f, 0.8f, 1f);          // 준비 — 하늘

        private Text _clockText;
        private Text _phaseText;

        private void Awake()
        {
            BuildCanvas();
        }

        private void Update()
        {
            if (TimeManager.Instance == null)
            {
                return;
            }

            TimeManager time = TimeManager.Instance;
            _clockText.text = $"{time.Day}일차  {time.GetClockText()}";

            // 단계 문구/색: 준비 → 영업중 → 주문마감(17:30~) → 마감
            if (time.Phase == DayPhase.Preparation)
            {
                _phaseText.text = "준비중";
                _phaseText.color = _prepColor;
            }
            else if (time.Phase == DayPhase.Open)
            {
                bool lastOrder = !time.IsOpenForOrders;
                _phaseText.text = lastOrder ? "주문마감" : "영업중";
                _phaseText.color = lastOrder ? _lastOrderColor : _openColor;
            }
            else
            {
                // 서빙 안 된 주문이 남았을 때만 건수를 안내하고, 아니면 담백하게 "마감"만 표시한다
                // (서빙된 손님은 알아서 먹고 나간다 — 별도 안내 불필요)
                int remaining = OrderManager.Instance != null ? OrderManager.Instance.ActiveOrderCount : 0;
                _phaseText.text = remaining > 0 ? $"마감 — 남은 주문 {remaining}건" : "마감";
                _phaseText.color = _closedColor;
            }
        }

        /// <summary>왼쪽 위 고정 시계 패널을 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("TimeHudCanvas");
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 배경 패널 (왼쪽 위 앵커)
            GameObject panelGo = new GameObject("Panel");
            RectTransform panelRect = panelGo.AddComponent<RectTransform>();
            panelRect.SetParent(canvas.transform, false);
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(16f, -16f);
            panelRect.sizeDelta = new Vector2(260f, 62f);
            panelGo.AddComponent<Image>().color = _backgroundColor;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _clockText = CreateText(panelRect, font, new Vector2(0f, 12f), 24, FontStyle.Bold, Color.white);
            _phaseText = CreateText(panelRect, font, new Vector2(0f, -14f), 15, FontStyle.Normal, _prepColor);
        }

        private static Text CreateText(RectTransform parent, Font font, Vector2 offset, int size, FontStyle style, Color color)
        {
            GameObject go = new GameObject("Text");
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12f, offset.y - 12f);
            rect.offsetMax = new Vector2(-12f, offset.y + 12f);

            Text text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            return text;
        }
    }
}
