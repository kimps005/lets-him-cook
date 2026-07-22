using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 진입점 — 씬의 빈 오브젝트에 이 컴포넌트 하나만 붙이면
    /// 매니저들(영업시간/손님 생성/배선대/주문번호/캡처)을 자동 구성하고,
    /// 운영자 전용 UI(Canvas_Operator)를 코드로 조립한다.
    /// Canvas_Operator는 Screen Space - Overlay라서 DatasetCapture의 캡처에는 찍히지 않는다.
    /// (런타임 UI 조립은 CustomerStatusUI/MonitorOrderDisplay와 동일한 프로젝트 규약)
    /// </summary>
    public class ServeModeBootstrap : MonoBehaviour
    {
        private BusinessHoursManager _hours;
        private ManualCustomerSpawner _spawner;
        private DatasetCapture _capture;

        private Text _clockText;
        private Text _captureButtonLabel;

        private void Awake()
        {
            // 같은 오브젝트에 매니저들을 부착한다 — 없으면 생성, 이미 붙어 있으면 재사용
            _hours = GetOrAdd<BusinessHoursManager>();
            _spawner = GetOrAdd<ManualCustomerSpawner>();
            _capture = GetOrAdd<DatasetCapture>();
            GetOrAdd<OrderNumberManager>();
            GetOrAdd<ServingCounterManager>();

            BuildOperatorCanvas();
        }

        private void Update()
        {
            // 운영자 시계 갱신 — 마감 상태면 다음날 버튼을 누르라는 표시를 덧붙인다
            if (_clockText != null && _hours != null)
            {
                _clockText.text = _hours.IsOpen
                    ? _hours.CurrentTimeText
                    : _hours.CurrentTimeText + " (마감)";
            }
        }

        private T GetOrAdd<T>() where T : Component
        {
            T found = GetComponent<T>();
            return found != null ? found : gameObject.AddComponent<T>();
        }

        /// <summary>운영자 전용 캔버스(시계 + 버튼 3종)를 코드로 조립한다.</summary>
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

            // 왼쪽 위: 영업시간 시계
            _clockText = CreateLabel(canvasGo.transform, font, new Vector2(20f, -20f), new Vector2(300f, 40f));

            // 왼쪽 세로로 버튼 3종 배치
            CreateButton(canvasGo.transform, font, "손님 생성", new Vector2(20f, -70f), _spawner.SpawnCustomer);
            CreateButton(canvasGo.transform, font, "다음날 (18시 이후)", new Vector2(20f, -125f), _hours.AdvanceToNextDay);
            _captureButtonLabel = CreateButton(canvasGo.transform, font, "수집 시작", new Vector2(20f, -180f), ToggleCapture);
        }

        /// <summary>수집 시작/종료 토글 — 버튼 하나로 두 기능을 겸한다.</summary>
        private void ToggleCapture()
        {
            if (_capture.IsCapturing)
            {
                _capture.EndCapture();
                _captureButtonLabel.text = "수집 시작";
            }
            else
            {
                _capture.BeginCapture();
                _captureButtonLabel.text = "수집 종료";
            }
        }

        /// <summary>왼쪽 위 앵커 기준의 텍스트 라벨을 만든다.</summary>
        private Text CreateLabel(Transform parent, Font font, Vector2 anchoredPosition, Vector2 size)
        {
            var go = new GameObject("Text_Clock");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            SetTopLeft(rect, anchoredPosition, size);

            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = 26;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            return text;
        }

        /// <summary>왼쪽 위 앵커 기준의 버튼을 만들고 클릭 동작을 연결한다. 라벨 Text를 반환.</summary>
        private Text CreateButton(Transform parent, Font font, string label, Vector2 anchoredPosition, UnityAction onClick)
        {
            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            SetTopLeft(rect, anchoredPosition, new Vector2(220f, 45f));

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

        /// <summary>RectTransform을 화면 왼쪽 위 앵커 기준으로 배치한다.</summary>
        private static void SetTopLeft(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }
    }
}
