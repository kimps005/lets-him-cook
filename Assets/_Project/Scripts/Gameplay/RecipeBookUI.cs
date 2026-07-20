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

        // 펼친 책 레이아웃 치수 (px, 1920×1080 기준)
        // 폭 1700: 가장 긴 레시피(올인원버거)가 글자 축소 없이 폰트 26으로 한 줄에 들어가는 실측 폭
        private const float BOOK_WIDTH = 1700f;
        private const float BOOK_HEIGHT = 760f;
        private const float PAGE_MARGIN = 24f; // 표지 테두리 + 가운데 책등 폭
        private const float ROW_STEP = 78f;    // 메뉴 한 줄 간격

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

            // 펼친 책: 짙은 갈색 표지 위에 크림색 페이지 2장 — 가운데 여백이 책등처럼 보인다
            RectTransform cover = CreateRect("Cover", _canvas.transform as RectTransform,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOOK_WIDTH, BOOK_HEIGHT));
            cover.gameObject.AddComponent<Image>().color = new Color(0.32f, 0.2f, 0.11f, 0.98f);

            float pageWidth = (BOOK_WIDTH - PAGE_MARGIN * 3f) * 0.5f;
            float pageHeight = BOOK_HEIGHT - PAGE_MARGIN * 2f;
            Color paper = new Color(0.97f, 0.94f, 0.86f);
            Color ink = new Color(0.29f, 0.21f, 0.13f);
            Color inkSoft = new Color(0.52f, 0.42f, 0.3f);

            RectTransform leftPage = CreateRect("PageLeft", cover, new Vector2(0.5f, 0.5f),
                new Vector2(-(pageWidth + PAGE_MARGIN) * 0.5f, 0f), new Vector2(pageWidth, pageHeight));
            leftPage.gameObject.AddComponent<Image>().color = paper;
            RectTransform rightPage = CreateRect("PageRight", cover, new Vector2(0.5f, 0.5f),
                new Vector2((pageWidth + PAGE_MARGIN) * 0.5f, 0f), new Vector2(pageWidth, pageHeight));
            rightPage.gameObject.AddComponent<Image>().color = paper;

            Color lockedGray = new Color(0.6f, 0.57f, 0.51f); // 종이 위 잠금 표시용 회색

            CreateText(leftPage, "레시피 북", 42, FontStyle.Bold, ink,
                new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);
            CreateText(leftPage, "재료는 아래 → 위 순서", 24, FontStyle.Normal, inkSoft,
                new Vector2(0.5f, 1f), new Vector2(0f, -102f), new Vector2(pageWidth - 60f, 36f), TextAnchor.MiddleCenter);
            CreateText(rightPage, "해금 예정", 32, FontStyle.Bold, lockedGray,
                new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);

            // 왼쪽 페이지: 해금된 메뉴 전부 — 한 메뉴 = 한 줄(줄바꿈 금지)
            for (int i = 0; i < unlockedMenus.Count; i++)
            {
                float y = -156f - i * ROW_STEP;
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
