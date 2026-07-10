using UnityEngine;
using UnityEngine.Serialization;

namespace Scripts
{
    /// <summary>
    /// 재료 가공대 상호작용 (도마 썰기, 그릴 굽기 등 공용).
    /// 가공 가능한 재료를 손에 들고 가공대 근처에서 상호작용 키(F)를 누르면 가공대 위에 올려놓는다.
    /// - 기본(홀드) 모드: 키를 계속 꾹 누르고 있으면 일정 시간 후 가공 완료 (도마)
    /// - 자동 모드(_autoProcess): 올려놓기만 하면 연출과 함께 자동으로 진행되어 완료 (그릴)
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

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;

        [Tooltip("가공에 걸리는 시간(초) — 홀드 모드에서는 F를 누르고 있어야 하는 시간, 자동 모드에서는 올린 뒤 완료까지의 시간")]
        [FormerlySerializedAs("_cutHoldSeconds")]
        [SerializeField] private float _processHoldSeconds = 1.5f;

        [Tooltip("체크하면 F로 올려놓기만 해도 자동으로 가공이 진행된다 (그릴 등) — 끄면 F를 꾹 눌러야 한다 (도마 등)")]
        [SerializeField] private bool _autoProcess;

        [Header("배치 설정")]
        [Tooltip("재료가 놓일 가공대 위 지점 (비워두면 가공대 자신의 위치 + 위로 0.05m)")]
        [SerializeField] private Transform _itemAnchor;

        [Header("가공 레시피")]
        [FormerlySerializedAs("_cuttables")]
        [SerializeField] private Recipe[] _recipes;

        [Tooltip("결과물 이름 앞에 붙일 접두사 (예: Sliced_, Cooked_) — 원물 매핑과의 재매칭 방지")]
        [SerializeField] private string _resultNamePrefix = "Processed_";

        [Header("가공 중 연출")]
        [SerializeField] private float _shakeAngle = 8f;
        [SerializeField] private float _shakeSpeed = 40f;

        private Player_ItemPickup _itemPickup;
        private PickupableItem _placedItem; // 가공대 위에 올려진(아직 가공 안 된) 재료
        private float _processTimer;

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
            if (_autoProcess && _placedItem != null)
            {
                _processTimer += Time.deltaTime;
                PlayProcessingShake();

                if (_processTimer >= _processHoldSeconds)
                {
                    FinishProcessing();
                }
                return;
            }

            // 플레이어가 가공대에서 멀어지면 가공 진행도를 리셋한다 (홀드 모드)
            Vector3 toPlayer = _itemPickup.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _interactRange * _interactRange)
            {
                ResetProcessing();
                return;
            }

            // F를 누른 순간: 손에 든 가공 가능한 재료를 가공대 위에 올린다
            if (Input.GetKeyDown(_interactKey))
            {
                TryPlaceIngredient();
            }

            if (_autoProcess)
            {
                return; // 자동 모드는 올리기만 하면 다음 프레임부터 위의 자동 진행 블록이 처리한다
            }

            // F를 꾹 누르는 동안: 가공 진행 (놓자마자 이어서 누르고 있으면 바로 가공 시작)
            if (_placedItem != null && Input.GetKey(_interactKey))
            {
                _processTimer += Time.deltaTime;
                PlayProcessingShake();

                if (_processTimer >= _processHoldSeconds)
                {
                    FinishProcessing();
                }
            }
            else
            {
                ResetProcessing();
            }
        }

        /// <summary>손에 든 아이템이 가공 가능한 재료이고 가공대가 비어 있으면 가공대 위로 옮긴다.</summary>
        private void TryPlaceIngredient()
        {
            if (_placedItem != null || !_itemPickup.IsHoldingItem)
            {
                return;
            }

            PickupableItem held = _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex);
            if (FindRecipe(held.name).resultPrefab == null)
            {
                return; // 가공할 수 없는 아이템은 올리지 않는다
            }

            _placedItem = _itemPickup.TakeHeldItem();
            _placedItem.transform.SetPositionAndRotation(GetAnchorPosition(), Quaternion.identity);
            AlignPlacedItemToSurface();
            // 콜라이더는 줍기 시점에 꺼진 상태를 유지한다 — 에임 줍기 대상에서 제외되어
            // 가공용 F 홀드가 "다시 줍기"와 충돌하지 않는다.
        }

        /// <summary>
        /// 프리팹 피벗이 메시 중심/모서리에 있어도 재료가 가공대 표면에 딱 붙도록,
        /// 렌더러 바운드 기준으로 수평 중심과 바닥 높이를 앵커에 맞춘다 (가공 결과 조각과 동일한 정렬 방식).
        /// </summary>
        private void AlignPlacedItemToSurface()
        {
            Renderer itemRenderer = _placedItem.GetComponentInChildren<Renderer>();
            if (itemRenderer == null)
            {
                return;
            }

            Vector3 anchor = GetAnchorPosition();
            Bounds bounds = itemRenderer.bounds;
            _placedItem.transform.position += new Vector3(
                anchor.x - bounds.center.x,
                anchor.y - bounds.min.y,
                anchor.z - bounds.center.z);
        }

        /// <summary>
        /// 가공 완료: 원물을 파괴하고 결과 조각들을 "하나의 묶음"으로 가공대 위에 쌓아 생성한다.
        /// 묶음은 F 한 번에 통째로 들리며(UnitCount = 조각 수), 재료통에 넣으면 조각 수만큼 채워진다.
        /// </summary>
        private void FinishProcessing()
        {
            Recipe recipe = FindRecipe(_placedItem.name);
            Destroy(_placedItem.gameObject);
            _placedItem = null;
            _processTimer = 0f;

            int count = Mathf.Max(1, recipe.resultCount);

            // 묶음의 부모 오브젝트 — 이름이 재료통 허용 접두사와 매칭 규약의 기준이 된다
            GameObject bundle = new GameObject(_resultNamePrefix + recipe.resultPrefab.name);
            bundle.transform.position = GetAnchorPosition();

            var unitVisuals = new System.Collections.Generic.List<GameObject>();
            float stackY = GetAnchorPosition().y;

            for (int i = 0; i < count; i++)
            {
                GameObject piece = Instantiate(recipe.resultPrefab,
                    new Vector3(GetAnchorPosition().x, stackY, GetAnchorPosition().z), Quaternion.identity, bundle.transform);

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
        private void PlayProcessingShake()
        {
            float wobble = Mathf.Sin(Time.time * _shakeSpeed) * _shakeAngle;
            _placedItem.transform.rotation = Quaternion.Euler(0f, wobble, 0f);
        }

        /// <summary>가공 진행도를 리셋하고, 가공대 위 재료가 있으면 자세를 바로잡는다.</summary>
        private void ResetProcessing()
        {
            _processTimer = 0f;
            if (_placedItem != null)
            {
                _placedItem.transform.rotation = Quaternion.identity;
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

        private Vector3 GetAnchorPosition()
        {
            return _itemAnchor != null ? _itemAnchor.position : transform.position + Vector3.up * 0.05f;
        }
    }
}
