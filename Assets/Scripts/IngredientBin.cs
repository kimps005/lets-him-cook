using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 진열대의 재료통 한 칸 (김밥천국식 재료 보관 방식).
    /// 통마다 담을 수 있는 재료 1종이 지정되어 있으며, 재료를 손에 들고 통을 조준해 F를 누르면
    /// 통에 채워지고(수량 +1), 빈손으로 조준해 F를 누르면 하나 꺼내 손에 들려준다(수량 -1).
    /// 수량은 통 위에 실제 재료 모형이 쌓이는 것으로 시각화된다 — 항상 첫째 줄(조립대 쪽)부터
    /// 개수/높이 한도까지 채우고 다음 줄(최대 4줄)로 넘어가며, 꺼낼 땐 앞줄 위에서부터 꺼내고
    /// 앞줄이 다 비면 뒤 줄들을 앞으로 당겨온다. 모든 줄이 차도 최대 수량(_maxCount)까지는
    /// 시각화 없이 수량으로만 수납된다 (키 큰 재료 대응).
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

        [Tooltip("진열대(유리) 높이 — 이 높이를 넘길 것 같으면 다음 줄로, 모든 줄이 차면 시각화 없이 수량으로만 수납 (실측: 판 1.51 → 유리 최고점 2.49)")]
        [SerializeField] private float _maxStackHeight = 0.85f;

        [Tooltip("한 줄에 쌓을 최대 개수 — 이 개수가 차면 다음 줄로 넘어간다 (높이 한도와 함께 적용)")]
        [SerializeField] private int _maxStackPerRow = 25;

        [Header("라벨 설정")]
        [Tooltip("칸 앞뒤에 표시할 재료 이름 (예: 썰린 치즈)")]
        [SerializeField] private string _displayName;
        [SerializeField] private float _labelCharacterSize = 0.014f;

        [Tooltip("이 재료가 해금되는 일차 — 해금 전에는 라벨이 ???로 표시된다 (1 = 처음부터 공개)")]
        [SerializeField] private int _unlockDay = 1;

        // 재고 모형을 쌓는 줄들의 로컬 오프셋 — 조립 동선이 진열대 뒤편(-z)에 있으므로
        // 꺼내기 쉬운 -z 끝이 첫째 줄(앞줄)이고, 손님 쪽(+z)으로 차례로 밀려 쌓인다.
        // (칸 콜라이더 로컬 z 범위 -1.3~+0.3 안에서 0.3 간격 — 넷째 줄까지 진열)
        private static readonly Vector3[] ROW_LOCAL_OFFSETS =
        {
            new Vector3(0f, 0f, -1.1f),
            new Vector3(0f, 0f, -0.8f),
            new Vector3(0f, 0f, -0.5f),
            new Vector3(0f, 0f, -0.2f),
        };

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 3f;
        [SerializeField] private float _aimRayDistance = 8f;

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(TakeFrom/InsertFrom)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera;
        private Collider _aimCollider;
        private readonly List<TextMesh> _labels = new List<TextMesh>(); // 해금 일차가 바뀔 때 ??? ↔ 재료명 갱신용

        // 재고 시각화 모형 — 줄(ROW_LOCAL_OFFSETS와 1:1)마다 하나의 스택. 각 리스트의 순서가 쌓인 순서다
        private readonly List<GameObject>[] _rows =
        {
            new List<GameObject>(),
            new List<GameObject>(),
            new List<GameObject>(),
            new List<GameObject>(),
        };

        // 모든 줄이 진열대 높이까지 찬 뒤 시각화 없이 수량으로만 수납된 초과 재고 —
        // 키가 큰 재료(번 등)도 최대 수량(_maxCount)까지 수납되게 한다. 꺼낼 때 이 수부터 소진된다.
        private int _overflowCount;

        /// <summary>현재 통에 담긴 재료 수량 (시각화된 줄들 + 초과 수납분).</summary>
        public int Count
        {
            get
            {
                int count = _overflowCount;
                foreach (List<GameObject> row in _rows)
                {
                    count += row.Count;
                }
                return count;
            }
        }

        /// <summary>통의 최대 수용량. 신청 UI가 수량 상한으로 사용한다.</summary>
        public int MaxCount => _maxCount;

        /// <summary>재료 표시 이름. 로그/실패 사유 표기에 사용한다.</summary>
        public string DisplayName => _displayName;

        /// <summary>
        /// 재고를 지정 수만큼 입고한다 (외부 공급 전용).
        /// 최대치(_maxCount)를 넘는 초과분은 버려지며, 실제 입고된 수를 반환한다.
        /// 진열대 높이를 넘는 분량은 시각화 없이 수량으로만 수납된다.
        /// </summary>
        public int AddStock(int count)
        {
            int space = Mathf.Clamp(count, 0, _maxCount - Count);
            for (int i = 0; i < space; i++)
            {
                if (!TryAddStockVisual())
                {
                    _overflowCount++; // 모든 줄이 진열대 높이까지 찼다 — 수량으로만 수납
                }
            }
            return space;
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

            // 해금 일차형 재료(_unlockDay > 1)는 날이 넘어갈 때 ??? → 재료명으로 라벨을 갱신한다
            if (_unlockDay > 1 && Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.DayStarted += RefreshLabels;
            }

            for (int i = 0; i < Mathf.Min(_initialCount, _maxCount); i++)
            {
                if (!TryAddStockVisual())
                {
                    _overflowCount++; // 초기 재고도 진열대 높이를 넘는 만큼은 수량으로만 수납
                }
            }
        }

        private void OnDestroy()
        {
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.DayStarted -= RefreshLabels;
            }
        }

        /// <summary>현재 일차 기준 라벨에 표시할 이름 — 해금 전에는 ???로 가려 궁금증을 유도한다 (레시피 북과 동일 연출).</summary>
        private string GetLabelText()
        {
            bool locked = _unlockDay > 1 &&
                          Gameplay.TimeManager.Instance != null &&
                          Gameplay.TimeManager.Instance.Day < _unlockDay;
            return locked ? "???" : _displayName;
        }

        /// <summary>일차가 바뀌면(DayStarted) 라벨을 현재 해금 상태에 맞게 다시 쓴다.</summary>
        private void RefreshLabels()
        {
            foreach (TextMesh label in _labels)
            {
                if (label != null)
                {
                    label.text = GetLabelText();
                }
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
            textMesh.text = GetLabelText();
            _labels.Add(textMesh);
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
            // 레시피 북이 펼쳐진 동안에는 F 상호작용을 받지 않는다
            if (_itemPickup == null || !Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Gameplay.RecipeBookUI.IsBookOpen)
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

            int space = _maxCount - Count;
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

            // 수량 상한 안에서 수납한다 — 첫째 줄부터 순서대로 채우고,
            // 모든 줄이 한도를 넘는 분량은 시각화 없이 수량으로만 쌓인다
            int insertCount = Mathf.Min(space, held.UnitCount);
            for (int i = 0; i < insertCount; i++)
            {
                if (!TryAddStockVisual())
                {
                    _overflowCount++;
                }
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
        /// 쥐 도둑질 전용: 재고 1개를 조용히 차감한다 (실물 아이템 생성 없음).
        /// 성공 여부를 반환하며, 빈 통이면 아무 일도 하지 않는다.
        /// </summary>
        public bool StealOne()
        {
            if (Count == 0)
            {
                return false;
            }
            RemoveTopStockVisual();
            return true;
        }

        /// <summary>
        /// 통에서 재료를 하나 꺼내 실물 아이템으로 만들어 행위자 손에 들려준다 — F키/AI 공용 진입점.
        /// 실패 사유: bin_empty / hands_full(손·인벤토리 가득).
        /// </summary>
        public ActionResult TakeFrom(Actor actor)
        {
            if (Count == 0)
            {
                return ActionResult.Fail(ActionResult.REASON_BIN_EMPTY, _displayName + " 재고 없음");
            }

            PickupableItem pickupable = CreateItemInstance(transform.position + Vector3.up * 0.5f);

            if (!actor.TryReceiveItem(pickupable))
            {
                Destroy(pickupable.gameObject); // 손(인벤토리)이 가득 차면 꺼내지 않는다 (재고 유지)
                return ActionResult.Fail(ActionResult.REASON_HANDS_FULL);
            }

            RemoveTopStockVisual();
            return ActionResult.Ok(pickupable.name + " 꺼냄 (재고 " + Count + "/" + _maxCount + ")", transform);
        }

        /// <summary>맞은 쥐가 훔친 재료를 바닥에 떨구는 용도 — 실물 아이템을 지정 위치에 생성해 반환한다.</summary>
        public PickupableItem CreateLootItem(Vector3 position)
        {
            return CreateItemInstance(position);
        }

        /// <summary>
        /// 이 통의 재료 실물 아이템을 지정 위치에 생성한다 — 꺼내기(TakeFrom)와
        /// 쥐 장물 드랍(CreateLootItem)이 공유하는 생성 규약.
        /// </summary>
        private PickupableItem CreateItemInstance(Vector3 position)
        {
            GameObject item = Instantiate(_itemPrefab, position, Quaternion.identity);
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
            return pickupable;
        }

        /// <summary>
        /// 재고 모형 하나를 추가한다 — 항상 첫째 줄(조립대 쪽, ROW_LOCAL_OFFSETS[0])부터 채우고,
        /// 그 줄이 개수/높이 한도에 닿으면 그때 다음 줄로 넘어간다. 한 줄이 다 차야 다음 줄이 쌓인다.
        /// 모든 줄이 한도까지 찼으면 실패(false)를 반환한다.
        /// </summary>
        private bool TryAddStockVisual()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                if (!RowHasHeightRoom(_rows[i]))
                {
                    continue; // 이 줄은 한도에 닿았다 — 다음 줄로
                }

                float baseY = _rows[i].Count > 0 ? GetRowTopY(_rows[i]) : transform.position.y;
                _rows[i].Add(CreateStockVisual(transform.TransformPoint(ROW_LOCAL_OFFSETS[i]), baseY));
                return true;
            }
            return false; // 모든 줄이 한도까지 찼다
        }

        /// <summary>이 줄에 하나를 더 쌓을 수 있는지 판정한다 — 줄당 개수 한도와 진열대 높이 한도를 함께 본다.</summary>
        private bool RowHasHeightRoom(List<GameObject> row)
        {
            if (row.Count >= Mathf.Max(1, _maxStackPerRow))
            {
                return false; // 줄당 개수 한도 — 얇은 재료도 여기서 다음 줄로 넘어간다
            }
            return row.Count == 0 ||
                   GetRowTopY(row) + GetTopItemHeight(row) <= transform.position.y + _maxStackHeight;
        }

        /// <summary>지정 앵커 자리의 스택 꼭대기(baseY) 위에 재고 모형 하나를 생성한다. (콜라이더 제거 — 에임 레이는 통 콜라이더가 받는다)</summary>
        private GameObject CreateStockVisual(Vector3 anchor, float baseY)
        {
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

            return visual;
        }

        /// <summary>줄의 현재 꼭대기 높이(월드 y). 비었거나 렌더러가 없으면 통 바닥 높이.</summary>
        private float GetRowTopY(List<GameObject> row)
        {
            if (row.Count > 0)
            {
                Renderer topRenderer = row[row.Count - 1].GetComponentInChildren<Renderer>();
                if (topRenderer != null)
                {
                    return topRenderer.bounds.max.y;
                }
            }
            return transform.position.y;
        }

        /// <summary>줄 맨 위 모형의 높이 — 다음 개를 쌓았을 때의 높이 예측에 쓴다.</summary>
        private float GetTopItemHeight(List<GameObject> row)
        {
            Renderer topRenderer = row[row.Count - 1].GetComponentInChildren<Renderer>();
            return topRenderer != null ? topRenderer.bounds.size.y : 0.1f;
        }

        /// <summary>
        /// 재고 모형 하나를 제거한다 — 앞줄(첫째 줄)의 맨 위부터 꺼내고,
        /// 앞줄이 다 비면 뒤 줄들을 한 줄씩 앞으로 당겨온다.
        /// </summary>
        private void RemoveTopStockVisual()
        {
            // 시각화 없이 수납된 초과 재고부터 소진한다 — 보이는 줄 스택은 그대로 유지된다
            if (_overflowCount > 0)
            {
                _overflowCount--;
                return;
            }

            for (int i = 0; i < _rows.Length; i++)
            {
                if (_rows[i].Count == 0)
                {
                    continue;
                }

                GameObject top = _rows[i][_rows[i].Count - 1];
                _rows[i].RemoveAt(_rows[i].Count - 1);
                Destroy(top);
                break;
            }

            CompactRows();
        }

        /// <summary>앞쪽에 빈 줄이 생기면 뒤 줄들을 순서를 유지한 채 한 줄씩 앞으로 당겨온다.</summary>
        private void CompactRows()
        {
            for (int front = 0; front < _rows.Length - 1; front++)
            {
                if (_rows[front].Count > 0)
                {
                    continue;
                }

                // 뒤에서 첫 번째로 재고가 남아 있는 줄을 이 자리로 옮긴다
                for (int back = front + 1; back < _rows.Length; back++)
                {
                    if (_rows[back].Count > 0)
                    {
                        MoveRowForward(back, front);
                        break;
                    }
                }
            }
        }

        /// <summary>한 줄의 재고 전체를 앞쪽 줄 자리로 옮겨 아래에서부터 다시 쌓는다.</summary>
        private void MoveRowForward(int fromIndex, int toIndex)
        {
            Vector3 anchor = transform.TransformPoint(ROW_LOCAL_OFFSETS[toIndex]);
            float baseY = transform.position.y;
            foreach (GameObject visual in _rows[fromIndex])
            {
                Renderer visualRenderer = visual.GetComponentInChildren<Renderer>();
                if (visualRenderer != null)
                {
                    Vector3 boundsOffset = visualRenderer.bounds.center - visual.transform.position;
                    visual.transform.position = new Vector3(
                        anchor.x - boundsOffset.x, visual.transform.position.y, anchor.z - boundsOffset.z);
                    visual.transform.position += Vector3.up * (baseY + 0.002f - visualRenderer.bounds.min.y);
                    baseY = visualRenderer.bounds.max.y; // 이동 직후의 바운드 기준으로 다음 개의 바닥을 잡는다
                }
                else
                {
                    visual.transform.position = new Vector3(anchor.x, baseY, anchor.z);
                }
                _rows[toIndex].Add(visual);
            }
            _rows[fromIndex].Clear();
        }
    }
}
