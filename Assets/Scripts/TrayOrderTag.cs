using System.Collections.Generic;
using Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Scripts
{
    /// <summary>
    /// 서빙 트레이의 주문 번호표.
    /// - 자동 배정 + 즉시 입력: 배선대 왼쪽 배치 자리(TraySpot)에 트레이가 놓이면
    ///   (TrayStation.PlaceTrayFrom) 미배정 최오래 주문 번호가 자동 배정되고, 곧바로
    ///   숫자 입력칸(편집 모드)이 열린다. 숫자키(0~9) 입력, Enter/E 확정, Backspace 지우기, ESC 취소.
    /// - 자동 확정: 편집 도중 트레이를 집어들거나, 배선대에 올리거나, 플레이어가 멀어지면
    ///   입력값을 버리지 않고 그대로 확정한다 — 입력을 잃는 사고를 막는다 (ESC만 명시적 취소).
    /// - 수정: 배치 자리 위의 트레이를 조준해 E를 누르면 언제든 다시 편집할 수 있다.
    ///   단, 배선대(ServingMat)에 오른 순간 잠겨 더 이상 수정할 수 없다.
    /// - 표시: 손님 머리 위 번호표(CustomerStatusUI)와 같은 규약의 배지 —
    ///   어두운 반투명 라운드 배지 + 흰색 볼드 숫자(월드 스페이스 캔버스)가 트레이 위에 떠 있고,
    ///   플레이어 카메라가 주방 영역(KitchenZone) 안에 있을 때만 보인다.
    ///   배선대에 오르면 배지는 사라지고 모니터(MonitorOrderDisplay)로 넘어간다.
    /// 컴포넌트는 TrayStation.Awake가 스택의 트레이들에 런타임 부착한다 — 씬 트레이 개별 수정 불필요.
    /// 실행 순서 200: 스테이션 공통 규약(F/E 입력 처리 순서)을 따른다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class TrayOrderTag : MonoBehaviour
    {
        /// <summary>번호가 배정되지 않은 상태 값.</summary>
        public const int NUMBER_NONE = -1;

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _editKey = KeyCode.E;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        [Tooltip("편집 중 플레이어가 이 거리보다 멀어지면 입력값을 자동 확정하고 편집을 닫는다")]
        [SerializeField] private float _editAutoConfirmRange = 3f;

        [Header("배지 설정 (손님 번호표와 동일 규약)")]
        [Tooltip("트레이 기준 배지가 뜨는 높이 — 트레이 위 음식(콜라 빨대 포함)에 가리지 않는 높이")]
        [SerializeField] private float _labelHeight = 0.7f;

        [Tooltip("평상시 배지 색 — CustomerStatusUI의 어두운 반투명 배지와 동일 톤")]
        [SerializeField] private Color _badgeColor = new Color(0.12f, 0.12f, 0.14f, 0.85f);

        [Tooltip("숫자 입력 중 배지 색 — 편집 상태임을 알아볼 수 있게 살짝 푸른 톤")]
        [SerializeField] private Color _badgeEditingColor = new Color(0.16f, 0.22f, 0.34f, 0.9f);

        /// <summary>배정된 주문 번호. 없으면 NUMBER_NONE. AI 서빙 로직이 조회할 수 있다.</summary>
        public int Number { get; private set; } = NUMBER_NONE;

        /// <summary>배선대에 오른 뒤 잠금 여부 — 잠기면 수정 불가, 라벨도 숨긴다.</summary>
        public bool IsLocked { get; private set; }

        // 편집 중인 태그는 전역에 하나만 — 두 트레이가 동시에 숫자 입력을 받는 것을 방지한다
        private static TrayOrderTag _activeEditor;

        private bool _isOnSpot;   // 배치 자리(TraySpot) 위에 있는 동안만 편집 허용
        private bool _isEditing;
        private string _editBuffer = "";

        // 라운드 배지 스프라이트 캐시 — 모든 트레이가 공유한다 (1회 절차 생성)
        private static Sprite _badgeSprite;

        private Transform _labelTransform;   // 캔버스 루트 (빌보드 회전 대상)
        private RectTransform _badgeRect;    // 글자 수에 맞춰 폭을 조절하는 배지
        private Image _badgeImage;
        private Text _numberText;
        private UnityEngine.Camera _camera;
        private Player_ItemPickup _itemPickup;

        private void Awake()
        {
            CreateLabel();
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
        }

        private void OnDestroy()
        {
            if (_activeEditor == this)
            {
                _activeEditor = null;
            }
        }

        private void Update()
        {
            if (_isEditing)
            {
                HandleEditInput();
                return;
            }

            // 편집 재진입: 배치 자리 위 + 잠기지 않음 + 플레이어가 범위 안에서 이 트레이를 조준 + E
            if (Input.GetKeyDown(_editKey) && _isOnSpot && !IsLocked &&
                _itemPickup != null && IsPlayerInRange() && IsAimedAt())
            {
                StartEditing();
            }
        }

        private void LateUpdate()
        {
            RefreshLabel();
        }

        // ─────────────────────── 스테이션이 호출하는 상태 전이 API ───────────────────────

        /// <summary>
        /// 배치 자리(TraySpot)에 놓였을 때 — TrayStation.PlaceTrayFrom이 호출한다.
        /// 번호가 아직 없으면 진행 중 주문에서 자동 배정하고, 플레이어의 배치라면
        /// 곧바로 숫자 입력칸(편집 모드)을 연다.
        /// </summary>
        public void OnPlacedOnSpot(bool openEditor)
        {
            _isOnSpot = true;
            if (IsLocked)
            {
                return;
            }

            if (Number == NUMBER_NONE)
            {
                AutoAssignNumber();
            }

            // 놓자마자 입력칸 표시 — AI가 배치한 트레이는 플레이어 입력을 기다리면 안 되므로 제외
            if (openEditor)
            {
                StartEditing();
            }
        }

        /// <summary>
        /// 배치 자리에서 들려 나갔을 때 — TrayStation.ReleaseTakenTrays가 호출한다.
        /// 편집 중이던 입력값은 버리지 않고 자동 확정한다 (입력 유실 방지). 번호는 유지된다.
        /// </summary>
        public void OnRemovedFromSpot()
        {
            ConfirmEditing();
            _isOnSpot = false;
        }

        /// <summary>
        /// 배선대(ServingMat)에 오른 순간 — 미확정 입력을 자동 확정한 뒤 번호를 잠가
        /// 더 이상 수정하지 못하게 하고 라벨을 숨긴다.
        /// </summary>
        public void LockOnServingMat()
        {
            ConfirmEditing();
            _isOnSpot = false;
            IsLocked = true;
        }

        /// <summary>트레이가 스택에 반납됐을 때 — 번호와 잠금을 초기화해 새 주문에 재사용할 수 있게 한다.</summary>
        public void ResetTag()
        {
            CancelEditing();
            _isOnSpot = false;
            IsLocked = false;
            Number = NUMBER_NONE;
        }

        // ─────────────────────── 번호 자동 배정 ───────────────────────

        /// <summary>
        /// 진행 중(대기/조리) 주문 가운데 아직 어떤 트레이에도 배정되지 않은
        /// 가장 오래된(번호가 가장 작은) 주문 번호를 배정한다. 후보가 없으면 빈 번호로 둔다.
        /// </summary>
        private void AutoAssignNumber()
        {
            OrderManager orderManager = OrderManager.Instance;
            if (orderManager == null)
            {
                return;
            }

            // 다른 트레이가 이미 쓰고 있는 번호 수집 (트레이 수가 적어 매 배치 시 탐색해도 비용 미미)
            var usedNumbers = new HashSet<int>();
            foreach (TrayOrderTag tag in FindObjectsByType<TrayOrderTag>(FindObjectsSortMode.None))
            {
                if (tag != this && tag.Number != NUMBER_NONE)
                {
                    usedNumbers.Add(tag.Number);
                }
            }

            int best = NUMBER_NONE;
            foreach (Order order in orderManager.ActiveOrders)
            {
                if (!usedNumbers.Contains(order.Number) && (best == NUMBER_NONE || order.Number < best))
                {
                    best = order.Number;
                }
            }

            if (best != NUMBER_NONE)
            {
                Number = best;
                Debug.Log($"[TrayOrderTag] 번호 자동 배정: No.{Number:D2} ({name})");
            }
        }

        // ─────────────────────── 편집 모드 (숫자키 직접 입력) ───────────────────────

        private void StartEditing()
        {
            // 다른 트레이가 편집 중이면 그쪽 입력을 확정하고 이쪽으로 넘어온다
            if (_activeEditor != null && _activeEditor != this)
            {
                _activeEditor.ConfirmEditing();
            }
            _activeEditor = this;
            _isEditing = true;
            _editBuffer = "";
        }

        /// <summary>
        /// 편집 입력 파이프라인: 숫자키 입력 → Enter/E 확정 → ESC 취소.
        /// inputString을 쓰므로 상단 숫자키/키패드 모두 동작한다.
        /// 플레이어가 자동 확정 거리 밖으로 멀어지면 입력값을 확정하고 편집을 닫는다.
        /// </summary>
        private void HandleEditInput()
        {
            // 플레이어가 자리를 떠나면 입력값을 잃지 않도록 자동 확정한다
            if (_itemPickup != null && !IsPlayerWithin(_editAutoConfirmRange))
            {
                ConfirmEditing();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelEditing();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(_editKey))
            {
                ConfirmEditing();
                return;
            }

            foreach (char inputChar in Input.inputString)
            {
                if (inputChar >= '0' && inputChar <= '9' && _editBuffer.Length < 2)
                {
                    _editBuffer += inputChar;
                }
                else if (inputChar == '\b' && _editBuffer.Length > 0)
                {
                    _editBuffer = _editBuffer.Substring(0, _editBuffer.Length - 1);
                }
            }
        }

        /// <summary>입력한 번호를 확정한다. 빈 입력이면 기존 번호를 유지한다.</summary>
        private void ConfirmEditing()
        {
            if (!_isEditing)
            {
                return;
            }

            if (int.TryParse(_editBuffer, out int parsed))
            {
                Number = parsed;
                Debug.Log($"[TrayOrderTag] 번호 확정: No.{Number:D2} ({name})");
            }
            CancelEditing();
        }

        private void CancelEditing()
        {
            _isEditing = false;
            _editBuffer = "";
            if (_activeEditor == this)
            {
                _activeEditor = null;
            }
        }

        // ─────────────────────── 라벨 표시 ───────────────────────

        /// <summary>
        /// 트레이 위 번호 배지를 손님 번호표(CustomerStatusUI)와 같은 방식으로 조립한다 —
        /// 월드 스페이스 캔버스 + 라운드 반투명 배지(Image) + 흰색 볼드 숫자(Text).
        /// </summary>
        private void CreateLabel()
        {
            var canvasObject = new GameObject("OrderNumberBadge");
            canvasObject.transform.SetParent(transform, false);

            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform canvasRect = canvas.GetComponent<RectTransform>();
            // 주의: AddComponent<Canvas>가 Transform을 RectTransform으로 교체(기존 것 파괴)하므로
            // 루트 캐싱/위치 설정은 반드시 캔버스 추가 이후에 해야 한다 (CustomerStatusUI와 동일 규약)
            _labelTransform = canvasRect;
            _labelTransform.localPosition = Vector3.up * _labelHeight;
            canvasRect.sizeDelta = new Vector2(100f, 60f);
            canvasRect.localScale = Vector3.one * 0.008f; // 배지 높이 44px ≈ 0.35m

            // 배지: 라운드 모서리 반투명 배경 (9-슬라이스로 폭이 늘어나도 모서리 유지)
            var badgeObject = new GameObject("Badge");
            _badgeRect = badgeObject.AddComponent<RectTransform>();
            _badgeRect.SetParent(canvasRect, false);
            _badgeRect.sizeDelta = new Vector2(44f, 44f);
            _badgeImage = badgeObject.AddComponent<Image>();
            _badgeImage.sprite = GetBadgeSprite();
            _badgeImage.type = Image.Type.Sliced;
            _badgeImage.color = _badgeColor;

            // 숫자: 배지 중앙의 흰색 볼드 텍스트 (손님 번호표와 동일 폰트/스타일)
            var numberObject = new GameObject("Number");
            RectTransform numberRect = numberObject.AddComponent<RectTransform>();
            numberRect.SetParent(_badgeRect, false);
            numberRect.sizeDelta = new Vector2(90f, 40f);
            _numberText = numberObject.AddComponent<Text>();
            _numberText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _numberText.fontSize = 26;
            _numberText.fontStyle = FontStyle.Bold;
            _numberText.color = Color.white;
            _numberText.alignment = TextAnchor.MiddleCenter;
            _numberText.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        /// <summary>
        /// 배지 내용/표시 여부를 갱신하고 카메라와 같은 방향을 보는 빌보드 처리한다.
        /// 표시 조건: (편집 중 또는 번호 있음) + 잠기지 않음 + 카메라가 주방 영역 안.
        /// 배지 폭은 글자 수에 맞춰 늘어나고, 편집 중에는 푸른 톤으로 바뀐다.
        /// </summary>
        private void RefreshLabel()
        {
            if (_numberText == null)
            {
                return;
            }

            bool visible = (_isEditing || Number != NUMBER_NONE) && !IsLocked &&
                _camera != null && KitchenZone.Contains(_camera.transform.position);
            _labelTransform.gameObject.SetActive(visible);
            if (!visible)
            {
                return;
            }

            // 편집 중에는 입력한 숫자만 보여준다 — 미입력 상태면 기존 번호를 유지 표시
            // (편집 중 여부는 배지의 푸른 톤으로 구분한다)
            _numberText.text = _isEditing && _editBuffer.Length > 0
                ? _editBuffer
                : (Number != NUMBER_NONE ? Number.ToString() : "");
            _badgeImage.color = _isEditing ? _badgeEditingColor : _badgeColor;

            // 글자 수에 맞춰 배지 폭 조절 (한 자리는 정사각, 길어지면 캡슐형으로)
            _badgeRect.sizeDelta = new Vector2(Mathf.Max(44f, _numberText.preferredWidth + 24f), 44f);

            // 카메라와 같은 방향을 바라보는 빌보드 (손님 번호표와 동일 규약)
            _labelTransform.rotation = _camera.transform.rotation;
        }

        /// <summary>
        /// 라운드 모서리 사각 배지 스프라이트를 절차 생성한다 (SDF 방식, 9-슬라이스 보더 포함).
        /// CustomerStatusUI의 절차 생성 스프라이트와 같은 규약 — 모든 트레이가 공유한다.
        /// </summary>
        private static Sprite GetBadgeSprite()
        {
            if (_badgeSprite != null)
            {
                return _badgeSprite;
            }

            const int SIZE = 64;
            const float CORNER_RADIUS = 18f;
            const float SOFT_EDGE = 1.5f; // 가장자리 안티에일리어싱 폭(px)

            var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
            var pixels = new Color[SIZE * SIZE];
            float half = SIZE * 0.5f;

            for (int y = 0; y < SIZE; y++)
            {
                for (int x = 0; x < SIZE; x++)
                {
                    // 라운드 사각형 SDF: 모서리 반지름만큼 줄인 사각형까지의 거리 - 반지름
                    float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - CORNER_RADIUS - SOFT_EDGE), 0f);
                    float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - CORNER_RADIUS - SOFT_EDGE), 0f);
                    float distance = Mathf.Sqrt(dx * dx + dy * dy) - CORNER_RADIUS;

                    Color color = Color.white;
                    color.a = Mathf.Clamp01(-distance / SOFT_EDGE);
                    pixels[y * SIZE + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            // 9-슬라이스 보더: 모서리 영역을 고정해 배지 폭이 늘어나도 라운드가 뭉개지지 않게 한다
            _badgeSprite = Sprite.Create(texture, new Rect(0f, 0f, SIZE, SIZE), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, new Vector4(24f, 24f, 24f, 24f));
            return _badgeSprite;
        }

        // ─────────────────────── 조준/거리 판정 (스테이션 공통 규약) ───────────────────────

        /// <summary>화면 중앙 레이가 이 트레이(또는 그 위 음식)에 닿는지 판정한다.</summary>
        private bool IsAimedAt()
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.IsChildOf(transform);
        }

        /// <summary>플레이어가 트레이의 상호작용 범위(수평) 안에 있는지 판정한다.</summary>
        private bool IsPlayerInRange()
        {
            return IsPlayerWithin(_interactRange);
        }

        /// <summary>플레이어가 지정 반경(수평) 안에 있는지 판정한다.</summary>
        private bool IsPlayerWithin(float range)
        {
            Vector3 delta = _itemPickup.transform.position - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= range * range;
        }
    }
}
