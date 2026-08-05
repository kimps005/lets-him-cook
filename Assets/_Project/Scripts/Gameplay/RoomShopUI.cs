using System.Collections.Generic;
using Scripts;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 내 방에서 Tab으로 여는 가구 주문 태블릿.
    /// 화면 아래에서 태블릿이 손에 들려 올라오는 연출과 함께, 그 화면 안에 쇼핑 페이지가 뜬다.
    /// 방 안에 있을 때만 열리며, 같은 Tab이 가게에서는 레시피 북을 연다(RecipeBookUI가 방에서 양보한다).
    /// 구매하면 물건이 곧바로 손에 들리고 원하는 자리에 직접 놓는 방식이라,
    /// 배치 로직은 기존 들기/놓기(PickupableItem)를 그대로 재사용한다.
    /// 캔버스는 코드로 조립한다(프로젝트 UI 공통 규약).
    /// </summary>
    public class RoomShopUI : MonoBehaviour
    {
        /// <summary>상점 좌측 카테고리 탭.</summary>
        public enum ShopCategory
        {
            Furniture,
            Wallpaper,
            Floor,
            Expand,
            // 뒤에 추가해야 씬에 직렬화된 기존 항목(int)의 의미가 바뀌지 않는다
            Pet,
        }

        /// <summary>판매 품목 하나 — 인스펙터에서 이름·가격·분류·프리팹·썸네일을 함께 정한다.</summary>
        [System.Serializable]
        public class CatalogEntry
        {
            public string displayName;
            public int price;
            public ShopCategory category;
            public GameObject prefab;
            public Sprite thumbnail;
            [Tooltip("벽지 색. 가구는 흰색으로 두면 원본 색이 유지된다")]
            public Color tint = Color.white;
        }

        [Header("판매 목록")]
        [SerializeField] private CatalogEntry[] _catalog;

        [Header("참조 (비우면 자동 탐색)")]
        [SerializeField] private Home_Entrance _home;

        private RoomDecor _roomDecor;

        [Header("키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.Tab;

        // 태블릿 본체 치수 (1920×1080 기준)
        private const float TABLET_WIDTH = 1300f;
        private const float TABLET_HEIGHT = 820f;
        private const float BEZEL = 26f;                 // 화면을 둘러싼 테두리 두께
        private const float RAISE_SECONDS = 0.32f;       // 아래에서 들어 올려지는 시간
        private const float RAISE_TILT = 7f;             // 들어 올릴 때의 기울기(도) — 손으로 든 느낌
        private const float TOP_BAR_HEIGHT = 62f;
        private const float SIDE_WIDTH = 210f;           // 좌측 카테고리 폭
        private const float CARD_WIDTH = 224f;
        private const float CARD_HEIGHT = 206f;
        private const float CARD_GAP = 14f;
        private const int GRID_COLUMNS = 4;
        private const float NOTICE_SECONDS = 2.2f;

        // 쇼핑 페이지 팔레트 (레퍼런스의 흰 배경 + 브랜드 컬러 상단바 구성)
        private static readonly Color COLOR_BEZEL = new Color(0.13f, 0.14f, 0.16f);
        private static readonly Color COLOR_PAGE = new Color(0.98f, 0.98f, 0.99f);
        private static readonly Color COLOR_BRAND = new Color(0.16f, 0.68f, 0.44f);
        private static readonly Color COLOR_SIDE = new Color(0.95f, 0.95f, 0.96f);
        private static readonly Color COLOR_CARD = Color.white;
        private static readonly Color COLOR_CARD_LINE = new Color(0.89f, 0.89f, 0.91f);
        private static readonly Color COLOR_TEXT = new Color(0.16f, 0.17f, 0.19f);
        private static readonly Color COLOR_PRICE = new Color(0.90f, 0.24f, 0.24f);
        private static readonly Color COLOR_HAND = new Color(0.87f, 0.71f, 0.58f);

        private Canvas _canvas;
        private RectTransform _tablet;
        private RectTransform _gridRoot;
        private Font _font;
        private Text _balanceText;
        private Text _noticeText;
        private float _noticeTimer;
        private float _raiseProgress;
        private ShopCategory _category = ShopCategory.Furniture;
        private readonly List<Button> _categoryButtons = new List<Button>();

        // 탭 버튼 순서와 카테고리의 대응표 — enum 값 순서와 표시 순서가 달라도 안전하게 매칭한다
        private static readonly string[] CATEGORY_LABELS = { "가구", "펫", "벽지", "바닥", "방 확장" };
        private static readonly ShopCategory[] CATEGORY_VALUES =
        {
            ShopCategory.Furniture, ShopCategory.Pet, ShopCategory.Wallpaper, ShopCategory.Floor, ShopCategory.Expand
        };

        private ScrollRect _gridScroll; // 상품 그리드 세로 스크롤

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor;
        private Player_Movement _playerMovement;
        private Behaviour _cameraRig;
        private Scripts.UI.Crosshair_UI _crosshair;

        /// <summary>주문 태블릿이 열려 있는지 여부.</summary>
        public bool IsOpen => _canvas != null;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _playerMovement = FindFirstObjectByType<Player_Movement>();
            _cameraRig = FindFirstObjectByType<Scripts.Camera.CameraRig>();
            _crosshair = FindFirstObjectByType<Scripts.UI.Crosshair_UI>();
            _roomDecor = FindFirstObjectByType<RoomDecor>(); // 방 확장 구매를 위임할 대상

            if (_home == null)
            {
                _home = FindFirstObjectByType<Home_Entrance>();
            }

            if (_home == null || _catalog == null || _catalog.Length == 0)
            {
                Debug.LogWarning("[RoomShopUI] 집(Home_Entrance) 또는 판매 목록이 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            UpdateRaiseAnimation();

            if (_noticeTimer > 0f)
            {
                _noticeTimer -= Time.unscaledDeltaTime;
                if (_noticeTimer <= 0f && _noticeText != null)
                {
                    _noticeText.text = string.Empty;
                }
            }

            if (!Input.GetKeyDown(_toggleKey))
            {
                return;
            }

            // 방 밖에서는 Tab이 레시피 북 몫이다
            if (!IsOpen && !_home.IsInRoom)
            {
                return;
            }

            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        /// <summary>태블릿이 화면 아래에서 손에 들려 올라오는 연출 — 살짝 기울었다가 수평으로 안착한다.</summary>
        private void UpdateRaiseAnimation()
        {
            if (_tablet == null || _raiseProgress >= 1f)
            {
                return;
            }

            _raiseProgress = Mathf.Clamp01(_raiseProgress + Time.unscaledDeltaTime / RAISE_SECONDS);
            // easeOut — 처음엔 빠르게 올라오고 끝에서 감속해 손으로 들어 올린 무게감을 준다
            float eased = 1f - (1f - _raiseProgress) * (1f - _raiseProgress);
            _tablet.anchoredPosition = new Vector2(0f, Mathf.Lerp(-(TABLET_HEIGHT + 240f), 0f, eased));
            _tablet.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(RAISE_TILT, 0f, eased));
        }

        private void Open()
        {
            EnsureEventSystem();
            BuildCanvas();
            SetPlayerControlLocked(true);
            _raiseProgress = 0f;
        }

        private void Close()
        {
            if (_canvas != null)
            {
                Destroy(_canvas.gameObject);
                _canvas = null;
            }
            _tablet = null;
            _gridRoot = null;
            _gridScroll = null;
            _balanceText = null;
            _noticeText = null;
            _categoryButtons.Clear();
            SetPlayerControlLocked(false);
        }

        /// <summary>창이 열린 동안 이동·시점을 잠그고 커서를 풀어 버튼을 누를 수 있게 한다.</summary>
        private void SetPlayerControlLocked(bool locked)
        {
            if (_playerMovement != null)
            {
                _playerMovement.enabled = !locked;
            }
            if (_cameraRig != null)
            {
                _cameraRig.enabled = !locked;
            }
            if (_crosshair != null)
            {
                _crosshair.SetVisible(!locked);
            }

            Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = locked;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        // ─────────────────────── 캔버스 조립 ───────────────────────

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("RoomShopCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 18;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var canvasRect = _canvas.transform as RectTransform;

            // 뒤 배경을 살짝 어둡게 깔아 태블릿에 집중시킨다
            RectTransform dim = CreateRect("Dim", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2200f, 1300f));
            dim.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);

            // 태블릿 본체 — 아래에서 올라오는 대상
            _tablet = CreateRect("Tablet", canvasRect, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -(TABLET_HEIGHT + 240f)), new Vector2(TABLET_WIDTH, TABLET_HEIGHT));
            _tablet.gameObject.AddComponent<Image>().color = COLOR_BEZEL;

            BuildHands();

            // 화면(페이지) 영역
            float pageWidth = TABLET_WIDTH - BEZEL * 2f;
            float pageHeight = TABLET_HEIGHT - BEZEL * 2f;
            RectTransform page = CreateRect("Screen", _tablet, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(pageWidth, pageHeight));
            page.gameObject.AddComponent<Image>().color = COLOR_PAGE;

            BuildTopBar(page, pageWidth, pageHeight);
            BuildCategoryPanel(page, pageWidth, pageHeight);

            // 상품 그리드 영역 — 품목이 화면을 넘칠 수 있어 세로 스크롤(ScrollRect)로 감싼다.
            // 구조: GridArea(ScrollRect) > Viewport(RectMask2D) > Grid(콘텐츠) + 우측 Scrollbar
            float areaWidth = pageWidth - SIDE_WIDTH;
            float areaHeight = pageHeight - TOP_BAR_HEIGHT;
            RectTransform gridArea = CreateRect("GridArea", page, new Vector2(0f, 1f),
                new Vector2(SIDE_WIDTH, -TOP_BAR_HEIGHT), new Vector2(areaWidth, areaHeight));
            gridArea.pivot = new Vector2(0f, 1f);

            const float scrollbarWidth = 14f;
            RectTransform viewport = CreateRect("Viewport", gridArea, new Vector2(0f, 1f),
                Vector2.zero, new Vector2(areaWidth - scrollbarWidth, areaHeight));
            viewport.pivot = new Vector2(0f, 1f);
            viewport.gameObject.AddComponent<Image>().color = COLOR_PAGE; // 마스크에 필요한 그래픽
            viewport.gameObject.AddComponent<RectMask2D>();

            _gridRoot = CreateRect("Grid", viewport, new Vector2(0f, 1f),
                Vector2.zero, new Vector2(areaWidth - scrollbarWidth, areaHeight));
            _gridRoot.pivot = new Vector2(0f, 1f);

            // 우측 스크롤바 (배경 트랙 + 핸들)
            RectTransform scrollbarRect = CreateRect("Scrollbar", gridArea, new Vector2(1f, 1f),
                new Vector2(-scrollbarWidth * 0.5f, -areaHeight * 0.5f), new Vector2(scrollbarWidth - 4f, areaHeight - 8f));
            scrollbarRect.gameObject.AddComponent<Image>().color = new Color(0.9f, 0.9f, 0.92f);
            Scrollbar scrollbar = scrollbarRect.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            var handleGo = new GameObject("Handle");
            var handleRect = handleGo.AddComponent<RectTransform>();
            handleRect.SetParent(scrollbarRect, false);
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.sizeDelta = Vector2.zero;
            Image handleImage = handleGo.AddComponent<Image>();
            handleImage.color = new Color(0.62f, 0.66f, 0.7f);
            scrollbar.handleRect = handleRect;
            scrollbar.targetGraphic = handleImage;

            _gridScroll = gridArea.gameObject.AddComponent<ScrollRect>();
            _gridScroll.content = _gridRoot;
            _gridScroll.viewport = viewport;
            _gridScroll.horizontal = false;
            _gridScroll.vertical = true;
            _gridScroll.movementType = ScrollRect.MovementType.Clamped;
            _gridScroll.scrollSensitivity = 40f;
            _gridScroll.verticalScrollbar = scrollbar;
            _gridScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            // 안내 문구는 스크롤과 무관하게 그리드 영역 하단에 고정한다
            _noticeText = CreateText(gridArea, string.Empty, 22, FontStyle.Bold, COLOR_PRICE,
                new Vector2(0f, 34f), new Vector2(areaWidth - 40f, 30f),
                TextAnchor.MiddleCenter, new Vector2(0.5f, 0f));

            RebuildGrid();
        }

        /// <summary>
        /// 태블릿 좌우 아래를 감싸 쥔 두 손.
        /// 베젤 위에 겹쳐 두고 화면 밖으로는 아주 조금만 나오게 해야 "들고 있다"로 읽힌다 —
        /// 태블릿 밖에 크게 떠 있으면 손이 아니라 배경 도형처럼 보인다.
        /// </summary>
        private void BuildHands()
        {
            float edgeX = TABLET_WIDTH * 0.5f - 14f;
            float edgeY = -TABLET_HEIGHT * 0.5f + 84f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                // 베젤 모서리를 쥔 손바닥 (절반쯤 태블릿에 걸친다)
                RectTransform palm = CreateRect("Palm", _tablet, new Vector2(0.5f, 0.5f),
                    new Vector2(edgeX * sign, edgeY - 44f), new Vector2(74f, 168f));
                palm.gameObject.AddComponent<Image>().color = COLOR_HAND;

                // 베젤 안쪽으로 살짝 넘어온 엄지
                RectTransform thumb = CreateRect("Thumb", _tablet, new Vector2(0.5f, 0.5f),
                    new Vector2((edgeX - 26f) * sign, edgeY), new Vector2(40f, 84f));
                thumb.gameObject.AddComponent<Image>().color = COLOR_HAND;
            }
        }

        private void BuildTopBar(RectTransform page, float pageWidth, float pageHeight)
        {
            RectTransform bar = CreateRect("TopBar", page, new Vector2(0.5f, 1f),
                new Vector2(0f, -TOP_BAR_HEIGHT * 0.5f), new Vector2(pageWidth, TOP_BAR_HEIGHT));
            bar.gameObject.AddComponent<Image>().color = COLOR_BRAND;

            CreateText(bar, "  COOK  쇼핑", 30, FontStyle.Bold, Color.white,
                new Vector2(20f, 0f), new Vector2(pageWidth - 40f, 44f), TextAnchor.MiddleLeft);

            _balanceText = CreateText(bar, string.Empty, 26, FontStyle.Bold, Color.white,
                new Vector2(-20f, 0f), new Vector2(pageWidth - 40f, 44f), TextAnchor.MiddleRight);
            UpdateBalanceText();
        }

        private void BuildCategoryPanel(RectTransform page, float pageWidth, float pageHeight)
        {
            RectTransform side = CreateRect("Category", page, new Vector2(0f, 1f),
                new Vector2(SIDE_WIDTH * 0.5f, -TOP_BAR_HEIGHT - (pageHeight - TOP_BAR_HEIGHT) * 0.5f),
                new Vector2(SIDE_WIDTH, pageHeight - TOP_BAR_HEIGHT));
            side.gameObject.AddComponent<Image>().color = COLOR_SIDE;

            CreateText(side, "CATEGORY", 20, FontStyle.Bold, new Color(0.45f, 0.47f, 0.5f),
                new Vector2(0f, (pageHeight - TOP_BAR_HEIGHT) * 0.5f - 30f), new Vector2(SIDE_WIDTH - 24f, 28f),
                TextAnchor.MiddleLeft);

            _categoryButtons.Clear();
            for (int i = 0; i < CATEGORY_LABELS.Length; i++)
            {
                float y = (pageHeight - TOP_BAR_HEIGHT) * 0.5f - 78f - i * 56f;
                RectTransform item = CreateRect("Cat_" + CATEGORY_LABELS[i], side, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, y), new Vector2(SIDE_WIDTH - 20f, 48f));
                item.gameObject.AddComponent<Image>().color = Color.clear;
                Button button = item.gameObject.AddComponent<Button>();
                ShopCategory captured = CATEGORY_VALUES[i];
                button.onClick.AddListener(() => SelectCategory(captured));
                _categoryButtons.Add(button);

                CreateText(item, CATEGORY_LABELS[i], 26, FontStyle.Normal, COLOR_TEXT,
                    new Vector2(14f, 0f), new Vector2(SIDE_WIDTH - 40f, 40f), TextAnchor.MiddleLeft);
            }
            RefreshCategoryHighlight();
        }

        private void SelectCategory(ShopCategory category)
        {
            _category = category;
            RefreshCategoryHighlight();
            RebuildGrid();
        }

        /// <summary>선택된 카테고리만 배경을 밝게 칠해 현재 위치를 표시한다.</summary>
        private void RefreshCategoryHighlight()
        {
            for (int i = 0; i < _categoryButtons.Count; i++)
            {
                bool selected = CATEGORY_VALUES[i] == _category;
                var image = _categoryButtons[i].GetComponent<Image>();
                image.color = selected ? new Color(1f, 1f, 1f, 0.95f) : Color.clear;
            }
        }

        /// <summary>
        /// 씬 카탈로그에 없는 품목(바닥재·방 확장)을 코드로 만들어 준다.
        /// 바닥재는 벽지와 같은 롤 모델·색 스와치를 쓰므로 벽지 항목을 복제해 카테고리와 이름만 바꾼다 —
        /// 같은 데이터를 인스펙터에 두 벌로 두지 않기 위함이다(색을 추가하면 벽지·바닥에 동시에 반영된다).
        /// </summary>
        private List<CatalogEntry> BuildGeneratedEntries(ShopCategory category)
        {
            var generated = new List<CatalogEntry>();

            // 가구/펫 탭: 프리미티브 조립 품목을 코드 카탈로그에서 가져와 해당 카테고리만 추가
            if (category == ShopCategory.Furniture || category == ShopCategory.Pet)
            {
                foreach (CatalogEntry entry in RoomExtraCatalog.BuildEntries())
                {
                    if (entry.category == category)
                    {
                        generated.Add(entry);
                    }
                }
                return generated;
            }

            if (category == ShopCategory.Floor)
            {
                foreach (CatalogEntry entry in _catalog)
                {
                    if (entry == null || entry.category != ShopCategory.Wallpaper)
                    {
                        continue;
                    }

                    generated.Add(new CatalogEntry
                    {
                        displayName = entry.displayName.Replace("벽지", "바닥재"),
                        price = entry.price,
                        category = ShopCategory.Floor,
                        prefab = entry.prefab,
                        thumbnail = entry.thumbnail,
                        tint = entry.tint,
                    });
                }
                return generated;
            }

            if (category == ShopCategory.Expand)
            {
                int level = _roomDecor != null ? _roomDecor.ExpandLevel : 0;
                generated.Add(new CatalogEntry
                {
                    displayName = $"방 넓히기  ({level}/{RoomDecor.MAX_EXPAND_LEVEL})",
                    price = RoomDecor.EXPAND_PRICE,
                    category = ShopCategory.Expand,
                    prefab = null,
                    thumbnail = null,
                    tint = new Color(0.55f, 0.75f, 0.95f),
                });
            }

            return generated;
        }

        /// <summary>현재 카테고리의 품목만 카드 그리드로 다시 그린다.</summary>
        private void RebuildGrid()
        {
            if (_gridRoot == null)
            {
                return;
            }

            for (int i = _gridRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(_gridRoot.GetChild(i).gameObject);
            }

            var shown = new List<CatalogEntry>();
            foreach (CatalogEntry entry in _catalog)
            {
                if (entry != null && entry.category == _category)
                {
                    shown.Add(entry);
                }
            }
            shown.AddRange(BuildGeneratedEntries(_category));

            float startX = 22f + CARD_WIDTH * 0.5f;
            float startY = -22f - CARD_HEIGHT * 0.5f;
            for (int i = 0; i < shown.Count; i++)
            {
                int col = i % GRID_COLUMNS;
                int row = i / GRID_COLUMNS;
                var position = new Vector2(
                    startX + col * (CARD_WIDTH + CARD_GAP),
                    startY - row * (CARD_HEIGHT + CARD_GAP));
                BuildCard(shown[i], position);
            }

            // 콘텐츠 높이를 실제 줄 수에 맞춰 늘려야 ScrollRect가 넘친 만큼 스크롤을 허용한다
            int rowCount = Mathf.CeilToInt(shown.Count / (float)GRID_COLUMNS);
            float contentHeight = 22f + rowCount * (CARD_HEIGHT + CARD_GAP) + 30f;
            _gridRoot.sizeDelta = new Vector2(_gridRoot.sizeDelta.x, Mathf.Max(contentHeight, 1f));
            _gridRoot.anchoredPosition = Vector2.zero; // 카테고리를 바꾸면 항상 맨 위에서 시작
        }

        /// <summary>상품 카드 하나: 썸네일 · 이름 · 가격 · [구매] 버튼.</summary>
        private void BuildCard(CatalogEntry entry, Vector2 position)
        {
            RectTransform card = CreateRect("Card_" + entry.displayName, _gridRoot, new Vector2(0f, 1f),
                position, new Vector2(CARD_WIDTH, CARD_HEIGHT));
            card.gameObject.AddComponent<Image>().color = COLOR_CARD_LINE; // 1px 테두리 대용 바탕

            RectTransform inner = CreateRect("Inner", card, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(CARD_WIDTH - 2f, CARD_HEIGHT - 2f));
            inner.gameObject.AddComponent<Image>().color = COLOR_CARD;

            // 썸네일 (정사각 렌더라 비율 유지로 넣는다)
            RectTransform thumb = CreateRect("Thumb", inner, new Vector2(0.5f, 1f), new Vector2(0f, -56f),
                new Vector2(CARD_WIDTH - 24f, 104f));
            Image thumbImage = thumb.gameObject.AddComponent<Image>();
            if (entry.thumbnail != null)
            {
                // 벽지 스와치는 이미지 자체에 색이 찍혀 있으므로 흰색으로 둔다 (tint를 곱하면 두 번 어두워진다)
                thumbImage.sprite = entry.thumbnail;
                thumbImage.preserveAspect = true;
                thumbImage.color = Color.white;
            }
            else
            {
                thumbImage.color = entry.tint; // 썸네일이 없으면 색 사각형으로 대체
            }

            // 카드 안 요소는 모두 카드 위쪽 끝을 기준으로 위에서 아래로 쌓는다
            var topAnchor = new Vector2(0.5f, 1f);
            CreateText(inner, entry.displayName, 22, FontStyle.Normal, COLOR_TEXT,
                new Vector2(0f, -124f), new Vector2(CARD_WIDTH - 20f, 26f), TextAnchor.MiddleCenter, topAnchor);
            CreateText(inner, $"${entry.price}", 26, FontStyle.Bold, COLOR_PRICE,
                new Vector2(0f, -150f), new Vector2(CARD_WIDTH - 20f, 28f), TextAnchor.MiddleCenter, topAnchor);

            RectTransform buy = CreateRect("Buy", inner, new Vector2(0.5f, 1f), new Vector2(0f, -184f),
                new Vector2(CARD_WIDTH - 30f, 34f));
            buy.gameObject.AddComponent<Image>().color = COLOR_BRAND;
            Button button = buy.gameObject.AddComponent<Button>();
            CatalogEntry captured = entry;
            button.onClick.AddListener(() => Buy(captured));

            CreateText(buy, "구매", 22, FontStyle.Bold, Color.white,
                Vector2.zero, new Vector2(CARD_WIDTH - 30f, 36f), TextAnchor.MiddleCenter);
        }

        // ─────────────────────── 구매 처리 ───────────────────────

        /// <summary>
        /// 결제 후 물건을 만들어 플레이어 손에 들려준다.
        /// 인벤토리가 가득 차 받지 못하면 결제를 되돌린다 — 돈만 빠지는 상황을 막는다.
        /// </summary>
        private void Buy(CatalogEntry entry)
        {
            // 방 확장은 손에 드는 물건이 아니라 즉시 적용되는 업그레이드다 — 결제도 RoomDecor가 맡는다
            if (entry.category == ShopCategory.Expand)
            {
                if (_roomDecor == null)
                {
                    ShowNotice("방을 찾지 못해 확장할 수 없습니다", false);
                    return;
                }

                string failReason;
                if (!_roomDecor.TryExpandRoom(out failReason))
                {
                    ShowNotice(failReason, false);
                    return;
                }

                ShowNotice($"방을 넓혔습니다 ({_roomDecor.ExpandLevel}/{RoomDecor.MAX_EXPAND_LEVEL})", true);
                RebuildGrid(); // 카드의 현재 단계 표시를 갱신한다
                return;
            }

            if (entry.prefab == null)
            {
                ShowNotice("프리팹이 연결되지 않은 품목입니다", false);
                return;
            }

            if (!MoneyManager.TrySpend(entry.price))
            {
                ShowNotice($"잔액 부족 — ${entry.price} 필요 (보유 ${MoneyManager.Balance:0.##})", false);
                return;
            }

            GameObject item = Instantiate(entry.prefab, _itemPickup.transform.position + Vector3.up, Quaternion.identity);

            // 바닥재는 벽지와 같은 롤 프리팹을 쓰므로, 이름으로 용도를 구분해 준다
            // (RoomDecor가 이 이름을 보고 벽이 아니라 바닥에 바른다)
            item.name = entry.category == ShopCategory.Floor
                ? RoomDecor.FLOOR_ROLL_NAME
                : entry.prefab.name; // "(Clone)" 접미사 제거 — 이름 규약 유지
            item.SetActive(true); // 코드 카탈로그 템플릿은 비활성 상태라 복제본을 깨워야 한다

            // 벽지·바닥재는 같은 롤 프리팹을 색만 바꿔 쓴다. 공유 머티리얼을 건드리면 원본 에셋이 오염되므로
            // 인스턴스 머티리얼(renderer.material)로 갈아끼운다.
            if (entry.category == ShopCategory.Wallpaper || entry.category == ShopCategory.Floor)
            {
                foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>())
                {
                    renderer.material.color = entry.tint;
                }
            }

            PickupableItem pickupable = item.GetComponent<PickupableItem>();
            if (pickupable == null)
            {
                pickupable = item.AddComponent<PickupableItem>();
            }
            pickupable.OriginReturnEnabled = false;

            if (!_playerActor.TryReceiveItem(pickupable))
            {
                Destroy(item);
                MoneyManager.Add(entry.price); // 환불
                ShowNotice("손이 가득 찼습니다 — 비우고 다시 시도하세요", false);
                return;
            }

            ShowNotice($"{entry.displayName} 구매 완료 — 손에 들렸습니다", true);
            UpdateBalanceText();
        }

        private void ShowNotice(string message, bool success)
        {
            if (_noticeText == null)
            {
                return;
            }
            _noticeText.text = message;
            _noticeText.color = success ? new Color(0.13f, 0.6f, 0.36f) : COLOR_PRICE;
            _noticeTimer = NOTICE_SECONDS;
        }

        private void UpdateBalanceText()
        {
            if (_balanceText != null)
            {
                _balanceText.text = $"보유 ${MoneyManager.Balance:0.##}  ";
            }
        }

        // ─────────────────────── 조립 헬퍼 ───────────────────────

        private static RectTransform CreateRect(string rectName, RectTransform parent, Vector2 anchor,
            Vector2 anchoredPosition, Vector2 size)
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

        /// <summary>
        /// 텍스트 한 줄을 만든다. anchorPoint를 (0.5, 1)로 주면 부모 위쪽 끝 기준으로 배치되어
        /// 카드처럼 위에서 아래로 쌓는 레이아웃에 쓸 수 있다 (기본값은 부모 중앙 기준).
        /// </summary>
        private Text CreateText(RectTransform parent, string content, int size, FontStyle style, Color color,
            Vector2 position, Vector2 rectSize, TextAnchor alignment, Vector2? anchorPoint = null)
        {
            RectTransform rect = CreateRect("Text", parent, anchorPoint ?? new Vector2(0.5f, 0.5f), position, rectSize);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false; // 글자가 버튼 클릭을 가로채지 않게 한다
            // 박스보다 글자 줄 높이가 크면 Unity가 통째로 잘라내(빈 줄로) 버린다 —
            // 한글은 라틴 문자보다 줄 높이가 커서 특히 잘 걸리므로 넘침을 허용한다
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }
    }
}
