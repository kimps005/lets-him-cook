using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 시간 HUD 바로 아래(화면 왼쪽 위)에 보유 현금($)을 표시하는 HUD.
    /// TimeHudUI와 동일하게 캔버스를 코드로 조립하고 매 프레임 폴링한다.
    /// </summary>
    public class MoneyHudUI : MonoBehaviour
    {
        [Header("표시 색상")]
        [SerializeField] private Color _backgroundColor = new Color(0f, 0f, 0f, 0.55f);
        [SerializeField] private Color _moneyColor = new Color(1f, 0.85f, 0.35f); // 금액 — 노랑
        [SerializeField] private Color _deltaColor = new Color(0.4f, 0.95f, 0.45f); // 수입 표시 — 초록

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

            float balance = MoneyManager.Balance;
            _moneyText.text = $"$ {balance:#,0.##}";

            // 잔액이 늘었으면 패널 오른쪽에 "+$N"을 잠시 띄운다 (표시 중 추가 수입은 누적)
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

        /// <summary>시간 패널(높이 62, y -16) 바로 아래에 붙는 돈 패널을 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("MoneyHudCanvas");
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 배경 패널 (시간 패널 아래, 왼쪽 위 앵커)
            GameObject panelGo = new GameObject("Panel");
            RectTransform panelRect = panelGo.AddComponent<RectTransform>();
            panelRect.SetParent(canvas.transform, false);
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(16f, -84f);
            panelRect.sizeDelta = new Vector2(260f, 40f);
            panelGo.AddComponent<Image>().color = _backgroundColor;

            GameObject textGo = new GameObject("Text");
            RectTransform textRect = textGo.AddComponent<RectTransform>();
            textRect.SetParent(panelRect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 0f);
            textRect.offsetMax = new Vector2(-12f, 0f);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _moneyText = textGo.AddComponent<Text>();
            _moneyText.font = font;
            _moneyText.fontSize = 22;
            _moneyText.fontStyle = FontStyle.Bold;
            _moneyText.color = _moneyColor;
            _moneyText.alignment = TextAnchor.MiddleLeft;
            _moneyText.text = "$ 0";

            // 수입 발생 순간 표시되는 "+$N" (같은 패널의 오른쪽 정렬)
            GameObject deltaGo = new GameObject("DeltaText");
            RectTransform deltaRect = deltaGo.AddComponent<RectTransform>();
            deltaRect.SetParent(panelRect, false);
            deltaRect.anchorMin = Vector2.zero;
            deltaRect.anchorMax = Vector2.one;
            deltaRect.offsetMin = new Vector2(12f, 0f);
            deltaRect.offsetMax = new Vector2(-12f, 0f);

            _deltaText = deltaGo.AddComponent<Text>();
            _deltaText.font = font;
            _deltaText.fontSize = 20;
            _deltaText.fontStyle = FontStyle.Bold;
            _deltaText.color = _deltaColor;
            _deltaText.alignment = TextAnchor.MiddleRight;
            _deltaText.text = "";
        }
    }
}
