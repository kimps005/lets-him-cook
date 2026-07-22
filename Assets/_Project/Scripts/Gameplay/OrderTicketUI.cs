using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 플레이어 화면(스크린 스페이스 오버레이)에 주문서 목록을 표시하는 HUD.
    /// 주문이 접수되면 화면 오른쪽 위부터 왼쪽으로 종이 주문서가 한 장씩 쌓이고,
    /// 조리 시작 시 머리띠 색이 바뀌며, 완료/취소되면 사라지고 남은 주문서가 오른쪽으로 당겨진다.
    /// 프로젝트의 다른 UI(CustomerStatusUI)와 동일하게 캔버스를 코드로 조립한다.
    /// </summary>
    public class OrderTicketUI : MonoBehaviour
    {
        // 주문서 한 장의 레이아웃 상수 (기준 해상도 1920x1080 픽셀)
        private const float TICKET_WIDTH = 150f;
        private const float TICKET_HEIGHT = 96f;
        private const float TICKET_GAP = 10f;
        private const float SCREEN_MARGIN = 16f;
        private const float HEADER_HEIGHT = 26f;

        [Header("주문서 색상")]
        [SerializeField] private Color _paperColor = new Color(0.99f, 0.97f, 0.92f, 0.96f);
        [SerializeField] private Color _pendingHeaderColor = new Color(0.93f, 0.62f, 0.15f);   // 대기 — 주황
        [SerializeField] private Color _cookingHeaderColor = new Color(0.28f, 0.62f, 0.88f);   // 조리중 — 파랑
        [SerializeField] private Color _cancelledHeaderColor = new Color(0.85f, 0.22f, 0.20f); // 취소 — 빨강
        [SerializeField] private Color _bodyTextColor = new Color(0.18f, 0.15f, 0.12f);

        [Header("취소 연출 타이밍")]
        [Tooltip("취소된 주문서를 붉게 보여주는 시간(초)")]
        [SerializeField] private float _cancelHoldSeconds = 1.0f;
        [Tooltip("붉게 보여준 뒤 서서히 사라지는 시간(초)")]
        [SerializeField] private float _cancelFadeSeconds = 0.6f;

        [Header("등장 연출 타이밍")]
        [Tooltip("새 주문서가 화면 오른쪽 밖에서 제자리로 밀려 들어오는 시간(초)")]
        [SerializeField] private float _appearSeconds = 0.9f;

        /// <summary>주문서 한 장의 UI 요소 묶음.</summary>
        private class TicketView
        {
            public Order Order;
            public RectTransform Root;
            public Image Header;
            public Text StateLabel;
            public Image PatienceFill; // 하단 인내심 게이지 (남은 비율만큼 왼쪽부터 채워진다)
            public Vector2 TargetPosition; // 정렬 목표 자리 — 등장 연출 중에도 재정렬에 안전한 기준점
            public float SlideOffset;      // 등장 연출의 남은 오른쪽 오프셋 (0이면 제자리)
        }

        private RectTransform _canvasRect;
        private Font _font;
        private readonly List<TicketView> _tickets = new List<TicketView>();

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
        }

        private void Start()
        {
            // OrderManager 싱글턴은 Awake에서 준비되므로 Start 시점 구독이 안전하다
            if (OrderManager.Instance == null)
            {
                Debug.LogError("[OrderTicketUI] OrderManager가 씬에 없어 주문서 HUD를 비활성화합니다.", this);
                enabled = false;
                return;
            }
            OrderManager.Instance.OrderCreated += HandleOrderCreated;
        }

        private void OnDestroy()
        {
            if (OrderManager.Instance != null)
            {
                OrderManager.Instance.OrderCreated -= HandleOrderCreated;
            }
            foreach (TicketView ticket in _tickets)
            {
                ticket.Order.StateChanged -= HandleOrderStateChanged;
            }
        }

        private void Update()
        {
            // 대기/조리 중인 주문서의 인내심 게이지를 손님 상태와 동기화한다 (초록→빨강)
            foreach (TicketView ticket in _tickets)
            {
                if (ticket.PatienceFill == null || ticket.Order.Customer == null ||
                    (ticket.Order.State != OrderState.Pending && ticket.Order.State != OrderState.Cooking))
                {
                    continue;
                }

                float patience = ticket.Order.Customer.PatienceNormalized;
                ticket.PatienceFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(patience), 1f);
                ticket.PatienceFill.color = Color.Lerp(
                    new Color(0.85f, 0.25f, 0.2f), new Color(0.35f, 0.75f, 0.35f), patience);
            }
        }

        private void HandleOrderCreated(Order order)
        {
            order.StateChanged += HandleOrderStateChanged;
            TicketView ticket = CreateTicketView(order);
            // 화면 오른쪽 밖에서 시작해 제자리로 밀려 들어온다 (툭 나타나는 인상 완화)
            ticket.SlideOffset = TICKET_WIDTH + SCREEN_MARGIN;
            _tickets.Add(ticket);
            RelayoutTickets();
            StartCoroutine(SlideInRoutine(ticket));
        }

        /// <summary>
        /// 등장 연출: 남은 오프셋을 부드럽게 0으로 줄여 제자리에 안착시킨다.
        /// 목표 자리는 TargetPosition을 매 프레임 참조하므로, 연출 도중 다른 주문서가
        /// 제거되어 재정렬이 일어나도 최신 자리로 자연스럽게 들어온다.
        /// </summary>
        private IEnumerator SlideInRoutine(TicketView ticket)
        {
            float elapsed = 0f;
            while (elapsed < _appearSeconds && ticket.Root != null)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / _appearSeconds));
                ticket.SlideOffset = (1f - progress) * (TICKET_WIDTH + SCREEN_MARGIN);
                ticket.Root.anchoredPosition = ticket.TargetPosition + Vector2.right * ticket.SlideOffset;
                yield return null;
            }

            // 연출 종료: 오프셋을 0으로 확정해 이후 재정렬이 정확한 자리에 놓이게 한다
            ticket.SlideOffset = 0f;
            if (ticket.Root != null)
            {
                ticket.Root.anchoredPosition = ticket.TargetPosition;
            }
        }

        private void HandleOrderStateChanged(Order order)
        {
            TicketView ticket = FindTicket(order);
            if (ticket == null)
            {
                return;
            }

            switch (order.State)
            {
                case OrderState.Cooking:
                    // 조리 시작: 머리띠를 파란색으로 바꾸고 상태 문구를 갱신한다
                    ticket.Header.color = _cookingHeaderColor;
                    ticket.StateLabel.text = "조리중";
                    break;

                case OrderState.Completed:
                    // 서빙 완료: 주문서를 즉시 제거한다
                    order.StateChanged -= HandleOrderStateChanged;
                    RemoveTicket(ticket);
                    break;

                case OrderState.Cancelled:
                    // 취소: 붉게 물들여 잠시 보여준 뒤 서서히 사라지게 한다
                    order.StateChanged -= HandleOrderStateChanged;
                    ticket.Header.color = _cancelledHeaderColor;
                    ticket.StateLabel.text = "취소";
                    StartCoroutine(FadeOutAndRemove(ticket));
                    break;
            }
        }

        /// <summary>취소 연출: 붉은 상태로 잠시 유지 → 알파 페이드아웃 → 제거/재정렬.</summary>
        private IEnumerator FadeOutAndRemove(TicketView ticket)
        {
            CanvasGroup group = ticket.Root.gameObject.AddComponent<CanvasGroup>();
            yield return new WaitForSeconds(_cancelHoldSeconds);

            float elapsed = 0f;
            while (elapsed < _cancelFadeSeconds)
            {
                elapsed += Time.deltaTime;
                group.alpha = 1f - Mathf.Clamp01(elapsed / _cancelFadeSeconds);
                yield return null;
            }
            RemoveTicket(ticket);
        }

        /// <summary>주문서를 목록/화면에서 제거하고 남은 주문서를 오른쪽으로 당긴다.</summary>
        private void RemoveTicket(TicketView ticket)
        {
            _tickets.Remove(ticket);
            Destroy(ticket.Root.gameObject);
            RelayoutTickets();
        }

        private TicketView FindTicket(Order order)
        {
            // 동시 표시 주문서가 최대 좌석 수(12) 수준이므로 선형 탐색 O(n)으로 충분하다
            for (int i = 0; i < _tickets.Count; i++)
            {
                if (_tickets[i].Order == order)
                {
                    return _tickets[i];
                }
            }
            return null;
        }

        /// <summary>접수 순서(리스트 순서)대로 오른쪽 위에서 왼쪽으로 주문서를 정렬한다.</summary>
        private void RelayoutTickets()
        {
            for (int i = 0; i < _tickets.Count; i++)
            {
                _tickets[i].TargetPosition = new Vector2(
                    -SCREEN_MARGIN - i * (TICKET_WIDTH + TICKET_GAP),
                    -SCREEN_MARGIN);
                // 등장 연출 중인 주문서는 남은 오프셋을 유지한 채 새 자리 기준으로 옮긴다
                _tickets[i].Root.anchoredPosition =
                    _tickets[i].TargetPosition + Vector2.right * _tickets[i].SlideOffset;
            }
        }

        /// <summary>스크린 스페이스 오버레이 캔버스를 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("OrderTicketCanvas");
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5; // 스태미나 등 기본 HUD 위, 페이드 연출 아래를 의도

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasRect = canvas.GetComponent<RectTransform>();
        }

        /// <summary>종이 주문서 한 장(머리띠 + 번호 + 메뉴명)을 생성한다.</summary>
        private TicketView CreateTicketView(Order order)
        {
            // 루트: 오른쪽 위 앵커 기준의 종이 배경
            GameObject root = new GameObject($"Ticket_{order.Number:D2}");
            RectTransform rootRect = root.AddComponent<RectTransform>();
            rootRect.SetParent(_canvasRect, false);
            rootRect.anchorMin = new Vector2(1f, 1f);
            rootRect.anchorMax = new Vector2(1f, 1f);
            rootRect.pivot = new Vector2(1f, 1f);
            rootRect.sizeDelta = new Vector2(TICKET_WIDTH, TICKET_HEIGHT);

            Image paper = root.AddComponent<Image>();
            paper.color = _paperColor;

            // 종이가 배경에 묻히지 않도록 살짝 그림자를 깐다
            Shadow shadow = root.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(2f, -2f);

            // 머리띠: 상태 색 배경 + 왼쪽 번호표 + 오른쪽 상태 문구
            GameObject headerGo = CreateChildRect("Header", rootRect,
                new Vector2(0.5f, 1f), new Vector2(0f, -HEADER_HEIGHT * 0.5f), new Vector2(TICKET_WIDTH, HEADER_HEIGHT));
            Image header = headerGo.AddComponent<Image>();
            header.color = _pendingHeaderColor;

            Text numberLabel = CreateText("Number", headerGo.GetComponent<RectTransform>(),
                $"{order.Number:D2}", 17, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            numberLabel.rectTransform.offsetMin = new Vector2(8f, 0f);

            Text stateLabel = CreateText("State", headerGo.GetComponent<RectTransform>(),
                "대기", 12, FontStyle.Normal, new Color(1f, 1f, 1f, 0.9f), TextAnchor.MiddleRight);
            stateLabel.rectTransform.offsetMax = new Vector2(-8f, 0f);

            // 본문: 주문한 품목 이름 — 세트메뉴는 품목별로 줄바꿈해 나열하고 폰트를 줄인다
            bool isSetOrder = order.Items.Count > 1;
            string[] itemNames = new string[order.Items.Count];
            for (int i = 0; i < order.Items.Count; i++)
            {
                itemNames[i] = order.Items[i] != null ? order.Items[i].displayName : "?";
            }

            GameObject bodyGo = CreateChildRect("Menu", rootRect,
                new Vector2(0.5f, 0f), new Vector2(0f, (TICKET_HEIGHT - HEADER_HEIGHT) * 0.5f),
                new Vector2(TICKET_WIDTH - 12f, TICKET_HEIGHT - HEADER_HEIGHT));
            Text menuLabel = CreateText("Text", bodyGo.GetComponent<RectTransform>(),
                string.Join("\n", itemNames), isSetOrder ? 13 : 18, FontStyle.Bold, _bodyTextColor, TextAnchor.MiddleCenter);
            menuLabel.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 하단 인내심 게이지: 어두운 배경 띠 + 남은 비율만큼 채워지는 바
            GameObject gaugeGo = CreateChildRect("PatienceGauge", rootRect,
                new Vector2(0.5f, 0f), new Vector2(0f, 5f), new Vector2(TICKET_WIDTH - 10f, 6f));
            gaugeGo.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);

            GameObject fillGo = new GameObject("Fill");
            RectTransform fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.SetParent(gaugeGo.transform, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one; // Update에서 x가 남은 비율로 줄어든다
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            Image fill = fillGo.AddComponent<Image>();
            fill.color = new Color(0.35f, 0.75f, 0.35f);

            TicketView view = new TicketView
            {
                Order = order,
                Root = rootRect,
                Header = header,
                StateLabel = stateLabel,
                PatienceFill = fill
            };
            return view;
        }

        /// <summary>부모 아래에 앵커/피벗을 지정한 빈 RectTransform 자식을 만든다.</summary>
        private GameObject CreateChildRect(string childName, RectTransform parent, Vector2 anchor, Vector2 anchoredPosition, Vector2 size)
        {
            GameObject go = new GameObject(childName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return go;
        }

        /// <summary>부모 영역을 가득 채우는 Text 요소를 만든다.</summary>
        private Text CreateText(string childName, RectTransform parent, string content, int fontSize, FontStyle style, Color color, TextAnchor alignment)
        {
            GameObject go = new GameObject(childName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Text text = go.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            return text;
        }
    }
}
