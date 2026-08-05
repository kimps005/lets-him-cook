using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 먹튀 경보 (Maps 전용, 씬에 1개) — 주방에서 홀을 등지고 일하는 플레이어에게
    /// 경보음(주)과 도주 방향 화면 가장자리 플래시(부)로 먹튀 발생을 알린다.
    /// 오버레이 UI는 씬 diff를 줄이기 위해 런타임에 생성한다.
    /// 이 컴포넌트의 존재 여부가 먹튀 기능의 씬 스위치를 겸한다 —
    /// 배치되지 않은 씬(ServeMode 등)에서는 Customer가 먹튀 판정 자체를 하지 않는다.
    /// </summary>
    public class DineDashAlert : MonoBehaviour
    {
        private static DineDashAlert _instance;

        /// <summary>이 씬에 경보기가 있는지 — Customer의 먹튀 발동 조건(씬 스위치).</summary>
        public static bool Exists => _instance != null;

        [Tooltip("경보음 클립 — 앞부분만 잘라 재생한다")]
        [SerializeField] private AudioClip _alarmClip;

        [Tooltip("경보음을 앞에서부터 몇 초만 재생할지")]
        [SerializeField] private float _alarmSeconds = 1.5f;

        [Tooltip("가장자리 플래시가 유지되는 최대 시간(초)")]
        [SerializeField] private float _flashSeconds = 6f;

        [Tooltip("플래시 최대 불투명도(0~1)")]
        [SerializeField] private float _flashMaxAlpha = 0.5f;

        private AudioSource _audioSource;
        private Image _leftEdge;
        private Image _rightEdge;
        private UnityEngine.Camera _camera;
        private Coroutine _flashRoutine;
        private Coroutine _alarmStopRoutine;

        private void Awake()
        {
            _instance = this;
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f; // 어디서 일하든 같은 크기로 들리는 2D 경보
            BuildOverlay();
        }

        private void Start()
        {
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>먹튀 발생 알림 — 경보음을 울리고 도주 방향 가장자리를 깜빡인다.</summary>
        public static void Trigger(Customer runner)
        {
            if (_instance == null)
            {
                return;
            }
            _instance.Begin(runner);
        }

        private void Begin(Customer runner)
        {
            // 경보음: 클립 앞 _alarmSeconds초만 재생 (파일을 자르지 않고 재생을 끊는다)
            if (_alarmClip != null)
            {
                if (_alarmStopRoutine != null)
                {
                    StopCoroutine(_alarmStopRoutine);
                }
                _audioSource.Stop();
                _audioSource.clip = _alarmClip;
                _audioSource.time = 0f;
                _audioSource.Play();
                _alarmStopRoutine = StartCoroutine(StopAlarmAfter(_alarmSeconds));
            }

            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
            }
            _flashRoutine = StartCoroutine(FlashRoutine(runner));
        }

        private IEnumerator StopAlarmAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            _audioSource.Stop();
            _alarmStopRoutine = null;
        }

        /// <summary>도주 손님이 잡히거나(결제) 사라질 때까지 도주 방향 가장자리를 붉게 깜빡인다.</summary>
        private IEnumerator FlashRoutine(Customer runner)
        {
            float elapsed = 0f;
            while (elapsed < _flashSeconds && runner != null && runner.IsDineDashing)
            {
                elapsed += Time.deltaTime;

                // 깜빡임(약 2.5Hz) × 시간이 지날수록 잦아드는 감쇠
                float pulse = Mathf.Abs(Mathf.Sin(elapsed * Mathf.PI * 2.5f));
                float alpha = pulse * _flashMaxAlpha * Mathf.Clamp01(2f - 2f * elapsed / _flashSeconds);

                float leftAlpha = 0f;
                float rightAlpha = 0f;
                if (_camera != null)
                {
                    // 카메라 기준 좌/우 판정 — 뒤쪽이면 양쪽을 함께 깜빡여 "뒤를 봐라"를 표현한다
                    Vector3 toRunner = runner.transform.position - _camera.transform.position;
                    bool isBehind = Vector3.Dot(_camera.transform.forward, toRunner) < 0f;
                    bool isRightSide = Vector3.Dot(_camera.transform.right, toRunner) > 0f;
                    if (isBehind)
                    {
                        leftAlpha = alpha;
                        rightAlpha = alpha;
                    }
                    else if (isRightSide)
                    {
                        rightAlpha = alpha;
                    }
                    else
                    {
                        leftAlpha = alpha;
                    }
                }

                SetEdgeAlpha(_leftEdge, leftAlpha);
                SetEdgeAlpha(_rightEdge, rightAlpha);
                yield return null;
            }

            SetEdgeAlpha(_leftEdge, 0f);
            SetEdgeAlpha(_rightEdge, 0f);
            _flashRoutine = null;
        }

        private static void SetEdgeAlpha(Image edge, float alpha)
        {
            if (edge != null)
            {
                Color color = edge.color;
                color.a = alpha;
                edge.color = color;
            }
        }

        /// <summary>화면 좌우 가장자리 붉은 띠 오버레이를 런타임에 만든다 (씬 저장 대상 아님).</summary>
        private void BuildOverlay()
        {
            var canvasObject = new GameObject("DineDashAlertCanvas");
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500; // 경보는 항상 최상단

            _leftEdge = BuildEdge(canvasObject.transform, "EdgeLeft", 0f, 0.06f);
            _rightEdge = BuildEdge(canvasObject.transform, "EdgeRight", 0.94f, 1f);
        }

        private static Image BuildEdge(Transform parent, string edgeName, float anchorMinX, float anchorMaxX)
        {
            var edgeObject = new GameObject(edgeName);
            edgeObject.transform.SetParent(parent, false);
            Image image = edgeObject.AddComponent<Image>();
            image.color = new Color(1f, 0.12f, 0.1f, 0f);
            image.raycastTarget = false; // 클릭을 가로채지 않는다
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(anchorMinX, 0f);
            rect.anchorMax = new Vector2(anchorMaxX, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return image;
        }
    }
}
