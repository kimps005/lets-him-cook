using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 진열대의 재료통 한 칸 (김밥천국식 재료 보관 방식).
    /// 통마다 담을 수 있는 재료 1종이 지정되어 있으며, 재료를 손에 들고 통을 조준해 F를 누르면
    /// 통에 채워지고(수량 +1), 빈손으로 조준해 F를 누르면 하나 꺼내 손에 들려준다(수량 -1).
    /// 수량은 통 위에 실제 재료 모형이 쌓이는 것으로 시각화된다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작해
    /// "꺼내자마자 같은 프레임에 다시 처리되는" 이중 처리를 방지한다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(BoxCollider))]
    public class IngredientBin : MonoBehaviour
    {
        [Header("재료통 설정")]
        [Tooltip("이 접두사로 시작하는 이름의 아이템만 통에 넣을 수 있다")]
        [SerializeField] private string _acceptedNamePrefix;

        [Tooltip("꺼낼 때 생성하고 재고 시각화에 사용할 프리팹")]
        [SerializeField] private GameObject _itemPrefab;

        [Tooltip("꺼낸 아이템의 이름 (비워두면 접두사를 그대로 사용) — 다시 넣기가 가능하도록 접두사와 일치해야 한다")]
        [SerializeField] private string _dispensedItemName;

        [SerializeField] private int _maxCount = 10;
        [SerializeField] private int _initialCount = 0;

        [Header("라벨 설정")]
        [Tooltip("칸 앞뒤에 표시할 재료 이름 (예: 썰린 치즈)")]
        [SerializeField] private string _displayName;
        [SerializeField] private float _labelCharacterSize = 0.014f;

        // 재고 모형을 쌓기 시작할 지점의 로컬 오프셋 — 칸 뒤쪽(조립대 방향, -z) 끝.
        // 조립 동선이 진열대 뒤편에 있으므로 꺼내기 쉽도록 뒤에서부터 배치한다.
        private static readonly Vector3 STOCK_LOCAL_OFFSET = new Vector3(0f, 0f, -1.1f);

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(TakeFrom/InsertFrom)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera;
        private Collider _aimCollider;

        // 재고 시각화 모형 리스트 — 리스트 길이가 곧 현재 수량이며, 순서가 곧 쌓인 순서다
        private readonly List<GameObject> _stockVisuals = new List<GameObject>();

        /// <summary>현재 통에 담긴 재료 수량.</summary>
        public int Count => _stockVisuals.Count;

        /// <summary>통의 최대 수용량. 신청 UI가 수량 상한으로 사용한다.</summary>
        public int MaxCount => _maxCount;

        /// <summary>재료 표시 이름. 신청 UI가 항목명으로 사용한다.</summary>
        public string DisplayName => _displayName;

        /// <summary>
        /// 재고를 지정 수만큼 입고한다 (택배 배달 등 외부 공급 전용).
        /// 최대치를 넘는 초과분은 버려지며, 실제 입고된 수를 반환한다.
        /// </summary>
        public int AddStock(int count)
        {
            int space = _maxCount - _stockVisuals.Count;
            int added = Mathf.Clamp(count, 0, space);
            for (int i = 0; i < added; i++)
            {
                AddStockVisual();
            }
            return added;
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
            _aimCollider = GetComponent<BoxCollider>();

            // 방어적 검증: 필수 설정이 없으면 통이 동작할 수 없다
            if (string.IsNullOrEmpty(_acceptedNamePrefix) || _itemPrefab == null)
            {
                Debug.LogWarning("[IngredientBin] 접두사/프리팹 설정이 비어 있어 비활성화합니다.", this);
                enabled = false;
                return;
            }

            // 씬에 저장돼 버린 이전 세션의 재고 모형 잔여물을 정리한다 (수량과 시각을 항상 일치시키기 위함)
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Destroy(transform.GetChild(i).gameObject);
            }

            CreateLabels();

            for (int i = 0; i < Mathf.Min(_initialCount, _maxCount); i++)
            {
                AddStockVisual();
            }
        }

        /// <summary>칸 앞뒤 양면에 재료 이름 라벨을 만든다. 어떤 칸에 무엇이 들어가는지 표시.</summary>
        private void CreateLabels()
        {
            if (string.IsNullOrEmpty(_displayName))
            {
                return;
            }

            // 손님 쪽(+z)과 조립대 쪽(-z) 각각 하나씩 — 뒤편 조립 동선에서도 읽을 수 있게 한다
            CreateLabel("Label_Front", new Vector3(0f, 0.35f, 0.38f), Quaternion.Euler(35f, 180f, 0f));
            CreateLabel("Label_Back", new Vector3(0f, 0.35f, -1.38f), Quaternion.Euler(35f, 0f, 0f));
        }

        /// <summary>지정한 위치/방향으로 재료 이름 TextMesh 라벨 하나를 생성한다.</summary>
        private void CreateLabel(string objectName, Vector3 localPosition, Quaternion localRotation)
        {
            var labelObject = new GameObject(objectName);
            labelObject.transform.SetParent(transform, false);
            labelObject.transform.localPosition = localPosition;
            labelObject.transform.localRotation = localRotation; // 보는 시선을 향해 기울임

            var textMesh = labelObject.AddComponent<TextMesh>();
            textMesh.text = _displayName;
            textMesh.characterSize = _labelCharacterSize;
            textMesh.fontSize = 64;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.color = Color.white;

            // 한글 표시를 위해 OS 폰트(맑은 고딕) 사용 — 실패 시 기본 폰트로 폴백
            Font koreanFont = Font.CreateDynamicFontFromOSFont("Malgun Gothic", 64);
            if (koreanFont != null)
            {
                textMesh.font = koreanFont;
                labelObject.GetComponent<MeshRenderer>().material = koreanFont.material;
            }
        }

        private void Update()
        {
            if (_itemPickup == null || !Input.GetKeyDown(_interactKey))
            {
                return;
            }

            // 화면 중앙 에임이 이 통을 조준 중이고, 조준 지점이 플레이어와 충분히 가까울 때만 반응한다.
            // 거리 기준을 통 피벗이 아닌 조준 지점으로 잡아, 칸이 깊어도 앞/뒤 어느 쪽에서든 상호작용된다.
            if (!IsAimedAt(out Vector3 aimPoint))
            {
                return;
            }

            Vector3 toPlayer = _itemPickup.transform.position - aimPoint;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _interactRange * _interactRange)
            {
                return;
            }

            // 로직 본문은 AI와 같은 공용 함수를 호출한다 — F는 조준으로 대상을 정한 뒤 위임만 한다
            if (_playerActor.IsHoldingItem)
            {
                InsertFrom(_playerActor);
            }
            else
            {
                TakeFrom(_playerActor);
            }
        }

        /// <summary>
        /// 화면 중앙 레이가 이 통의 콜라이더에 먼저 닿는지 판정한다 (이웃 통과의 구분).
        /// 닿았으면 조준 지점을 함께 돌려줘 거리 판정의 기준으로 쓴다.
        /// </summary>
        private bool IsAimedAt(out Vector3 aimPoint)
        {
            aimPoint = Vector3.zero;
            if (_camera == null || _aimCollider == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider == _aimCollider)
            {
                aimPoint = hit.point;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 행위자가 손에 든 아이템이 이 통의 재료이면 낱개 수만큼 통에 채운다 — F키/AI 공용 진입점.
        /// 묶음(썰린 재료 여러 장)은 남은 공간만큼 부분 수납되고, 넘치는 조각은 손에 남는다.
        /// 실패 사유: hand_empty / bin_full / wrong_item.
        /// </summary>
        public ActionResult InsertFrom(Actor actor)
        {
            if (!actor.IsHoldingItem)
            {
                return ActionResult.Fail(ActionResult.REASON_HAND_EMPTY);
            }

            int space = _maxCount - _stockVisuals.Count;
            if (space <= 0)
            {
                return ActionResult.Fail(ActionResult.REASON_BIN_FULL, "최대 " + _maxCount + "개");
            }

            PickupableItem held = actor.HeldItem;
            if (!held.name.StartsWith(_acceptedNamePrefix))
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    "이 통의 재료(" + _displayName + ")가 아님: " + held.name);
            }

            int insertCount = Mathf.Min(space, held.UnitCount);
            for (int i = 0; i < insertCount; i++)
            {
                AddStockVisual();
            }

            // 낱개 소모 — 전부 소모됐으면 실물 자체를 정리한다 (통은 "종류+수량"만 저장)
            if (held.ConsumeUnits(insertCount) == 0)
            {
                PickupableItem item = actor.TakeHeldItem();
                Destroy(item.gameObject);
            }

            return ActionResult.Ok(_displayName + " " + insertCount + "개 수납 (재고 " + Count + "/" + _maxCount + ")", transform);
        }

        /// <summary>
        /// 통에서 재료를 하나 꺼내 실물 아이템으로 만들어 행위자 손에 들려준다 — F키/AI 공용 진입점.
        /// 실패 사유: bin_empty / hands_full(손·인벤토리 가득).
        /// </summary>
        public ActionResult TakeFrom(Actor actor)
        {
            if (_stockVisuals.Count == 0)
            {
                return ActionResult.Fail(ActionResult.REASON_BIN_EMPTY, _displayName + " 재고 없음");
            }

            GameObject item = Instantiate(_itemPrefab, transform.position + Vector3.up * 0.5f, Quaternion.identity);
            item.name = string.IsNullOrEmpty(_dispensedItemName) ? _acceptedNamePrefix : _dispensedItemName;

            // 내려놓기/쌓기 시 조준 대상이 될 수 있도록 콜라이더를 보장한다
            if (item.GetComponentInChildren<Collider>() == null)
            {
                foreach (MeshFilter meshFilter in item.GetComponentsInChildren<MeshFilter>())
                {
                    meshFilter.gameObject.AddComponent<MeshCollider>();
                }
            }

            PickupableItem pickupable = item.GetComponent<PickupableItem>();
            if (pickupable == null)
            {
                pickupable = item.AddComponent<PickupableItem>();
            }
            pickupable.IsStackable = true;        // 같은 종류끼리 쌓기 허용 (가공 산출물과 동일 규약)
            pickupable.OriginReturnEnabled = false; // 생성 지점(통 위)으로의 "되돌려놓기"는 통 넣기와 충돌하므로 차단

            if (!actor.TryReceiveItem(pickupable))
            {
                Destroy(item); // 손(인벤토리)이 가득 차면 꺼내지 않는다 (재고 유지)
                return ActionResult.Fail(ActionResult.REASON_HANDS_FULL);
            }

            RemoveTopStockVisual();
            return ActionResult.Ok(item.name + " 꺼냄 (재고 " + Count + "/" + _maxCount + ")", transform);
        }

        /// <summary>재고 모형 하나를 스택 맨 위에 추가한다. (콜라이더 제거 — 에임 레이는 통 콜라이더가 받는다)</summary>
        private void AddStockVisual()
        {
            // 재고는 칸의 뒤쪽 끝(조립대 방향)에 쌓는다 — 뒤편에서 조립하며 꺼내기 쉽게
            Vector3 anchor = transform.TransformPoint(STOCK_LOCAL_OFFSET);

            // 새 모형의 바닥이 현재 스택 꼭대기(비었으면 통 바닥)에 오도록 배치한다
            float baseY = transform.position.y;
            if (_stockVisuals.Count > 0)
            {
                Renderer topRenderer = _stockVisuals[_stockVisuals.Count - 1].GetComponentInChildren<Renderer>();
                if (topRenderer != null)
                {
                    baseY = topRenderer.bounds.max.y;
                }
            }

            GameObject visual = Instantiate(_itemPrefab, new Vector3(anchor.x, baseY, anchor.z), Quaternion.identity, transform);
            foreach (Collider visualCollider in visual.GetComponentsInChildren<Collider>())
            {
                Destroy(visualCollider);
            }

            Renderer visualRenderer = visual.GetComponentInChildren<Renderer>();
            if (visualRenderer != null)
            {
                // 프리팹 피벗이 모서리에 있어도 모형의 바운드 중심이 칸 중앙에 오도록 수평 정렬한다
                Vector3 boundsOffset = visualRenderer.bounds.center - visual.transform.position;
                visual.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                visual.transform.position += Vector3.up * (baseY + 0.002f - visualRenderer.bounds.min.y);
            }

            _stockVisuals.Add(visual);
        }

        /// <summary>스택 맨 위의 재고 모형 하나를 제거한다.</summary>
        private void RemoveTopStockVisual()
        {
            GameObject top = _stockVisuals[_stockVisuals.Count - 1];
            _stockVisuals.RemoveAt(_stockVisuals.Count - 1);
            Destroy(top);
        }
    }
}
