using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Scripts
{
    /// <summary>
    /// 재료 가공대 상호작용 (도마 썰기, 그릴 굽기, 튀김기, 히터 포장 등 공용).
    /// 가공 가능한 재료를 손에 들고 가공대 근처에서 상호작용 키(F)를 누르면 가공대 위에 올려놓는다.
    /// 동시에 여러 개(_capacity)를 올려 병렬로 가공할 수 있으며, 슬롯별 배치 지점(_slotAnchors)을 지정한다.
    /// - 기본(홀드) 모드: 키를 계속 꾹 누르고 있으면 일정 시간 후 가공 완료 (도마)
    /// - 자동 모드(_autoProcess): 올려놓기만 하면 연출과 함께 자동으로 진행되어 완료 (그릴/튀김기)
    /// - 재입력 모드(_processOnPress): 올린 뒤 빈손으로 F를 다시 누르면 가장 먼저 올린 것부터 즉시 완료 (히터 포장)
    /// 가공이 끝나면 원물이 결과 프리팹(썰린/구운 재료)으로 교체되고, 결과물은 다시 주울 수 있다.
    /// </summary>
    public class IngredientProcessor : MonoBehaviour
    {
        /// <summary>원물 이름 접두사와 가공 결과 프리팹의 매핑 한 쌍.</summary>
        [System.Serializable]
        public struct Recipe
        {
            [Tooltip("손에 든 아이템 이름이 이 접두사로 시작하면 가공할 수 있다 (예: cheese, onion)")]
            public string sourceNamePrefix;

            [Tooltip("가공 완료 시 가공대 위에 생성될 프리팹")]
            [FormerlySerializedAs("slicedPrefab")]
            public GameObject resultPrefab;

            [Tooltip("가공 1회당 산출 개수 (0 이하면 1개로 처리) — 여러 개면 가공대 위에 쌓여서 나온다")]
            public int resultCount;
        }

        /// <summary>가공 중인 재료 1건 — 실물, 진행 시간, 점유한 슬롯 번호를 함께 추적한다.</summary>
        private class ProcessingSlot
        {
            public PickupableItem item;
            public float timer;
            public int anchorIndex;
        }

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;

        [Tooltip("가공에 걸리는 시간(초) — 홀드 모드에서는 F를 누르고 있어야 하는 시간, 자동 모드에서는 올린 뒤 완료까지의 시간")]
        [FormerlySerializedAs("_cutHoldSeconds")]
        [SerializeField] private float _processHoldSeconds = 1.5f;

        [Tooltip("체크하면 F로 올려놓기만 해도 자동으로 가공이 진행된다 (그릴 등) — 끄면 F를 꾹 눌러야 한다 (도마 등)")]
        [SerializeField] private bool _autoProcess;

        [Tooltip("체크하면 자동/홀드 진행 없이, 올린 뒤 빈손으로 F를 다시 누를 때 가장 오래된 것부터 즉시 가공된다 (히터 포장 등)")]
        [SerializeField] private bool _processOnPress;

        [Header("배치 설정")]
        [Tooltip("동시에 올려 가공할 수 있는 최대 개수")]
        [SerializeField] private int _capacity = 1;

        [Tooltip("재료가 놓일 가공대 위 지점 (비워두면 가공대 자신의 위치 + 위로 0.05m)")]
        [SerializeField] private Transform _itemAnchor;

        [Tooltip("슬롯별 재료 배치 지점 — 개수가 용량보다 적으면 첫 지점을 공유한다 (비워두면 기본 지점 사용)")]
        [SerializeField] private Transform[] _slotAnchors;

        [Tooltip("가공 결과물이 놓일 지점 (비워두면 재료 지점과 동일) — 히터처럼 투입/산출 위치를 나눌 때 사용")]
        [SerializeField] private Transform _resultAnchor;

        [Tooltip("결과물 배치 지점들 — 여러 개면 완료 순서대로 돌아가며 사용한다 (비워두면 단일 결과 지점 사용)")]
        [SerializeField] private Transform[] _resultAnchors;

        [Header("가공 레시피")]
        [FormerlySerializedAs("_cuttables")]
        [SerializeField] private Recipe[] _recipes;

        [Tooltip("결과물 이름 앞에 붙일 접두사 (예: Sliced_, Cooked_) — 원물 매핑과의 재매칭 방지")]
        [SerializeField] private string _resultNamePrefix = "Processed_";

        [Header("가공 중 연출")]
        [SerializeField] private float _shakeAngle = 8f;
        [SerializeField] private float _shakeSpeed = 40f;

        private Player_ItemPickup _itemPickup;
        private readonly List<ProcessingSlot> _slots = new List<ProcessingSlot>(); // 올린 순서 유지 (FIFO)
        private int _resultCursor; // 결과 지점 순환 인덱스

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();

            // 방어적 검증: 레시피가 비어 있으면 가공대가 아무 일도 할 수 없으므로 경고 후 비활성화한다
            if (_recipes == null || _recipes.Length == 0)
            {
                Debug.LogWarning("[IngredientProcessor] 가공 레시피가 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (_itemPickup == null)
            {
                return;
            }

            // 자동 모드: 올려진 재료는 플레이어 위치/키 입력과 무관하게 계속 가공된다 (그릴에 올려두고 자리를 떠도 구워짐)
            if (_autoProcess)
            {
                AdvanceAllSlots();
            }

            // 플레이어가 가공대에서 멀어지면 가공 진행도를 리셋한다 (홀드 모드) / 상호작용도 불가
            Vector3 toPlayer = _itemPickup.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _interactRange * _interactRange)
            {
                if (!_autoProcess)
                {
                    ResetProcessing();
                }
                return;
            }

            // F를 누른 순간: 손에 든 가공 가능한 재료를 가공대 위에 올린다.
            // 재입력 모드에서는 올릴 것이 없을 때(빈손 등) 가장 오래된 재료를 즉시 가공한다.
            if (Input.GetKeyDown(_interactKey))
            {
                bool placed = TryPlaceIngredient();
                if (!placed && _processOnPress && _slots.Count > 0 && !IsAimingAtPickupable())
                {
                    FinishProcessing(_slots[0]);
                }
            }

            if (_autoProcess || _processOnPress)
            {
                return; // 자동/재입력 모드는 홀드 진행이 없다
            }

            // F를 꾹 누르는 동안: 가공 진행 (놓자마자 이어서 누르고 있으면 바로 가공 시작)
            if (_slots.Count > 0 && Input.GetKey(_interactKey))
            {
                AdvanceAllSlots();
            }
            else
            {
                ResetProcessing();
            }
        }

        /// <summary>올려진 모든 재료의 가공 시간을 진행시키고, 완료된 것부터 결과물로 교체한다.</summary>
        private void AdvanceAllSlots()
        {
            // 완료 시 리스트에서 제거되므로 역순으로 순회한다
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                ProcessingSlot slot = _slots[i];
                slot.timer += Time.deltaTime;
                PlayProcessingShake(slot);

                if (slot.timer >= _processHoldSeconds)
                {
                    FinishProcessing(slot);
                }
            }
        }

        /// <summary>
        /// 재입력 모드에서 F가 "완성된 결과물 줍기"와 겹치지 않도록,
        /// 플레이어가 지금 줍기 가능한 아이템을 조준 중이면 가공 트리거를 양보한다.
        /// </summary>
        private bool IsAimingAtPickupable()
        {
            return _itemPickup.CurrentPickupCandidate != null;
        }

        /// <summary>손에 든 아이템이 가공 가능한 재료이고 빈 슬롯이 있으면 가공대 위로 옮긴다. 올렸으면 true.</summary>
        private bool TryPlaceIngredient()
        {
            if (_slots.Count >= Mathf.Max(1, _capacity) || !_itemPickup.IsHoldingItem)
            {
                return false;
            }

            PickupableItem held = _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex);
            if (FindRecipe(held.name).resultPrefab == null)
            {
                return false; // 가공할 수 없는 아이템은 올리지 않는다
            }

            var slot = new ProcessingSlot
            {
                item = _itemPickup.TakeHeldItem(),
                timer = 0f,
                anchorIndex = FindFreeAnchorIndex(),
            };
            slot.item.transform.SetPositionAndRotation(GetSlotAnchorPosition(slot.anchorIndex), Quaternion.identity);
            AlignPlacedItemToSurface(slot);
            _slots.Add(slot);
            // 콜라이더는 줍기 시점에 꺼진 상태를 유지한다 — 에임 줍기 대상에서 제외되어
            // 가공용 F 홀드가 "다시 줍기"와 충돌하지 않는다.
            return true;
        }

        /// <summary>아직 어떤 재료도 점유하지 않은 슬롯 앵커 번호를 찾는다.</summary>
        private int FindFreeAnchorIndex()
        {
            int anchorCount = _slotAnchors != null && _slotAnchors.Length > 0 ? _slotAnchors.Length : 1;
            for (int index = 0; index < anchorCount; index++)
            {
                bool occupied = false;
                foreach (ProcessingSlot slot in _slots)
                {
                    if (slot.anchorIndex == index)
                    {
                        occupied = true;
                        break;
                    }
                }
                if (!occupied)
                {
                    return index;
                }
            }
            return 0; // 앵커가 용량보다 적으면 첫 지점을 공유한다
        }

        /// <summary>
        /// 프리팹 피벗이 메시 중심/모서리에 있어도 재료가 가공대 표면에 딱 붙도록,
        /// 렌더러 바운드 기준으로 수평 중심과 바닥 높이를 앵커에 맞춘다 (가공 결과 조각과 동일한 정렬 방식).
        /// </summary>
        private void AlignPlacedItemToSurface(ProcessingSlot slot)
        {
            Renderer itemRenderer = slot.item.GetComponentInChildren<Renderer>();
            if (itemRenderer == null)
            {
                return;
            }

            Vector3 anchor = GetSlotAnchorPosition(slot.anchorIndex);
            Bounds bounds = itemRenderer.bounds;
            slot.item.transform.position += new Vector3(
                anchor.x - bounds.center.x,
                anchor.y - bounds.min.y,
                anchor.z - bounds.center.z);
        }

        /// <summary>
        /// 가공 완료: 원물을 파괴하고 결과 조각들을 "하나의 묶음"으로 가공대 위에 쌓아 생성한다.
        /// 묶음은 F 한 번에 통째로 들리며(UnitCount = 조각 수), 재료통에 넣으면 조각 수만큼 채워진다.
        /// </summary>
        private void FinishProcessing(ProcessingSlot processingSlot)
        {
            Recipe recipe = FindRecipe(processingSlot.item.name);
            Destroy(processingSlot.item.gameObject);
            _slots.Remove(processingSlot);

            int count = Mathf.Max(1, recipe.resultCount);
            Vector3 resultAnchor = GetResultAnchorPosition(processingSlot.anchorIndex);

            // 묶음의 부모 오브젝트 — 이름이 재료통 허용 접두사와 매칭 규약의 기준이 된다
            GameObject bundle = new GameObject(_resultNamePrefix + recipe.resultPrefab.name);
            bundle.transform.position = resultAnchor;

            var unitVisuals = new System.Collections.Generic.List<GameObject>();
            float stackY = resultAnchor.y;

            for (int i = 0; i < count; i++)
            {
                GameObject piece = Instantiate(recipe.resultPrefab,
                    new Vector3(resultAnchor.x, stackY, resultAnchor.z), Quaternion.identity, bundle.transform);

                // 조준(에임 레이캐스트) 대상이 되도록 조각마다 콜라이더를 보장한다
                if (piece.GetComponentInChildren<Collider>() == null)
                {
                    foreach (MeshFilter meshFilter in piece.GetComponentsInChildren<MeshFilter>())
                    {
                        meshFilter.gameObject.AddComponent<MeshCollider>();
                    }
                }

                // 프리팹 피벗이 모서리에 있어도 조각의 바운드 중심이 가공대 앵커에 오도록 수평 정렬한다
                Renderer pieceRenderer = piece.GetComponentInChildren<Renderer>();
                if (pieceRenderer != null)
                {
                    Vector3 boundsOffset = pieceRenderer.bounds.center - piece.transform.position;
                    piece.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                    piece.transform.position += Vector3.up * (stackY + 0.002f - pieceRenderer.bounds.min.y);
                    stackY = pieceRenderer.bounds.max.y + 0.002f;
                }

                unitVisuals.Add(piece);
            }

            PickupableItem pickupable = bundle.AddComponent<PickupableItem>();
            pickupable.IsStackable = true;
            pickupable.SetAsBundle(unitVisuals);

            Debug.Log($"[IngredientProcessor] 가공 완료: {recipe.resultPrefab.name} x{count} (묶음)");
        }

        /// <summary>가공하는 동안 재료를 좌우로 흔들어 진행 중임을 보여준다.</summary>
        private void PlayProcessingShake(ProcessingSlot slot)
        {
            float wobble = Mathf.Sin(Time.time * _shakeSpeed) * _shakeAngle;
            slot.item.transform.rotation = Quaternion.Euler(0f, wobble, 0f);
        }

        /// <summary>가공 진행도를 리셋하고, 가공대 위 재료가 있으면 자세를 바로잡는다.</summary>
        private void ResetProcessing()
        {
            foreach (ProcessingSlot slot in _slots)
            {
                slot.timer = 0f;
                slot.item.transform.rotation = Quaternion.identity;
            }
        }

        /// <summary>아이템 이름 접두사로 가공 레시피를 찾는다. 가공할 수 없으면 resultPrefab이 null인 기본값.</summary>
        private Recipe FindRecipe(string itemName)
        {
            foreach (Recipe recipe in _recipes)
            {
                if (!string.IsNullOrEmpty(recipe.sourceNamePrefix) &&
                    itemName.StartsWith(recipe.sourceNamePrefix))
                {
                    return recipe;
                }
            }
            return default;
        }

        /// <summary>슬롯 번호에 해당하는 재료 배치 지점. 슬롯 앵커 배열이 없으면 기본 지점을 공유한다.</summary>
        private Vector3 GetSlotAnchorPosition(int anchorIndex)
        {
            if (_slotAnchors != null && _slotAnchors.Length > 0 &&
                anchorIndex < _slotAnchors.Length && _slotAnchors[anchorIndex] != null)
            {
                return _slotAnchors[anchorIndex].position;
            }
            return GetAnchorPosition();
        }

        private Vector3 GetAnchorPosition()
        {
            return _itemAnchor != null ? _itemAnchor.position : transform.position + Vector3.up * 0.05f;
        }

        /// <summary>
        /// 결과물 배치 지점. 결과 지점 배열이 있으면 완료 순서대로 돌아가며 사용하고(히터 앞 선반),
        /// 단일 결과 앵커가 있으면 그 지점을, 둘 다 없으면 "가공된 슬롯 자리"에 그대로 놓는다
        /// (튀긴 감자가 자기 바스켓에, 구운 패티가 굽던 자리에 남는 동작).
        /// </summary>
        private Vector3 GetResultAnchorPosition(int slotAnchorIndex)
        {
            if (_resultAnchors != null && _resultAnchors.Length > 0)
            {
                Transform anchor = _resultAnchors[_resultCursor % _resultAnchors.Length];
                _resultCursor++;
                if (anchor != null)
                {
                    return anchor.position;
                }
            }
            return _resultAnchor != null ? _resultAnchor.position : GetSlotAnchorPosition(slotAnchorIndex);
        }
    }
}
