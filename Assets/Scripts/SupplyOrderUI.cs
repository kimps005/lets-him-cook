using System;
using System.Collections.Generic;
using Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Scripts
{
    /// <summary>
    /// 재료 신청 키오스크의 화면 UI.
    /// 창고 선반의 재료 목록을 행으로 나열하고 [-]/[+]로 수량을 정한 뒤 [신청 확정]으로 결제/저장한다.
    /// 캔버스는 코드로 조립하며(프로젝트 UI 공통 규약), 열려 있는 동안 커서를 풀고
    /// 플레이어 이동/시점 조작을 잠근다.
    /// </summary>
    public class SupplyOrderUI : MonoBehaviour
    {
        // 태블릿 쇼핑 페이지 치수 (1920×1080 기준) — 내 방 가구 상점(RoomShopUI)과 같은 시각 언어를 쓴다
        private const float TABLET_WIDTH = 1300f;
        private const float TABLET_HEIGHT = 820f;
        private const float BEZEL = 26f;
        private const float TOP_BAR_HEIGHT = 62f;
        private const float SIDE_WIDTH = 180f;
        private const float FOOTER_HEIGHT = 78f;
        private const float CARD_WIDTH = 190f;
        private const float CARD_HEIGHT = 190f; // 3행이 하단 합계 바에 물리지 않는 최대 높이
        private const float CARD_GAP = 10f;
        private const int GRID_COLUMNS = 5;
        private const float RAISE_SECONDS = 0.32f;
        private const float RAISE_TILT = 7f;

        // 팔레트 — 가구 상점은 초록, 재료 마트는 주황으로 구분한다
        private static readonly Color COLOR_BEZEL = new Color(0.13f, 0.14f, 0.16f);
        private static readonly Color COLOR_PAGE = new Color(0.98f, 0.98f, 0.99f);
        private static readonly Color COLOR_BRAND = new Color(0.93f, 0.49f, 0.15f);
        private static readonly Color COLOR_SIDE = new Color(0.95f, 0.95f, 0.96f);
        private static readonly Color COLOR_CARD_LINE = new Color(0.89f, 0.89f, 0.91f);
        private static readonly Color COLOR_TEXT = new Color(0.16f, 0.17f, 0.19f);
        private static readonly Color COLOR_SUB = new Color(0.50f, 0.53f, 0.57f);
        private static readonly Color COLOR_PRICE = new Color(0.90f, 0.24f, 0.24f);
        private static readonly Color COLOR_HAND = new Color(0.87f, 0.71f, 0.58f);

        // 재료명 → 썸네일 파일명(로마자). 한글 파일명을 Resources 경로로 쓰지 않기 위한 매핑이다
        private static readonly Dictionary<string, string> THUMB_NAMES = new Dictionary<string, string>
        {
            { "밑 빵", "BunBottom" }, { "윗 빵", "BunTop" }, { "패티", "Patty" },
            { "치즈", "Cheese" }, { "생베이컨", "Bacon" }, { "양상추", "Lettuce" },
            { "토마토", "Tomato" }, { "양파", "Onion" }, { "피클", "Pickle" },
            { "감자", "Potato" }, { "음료", "Drink" },
        };

        /// <summary>주문 행 하나의 표시 정보 — 키오스크가 선반 칸(ShelfSlot)을 재료명으로 집계해 만든다.</summary>
        public class RowInfo
        {
            public string Name;    // 재료명 (선반 라벨과 동일)
            public int Stock;      // 현재 창고 재고 합
            public int MaxCount;   // 창고 수용량 합 (신청 상한)
            public float UnitCost; // 낱개 원가($)
        }

        /// <summary>UI가 열려 있는지 여부 — 키오스크가 입력 분기에 사용한다.</summary>
        public bool IsOpen { get; private set; }

        private const float NOTICE_SHOW_SECONDS = 1.5f; // 초과 주문 안내가 유지되는 시간

        private Canvas _canvas;
        private RectTransform _panel;   // 태블릿 화면(쇼핑 페이지) 영역
        private RectTransform _tablet;  // 아래에서 들어 올려지는 태블릿 본체
        private float _raiseProgress;
        private Font _font;
        private Player_Movement _playerMovement;
        private Behaviour _cameraRig;
        private Scripts.UI.Crosshair_UI _crosshair;
        private float _noticeTimer; // 초과 주문 안내 잔여 시간 — 끝나면 합계 표시로 복원

        // 행 상태: 재료명 ↔ 수량 텍스트/수량 값
        private readonly List<RowInfo> _rows = new List<RowInfo>();
        private readonly Dictionary<string, int> _quantities = new Dictionary<string, int>();
        private readonly Dictionary<string, Text> _quantityTexts = new Dictionary<string, Text>();
        private Func<Dictionary<string, int>, bool> _onConfirm; // false 반환 = 결제 실패 (창 유지)
        private Text _totalText;
        private float _alreadyPaid; // 이전 확정에서 이미 결제된 금액 — 재확정 시 차액만 청구됨을 안내

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            _playerMovement = FindFirstObjectByType<Player_Movement>();
            _cameraRig = FindFirstObjectByType<Scripts.Camera.CameraRig>();
            _crosshair = FindFirstObjectByType<Scripts.UI.Crosshair_UI>();
        }

        private void Update()
        {
            UpdateRaiseAnimation();

            // 초과 주문 안내가 끝나면 합계 표시로 되돌린다
            if (_noticeTimer > 0f)
            {
                _noticeTimer -= Time.deltaTime;
                if (_noticeTimer <= 0f && IsOpen)
                {
                    UpdateTotalText();
                }
            }
        }

        /// <summary>신청 UI를 연다. 이전에 확정해 둔 수량이 있으면 그대로 보여준다.</summary>
        public void Open(List<RowInfo> rows, Dictionary<string, int> pendingOrder,
            Func<Dictionary<string, int>, bool> onConfirm, float alreadyPaid = 0f)
        {
            if (IsOpen)
            {
                return;
            }

            _onConfirm = onConfirm;
            _alreadyPaid = alreadyPaid;
            _rows.Clear();
            _rows.AddRange(rows);
            _quantities.Clear();
            foreach (RowInfo row in _rows)
            {
                int saved = pendingOrder.TryGetValue(row.Name, out int pending) ? pending : 0;
                // 이전 확정 이후 재고가 늘었을 수 있으므로 불러온 수량도 빈 자리 상한으로 잘라낸다
                _quantities[row.Name] = Mathf.Min(saved, GetOrderCap(row));
            }

            EnsureEventSystem();
            BuildCanvas();
            SetPlayerControlLocked(true);
            IsOpen = true;
        }

        /// <summary>UI를 닫고 조작 잠금을 해제한다. (확정하지 않은 변경은 버려진다)</summary>
        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            Destroy(_canvas.gameObject);
            _tablet = null;
            _quantityTexts.Clear();
            SetPlayerControlLocked(false);
            IsOpen = false;
        }

        private void Confirm()
        {
            // 결제(키오스크 쪽)가 실패하면 창을 유지하고 잔액 부족을 안내한다
            if (_onConfirm != null && !_onConfirm(new Dictionary<string, int>(_quantities)))
            {
                _totalText.text = $"잔액 부족!  합계 ${GetSelectionTotal():0.##} / 보유 ${MoneyManager.Balance:0.##}";
                _totalText.color = new Color(1f, 0.4f, 0.35f);
                return;
            }
            Close();
        }

        /// <summary>현재 선택된 수량 기준 재료비 합계($).</summary>
        private float GetSelectionTotal()
        {
            float total = 0f;
            foreach (RowInfo row in _rows)
            {
                total += _quantities[row.Name] * row.UnitCost;
            }
            return total;
        }

        /// <summary>합계 줄 갱신: 재료비 합계와 보유 현금, 기결제 차감 안내.</summary>
        private void UpdateTotalText()
        {
            float total = GetSelectionTotal();
            string paidNote = _alreadyPaid > 0f ? $"  (기결제 ${_alreadyPaid:0.##} 차감)" : "";
            _totalText.text = $"합계 ${total:0.##}{paidNote}   ·   보유 ${MoneyManager.Balance:0.##}";
            _totalText.color = new Color(1f, 0.85f, 0.35f);
        }

        /// <summary>uGUI 버튼 입력에 필요한 EventSystem이 씬에 없으면 만든다.</summary>
        private static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var eventSystemGo = new GameObject("EventSystem");
                eventSystemGo.AddComponent<EventSystem>();
                eventSystemGo.AddComponent<StandaloneInputModule>();
            }
        }

        /// <summary>열려 있는 동안 커서를 풀고 이동/시점 스크립트를 잠근다.</summary>
        private void SetPlayerControlLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = locked;

            // 신청 UI가 열려 있는 동안 화면 중앙 십자 에임을 숨긴다 (설정창과 동일 규약)
            if (_crosshair != null)
            {
                _crosshair.SetVisible(!locked);
            }
            if (_playerMovement != null)
            {
                _playerMovement.enabled = !locked;
            }
            if (_cameraRig != null)
            {
                _cameraRig.enabled = !locked;
            }
        }

        // ─────────────────────────── UI 조립 ───────────────────────────

        /// <summary>태블릿이 화면 아래에서 손에 들려 올라오는 연출 (가구 상점과 동일 규약).</summary>
        private void UpdateRaiseAnimation()
        {
            if (_tablet == null || _raiseProgress >= 1f)
            {
                return;
            }

            _raiseProgress = Mathf.Clamp01(_raiseProgress + Time.unscaledDeltaTime / RAISE_SECONDS);
            float eased = 1f - (1f - _raiseProgress) * (1f - _raiseProgress); // easeOut
            _tablet.anchoredPosition = new Vector2(0f, Mathf.Lerp(-(TABLET_HEIGHT + 240f), 0f, eased));
            _tablet.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(RAISE_TILT, 0f, eased));
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("SupplyOrderCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 20; // 다른 HUD 위에 표시
            canvasGo.AddComponent<GraphicRaycaster>();

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var canvasRect = _canvas.transform as RectTransform;
            RectTransform dim = CreateRect("Dim", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2200f, 1300f));
            dim.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);

            // 태블릿 본체 (아래에서 올라오는 대상)
            _tablet = CreateRect("Tablet", canvasRect, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -(TABLET_HEIGHT + 240f)), new Vector2(TABLET_WIDTH, TABLET_HEIGHT));
            _tablet.gameObject.AddComponent<Image>().color = COLOR_BEZEL;
            _raiseProgress = 0f;
            BuildHands();

            float pageWidth = TABLET_WIDTH - BEZEL * 2f;
            float pageHeight = TABLET_HEIGHT - BEZEL * 2f;
            _panel = CreateRect("Screen", _tablet, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(pageWidth, pageHeight));
            _panel.gameObject.AddComponent<Image>().color = COLOR_PAGE;

            // 상단 브랜드 바
            RectTransform bar = CreateRect("TopBar", _panel, new Vector2(0.5f, 1f),
                new Vector2(0f, -TOP_BAR_HEIGHT * 0.5f), new Vector2(pageWidth, TOP_BAR_HEIGHT));
            bar.gameObject.AddComponent<Image>().color = COLOR_BRAND;
            CreateText(bar, "  COOK팡 — 재료 신청", 30, FontStyle.Bold, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(20f, 0f), new Vector2(pageWidth - 40f, 44f), TextAnchor.MiddleLeft);
            CreateText(bar, "내일 아침 가게 앞 배달  ", 22, FontStyle.Normal, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(-20f, 0f), new Vector2(pageWidth - 40f, 44f), TextAnchor.MiddleRight);

            // 좌측 카테고리 (재료는 한 갈래뿐이라 표시 전용)
            RectTransform side = CreateRect("Category", _panel, new Vector2(0f, 1f),
                new Vector2(SIDE_WIDTH * 0.5f, -TOP_BAR_HEIGHT - (pageHeight - TOP_BAR_HEIGHT) * 0.5f),
                new Vector2(SIDE_WIDTH, pageHeight - TOP_BAR_HEIGHT));
            side.gameObject.AddComponent<Image>().color = COLOR_SIDE;
            CreateText(side, "CATEGORY", 20, FontStyle.Bold, COLOR_SUB,
                new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(SIDE_WIDTH - 24f, 28f), TextAnchor.MiddleLeft);
            RectTransform tab = CreateRect("Tab_All", side, new Vector2(0.5f, 1f), new Vector2(0f, -78f),
                new Vector2(SIDE_WIDTH - 20f, 48f));
            tab.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.95f);
            CreateText(tab, "전체 재료", 26, FontStyle.Normal, COLOR_TEXT,
                new Vector2(0.5f, 0.5f), new Vector2(14f, 0f), new Vector2(SIDE_WIDTH - 40f, 40f), TextAnchor.MiddleLeft);

            // 상품 카드 그리드
            float gridLeft = SIDE_WIDTH + 20f;
            float gridTop = -TOP_BAR_HEIGHT - 18f;
            for (int i = 0; i < _rows.Count; i++)
            {
                int col = i % GRID_COLUMNS;
                int rowIndex = i / GRID_COLUMNS;
                var position = new Vector2(
                    gridLeft + CARD_WIDTH * 0.5f + col * (CARD_WIDTH + CARD_GAP),
                    gridTop - CARD_HEIGHT * 0.5f - rowIndex * (CARD_HEIGHT + CARD_GAP));
                BuildCard(_rows[i], position);
            }

            // 하단: 합계 + 확정/닫기
            RectTransform footer = CreateRect("Footer", _panel, new Vector2(0.5f, 0f),
                new Vector2(0f, FOOTER_HEIGHT * 0.5f), new Vector2(pageWidth, FOOTER_HEIGHT));
            footer.gameObject.AddComponent<Image>().color = new Color(0.94f, 0.94f, 0.95f);

            _totalText = CreateText(footer, "", 24, FontStyle.Bold, COLOR_TEXT,
                new Vector2(0.5f, 0.5f), new Vector2(24f, 0f), new Vector2(pageWidth - 400f, 36f), TextAnchor.MiddleLeft);
            UpdateTotalText();

            // 닫기 버튼 오른쪽 끝이 화면 밖으로 나가지 않도록 두 버튼을 화면 안쪽으로 배치한다
            CreateButton(footer, "신청 확정", new Vector2(pageWidth * 0.5f - 244f, 0f), new Vector2(160f, 46f),
                COLOR_BRAND, Confirm);
            CreateButton(footer, "닫기", new Vector2(pageWidth * 0.5f - 86f, 0f), new Vector2(120f, 46f),
                new Color(0.62f, 0.64f, 0.67f), Close);
        }

        /// <summary>태블릿 좌우 아래를 감싸 쥔 두 손 (가구 상점과 동일).</summary>
        private void BuildHands()
        {
            float edgeX = TABLET_WIDTH * 0.5f - 14f;
            float edgeY = -TABLET_HEIGHT * 0.5f + 84f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                RectTransform palm = CreateRect("Palm", _tablet, new Vector2(0.5f, 0.5f),
                    new Vector2(edgeX * sign, edgeY - 44f), new Vector2(74f, 168f));
                palm.gameObject.AddComponent<Image>().color = COLOR_HAND;
                RectTransform thumb = CreateRect("Thumb", _tablet, new Vector2(0.5f, 0.5f),
                    new Vector2((edgeX - 26f) * sign, edgeY), new Vector2(40f, 84f));
                thumb.gameObject.AddComponent<Image>().color = COLOR_HAND;
            }
        }

        /// <summary>재료 한 종의 상품 카드: 썸네일 · 이름 · 창고 재고 · 단가 · [-] 수량 [+]</summary>
        private void BuildCard(RowInfo row, Vector2 position)
        {
            RectTransform card = CreateRect("Card_" + row.Name, _panel, new Vector2(0f, 1f), position,
                new Vector2(CARD_WIDTH, CARD_HEIGHT));
            card.gameObject.AddComponent<Image>().color = COLOR_CARD_LINE; // 테두리 대용 바탕

            RectTransform inner = CreateRect("Inner", card, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(CARD_WIDTH - 2f, CARD_HEIGHT - 2f));
            inner.gameObject.AddComponent<Image>().color = Color.white;

            RectTransform thumb = CreateRect("Thumb", inner, new Vector2(0.5f, 1f), new Vector2(0f, -46f),
                new Vector2(CARD_WIDTH - 24f, 80f));
            Image thumbImage = thumb.gameObject.AddComponent<Image>();
            Sprite sprite = LoadThumbnail(row.Name);
            if (sprite != null)
            {
                thumbImage.sprite = sprite;
                thumbImage.preserveAspect = true;
            }
            else
            {
                thumbImage.color = new Color(0.92f, 0.92f, 0.93f); // 썸네일이 없으면 빈 자리로 둔다
            }

            var topAnchor = new Vector2(0.5f, 1f);
            CreateText(inner, row.Name, 20, FontStyle.Bold, COLOR_TEXT,
                topAnchor, new Vector2(0f, -98f), new Vector2(CARD_WIDTH - 16f, 24f), TextAnchor.MiddleCenter);
            CreateText(inner, $"창고 {row.Stock}/{row.MaxCount}", 16, FontStyle.Normal, COLOR_SUB,
                topAnchor, new Vector2(0f, -119f), new Vector2(CARD_WIDTH - 16f, 20f), TextAnchor.MiddleCenter);
            CreateText(inner, $"개당 ${row.UnitCost:0.##}", 18, FontStyle.Bold, COLOR_PRICE,
                topAnchor, new Vector2(0f, -139f), new Vector2(CARD_WIDTH - 16f, 22f), TextAnchor.MiddleCenter);

            // 수량 조절 — 로직(ChangeQuantity)은 그대로 두고 모양만 카드에 맞춘다.
            // 카드 안 요소는 전부 카드 위쪽 끝(topAnchor) 기준으로 배치한다
            CreateButton(inner, "-", new Vector2(-58f, -168f), new Vector2(34f, 30f),
                new Color(0.85f, 0.86f, 0.88f), () => ChangeQuantity(row, -1), COLOR_TEXT, topAnchor);

            Text quantityText = CreateText(inner, _quantities[row.Name].ToString(), 22, FontStyle.Bold, COLOR_TEXT,
                topAnchor, new Vector2(0f, -168f), new Vector2(60f, 30f), TextAnchor.MiddleCenter);
            _quantityTexts[row.Name] = quantityText;

            CreateButton(inner, "+", new Vector2(58f, -168f), new Vector2(34f, 30f),
                COLOR_BRAND, () => ChangeQuantity(row, +1), Color.white, topAnchor);
        }

        // 즉석 촬영으로 만든 썸네일 캐시 — 재생성 비용(카메라 렌더링)을 재료당 1회로 제한한다
        private static readonly Dictionary<string, Sprite> _generatedThumbnails = new Dictionary<string, Sprite>();

        /// <summary>
        /// 재료명에 해당하는 썸네일 스프라이트를 돌려준다.
        /// ① Resources의 전용 PNG → ② 없으면 창고 선반의 실물 3D를 즉석 촬영(ItemIconGenerator)해 폴백.
        /// 브라우니·쿠키·새우·치킨처럼 전용 이미지가 없는 신규 재료도 빈 칸 없이 표시된다.
        /// </summary>
        private static Sprite LoadThumbnail(string ingredientName)
        {
            if (THUMB_NAMES.TryGetValue(ingredientName, out string file))
            {
                Sprite fromResources = Resources.Load<Sprite>("UI/Ingredients/" + file);
                if (fromResources != null)
                {
                    return fromResources;
                }
            }

            if (_generatedThumbnails.TryGetValue(ingredientName, out Sprite cached))
            {
                return cached;
            }

            foreach (ShelfSlot slot in ShelfSlot.All)
            {
                if (slot == null || slot.IngredientName != ingredientName)
                {
                    continue;
                }
                GameObject sample = slot.GetDisplaySample();
                if (sample == null)
                {
                    continue;
                }
                Texture2D icon = Scripts.UI.ItemIconGenerator.GetIcon(sample);
                if (icon == null)
                {
                    continue;
                }
                Sprite generated = Sprite.Create(icon, new Rect(0f, 0f, icon.width, icon.height), new Vector2(0.5f, 0.5f));
                _generatedThumbnails[ingredientName] = generated;
                return generated;
            }
            return null;
        }

        private void ChangeQuantity(RowInfo row, int delta)
        {
            // 상한: 창고 빈 자리 수 (남은 재고가 자리를 차지하므로, 수용량 15에 재고 3이면 12개까지만)
            int cap = GetOrderCap(row);

            // 빈 자리를 초과하는 주문 시도 — 수량은 그대로 두고 안내만 잠시 띄운다
            if (delta > 0 && _quantities[row.Name] >= cap)
            {
                _totalText.text = $"{row.Name} 재고가 충분합니다.  (창고 {row.Stock}/{row.MaxCount})";
                _totalText.color = new Color(1f, 0.55f, 0.35f);
                _noticeTimer = NOTICE_SHOW_SECONDS;
                return;
            }

            _quantities[row.Name] = Mathf.Clamp(_quantities[row.Name] + delta, 0, cap);
            _quantityTexts[row.Name].text = _quantities[row.Name].ToString();
            UpdateTotalText();
        }

        /// <summary>이 재료의 주문 가능 상한 = 창고 수용량 − 현재 재고 (빈 자리 수).</summary>
        private static int GetOrderCap(RowInfo row)
        {
            return Mathf.Max(0, row.MaxCount - row.Stock);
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

        private Text CreateText(RectTransform parent, string content, int size, FontStyle style, Color color,
            Vector2 anchor, Vector2 position, Vector2 rectSize, TextAnchor alignment)
        {
            RectTransform rect = CreateRect("Text", parent, anchor, position, rectSize);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false; // 글자가 버튼 클릭을 가로채지 않게 한다
            // 박스보다 줄 높이가 크면 Unity가 글자를 통째로 잘라낸다 — 한글에서 특히 잘 걸린다
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return text;
        }

        /// <summary>
        /// 버튼 하나를 만든다. anchorPoint를 (0.5, 1)로 주면 부모 위쪽 끝 기준으로 배치되어
        /// 카드처럼 위에서 아래로 쌓는 레이아웃에 쓸 수 있다 (기본값은 부모 중앙 기준).
        /// </summary>
        private void CreateButton(RectTransform parent, string label, Vector2 position, Vector2 size, Color color,
            Action onClick, Color? labelColor = null, Vector2? anchorPoint = null)
        {
            RectTransform rect = CreateRect("Button_" + label, parent, anchorPoint ?? new Vector2(0.5f, 0.5f), position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;

            Button button = rect.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => onClick());

            CreateText(rect, label, 20, FontStyle.Bold, labelColor ?? Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, size, TextAnchor.MiddleCenter);
        }
    }
}
