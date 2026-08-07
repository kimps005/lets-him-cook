using System.Collections;
using System.Collections.Generic;
using Data;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// Tab 키로 여닫는 레시피 북 오버레이 — 벽 안내판(RecipeBoard)을 대체한다.
    /// 해금된(MenuUnlocks) 메뉴만 보여주며, 캔버스는 코드로 조립한다(프로젝트 UI 공통 규약).
    /// 오른쪽 책갈피 탭으로 버거/사이드 섹션을 전환한다 — 펼친 동안 커서를 풀어 탭을 클릭한다.
    /// 이동은 잠그지 않고, 화면 중앙을 가리므로 십자 에임만 숨긴다.
    /// </summary>
    public class RecipeBookUI : MonoBehaviour
    {
        [Header("표시할 메뉴 (버거 6종)")]
        [SerializeField] private MenuItemData[] _burgerMenus;

        [Header("사이드 탭에 표시할 메뉴 (감자튀김/콜라/치킨/쿠키/브라우니)")]
        [SerializeField] private MenuItemData[] _sideMenus;

        [Header("키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.Tab;

        // 펼친 책 레이아웃 치수 (px, 1920×1080 기준). 가로세로 2:1 — 세로가 납작하면 노트가 아니라 현판처럼 보인다
        private const float BOOK_WIDTH = 1800f;
        private const float BOOK_HEIGHT = 900f;
        private const float ROW_STEP = 78f; // 메뉴 한 줄 간격

        // 테두리 두께 — 표지는 얇게, 종이가 화면의 주인공이 되게 한다
        private const float EDGE_DARK = 8f;     // 최외곽 어두운 윤곽선
        private const float EDGE_COVER = 18f;   // 넘어가는 표지의 짙은 테두리 두께
        private const float PAGE_SIDE = 26f;    // 책 좌우 끝 ~ 종이 (종이를 넓게 쓰려고 여백을 얇게 잡는다)
        private const float PAGE_VERT = 24f;    // 책 위아래 끝 ~ 종이
        private const float SPINE_HALF = 9f;    // 가운데 접힘선 반폭 (양장본처럼 얇게)

        // 요리책 팔레트 — 누런 양피지/금속 장정을 걷어내고 깨끗한 종이 + 따뜻한 표지로 잡는다
        private static readonly Color COLOR_EDGE = new Color(0.29f, 0.09f, 0.08f);       // 최외곽 윤곽
        private static readonly Color COLOR_COVER_DARK = new Color(0.55f, 0.18f, 0.16f); // 표지 짙은 테두리
        private static readonly Color COLOR_COVER = new Color(0.72f, 0.29f, 0.24f);      // 표지 본색 (따뜻한 빨강)
        private static readonly Color COLOR_PAPER = new Color(0.97f, 0.94f, 0.89f);      // 크림색 종이
        private static readonly Color COLOR_RULE = new Color(0.85f, 0.79f, 0.68f);       // 메뉴 줄 사이 괘선
        private static readonly Color COLOR_GROOVE = new Color(0.48f, 0.15f, 0.12f);     // 가운데 접힘선
        private static readonly Color COLOR_BOOKMARK = new Color(0.91f, 0.72f, 0.29f);   // 머스타드 리본
        private static readonly Color COLOR_FLIP_SHADE = new Color(0.34f, 0.11f, 0.09f); // 넘어가는 표지가 세워졌을 때 음영

        // 종이 위 글자 색 — 목록 재조립(RefreshPage)에서도 써야 해서 클래스 수준에 둔다
        private static readonly Color ink = new Color(0.24f, 0.20f, 0.16f);
        private static readonly Color inkSoft = new Color(0.52f, 0.46f, 0.40f);
        private static readonly Color lockedGray = new Color(0.6f, 0.57f, 0.51f); // 잠금 표시용 회색

        // 제목 아래 구분선 y — 이 값이 곧 목록이 시작되는 지점이다
        private const float LEFT_LIST_TOP = -132f;
        private const float RIGHT_LIST_TOP = -100f;

        // ── 책갈피 탭 (버거/사이드 섹션 전환) ──────────────────────────────
        // 책 오른쪽 끝에 인덱스 책갈피처럼 튀어나오게 붙이고, 클릭하면 해당 섹션 장이 펼쳐진다.
        // 책(1800px)이 기준 해상도(1920px)를 거의 다 쓰므로 돌출 폭은 화면에 남는 60px 안으로
        // 잡고, 라벨이 들어갈 폭은 책 테두리 위로 겹치는 부분(TAB_TUCK)으로 확보한다.
        private const float TAB_PROTRUDE = 44f;  // 책 오른쪽 끝 밖으로 나오는 폭
        private const float TAB_HEIGHT = 68f;
        private const float TAB_GAP = 14f;       // 탭 사이 세로 간격
        private const float TAB_TUCK = 48f;      // 책 테두리 위로 물리는 겹침 폭 (라벨 공간 겸용)
        private const float TAB_TOP_Y = 220f;    // 첫 탭의 세로 위치 (책 중앙 기준)

        // 여닫기 연출: 제본선을 축으로 앞표지가 왼쪽으로 넘어가며 책이 열린다.
        // 직교 투영에서 축을 중심으로 회전하는 평면의 가로 폭은 (원래 폭 × cos θ)이므로,
        // pivot을 제본선에 두고 localScale.x = cos θ 로 두면 θ:0°→180° 동안 표지가
        // "오른쪽에 덮여 있음 → 세워짐(폭 0) → 왼쪽으로 넘어가 누움" 순서로 움직인다.
        // 근사가 아니라 직교 투영의 정확한 해이고, 빠지는 것은 원근 효과 하나뿐이다.
        // (책 전체를 스케일하면 "넘어가는 면"이 없어 넘김이 아니라 눌림으로 읽힌다 — 그래서 프레임은 고정한다)
        private const float ANIM_DURATION = 0.42f;    // 표지 한 장이 묵직하게 넘어가는 데 쓰는 시간
        private const float FLIP_FADE_START = 0.88f;  // 이 진행도부터 표지를 지운다 (왼쪽에 착지하는 구간만)
        private const float FRAME_FADE_RATIO = 0.12f; // 프레임(책 몸통·펼침면)이 나타나는 진행도 구간
        // 클리핑 마스크 세로 여유 — 책 아래로 늘어뜨린 리본 책갈피(162px)까지 잘리지 않게 확보한다
        private const float MASK_VERTICAL_MARGIN = 400f;

        private Canvas _canvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _revealMask; // 책을 담은 클리핑 마스크 — 폭이 왼쪽으로 열리며 펼침면을 드러낸다
        private RectTransform _flipCover;  // 넘어가는 앞표지 (회전축 = 제본선)
        private CanvasGroup _flipGroup;    // 착지 시 표지를 지우는 알파
        private Image _flipCoverBand;      // 표지 짙은 테두리
        private Image _flipCoverFace;      // 표지 본색
        private Coroutine _animRoutine;
        private float _openProgress; // 0 = 완전히 덮임, 1 = 완전히 펼침
        private bool _isOpen;        // 논리적 토글 상태 (애니메이션 진행 중에도 목표 상태를 유지)

        /// <summary>
        /// 레시피 북이 펼쳐져 있는 동안 true. F(상호작용) 키를 읽는 스크립트들이 입력을 무시하는 데 쓴다.
        /// 씬에 레시피 북은 하나뿐이므로 정적 플래그로 노출한다 (RoomDecor.IsPlacingFurniture와 동일한 규약).
        /// </summary>
        public static bool IsBookOpen { get; private set; }
        private Font _font;
        private Scripts.UI.Crosshair_UI _crosshair;

        // ── 페이지 넘기기 ───────────────────────────────────────────────
        private const int ROWS_PER_PAGE = 5;   // 한 펼침면에 싣는 메뉴 줄 수

        private RectTransform _leftPage;
        private RectTransform _rightPage;
        private RectTransform _leftRows;       // 페이지 전환 시 통째로 갈아끼우는 내용 컨테이너
        private RectTransform _rightRows;
        private float _pageWidth;
        private int _page;                     // 현재 펼침면 (0부터)
        private int _pageCount = 1;
        private int _section;                  // 0 = 버거, 1 = 사이드 (책갈피 탭으로 전환)
        private Button _burgerTab;
        private Button _sideTab;
        private Text _subtitleText;            // 왼쪽 페이지 부제 — 섹션에 따라 문구가 바뀐다
        private Button _prevButton;
        private Button _nextButton;
        private Coroutine _pageTurnRoutine;
        private const float PAGE_TURN_SECONDS = 0.30f; // 종이 한 장이 넘어가는 시간
        private readonly List<MenuItemData> _unlockedMenus = new List<MenuItemData>();
        private readonly List<MenuItemData> _lockedMenus = new List<MenuItemData>();

        private UI.InGameSettingsController _settings;
        private Scripts.Home_Entrance _home; // 방 안에서는 Tab을 가구 주문 창(RoomShopUI)에 양보한다
        private Scripts.SupplyOrderUI _supplyOrder; // 재료 신청 창이 떠 있는 동안에는 Tab을 막는다

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            _crosshair = FindFirstObjectByType<Scripts.UI.Crosshair_UI>();
            // ESC 설정창 상태를 매 프레임 확인해야 하므로 Find는 여기서 한 번만 수행한다
            _settings = FindFirstObjectByType<UI.InGameSettingsController>();
            _home = FindFirstObjectByType<Scripts.Home_Entrance>();
            _supplyOrder = FindFirstObjectByType<Scripts.SupplyOrderUI>();

            if (_burgerMenus == null || _burgerMenus.Length == 0)
            {
                Debug.LogWarning("[RecipeBookUI] 표시할 메뉴가 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            // ESC 설정창이 열려 있는 동안에는 Tab 입력을 아예 소비하지 않는다.
            // 이미 펼쳐둔 책이 있으면 설정창 뒤에 남지 않도록 덮는 연출을 재생한다.
            if (IsSettingsOpen())
            {
                if (_isOpen)
                {
                    SetBookOpen(false);
                }
                return;
            }

            // 재료 신청 창(COOK팡 태블릿)이 떠 있는 동안에도 Tab을 소비하지 않는다.
            // 태블릿 뒤에 책이 펼쳐진 채 남으면 Tab이 막혀 되돌릴 수 없으므로 함께 덮는다.
            if (_supplyOrder != null && _supplyOrder.IsOpen)
            {
                if (_isOpen)
                {
                    SetBookOpen(false);
                }
                return;
            }

            // 내 방 안에서는 같은 Tab이 가구 주문 창 몫이다 — 여기서 입력을 소비하지 않고 넘긴다.
            // (방으로 들어가는 전환은 암전 중에 일어나므로 책이 펼쳐진 채 넘어갈 일은 없다)
            if (_home != null && _home.IsInRoom)
            {
                return;
            }

            if (Input.GetKeyDown(_toggleKey))
            {
                SetBookOpen(!_isOpen);
                return;
            }

            // 펼쳐진 동안 좌우 방향키로 장을 넘긴다 (화살표 클릭과 같은 동작)
            if (_isOpen)
            {
                if (Input.GetKeyDown(KeyCode.RightArrow))
                {
                    TurnPage(+1);
                }
                else if (Input.GetKeyDown(KeyCode.LeftArrow))
                {
                    TurnPage(-1);
                }
            }
        }

        // 정적 플래그는 씬을 넘어 살아남으므로, 책이 펼쳐진 채 씬이 내려가면
        // 다음 씬에서 F가 영구히 막힌다. 비활성화 시점에 반드시 내려준다.
        private void OnDisable()
        {
            // 책을 편 채로 씬이 내려가면 커서가 풀린 상태로 남으므로 되돌린다
            if (_isOpen)
            {
                _isOpen = false;
                SetPlayerControlLocked(false);
            }
            IsBookOpen = false;
        }

        /// <summary>ESC 설정 팝업이 화면에 떠 있는지 — 참조가 없는 씬(홈 등)에서는 항상 false.</summary>
        private bool IsSettingsOpen()
        {
            return _settings != null && _settings.settingsPopup != null && _settings.settingsPopup.activeSelf;
        }

        /// <summary>여닫기 상태를 전환한다. 캔버스 조립은 덮힌 상태에서 새로 열 때만 수행한다.</summary>
        private void SetBookOpen(bool open)
        {
            if (_isOpen == open)
            {
                return;
            }
            _isOpen = open;
            IsBookOpen = open;

            // 펼친 동안에도 커서는 잠긴 채로 둔다 (장 넘김은 좌우 방향키)
            SetPlayerControlLocked(open);

            // 덮는 애니메이션이 진행 중이라면 캔버스가 아직 살아 있으므로 재조립 없이 그대로 되돌린다
            if (open && _canvas == null)
            {
                _page = 0; // 펼 때는 항상 첫 장부터
                BuildBook();

                if (_crosshair != null)
                {
                    _crosshair.SetVisible(false);
                }
            }
            if (_canvas == null)
            {
                return; // 조립에 실패한 예외 상황 방어
            }

            // 진행 중인 연출을 멈추고 현재 진행도에서 이어 재생한다 (연타 시 0부터 다시 시작해 튀는 문제 방지)
            if (_animRoutine != null)
            {
                StopCoroutine(_animRoutine);
            }
            _animRoutine = StartCoroutine(AnimateBook(open));
        }

        // ─────────────────────── 페이지 넘기기 ───────────────────────

        /// <summary>
        /// 현재 페이지(_page)의 메뉴 줄만 다시 그린다.
        /// 책 프레임은 그대로 두고 내용 컨테이너의 자식만 갈아끼우므로 펼침 연출이 다시 재생되지 않는다.
        /// </summary>
        private void RefreshPage()
        {
            if (_leftRows == null || _rightRows == null)
            {
                return;
            }

            for (int i = _leftRows.childCount - 1; i >= 0; i--) Destroy(_leftRows.GetChild(i).gameObject);
            for (int i = _rightRows.childCount - 1; i >= 0; i--) Destroy(_rightRows.GetChild(i).gameObject);

            int start = _page * ROWS_PER_PAGE;
            float rowWidth = _pageWidth - 60f;
            float textX = 30f + rowWidth * 0.5f;

            // 왼쪽: 해금된 메뉴 — 한 메뉴 = 한 줄(줄바꿈 금지).
            // 글자는 칸 중앙, 괘선은 칸 바닥에 놓아 위아래 여백이 항상 ROW_STEP의 절반으로 같아진다.
            int unlockedShown = 0;
            for (int i = 0; i < ROWS_PER_PAGE && start + i < _unlockedMenus.Count; i++)
            {
                MenuItemData menu = _unlockedMenus[start + i];
                float y = LEFT_LIST_TOP - (i + 0.5f) * ROW_STEP;
                CreatePageRule(_leftRows, LEFT_LIST_TOP - (i + 1f) * ROW_STEP, rowWidth, COLOR_RULE);
                CreateText(_leftRows, $"<b>{menu.displayName}</b>   {BuildRecipeLine(menu)}",
                    26, FontStyle.Normal, ink, new Vector2(0f, 1f), new Vector2(textX, y),
                    new Vector2(rowWidth, ROW_STEP), TextAnchor.MiddleLeft, true);
                unlockedShown++;
            }
            if (unlockedShown == 0)
            {
                // 아직 이 장까지 채울 레시피가 없다 — 오른쪽 면과 같은 표기로 통일한다
                CreateText(_leftRows, "COMING SOON..", 32, FontStyle.BoldAndItalic, lockedGray,
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(rowWidth, 46f), TextAnchor.MiddleCenter);
            }

            // 오른쪽: 아직 잠긴 메뉴 — 이름까지 "???"로 가려 예측할 수 없게 한다 (섹션별 표기)
            string maskedName = _section == 1 ? "??? 사이드" : "??? 버거";
            int lockedShown = 0;
            for (int i = 0; i < ROWS_PER_PAGE && start + i < _lockedMenus.Count; i++)
            {
                float y = RIGHT_LIST_TOP - (i + 0.5f) * ROW_STEP;
                CreateText(_rightRows, $"<b>{maskedName}</b>   {MenuUnlocks.GetUnlockDay(_lockedMenus[start + i])}일차 해금",
                    26, FontStyle.Normal, lockedGray, new Vector2(0f, 1f), new Vector2(textX, y),
                    new Vector2(rowWidth, ROW_STEP), TextAnchor.MiddleLeft, true);
                lockedShown++;
            }
            if (lockedShown == 0)
            {
                CreateText(_rightRows, "COMING SOON..", 32, FontStyle.BoldAndItalic, lockedGray,
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(rowWidth, 46f), TextAnchor.MiddleCenter);
            }

            // 장이 하나뿐이면 화살표를 아예 감추고, 양 끝에서는 흐리게 해 더 넘길 수 없음을 알린다
            SetArrowState(_prevButton, _pageCount > 1, _page > 0);
            SetArrowState(_nextButton, _pageCount > 1, _page < _pageCount - 1);
        }

        /// <summary>
        /// 메뉴 줄에 실을 조리 안내 문구. 조립 재료가 있는 버거는 재료 나열(RecipeBoard 규약),
        /// 재료가 없는 사이드는 menuId별 준비 방법을 쓴다 (실제 조리 흐름과 일치하는 문구 —
        /// InteractionSystem의 튀김기/디스펜서 상호작용 참고).
        /// </summary>
        private static string BuildRecipeLine(MenuItemData menu)
        {
            if (menu.ingredients != null && menu.ingredients.Count > 0)
            {
                return RecipeBoard.BuildIngredientLine(menu);
            }
            switch (menu.menuId)
            {
                case "fries": return "감자를 썰어 튀김기에 튀긴다";
                case "cola": return "빈 컵을 디스펜서에 올려 채운다";
                case "chicken": return "생닭을 튀김기에 튀긴다";
                case "cookie": return "완제품 — 꺼내서 그대로 낸다";
                case "brownie": return "완제품 — 꺼내서 그대로 낸다";
                default: return "-";
            }
        }

        /// <summary>책 오른쪽 끝에 붙는 책갈피 탭 하나를 만든다. 클릭하면 해당 섹션으로 전환된다.</summary>
        private Button CreateSectionTab(RectTransform cover, string label, int section, float y)
        {
            // 왼쪽 끝(pivot 0)을 책 테두리 살짝 안쪽에 물려 책에 붙은 인덱스처럼 보이게 한다
            RectTransform rect = CreateRect("SectionTab_" + label, cover, new Vector2(1f, 0.5f),
                new Vector2(-TAB_TUCK, y), new Vector2(TAB_PROTRUDE + TAB_TUCK, TAB_HEIGHT));
            rect.pivot = new Vector2(0f, 0.5f);

            var image = rect.gameObject.AddComponent<Image>();
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => SetSection(section));

            CreateText(rect, label, 24, FontStyle.Bold, ink, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(TAB_PROTRUDE + TAB_TUCK - 8f, TAB_HEIGHT), TextAnchor.MiddleCenter, true);
            return button;
        }

        /// <summary>책갈피 탭으로 섹션(버거/사이드)을 바꾼다 — 목록을 다시 나누고 첫 장으로 돌아간다.</summary>
        private void SetSection(int section)
        {
            if (_section == section || _pageTurnRoutine != null)
            {
                return;
            }
            _section = section;
            _page = 0;
            RebuildMenuLists();
            UpdateSectionTabs();
            RefreshPage();
        }

        /// <summary>활성 섹션의 탭을 밝게, 나머지를 어둡게 하고 왼쪽 페이지 부제를 섹션에 맞춘다.</summary>
        private void UpdateSectionTabs()
        {
            ApplyTabVisual(_burgerTab, _section == 0);
            ApplyTabVisual(_sideTab, _section == 1);

            // 사이드 신메뉴(일차 해금형)가 하나도 안 풀렸으면 탭 이름을 "???"로 가려
            // 무엇이 올지 궁금하게 만든다. 상시 판매(감자튀김·콜라)는 판정에서 제외한다.
            // 책은 열 때마다 다시 조립되므로 일차가 넘어가면 자동으로 갱신된다.
            if (_sideTab != null)
            {
                Text sideLabel = _sideTab.GetComponentInChildren<Text>();
                if (sideLabel != null)
                {
                    sideLabel.text = AnyGatedSideUnlocked() ? "사이드" : "???";
                }
            }

            if (_subtitleText != null)
            {
                _subtitleText.text = _section == 1 ? "사이드 준비 방법" : "재료는 아래 → 위 순서";
            }
        }

        /// <summary>일차 해금형 사이드 메뉴(치킨/쿠키/브라우니 등)가 하나라도 풀렸는지 판정한다.</summary>
        private bool AnyGatedSideUnlocked()
        {
            if (_sideMenus == null)
            {
                return false;
            }
            foreach (MenuItemData menu in _sideMenus)
            {
                if (menu != null && MenuUnlocks.GetUnlockDay(menu) > 1 && MenuUnlocks.IsUnlocked(menu))
                {
                    return true;
                }
            }
            return false;
        }

        private static void ApplyTabVisual(Button tab, bool active)
        {
            if (tab == null)
            {
                return;
            }
            var image = tab.GetComponent<Image>();
            image.color = active
                ? COLOR_BOOKMARK
                : new Color(COLOR_BOOKMARK.r * 0.62f, COLOR_BOOKMARK.g * 0.62f, COLOR_BOOKMARK.b * 0.62f);
            var text = tab.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.color = active ? ink : new Color(ink.r, ink.g, ink.b, 0.55f);
            }
        }

        /// <summary>페이지를 delta만큼 이동한다. 범위를 벗어나거나 넘김 연출 중이면 무시한다.</summary>
        private void TurnPage(int delta)
        {
            int next = Mathf.Clamp(_page + delta, 0, _pageCount - 1);
            if (next == _page || _pageTurnRoutine != null)
            {
                return;
            }
            _page = next;
            _pageTurnRoutine = StartCoroutine(AnimatePageTurn(delta));
        }

        /// <summary>
        /// 종이 한 장이 제본선을 축으로 넘어가는 연출.
        /// 표지 넘김과 같은 원리다 — 직교 투영에서 회전하는 평면의 가로 폭은 cos θ에 비례하므로,
        /// pivot을 제본선에 두고 localScale.x를 cos θ로 두면 "세워졌다 반대편에 눕는" 움직임이 된다.
        /// θ가 90°를 지나는 순간(=폭 0, 종이가 화면에서 사라진 순간) 페이지 내용을 갈아끼운다.
        /// </summary>
        private IEnumerator AnimatePageTurn(int delta)
        {
            RectTransform cover = _flipCover != null ? _flipCover.parent as RectTransform : null;
            if (cover == null)
            {
                RefreshPage();
                _pageTurnRoutine = null;
                yield break;
            }

            float pageHeight = BOOK_HEIGHT - PAGE_VERT * 2f;
            bool forward = delta > 0;   // 다음 장 = 오른쪽 종이가 왼쪽으로 넘어간다

            RectTransform sheet = CreateRect("FlipPage", cover, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(_pageWidth, pageHeight));
            sheet.gameObject.AddComponent<Image>().color = COLOR_PAPER;
            sheet.SetAsLastSibling();   // 넘어가는 동안은 양쪽 페이지 위에 그려진다

            bool swapped = false;
            float t = 0f;
            while (t < 1f)
            {
                // 넘기는 도중 책이 덮여 캔버스가 사라졌으면 즉시 중단한다
                if (_canvas == null || sheet == null)
                {
                    _pageTurnRoutine = null;
                    yield break;
                }

                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / PAGE_TURN_SECONDS);

                // 절반을 지나면 종이가 반대편으로 넘어간 것 — 내용을 바꾸고 축도 반대쪽으로 옮긴다
                bool onSource = t < 0.5f;
                bool sheetOnRight = forward ? onSource : !onSource;
                sheet.pivot = new Vector2(sheetOnRight ? 0f : 1f, 0.5f);
                sheet.anchoredPosition = new Vector2(sheetOnRight ? SPINE_HALF : -SPINE_HALF, 0f);

                if (!swapped && t >= 0.5f)
                {
                    RefreshPage();
                    swapped = true;
                }

                // 0→90°(폭 1→0), 90°→180°(폭 0→1)
                float angle = t * 180f;
                sheet.localScale = new Vector3(Mathf.Abs(Mathf.Cos(angle * Mathf.Deg2Rad)), 1f, 1f);
                yield return null;
            }

            Destroy(sheet.gameObject);
            _pageTurnRoutine = null;
        }

        /// <summary>페이지 하단 모서리의 넘기기 화살표를 만든다.</summary>
        private Button CreatePageArrow(RectTransform page, string glyph, int delta, Vector2 corner)
        {
            // corner (0,1)=좌하단 쪽, (1,1)=우하단 쪽 — x만 좌우 구분에 쓴다
            float x = corner.x < 0.5f ? 54f : _pageWidth - 54f;
            RectTransform rect = CreateRect("PageArrow", page, new Vector2(0f, 0f),
                new Vector2(x, 52f), new Vector2(64f, 64f));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f); // 클릭 판정만 담당하는 투명 배경

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => TurnPage(delta));

            CreateText(rect, glyph, 44, FontStyle.Bold, ink,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f, 64f), TextAnchor.MiddleCenter);
            return button;
        }

        /// <summary>화살표의 표시 여부와 활성 상태(흐림)를 설정한다.</summary>
        private static void SetArrowState(Button button, bool visible, bool enabled)
        {
            if (button == null)
            {
                return;
            }
            button.gameObject.SetActive(visible);
            button.interactable = enabled;
            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.color = enabled ? ink : new Color(ink.r, ink.g, ink.b, 0.25f);
            }
        }

        /// <summary>클릭을 받으려면 EventSystem이 필요하다 (재료 신청 UI와 동일 규약).</summary>
        private static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var go = new GameObject("EventSystem");
                go.AddComponent<UnityEngine.EventSystems.EventSystem>();
                go.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }
        }

        /// <summary>
        /// 책을 여닫을 때의 커서 처리 — 펼친 동안에는 커서를 풀어 책갈피 탭·페이지 화살표를
        /// 클릭할 수 있게 한다 (장 넘김은 좌우 방향키도 그대로 동작).
        /// </summary>
        private void SetPlayerControlLocked(bool bookOpen)
        {
            if (bookOpen)
            {
                // 이동 스크립트는 끄지 않는다 — 책을 펴도 걸어다닐 수 있던 기존 조작감을 지킨다.
                // 마우스 시점 회전은 Player_Movement가, 좌클릭 오동작은 각 상호작용의
                // IsBookOpen 가드가 이미 막고 있어 커서를 풀어도 입력이 새지 않는다.
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            // 다른 UI가 커서를 쥔 채로 책이 닫히는 경우(설정창이 열려서 책을 덮는 등)
            // 여기서 커서를 도로 잠그면 그 UI를 조작할 수 없게 된다 — 해제는 그쪽에 맡긴다
            if (IsSettingsOpen() || (_supplyOrder != null && _supplyOrder.IsOpen))
            {
                return;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        /// <summary>현재 진행도에서 목표(펼침 1 / 덮힘 0)까지 보간하고, 덮기 완료 시 캔버스를 파기한다.</summary>
        private IEnumerator AnimateBook(bool opening)
        {
            float target = opening ? 1f : 0f;

            while (!Mathf.Approximately(_openProgress, target))
            {
                // 설정창 등에서 시간을 멈추더라도 UI 연출은 그대로 흐르도록 unscaled 시간을 쓴다
                _openProgress = Mathf.MoveTowards(_openProgress, target, Time.unscaledDeltaTime / ANIM_DURATION);
                ApplyOpenProgress(_openProgress);
                yield return null;
            }

            _animRoutine = null;

            if (!opening)
            {
                // 페이지 넘김 연출이 남아 있으면 함께 정리한다 (캔버스와 함께 종이도 사라진다)
                if (_pageTurnRoutine != null)
                {
                    StopCoroutine(_pageTurnRoutine);
                    _pageTurnRoutine = null;
                }

                Destroy(_canvas.gameObject);
                _canvas = null;
                _leftPage = null;
                _rightPage = null;
                _leftRows = null;
                _rightRows = null;
                _prevButton = null;
                _nextButton = null;
                _burgerTab = null;
                _sideTab = null;
                _subtitleText = null;
                _canvasGroup = null;
                _revealMask = null;
                _flipCover = null;
                _flipGroup = null;
                _flipCoverBand = null;
                _flipCoverFace = null;

                if (_crosshair != null)
                {
                    _crosshair.SetVisible(true);
                }
            }
        }

        /// <summary>진행도(0~1)를 프레임 알파와 앞표지의 넘김 각도에 반영한다.</summary>
        private void ApplyOpenProgress(float progress)
        {
            // 책 몸통(제본·링·펼침면)은 스케일 없이 짧은 페이드만 — 연출의 주인공은 넘어가는 표지다
            _canvasGroup.alpha = Mathf.Clamp01(progress / FRAME_FADE_RATIO);

            if (_flipCover == null)
            {
                return;
            }

            float eased = progress * progress * (3f - 2f * progress); // smoothstep — 들렸다 부드럽게 눕는다

            // 직교 투영에서 회전하는 평면의 가로 폭은 cos θ 에 비례한다.
            // 음수가 되면 Unity가 좌우로 뒤집어 그리므로 표지가 왼쪽으로 넘어간 모양이 된다.
            float cos = Mathf.Cos(eased * Mathf.PI);
            _flipCover.localScale = new Vector3(cos, 1f, 1f);

            // 표지가 왼쪽으로 넘어간 만큼만 마스크를 왼쪽으로 연다. 표지의 왼쪽 끝은 제본선에서
            // |cos|×절반폭 지점이고 마스크 왼쪽 끝도 같은 값이므로, 드러난 영역은 항상 표지로
            // 정확히 덮인다 — 빈 왼쪽 페이지가 노출되는 순간이 없다.
            float leftReveal = Mathf.Max(0f, -cos);
            _revealMask.sizeDelta = new Vector2(BOOK_WIDTH * 0.5f * (1f + leftReveal) + TAB_PROTRUDE,
                BOOK_HEIGHT + MASK_VERTICAL_MARGIN);

            // 겉면(덮인 쪽)과 안쪽 면을 색으로 구분하고, 세워질수록(|cos|→0) 어둡게 해
            // 빛을 덜 받는 각도를 표현한다. 안쪽 면은 겉면보다 한 단계 짙게 잡는다.
            float lit = Mathf.Abs(cos);
            bool outside = cos >= 0f;
            _flipCoverBand.color = Color.Lerp(COLOR_FLIP_SHADE, outside ? COLOR_COVER_DARK : COLOR_EDGE, lit);
            _flipCoverFace.color = Color.Lerp(COLOR_FLIP_SHADE, outside ? COLOR_COVER : COLOR_COVER_DARK, lit);

            // 다 넘어간 표지는 지워야 한다 — 남겨두면 왼쪽 페이지의 레시피를 덮는다.
            // 실제 책이라면 펼친 표지 위에 페이지가 얹히지만, 넘어가는 동작이 보이려면 렌더 순서상
            // 표지가 페이지 위에 있어야 한다. 그래서 착지하는 마지막 12%에서만 빠르게 지운다.
            _flipGroup.alpha = 1f - Mathf.InverseLerp(FLIP_FADE_START, 1f, progress);
        }

        /// <summary>
        /// 현재 섹션(버거/사이드)의 메뉴를 해금/잠김으로 나누고 해금 일차 순으로 정렬한 뒤
        /// 전체 장수를 다시 계산한다. 책 조립 시와 책갈피 탭 전환 시에 호출된다.
        /// </summary>
        private void RebuildMenuLists()
        {
            MenuItemData[] source = _section == 1 ? _sideMenus : _burgerMenus;
            _unlockedMenus.Clear();
            _lockedMenus.Clear();
            if (source != null)
            {
                foreach (MenuItemData menu in source)
                {
                    if (menu == null)
                    {
                        continue;
                    }
                    (MenuUnlocks.IsUnlocked(menu) ? _unlockedMenus : _lockedMenus).Add(menu);
                }
            }
            _unlockedMenus.Sort((a, b) => MenuUnlocks.GetUnlockDay(a).CompareTo(MenuUnlocks.GetUnlockDay(b)));
            _lockedMenus.Sort((a, b) => MenuUnlocks.GetUnlockDay(a).CompareTo(MenuUnlocks.GetUnlockDay(b)));

            // 좌우 페이지 중 더 긴 쪽이 전체 장수를 정한다.
            // 최소 2장을 보장해 초반(메뉴가 적을 때)에도 넘길 수 있게 한다 —
            // 뒷장은 아직 채워지지 않은 "해금 예정" 면으로 남는다.
            _pageCount = Mathf.Max(2, Mathf.CeilToInt(
                Mathf.Max(_unlockedMenus.Count, _lockedMenus.Count) / (float)ROWS_PER_PAGE));
            _page = Mathf.Clamp(_page, 0, _pageCount - 1);
        }

        /// <summary>열 때마다 캔버스를 새로 조립한다 — 일차가 바뀌어 해금이 늘어도 항상 최신 목록을 보여준다.</summary>
        private void BuildBook()
        {
            RebuildMenuLists();

            EnsureEventSystem(); // 화살표·책갈피 탭 버튼 클릭 처리용

            var canvasGo = new GameObject("RecipeBookCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 15; // 일반 HUD(5) 위, 신청 UI(20)보다는 아래

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 여닫기 페이드용 — 캔버스 전체 알파를 한 곳에서 제어한다
            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();

            // 펼친 책을 사각형 레이어로 조립한다 (참고 이미지의 픽셀아트 책 구성).
            // 바깥에서 안쪽 순서로 겹쳐 쌓는다: 윤곽선 → 금속 프레임 → 음영선 → 가죽 표지 → 양피지.
            // 모든 레이어를 Cover의 직계 자식으로 두어 여백을 책 전체 기준 절대값으로 계산한다.
            // 펼치기 전에는 책의 오른쪽 절반(= 덮인 앞표지)만 보여야 한다. 그런데 프레임 레이어들은
            // 책 전체를 덮는 사각형 하나씩이라 왼쪽 절반만 숨길 수가 없다. 그래서 책 전체를 클리핑
            // 마스크에 담고, 표지가 넘어간 만큼만 마스크를 왼쪽으로 넓혀 펼침면을 드러낸다.
            // 스케일이 아니라 클리핑이므로 내용이 늘어나거나 눌리지 않는다.
            // 마스크는 책 오른쪽 밖으로 튀어나오는 책갈피 탭까지 담아야 하므로 폭을 TAB_PROTRUDE만큼
            // 오른쪽으로 넓히고, 그만큼 책 몸통을 왼쪽으로 되밀어 책은 화면 중앙에 그대로 둔다
            _revealMask = CreateRect("RevealMask", _canvas.transform as RectTransform,
                new Vector2(0.5f, 0.5f), new Vector2(BOOK_WIDTH * 0.5f + TAB_PROTRUDE, 0f),
                new Vector2(BOOK_WIDTH * 0.5f + TAB_PROTRUDE, BOOK_HEIGHT + MASK_VERTICAL_MARGIN));
            _revealMask.pivot = new Vector2(1f, 0.5f); // 오른쪽 끝을 고정하고 왼쪽으로만 열린다
            _revealMask.gameObject.AddComponent<RectMask2D>();

            // 책 몸통은 마스크의 오른쪽 끝에 붙여 둔다 — 마스크 폭이 변해도 책은 화면에서 움직이지 않는다.
            // (자식 레이어는 부모 rect 내부의 비율 좌표(anchor)로 배치되므로 pivot 변경 영향을 받지 않는다)
            RectTransform cover = CreateRect("Cover", _revealMask,
                new Vector2(1f, 0.5f), new Vector2(-TAB_PROTRUDE, 0f), new Vector2(BOOK_WIDTH, BOOK_HEIGHT));
            cover.pivot = new Vector2(1f, 0.5f);
            cover.gameObject.AddComponent<Image>().color = COLOR_EDGE;

            // 가장자리는 2톤만 쓴다 — 최외곽 윤곽선 + 표지 본체.
            // 예전엔 본색 밴드와 페이지 바깥 그늘을 더 겹쳐 4겹이었는데, 겹이 많으면
            // 테두리가 그라데이션처럼 번져 보여서 안쪽 2겹을 걷어냈다.
            CreateInsetPanel("Cover_Edge", cover, EDGE_DARK, COLOR_COVER_DARK);

            float pageWidth = (BOOK_WIDTH - PAGE_SIDE * 2f - SPINE_HALF * 2f) * 0.5f;
            float pageHeight = BOOK_HEIGHT - PAGE_VERT * 2f;
            float pageOffsetX = SPINE_HALF + pageWidth * 0.5f;


            RectTransform leftPage = CreatePanel("PageLeft", cover,
                new Vector2(-pageOffsetX, 0f), new Vector2(pageWidth, pageHeight), COLOR_PAPER);
            RectTransform rightPage = CreatePanel("PageRight", cover,
                new Vector2(pageOffsetX, 0f), new Vector2(pageWidth, pageHeight), COLOR_PAPER);
            _leftPage = leftPage;
            _rightPage = rightPage;
            _pageWidth = pageWidth;

            // 넘어가는 앞표지 — 회전축(pivot)을 접힘선에 두고 책의 오른쪽 절반을 통째로 덮는다.
            // 좌우 페이지 다음·접힘선 앞에 끼워 두면 페이지를 덮으면서도 접힘선 아래로 지나간다
            // (형제 순서가 렌더 순서다 — 표지가 제본부에 붙어 도는 구조와 같다).
            // anchoredPosition이 (0,0)이므로 pivot을 왼쪽 끝으로 옮기면 축이 정확히 책 중앙에 놓인다.
            _flipCover = CreateRect("FlipCover", cover, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(BOOK_WIDTH * 0.5f, BOOK_HEIGHT));
            _flipCover.pivot = new Vector2(0f, 0.5f);
            _flipGroup = _flipCover.gameObject.AddComponent<CanvasGroup>();
            _flipCoverBand = _flipCover.gameObject.AddComponent<Image>();
            _flipCoverFace = CreateInsetPanel("FlipCover_Face", _flipCover, EDGE_COVER, COLOR_COVER)
                .GetComponent<Image>();

            // 두 페이지가 맞물리는 가운데 접힘선 — 양장본을 펼쳤을 때 생기는 얇은 골
            CreatePanel("Binding_Crease", cover, Vector2.zero,
                new Vector2(SPINE_HALF * 2f, BOOK_HEIGHT - EDGE_DARK * 2f), COLOR_GROOVE);

            // 머스타드 리본 책갈피 — 오른쪽 페이지 아래로 한 가닥만 늘어뜨린다.
            // (좌우 대칭으로 두면 책상 다리처럼 보여서 한쪽만 둔다)
            float bookmarkX = pageOffsetX + pageWidth * 0.5f - 150f;
            CreatePanel("Bookmark", cover, new Vector2(bookmarkX, -BOOK_HEIGHT * 0.5f - 34f),
                new Vector2(22f, 128f), COLOR_BOOKMARK);

            CreateText(leftPage, "레시피 북", 42, FontStyle.Bold, ink,
                new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);
            _subtitleText = CreateText(leftPage, "재료는 아래 → 위 순서", 24, FontStyle.Normal, inkSoft,
                new Vector2(0.5f, 1f), new Vector2(0f, -102f), new Vector2(pageWidth - 60f, 36f), TextAnchor.MiddleCenter);
            CreateText(rightPage, "해금 예정", 32, FontStyle.Bold, lockedGray,
                new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);

            // 책갈피 탭 — 책 오른쪽 끝에 인덱스처럼 튀어나온다. 사이드 메뉴가 배선되지 않은
            // 씬(구 세이브/테스트 씬)에서는 탭 없이 기존 버거 단일 구성으로 동작한다.
            if (_sideMenus != null && _sideMenus.Length > 0)
            {
                _burgerTab = CreateSectionTab(cover, "버거", 0, TAB_TOP_Y);
                _sideTab = CreateSectionTab(cover, "사이드", 1, TAB_TOP_Y - TAB_HEIGHT - TAB_GAP);
                UpdateSectionTabs();
            }

            // 제목 아래 구분선 — 요리책의 목차처럼 머리말과 목록을 갈라 준다.
            // 이 y가 곧 목록이 시작되는 지점이라, 아래 줄 배치가 같은 값을 기준으로 계산한다
            // (예전엔 구분선 y와 첫 줄 y를 따로 하드코딩해서 첫 줄만 위 여백이 좁았다).
            CreatePageRule(leftPage, LEFT_LIST_TOP, pageWidth - 60f, COLOR_COVER);
            CreatePageRule(rightPage, RIGHT_LIST_TOP, pageWidth - 60f, COLOR_RULE);

            // 페이지를 넘길 때 갈아끼울 내용 컨테이너 — 페이지와 크기가 같아 좌표 규약이 그대로 유지된다
            _leftRows = CreateRect("Rows", leftPage, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(pageWidth, pageHeight));
            _rightRows = CreateRect("Rows", rightPage, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(pageWidth, pageHeight));

            _prevButton = CreatePageArrow(leftPage, "←", -1, new Vector2(0f, 1f));
            _nextButton = CreatePageArrow(rightPage, "→", +1, new Vector2(1f, 1f));

            CreateText(rightPage, "새 메뉴는 다음 날 해금됩니다  ·  책갈피 클릭 = 버거/사이드  ·  [← →] 넘기기  ·  [Tab] 닫기",
                22, FontStyle.Normal, inkSoft,
                new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(pageWidth - 60f, 36f), TextAnchor.MiddleCenter, true);

            RefreshPage();

            // 조립 직후에는 덮인 상태로 세워 두고, 펼침 연출이 첫 프레임부터 그려지게 한다
            _openProgress = 0f;
            ApplyOpenProgress(0f);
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

        private Text CreateText(RectTransform parent, string content, int size, FontStyle style, Color color,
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
            return text;
        }
    }
}
