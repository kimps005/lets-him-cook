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
        private const float PANEL_WIDTH = 560f;
        private const float ROW_HEIGHT = 40f;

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
        private RectTransform _panel;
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

            // 중앙 패널: 제목 + 재료 행들 + 합계 줄 + 하단 버튼 2개
            float panelHeight = 96f + _rows.Count * ROW_HEIGHT + 40f + 64f;
            _panel = CreateRect("Panel", _canvas.transform as RectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PANEL_WIDTH, panelHeight));
            _panel.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.12f, 0.14f, 0.96f);

            CreateText(_panel, "재료 신청 — 내일 아침 가게 앞 배달", 26, FontStyle.Bold, Color.white,
                new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(PANEL_WIDTH - 40f, 40f), TextAnchor.MiddleCenter);

            for (int i = 0; i < _rows.Count; i++)
            {
                BuildRow(_rows[i], -78f - i * ROW_HEIGHT);
            }

            // 합계 줄: 재료비 합계 · 보유 현금 (수량 변경 시마다 갱신)
            _totalText = CreateText(_panel, "", 20, FontStyle.Bold, new Color(1f, 0.85f, 0.35f),
                new Vector2(0.5f, 1f), new Vector2(0f, -78f - _rows.Count * ROW_HEIGHT - 16f),
                new Vector2(PANEL_WIDTH - 40f, 34f), TextAnchor.MiddleCenter);
            UpdateTotalText();

            // 하단 버튼: 신청 확정 / 닫기
            CreateButton(_panel, "신청 확정", new Vector2(-90f, 40f - panelHeight), new Vector2(160f, 44f),
                new Color(0.2f, 0.55f, 0.3f), Confirm);
            CreateButton(_panel, "닫기", new Vector2(90f, 40f - panelHeight), new Vector2(160f, 44f),
                new Color(0.45f, 0.45f, 0.5f), Close);
        }

        /// <summary>재료 한 종의 행: 이름(재고 · 개당 원가) · [-] 수량 [+]</summary>
        private void BuildRow(RowInfo row, float y)
        {
            CreateText(_panel, $"{row.Name}  (창고 {row.Stock}/{row.MaxCount}) · 개당 ${row.UnitCost:0.##}", 18, FontStyle.Normal, new Color(0.9f, 0.9f, 0.9f),
                new Vector2(0f, 1f), new Vector2(24f + 150f, y), new Vector2(300f, ROW_HEIGHT), TextAnchor.MiddleLeft);

            CreateButton(_panel, "-", new Vector2(-PANEL_WIDTH * 0.5f + 380f, y), new Vector2(36f, 30f),
                new Color(0.5f, 0.3f, 0.3f), () => ChangeQuantity(row, -1));

            Text quantityText = CreateText(_panel, _quantities[row.Name].ToString(), 20, FontStyle.Bold, Color.white,
                new Vector2(0f, 1f), new Vector2(430f, y), new Vector2(60f, ROW_HEIGHT), TextAnchor.MiddleCenter);
            _quantityTexts[row.Name] = quantityText;

            CreateButton(_panel, "+", new Vector2(-PANEL_WIDTH * 0.5f + 480f, y), new Vector2(36f, 30f),
                new Color(0.3f, 0.5f, 0.3f), () => ChangeQuantity(row, +1));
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
            return text;
        }

        private void CreateButton(RectTransform parent, string label, Vector2 position, Vector2 size, Color color, Action onClick)
        {
            RectTransform rect = CreateRect("Button_" + label, parent, new Vector2(0.5f, 1f), position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;

            Button button = rect.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => onClick());

            CreateText(rect, label, 20, FontStyle.Bold, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, size, TextAnchor.MiddleCenter);
        }
    }
}
