using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 화면 왼쪽 위 상태 카드 HUD — DAY N + 영업 상태 배지 + 디지털 시각 + 아날로그 시계(영업 진행률 링).
    /// 주문서(OrderTicketUI)와 같은 영수증 아트 톤의 스프라이트(Resources/UI/StatusHud)로 그리고,
    /// 프로젝트의 다른 UI와 동일하게 캔버스를 코드로 조립해 매 프레임 폴링한다.
    /// 돈(코인+금액) 행은 MoneyHudUI가 아래 좌표 상수를 참조해 이 카드 위에 겹쳐 그린다.
    /// </summary>
    public class TimeHudUI : MonoBehaviour
    {
        // 카드 레이아웃 상수 (기준 해상도 1920x1080 픽셀) — MoneyHudUI가 돈 행 배치에 참조한다
        // 좌표/크기는 디자인 원본 수치 그대로 두고, 최종 표시 크기는 HUD_SCALE 하나로 조절한다
        public const float HUD_SCALE = 0.7f;
        public const float CARD_X = 82f;           // 카드 왼쪽 x (시계가 왼쪽으로 95*스케일만큼 돌출한다)
        public const float CARD_Y = -20f;
        public const float CARD_WIDTH = 340f;
        public const float CARD_HEIGHT = 210f;
        public const float CONTENT_LEFT = 100f;    // 시계에 가리지 않는 본문 시작 x (카드 로컬)
        public const float MONEY_ROW_Y = 172f;     // 코인/금액 행의 중심 y (카드 상단 기준)

        private const float CLOCK_SIZE = 190f;     // 시계 레이어 5장의 공통 렌더 크기
        private const float CLOCK_CENTER_Y = 105f; // 시계 중심 y (카드 상단 기준 — 카드 세로 중앙)
        private const float HEADER_CENTER_Y = 43f; // 주황 헤더 밴드의 중심 y

        // 영업시간 — 진행률 링 계산용 (TimeManager 내부 상수와 동일한 값)
        private const float OPEN_HOUR = 10f;
        private const float CLOSE_HOUR = 18f;

        [Header("상태 배지 색상 (흰 배지 스프라이트에 곱셈 틴트)")]
        [SerializeField] private Color _badgePrepColor = new Color(0.35f, 0.61f, 0.85f);      // 준비중 — 하늘
        [SerializeField] private Color _badgeOpenColor = new Color(0.43f, 0.67f, 0.35f);      // 영업중 — 초록
        [SerializeField] private Color _badgeLastOrderColor = new Color(0.90f, 0.59f, 0.16f); // 주문마감 — 주황
        [SerializeField] private Color _badgeClosedColor = new Color(0.80f, 0.28f, 0.24f);    // 마감 — 빨강

        [Header("진행률 링 색상")]
        [SerializeField] private Color _ringColor = new Color(0.90f, 0.59f, 0.16f);

        private static readonly Color BODY_TEXT_COLOR = new Color(0.20f, 0.15f, 0.13f); // 본문 진갈색

        private Font _font;
        private Text _dayText;
        private Text _clockText;
        private Text _badgeText;
        private Text _remainText;
        private Image _badgeImage;
        private Image _ringImage;
        private RectTransform _hourHand;
        private RectTransform _minuteHand;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
        }

        private void Update()
        {
            if (TimeManager.Instance == null)
            {
                return;
            }

            TimeManager time = TimeManager.Instance;
            _dayText.text = $"DAY {time.Day}";
            _clockText.text = time.GetClockText();

            // 아날로그 바늘 — 시침 30도/시간, 분침 6도/분. UI z회전은 반시계가 양수라 부호를 뒤집는다
            float hour = time.CurrentHour;
            _hourHand.localRotation = Quaternion.Euler(0f, 0f, -(hour % 12f) * 30f);
            _minuteHand.localRotation = Quaternion.Euler(0f, 0f, -(hour * 60f % 60f) * 6f);

            // 진행률 링 — 영업시간 경과 비율만큼 12시 방향부터 시계방향으로 차오른다
            _ringImage.fillAmount = Mathf.Clamp01((hour - OPEN_HOUR) / (CLOSE_HOUR - OPEN_HOUR));

            UpdateBadge(time);
        }

        /// <summary>상태 배지(색/문구)와 마감 후 남은 주문 캡션을 갱신한다.</summary>
        private void UpdateBadge(TimeManager time)
        {
            if (time.Phase == DayPhase.Preparation)
            {
                _badgeImage.color = _badgePrepColor;
                _badgeText.text = "준비중";
                _remainText.text = "";
            }
            else if (time.Phase == DayPhase.Open)
            {
                bool lastOrder = !time.IsOpenForOrders;
                _badgeImage.color = lastOrder ? _badgeLastOrderColor : _badgeOpenColor;
                _badgeText.text = lastOrder ? "주문마감" : "영업중";
                _remainText.text = "";
            }
            else
            {
                // 서빙 안 된 주문이 남았을 때만 카드 아래 캡션으로 건수를 안내한다
                // (서빙된 손님은 알아서 먹고 나간다 — 별도 안내 불필요)
                _badgeImage.color = _badgeClosedColor;
                _badgeText.text = "마감";
                int remaining = OrderManager.Instance != null ? OrderManager.Instance.ActiveOrderCount : 0;
                _remainText.text = remaining > 0 ? $"남은 주문 {remaining}건" : "";
            }
        }

        /// <summary>왼쪽 위 상태 카드(카드 프레임 + 헤더 + 시계 레이어)를 코드로 조립한다.</summary>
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

            // 카드 프레임 (주황 헤더가 구워진 스프라이트 1장)
            RectTransform card = CreateRect("Card", canvas.GetComponent<RectTransform>(),
                new Vector2(0f, 1f), new Vector2(CARD_X, CARD_Y), new Vector2(CARD_WIDTH, CARD_HEIGHT));
            card.localScale = Vector3.one * HUD_SCALE; // 디자인 수치는 유지한 채 통째로 축소
            AddSpriteImage(card.gameObject, "UI/StatusHud/HudCard", Color.white);

            // 헤더: DAY N (흰색) + 상태 배지
            _dayText = CreateText("Day", card, new Vector2(0f, 0.5f),
                new Vector2(CONTENT_LEFT, -HEADER_CENTER_Y), new Vector2(160f, 50f),
                38, Color.white, TextAnchor.MiddleLeft);

            RectTransform badge = CreateRect("Badge", card,
                new Vector2(0.5f, 0.5f), new Vector2(274f, -HEADER_CENTER_Y), new Vector2(88f, 40f));
            _badgeImage = AddSpriteImage(badge.gameObject, "UI/StatusHud/Badge", _badgePrepColor);
            // 헬퍼의 앵커가 부모 좌상단 기준이므로 배지 중앙 = (가로 절반, -세로 절반)
            _badgeText = CreateText("Label", badge, new Vector2(0.5f, 0.5f),
                new Vector2(44f, -20f), new Vector2(88f, 40f), 20, Color.white, TextAnchor.MiddleCenter);

            // 본문: 디지털 시각 (진갈색 큰 숫자)
            _clockText = CreateText("Clock", card, new Vector2(0f, 0.5f),
                new Vector2(CONTENT_LEFT, -CLOCK_CENTER_Y), new Vector2(220f, 60f),
                48, BODY_TEXT_COLOR, TextAnchor.MiddleLeft);

            // 마감 후 남은 주문 캡션 (카드 바로 아래)
            _remainText = CreateText("Remain", card, new Vector2(0f, 1f),
                new Vector2(12f, -(CARD_HEIGHT + 22f)), new Vector2(320f, 26f),
                20, Color.white, TextAnchor.MiddleLeft);
            Shadow remainShadow = _remainText.gameObject.AddComponent<Shadow>();
            remainShadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            remainShadow.effectDistance = new Vector2(1f, -1f);

            // 아날로그 시계: 5장 레이어를 같은 Rect에 겹친다 (판 → 진행률 링 → 시침 → 분침 → 중심캡)
            RectTransform clockRoot = CreateRect("Clock", card,
                new Vector2(0.5f, 0.5f), new Vector2(0f, -CLOCK_CENTER_Y), new Vector2(CLOCK_SIZE, CLOCK_SIZE));

            AddClockLayer(clockRoot, "Face", "UI/StatusHud/ClockFace", Color.white);

            Image ring = AddClockLayer(clockRoot, "Ring", "UI/StatusHud/ClockRing", _ringColor);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
            ring.fillAmount = 0f;
            _ringImage = ring;

            _hourHand = AddClockLayer(clockRoot, "HourHand", "UI/StatusHud/ClockHandHour", Color.white).rectTransform;
            _minuteHand = AddClockLayer(clockRoot, "MinuteHand", "UI/StatusHud/ClockHandMinute", Color.white).rectTransform;
            AddClockLayer(clockRoot, "Cap", "UI/StatusHud/ClockCap", Color.white);
        }

        /// <summary>왼쪽 위 앵커 기준의 자식 RectTransform을 만든다.</summary>
        private static RectTransform CreateRect(string childName, RectTransform parent, Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            GameObject go = new GameObject(childName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>Resources 스프라이트를 입힌 Image를 붙인다. 누락 시 경고만 남기고 단색으로 표시된다.</summary>
        private static Image AddSpriteImage(GameObject go, string resourcePath, Color color)
        {
            Image image = go.AddComponent<Image>();
            Sprite sprite = Resources.Load<Sprite>(resourcePath);
            if (sprite == null)
            {
                Debug.LogWarning($"[TimeHudUI] 스프라이트를 찾지 못했습니다: {resourcePath}", go);
            }
            image.sprite = sprite;
            image.color = color;
            return image;
        }

        /// <summary>시계 Rect를 가득 채우는 레이어 Image를 만든다 (전 레이어 동일 크기 = 정렬/회전 피벗 일치).</summary>
        private static Image AddClockLayer(RectTransform clockRoot, string childName, string resourcePath, Color color)
        {
            GameObject go = new GameObject(childName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(clockRoot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return AddSpriteImage(go, resourcePath, color);
        }

        /// <summary>지정 위치에 Text 요소를 만든다.</summary>
        private Text CreateText(string childName, RectTransform parent, Vector2 pivot, Vector2 anchoredPosition, Vector2 size, int fontSize, Color color, TextAnchor alignment)
        {
            RectTransform rect = CreateRect(childName, parent, pivot, anchoredPosition, size);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = alignment;
            return text;
        }
    }
}
