using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 상태 카드(TimeHudUI) 위에 겹쳐 보유 현금(코인 + 금액)을 표시하는 HUD.
    /// TimeHudUI의 카드 좌표 상수를 공유해 돈 행 위치를 맞추고, 매 프레임 폴링한다.
    /// </summary>
    public class MoneyHudUI : MonoBehaviour
    {
        [Header("표시 색상")]
        [SerializeField] private Color _amountColor = new Color(0.20f, 0.15f, 0.13f); // 금액 — 카드 본문 진갈색
        [SerializeField] private Color _deltaColor = new Color(0.28f, 0.62f, 0.30f);  // 수입 표시 — 초록 (크림 배경 대비)

        private const float DELTA_SHOW_SECONDS = 1.5f; // +$ 표시가 유지되는 시간

        private Text _moneyText;
        private Text _deltaText;
        private float _lastBalance;
        private float _deltaAccum;   // 표시 중에 연속으로 들어온 수입의 누계
        private float _deltaTimer;

        private void Awake()
        {
            BuildCanvas();
        }

        private void Update()
        {
            // 테스트용 치트: F10으로 $100 추가 (밸런스 검증용 — 출시 전 제거 예정)
            // 테스트 키 배치: F7 시계만 배속 / F8 즉시 오픈 / F9 월드 전체 배속 / F10 돈 추가 (기존 F10 오염 토글은 스포너 비활성화로 해제)
            if (Input.GetKeyDown(KeyCode.F10))
            {
                MoneyManager.Add(100f);
            }

            // $ 기호는 코인 스프라이트에 각인돼 있어 숫자만 표시한다
            float balance = MoneyManager.Balance;
            _moneyText.text = $"{balance:#,0.##}";

            // 잔액이 늘었으면 카드 오른쪽에 "+$N"을 잠시 띄운다 (표시 중 추가 수입은 누적)
            if (balance > _lastBalance)
            {
                _deltaAccum += balance - _lastBalance;
                _deltaTimer = DELTA_SHOW_SECONDS;
                _deltaText.text = $"+${_deltaAccum:#,0.##}";
            }
            _lastBalance = balance;

            if (_deltaTimer > 0f)
            {
                _deltaTimer -= Time.deltaTime;

                // 마지막 0.5초 동안 페이드아웃
                Color deltaColor = _deltaColor;
                deltaColor.a = Mathf.Clamp01(_deltaTimer / 0.5f);
                _deltaText.color = deltaColor;

                if (_deltaTimer <= 0f)
                {
                    _deltaAccum = 0;
                    _deltaText.text = "";
                }
            }
        }

        /// <summary>상태 카드의 돈 행(코인 + 금액 + 수입 연출)을 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("MoneyHudCanvas");
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 6; // 카드(TimeHudUI, 5) 위에 겹쳐 그린다

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 카드와 같은 위치/스케일의 컨테이너 — 내부는 카드 로컬 좌표(디자인 원본 수치)로 배치한다
            RectTransform container = CreateRect("MoneyRow", canvas.GetComponent<RectTransform>(),
                new Vector2(0f, 1f), new Vector2(TimeHudUI.CARD_X, TimeHudUI.CARD_Y),
                new Vector2(TimeHudUI.CARD_WIDTH, TimeHudUI.CARD_HEIGHT));
            container.localScale = Vector3.one * TimeHudUI.HUD_SCALE;
            float rowY = -TimeHudUI.MONEY_ROW_Y; // 돈 행 중심 y (카드 상단 기준)

            // 코인 ($ 각인 포함)
            RectTransform coinRect = CreateRect("Coin", container, new Vector2(0.5f, 0.5f),
                new Vector2(127f, rowY), new Vector2(54f, 54f));
            Image coinImage = coinRect.gameObject.AddComponent<Image>();
            coinImage.sprite = Resources.Load<Sprite>("UI/StatusHud/Coin");
            if (coinImage.sprite == null)
            {
                Debug.LogWarning("[MoneyHudUI] 코인 스프라이트를 찾지 못했습니다: UI/StatusHud/Coin", coinRect.gameObject);
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 금액 (진갈색 큰 숫자)
            RectTransform moneyRect = CreateRect("Amount", container, new Vector2(0f, 0.5f),
                new Vector2(170f, rowY), new Vector2(150f, 60f));
            _moneyText = moneyRect.gameObject.AddComponent<Text>();
            _moneyText.font = font;
            _moneyText.fontSize = 40;
            _moneyText.fontStyle = FontStyle.Bold;
            _moneyText.color = _amountColor;
            _moneyText.alignment = TextAnchor.MiddleLeft;
            _moneyText.text = "0";

            // 수입 발생 순간 표시되는 "+$N" (카드 오른쪽 가장자리에서 안쪽으로 여유를 둔다)
            RectTransform deltaRect = CreateRect("Delta", container, new Vector2(1f, 0.5f),
                new Vector2(TimeHudUI.CARD_WIDTH - 34f, rowY), new Vector2(160f, 30f));
            _deltaText = deltaRect.gameObject.AddComponent<Text>();
            _deltaText.font = font;
            _deltaText.fontSize = 22;
            _deltaText.fontStyle = FontStyle.Bold;
            _deltaText.color = _deltaColor;
            _deltaText.alignment = TextAnchor.MiddleRight;
            _deltaText.text = "";
        }

        /// <summary>왼쪽 위 앵커 기준의 자식 RectTransform을 만든다.</summary>
        private static RectTransform CreateRect(string childName, RectTransform parent, Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            GameObject go = new GameObject(childName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
