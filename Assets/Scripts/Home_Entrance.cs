using System.Collections;
using System.Collections.Generic;
using Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Scripts
{
    /// <summary>
    /// 내 집(노란 집) 현관 상호작용 스크립트.
    /// 마감 후 플레이어가 현관 근처에서 상호작용 키(F)를 누르면 화면이 검게 페이드아웃되고,
    /// 암전 위에 오늘의 영업 정산서(온 손님·성공/실패 주문·매출)를 주문서 느낌으로 띄운다.
    /// 정산서는 영수증이 인쇄되듯 위에서부터 한 줄씩 차례로 나타나고, 매출 숫자는 0부터
    /// 다라락 올라간다. 그 동안 취침 처리로 다음날 아침(08:00)으로 넘어가며 내 슬롯에
    /// 자동 저장되고(우상단 "저장 중..." 표시), F 또는 마우스 좌클릭으로 정산서를 닫으면
    /// 페이드인과 함께 플레이어가 현관 앞 출구 지점에서 아침을 맞는다.
    /// </summary>
    public class Home_Entrance : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private Transform _player;
        [SerializeField] private CanvasGroup _fadeCanvasGroup;
        [SerializeField] private Transform _exitPoint;

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactDistance = 3f;

        [Header("연출 설정")]
        [SerializeField] private float _fadeDuration = 0.4f;

        private const float PANEL_WIDTH = 560f;            // 정산서(영수증) 패널 폭
        private const float PANEL_HEIGHT = 620f;           // 정산서(영수증) 패널 높이
        private const float REVEAL_INTERVAL = 0.5f;        // 한 줄씩 나타나는 간격(초)
        private const float REVENUE_COUNT_SECONDS = 1f;    // 매출 카운트업에 걸리는 시간(초)

        private CharacterController _controller;
        private Player_Movement _movement;
        private Scripts.Camera.CameraRig _cameraRig; // 쓰러짐 연출 동안 시점 제어(LateUpdate 덮어쓰기)를 잠시 끈다
        private bool _isTransitioning;
        private Canvas _summaryCanvas;
        private Text _savingText;
        private Font _font;

        // 한 줄씩 나타낼 정산서 요소들 (위에서부터 순서대로)과 매출 카운트업 대상
        private readonly List<GameObject> _revealItems = new List<GameObject>();
        private GameObject _revenueRow;
        private Text _revenueValueText;
        private float _revenueTarget;

        private void Start()
        {
            if (_player != null)
            {
                _controller = _player.GetComponent<CharacterController>();
                _movement = _player.GetComponent<Player_Movement>();
            }

            _cameraRig = FindFirstObjectByType<Scripts.Camera.CameraRig>();

            // 자정(24:00)까지 귀가하지 않으면 길가에서 쓰러지는 강제 취침 연출로 이어진다
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.MidnightReached += HandleMidnightReached;
            }
        }

        private void OnDestroy()
        {
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.MidnightReached -= HandleMidnightReached;
            }
        }

        /// <summary>자정 도달: 정산(귀가) 연출이 진행 중이 아니면 노숙 쓰러짐 시퀀스를 시작한다.</summary>
        private void HandleMidnightReached()
        {
            if (_isTransitioning || _player == null || _fadeCanvasGroup == null || _exitPoint == null)
            {
                return;
            }

            StartCoroutine(CollapseRoutine());
        }

        private void Update()
        {
            // 연출 중이거나 필수 참조가 없으면 입력을 받지 않는다.
            if (_isTransitioning || _player == null || _fadeCanvasGroup == null || _exitPoint == null)
            {
                return;
            }

            if (!Input.GetKeyDown(_interactKey))
            {
                return;
            }

            // 현관 지점(자기 자신)과 플레이어 사이 거리로 상호작용 가능 여부를 판정한다.
            if (Vector3.Distance(_player.position, transform.position) > _interactDistance)
            {
                return;
            }

            // 마감(18:00) 전이거나 미처리 주문이 남아 있으면 집에 들어갈 수 없다 — 취침 가능할 때만 입장.
            if (Gameplay.TimeManager.Instance != null && !Gameplay.TimeManager.Instance.CanSleep)
            {
                Debug.Log("[Home_Entrance] 마감 전에는 집에 들어갈 수 없습니다");
                return;
            }

            StartCoroutine(EnterHomeRoutine());
        }

        /// <summary>
        /// 집 출입 연출 전체 시퀀스:
        /// 페이드아웃 → 암전 중 플레이어 재배치 → 정산서 인쇄 연출 + 취침(자동 저장) →
        /// F/좌클릭 대기 → 정산서 제거 → 페이드인(아침).
        /// </summary>
        private IEnumerator EnterHomeRoutine()
        {
            _isTransitioning = true;

            // 암전 중 플레이어가 움직이지 못하도록 이동 스크립트를 잠시 끈다.
            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return Fade(0f, 1f);
            yield return SleepAndSummaryRoutine(false);
        }

        /// <summary>
        /// 자정 귀가 실패 시퀀스: 그 자리에서 쓰러지는 연출(카메라 기울기 + 페이드아웃) 뒤,
        /// 남은 주문을 실패 처리하고 정규 귀가와 같은 정산서 시퀀스로 이어진다.
        /// </summary>
        private IEnumerator CollapseRoutine()
        {
            _isTransitioning = true;

            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return CollapseFadeRoutine();
            yield return SleepAndSummaryRoutine(true);
        }

        /// <summary>
        /// 암전 이후의 공통 시퀀스: 플레이어 재배치 → (강제 취침이면 잔여 주문 취소) →
        /// 정산서 인쇄 연출 + 취침(자동 저장) → F/좌클릭 대기 → 페이드인(아침).
        /// </summary>
        private IEnumerator SleepAndSummaryRoutine(bool forcedByMidnight)
        {
            // 화면이 완전히 검은 동안 플레이어를 출구 지점으로 옮기고, 집에서 나온 방향(출구의 정면)을 보게 한다.
            // CharacterController는 내부에 위치를 캐싱하므로, 껐다 켜야 텔레포트가 정상 반영된다.
            if (_controller != null)
            {
                _controller.enabled = false;
            }

            _player.SetPositionAndRotation(
                _exitPoint.position,
                Quaternion.Euler(0f, _exitPoint.eulerAngles.y, 0f));

            if (_controller != null)
            {
                _controller.enabled = true;
            }

            // 자정 강제 취침: 처리하지 못한 주문을 실패로 확정한다 — 정산서 조립 전에
            // 취소해야 오늘의 "실패한 주문" 집계에 포함된다 (취침 후 취소되면 다음날 통계가 오염된다)
            if (forcedByMidnight && OrderManager.Instance != null)
            {
                var unfinishedOrders = new List<Order>(OrderManager.Instance.ActiveOrders);
                foreach (Order unfinished in unfinishedOrders)
                {
                    unfinished.Cancel();
                }
            }

            // 정산서는 취침 처리(SleepToNextDay)가 오늘 통계를 리셋하기 "전"에 조립해야 한다.
            BuildSummaryCanvas();

            // 취침 처리 — 다음날 아침(08:00)으로 넘어가며, 내 슬롯 자동 저장까지 함께 수행된다.
            // (정규 귀가는 CanSleep일 때만 진입하고, 자정 쓰러짐은 force로 잔여 주문 검사를 건너뛴다)
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.SleepToNextDay(forcedByMidnight);
            }

            // 영수증 인쇄 연출: 위에서부터 한 줄씩 나타나고 매출은 카운트업된다.
            // 그 동안 우상단에는 "저장 중..." 이 유지된다 (PlayerPrefs 저장 자체는 동기라 이미 끝난 상태).
            yield return RevealSummaryRoutine();

            if (_savingText != null)
            {
                int slot = SaveManager.CurrentSlot;
                _savingText.text = slot >= 0 ? $"슬롯 {slot + 1} 저장 완료" : "저장 실패 — 빈 슬롯 없음";
            }

            // F 또는 마우스 좌클릭으로 정산서를 닫을 때까지 대기한다.
            while (!Input.GetKeyDown(_interactKey) && !Input.GetMouseButtonDown(0))
            {
                yield return null;
            }

            if (_summaryCanvas != null)
            {
                Destroy(_summaryCanvas.gameObject);
            }

            yield return Fade(1f, 0f);

            if (_movement != null)
            {
                _movement.enabled = true;
            }

            _isTransitioning = false;
        }

        /// <summary>
        /// 페이드 오버레이의 알파 값을 from에서 to까지 _fadeDuration에 걸쳐 보간한다.
        /// </summary>
        private IEnumerator Fade(float from, float to)
        {
            float elapsed = 0f;

            while (elapsed < _fadeDuration)
            {
                elapsed += Time.deltaTime;
                _fadeCanvasGroup.alpha = Mathf.Lerp(from, to, elapsed / _fadeDuration);
                yield return null;
            }

            _fadeCanvasGroup.alpha = to;
        }

        /// <summary>
        /// 노숙 쓰러짐 연출: 카메라가 옆으로 기울어지며(롤 회전) 화면이 어두워진다.
        /// CameraRig가 매 프레임(LateUpdate) 카메라 포즈를 덮어쓰므로 연출 동안만 꺼두고,
        /// 암전이 끝나면 자세·시점 제어를 원상복구한다 (아침은 정상 시점으로 페이드인).
        /// </summary>
        private IEnumerator CollapseFadeRoutine()
        {
            if (_cameraRig != null)
            {
                _cameraRig.enabled = false;
            }

            Transform cameraTransform = null;
            Quaternion uprightRotation = Quaternion.identity;
            if (UnityEngine.Camera.main != null)
            {
                cameraTransform = UnityEngine.Camera.main.transform;
                uprightRotation = cameraTransform.localRotation;
            }

            float duration = Mathf.Max(_fadeDuration, 0.8f); // 쓰러지는 모습이 보이도록 최소 시간을 확보한다
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);

                if (cameraTransform != null)
                {
                    // 진행도를 제곱해 뒤로 갈수록 빨라지는 낙하감(힘이 풀리는 느낌)을 준다
                    cameraTransform.localRotation = uprightRotation * Quaternion.Euler(0f, 0f, 75f * progress * progress);
                }
                _fadeCanvasGroup.alpha = progress;
                yield return null;
            }

            _fadeCanvasGroup.alpha = 1f;

            if (cameraTransform != null)
            {
                cameraTransform.localRotation = uprightRotation;
            }
            if (_cameraRig != null)
            {
                _cameraRig.enabled = true;
            }
        }

        // ─────────────────────── 정산서 UI 조립 (코드 조립 — 프로젝트 UI 공통 규약) ───────────────────────

        /// <summary>
        /// 암전 위에 표시할 오늘의 영업 정산서(주문서 느낌의 영수증 패널)와
        /// 우상단 "저장 중..." 표시를 조립한다. 통계는 DailyStats에서 읽는다.
        /// 정산서 각 줄은 숨긴 채로 만들어 두고, RevealSummaryRoutine이 한 줄씩 켠다.
        /// </summary>
        private void BuildSummaryCanvas()
        {
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            var canvasGo = new GameObject("DaySummaryCanvas");
            canvasGo.transform.SetParent(transform, false);
            _summaryCanvas = canvasGo.AddComponent<Canvas>();
            _summaryCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _summaryCanvas.sortingOrder = 1000; // 암전 오버레이(FadeCanvas, 999)보다 위

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 영수증 종이 패널 (미색) — 종이는 먼저 보이고, 내용이 위에서부터 인쇄된다
            var canvasRect = _summaryCanvas.transform as RectTransform;
            RectTransform panel = CreateRect("Receipt", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PANEL_WIDTH, PANEL_HEIGHT));
            panel.gameObject.AddComponent<Image>().color = new Color(0.96f, 0.93f, 0.85f, 0.98f);

            Color ink = new Color(0.18f, 0.15f, 0.12f);    // 영수증 잉크색
            Color faint = new Color(0.5f, 0.45f, 0.4f);    // 옅은 보조색
            const string dots = "····························································";

            _revealItems.Clear();
            int day = Gameplay.TimeManager.Instance != null ? Gameplay.TimeManager.Instance.Day : 1;

            AddRevealItem(CreateText(panel, "LET's HIM COOK!", 26, FontStyle.Bold, faint,
                new Vector2(0f, -46f), new Vector2(PANEL_WIDTH - 100f, 34f), TextAnchor.MiddleCenter));
            AddRevealItem(CreateText(panel, $"{day}일차 영업 정산서", 38, FontStyle.Bold, ink,
                new Vector2(0f, -100f), new Vector2(PANEL_WIDTH - 100f, 48f), TextAnchor.MiddleCenter));
            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, -148f), new Vector2(PANEL_WIDTH - 80f, 28f), TextAnchor.MiddleCenter));

            AddRevealItem(CreateStatRow(panel, "오늘 온 손님", $"{DailyStats.CustomerCount}명", -206f, ink, false));
            AddRevealItem(CreateStatRow(panel, "성공한 주문", $"{DailyStats.CompletedOrderCount}건", -262f, ink, false));
            AddRevealItem(CreateStatRow(panel, "실패한 주문", $"{DailyStats.FailedOrderCount}건", -318f, ink, false));

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, -370f), new Vector2(PANEL_WIDTH - 80f, 28f), TextAnchor.MiddleCenter));

            // 매출 줄: 0에서 시작해 RevealSummaryRoutine이 실제 값까지 다라락 올린다
            _revenueTarget = DailyStats.Revenue;
            RectTransform revenueRow = CreateStatRow(panel, "오늘 매출", "$0", -428f, ink, true);
            _revenueRow = revenueRow.gameObject;
            _revenueValueText = revenueRow.Find("Value").GetComponent<Text>();
            AddRevealItem(revenueRow);

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, -482f), new Vector2(PANEL_WIDTH - 80f, 28f), TextAnchor.MiddleCenter));

            AddRevealItem(CreateText(panel, "이어서 하려면 [F] 를 누르세요", 22, FontStyle.Normal, faint,
                new Vector2(0f, -556f), new Vector2(PANEL_WIDTH - 80f, 32f), TextAnchor.MiddleCenter));

            // 우상단 저장 표시 (패널 밖, 화면 코너) — 인쇄 연출과 무관하게 즉시 보인다
            RectTransform savingRect = CreateRect("SavingText", canvasRect, new Vector2(1f, 1f), new Vector2(-40f, -40f), new Vector2(360f, 30f));
            savingRect.pivot = new Vector2(1f, 1f);
            _savingText = savingRect.gameObject.AddComponent<Text>();
            _savingText.font = _font;
            _savingText.text = "저장 중...";
            _savingText.fontSize = 22;
            _savingText.fontStyle = FontStyle.Bold;
            _savingText.color = new Color(1f, 0.95f, 0.8f);
            _savingText.alignment = TextAnchor.UpperRight;
        }

        /// <summary>정산서 요소를 숨긴 채 인쇄(한 줄씩 표시) 대기열에 넣는다.</summary>
        private void AddRevealItem(Component element)
        {
            element.gameObject.SetActive(false);
            _revealItems.Add(element.gameObject);
        }

        /// <summary>
        /// 영수증 인쇄 연출: 요소들을 위에서부터 한 줄씩 차례로 켜고,
        /// 매출 줄이 나타나면 숫자를 0부터 오늘 매출까지 올린다.
        /// </summary>
        private IEnumerator RevealSummaryRoutine()
        {
            foreach (GameObject item in _revealItems)
            {
                if (item == null)
                {
                    yield break; // 정산서가 이미 닫혔다
                }

                item.SetActive(true);

                if (item == _revenueRow)
                {
                    yield return CountUpRevenueRoutine();
                }

                yield return new WaitForSeconds(REVEAL_INTERVAL);
            }
        }

        /// <summary>매출 숫자를 0에서 오늘 매출까지 일정 시간에 걸쳐 올린다.</summary>
        private IEnumerator CountUpRevenueRoutine()
        {
            // 매출 줄이 켜진 직후 프레임은 UI 재조립/폰트 아틀라스 생성으로 길어질 수 있어
            // 한 프레임 쉬고 시작한다 — 시작하자마자 값이 중간까지 점프해 보이는 문제 방지
            yield return null;

            float elapsed = 0f;
            while (elapsed < REVENUE_COUNT_SECONDS)
            {
                // 프레임 스파이크가 있어도 표시 값이 크게 건너뛰지 않도록 프레임당 진행량을 제한한다
                elapsed += Mathf.Min(Time.deltaTime, 1f / 30f);
                if (_revenueValueText == null)
                {
                    yield break; // 정산서가 이미 닫혔다
                }

                float value = Mathf.Lerp(0f, _revenueTarget, elapsed / REVENUE_COUNT_SECONDS);
                _revenueValueText.text = $"${value:0.##}";
                yield return null;
            }

            if (_revenueValueText != null)
            {
                _revenueValueText.text = $"${_revenueTarget:0.##}"; // 보간 오차 없이 정확한 값으로 마무리
            }
        }

        /// <summary>
        /// 정산 항목 한 줄: 왼쪽 라벨 · 오른쪽 값 (emphasize면 매출처럼 굵고 크게).
        /// 라벨/값 텍스트를 함께 담는 행 컨테이너를 만들어 반환한다 — 인쇄 연출이 행 단위로 켠다.
        /// </summary>
        private RectTransform CreateStatRow(RectTransform panel, string label, string value, float y, Color ink, bool emphasize)
        {
            Vector2 rowSize = new Vector2(PANEL_WIDTH - 100f, 44f);
            RectTransform row = CreateRect("Row_" + label, panel, new Vector2(0.5f, 1f), new Vector2(0f, y), rowSize);

            int size = emphasize ? 34 : 28;
            FontStyle style = emphasize ? FontStyle.Bold : FontStyle.Normal;
            Vector2 center = new Vector2(0f, -rowSize.y * 0.5f); // 행 컨테이너 중앙
            CreateText(row, label, size, style, ink, center, rowSize, TextAnchor.MiddleLeft);
            Text valueText = CreateText(row, value, size, style, ink, center, rowSize, TextAnchor.MiddleRight);
            valueText.name = "Value"; // 매출 카운트업이 행에서 값 텍스트를 찾는 기준
            return row;
        }

        /// <summary>상단 중앙 앵커 기준으로 텍스트 한 줄을 만든다.</summary>
        private Text CreateText(RectTransform parent, string content, int size, FontStyle style, Color color,
            Vector2 position, Vector2 rectSize, TextAnchor alignment)
        {
            RectTransform rect = CreateRect("Text", parent, new Vector2(0.5f, 1f), position, rectSize);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            return text;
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
    }
}
