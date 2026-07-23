using Gameplay;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 진입점 — 씬의 빈 오브젝트에 이 컴포넌트 하나만 붙이면
    /// 매니저들(손님 생성/배선대/주문번호/캡처)을 자동 구성하고,
    /// 운영자 전용 UI(Canvas_Operator)를 코드로 조립한다.
    /// 시간은 본편 TimeManager를 그대로 사용하며(중복 시계 없음), 시작 시 10:00 영업으로 점프한다.
    /// Canvas_Operator는 Screen Space - Overlay라서 DatasetCapture의 캡처에는 찍히지 않는다.
    /// (런타임 UI 조립은 CustomerStatusUI/MonitorOrderDisplay와 동일한 프로젝트 규약)
    /// </summary>
    public class ServeModeBootstrap : MonoBehaviour
    {
        // 운영자 단축키 — 본편이 쓰는 키(WASD/E/F/ESC/숫자/F8/F9)와 겹치지 않게 선정
        private const KeyCode KEY_SPAWN_CUSTOMER = KeyCode.F2;
        private const KeyCode KEY_NEXT_DAY = KeyCode.F3;
        private const KeyCode KEY_TOGGLE_CAPTURE = KeyCode.F4;

        private ManualCustomerSpawner _spawner;
        private DatasetCapture _capture;
        private ServingCounterManager _counter;

        private Text _captureButtonLabel;

        private void Awake()
        {
            // 같은 오브젝트에 매니저들을 부착한다 — 없으면 생성, 이미 붙어 있으면 재사용
            _spawner = GetOrAdd<ManualCustomerSpawner>();
            _capture = GetOrAdd<DatasetCapture>();
            GetOrAdd<OrderNumberManager>();
            _counter = GetOrAdd<ServingCounterManager>();
            GetOrAdd<ServeModeSeatGuard>();      // 빈 트레이가 남은 좌석에 새 손님 배정 금지
            GetOrAdd<ServeModeTrayIconSync>();   // 트레이 아이콘을 적재 상태에 맞게 갱신
            GetOrAdd<ServeModeCharacterSwap>();  // 플레이어 ↔ AI 직원 스킨 교체
            GetOrAdd<ServeModeCookNpc>();        // 주방 요리사 NPC (스킨 교체 후 AI rig 구동)
            GetOrAdd<ServeModeBinStocker>();     // 재료통 재고 채움 (매일 아침 무작위 60~100%)
            GetOrAdd<ServeModePlayerTweaks>();   // 댄스/달리기/점프 비활성화 + 스태미너 UI 숨김
            GetOrAdd<ServeModeWrongServeHandler>(); // 오배식 트레이: 받아 먹고 화내며 퇴장 (빈 트레이 남김)

            // 자동 스폰 차단은 ManualCustomerSpawner가 담당한다 (스포너 컴포넌트 자체는 켜둠 —
            // 대기줄 착석/퇴장 정리 로직이 Update에서 계속 돌아야 하기 때문)
            // 트레이 번호 배지는 본편 규약 그대로 KitchenZone 안에서만 보인다 —
            // 서빙 데이터도 실제 게임과 같은 표시 규칙으로 수집되어야 하기 때문 (존 제거했다가 원복)
            BuildOperatorCanvas();
        }

        private void Start()
        {
            // 서빙 모드는 준비 단계(08~10시) 없이 곧바로 10:00 영업 시작 (기존 코드 무수정 — 브리지 사용)
            ServeModeTimeBridge.JumpToOpen();
        }

        private void Update()
        {
            // 운영자 단축키 — 버튼과 동일한 동작 (마우스 조준을 풀지 않고 조작하기 위함)
            if (Input.GetKeyDown(KEY_SPAWN_CUSTOMER))
            {
                _spawner.SpawnCustomer();
            }
            if (Input.GetKeyDown(KEY_NEXT_DAY))
            {
                AdvanceToNextDay();
            }
            if (Input.GetKeyDown(KEY_TOGGLE_CAPTURE))
            {
                ToggleCapture();
            }
        }

        private T GetOrAdd<T>() where T : Component
        {
            T found = GetComponent<T>();
            return found != null ? found : gameObject.AddComponent<T>();
        }

        /// <summary>다음날 10:00으로 전환 — 마감(18:00) 상태에서만 동작한다.</summary>
        private void AdvanceToNextDay()
        {
            if (TimeManager.Instance == null)
            {
                return;
            }
            if (TimeManager.Instance.Phase != DayPhase.Closed)
            {
                Debug.LogWarning("[ServeModeBootstrap] 아직 영업 중이라 다음날로 넘어갈 수 없습니다.");
                return;
            }
            ServeModeTimeBridge.JumpToOpen();

            // 새 하루는 깨끗한 배선대로 시작 — 어제 남은 트레이(배선대/깔개/테이블)를 전부 회수한다
            if (_counter != null)
            {
                _counter.CollectAllTraysToStack();
            }
        }

        /// <summary>운영자 전용 캔버스(버튼 3종)를 코드로 조립한다.</summary>
        private void BuildOperatorCanvas()
        {
            // 캔버스 루트 (Overlay → 캡처 카메라에 찍히지 않음)
            var canvasGo = new GameObject("Canvas_Operator");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasGo.AddComponent<GraphicRaycaster>();

            // 버튼 클릭에 필요한 EventSystem이 씬에 없으면 만들어준다
            // (EventSystem.current는 Awake 시점에 미등록일 수 있어 씬 검색으로 확인)
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var eventSystemGo = new GameObject("EventSystem");
                eventSystemGo.AddComponent<EventSystem>();
                eventSystemGo.AddComponent<StandaloneInputModule>();
            }

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 왼쪽 중앙 세로 배치 — 기존 게임 HUD(왼쪽 위 시간/돈)와 겹치지 않는 위치.
            // 시간 표시는 본편 HUD가 이미 하므로 별도 시계는 두지 않는다.
            CreateButton(canvasGo.transform, font, "손님 생성 [F2]", new Vector2(20f, 60f), _spawner.SpawnCustomer);
            CreateButton(canvasGo.transform, font, "다음날 [F3] (18시 이후)", new Vector2(20f, 5f), AdvanceToNextDay);
            _captureButtonLabel = CreateButton(canvasGo.transform, font, "수집 시작 [F4]", new Vector2(20f, -50f), ToggleCapture);
        }

        /// <summary>수집 시작/종료 토글 — 버튼 하나로 두 기능을 겸한다.</summary>
        private void ToggleCapture()
        {
            if (_capture.IsCapturing)
            {
                _capture.EndCapture();
                _captureButtonLabel.text = "수집 시작 [F4]";
            }
            else
            {
                _capture.BeginCapture();
                _captureButtonLabel.text = "수집 종료 [F4]";
            }
        }

        /// <summary>왼쪽 중앙 앵커 기준의 버튼을 만들고 클릭 동작을 연결한다. 라벨 Text를 반환.</summary>
        private Text CreateButton(Transform parent, Font font, string label, Vector2 anchoredPosition, UnityAction onClick)
        {
            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            SetLeftMiddle(rect, anchoredPosition, new Vector2(260f, 45f));

            var image = go.AddComponent<Image>();
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.9f);
            var button = go.AddComponent<Button>();
            button.onClick.AddListener(onClick);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            var labelRect = labelGo.AddComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var text = labelGo.AddComponent<Text>();
            text.font = font;
            text.fontSize = 20;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.text = label;
            return text;
        }

        /// <summary>RectTransform을 화면 왼쪽 중앙 앵커 기준으로 배치한다 (기존 HUD 회피).</summary>
        private static void SetLeftMiddle(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }
    }
}
