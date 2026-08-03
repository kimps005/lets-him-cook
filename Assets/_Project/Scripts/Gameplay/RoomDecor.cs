using System.Collections.Generic;
using Scripts;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 내 방의 꾸미기 상태(벽 색 + 놓인 가구)를 담당하는 컴포넌트. PlayerRoom 루트에 붙인다.
    ///
    /// - 벽지 바르기: 벽지 롤을 손에 들고 벽을 조준한 채 F를 누르면 그 "한 면"만 색이 바뀌고 롤이 소모된다.
    ///   (재료통·선반과 동일한 조준 규약. 실행 순서 200으로 Player_ItemPickup(150) 뒤에 처리한다)
    /// - 저장/복원: 벽 색과 놓인 가구 목록을 JSON 문자열로 직렬화해 SaveManager에 넘긴다.
    ///   가구는 씬에 실물로 존재하므로, 저장 시점에 방 안을 훑어 위치·회전을 수집하는 방식이라
    ///   배치 경로(구매 직후 놓기/들었다 옮기기)에 관계없이 항상 현재 상태가 남는다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class RoomDecor : MonoBehaviour
    {
        /// <summary>가구 하나의 저장 정보.</summary>
        [System.Serializable]
        public class PlacedFurniture
        {
            public string prefabName;
            public Vector3 position;
            public Vector3 euler;
        }

        /// <summary>방 전체 저장 정보 (JsonUtility 직렬화 대상).</summary>
        [System.Serializable]
        public class RoomSaveData
        {
            public List<Color> wallColors = new List<Color>();
            public List<PlacedFurniture> furniture = new List<PlacedFurniture>();
        }

        /// <summary>가구 이름 규약 — 이 접두사로 시작하는 아이템만 방 세이브 대상으로 본다.</summary>
        public const string FURNITURE_PREFIX = "Furniture_";

        /// <summary>벽지 롤의 프리팹 이름 — 손에 든 것이 벽지인지 판정하는 기준.</summary>
        private const string WALLPAPER_NAME = "Furniture_Wallpaper";

        [Header("복원에 사용할 가구 프리팹 (이름으로 매칭)")]
        [SerializeField] private GameObject[] _furniturePrefabs;

        [Header("상호작용")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _aimDistance = 6f;

        // 벽 오브젝트 이름 — 씬의 자식 이름과 1:1로 대응한다
        private static readonly string[] WALL_NAMES = { "Wall_N", "Wall_S", "Wall_E", "Wall_W" };

        // 반투명 미리보기(고스트) 색 — 놓을 수 있는 자리를 조준 중임을 알린다
        private static readonly Color GHOST_COLOR = new Color(0.45f, 0.82f, 1f, 0.42f);

        private const float ROTATE_STEP = 15f;     // 휠 한 칸당 회전 각도
        private const float ROOM_HALF = 4.1f;      // 벽 안쪽 면까지의 거리(로컬 기준)
        // 가구와 벽 사이에 이보다 좁은 틈이 남으면 플레이어가 끼어 얇은 벽을 뚫고 나간다.
        // 사람이 지나갈 수 없는 폭이면 아예 벽에 붙여 틈을 없앤다.
        private const float WALL_SNAP_GAP = 1.0f;

        /// <summary>
        /// 지금 가구 배치 미리보기 중인지. 배치 중에는 마우스 휠이 가구 회전에 쓰이므로
        /// Player_ItemPickup이 슬롯 전환을 양보한다.
        /// </summary>
        public static bool IsPlacingFurniture { get; private set; }

        private readonly List<Renderer> _walls = new List<Renderer>();
        private Player_ItemPickup _itemPickup;
        private Actor _playerActor;
        private UnityEngine.Camera _camera;
        private Home_Entrance _home;

        // 배치 미리보기 상태 — 손에 든 가구를 손에서 감추고 조준 지점에 고스트를 세운다
        private GameObject _ghost;
        private string _ghostSourceName;
        private bool _ghostPlaceable;
        private float _ghostYaw; // 휠로 조절하는 배치 방향 (고스트를 만들 때 시선 방향으로 초기화)
        private Material _ghostMaterial;
        private readonly List<Renderer> _hiddenHeldRenderers = new List<Renderer>();

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규약에 따라 1회 캐싱
            _home = FindFirstObjectByType<Home_Entrance>();

            // 벽 렌더러를 모아 두고, 공유 머티리얼 대신 인스턴스 머티리얼로 갈아끼운다 —
            // 공유 머티리얼(.mat 에셋)의 색을 바꾸면 플레이를 꺼도 원본 파일이 오염된 채로 남는다
            foreach (string wallName in WALL_NAMES)
            {
                Transform wall = transform.Find(wallName);
                Renderer renderer = wall != null ? wall.GetComponent<Renderer>() : null;
                if (renderer == null)
                {
                    Debug.LogWarning($"[RoomDecor] 벽 '{wallName}'을 찾지 못했습니다.", this);
                    continue;
                }
                renderer.material = new Material(renderer.sharedMaterial);
                _walls.Add(renderer);
            }

            RestoreFromSave();
        }

        private void Update()
        {
            if (_itemPickup == null)
            {
                return;
            }

            PickupableItem held = _playerActor.IsHoldingItem ? _playerActor.HeldItem : null;
            bool isFurniture = held != null && held.name.StartsWith(FURNITURE_PREFIX)
                               && !held.name.StartsWith(WALLPAPER_NAME);
            bool inRoom = _home == null || _home.IsInRoom;

            // 방 안에서 가구를 들고 있는 동안에는 손 대신 조준 지점에 고스트를 세운다
            if (isFurniture && inRoom)
            {
                UpdateGhost(held);
            }
            else
            {
                ClearGhost();
            }

            if (!Input.GetKeyDown(_interactKey))
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 (스테이션 공통 가드)
            if (_itemPickup.CurrentPickupCandidate != null || held == null)
            {
                return;
            }

            // 벽지는 벽을 조준했을 때만 "시공"으로 처리한다
            if (held.name.StartsWith(WALLPAPER_NAME))
            {
                if (TryGetAimedWall(out Renderer wall))
                {
                    ApplyWallpaper(wall, held);
                }
                return;
            }

            // 그 밖의 가구는 고스트가 서 있는 자리에 확정 배치한다
            if (isFurniture && _ghost != null && _ghostPlaceable)
            {
                PlaceFurnitureAtGhost(held);
            }
        }

        // ─────────────────────── 배치 미리보기(고스트) ───────────────────────

        /// <summary>
        /// 조준 지점에 반투명 미리보기를 세우고, 손에 든 실물은 감춘다.
        /// 들고 다니는 모습 대신 "놓일 자리"를 보여주는 배치 방식(팰월드식)이다.
        /// </summary>
        private void UpdateGhost(PickupableItem held)
        {
            // 들고 있는 가구가 바뀌면 고스트를 다시 만든다
            if (_ghost == null || _ghostSourceName != held.name)
            {
                ClearGhost();
                GameObject prefab = FindPrefab(held.name);
                if (prefab == null)
                {
                    return;
                }

                _ghost = Instantiate(prefab, transform);
                _ghost.name = "__Ghost";
                _ghostSourceName = held.name;
                // 처음 꺼낼 때는 지금 보는 방향으로 세우고, 이후에는 휠로만 돌린다
                _ghostYaw = _camera != null ? _camera.transform.eulerAngles.y : 0f;

                // 고스트는 조준 레이를 가로막으면 안 되고, 주울 수도 없어야 한다
                foreach (Collider collider in _ghost.GetComponentsInChildren<Collider>(true))
                {
                    Destroy(collider);
                }
                PickupableItem ghostPickup = _ghost.GetComponent<PickupableItem>();
                if (ghostPickup != null)
                {
                    Destroy(ghostPickup);
                }

                foreach (Renderer renderer in _ghost.GetComponentsInChildren<Renderer>())
                {
                    var materials = new Material[renderer.sharedMaterials.Length];
                    for (int i = 0; i < materials.Length; i++)
                    {
                        materials[i] = GetGhostMaterial();
                    }
                    renderer.sharedMaterials = materials;
                }
            }

            // 손에 든 실물은 숨긴다 (같은 물건이 손과 바닥에 겹쳐 보이는 것을 막는다)
            HideHeldVisual(held);
            IsPlacingFurniture = true;

            // 마우스 휠로 15°씩 돌린다 (슬롯 전환은 Player_ItemPickup이 양보한다)
            float scroll = Input.mouseScrollDelta.y;
            if (!Mathf.Approximately(scroll, 0f))
            {
                _ghostYaw += Mathf.Sign(scroll) * ROTATE_STEP;
            }

            _ghostPlaceable = TryGetAimedSurface(out RaycastHit surface);
            _ghost.SetActive(_ghostPlaceable);
            if (!_ghostPlaceable)
            {
                return;
            }

            _ghost.transform.rotation = Quaternion.Euler(0f, _ghostYaw, 0f);
            _ghost.transform.position = surface.point;
            AlignBottomTo(_ghost.transform, surface.point.y);
            SnapAgainstWalls(_ghost.transform);
        }

        /// <summary>
        /// 벽과의 틈이 사람이 지나갈 수 없을 만큼 좁으면 벽에 딱 붙여 틈을 없앤다.
        /// 그 좁은 틈에 플레이어가 밀려 들어가면 얇은 벽을 관통해 월드 밖으로 빠져나가기 때문에,
        /// 애초에 "낄 수 있는 틈"이 생기지 않게 하는 것이 근본 해결이다.
        /// 방을 벗어나는 위치는 안쪽으로 되돌려 가구가 벽을 뚫고 나가지도 않게 한다.
        /// </summary>
        private void SnapAgainstWalls(Transform target)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return;
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            // 방은 회전·스케일이 없으므로 월드 바운드를 그대로 로컬 기준으로 환산해 쓴다
            Vector3 localCenter = transform.InverseTransformPoint(bounds.center);
            Vector3 extents = bounds.extents;
            var shift = Vector3.zero;

            shift.x = ResolveAxis(localCenter.x, extents.x);
            shift.z = ResolveAxis(localCenter.z, extents.z);
            target.position += transform.TransformVector(shift);
        }

        /// <summary>
        /// 한 축에서 벽까지 남는 틈을 계산해, 좁으면 붙이고 넘치면 방 안으로 되돌리는 보정량을 준다.
        /// </summary>
        private static float ResolveAxis(float center, float extent)
        {
            float positiveGap = ROOM_HALF - (center + extent); // +쪽 벽까지 남은 틈
            float negativeGap = (center - extent) + ROOM_HALF;  // -쪽 벽까지 남은 틈

            if (positiveGap < 0f)
            {
                return positiveGap;      // 벽을 넘어갔다 — 안쪽으로 되돌린다
            }
            if (negativeGap < 0f)
            {
                return -negativeGap;
            }
            if (positiveGap < WALL_SNAP_GAP && positiveGap <= negativeGap)
            {
                return positiveGap;      // 좁은 틈 — 벽에 붙인다
            }
            if (negativeGap < WALL_SNAP_GAP)
            {
                return -negativeGap;
            }
            return 0f;
        }

        /// <summary>고스트를 치우고 손에 든 실물을 다시 보이게 한다.</summary>
        private void ClearGhost()
        {
            if (_ghost != null)
            {
                Destroy(_ghost);
                _ghost = null;
            }
            _ghostSourceName = null;
            _ghostPlaceable = false;
            IsPlacingFurniture = false;
            RestoreHeldVisual();
        }

        /// <summary>반투명 표준 머티리얼을 1회만 만들어 재사용한다.</summary>
        private Material GetGhostMaterial()
        {
            if (_ghostMaterial != null)
            {
                return _ghostMaterial;
            }

            _ghostMaterial = new Material(Shader.Find("Standard"));
            _ghostMaterial.color = GHOST_COLOR;
            // Standard 셰이더를 코드로 반투명(Fade)으로 전환하는 표준 절차
            _ghostMaterial.SetFloat("_Mode", 2f);
            _ghostMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _ghostMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _ghostMaterial.SetInt("_ZWrite", 0);
            _ghostMaterial.DisableKeyword("_ALPHATEST_ON");
            _ghostMaterial.EnableKeyword("_ALPHABLEND_ON");
            _ghostMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            _ghostMaterial.renderQueue = 3000;
            return _ghostMaterial;
        }

        private void HideHeldVisual(PickupableItem held)
        {
            if (_hiddenHeldRenderers.Count > 0)
            {
                return; // 이미 숨긴 상태
            }
            foreach (Renderer renderer in held.GetComponentsInChildren<Renderer>())
            {
                if (renderer.enabled)
                {
                    renderer.enabled = false;
                    _hiddenHeldRenderers.Add(renderer);
                }
            }
        }

        private void RestoreHeldVisual()
        {
            foreach (Renderer renderer in _hiddenHeldRenderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }
            _hiddenHeldRenderers.Clear();
        }

        /// <summary>대상의 렌더러 바운드 밑면을 지정 높이에 맞춘다 (파묻힘/공중 뜸 방지).</summary>
        private static void AlignBottomTo(Transform target, float groundY)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return;
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            target.position += Vector3.up * (groundY - bounds.min.y);
        }

        /// <summary>화면 중앙 레이가 방 안의 어떤 면(바닥·벽·기존 가구 위)에 닿았는지 본다.</summary>
        private bool TryGetAimedSurface(out RaycastHit hit)
        {
            hit = default;
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out hit, _aimDistance, ~0, QueryTriggerInteraction.Ignore)
                && IsInsideRoom(hit.point);
        }

        /// <summary>
        /// 손에 든 가구를 고스트가 서 있던 자리·방향 그대로 확정 배치한다.
        /// 손에 들리며 꺼졌던 렌더러/콜라이더를 되살려 다시 조준·줍기(재배치)가 되게 한다.
        /// </summary>
        private void PlaceFurnitureAtGhost(PickupableItem held)
        {
            Vector3 position = _ghost.transform.position;
            Quaternion rotation = _ghost.transform.rotation;

            PickupableItem item = _playerActor.TakeHeldItem();
            if (item == null)
            {
                return;
            }

            RestoreHeldVisual(); // 손에서 감췄던 렌더러를 되살린 뒤 실물을 세운다
            ClearGhost();

            Transform t = item.transform;
            t.SetParent(transform, true); // 방의 자식으로 둬 하이라키가 방과 함께 정리되게 한다
            t.SetPositionAndRotation(position, rotation);

            foreach (Collider collider in item.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = true;
            }

            item.OriginReturnEnabled = false; // 놓은 자리가 곧 제자리 — 되돌려놓기 대상이 아니다
        }

        /// <summary>화면 중앙 레이가 이 방의 벽 중 하나에 닿았으면 그 벽 렌더러를 돌려준다.</summary>
        private bool TryGetAimedWall(out Renderer wall)
        {
            wall = null;
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            foreach (Renderer candidate in _walls)
            {
                if (hit.collider.transform == candidate.transform)
                {
                    wall = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>조준한 벽 한 면에 롤의 색을 바르고 롤을 소모한다 (한 롤 = 한 면).</summary>
        private void ApplyWallpaper(Renderer wall, PickupableItem roll)
        {
            Renderer rollRenderer = roll.GetComponentInChildren<Renderer>();
            Color color = rollRenderer != null ? rollRenderer.material.color : Color.white;
            wall.material.color = color;

            PickupableItem consumed = _playerActor.TakeHeldItem();
            if (consumed != null)
            {
                Destroy(consumed.gameObject);
            }

            Debug.Log($"[RoomDecor] '{wall.name}' 벽지 시공 완료");
        }

        // ─────────────────────── 저장 / 복원 ───────────────────────

        /// <summary>현재 방 상태(벽 색 + 놓인 가구)를 JSON 문자열로 만든다. SaveManager가 호출한다.</summary>
        public string CaptureStateJson()
        {
            var data = new RoomSaveData();
            foreach (Renderer wall in _walls)
            {
                data.wallColors.Add(wall.material.color);
            }

            // 방 안(자식 계층 무관)에 놓인 가구를 위치로 훑어 수집한다.
            // 손에 든 것은 플레이어를 따라다니므로 제외한다 — 저장 후 방 밖에 복원되는 것을 막는다
            PickupableItem held = _playerActor != null && _playerActor.IsHoldingItem ? _playerActor.HeldItem : null;
            foreach (PickupableItem item in FindObjectsByType<PickupableItem>(FindObjectsSortMode.None))
            {
                if (item == held || !item.name.StartsWith(FURNITURE_PREFIX))
                {
                    continue;
                }
                if (!IsInsideRoom(item.transform.position))
                {
                    continue;
                }

                data.furniture.Add(new PlacedFurniture
                {
                    prefabName = item.name,
                    position = item.transform.position,
                    euler = item.transform.eulerAngles,
                });
            }

            return JsonUtility.ToJson(data);
        }

        /// <summary>세이브가 있으면 벽 색과 가구 배치를 되살린다.</summary>
        private void RestoreFromSave()
        {
            string json = SaveManager.GetSavedRoomJson(SaveManager.CurrentSlot);
            if (string.IsNullOrEmpty(json))
            {
                return; // 새 게임이거나 방을 꾸민 적이 없다
            }

            RoomSaveData data;
            try
            {
                data = JsonUtility.FromJson<RoomSaveData>(json);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[RoomDecor] 방 세이브를 해석하지 못해 건너뜁니다: {e.Message}", this);
                return;
            }
            if (data == null)
            {
                return;
            }

            // 벽 색: 저장 당시보다 벽 수가 줄었을 수 있으므로 짧은 쪽에 맞춘다
            int wallCount = Mathf.Min(_walls.Count, data.wallColors.Count);
            for (int i = 0; i < wallCount; i++)
            {
                _walls[i].material.color = data.wallColors[i];
            }

            foreach (PlacedFurniture placed in data.furniture)
            {
                GameObject prefab = FindPrefab(placed.prefabName);
                if (prefab == null)
                {
                    Debug.LogWarning($"[RoomDecor] 프리팹 '{placed.prefabName}'을 찾지 못해 복원을 건너뜁니다.", this);
                    continue;
                }

                // 놓기(PlaceFurniture)와 동일하게 방의 자식으로 둬 하이라키를 일관되게 유지한다
                GameObject item = Instantiate(prefab, placed.position, Quaternion.Euler(placed.euler), transform);
                item.name = prefab.name; // "(Clone)" 제거 — 다음 저장에서 다시 인식되게 한다

                PickupableItem pickupable = item.GetComponent<PickupableItem>();
                if (pickupable == null)
                {
                    pickupable = item.AddComponent<PickupableItem>();
                }
                pickupable.OriginReturnEnabled = false;
            }

            Debug.Log($"[RoomDecor] 방 복원 — 벽 {wallCount}면, 가구 {data.furniture.Count}개");
        }

        /// <summary>이름이 일치하는 가구 프리팹을 찾는다. 없으면 null.</summary>
        private GameObject FindPrefab(string prefabName)
        {
            if (_furniturePrefabs == null)
            {
                return null;
            }
            foreach (GameObject prefab in _furniturePrefabs)
            {
                if (prefab != null && prefab.name == prefabName)
                {
                    return prefab;
                }
            }
            return null;
        }

        /// <summary>월드 좌표가 이 방 내부인지 판정한다 (방은 맵과 멀리 떨어져 있어 여유 있게 잡아도 안전하다).</summary>
        private bool IsInsideRoom(Vector3 worldPosition)
        {
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return Mathf.Abs(local.x) < 6f && Mathf.Abs(local.z) < 6f && local.y > -2f && local.y < 8f;
        }
    }
}
