using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// AI_Movement가 붙은 직원을 홀 안에 유지하고 주방·매장 밖 진입을 막는다.
    /// 매장 바닥과 KitchenZone의 실제 Collider bounds를 읽으므로 씬 좌표를 별도로 복제하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AIWorkerBoundary : MonoBehaviour
    {
        public const string WorkerLayerName = "AIWorker";
        public const string BoundaryLayerName = "AIWorkerBoundary";
        public const string BoundaryRootName = "AIWorkerBoundaryVolume_Runtime";
        public const string RestaurantFloorName = "RestaurantFloor_White";
        public const string KitchenZoneName = "KitchenZone";

        private const float MinimumInset = 0.4f;
        private const float BoundaryThickness = 0.25f;
        private const float BoundaryHeight = 4f;

        private CharacterController _controller;
        private AI_Movement _movement;
        private Bounds _floorBounds;
        private Bounds _containmentBounds;
        private Bounds _kitchenBounds;
        private bool _hasKitchenRestriction;
        private float _safeInset;
        private bool _initialized;

        /// <summary>런타임에서 감지한 매장 바닥 전체 범위다.</summary>
        public Bounds FloorBounds => _floorBounds;

        /// <summary>런타임에서 감지한 출입 금지 주방 범위다.</summary>
        public Bounds KitchenBounds => _kitchenBounds;

        /// <summary>KitchenZone을 찾아 홀 전용 제한을 적용했는지 나타낸다.</summary>
        public bool HasKitchenRestriction => _hasKitchenRestriction;

        /// <summary>캐릭터 반지름을 제외한 실제 이동 가능 범위다.</summary>
        public Bounds AllowedBounds
        {
            get
            {
                if (!_initialized)
                {
                    return default;
                }

                Vector3 size = _containmentBounds.size;
                size.x = Mathf.Max(0f, size.x - _safeInset * 2f);
                size.z = Mathf.Max(0f, size.z - _safeInset * 2f);
                return new Bounds(_containmentBounds.center, size);
            }
        }

        /// <summary>경계 밖 위치를 안전 범위로 복원한 횟수다.</summary>
        public int CorrectionCount { get; private set; }

        /// <summary>AI_Movement 초기화 시 경계 컴포넌트를 보장한다.</summary>
        public static AIWorkerBoundary EnsureFor(AI_Movement movement)
        {
            if (movement == null)
            {
                return null;
            }

            AIWorkerBoundary boundary = movement.GetComponent<AIWorkerBoundary>();
            return boundary != null
                ? boundary
                : movement.gameObject.AddComponent<AIWorkerBoundary>();
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _movement = GetComponent<AI_Movement>();
            TryInitialize();
        }

        private void Start()
        {
            // 씬의 Awake 순서상 바닥 검색이 빨랐던 경우 한 번 더 시도한다.
            TryInitialize();
        }

        private void LateUpdate()
        {
            if (!_initialized && !TryInitialize())
            {
                return;
            }

            Vector3 position = transform.position;
            Bounds allowed = AllowedBounds;
            Vector3 clamped = position;
            clamped.x = Mathf.Clamp(position.x, allowed.min.x, allowed.max.x);
            clamped.z = Mathf.Clamp(position.z, allowed.min.z, allowed.max.z);

            if (Mathf.Approximately(position.x, clamped.x) &&
                Mathf.Approximately(position.z, clamped.z))
            {
                return;
            }

            bool controllerWasEnabled = _controller != null && _controller.enabled;
            if (controllerWasEnabled)
            {
                _controller.enabled = false;
            }

            transform.position = clamped;

            if (controllerWasEnabled)
            {
                _controller.enabled = true;
            }

            _movement?.SetMoveInput(Vector2.zero);
            CorrectionCount++;
        }

        /// <summary>인게임 범위 확인용 렌더러를 켜거나 끈다. 실제 경계 판정에는 영향이 없다.</summary>
        public void SetDebugVisualization(bool visible)
        {
            if (!_initialized && !TryInitialize())
            {
                return;
            }

            GameObject root = GameObject.Find(BoundaryRootName);
            if (root == null)
            {
                return;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].enabled = visible;
            }
        }

        private bool TryInitialize()
        {
            if (_initialized)
            {
                return true;
            }

            GameObject floor = GameObject.Find(RestaurantFloorName);
            Collider floorCollider = floor != null
                ? floor.GetComponent<Collider>()
                : null;
            if (floorCollider == null)
            {
                // 레스토랑이 아닌 AI 테스트 씬에서는 경계를 만들지 않는다.
                return false;
            }

            _floorBounds = floorCollider.bounds;
            if (_floorBounds.size.x < 1f || _floorBounds.size.z < 1f)
            {
                return false;
            }

            _containmentBounds = _floorBounds;
            GameObject kitchen = GameObject.Find(KitchenZoneName);
            Collider kitchenCollider = kitchen != null
                ? kitchen.GetComponent<Collider>()
                : null;
            if (kitchenCollider != null)
            {
                _kitchenBounds = kitchenCollider.bounds;
                float hallMaxZ = Mathf.Clamp(
                    _kitchenBounds.min.z,
                    _floorBounds.min.z + MinimumInset * 2f,
                    _floorBounds.max.z);
                Vector3 containmentMin = _floorBounds.min;
                Vector3 containmentMax = _floorBounds.max;
                containmentMax.z = hallMaxZ;
                _containmentBounds.SetMinMax(containmentMin, containmentMax);
                _hasKitchenRestriction = hallMaxZ < _floorBounds.max.z;
            }

            _safeInset = Mathf.Max(
                MinimumInset,
                _controller != null
                    ? _controller.radius + _controller.skinWidth
                    : MinimumInset);

            int workerLayer = LayerMask.NameToLayer(WorkerLayerName);
            if (workerLayer >= 0)
            {
                gameObject.layer = workerLayer;
            }

            EnsureBoundaryVolume(
                _containmentBounds,
                _floorBounds,
                _hasKitchenRestriction);
            _initialized = true;
            return true;
        }

        private static void EnsureBoundaryVolume(
            Bounds containmentBounds,
            Bounds floorBounds,
            bool hasKitchenRestriction)
        {
            if (GameObject.Find(BoundaryRootName) != null)
            {
                return;
            }

            int boundaryLayer = LayerMask.NameToLayer(BoundaryLayerName);
            GameObject root = new GameObject(BoundaryRootName);
            root.layer = boundaryLayer >= 0 ? boundaryLayer : 0;

            float y = containmentBounds.min.y + BoundaryHeight * 0.5f;
            CreateBoundary(
                root.transform,
                "South",
                new Vector3(containmentBounds.center.x, y, containmentBounds.min.z),
                new Vector3(containmentBounds.size.x + BoundaryThickness * 2f,
                    BoundaryHeight, BoundaryThickness),
                boundaryLayer);
            CreateBoundary(
                root.transform,
                hasKitchenRestriction ? "Kitchen" : "North",
                new Vector3(containmentBounds.center.x, y, containmentBounds.max.z),
                new Vector3(containmentBounds.size.x + BoundaryThickness * 2f,
                    BoundaryHeight, BoundaryThickness),
                boundaryLayer);
            CreateBoundary(
                root.transform,
                "West",
                new Vector3(containmentBounds.min.x, y, containmentBounds.center.z),
                new Vector3(BoundaryThickness, BoundaryHeight,
                    containmentBounds.size.z),
                boundaryLayer);
            CreateBoundary(
                root.transform,
                "East",
                new Vector3(containmentBounds.max.x, y, containmentBounds.center.z),
                new Vector3(BoundaryThickness, BoundaryHeight,
                    containmentBounds.size.z),
                boundaryLayer);

            CreateAreaVisual(
                root.transform,
                "AIWorkerAllowedArea_Debug",
                containmentBounds,
                new Color(0.05f, 0.85f, 0.2f, 0.16f),
                boundaryLayer);
            if (hasKitchenRestriction)
            {
                Vector3 restrictedMin = floorBounds.min;
                restrictedMin.z = containmentBounds.max.z;
                Bounds restrictedBounds = new Bounds();
                restrictedBounds.SetMinMax(restrictedMin, floorBounds.max);
                CreateAreaVisual(
                    root.transform,
                    "AIWorkerRestrictedKitchen_Debug",
                    restrictedBounds,
                    new Color(1f, 0.08f, 0.05f, 0.22f),
                    boundaryLayer);
            }
        }

        private static void CreateBoundary(
            Transform parent,
            string suffix,
            Vector3 position,
            Vector3 scale,
            int layer)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "AIWorkerBoundary_" + suffix;
            wall.transform.SetParent(parent, false);
            wall.transform.position = position;
            wall.transform.localScale = scale;
            wall.layer = layer >= 0 ? layer : 0;

            BoxCollider collider = wall.GetComponent<BoxCollider>();
            collider.isTrigger = true;

            Renderer renderer = wall.GetComponent<Renderer>();
            renderer.sharedMaterial = CreateDebugMaterial(
                new Color(0.1f, 1f, 0.25f, 0.72f));
            renderer.enabled = false;
        }

        private static void CreateAreaVisual(
            Transform parent,
            string objectName,
            Bounds areaBounds,
            Color color,
            int layer)
        {
            GameObject area = GameObject.CreatePrimitive(PrimitiveType.Cube);
            area.name = objectName;
            area.transform.SetParent(parent, false);
            area.transform.position = new Vector3(
                areaBounds.center.x,
                areaBounds.min.y + 0.035f,
                areaBounds.center.z);
            area.transform.localScale = new Vector3(
                areaBounds.size.x,
                0.04f,
                areaBounds.size.z);
            area.layer = layer >= 0 ? layer : 0;

            BoxCollider collider = area.GetComponent<BoxCollider>();
            collider.enabled = false;

            Renderer renderer = area.GetComponent<Renderer>();
            renderer.sharedMaterial = CreateDebugMaterial(color);
            renderer.enabled = false;
        }

        private static Material CreateDebugMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            Material material = new Material(shader);
            material.name = "AIWorkerBoundary_Debug_Runtime";
            material.color = color;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = 3000;
            }
            return material;
        }
    }
}
