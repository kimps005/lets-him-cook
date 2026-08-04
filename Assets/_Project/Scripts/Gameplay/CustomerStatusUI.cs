using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// 손님 머리 위 상태 표시 담당 — 어두운 배지 안에 원형 인내심 게이지, 게이지 안에 주문번호.
    /// 게이지는 왼쪽(초록)에서 시작해 위를 지나 오른쪽(빨강)으로 호 자체가 차오르는 방식이며
    /// (바늘 없음), 인내심이 소모될수록 채워진다. 화나서 퇴장 중에는 붉은 화남 표시(!!)를 띄운다.
    /// 월드 스페이스 캔버스를 코드로 조립하며, 매 프레임 Customer 상태를 폴링해 갱신한다.
    /// </summary>
    [RequireComponent(typeof(Customer))]
    public class CustomerStatusUI : MonoBehaviour
    {
        [Header("배치")]
        [Tooltip("캔버스 기준 높이 (머리 위)")]
        [SerializeField] private float _headHeight = 2.7f;

        [Header("배지 색상 (불만 상태 표시)")]
        [SerializeField] private Color _badgeNormalColor = new Color(0.12f, 0.12f, 0.14f, 0.85f);
        [SerializeField] private Color _badgeGrumbleColor = new Color(0.85f, 0.22f, 0.20f, 0.9f);

        [Header("관측 렌더 전용 배율 (vla_spec.md §1.1.4)")]
        [Tooltip("관측 목적으로 등록된 카메라(녹화·추론)가 렌더링할 때만 적용하는 배지 확대 배율 — " +
                 "평상시 게임 화면은 불변. 모델 입력 256px 기준 12m 판독 실측으로 2.0 채택")]
        [SerializeField] private float _aiObservationScale = 2f;

        [Tooltip("관측 렌더에서 숫자에 추가로 곱하는 배율 — 링이 배지의 89%를 차지해 캔버스 확대만으로는 " +
                 "숫자 픽셀이 부족하다 (vla_spec §1.1.4)")]
        [SerializeField] private float _aiObservationNumberScale = 1.6f;

        // 게이지 링/화남 마크 스프라이트 캐시 — 모든 손님이 공유한다 (각 1회 생성)
        private static Sprite _gradientRingSprite;
        private static Sprite _trackRingSprite;
        private static Sprite _angerMarkSprite;

        private Customer _customer;
        private Transform _canvasRoot;
        private GameObject _numberBadgeRoot;
        private Image _numberBadgeBackground;
        private Image _gaugeFill;
        private Text _numberText;
        private GameObject _angryMarkRoot;
        private bool _numberAssigned;

        // 관측 렌더 전용 처리(vla_spec §1.1.4)에 필요한 참조 —
        // 게이지 링은 관측에서 숨기고, 숫자는 추가 확대해 판독 픽셀을 확보한다
        private GameObject _gaugeTrackRoot;
        private GameObject _gaugeFillRoot;
        private Transform _numberTransform;

        /// <summary>
        /// 녹화 전용 화면 중앙 라벨러가 실제 번호 배지의 월드 위치를 조회한다.
        /// 배지가 화면에 표시되지 않는 고객은 false를 반환한다.
        /// </summary>
        public bool TryGetVisibleBadgeWorldPosition(out Vector3 worldPosition)
        {
            bool visible = _customer != null &&
                _customer.State == CustomerState.WaitingForFood &&
                _customer.CurrentOrder != null &&
                _numberBadgeRoot != null &&
                _numberBadgeRoot.activeInHierarchy;
            worldPosition = visible
                ? _numberBadgeRoot.transform.position
                : transform.position;
            return visible;
        }

        private void Awake()
        {
            _customer = GetComponent<Customer>();
            BuildCanvas();
        }

        private void OnEnable()
        {
            // 멀티 카메라 빌보드: 각 카메라의 렌더링 직전에 그 카메라 기준으로 회전시킨다.
            // Camera.main 1회 캐싱 방식은 AI 관측 카메라(AICamera, Untagged)에서 배지가
            // 비스듬히 찍히는 문제가 있어(ai_prd.md §13-1) 카메라별 콜백으로 교체했다.
            UnityEngine.Camera.onPreCull += OrientToCamera;
        }

        private void OnDisable()
        {
            // 손님 파괴·비활성 시 정적 이벤트 구독을 반드시 해제한다 (파괴된 인스턴스 호출 방지)
            UnityEngine.Camera.onPreCull -= OrientToCamera;
        }

        private void Update()
        {
            // 화나서 퇴장 중에는 배지 대신 화남 표시(!!)만 보여준다
            bool showAngry = _customer.IsAngryLeaving;
            if (_angryMarkRoot.activeSelf != showAngry)
            {
                _angryMarkRoot.SetActive(showAngry);
            }

            // 배지/게이지는 음식 대기 중에만 표시한다
            bool showStatus = _customer.State == CustomerState.WaitingForFood && _customer.CurrentOrder != null;
            SetVisible(showStatus);
            if (!showStatus)
            {
                return;
            }

            // 주문 확정 후 최초 1회만 주문번호를 할당한다
            if (!_numberAssigned)
            {
                _numberText.text = _customer.CurrentOrder.Number.ToString();
                _numberAssigned = true;
            }

            // 불만 상태(기본 대기 초과/오답 서빙 직후)면 배지를 붉게 물들인다 (기획서 §5-④)
            _numberBadgeBackground.color = _customer.IsGrumbling ? _badgeGrumbleColor : _badgeNormalColor;

            // 인내심이 소모될수록 게이지 호가 차오른다 — 초록(왼쪽)에서 빨강(오른쪽) 방향
            _gaugeFill.fillAmount = 1f - _customer.PatienceNormalized;
        }

        /// <summary>
        /// 렌더링 직전 카메라별로 호출되는 빌보드 처리 — 지금 렌더링하려는 카메라와 같은
        /// 방향을 바라보게 회전시켜, 메인 카메라·AI 관측 카메라·씬뷰 모두 정면으로 보이게 한다.
        /// 컬링 전에 회전해야 하므로 onPreRender가 아닌 onPreCull을 사용한다.
        /// </summary>
        private void OrientToCamera(UnityEngine.Camera renderCamera)
        {
            // 게임·씬뷰 카메라만 처리한다 (머티리얼 프리뷰 등 부수 카메라 제외)
            if (_canvasRoot == null
                || (renderCamera.cameraType != CameraType.Game && renderCamera.cameraType != CameraType.SceneView))
            {
                return;
            }

            // 관측 전용 렌더 규격 (vla_spec §1.1.4): 관측 목적으로 등록된 카메라가 렌더링할 때만
            // 배지를 판독 가능하게 바꾼다. 평상시 게임 화면은 그대로 유지된다.
            // onPreCull은 렌더링 카메라별로 호출되므로 같은 프레임에 화면용·캡처용을 다르게 그릴 수 있다.
            bool isObservation = AI.Teleop.ObservationCameraRegistry.IsObservation(renderCamera);

            // 캔버스가 아니라 배지 자체를 확대한다. 캔버스를 키우면 배지의 로컬 오프셋(머리 위 0.72m)까지
            // 함께 배율이 걸려 배지가 천장 쪽으로 떠오르고 손님과 시각적으로 분리된다(×2에서 +0.72m 실측).
            // 배지 RectTransform은 피벗이 중심이라, 스케일만 바꾸면 위치는 그대로 두고 크기만 커진다.
            if (_numberBadgeRoot != null)
            {
                _numberBadgeRoot.transform.localScale = isObservation
                    ? Vector3.one * _aiObservationScale
                    : Vector3.one;
            }

            // 숫자 추가 확대 — fontSize가 아니라 Transform 스케일을 쓴다.
            // 폰트 크기 변경은 텍스트 메시를 재생성하므로 매 렌더 호출에는 비용이 너무 크다.
            if (_numberTransform != null)
            {
                _numberTransform.localScale = isObservation
                    ? Vector3.one * _aiObservationNumberScale
                    : Vector3.one;
            }

            // 게이지 링은 관측에서 감춘다 — 채움 비율은 '변화량'이라 단일 프레임 관측이 불가능하고,
            // 확대된 숫자의 대비만 떨어뜨린다. 화남 신호는 배지 배경색·분노 마크가 담당한다.
            // SetActive/enabled 대신 스케일 0을 쓰는 이유: 활성 상태나 Graphic 속성을 매 렌더 바꾸면
            // 캔버스 메시가 재생성된다. 스케일은 행렬만 바뀌므로 렌더별 토글에 안전하다.
            Vector3 ringScale = isObservation ? Vector3.zero : Vector3.one;
            if (_gaugeTrackRoot != null)
            {
                _gaugeTrackRoot.transform.localScale = ringScale;
            }
            if (_gaugeFillRoot != null)
            {
                _gaugeFillRoot.transform.localScale = ringScale;
            }

            _canvasRoot.rotation = renderCamera.transform.rotation;
        }

        /// <summary>월드 스페이스 캔버스(배지 + 원형 게이지 + 번호 + 화남 표시)를 코드로 조립한다.</summary>
        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("StatusCanvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, _headHeight, 0f);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform canvasRect = canvas.GetComponent<RectTransform>();
            // 주의: AddComponent<Canvas>가 Transform을 RectTransform으로 교체(기존 것 파괴)하므로
            // 루트 캐싱은 반드시 캔버스 추가 이후에 해야 한다 (이전 코드의 빌보드 정지 원인)
            _canvasRoot = canvasRect;
            canvasRect.sizeDelta = new Vector2(100f, 130f);
            canvasRect.localScale = Vector3.one * 0.01f; // 100px ≈ 1m

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // 배지: 어두운 사각 배경 (불만 상태에서는 붉게 틴트) — 머리에 가리지 않게 위쪽에 띄운다
            _numberBadgeRoot = CreateUiElement("OrderBadge", canvasRect, new Vector2(0f, 72f), new Vector2(70f, 70f));
            _numberBadgeBackground = _numberBadgeRoot.AddComponent<Image>();
            _numberBadgeBackground.color = _badgeNormalColor;
            RectTransform badgeRect = _numberBadgeRoot.GetComponent<RectTransform>();

            // 게이지 트랙: 안 채워진 구간을 어둡게 보여주는 바탕 링
            GameObject trackGo = CreateUiElement("GaugeTrack", badgeRect, Vector2.zero, new Vector2(62f, 62f));
            _gaugeTrackRoot = trackGo; // 관측 렌더에서 감추기 위해 캐싱 (§1.1.4)
            Image trackImage = trackGo.AddComponent<Image>();
            trackImage.sprite = GetTrackRingSprite();
            trackImage.color = new Color(1f, 1f, 1f, 0.22f);

            // 게이지 채움: 왼쪽(초록)→위→오른쪽(빨강) 그라데이션 링이 호 형태로 차오른다
            GameObject fillGo = CreateUiElement("GaugeFill", badgeRect, Vector2.zero, new Vector2(62f, 62f));
            _gaugeFillRoot = fillGo; // 〃
            _gaugeFill = fillGo.AddComponent<Image>();
            _gaugeFill.sprite = GetGradientRingSprite();
            _gaugeFill.type = Image.Type.Filled;
            _gaugeFill.fillMethod = Image.FillMethod.Radial360;
            _gaugeFill.fillOrigin = (int)Image.Origin360.Bottom; // 6시 방향에서 시작
            _gaugeFill.fillClockwise = true;                     // 시계 방향 = 왼쪽부터 차오른다
            _gaugeFill.fillAmount = 0f;

            // 주문번호: 게이지 안(중앙)에 표시
            GameObject numberGo = CreateUiElement("Number", badgeRect, Vector2.zero, new Vector2(44f, 40f));
            _numberTransform = numberGo.transform; // 관측 렌더에서 추가 확대하기 위해 캐싱 (§1.1.4)
            _numberText = numberGo.AddComponent<Text>();
            _numberText.font = font;
            _numberText.fontSize = 26;
            _numberText.fontStyle = FontStyle.Bold;
            _numberText.color = Color.white;
            _numberText.alignment = TextAnchor.MiddleCenter;
            _numberText.horizontalOverflow = HorizontalWrapMode.Overflow; // 세 자리 이상 번호도 잘리지 않게

            // 화남 표시: 화나서 퇴장 중일 때만 보이는 만화식 분노 마크(💢)
            _angryMarkRoot = CreateUiElement("AngryMark", canvasRect, new Vector2(0f, 72f), new Vector2(64f, 64f));
            Image angryImage = _angryMarkRoot.AddComponent<Image>();
            angryImage.sprite = GetAngerMarkSprite();
            _angryMarkRoot.SetActive(false);

            SetVisible(false);
        }

        /// <summary>RectTransform 기본 설정을 마친 UI 요소를 생성한다.</summary>
        private GameObject CreateUiElement(string elementName, RectTransform parent, Vector2 anchoredPosition, Vector2 size)
        {
            GameObject go = new GameObject(elementName);
            RectTransform rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return go;
        }

        private void SetVisible(bool visible)
        {
            // SetActive는 비용이 있으므로 상태가 바뀔 때만 호출한다
            if (_numberBadgeRoot.activeSelf != visible)
            {
                _numberBadgeRoot.SetActive(visible);
            }
        }

        private static Sprite GetGradientRingSprite()
        {
            if (_gradientRingSprite == null)
            {
                _gradientRingSprite = GenerateRingSprite(true);
            }
            return _gradientRingSprite;
        }

        private static Sprite GetTrackRingSprite()
        {
            if (_trackRingSprite == null)
            {
                _trackRingSprite = GenerateRingSprite(false);
            }
            return _trackRingSprite;
        }

        private static Sprite GetAngerMarkSprite()
        {
            if (_angerMarkSprite == null)
            {
                _angerMarkSprite = GenerateAngerMarkSprite();
            }
            return _angerMarkSprite;
        }

        /// <summary>
        /// 만화식 분노 마크(💢) 스프라이트를 절차 생성한다 —
        /// 대각 4방향에 배치된, 꺾임(꼭짓점)이 중심(안쪽)을 향하는 셰브론 획 4개.
        /// 각 획은 대각 축(u)/수직(v) 좌표계에서 u = VDIST + slope·|v| 밴드로 정의된다.
        /// (모서리 브래킷 방식은 꺾임이 바깥을 향해 "반대"라는 피드백으로 교체 — PNG 덤프 검증 수식)
        /// </summary>
        private static Sprite GenerateAngerMarkSprite()
        {
            const int SIZE = 128;
            const float VERTEX_DISTANCE = 30f;  // 중심에서 획 꼭짓점(안쪽 끝)까지 거리
            const float ARM_SPAN = 12f;         // 팔이 옆(v)으로 벌어지는 최대 폭
            const float ARM_SLOPE = 0.55f;      // 팔 기울기 — |v|당 u 증가량 (바깥으로 벌어짐)
            const float HALF_THICKNESS = 6f;    // 획 두께의 절반
            const float SOFT_EDGE = 1.5f;       // 가장자리 안티에일리어싱 폭(px)

            var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
            var pixels = new Color[SIZE * SIZE];
            Vector2 center = new Vector2(SIZE * 0.5f, SIZE * 0.5f);
            Color markColor = new Color(0.93f, 0.26f, 0.16f); // 붉은 주황
            float slopeNorm = Mathf.Sqrt(1f + ARM_SLOPE * ARM_SLOPE);

            for (int y = 0; y < SIZE; y++)
            {
                for (int x = 0; x < SIZE; x++)
                {
                    Vector2 point = new Vector2(x + 0.5f, y + 0.5f) - center;

                    float best = float.MaxValue;
                    for (int quadrant = 0; quadrant < 4; quadrant++)
                    {
                        float rad = (45f + 90f * quadrant) * Mathf.Deg2Rad;
                        float dx = Mathf.Cos(rad);
                        float dy = Mathf.Sin(rad);
                        float u = point.x * dx + point.y * dy;   // 대각 방향 성분
                        float v = -point.x * dy + point.y * dx;  // 수직 성분
                        float sideOffset = Mathf.Abs(v);

                        float distance;
                        if (sideOffset > ARM_SPAN)
                        {
                            // 팔 끝 둥근 마감: 끝점까지의 거리
                            float endU = VERTEX_DISTANCE + ARM_SLOPE * ARM_SPAN;
                            float du = u - endU;
                            float dv = sideOffset - ARM_SPAN;
                            distance = Mathf.Sqrt(du * du + dv * dv);
                        }
                        else
                        {
                            distance = Mathf.Abs(u - (VERTEX_DISTANCE + ARM_SLOPE * sideOffset)) / slopeNorm;
                        }
                        best = Mathf.Min(best, distance);
                    }

                    Color color = markColor;
                    color.a = Mathf.Clamp01((HALF_THICKNESS - best) / SOFT_EDGE);
                    pixels[y * SIZE + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, SIZE, SIZE), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// 링(도넛) 스프라이트를 절차 생성한다.
        /// gradient=true면 6시 방향에서 시작해 시계 방향(왼쪽→위→오른쪽)으로
        /// 초록→노랑→빨강 그라데이션을 입히고, false면 흰색 링(트랙용, 틴트로 색 조절)을 만든다.
        /// </summary>
        private static Sprite GenerateRingSprite(bool gradient)
        {
            const int SIZE = 128;
            const float OUTER_RADIUS = 62f;
            const float INNER_RADIUS = 44f;
            const float SOFT_EDGE = 1.5f; // 가장자리 안티에일리어싱 폭(px)

            var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
            var pixels = new Color[SIZE * SIZE];
            float center = SIZE * 0.5f;

            for (int y = 0; y < SIZE; y++)
            {
                for (int x = 0; x < SIZE; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);

                    // 링 밴드 바깥/안쪽은 부드럽게 투명 처리
                    float alpha = Mathf.Clamp01((OUTER_RADIUS - radius) / SOFT_EDGE)
                                * Mathf.Clamp01((radius - INNER_RADIUS) / SOFT_EDGE);
                    if (alpha <= 0f)
                    {
                        pixels[y * SIZE + x] = Color.clear;
                        continue;
                    }

                    Color color = Color.white;
                    if (gradient)
                    {
                        // 6시 방향이 0, 시계 방향(왼쪽→위→오른쪽)으로 1까지 증가하는 각도 비율
                        float t = Mathf.Atan2(-dx, -dy) / (Mathf.PI * 2f);
                        if (t < 0f)
                        {
                            t += 1f;
                        }
                        // 초록(H=1/3) → 노랑 → 빨강(H=0)
                        color = Color.HSVToRGB(Mathf.Lerp(1f / 3f, 0f, t), 0.85f, 0.95f);
                    }

                    color.a = alpha;
                    pixels[y * SIZE + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, SIZE, SIZE), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
