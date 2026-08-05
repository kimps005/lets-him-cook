using System.Collections;
using System.Collections.Generic;
using Data;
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
        // 높이는 영수증 스프라이트 원본 비율(400x476)에 맞춘 값이다
        private const float TICKET_WIDTH = 195f;
        private const float TICKET_HEIGHT = 232f;
        private const float TICKET_GAP = 10f;
        private const float SCREEN_MARGIN = 16f;
        // 스프라이트에 구워진 주황 헤더 밴드 위치 (티켓 상단 기준, 이미지에서 측정한 값)
        private const float HEADER_TOP = 7f;
        private const float HEADER_HEIGHT = 45f;
        // 점선 아래 품목 목록이 시작되는 y(상단 기준)와 행 높이
        private const float ITEMS_TOP = 84f;
        private const float ITEM_ROW_HEIGHT = 36f;
        // 하단 인내심 게이지 (3칸 분할)
        private const int GAUGE_SEGMENTS = 3;
        private const float GAUGE_WIDTH = 140f;
        private const float GAUGE_HEIGHT = 14f;
        private const float GAUGE_GAP = 4f;
        private const float GAUGE_BOTTOM = 28f;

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
            public Image[] PatienceFills; // 하단 인내심 게이지 3칸 (남은 비율만큼 왼쪽 칸부터 채워진다)
            public Vector2 TargetPosition; // 정렬 목표 자리 — 등장 연출 중에도 재정렬에 안전한 기준점
            public float SlideOffset;      // 등장 연출의 남은 오른쪽 오프셋 (0이면 제자리)
        }

        private RectTransform _canvasRect;
        private Font _font;
        private readonly List<TicketView> _tickets = new List<TicketView>();

        // 영수증 비주얼 스프라이트 (Resources/UI/OrderTicket)
        private Sprite _frameSprite;   // 영수증 프레임 (헤더/점선/톱니 하단 포함)
        private Sprite _headerSprite;  // 헤더 밴드만 흰색으로 추출한 틴트용 마스크
        private Sprite _iconBurger;
        private Sprite _iconFries;
        private Sprite _iconCola;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            LoadSprites();
            BuildCanvas();
        }

        /// <summary>영수증 프레임/헤더/품목 아이콘 스프라이트를 Resources에서 로드한다.</summary>
        private void LoadSprites()
        {
            _frameSprite = Resources.Load<Sprite>("UI/OrderTicket/TicketFrame");
            _headerSprite = Resources.Load<Sprite>("UI/OrderTicket/TicketHeader");
            _iconBurger = Resources.Load<Sprite>("UI/OrderTicket/IconBurger");
            _iconFries = Resources.Load<Sprite>("UI/OrderTicket/IconFries");
            _iconCola = Resources.Load<Sprite>("UI/OrderTicket/IconCola");

            // 스프라이트가 누락돼도 HUD 자체는 동작하도록 경고만 남긴다 (단색 폴백)
            if (_frameSprite == null || _headerSprite == null)
            {
                Debug.LogWarning("[OrderTicketUI] Resources/UI/OrderTicket 스프라이트를 찾지 못해 단색 주문서로 표시합니다.", this);
            }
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
                if (ticket.PatienceFills == null || ticket.Order.Customer == null ||
                    (ticket.Order.State != OrderState.Pending && ticket.Order.State != OrderState.Cooking))
                {
                    continue;
                }

                float patience = ticket.Order.Customer.PatienceNormalized;
                Color gaugeColor = Color.Lerp(
                    new Color(0.85f, 0.25f, 0.2f), new Color(0.35f, 0.75f, 0.35f), patience);
                // 전체 비율을 3칸에 순서대로 배분한다 (칸 i는 [i/3, (i+1)/3) 구간을 담당)
                for (int i = 0; i < ticket.PatienceFills.Length; i++)
                {
                    float segmentFill = Mathf.Clamp01(patience * GAUGE_SEGMENTS - i);
                    Image fill = ticket.PatienceFills[i];
                    fill.rectTransform.anchorMax = new Vector2(segmentFill, 1f);
                    fill.color = gaugeColor;
                    fill.enabled = segmentFill > 0.001f;
                }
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

        /// <summary>영수증 주문서 한 장(헤더 번호/상태 + 품목 아이콘 목록 + 게이지)을 생성한다.</summary>
        private TicketView CreateTicketView(Order order)
        {
            // 루트: 오른쪽 위 앵커 기준의 영수증 프레임 이미지
            GameObject root = new GameObject($"Ticket_{order.Number:D2}");
            RectTransform rootRect = root.AddComponent<RectTransform>();
            rootRect.SetParent(_canvasRect, false);
            rootRect.anchorMin = new Vector2(1f, 1f);
            rootRect.anchorMax = new Vector2(1f, 1f);
            rootRect.pivot = new Vector2(1f, 1f);
            rootRect.sizeDelta = new Vector2(TICKET_WIDTH, TICKET_HEIGHT);

            Image paper = root.AddComponent<Image>();
            if (_frameSprite != null)
            {
                paper.sprite = _frameSprite;
                paper.color = Color.white;
            }
            else
            {
                // 스프라이트 누락 시 이전과 같은 단색 종이로 폴백
                paper.color = _paperColor;
            }

            // 영수증이 배경에 묻히지 않도록 살짝 그림자를 깐다
            Shadow shadow = root.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(2f, -2f);

            // 헤더 틴트: 프레임과 같은 캔버스로 추출한 흰색 밴드 마스크를 전체에 겹쳐
            // Image.color 곱셈으로 대기(주황)/조리중(파랑)/취소(빨강) 색을 입힌다
            GameObject headerGo = new GameObject("Header");
            RectTransform headerRect = headerGo.AddComponent<RectTransform>();
            headerRect.SetParent(rootRect, false);
            headerRect.anchorMin = Vector2.zero;
            headerRect.anchorMax = Vector2.one;
            headerRect.offsetMin = Vector2.zero;
            headerRect.offsetMax = Vector2.zero;
            Image header = headerGo.AddComponent<Image>();
            header.sprite = _headerSprite;
            header.color = _pendingHeaderColor;
            if (_headerSprite == null)
            {
                // 마스크 누락 시 티켓 전체가 물드는 것을 막고 이전 방식의 단색 밴드로 축소한다
                headerRect.anchorMin = new Vector2(0f, 1f);
                headerRect.anchorMax = new Vector2(1f, 1f);
                headerRect.pivot = new Vector2(0.5f, 1f);
                headerRect.sizeDelta = new Vector2(0f, HEADER_HEIGHT);
                headerRect.anchoredPosition = new Vector2(0f, -HEADER_TOP);
            }

            // 헤더 밴드 영역: 왼쪽 큰 번호표 + 오른쪽 상태 문구
            GameObject bandGo = CreateChildRect("HeaderBand", rootRect,
                new Vector2(0.5f, 1f), new Vector2(0f, -(HEADER_TOP + HEADER_HEIGHT * 0.5f)),
                new Vector2(TICKET_WIDTH, HEADER_HEIGHT));

            Text numberLabel = CreateText("Number", bandGo.GetComponent<RectTransform>(),
                $"{order.Number:D2}", 29, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            numberLabel.rectTransform.offsetMin = new Vector2(18f, 0f);

            Text stateLabel = CreateText("State", bandGo.GetComponent<RectTransform>(),
                "대기", 18, FontStyle.Bold, new Color(1f, 1f, 1f, 0.95f), TextAnchor.MiddleRight);
            stateLabel.rectTransform.offsetMax = new Vector2(-18f, 0f);

            // 본문: 점선 아래에 품목별 [아이콘 + 한글 이름] 행을 위에서부터 나열한다
            for (int i = 0; i < order.Items.Count; i++)
            {
                CreateItemRow(rootRect, order.Items[i], i);
            }

            // 하단 인내심 게이지: 3칸 분할 — 어두운 배경 칸마다 남은 비율만큼 채워지는 바
            Image[] fills = new Image[GAUGE_SEGMENTS];
            float cellWidth = (GAUGE_WIDTH - GAUGE_GAP * (GAUGE_SEGMENTS - 1)) / GAUGE_SEGMENTS;
            for (int i = 0; i < GAUGE_SEGMENTS; i++)
            {
                float cellCenterX = -GAUGE_WIDTH * 0.5f + cellWidth * 0.5f + i * (cellWidth + GAUGE_GAP);
                GameObject cellGo = CreateChildRect($"PatienceCell_{i}", rootRect,
                    new Vector2(0.5f, 0f), new Vector2(cellCenterX, GAUGE_BOTTOM),
                    new Vector2(cellWidth, GAUGE_HEIGHT));
                cellGo.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);

                GameObject fillGo = new GameObject("Fill");
                RectTransform fillRect = fillGo.AddComponent<RectTransform>();
                fillRect.SetParent(cellGo.transform, false);
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one; // Update에서 x가 칸별 남은 비율로 줄어든다
                fillRect.offsetMin = Vector2.zero;
                fillRect.offsetMax = Vector2.zero;
                fills[i] = fillGo.AddComponent<Image>();
                fills[i].color = new Color(0.35f, 0.75f, 0.35f);
            }

            TicketView view = new TicketView
            {
                Order = order,
                Root = rootRect,
                Header = header,
                StateLabel = stateLabel,
                PatienceFills = fills
            };
            return view;
        }

        /// <summary>품목 한 줄(왼쪽 아이콘 + 한글 이름)을 점선 아래 index번째 자리에 만든다.</summary>
        private void CreateItemRow(RectTransform parent, MenuItemData item, int index)
        {
            GameObject rowGo = CreateChildRect($"Item_{index}", parent,
                new Vector2(0.5f, 1f),
                new Vector2(0f, -(ITEMS_TOP + ITEM_ROW_HEIGHT * (index + 0.5f))),
                new Vector2(TICKET_WIDTH - 30f, ITEM_ROW_HEIGHT));

            Sprite icon = GetMenuIcon(item);
            if (icon != null)
            {
                GameObject iconGo = CreateChildRect("Icon", rowGo.GetComponent<RectTransform>(),
                    new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(33f, 33f));
                Image iconImage = iconGo.AddComponent<Image>();
                iconImage.sprite = icon;
                iconImage.preserveAspect = true;
            }

            Text nameLabel = CreateText("Name", rowGo.GetComponent<RectTransform>(),
                item != null ? item.displayName : "?", 19, FontStyle.Bold, _bodyTextColor, TextAnchor.MiddleLeft);
            nameLabel.rectTransform.offsetMin = new Vector2(46f, 0f);
        }

        /// <summary>
        /// menuId로 품목 아이콘을 고른다. 전용 아이콘이 없는 메뉴(치킨 등)는
        /// 임시로 햄버거 아이콘을 대체 사용한다.
        /// </summary>
        private Sprite GetMenuIcon(MenuItemData item)
        {
            if (item == null)
            {
                return _iconBurger;
            }
            if (item.menuId == "cola")
            {
                return _iconCola;
            }
            if (item.menuId == "fries")
            {
                return _iconFries;
            }
            return _iconBurger;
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
