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
        private const float REVEAL_INTERVAL = 0.8f;        // 한 줄씩 나타나는 간격(초)
        private const float REVENUE_COUNT_SECONDS = 1f;    // 매출 카운트업에 걸리는 시간(초)
        private const float ROBBERY_ROW_STEP = 56f;        // 도난 줄이 추가될 때 늘어나는 영수증 높이

        // 셔터 연출 치수. 낙하 시간은 효과음의 충격 지점(파형 실측 0.99초)에 맞춰 고정한다 —
        // 코루틴 시작과 동시에 클립을 재생하면 착지 순간에 "쾅"이 정확히 겹친다.
        private const string SHUTTER_SFX_PATH = "Audio/ShutterClose";
        private const float SHUTTER_FALL_SECONDS = 0.99f;
        private const float SHUTTER_BOUNCE_SECONDS = 0.16f; // 착지 반동에 걸리는 시간
        private const float SHUTTER_BOUNCE_PIXELS = 28f;    // 반동으로 위로 튀는 높이
        private const float SHUTTER_RISE_SECONDS = 0.45f;   // 아침에 셔터가 걷혀 올라가는 시간

        // 정산서 항목이 한 줄씩 인쇄될 때 울리는 "띵" 소리.
        // 원본 클립의 기본 주파수가 2823Hz(약 F7)로 너무 높아 5반음 내린다 — 2^(-5/12) ≈ 0.749.
        // pitch는 리샘플링이라 음정과 길이가 함께 변한다: 원본 꼬리 0.36초가 0.48초로 늘어난다.
        // 이 값이 REVEAL_INTERVAL을 넘으면 앞 소리가 다음 줄 소리에 물리므로 함께 봐야 한다.
        private const string DING_SFX_PATH = "Audio/SummaryDing";
        private const float DING_PITCH = 0.749f;

        private const float MIDNIGHT_ROBBERY_RATIO = 0.15f; // 노숙 중 도둑맞는 보유 현금 비율

        private CharacterController _controller;
        private Player_Movement _movement;
        private Scripts.Camera.CameraRig _cameraRig; // 쓰러짐 연출 동안 시점 제어(LateUpdate 덮어쓰기)를 잠시 끈다
        private bool _isTransitioning;
        private Canvas _summaryCanvas;
        private Text _savingText;
        private Font _font;

        private RectTransform _shutterRect;  // FadeCanvas 아래 전체화면 검정 패널 — 셔터판으로 재사용
        private AudioSource _shutterAudio;
        private AudioSource _dingAudio;      // 피치가 달라 셔터와 소스를 분리한다 (한 소스에 피치를 갈아끼우면 상태가 취약해진다)
        private float _stolenAmount;         // 정산서에 표시할 도난 금액 (노숙한 날만 0보다 크다)

        // 한 줄씩 나타낼 정산서 요소들 (위에서부터 순서대로)과 매출 카운트업 대상
        private readonly List<GameObject> _revealItems = new List<GameObject>();
        // 그중 나타날 때 "띵" 소리를 낼 항목 (손님 수·성공·실패 집계 줄)
        private readonly List<GameObject> _dingItems = new List<GameObject>();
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

            // 셔터 연출은 씬의 검정 페이드 패널(FadeCanvas/FadeImage)을 그대로 셔터판으로 쓴다.
            // 인스펙터 필드를 새로 만들면 이 스크립트가 놓인 씬을 전부 다시 배선해야 해서 자동 해석한다.
            if (_fadeCanvasGroup != null)
            {
                Image fadeImage = _fadeCanvasGroup.GetComponentInChildren<Image>(true);
                if (fadeImage != null)
                {
                    _shutterRect = fadeImage.rectTransform;
                }
                else
                {
                    Debug.LogWarning("[Home_Entrance] FadeCanvas 아래 Image를 찾지 못해 셔터 대신 즉시 암전으로 대체합니다.", this);
                }
            }

            _shutterAudio = CreateSfxSource(SHUTTER_SFX_PATH, 1f);
            _dingAudio = CreateSfxSource(DING_SFX_PATH, DING_PITCH);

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

            yield return ShutterDownRoutine();
            yield return SleepAndSummaryRoutine(false);
        }

        /// <summary>연출용 효과음 AudioSource를 런타임에 붙인다. 클립을 못 찾으면 null을 반환한다.</summary>
        private AudioSource CreateSfxSource(string resourcePath, float pitch)
        {
            var clip = Resources.Load<AudioClip>(resourcePath);
            if (clip == null)
            {
                Debug.LogWarning($"[Home_Entrance] 효과음({resourcePath})을 찾지 못했습니다.", this);
                return null;
            }

            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.pitch = pitch;
            // 3D로 두면 현관 오브젝트와 플레이어 사이 거리로 감쇠가 걸린다 —
            // 이 연출은 플레이어를 출구 지점으로 텔레포트시키므로 볼륨이 들쭉날쭉해진다
            source.spatialBlend = 0f;
            return source;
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
            // 집에 들어가 잔 경우에만, 화면이 검은 동안 플레이어를 현관 출구 지점으로 옮기고
            // 집에서 나온 방향(출구의 정면)을 보게 한다.
            // 노숙(자정 쓰러짐)은 길에서 그대로 아침을 맞아야 하므로 쓰러진 자리와 방향을 유지한다 —
            // 여기서 옮기면 길에서 기절했는데 집 앞에서 깨어나는 모순이 생긴다.
            if (!forcedByMidnight)
            {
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

            // 노숙한 날은 잠든 사이 보유 현금의 15%를 도둑맞는다. 정산서 조립 "전"에 차감해야
            // 정산서가 도난액을 인쇄할 수 있고, 이어지는 자동 저장에도 반영된다.
            _stolenAmount = 0f;
            if (forcedByMidnight)
            {
                // Mathf.Round는 .5에서 짝수로 반올림(banker's rounding)하므로 사사오입을 직접 계산한다
                // (잔액 $5의 15%인 0.75는 $1, $4의 15%인 0.6은 $1로 올림)
                _stolenAmount = Mathf.Floor(MoneyManager.Balance * MIDNIGHT_ROBBERY_RATIO + 0.5f);
                // 도난액은 잔액의 15%를 반올림한 값이라 잔액을 넘을 수 없다 — TrySpend는 실패하지 않는다
                MoneyManager.TrySpend(_stolenAmount);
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

            yield return ShutterUpRoutine();

            if (_movement != null)
            {
                _movement.enabled = true;
            }

            _isTransitioning = false;
        }

        // ─────────────────────── 셔터 여닫기 연출 ───────────────────────

        /// <summary>
        /// 셔터 내리기: 검정 패널이 화면 위에서 가속 낙하해 바닥을 치고, 위로 살짝 반동한 뒤 안착한다.
        /// 낙하 시간이 효과음의 충격 지점(0.99초)과 같아서 착지 순간에 "쾅"이 겹친다.
        /// </summary>
        private IEnumerator ShutterDownRoutine()
        {
            _fadeCanvasGroup.alpha = 1f;

            if (_shutterRect == null)
            {
                yield break; // 셔터판을 못 찾은 경우: 위 알파만으로 즉시 암전
            }

            float travel = GetShutterTravel();
            SetShutterOffset(travel); // 낙하 시작 전에 화면 위로 완전히 치워 둔다

            if (_shutterAudio != null)
            {
                _shutterAudio.Play();
            }

            // 낙하: 진행도를 제곱해 중력처럼 뒤로 갈수록 빨라지는 낙하감을 준다
            float elapsed = 0f;
            while (elapsed < SHUTTER_FALL_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / SHUTTER_FALL_SECONDS);
                SetShutterOffset(Mathf.Lerp(travel, 0f, progress * progress));
                yield return null;
            }

            // 착지 반동("쿠쿵"): 화면을 다 덮은 뒤 아래로 더 내려가도 검정 위 검정이라 보이지 않는다.
            // 반대로 위로 튕기면 하단에 게임 화면이 얇게 드러나며 부딪힌 충격이 실제로 눈에 보인다.
            elapsed = 0f;
            while (elapsed < SHUTTER_BOUNCE_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / SHUTTER_BOUNCE_SECONDS);
                SetShutterOffset(Mathf.Sin(progress * Mathf.PI) * SHUTTER_BOUNCE_PIXELS);
                yield return null;
            }

            SetShutterOffset(0f);
        }

        /// <summary>셔터 올리기(아침): 반동 없이 위로 걷혀 올라간 뒤 위치·알파를 원복한다.</summary>
        private IEnumerator ShutterUpRoutine()
        {
            if (_shutterRect == null)
            {
                _fadeCanvasGroup.alpha = 0f;
                yield break;
            }

            float travel = GetShutterTravel();
            float elapsed = 0f;

            while (elapsed < SHUTTER_RISE_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / SHUTTER_RISE_SECONDS);
                // easeOut — 처음엔 시원하게 걷히고 끝에서 감속한다 (아침이라 반동은 주지 않는다)
                SetShutterOffset(Mathf.Lerp(0f, travel, 1f - (1f - progress) * (1f - progress)));
                yield return null;
            }

            // 다른 암전 경로(노숙 쓰러짐 페이드 등)가 영향받지 않도록 위치·알파를 원상복구한다
            SetShutterOffset(0f);
            _fadeCanvasGroup.alpha = 0f;
        }

        /// <summary>셔터가 화면을 완전히 벗어나기까지의 이동량 — 캔버스 단위 화면 높이.</summary>
        private float GetShutterTravel()
        {
            // CanvasScaler 설정에 의존하지 않도록 캔버스 rect에서 직접 읽는다
            var canvasRect = _fadeCanvasGroup.transform as RectTransform;
            return canvasRect != null ? canvasRect.rect.height : 1080f;
        }

        /// <summary>셔터판을 세로로만 이동시킨다 (+가 위, 0이 화면을 정확히 덮는 위치).</summary>
        private void SetShutterOffset(float y)
        {
            _shutterRect.anchoredPosition = new Vector2(_shutterRect.anchoredPosition.x, y);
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

            // 노숙한 날만 도난 줄이 한 줄 늘어나므로, 그만큼 영수증 종이를 키우고 아래 요소를 밀어낸다
            float robberyOffset = _stolenAmount > 0f ? ROBBERY_ROW_STEP : 0f;

            // 영수증 종이 패널 (미색) — 종이는 먼저 보이고, 내용이 위에서부터 인쇄된다
            var canvasRect = _summaryCanvas.transform as RectTransform;
            RectTransform panel = CreateRect("Receipt", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PANEL_WIDTH, PANEL_HEIGHT + robberyOffset));
            panel.gameObject.AddComponent<Image>().color = new Color(0.96f, 0.93f, 0.85f, 0.98f);

            Color ink = new Color(0.18f, 0.15f, 0.12f);    // 영수증 잉크색
            Color faint = new Color(0.5f, 0.45f, 0.4f);    // 옅은 보조색
            Color theft = new Color(0.62f, 0.16f, 0.12f);  // 도난 줄 — 환불/차감처럼 붉은 잉크
            const string dots = "····························································";

            _revealItems.Clear();
            _dingItems.Clear();
            int day = Gameplay.TimeManager.Instance != null ? Gameplay.TimeManager.Instance.Day : 1;

            AddRevealItem(CreateText(panel, "LET's HIM COOK!", 26, FontStyle.Bold, faint,
                new Vector2(0f, -46f), new Vector2(PANEL_WIDTH - 100f, 34f), TextAnchor.MiddleCenter));
            AddRevealItem(CreateText(panel, $"{day}일차 영업 정산서", 38, FontStyle.Bold, ink,
                new Vector2(0f, -100f), new Vector2(PANEL_WIDTH - 100f, 48f), TextAnchor.MiddleCenter));
            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, -148f), new Vector2(PANEL_WIDTH - 80f, 28f), TextAnchor.MiddleCenter));

            // 집계 세 줄만 "띵" 소리를 낸다. 매출 줄은 숫자 카운트업이라는 자체 연출이 있고,
            // 도난 줄은 손해 보는 항목이라 경쾌한 알림음이 톤에 맞지 않는다.
            AddRevealItem(CreateStatRow(panel, "오늘 온 손님", $"{DailyStats.CustomerCount}명", -206f, ink, false), true);
            AddRevealItem(CreateStatRow(panel, "성공한 주문", $"{DailyStats.CompletedOrderCount}건", -262f, ink, false), true);
            AddRevealItem(CreateStatRow(panel, "실패한 주문", $"{DailyStats.FailedOrderCount}건", -318f, ink, false), true);

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, -370f), new Vector2(PANEL_WIDTH - 80f, 28f), TextAnchor.MiddleCenter));

            // 매출 줄: 0에서 시작해 RevealSummaryRoutine이 실제 값까지 다라락 올린다
            _revenueTarget = DailyStats.Revenue;
            RectTransform revenueRow = CreateStatRow(panel, "오늘 매출", "$0", -428f, ink, true);
            _revenueRow = revenueRow.gameObject;
            _revenueValueText = revenueRow.Find("Value").GetComponent<Text>();
            AddRevealItem(revenueRow);

            // 노숙한 날: 매출 바로 아래에 도둑맞은 금액을 붉은 잉크로 인쇄한다
            // (돈이 이유 없이 줄어든 것처럼 보이지 않도록 플레이어에게 사유를 알린다)
            if (_stolenAmount > 0f)
            {
                AddRevealItem(CreateStatRow(panel, "도난", $"-${_stolenAmount:0.##}", -482f, theft, false));
            }

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, -482f - robberyOffset), new Vector2(PANEL_WIDTH - 80f, 28f), TextAnchor.MiddleCenter));

            AddRevealItem(CreateText(panel, "이어서 하려면 [F] 를 누르세요", 22, FontStyle.Normal, faint,
                new Vector2(0f, -556f - robberyOffset), new Vector2(PANEL_WIDTH - 80f, 32f), TextAnchor.MiddleCenter));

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

        /// <summary>
        /// 정산서 요소를 숨긴 채 인쇄(한 줄씩 표시) 대기열에 넣는다.
        /// ding이 true면 그 줄이 나타나는 순간 "띵" 소리가 함께 울린다.
        /// </summary>
        private void AddRevealItem(Component element, bool ding = false)
        {
            element.gameObject.SetActive(false);
            _revealItems.Add(element.gameObject);

            if (ding)
            {
                _dingItems.Add(element.gameObject);
            }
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

                // 집계 줄이 찍히는 순간에 맞춰 "띵"을 울린다
                if (_dingAudio != null && _dingItems.Contains(item))
                {
                    _dingAudio.Play();
                }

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
