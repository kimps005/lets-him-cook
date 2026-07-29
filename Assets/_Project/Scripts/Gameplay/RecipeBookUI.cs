using System.Collections.Generic;
using Data;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// Tab 키로 여닫는 레시피 북 오버레이 — 벽 안내판(RecipeBoard)을 대체한다.
    /// 해금된(MenuUnlocks) 버거의 조합법만 보여주며, 캔버스는 코드로 조립한다(프로젝트 UI 공통 규약).
    /// 버튼 없는 열람 전용이라 커서/이동은 잠그지 않고, 화면 중앙을 가리므로 십자 에임만 숨긴다.
    /// </summary>
    public class RecipeBookUI : MonoBehaviour
    {
        [Header("표시할 메뉴 (버거 6종)")]
        [SerializeField] private MenuItemData[] _burgerMenus;

        [Header("키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.Tab;

        // 펼친 책 레이아웃 치수 (px, 1920×1080 기준). 가로세로 2:1 — 세로가 납작하면 노트가 아니라 현판처럼 보인다
        private const float BOOK_WIDTH = 1800f;
        private const float BOOK_HEIGHT = 900f;
        private const float ROW_STEP = 78f; // 메뉴 한 줄 간격

        // 테두리 두께 — 표지는 얇게, 종이가 화면의 주인공이 되게 한다
        private const float EDGE_DARK = 8f;     // 최외곽 어두운 윤곽선
        private const float EDGE_COVER = 18f;   // 표지 바깥의 짙은 테두리
        private const float PAGE_SHADOW = 40f;  // 페이지 바로 바깥의 그늘 폭
        private const float PAGE_SIDE = 52f;    // 책 좌우 끝 ~ 종이
        private const float PAGE_VERT = 48f;    // 책 위아래 끝 ~ 종이
        private const float SPINE_HALF = 26f;   // 가운데 제본 홈 반폭

        // 스프링 제본 링 치수 — 요리 노트임을 한눈에 알리는 핵심 요소
        private const float RING_HEIGHT = 16f;
        private const float RING_OVERHANG = 26f; // 링이 제본 홈 밖으로 물리는 길이(한쪽)
        private const float RING_GAP = 58f;      // 링 사이 간격

        // 요리책 팔레트 — 누런 양피지/금속 장정을 걷어내고 깨끗한 종이 + 따뜻한 표지로 잡는다
        private static readonly Color COLOR_EDGE = new Color(0.29f, 0.09f, 0.08f);       // 최외곽 윤곽
        private static readonly Color COLOR_COVER_DARK = new Color(0.55f, 0.18f, 0.16f); // 표지 짙은 테두리
        private static readonly Color COLOR_COVER = new Color(0.72f, 0.29f, 0.24f);      // 표지 본색 (따뜻한 빨강)
        private static readonly Color COLOR_PAPER = new Color(0.97f, 0.94f, 0.89f);      // 크림색 종이
        private static readonly Color COLOR_PAPER_EDGE = new Color(0.89f, 0.84f, 0.75f); // 페이지 바깥 그늘
        private static readonly Color COLOR_RULE = new Color(0.85f, 0.79f, 0.68f);       // 메뉴 줄 사이 괘선
        private static readonly Color COLOR_GROOVE = new Color(0.48f, 0.15f, 0.12f);     // 제본 홈(링 뒤 그늘)
        private static readonly Color COLOR_RING = new Color(0.72f, 0.75f, 0.78f);       // 스프링 링 금속
        private static readonly Color COLOR_RING_DARK = new Color(0.43f, 0.46f, 0.49f);  // 링 음영
        private static readonly Color COLOR_BOOKMARK = new Color(0.91f, 0.72f, 0.29f);   // 머스타드 리본

        private Canvas _canvas;
        private Font _font;
        private Scripts.UI.Crosshair_UI _crosshair;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            _crosshair = FindFirstObjectByType<Scripts.UI.Crosshair_UI>();

            if (_burgerMenus == null || _burgerMenus.Length == 0)
            {
                Debug.LogWarning("[RecipeBookUI] 표시할 메뉴가 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(_toggleKey))
            {
                if (_canvas == null)
                {
                    OpenBook();
                }
                else
                {
                    CloseBook();
                }
            }
        }

        /// <summary>열 때마다 캔버스를 새로 조립한다 — 일차가 바뀌어 해금이 늘어도 항상 최신 목록을 보여준다.</summary>
        private void OpenBook()
        {
            // 해금/잠김으로 나누고 해금 일차 순으로 정렬한다 (왼쪽 = 해금, 오른쪽 = 잠김)
            var unlockedMenus = new List<MenuItemData>();
            var lockedMenus = new List<MenuItemData>();
            foreach (MenuItemData menu in _burgerMenus)
            {
                if (menu == null)
                {
                    continue;
                }
                (MenuUnlocks.IsUnlocked(menu) ? unlockedMenus : lockedMenus).Add(menu);
            }
            unlockedMenus.Sort((a, b) => MenuUnlocks.GetUnlockDay(a).CompareTo(MenuUnlocks.GetUnlockDay(b)));
            lockedMenus.Sort((a, b) => MenuUnlocks.GetUnlockDay(a).CompareTo(MenuUnlocks.GetUnlockDay(b)));

            var canvasGo = new GameObject("RecipeBookCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 15; // 일반 HUD(5) 위, 신청 UI(20)보다는 아래

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 펼친 책을 사각형 레이어로 조립한다 (참고 이미지의 픽셀아트 책 구성).
            // 바깥에서 안쪽 순서로 겹쳐 쌓는다: 윤곽선 → 금속 프레임 → 음영선 → 가죽 표지 → 양피지.
            // 모든 레이어를 Cover의 직계 자식으로 두어 여백을 책 전체 기준 절대값으로 계산한다.
            RectTransform cover = CreateRect("Cover", _canvas.transform as RectTransform,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOOK_WIDTH, BOOK_HEIGHT));
            cover.gameObject.AddComponent<Image>().color = COLOR_EDGE;

            CreateInsetPanel("Cover_Edge", cover, EDGE_DARK, COLOR_COVER_DARK);
            CreateInsetPanel("Cover_Main", cover, EDGE_DARK + EDGE_COVER, COLOR_COVER);
            // 페이지 바로 바깥의 그늘 — 종이가 표지에 눌려 들어간 느낌을 준다
            CreateInsetPanel("Paper_Shadow", cover, PAGE_SHADOW, COLOR_PAPER_EDGE);

            float pageWidth = (BOOK_WIDTH - PAGE_SIDE * 2f - SPINE_HALF * 2f) * 0.5f;
            float pageHeight = BOOK_HEIGHT - PAGE_VERT * 2f;
            float pageOffsetX = SPINE_HALF + pageWidth * 0.5f;

            Color ink = new Color(0.24f, 0.20f, 0.16f);
            Color inkSoft = new Color(0.52f, 0.46f, 0.40f);

            RectTransform leftPage = CreatePanel("PageLeft", cover,
                new Vector2(-pageOffsetX, 0f), new Vector2(pageWidth, pageHeight), COLOR_PAPER);
            RectTransform rightPage = CreatePanel("PageRight", cover,
                new Vector2(pageOffsetX, 0f), new Vector2(pageWidth, pageHeight), COLOR_PAPER);

            // 스프링 제본: 두 페이지 사이의 짙은 홈 위로 금속 링이 일정 간격으로 걸린다
            CreatePanel("Binding_Groove", cover, Vector2.zero,
                new Vector2(SPINE_HALF * 2f, BOOK_HEIGHT - EDGE_DARK * 2f), COLOR_GROOVE);

            float ringWidth = SPINE_HALF * 2f + RING_OVERHANG * 2f;
            int ringCount = Mathf.Max(1, Mathf.FloorToInt(pageHeight / RING_GAP));
            float ringStep = pageHeight / ringCount;
            for (int i = 0; i < ringCount; i++)
            {
                float y = pageHeight * 0.5f - ringStep * (i + 0.5f);
                CreatePanel("Ring", cover, new Vector2(0f, y), new Vector2(ringWidth, RING_HEIGHT), COLOR_RING);
                // 링 아래쪽에 얇은 음영을 깔아 철사가 둥글게 감긴 느낌을 준다
                CreatePanel("Ring_Shade", cover, new Vector2(0f, y - RING_HEIGHT * 0.35f),
                    new Vector2(ringWidth, RING_HEIGHT * 0.3f), COLOR_RING_DARK);
            }

            // 머스타드 리본 책갈피 — 오른쪽 페이지 아래로 한 가닥만 늘어뜨린다.
            // (좌우 대칭으로 두면 책상 다리처럼 보여서 한쪽만 둔다)
            float bookmarkX = pageOffsetX + pageWidth * 0.5f - 150f;
            CreatePanel("Bookmark", cover, new Vector2(bookmarkX, -BOOK_HEIGHT * 0.5f - 34f),
                new Vector2(22f, 128f), COLOR_BOOKMARK);

            Color lockedGray = new Color(0.6f, 0.57f, 0.51f); // 종이 위 잠금 표시용 회색

            CreateText(leftPage, "레시피 북", 42, FontStyle.Bold, ink,
                new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);
            CreateText(leftPage, "재료는 아래 → 위 순서", 24, FontStyle.Normal, inkSoft,
                new Vector2(0.5f, 1f), new Vector2(0f, -102f), new Vector2(pageWidth - 60f, 36f), TextAnchor.MiddleCenter);
            CreateText(rightPage, "해금 예정", 32, FontStyle.Bold, lockedGray,
                new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);

            // 제목 아래 구분선 — 요리책의 목차처럼 머리말과 목록을 갈라 준다
            CreatePageRule(leftPage, -132f, pageWidth - 60f, COLOR_COVER);
            CreatePageRule(rightPage, -100f, pageWidth - 60f, COLOR_RULE);

            // 왼쪽 페이지: 해금된 메뉴 전부 — 한 메뉴 = 한 줄(줄바꿈 금지)
            for (int i = 0; i < unlockedMenus.Count; i++)
            {
                float y = -156f - i * ROW_STEP;
                // 괘선을 먼저 깔고 글자를 그 위에 얹는다 (겹칠 때 글자가 가려지지 않게)
                CreatePageRule(leftPage, y - ROW_STEP * 0.5f + 2f, pageWidth - 60f, COLOR_RULE);

                string line = $"<b>{unlockedMenus[i].displayName}</b>   {RecipeBoard.BuildIngredientLine(unlockedMenus[i])}";
                CreateText(leftPage, line, 26, FontStyle.Normal, ink,
                    new Vector2(0f, 1f), new Vector2(30f + (pageWidth - 60f) * 0.5f, y),
                    new Vector2(pageWidth - 60f, ROW_STEP), TextAnchor.MiddleLeft, true);
            }

            // 오른쪽 페이지: 아직 잠긴 메뉴 — 이름까지 "??? 버거"로 가려 플레이어가 예측할 수 없게 한다
            for (int i = 0; i < lockedMenus.Count; i++)
            {
                float y = -156f - i * ROW_STEP;
                string line = $"<b>??? 버거</b>   {MenuUnlocks.GetUnlockDay(lockedMenus[i])}일차 해금";
                CreateText(rightPage, line, 26, FontStyle.Normal, lockedGray,
                    new Vector2(0f, 1f), new Vector2(30f + (pageWidth - 60f) * 0.5f, y),
                    new Vector2(pageWidth - 60f, ROW_STEP), TextAnchor.MiddleLeft, true);
            }
            if (lockedMenus.Count == 0)
            {
                CreateText(rightPage, "COMING SOON..", 32, FontStyle.BoldAndItalic, lockedGray,
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(pageWidth - 60f, 46f), TextAnchor.MiddleCenter);
            }

            CreateText(rightPage, "새 메뉴는 다음 날 해금됩니다  ·  [Tab] 닫기", 22, FontStyle.Normal, inkSoft,
                new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(pageWidth - 60f, 36f), TextAnchor.MiddleCenter);

            if (_crosshair != null)
            {
                _crosshair.SetVisible(false);
            }
        }

        private void CloseBook()
        {
            Destroy(_canvas.gameObject);
            _canvas = null;

            if (_crosshair != null)
            {
                _crosshair.SetVisible(true);
            }
        }

        private static RectTransform CreateRect(string rectName, RectTransform parent, Vector2 anchor, Vector2 anchoredPosition, Vector2 size)
        {
            var go = new GameObject(rectName);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>부모 중앙 기준 오프셋 위치에 단색 사각형 패널 하나를 만든다 (책 장식 레이어 조립용).</summary>
        private static RectTransform CreatePanel(string panelName, RectTransform parent, Vector2 offset, Vector2 size, Color color)
        {
            RectTransform rect = CreateRect(panelName, parent, new Vector2(0.5f, 0.5f), offset, size);
            rect.gameObject.AddComponent<Image>().color = color;
            return rect;
        }

        /// <summary>페이지 위쪽 끝을 기준으로 한 y 위치에 가로 괘선 한 줄을 긋는다 (레시피 목록 구분용).</summary>
        private static void CreatePageRule(RectTransform page, float y, float width, Color color)
        {
            RectTransform rect = CreateRect("Rule", page, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(width, 3f));
            rect.gameObject.AddComponent<Image>().color = color;
        }

        /// <summary>부모 사각형 안쪽으로 가로/세로 여백만큼 물린 단색 패널을 만든다 (테두리 밴드용).</summary>
        private static RectTransform CreateInsetPanel(string panelName, RectTransform parent, float insetX, float insetY, Color color)
        {
            var size = new Vector2(parent.sizeDelta.x - insetX * 2f, parent.sizeDelta.y - insetY * 2f);
            return CreatePanel(panelName, parent, Vector2.zero, size, color);
        }

        /// <summary>가로·세로 여백이 같은 테두리 밴드를 만든다.</summary>
        private static RectTransform CreateInsetPanel(string panelName, RectTransform parent, float inset, Color color)
        {
            return CreateInsetPanel(panelName, parent, inset, inset, color);
        }

        private void CreateText(RectTransform parent, string content, int size, FontStyle style, Color color,
            Vector2 anchor, Vector2 position, Vector2 rectSize, TextAnchor alignment, bool singleLine = false)
        {
            RectTransform rect = CreateRect("Text", parent, anchor, position, rectSize);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;

            // 한 줄 강제: 줄바꿈하지 않되, 페이지 폭을 넘는 긴 레시피는 글자 크기를 비례 축소해
            // 페이지 안에 맞춘다 (RecipeBoard.FitTextWidth와 동일 규약 — 올인원버거 등 긴 레시피 대응)
            if (singleLine)
            {
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                float preferredWidth = text.preferredWidth;
                if (preferredWidth > rectSize.x)
                {
                    text.fontSize = Mathf.FloorToInt(size * rectSize.x / preferredWidth);
                }
            }
        }
    }
}
