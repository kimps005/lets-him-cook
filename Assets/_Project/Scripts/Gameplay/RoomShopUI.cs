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
            Storage, // 판매 목록이 아니라 "사 둔 물건"을 꺼내는 탭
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
        private static readonly string[] CATEGORY_LABELS = { "가구", "펫", "벽지", "바닥", "방 확장", "보관함" };
        private static readonly ShopCategory[] CATEGORY_VALUES =
        {
            ShopCategory.Furniture, ShopCategory.Pet, ShopCategory.Wallpaper, ShopCategory.Floor, ShopCategory.Expand,
            ShopCategory.Storage
        };

        private ScrollRect _gridScroll; // 상품 그리드 세로 스크롤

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
            // 구매한 물건은 보관함(RoomDecor)에 담기고 꺼내기도 RoomDecor가 맡으므로,
            // 상점 UI는 더 이상 플레이어의 손(Player_ItemPickup/Actor)을 직접 다루지 않는다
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

            if (Scripts.KeyBindings.GameplayInputLocked || !Input.GetKeyDown(_toggleKey))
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

            // 보관함 탭: 판매 목록이 아니라 이미 사 둔 재고를 카드로 늘어놓는다 (구매 순)
            if (category == ShopCategory.Storage)
            {
                if (_roomDecor == null)
                {
                    return generated;
                }

                IReadOnlyList<RoomDecor.StoredItem> storage = _roomDecor.Storage;
                for (int i = 0; i < storage.Count; i++)
                {
                    CatalogEntry source = ResolveCatalogEntry(storage[i].prefabName);
                    generated.Add(new CatalogEntry
                    {
                        displayName = source != null ? source.displayName : storage[i].prefabName,
                        price = 0, // 이미 결제된 물건이라 가격 자리에는 "보유 중"을 찍는다
                        category = ShopCategory.Storage,
                        prefab = source != null ? source.prefab : null,
                        thumbnail = source != null ? source.thumbnail : null,
                        // 색을 골라 산 물건은 그 색으로, 아니면 카탈로그 기본색으로 보여준다
                        tint = storage[i].tint.a > 0f ? storage[i].tint
                            : (source != null ? source.tint : Color.gray),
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

        /// <summary>
        /// 보관함 항목의 표시 이름·썸네일·기본색을 판매 카탈로그에서 되찾는다.
        /// 보관함은 오브젝트 이름만 저장하므로, 카드에 쓸 나머지 정보는 여기서 역조회한다.
        /// </summary>
        private CatalogEntry ResolveCatalogEntry(string prefabName)
        {
            foreach (CatalogEntry entry in _catalog)
            {
                if (entry != null && entry.prefab != null && entry.prefab.name == prefabName)
                {
                    return entry;
                }
            }
            foreach (CatalogEntry entry in RoomExtraCatalog.BuildEntries())
            {
                if (entry.prefab != null && entry.prefab.name == prefabName)
                {
                    return entry;
                }
            }
            return null;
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
                // 보관함 탭에서는 shown이 곧 보관함 목록이라 인덱스가 1:1로 대응한다 (꺼낼 대상 지정용)
                BuildCard(shown[i], position, _category == ShopCategory.Storage ? i : -1);
            }

            // 콘텐츠 높이를 실제 줄 수에 맞춰 늘려야 ScrollRect가 넘친 만큼 스크롤을 허용한다
            int rowCount = Mathf.CeilToInt(shown.Count / (float)GRID_COLUMNS);
            float contentHeight = 22f + rowCount * (CARD_HEIGHT + CARD_GAP) + 30f;
            _gridRoot.sizeDelta = new Vector2(_gridRoot.sizeDelta.x, Mathf.Max(contentHeight, 1f));
            _gridRoot.anchoredPosition = Vector2.zero; // 카테고리를 바꾸면 항상 맨 위에서 시작
        }

        /// <summary>
        /// 상품 카드 하나: 썸네일 · 이름 · 가격 · [구매] 버튼.
        /// storageIndex가 0 이상이면 보관함 카드로, 가격 대신 "보유 중"을 찍고 버튼이 [꺼내기]가 된다.
        /// </summary>
        private void BuildCard(CatalogEntry entry, Vector2 position, int storageIndex = -1)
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
                // 전용 스프라이트가 없는 코드 조립 품목(소파·펫·창문 등)은 실물 3D를 즉석 촬영해 보여준다
                Sprite generated = GetGeneratedThumbnail(entry.prefab);
                if (generated != null)
                {
                    thumbImage.sprite = generated;
                    thumbImage.preserveAspect = true;
                    thumbImage.color = Color.white;
                }
                else
                {
                    thumbImage.color = entry.tint; // 촬영도 실패하면 색 사각형으로 대체
                }
            }

            // 색 선택 품목(펫 침대/사료 그릇)은 썸네일 아래에 색 스와치를 얹는다
            if (IsTintable(entry))
            {
                BuildTintSwatches(inner, entry);
            }

            // 카드 안 요소는 모두 카드 위쪽 끝을 기준으로 위에서 아래로 쌓는다
            var topAnchor = new Vector2(0.5f, 1f);
            CreateText(inner, entry.displayName, 22, FontStyle.Normal, COLOR_TEXT,
                new Vector2(0f, -124f), new Vector2(CARD_WIDTH - 20f, 26f), TextAnchor.MiddleCenter, topAnchor);
            bool isStorageCard = storageIndex >= 0;
            CreateText(inner, isStorageCard ? "보유 중" : $"${entry.price}", 26, FontStyle.Bold, COLOR_PRICE,
                new Vector2(0f, -150f), new Vector2(CARD_WIDTH - 20f, 28f), TextAnchor.MiddleCenter, topAnchor);

            RectTransform buy = CreateRect("Buy", inner, new Vector2(0.5f, 1f), new Vector2(0f, -184f),
                new Vector2(CARD_WIDTH - 30f, 34f));
            buy.gameObject.AddComponent<Image>().color = COLOR_BRAND;
            Button button = buy.gameObject.AddComponent<Button>();
            if (isStorageCard)
            {
                int capturedIndex = storageIndex;
                button.onClick.AddListener(() => TakeOutFromStorage(capturedIndex));
            }
            else
            {
                CatalogEntry captured = entry;
                button.onClick.AddListener(() => Buy(captured));
            }

            CreateText(buy, isStorageCard ? "꺼내기" : "구매", 22, FontStyle.Bold, Color.white,
                Vector2.zero, new Vector2(CARD_WIDTH - 30f, 36f), TextAnchor.MiddleCenter);
        }

        /// <summary>보관함에서 물건을 꺼내 손에 들려준다 — 설치 방법 안내와 함께.</summary>
        private void TakeOutFromStorage(int storageIndex)
        {
            if (_roomDecor == null)
            {
                ShowNotice("방을 찾지 못했습니다", false);
                return;
            }

            string failReason;
            if (!_roomDecor.TryTakeFromStorage(storageIndex, out failReason))
            {
                ShowNotice(failReason, false);
                return;
            }

            ShowNotice("꺼냈습니다 — E와 마우스 휠로 설치하세요!", true);
            ScreenToast.Show("E와 마우스 휠로 설치하세요!");
            RebuildGrid(); // 꺼낸 항목을 목록에서 지운다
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

            // 창문은 손에 드는 자재가 아니라 구매 즉시 자동 시공된다 —
            // 빈 벽 중앙부터 채우고, 다 차면 벽마다 양옆 2개로 벌어진다 (RoomDecor가 배정)
            if (entry.prefab.name == RoomDecor.WINDOW_ITEM_NAME)
            {
                if (_roomDecor == null)
                {
                    ShowNotice("방을 찾지 못해 시공할 수 없습니다", false);
                    return;
                }
                if (!MoneyManager.TrySpend(entry.price))
                {
                    ShowNotice($"잔액 부족 — ${entry.price} 필요 (보유 ${MoneyManager.Balance:0.##})", false);
                    return;
                }

                string windowFailReason;
                if (!_roomDecor.TryBuyWindow(out windowFailReason))
                {
                    MoneyManager.Add(entry.price); // 환불
                    ShowNotice(windowFailReason, false);
                    return;
                }

                ShowNotice("창문이 설치되었습니다 — 방에서 확인하세요", true);
                UpdateBalanceText();
                return;
            }

            if (!MoneyManager.TrySpend(entry.price))
            {
                ShowNotice($"잔액 부족 — ${entry.price} 필요 (보유 ${MoneyManager.Balance:0.##})", false);
                return;
            }

            if (_roomDecor == null)
            {
                MoneyManager.Add(entry.price); // 환불 — 담을 보관함이 없다
                ShowNotice("방을 찾지 못해 보관할 수 없습니다", false);
                return;
            }

            // 바닥재는 벽지와 같은 롤 프리팹을 쓰므로, 이름으로 용도를 구분해 저장한다
            // (RoomDecor가 이 이름을 보고 벽이 아니라 바닥에 바른다)
            string storedName = entry.category == ShopCategory.Floor
                ? RoomDecor.FLOOR_ROLL_NAME
                : entry.prefab.name; // "(Clone)" 접미사 없는 이름 규약 유지

            // 보관함에는 실물 대신 "무엇을 어떤 색으로 샀는지"만 남긴다 — 꺼낼 때 템플릿에서 복제된다.
            // 벽지·바닥재는 카드 색이 곧 롤 색이고, 펫 침대·사료 그릇은 고른 색을 따른다.
            Color storedTint = new Color(0f, 0f, 0f, 0f); // a<=0 = 색 지정 없음
            if (entry.category == ShopCategory.Wallpaper || entry.category == ShopCategory.Floor)
            {
                storedTint = entry.tint;
            }
            else if (_selectedTints.TryGetValue(storedName, out Color chosenTint))
            {
                storedTint = chosenTint;
            }

            _roomDecor.AddToStorage(storedName, storedTint);

            ShowNotice($"{entry.displayName} 구매 완료 — 보관함에 담겼습니다", true);
            bool isPet = storedName.StartsWith("Pet_Dog") || storedName.StartsWith("Pet_Cat");
            if (isPet)
            {
                ScreenToast.Show("펫은 매일 밥을 줘야 합니다. 사료 그릇과 펫 사료를 사고, 사료를 든 채 그릇에 F를 누르세요");
            }
            UpdateBalanceText();
            if (_category == ShopCategory.Storage)
            {
                RebuildGrid(); // 보관함 탭을 보고 있었다면 방금 산 물건을 바로 띄운다
            }
        }

        // ─────────────────────── 색 선택 (펫 침대/사료 그릇) ───────────────────────

        // 색 선택을 지원하는 품목 — 카드에 스와치 버튼이 붙고, 구매 시 선택 색이 입혀진다
        private static readonly string[] TINTABLE_ITEMS = { "Pet_Bed", "Pet_FoodBowl" };

        private static readonly Color[] TINT_OPTIONS =
        {
            new Color(0.8f, 0.35f, 0.3f),   // 빨강
            new Color(0.35f, 0.5f, 0.8f),   // 파랑
            new Color(0.85f, 0.75f, 0.35f), // 노랑
            new Color(0.45f, 0.7f, 0.45f),  // 초록
        };

        // 품목별 선택 색 — 항목이 없으면 기본색으로 구매된다
        private readonly Dictionary<string, Color> _selectedTints = new Dictionary<string, Color>();

        private static bool IsTintable(CatalogEntry entry)
        {
            if (entry.prefab == null)
            {
                return false;
            }
            foreach (string tintableName in TINTABLE_ITEMS)
            {
                if (entry.prefab.name == tintableName)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 썸네일 하단에 색 스와치 버튼을 얹는다 — 클릭해 색을 고르고(흰 테두리 표시),
        /// 같은 색을 다시 클릭하면 기본색으로 돌아간다.
        /// </summary>
        private void BuildTintSwatches(RectTransform inner, CatalogEntry entry)
        {
            string itemName = entry.prefab.name;
            var frames = new Image[TINT_OPTIONS.Length];

            System.Action refreshFrames = () =>
            {
                for (int i = 0; i < frames.Length; i++)
                {
                    bool selected = _selectedTints.TryGetValue(itemName, out Color current)
                        && current == TINT_OPTIONS[i];
                    frames[i].enabled = selected;
                }
            };

            for (int i = 0; i < TINT_OPTIONS.Length; i++)
            {
                int index = i;
                float x = -33f + i * 22f;

                // 선택 표시용 흰 테두리(바깥) + 색 스와치(안쪽)
                RectTransform frameRect = CreateRect("TintFrame", inner, new Vector2(0.5f, 1f),
                    new Vector2(x, -102f), new Vector2(24f, 24f));
                Image frame = frameRect.gameObject.AddComponent<Image>();
                frame.color = Color.white;
                frames[i] = frame;

                RectTransform swatchRect = CreateRect("Tint", frameRect, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(20f, 20f));
                Image swatch = swatchRect.gameObject.AddComponent<Image>();
                swatch.color = TINT_OPTIONS[i];

                Button button = swatchRect.gameObject.AddComponent<Button>();
                button.onClick.AddListener(() =>
                {
                    if (_selectedTints.TryGetValue(itemName, out Color current) && current == TINT_OPTIONS[index])
                    {
                        _selectedTints.Remove(itemName); // 같은 색 재클릭 = 기본색으로
                    }
                    else
                    {
                        _selectedTints[itemName] = TINT_OPTIONS[index];
                    }
                    refreshFrames();
                });
            }

            refreshFrames();
        }

        // 즉석 촬영 썸네일 캐시 — 프리팹당 1회만 렌더링한다 (탭 전환/재오픈마다 재촬영 방지)
        private static readonly Dictionary<GameObject, Sprite> _generatedThumbnails = new Dictionary<GameObject, Sprite>();

        /// <summary>프리팹(코드 조립 템플릿)의 3D 모습을 촬영한 썸네일을 돌려준다. 실패 시 null.</summary>
        private static Sprite GetGeneratedThumbnail(GameObject prefab)
        {
            if (prefab == null)
            {
                return null;
            }
            if (_generatedThumbnails.TryGetValue(prefab, out Sprite cached))
            {
                return cached;
            }

            // 펫은 쿼터뷰 대신 얼굴이 보이는 3/4 앞모습으로 촬영한다
            // (정중앙 정면은 꼬리가 머리 위 막대처럼 겹쳐 보여 살짝 비껴 잡는다)
            bool isPet = prefab.name.StartsWith("Pet_Dog") || prefab.name.StartsWith("Pet_Cat");

            // 앞뒤가 뚜렷한 가구도 앞면이 화면을 보게 촬영한다.
            // 기본 쿼터뷰는 (1,1,-1) — 카메라가 -z 쪽에 서는데 이 가구들의 앞면은 +z라서
            // 소파·의자는 등받이만, 책장은 뒤판만 찍혀 무슨 물건인지 알아보기 어려웠다.
            bool isFrontFacing = prefab.name.StartsWith("Furniture_Sofa")
                || prefab.name.StartsWith("Furniture_Chair")
                || prefab.name.StartsWith("Furniture_Bookshelf");

            Texture2D icon;
            if (isPet)
            {
                icon = Scripts.UI.ItemIconGenerator.GetIcon(prefab, new Vector3(0.35f, 0.5f, 1f));
            }
            else if (isFrontFacing)
            {
                icon = Scripts.UI.ItemIconGenerator.GetIcon(prefab, new Vector3(1f, 1f, 1f)); // 앞쪽 쿼터뷰
            }
            else
            {
                icon = Scripts.UI.ItemIconGenerator.GetIcon(prefab);
            }
            Sprite sprite = icon != null
                ? Sprite.Create(icon, new Rect(0f, 0f, icon.width, icon.height), new Vector2(0.5f, 0.5f))
                : null;
            _generatedThumbnails[prefab] = sprite;
            return sprite;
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
