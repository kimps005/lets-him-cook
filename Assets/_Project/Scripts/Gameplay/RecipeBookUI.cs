using System.Collections;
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
        private Font _font;
        private Scripts.UI.Crosshair_UI _crosshair;
        private UI.InGameSettingsController _settings;
        private Scripts.Home_Entrance _home; // 방 안에서는 Tab을 가구 주문 창(RoomShopUI)에 양보한다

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

            // 내 방 안에서는 같은 Tab이 가구 주문 창 몫이다 — 여기서 입력을 소비하지 않고 넘긴다.
            // (방으로 들어가는 전환은 암전 중에 일어나므로 책이 펼쳐진 채 넘어갈 일은 없다)
            if (_home != null && _home.IsInRoom)
            {
                return;
            }

            if (Input.GetKeyDown(_toggleKey))
            {
                SetBookOpen(!_isOpen);
            }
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

            // 덮는 애니메이션이 진행 중이라면 캔버스가 아직 살아 있으므로 재조립 없이 그대로 되돌린다
            if (open && _canvas == null)
            {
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
                Destroy(_canvas.gameObject);
                _canvas = null;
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
            _revealMask.sizeDelta = new Vector2(BOOK_WIDTH * 0.5f * (1f + leftReveal),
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

        /// <summary>열 때마다 캔버스를 새로 조립한다 — 일차가 바뀌어 해금이 늘어도 항상 최신 목록을 보여준다.</summary>
        private void BuildBook()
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

            // 여닫기 페이드용 — 캔버스 전체 알파를 한 곳에서 제어한다
            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();

            // 펼친 책을 사각형 레이어로 조립한다 (참고 이미지의 픽셀아트 책 구성).
            // 바깥에서 안쪽 순서로 겹쳐 쌓는다: 윤곽선 → 금속 프레임 → 음영선 → 가죽 표지 → 양피지.
            // 모든 레이어를 Cover의 직계 자식으로 두어 여백을 책 전체 기준 절대값으로 계산한다.
            // 펼치기 전에는 책의 오른쪽 절반(= 덮인 앞표지)만 보여야 한다. 그런데 프레임 레이어들은
            // 책 전체를 덮는 사각형 하나씩이라 왼쪽 절반만 숨길 수가 없다. 그래서 책 전체를 클리핑
            // 마스크에 담고, 표지가 넘어간 만큼만 마스크를 왼쪽으로 넓혀 펼침면을 드러낸다.
            // 스케일이 아니라 클리핑이므로 내용이 늘어나거나 눌리지 않는다.
            _revealMask = CreateRect("RevealMask", _canvas.transform as RectTransform,
                new Vector2(0.5f, 0.5f), new Vector2(BOOK_WIDTH * 0.5f, 0f),
                new Vector2(BOOK_WIDTH * 0.5f, BOOK_HEIGHT + MASK_VERTICAL_MARGIN));
            _revealMask.pivot = new Vector2(1f, 0.5f); // 오른쪽 끝을 고정하고 왼쪽으로만 열린다
            _revealMask.gameObject.AddComponent<RectMask2D>();

            // 책 몸통은 마스크의 오른쪽 끝에 붙여 둔다 — 마스크 폭이 변해도 책은 화면에서 움직이지 않는다.
            // (자식 레이어는 부모 rect 내부의 비율 좌표(anchor)로 배치되므로 pivot 변경 영향을 받지 않는다)
            RectTransform cover = CreateRect("Cover", _revealMask,
                new Vector2(1f, 0.5f), Vector2.zero, new Vector2(BOOK_WIDTH, BOOK_HEIGHT));
            cover.pivot = new Vector2(1f, 0.5f);
            cover.gameObject.AddComponent<Image>().color = COLOR_EDGE;

            // 가장자리는 2톤만 쓴다 — 최외곽 윤곽선 + 표지 본체.
            // 예전엔 본색 밴드와 페이지 바깥 그늘을 더 겹쳐 4겹이었는데, 겹이 많으면
            // 테두리가 그라데이션처럼 번져 보여서 안쪽 2겹을 걷어냈다.
            CreateInsetPanel("Cover_Edge", cover, EDGE_DARK, COLOR_COVER_DARK);

            float pageWidth = (BOOK_WIDTH - PAGE_SIDE * 2f - SPINE_HALF * 2f) * 0.5f;
            float pageHeight = BOOK_HEIGHT - PAGE_VERT * 2f;
            float pageOffsetX = SPINE_HALF + pageWidth * 0.5f;

            Color ink = new Color(0.24f, 0.20f, 0.16f);
            Color inkSoft = new Color(0.52f, 0.46f, 0.40f);

            RectTransform leftPage = CreatePanel("PageLeft", cover,
                new Vector2(-pageOffsetX, 0f), new Vector2(pageWidth, pageHeight), COLOR_PAPER);
            RectTransform rightPage = CreatePanel("PageRight", cover,
                new Vector2(pageOffsetX, 0f), new Vector2(pageWidth, pageHeight), COLOR_PAPER);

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

            Color lockedGray = new Color(0.6f, 0.57f, 0.51f); // 종이 위 잠금 표시용 회색

            CreateText(leftPage, "레시피 북", 42, FontStyle.Bold, ink,
                new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);
            CreateText(leftPage, "재료는 아래 → 위 순서", 24, FontStyle.Normal, inkSoft,
                new Vector2(0.5f, 1f), new Vector2(0f, -102f), new Vector2(pageWidth - 60f, 36f), TextAnchor.MiddleCenter);
            CreateText(rightPage, "해금 예정", 32, FontStyle.Bold, lockedGray,
                new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(pageWidth - 60f, 54f), TextAnchor.MiddleCenter);

            // 제목 아래 구분선 — 요리책의 목차처럼 머리말과 목록을 갈라 준다.
            // 이 y가 곧 목록이 시작되는 지점이라, 아래 줄 배치가 같은 값을 기준으로 계산한다
            // (예전엔 구분선 y와 첫 줄 y를 따로 하드코딩해서 첫 줄만 위 여백이 좁았다).
            const float leftListTop = -132f;
            const float rightListTop = -100f;
            CreatePageRule(leftPage, leftListTop, pageWidth - 60f, COLOR_COVER);
            CreatePageRule(rightPage, rightListTop, pageWidth - 60f, COLOR_RULE);

            // 왼쪽 페이지: 해금된 메뉴 전부 — 한 메뉴 = 한 줄(줄바꿈 금지).
            // 한 줄은 높이 ROW_STEP의 칸이고, 글자는 칸 중앙 · 괘선은 칸 바닥에 놓는다.
            // 그래서 "위 괘선~글자"와 "글자~아래 괘선" 여백이 항상 ROW_STEP의 절반으로 같아진다.
            for (int i = 0; i < unlockedMenus.Count; i++)
            {
                float y = leftListTop - (i + 0.5f) * ROW_STEP;
                // 괘선을 먼저 깔고 글자를 그 위에 얹는다 (겹칠 때 글자가 가려지지 않게)
                CreatePageRule(leftPage, leftListTop - (i + 1f) * ROW_STEP, pageWidth - 60f, COLOR_RULE);

                string line = $"<b>{unlockedMenus[i].displayName}</b>   {RecipeBoard.BuildIngredientLine(unlockedMenus[i])}";
                CreateText(leftPage, line, 26, FontStyle.Normal, ink,
                    new Vector2(0f, 1f), new Vector2(30f + (pageWidth - 60f) * 0.5f, y),
                    new Vector2(pageWidth - 60f, ROW_STEP), TextAnchor.MiddleLeft, true);
            }

            // 오른쪽 페이지: 아직 잠긴 메뉴 — 이름까지 "??? 버거"로 가려 플레이어가 예측할 수 없게 한다
            for (int i = 0; i < lockedMenus.Count; i++)
            {
                // 왼쪽과 같은 칸 규약 — 구분선 위치만 다르므로 첫 줄 여백이 좌우 페이지에서 일치한다
                float y = rightListTop - (i + 0.5f) * ROW_STEP;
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
