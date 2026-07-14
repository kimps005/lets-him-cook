using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 영업 시작(10:00)/종료(18:00) 순간 화면 중앙에 "OPEN!" / "CLOSED!"를 잠시 띄우는 안내 UI.
    /// TimeManager의 BusinessOpened / BusinessClosed 이벤트를 구독하며,
    /// 프로젝트의 다른 UI(TimeHudUI)와 동일하게 캔버스를 코드로 조립한다.
    /// </summary>
    public class OpenCloseAnnounceUI : MonoBehaviour
    {
        [Header("표시 설정")]
        [Tooltip("문구가 온전히 보이는 시간(초)")]
        [SerializeField] private float _holdSeconds = 1.5f;

        [Tooltip("문구가 사라지는 페이드 시간(초)")]
        [SerializeField] private float _fadeSeconds = 0.8f;

        [SerializeField] private Color _openColor = new Color(0.35f, 0.95f, 0.4f);
        [SerializeField] private Color _closedColor = new Color(0.95f, 0.3f, 0.25f);

        private CanvasGroup _canvasGroup;
        private Text _announceText;
        private Coroutine _showRoutine;

        private void Awake()
        {
            BuildCanvas();
        }

        private void Start()
        {
            // TimeManager 싱글턴은 Awake에서 세팅되므로 Start에서 구독한다
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.BusinessOpened += ShowOpen;
                TimeManager.Instance.BusinessClosed += ShowClosed;
            }
        }

        private void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.BusinessOpened -= ShowOpen;
                TimeManager.Instance.BusinessClosed -= ShowClosed;
            }
        }

        private void ShowOpen()
        {
            Show("OPEN!", _openColor);
        }

        private void ShowClosed()
        {
            Show("CLOSED!", _closedColor);
        }

        /// <summary>문구를 즉시 표시하고, 유지 시간 후 페이드아웃한다. 연속 호출 시 이전 표시를 끊고 새로 시작한다.</summary>
        private void Show(string message, Color color)
        {
            _announceText.text = message;
            _announceText.color = color;

            if (_showRoutine != null)
            {
                StopCoroutine(_showRoutine);
            }
            _showRoutine = StartCoroutine(ShowRoutine());
        }

        private IEnumerator ShowRoutine()
        {
            _canvasGroup.alpha = 1f;
            yield return new WaitForSeconds(_holdSeconds);

            float elapsed = 0f;
            while (elapsed < _fadeSeconds)
            {
                elapsed += Time.deltaTime;
                _canvasGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / _fadeSeconds);
                yield return null;
            }

            _canvasGroup.alpha = 0f;
            _showRoutine = null;
        }

        /// <summary>화면 중앙 대형 안내 문구 캔버스를 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("OpenCloseAnnounceCanvas");
            canvasGo.transform.SetParent(transform, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10; // 시계 HUD(5) 위, 키오스크 UI(20) 아래

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();
            _canvasGroup.alpha = 0f;
            _canvasGroup.blocksRaycasts = false; // 안내 문구가 클릭을 가로채지 않게 한다
            _canvasGroup.interactable = false;

            // 중앙 대형 문구 (화면 중앙보다 약간 위)
            GameObject textGo = new GameObject("AnnounceText");
            RectTransform rect = textGo.AddComponent<RectTransform>();
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 160f);
            rect.sizeDelta = new Vector2(900f, 160f);

            _announceText = textGo.AddComponent<Text>();
            _announceText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _announceText.fontSize = 110;
            _announceText.fontStyle = FontStyle.Bold;
            _announceText.alignment = TextAnchor.MiddleCenter;
            _announceText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // 가독성용 그림자
            Shadow shadow = textGo.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            shadow.effectDistance = new Vector2(3f, -3f);
        }
    }
}
