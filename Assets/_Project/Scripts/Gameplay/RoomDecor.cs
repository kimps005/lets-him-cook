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

            // 펫 전용 상태 — 펫이 아닌 가구는 0/false로 저장된다 (구 세이브도 기본값으로 안전)
            public int petHungryDays;
            public bool petFedToday;

            // 구매 시 고른 색 (펫 침대/사료 그릇 등). 알파 0 = 색을 고르지 않음(기본색) —
            // 이 필드가 없던 구 세이브도 기본값(알파 0)으로 안전하게 읽힌다
            public Color tint = new Color(0f, 0f, 0f, 0f);
        }

        /// <summary>벽에 시공된 창문 하나의 상태 (세이브 포함).</summary>
        [System.Serializable]
        public class WindowData
        {
            public int wallIndex;      // _walls 리스트 기준 인덱스 (N/S/E/W 순)
            public float offset;       // 벽 길이 방향의 로컬 오프셋 (0 = 벽 중앙)
            public bool hasCurtain;
            public Color curtainColor = Color.white;
        }

        /// <summary>
        /// 태블릿 보관함에 사 둔 물건 하나 (아직 방에 놓지 않은 재고).
        /// 실물 GameObject 없이 "무엇을 몇 개 샀는지"만 기록하고, 꺼낼 때 템플릿에서 복제한다.
        /// </summary>
        [System.Serializable]
        public class StoredItem
        {
            public string prefabName;
            // a <= 0 이면 색을 고르지 않은 품목 (PlacedFurniture.tint와 같은 규약)
            public Color tint = new Color(0f, 0f, 0f, 0f);
        }

        /// <summary>방 전체 저장 정보 (JsonUtility 직렬화 대상).</summary>
        [System.Serializable]
        public class RoomSaveData
        {
            public List<Color> wallColors = new List<Color>();
            public List<PlacedFurniture> furniture = new List<PlacedFurniture>();
            public List<WindowData> windows = new List<WindowData>();
            public List<StoredItem> storage = new List<StoredItem>();
            public int expandLevel;                  // 방 확장 단계 (0 = 기본 크기)

            // 시공한 바닥재 색. 알파 0 = "저장된 적 없음"(구 세이브)이라는 뜻으로 쓴다 —
            // 이 필드가 없던 세이브를 흰색으로 덮어써 바닥이 초기화되는 것을 막는다.
            public Color floorColor = new Color(0f, 0f, 0f, 0f);
        }

        /// <summary>가구 이름 규약 — 이 접두사로 시작하는 아이템만 방 세이브 대상으로 본다.</summary>
        public const string FURNITURE_PREFIX = "Furniture_";

        /// <summary>벽지 롤의 프리팹 이름 — 손에 든 것이 벽지인지 판정하는 기준.</summary>
        private const string WALLPAPER_NAME = "Furniture_Wallpaper";

        /// <summary>바닥재 롤의 이름 — 벽지와 같은 롤 모델을 쓰고 이름으로만 용도를 가른다.</summary>
        public const string FLOOR_ROLL_NAME = "Furniture_Floor";

        /// <summary>펫 계열 이름 접두사 — 가구와 동일하게 배치·저장 대상으로 취급한다.</summary>
        public const string PET_PREFIX = "Pet_";

        /// <summary>창문 키트 이름 — 벽을 조준하고 F를 누르면 벽에 구멍을 내어 시공한다.</summary>
        public const string WINDOW_ITEM_NAME = "Furniture_Window";

        /// <summary>커튼 키트 이름 접두사 (색상별 접미사) — 설치된 창문을 조준하고 F로 장착한다.</summary>
        public const string CURTAIN_PREFIX = "Furniture_Curtain";

        /// <summary>펫 사료 이름 — 사료 그릇 또는 펫을 조준하고 F를 누르면 밥을 준다.</summary>
        public const string PET_FOOD_NAME = "Pet_Food";

        /// <summary>사료 그릇 이름 접두사 — 급식 판정에 쓴다.</summary>
        public const string FOOD_BOWL_PREFIX = "Pet_FoodBowl";

        // ── 창문 치수 (월드 단위, 벽 높이 8.1m 기준) ──────────────────────────
        private const float WINDOW_WIDTH = 2.6f;
        private const float WINDOW_HEIGHT = 3.4f;  // 세로로 시원하게 (기존 2.4에서 확대)
        private const float WINDOW_SILL = 1.8f;    // 바닥에서 창 아래 프레임까지 높이
        private const float WINDOW_FRAME = 0.16f;  // 프레임 바 두께
        private const float WINDOW_EDGE_MARGIN = 1.0f; // 벽 끝(모서리)에서 창문까지 최소 여백

        /// <summary>벽 하나에 낼 수 있는 최대 창문 수 (중앙 1개 → 양옆 2개).</summary>
        private const int MAX_WINDOWS_PER_WALL = 2;

        /// <summary>한 벽에 창문이 2개일 때 중앙에서 벌어지는 좌우 오프셋.</summary>
        private const float WINDOW_PAIR_OFFSET = 2.3f;

        /// <summary>창문이 자동으로 배정되는 벽 순서 — 문이 있는 남쪽(Wall_S)은 제외한다.</summary>
        private static readonly string[] WINDOW_WALL_ORDER = { "Wall_N", "Wall_E", "Wall_W" };

        [Header("복원에 사용할 가구 프리팹 (이름으로 매칭)")]
        [SerializeField] private GameObject[] _furniturePrefabs;

        [Header("상호작용")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;

        [Tooltip("가구 키 — 빈손 E로 배치 가구 회수(위치 변경), 가설치 고스트 상태에서 E로 설치 확정")]
        [SerializeField] private KeyCode _furnitureKey = KeyCode.E;
        [SerializeField] private float _aimDistance = 6f;

        /// <summary>
        /// 실제 조준 사거리 — 방을 넓히면 바닥·벽이 인스펙터 값(6m)보다 멀어져 F 배치가 죽는다.
        /// 항상 방을 가로지를 수 있는 길이를 보장한다.
        /// </summary>
        private float AimDistance
        {
            get { return Mathf.Max(_aimDistance, RoomHalf * 2f + 2f); }
        }

        // 벽 오브젝트 이름 — 씬의 자식 이름과 1:1로 대응한다
        private static readonly string[] WALL_NAMES = { "Wall_N", "Wall_S", "Wall_E", "Wall_W" };

        // 반투명 미리보기(고스트) 색 — 놓을 수 있는 자리를 조준 중임을 알린다
        private static readonly Color GHOST_COLOR = new Color(0.45f, 0.82f, 1f, 0.42f);

        // 겹침 경고 고스트 색 — 기존 가구/펫과 겹쳐 설치할 수 없는 자리임을 알린다
        private static readonly Color GHOST_BLOCKED_COLOR = new Color(1f, 0.35f, 0.3f, 0.45f);

        private const float ROTATE_STEP = 5f;      // 휠 한 칸당 회전 각도 (미세 조정용)

        // ── 방 크기 (씬의 PlayerRoom 기본 배치에서 뽑은 수치) ──────────────
        // 벽은 중심이 ±WALL_CENTER, 두께 WALL_THICKNESS라서 안쪽 면은 ±(중심 - 두께/2)에 온다.
        // 바닥/천장 슬래브는 벽 바깥면까지 덮도록 SLAB_SIZE로 깔린다.
        private const float BASE_WALL_CENTER = 4.4f;
        private const float WALL_THICKNESS = 0.6f;
        private const float BASE_SLAB_SIZE = 9.4f;
        private const float WALL_HEIGHT = 8.1f;   // 실내가 답답해 기존 4.5m에서 1.8배로 높였다
        private const float DOOR_INSET = 0.07f;    // 남쪽 벽 안쪽 면에서 문이 떨어진 거리

        /// <summary>방 확장 1단계당 벽이 바깥으로 밀려나는 거리(m). 한 변 기준으로는 2배가 늘어난다.</summary>
        private const float EXPAND_STEP = 1.0f;

        /// <summary>방 확장 최대 단계.</summary>
        public const int MAX_EXPAND_LEVEL = 5;

        /// <summary>방 확장 1단계 가격($).</summary>
        public const int EXPAND_PRICE = 300;
        // 가구는 벽 관통만 막고 어디든 자유롭게 놓는다. 가구-벽 좁은 틈에 플레이어가 끼어
        // 벽을 관통 이탈하던 문제는 배치 제한이 아니라 "플레이어 방 이탈 클램프"
        // (ClampPlayerInsideRoom)로 방어한다 — 어떤 경로로 밀려나도 방 안으로 되민다.
        /// <summary>플레이어 클램프 여유 — 캡슐 반경(0.3) + 스킨(0.03) + 소량.</summary>
        private const float PLAYER_CLAMP_MARGIN = 0.35f;

        /// <summary>
        /// 지금 가구 배치 미리보기 중인지. 배치 중에는 마우스 휠이 가구 회전에 쓰이므로
        /// Player_ItemPickup이 슬롯 전환을 양보한다.
        /// </summary>
        public static bool IsPlacingFurniture { get; private set; }

        // 이 프레임의 F를 방 꾸미기(배치/시공)가 가져갔는지 기록한다.
        // 배치가 끝나면 IsPlacingFurniture가 곧바로 내려가는데, Player_ItemPickup은
        // 실행 순서가 뒤(150)라 같은 프레임의 F로 방금 놓은 가구를 도로 집어 버린다.
        // 프레임 번호를 남겨 "이미 소비된 F"임을 알린다.
        private static int _interactConsumedFrame = -1;

        /// <summary>이번 프레임의 F를 방 꾸미기가 이미 소비했는지 — Player_ItemPickup이 줍기를 양보하는 기준.</summary>
        public static bool InteractConsumedThisFrame
        {
            get { return _interactConsumedFrame == Time.frameCount; }
        }

        private readonly List<Renderer> _walls = new List<Renderer>();
        private Renderer _floor;      // 바닥재 시공 대상 (전용 인스턴스 머티리얼)
        private Transform _ceiling;
        private Transform _door;
        private int _expandLevel;     // 0 = 기본 크기, 최대 MAX_EXPAND_LEVEL

        // 시공된 창문 목록과, 창문이 있는 벽의 분할 지오메트리 컨테이너 (_walls 인덱스 대응)
        private readonly List<WindowData> _windows = new List<WindowData>();
        private readonly List<StoredItem> _storage = new List<StoredItem>(); // 태블릿 보관함 재고
        private GameObject[] _windowContainers;
        private Material _glassMaterial;
        private Color _wallDefaultColor = new Color(0.95f, 0.95f, 0.94f); // 벽 원본 기본색 (Start에서 실측)

        /// <summary>현재 방 확장 단계. 상점 UI가 표시/구매 가능 여부에 쓴다.</summary>
        public int ExpandLevel { get { return _expandLevel; } }

        /// <summary>태블릿 보관함에 사 둔 물건 목록 (구매 순). 상점 UI가 보관함 탭을 그릴 때 읽는다.</summary>
        public IReadOnlyList<StoredItem> Storage { get { return _storage; } }

        /// <summary>
        /// 구매한 물건을 보관함에 담는다 (실물은 만들지 않는다).
        /// 방 세이브에 함께 저장되므로 다음 날에도 남아 있다.
        /// </summary>
        public void AddToStorage(string prefabName, Color tint)
        {
            _storage.Add(new StoredItem { prefabName = prefabName, tint = tint });
        }

        /// <summary>
        /// 보관함의 물건을 꺼내 손에 들려준다. 성공하면 보관함에서 제거한다.
        /// 손이 가득 차거나 템플릿을 찾지 못하면 보관함에 그대로 두고 false를 돌려준다 —
        /// 꺼내다 실패해서 재고가 증발하는 일이 없어야 한다.
        /// </summary>
        public bool TryTakeFromStorage(int index, out string failReason)
        {
            failReason = string.Empty;
            if (index < 0 || index >= _storage.Count)
            {
                failReason = "보관함에 없는 항목입니다";
                return false;
            }

            StoredItem stored = _storage[index];
            GameObject template = FindPrefab(stored.prefabName);
            if (template == null)
            {
                failReason = "물건의 원본을 찾지 못했습니다";
                return false;
            }

            GameObject item = Instantiate(template, _itemPickup.transform.position + Vector3.up, Quaternion.identity);
            item.name = stored.prefabName; // "(Clone)" 접미사 제거 — 이름 규약 유지
            item.SetActive(true);          // 카탈로그 템플릿은 비활성이라 복제본을 깨운다

            if (stored.tint.a > 0f)
            {
                ApplyItemTint(item, stored.tint);
            }

            PickupableItem pickupable = item.GetComponent<PickupableItem>();
            if (pickupable == null)
            {
                pickupable = item.AddComponent<PickupableItem>();
            }
            pickupable.OriginReturnEnabled = false;

            if (!_itemPickup.TryGiveItem(pickupable))
            {
                Destroy(item);
                failReason = "인벤토리가 가득 찼습니다";
                return false;
            }

            _storage.RemoveAt(index);
            return true;
        }

        /// <summary>현재 벽 안쪽 면까지의 거리(로컬 기준) — 확장 단계에 따라 늘어난다. 펫(Pet)의 배회 경계로도 쓰인다.</summary>
        public float RoomHalf
        {
            get { return BASE_WALL_CENTER + _expandLevel * EXPAND_STEP - WALL_THICKNESS * 0.5f; }
        }

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor;
        private UnityEngine.Camera _camera;
        private Home_Entrance _home;

        // 배치 미리보기 상태 — 손에 든 가구를 손에서 감추고 조준 지점에 고스트를 세운다
        private GameObject _ghost;
        private string _ghostSourceName;
        private bool _ghostPlaceable;
        private bool _ghostBlocked;      // 기존 가구/펫과 겹쳐 설치 불가 (빨간 고스트)
        private bool _ghostTintBlocked;  // 현재 고스트에 입힌 색이 경고색인지 — 매 프레임 재적용 방지
        private float _ghostYaw; // 휠로 조절하는 배치 방향 (고스트를 만들 때 시선 방향으로 초기화)
        private Material _ghostMaterial;
        private Material _ghostBlockedMaterial;
        private readonly List<Renderer> _hiddenHeldRenderers = new List<Renderer>();

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규약에 따라 1회 캐싱
            _home = FindFirstObjectByType<Home_Entrance>();

            // 앉기/눕기 상호작용을 플레이어에 런타임 부착한다 (프리팹 무수정 규약 — PlayerActor와 동일)
            if (_itemPickup != null && _itemPickup.GetComponent<Scripts.Player_Sitting>() == null)
            {
                _itemPickup.gameObject.AddComponent<Scripts.Player_Sitting>();
            }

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
                // 인스턴스로 갈아끼우기 "전"의 원본 기본색 — 세이브 복원 시 "벽지를 안 바른 벽" 판정 기준
                _wallDefaultColor = renderer.sharedMaterial.color;
                renderer.material = MakeMatteInstance(renderer.sharedMaterial, WALL_TONE);
                _walls.Add(renderer);
            }
            _windowContainers = new GameObject[_walls.Count];

            // 바닥도 벽과 같은 이유로 인스턴스 머티리얼로 갈아끼운다 (원본 .mat 오염 방지)
            Transform floor = transform.Find("Floor");
            _floor = floor != null ? floor.GetComponent<Renderer>() : null;
            if (_floor != null)
            {
                _floor.material = MakeMatteInstance(_floor.sharedMaterial);
            }
            else
            {
                Debug.LogWarning("[RoomDecor] 바닥(Floor)을 찾지 못해 바닥재 시공이 비활성화됩니다.", this);
            }

            _ceiling = transform.Find("Ceiling");
            Renderer ceilingRenderer = _ceiling != null ? _ceiling.GetComponent<Renderer>() : null;
            if (ceilingRenderer != null)
            {
                ceilingRenderer.material = MakeMatteInstance(ceilingRenderer.sharedMaterial, WALL_TONE);
            }
            _door = transform.Find("Door");

            RestoreFromSave();
            ApplyRoomSize(); // 복원한 확장 단계를 실제 지오메트리에 반영
        }

        /// <summary>
        /// 벽/천장 기본색 톤다운 배율. 원본(0.95 근처의 흰색)은 스카이박스 주변광을 그대로
        /// 반사해 먼 벽이 하얗게 클리핑("안개처럼 밝은 벽")되므로 한 단계 눌러준다.
        /// </summary>
        private const float WALL_TONE = 0.8f;

        /// <summary>
        /// 공유 머티리얼의 무광 인스턴스를 만든다 (원본 .mat 오염 방지).
        /// Smoothness 0.5의 기본값은 비스듬히 본 먼 벽에 하늘 반사(프레넬)가 뿌옇게 끼는
        /// "안개 낀 벽" 현상을 만들므로, 방 표면은 전부 무광으로 통일한다.
        /// tone은 기본색 밝기 배율 — 벽/천장은 WALL_TONE으로 눌러 주변광 클리핑을 막는다.
        /// </summary>
        private static Material MakeMatteInstance(Material source, float tone = 1f)
        {
            var instance = new Material(source);
            instance.SetFloat("_Glossiness", 0f);
            instance.SetFloat("_Metallic", 0f);
            Color color = instance.color;
            instance.color = new Color(color.r * tone, color.g * tone, color.b * tone, color.a);
            return instance;
        }

        // ── 실내 주변광 전환 ─────────────────────────────────────────────────
        // 방은 밀폐된 실내인데 씬 전역 주변광은 스카이박스(밝은 하늘색)라, 흰 벽이 하늘빛
        // 주변광을 그대로 받아 하얗게 날아가 보였다("벽 반대편이 하얗다"). 플레이어가 방에
        // 있는 동안만 주변광을 무채색 실내 톤(Flat)으로 바꾸고, 나가면 원래대로 되돌린다.
        // (DayNightVisuals는 ambientIntensity만 만지고, Flat 모드는 그 값의 영향을 받지 않는다)

        /// <summary>방에 있는 동안 쓰는 실내 주변광 색 — 무채색이라 벽지 색이 그대로 보인다.</summary>
        private static readonly Color INTERIOR_AMBIENT = new Color(0.42f, 0.42f, 0.44f);

        /// <summary>
        /// 방에 있는 동안 보장하는 최소 그림자 거리(m). 그래픽 품질 프리셋에 따라 그림자 거리가
        /// 20m까지 내려가는데, 확장한 방(대각선 ~26m)의 먼 벽이 그 밖으로 나가면 그림자가
        /// 걷혀 태양 직사광을 그대로 받아 하얗게 탄다("방 끝 벽이 밝다"의 원인).
        /// 방 대각선 + 카메라 여유를 덮는 값으로 잡는다.
        /// </summary>
        private const float INTERIOR_SHADOW_DISTANCE = 45f;

        private bool _interiorAmbientActive;
        private UnityEngine.Rendering.AmbientMode _savedAmbientMode;
        private Color _savedAmbientLight;
        private float _savedShadowDistance;

        /// <summary>
        /// 플레이어의 방 출입 상태 변화를 감지해 주변광·그림자 거리를 실내/실외 모드로 전환한다.
        /// (방 안에서 그래픽 품질을 바꾸면 나갈 때 이전 프리셋의 그림자 거리로 복원되는 사소한
        /// 어긋남이 있지만, 품질 프리셋을 다시 고르면 바로잡히므로 감수한다)
        /// </summary>
        private void UpdateInteriorAmbient()
        {
            bool inRoom = _home != null && _home.IsInRoom;
            if (inRoom == _interiorAmbientActive)
            {
                return;
            }

            if (inRoom)
            {
                _savedAmbientMode = RenderSettings.ambientMode;
                _savedAmbientLight = RenderSettings.ambientLight;
                _savedShadowDistance = QualitySettings.shadowDistance;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = INTERIOR_AMBIENT;
                QualitySettings.shadowDistance = Mathf.Max(_savedShadowDistance, INTERIOR_SHADOW_DISTANCE);
            }
            else
            {
                RenderSettings.ambientMode = _savedAmbientMode;
                RenderSettings.ambientLight = _savedAmbientLight;
                QualitySettings.shadowDistance = _savedShadowDistance;
            }
            _interiorAmbientActive = inRoom;
        }

        private void OnDisable()
        {
            // 방 안에서 오브젝트가 꺼져도(씬 정리 등) 실내 모드가 남지 않게 복원한다
            if (_interiorAmbientActive)
            {
                RenderSettings.ambientMode = _savedAmbientMode;
                RenderSettings.ambientLight = _savedAmbientLight;
                QualitySettings.shadowDistance = _savedShadowDistance;
                _interiorAmbientActive = false;
            }
        }

        // ── 플레이어 방 이탈 방어 ───────────────────────────────────────────
        // 가구-벽 좁은 틈에 끼는 등 어떤 경로로든 CharacterController가 벽 밖으로 밀려나도
        // 다음 프레임에 방 안으로 되민다. 방의 문은 조준+F 텔레포트라서(걸어서 나가는 경로가
        // 없다) 방 안에 있는 동안 항상 클램프해도 정상 흐름을 막지 않는다.

        private CharacterController _playerController;

        /// <summary>방에 있는 동안 플레이어 좌표를 방 내부(벽 안쪽 - 캡슐 여유)로 강제한다.</summary>
        private void ClampPlayerInsideRoom()
        {
            if (_home == null || !_home.IsInRoom || _itemPickup == null)
            {
                return;
            }

            Transform playerTransform = _itemPickup.transform;
            Vector3 local = transform.InverseTransformPoint(playerTransform.position);
            float limit = RoomHalf - PLAYER_CLAMP_MARGIN;
            float clampedX = Mathf.Clamp(local.x, -limit, limit);
            float clampedZ = Mathf.Clamp(local.z, -limit, limit);
            if (clampedX == local.x && clampedZ == local.z)
            {
                return;
            }

            // CharacterController는 내부 위치 캐시가 있어 끄고 옮겨야 확실히 반영된다
            if (_playerController == null)
            {
                _playerController = _itemPickup.GetComponent<CharacterController>();
            }
            Vector3 corrected = transform.TransformPoint(new Vector3(clampedX, local.y, clampedZ));
            if (_playerController != null)
            {
                bool wasEnabled = _playerController.enabled;
                _playerController.enabled = false;
                playerTransform.position = corrected;
                _playerController.enabled = wasEnabled;
            }
            else
            {
                playerTransform.position = corrected;
            }
        }

        /// <summary>
        /// 고스트 배치 대상 여부 — 가구·펫은 놓고, 시공 자재(벽지/바닥재/창문/커튼)와
        /// 소모품(펫 사료)은 "바르기/먹이기" 규약이라 제외한다.
        /// </summary>
        public static bool IsGhostPlaceable(string itemName)
        {
            // 주의: "Pet_FoodBowl"(그릇, 배치 대상)이 "Pet_Food"(사료, 소모품) 접두사에 걸리므로
            // 사료 제외는 그릇이 아닐 때만 적용한다
            bool isPetFood = itemName.StartsWith(PET_FOOD_NAME) && !itemName.StartsWith(FOOD_BOWL_PREFIX);
            return (itemName.StartsWith(FURNITURE_PREFIX) || itemName.StartsWith(PET_PREFIX))
                   && !itemName.StartsWith(WALLPAPER_NAME)
                   && !itemName.StartsWith(FLOOR_ROLL_NAME)
                   && !itemName.StartsWith(WINDOW_ITEM_NAME)
                   && !itemName.StartsWith(CURTAIN_PREFIX)
                   && !isPetFood;
        }

        private void Update()
        {
            UpdateInteriorAmbient();
            ClampPlayerInsideRoom();

            if (_itemPickup == null)
            {
                return;
            }

            PickupableItem held = _playerActor.IsHoldingItem ? _playerActor.HeldItem : null;
            bool isFurniture = held != null && IsGhostPlaceable(held.name);
            bool inRoom = _home == null || _home.IsInRoom;

            // 방 안에서 가구를 들고 있는 동안(구매 직후 포함)은 곧바로 가설치 상태다 —
            // 손 실물 대신 조준 지점에 고스트만 세워 시야를 가리지 않는다
            if (isFurniture && inRoom)
            {
                UpdateGhost(held);
            }
            else
            {
                ClearGhost();
            }

            HandleFurnitureKey(held, isFurniture, inRoom);

            if (!Input.GetKeyDown(Scripts.KeyBindings.ResolveInteract(_interactKey)))
            {
                return;
            }

            // 같은 프레임의 F를 앉기/일어나기(Player_Sitting)가 소비했으면 시공/급식으로 새지 않는다
            if (Scripts.Player_Sitting.ConsumedThisFrame)
            {
                return;
            }

            // 같은 프레임의 F를 줍기가 이미 썼다면 배치로 이어가지 않는다.
            // 실행 순서가 앞인 Player_ItemPickup(150)이 방금 집어 손에 들린 가구를
            // 살아 있는 그 F로 도로 놓아 버려, 배치된 가구를 F로 집어 옮길 수 없게 된다.
            if (Scripts.Player_ItemPickup.PickupConsumedThisFrame)
            {
                return;
            }

            // 가구를 들고 배치 중이면 이 F는 배치 몫이다 — 다른 가구를 조준하고 있어도 양보하지 않는다.
            // (양보하면 "놓으려던 F"가 조준한 가구를 집는 동작으로 새어 나간다)
            // 배치 중이 아닐 때만, 같은 프레임의 F가 줍기로 소비됐는지 확인한다 (스테이션 공통 가드)
            if (held == null || (!IsPlacingFurniture && _itemPickup.CurrentPickupCandidate != null))
            {
                return;
            }

            // 바닥재는 바닥을 조준했을 때만 "시공"으로 처리한다 (벽지와 동일 규약)
            if (held.name.StartsWith(FLOOR_ROLL_NAME))
            {
                if (_floor != null && IsAimingAtFloor())
                {
                    _interactConsumedFrame = Time.frameCount;
                    ApplyFloorColor(held);
                }
                return;
            }

            // 벽지는 벽을 조준했을 때만 "시공"으로 처리한다
            if (held.name.StartsWith(WALLPAPER_NAME))
            {
                if (TryGetAimedWall(out Renderer wall, out _, out _))
                {
                    _interactConsumedFrame = Time.frameCount;
                    ApplyWallpaper(wall, held);
                }
                return;
            }

            // 커튼 키트: 설치된 창문을 조준하고 F → 그 창문에 커튼을 단다 (색 교체 가능)
            if (held.name.StartsWith(CURTAIN_PREFIX))
            {
                HandleCurtainInstall(held);
                return;
            }

            // 펫 사료: 사료 그릇을 조준하고 F → 밥 담기.
            // 그릇(Pet_FoodBowl)도 같은 접두사로 시작하므로 제외해야 그릇의 F 바닥 배치가 산다
            if (held.name.StartsWith(PET_FOOD_NAME) && !held.name.StartsWith(FOOD_BOWL_PREFIX))
            {
                HandleFeeding(held);
                return;
            }

            // (가구 확정 배치는 F가 아니라 가구 키(B)의 몫이다 — HandleFurnitureKey 참고)
        }

        /// <summary>
        /// 가구 키(E) 처리 — 가구를 들고 있으면(구매 직후 포함, 가설치 고스트 표시 중) 설치 확정,
        /// 빈손이면 조준한 배치 가구/펫을 회수해 다시 가설치 상태로 만든다(위치 변경).
        /// F는 앉기 등 가구 상호작용 몫으로 비워 둔다. 빈손 한정 회수라 트레이 번호 수정 E와도 겹치지 않는다.
        /// </summary>
        private void HandleFurnitureKey(PickupableItem held, bool isFurniture, bool inRoom)
        {
            if (Scripts.KeyBindings.GameplayInputLocked || !Input.GetKeyDown(_furnitureKey))
            {
                return;
            }

            // 앉아 있는 동안에는 가구를 회수/설치하지 않는다 — 깔고 앉은 가구가 뽑히는 것 방지
            if (Scripts.Player_Sitting.IsSeated)
            {
                return;
            }

            if (isFurniture)
            {
                if (!inRoom)
                {
                    ScreenToast.Show("가구는 방 안에서만 배치할 수 있습니다");
                    return;
                }

                if (_ghost != null && _ghostPlaceable)
                {
                    if (_ghostBlocked)
                    {
                        ScreenToast.Show("다른 가구와 겹쳐서 놓을 수 없습니다");
                        return;
                    }
                    _interactConsumedFrame = Time.frameCount;
                    PlaceFurnitureAtGhost(held); // 가설치 고스트 자리에 설치 확정
                }
                return;
            }

            // 빈손 E: 조준한 배치 가구/펫을 회수한다 — 곧바로 가설치 상태가 되어 위치를 바꿀 수 있다
            if (held != null)
            {
                return;
            }

            // 설치된 커튼을 조준한 빈손 E → 커튼을 걷고 같은 색 키트를 손에 돌려준다.
            // 커튼은 창문 어셈블리의 일부(PickupableItem이 아님)라 아래 가구 회수 경로에 걸리지 않으므로
            // 먼저 확인한다.
            WindowData curtained = TryGetAimedWindow();
            if (curtained != null && curtained.hasCurtain)
            {
                RemoveCurtain(curtained);
                return;
            }

            PickupableItem aimed = GetAimedPlaceableItem();
            if (aimed == null)
            {
                return;
            }

            if (_itemPickup.TryGiveItem(aimed))
            {
                aimed.OriginReturnEnabled = false;
            }
            else
            {
                ScreenToast.Show("인벤토리가 가득 찼습니다");
            }
        }

        /// <summary>화면 중앙 레이가 가리키는, 회수 가능한 배치 가구/펫을 찾는다. 없으면 null.</summary>
        private PickupableItem GetAimedPlaceableItem()
        {
            if (_camera == null)
            {
                return null;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            PickupableItem aimed = hit.collider.GetComponentInParent<PickupableItem>();
            if (aimed == null)
            {
                return null;
            }

            // 커튼 키트는 고스트 배치 대상이 아니지만(창문에 F로 다는 시공 자재), 바닥에 내려둔
            // 키트는 다른 가구와 똑같이 E로 집을 수 있어야 한다 — 줍기만 F로 달라지면 헷갈린다
            return IsGhostPlaceable(aimed.name) || aimed.name.StartsWith(CURTAIN_PREFIX) ? aimed : null;
        }

        /// <summary>
        /// 설치된 커튼을 걷어 같은 색 키트를 손에 돌려준다 (가구 회수와 같은 규약).
        /// 색은 창문에 기록된 천 색으로 팔레트를 역조회해 되찾는다.
        /// </summary>
        private void RemoveCurtain(WindowData window)
        {
            string kitName = RoomExtraCatalog.FindCurtainTemplateName(window.curtainColor);
            GameObject template = FindPrefab(kitName);
            if (template == null)
            {
                ScreenToast.Show("커튼 키트를 찾지 못했습니다");
                return;
            }

            GameObject kit = Instantiate(template, _itemPickup.transform.position + Vector3.up, Quaternion.identity);
            kit.name = kitName;   // "(Clone)" 접미사 제거 — 이름 규약 유지
            kit.SetActive(true);  // 카탈로그 템플릿은 비활성 상태라 복제본을 깨워야 한다

            PickupableItem pickupable = kit.GetComponent<PickupableItem>();
            if (pickupable == null)
            {
                pickupable = kit.AddComponent<PickupableItem>();
            }
            pickupable.OriginReturnEnabled = false;

            // 손이 가득 차면 커튼을 그대로 둔다 — 창문에서 떼어놓고 키트를 잃어버리면 안 된다
            if (!_itemPickup.TryGiveItem(pickupable))
            {
                Destroy(kit);
                ScreenToast.Show("인벤토리가 가득 찼습니다");
                return;
            }

            _interactConsumedFrame = Time.frameCount;
            window.hasCurtain = false;
            RebuildWindowWall(window.wallIndex);
            ScreenToast.Show("커튼을 걷었습니다");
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
                // 처음 꺼낼 때는 지금 보는 방향에서 가장 가까운 직각으로 세운다.
                // 시선 각도(임의 값)를 그대로 쓰면 이후 스텝을 아무리 돌려도 정각에 떨어지지 않아
                // 가구를 벽과 나란히(일자로) 놓을 수 없다.
                float lookYaw = _camera != null ? _camera.transform.eulerAngles.y : 0f;
                _ghostYaw = Mathf.Round(lookYaw / 90f) * 90f;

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
                // 고스트 위에서 행동 스크립트(Pet 등)가 살아 움직이면 안 된다 — 미리보기는 정지 화면이다
                foreach (MonoBehaviour behaviour in _ghost.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    behaviour.enabled = false;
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
                _ghostTintBlocked = false; // 새 고스트는 파란(배치 가능) 색으로 시작한다
            }

            // 손에 든 실물은 숨긴다 (같은 물건이 손과 바닥에 겹쳐 보이는 것을 막는다)
            HideHeldVisual(held);
            IsPlacingFurniture = true;

            // 마우스 휠로 ROTATE_STEP씩 돌린다 (슬롯 전환은 Player_ItemPickup이 양보한다)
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

            // 벽·가구 옆면(수직면)을 맞힌 경우: 그 지점을 그대로 쓰면 고스트가 벽 쪽으로
            // 확 딸려가므로, 맞은 지점 바로 앞을 바닥으로 내려 투영해 배치점으로 삼는다
            Vector3 anchor = surface.point;
            if (surface.normal.y < 0.5f)
            {
                Vector3 probe = surface.point + surface.normal * 0.06f + Vector3.up * 0.05f;
                if (Physics.Raycast(probe, Vector3.down, out RaycastHit floorHit, 6f, ~0, QueryTriggerInteraction.Ignore)
                    && IsPlaceableSpot(floorHit.point))
                {
                    anchor = floorHit.point;
                }
                else
                {
                    _ghostPlaceable = false;
                    _ghost.SetActive(false);
                    return;
                }
            }

            _ghost.transform.rotation = Quaternion.Euler(0f, _ghostYaw, 0f);
            _ghost.transform.position = anchor;
            AlignBottomTo(_ghost.transform, anchor.y);

            // 벽 관통만 클램프하고(그 외 위치 이동 없음 = 쏠림 없음),
            // 기존 가구/펫과 겹칠 때만 설치를 막고 고스트를 경고색으로 바꾼다
            KeepGhostInsideRoom(_ghost.transform);
            _ghostBlocked = GhostOverlapsPlacedItems();
            ApplyGhostTint(_ghostBlocked);
        }

        // OverlapBox 결과 버퍼 — 매 프레임 배열을 새로 만들지 않는다 (Update 경로 할당 금지)
        private static readonly Collider[] _overlapResults = new Collider[16];

        /// <summary>
        /// 고스트가 이미 배치된 가구/펫과 겹치는지 판정한다. 고스트 렌더러 합산 바운드를
        /// 살짝(5cm) 줄여 검사하므로 딱 붙여 놓는 배치는 허용된다.
        /// 벽·바닥 등 PickupableItem이 아닌 콜라이더는 겹침으로 보지 않는다.
        /// </summary>
        private bool GhostOverlapsPlacedItems()
        {
            Renderer[] renderers = _ghost.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return false;
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            Vector3 shrunkExtents = Vector3.Max(bounds.extents - new Vector3(0.05f, 0.05f, 0.05f), Vector3.zero);
            int count = Physics.OverlapBoxNonAlloc(bounds.center, shrunkExtents, _overlapResults, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                PickupableItem item = _overlapResults[i].GetComponentInParent<PickupableItem>();
                if (item == null)
                {
                    continue;
                }
                if (item.name.StartsWith(FURNITURE_PREFIX) || item.name.StartsWith(PET_PREFIX))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>고스트 전체 렌더러의 색을 배치 가능(파랑)/겹침 경고(빨강)로 전환한다.</summary>
        private void ApplyGhostTint(bool blocked)
        {
            if (_ghost == null || blocked == _ghostTintBlocked)
            {
                return;
            }
            _ghostTintBlocked = blocked;

            Material tint = blocked ? GetGhostBlockedMaterial() : GetGhostMaterial();
            foreach (Renderer renderer in _ghost.GetComponentsInChildren<Renderer>())
            {
                var materials = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = tint;
                }
                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>겹침 경고용 반투명 빨간 머티리얼을 1회만 만들어 재사용한다.</summary>
        private Material GetGhostBlockedMaterial()
        {
            if (_ghostBlockedMaterial != null)
            {
                return _ghostBlockedMaterial;
            }
            _ghostBlockedMaterial = new Material(GetGhostMaterial());
            _ghostBlockedMaterial.color = GHOST_BLOCKED_COLOR;
            return _ghostBlockedMaterial;
        }

        /// <summary>
        /// 고스트가 방을 벗어나면 안쪽으로 되돌린다(벽 관통 방지 클램프).
        /// 이 클램프 외에는 위치를 일절 옮기지 않는다 — 조준한 곳 그대로 놓인다.
        /// </summary>
        private void KeepGhostInsideRoom(Transform target)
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

            shift.x = ClampAxis(localCenter.x, extents.x, RoomHalf);
            shift.z = ClampAxis(localCenter.z, extents.z, RoomHalf);
            target.position += transform.TransformVector(shift);
        }

        /// <summary>한 축에서 벽을 넘어간 만큼만 방 안쪽으로 되돌리는 보정량을 준다 (그 외에는 0).</summary>
        private static float ClampAxis(float center, float extent, float roomHalf)
        {
            float positiveGap = roomHalf - (center + extent); // +쪽 벽까지 남은 틈
            float negativeGap = (center - extent) + roomHalf;  // -쪽 벽까지 남은 틈

            if (positiveGap < 0f)
            {
                return positiveGap;      // 벽을 넘어갔다 — 안쪽으로 되돌린다
            }
            if (negativeGap < 0f)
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
            _ghostBlocked = false;
            _ghostTintBlocked = false;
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
            return Physics.Raycast(aimRay, out hit, AimDistance, ~0, QueryTriggerInteraction.Ignore)
                && IsPlaceableSpot(hit.point);
        }

        /// <summary>
        /// 가구를 놓을 수 있는 지점인지 — 벽 안쪽 면 기준의 엄격한 판정.
        /// 저장용 IsInsideRoom은 여유를 2m나 두는데(넓힌 방에서 가구가 저장에서 누락되지 않게),
        /// 그 판정을 배치에 그대로 쓰면 문틈·창 너머의 벽 바깥 지점까지 앵커로 통과한다.
        /// 그러면 이어지는 KeepGhostInsideRoom 클램프가 그 지점을 방 안으로 끌어당기면서
        /// 고스트가 조준한 곳이 아니라 옆으로 훌쩍 이동한 것처럼 보였다 (가장자리 조준 시 튐).
        /// 여기서 미리 걸러 두면 방 밖을 조준했을 때는 고스트가 뜨지 않고 그대로 사라진다.
        /// </summary>
        private bool IsPlaceableSpot(Vector3 worldPosition)
        {
            // 벽 안쪽 면에 정확히 붙은 바닥 지점이 부동소수 오차로 튕겨 나가지 않게 아주 얇은 여유만 둔다
            const float EDGE_EPSILON = 0.05f;
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return Mathf.Abs(local.x) <= RoomHalf + EDGE_EPSILON
                && Mathf.Abs(local.z) <= RoomHalf + EDGE_EPSILON
                && local.y > -2f && local.y < WALL_HEIGHT + 2f;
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

        /// <summary>
        /// 화면 중앙 레이가 이 방의 벽 중 하나에 닿았으면 그 벽 렌더러와 인덱스를 돌려준다.
        /// 창문 시공으로 분할된 벽은 원래 렌더러가 꺼져 있으므로, 분할 조각(Segments) 히트도
        /// 그 벽으로 간주한다 — 벽지 바르기가 분할 벽에서도 그대로 동작하게 하는 매핑이다.
        /// </summary>
        private bool TryGetAimedWall(out Renderer wall, out int wallIndex, out RaycastHit wallHit)
        {
            wall = null;
            wallIndex = -1;
            wallHit = default;
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            for (int i = 0; i < _walls.Count; i++)
            {
                bool isWallItself = hit.collider.transform == _walls[i].transform;
                bool isSegment = _windowContainers[i] != null &&
                                 hit.collider.transform.IsChildOf(_windowContainers[i].transform) &&
                                 hit.collider.transform.parent != null &&
                                 hit.collider.transform.parent.name == "Segments";
                if (isWallItself || isSegment)
                {
                    wall = _walls[i];
                    wallIndex = i;
                    wallHit = hit;
                    return true;
                }
            }
            return false;
        }

        // ─────────────────────── 방 확장 ───────────────────────

        /// <summary>
        /// 현재 확장 단계에 맞춰 바닥·천장·벽 4면·문의 크기와 위치를 다시 잡는다.
        /// 벽은 바깥으로 밀려나고, 밀려난 만큼 바닥/천장 슬래브와 벽의 길이 방향 스케일이 함께 늘어난다.
        /// </summary>
        private void ApplyRoomSize()
        {
            float wallCenter = BASE_WALL_CENTER + _expandLevel * EXPAND_STEP;
            float slab = BASE_SLAB_SIZE + _expandLevel * EXPAND_STEP * 2f;

            if (_floor != null)
            {
                Transform t = _floor.transform;
                t.localScale = new Vector3(slab, t.localScale.y, slab);
            }
            if (_ceiling != null)
            {
                _ceiling.localScale = new Vector3(slab, _ceiling.localScale.y, slab);
            }

            foreach (Renderer wall in _walls)
            {
                Transform t = wall.transform;
                Vector3 position = t.localPosition;
                bool runsAlongX = t.localScale.x > t.localScale.z; // N/S 벽은 x축으로 길다

                if (runsAlongX)
                {
                    position.z = Mathf.Sign(position.z) * wallCenter;
                    t.localScale = new Vector3(slab, WALL_HEIGHT, WALL_THICKNESS);
                }
                else
                {
                    position.x = Mathf.Sign(position.x) * wallCenter;
                    t.localScale = new Vector3(WALL_THICKNESS, WALL_HEIGHT, slab);
                }
                t.localPosition = position;
            }

            // 문은 남쪽(-z) 벽 안쪽 면에 붙어 있으므로 벽을 따라 함께 밀려난다
            if (_door != null)
            {
                Vector3 doorPosition = _door.localPosition;
                doorPosition.z = -(wallCenter - WALL_THICKNESS * 0.5f) + DOOR_INSET;
                _door.localPosition = doorPosition;
            }

            // 벽 크기·위치가 바뀌었으니 창문이 난 벽의 분할 지오메트리도 다시 짓는다
            RebuildAllWindowWalls();
        }

        // ─────────────────────── 창문/커튼 시공 ───────────────────────

        /// <summary>
        /// 창문 구매 시 자동 시공 (상점이 결제 후 호출한다).
        /// 배정 규칙: 빈 벽(북→동→서 순) 중앙에 먼저 하나씩 → 모든 벽에 1개씩 차면
        /// 다시 첫 벽부터 중앙 창을 양옆 2개로 벌린다. 문이 있는 남쪽 벽은 제외.
        /// 자리가 없으면 false와 사유를 돌려준다 (상점이 환불한다).
        /// </summary>
        public bool TryBuyWindow(out string failReason)
        {
            failReason = null;
            var order = new List<int>();
            foreach (string wallName in WINDOW_WALL_ORDER)
            {
                for (int i = 0; i < _walls.Count; i++)
                {
                    if (_walls[i].name == wallName)
                    {
                        order.Add(i);
                    }
                }
            }

            // 1차: 창문이 없는 벽의 중앙
            foreach (int wallIndex in order)
            {
                if (FindWindows(wallIndex).Count == 0)
                {
                    _windows.Add(new WindowData { wallIndex = wallIndex, offset = 0f });
                    RebuildWindowWall(wallIndex);
                    return true;
                }
            }

            // 2차: 창문이 1개인 벽 — 기존 중앙 창(커튼 상태 유지)을 왼쪽으로 밀고 오른쪽에 하나 추가
            foreach (int wallIndex in order)
            {
                List<WindowData> existing = FindWindows(wallIndex);
                if (existing.Count == 1)
                {
                    existing[0].offset = -WINDOW_PAIR_OFFSET;
                    _windows.Add(new WindowData { wallIndex = wallIndex, offset = WINDOW_PAIR_OFFSET });
                    RebuildWindowWall(wallIndex);
                    return true;
                }
            }

            failReason = "모든 벽에 창문이 가득 찼습니다";
            return false;
        }

        /// <summary>커튼 키트 장착 처리 — 설치된 창문(프레임/유리)을 조준한 F에서 호출된다.</summary>
        private void HandleCurtainInstall(PickupableItem held)
        {
            WindowData window = TryGetAimedWindow();
            if (window == null)
            {
                ScreenToast.Show("설치된 창문을 조준하고 F를 누르세요");
                return;
            }

            _interactConsumedFrame = Time.frameCount;

            // 커튼 색은 키트의 천("Fabric" 파츠) 색을 그대로 쓴다 — 색상별 품목이 같은 코드로 동작한다.
            // 첫 렌더러를 읽으면 봉(갈색)이 걸릴 수 있어 반드시 이름으로 찾는다.
            Transform fabricPart = held.transform.Find("Fabric");
            Renderer fabric = fabricPart != null ? fabricPart.GetComponent<Renderer>() : held.GetComponentInChildren<Renderer>();
            window.hasCurtain = true;
            window.curtainColor = fabric != null ? fabric.sharedMaterial.color : Color.white;
            RebuildWindowWall(window.wallIndex);

            ConsumeHeldItem();
            ScreenToast.Show("커튼을 달았습니다");
        }

        /// <summary>화면 중앙 레이가 설치된 창문의 프레임/유리에 닿았으면 그 창문 데이터를 돌려준다.</summary>
        private WindowData TryGetAimedWindow()
        {
            if (_camera == null)
            {
                return null;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            for (int i = 0; i < _windowContainers.Length; i++)
            {
                if (_windowContainers[i] == null)
                {
                    continue;
                }
                // 구멍 노드는 "Hole_n"으로 만들어지며, n은 오프셋 오름차순 창문 목록과 1:1이다
                List<WindowData> wallWindows = FindWindows(i);
                for (int n = 0; n < wallWindows.Count; n++)
                {
                    Transform hole = _windowContainers[i].transform.Find("Hole_" + n);
                    if (hole != null && hit.collider.transform.IsChildOf(hole))
                    {
                        return wallWindows[n];
                    }
                }
            }
            return null;
        }

        /// <summary>지정한 벽의 창문 목록을 오프셋 오름차순으로 돌려준다 (벽당 최대 2개).</summary>
        private List<WindowData> FindWindows(int wallIndex)
        {
            var result = new List<WindowData>();
            foreach (WindowData window in _windows)
            {
                if (window.wallIndex == wallIndex)
                {
                    result.Add(window);
                }
            }
            result.Sort((a, b) => a.offset.CompareTo(b.offset));
            return result;
        }

        /// <summary>손에 든 시공 자재/소모품을 꺼내 파괴한다 (벽지 소모와 같은 규약).</summary>
        private void ConsumeHeldItem()
        {
            PickupableItem consumed = _playerActor.TakeHeldItem();
            if (consumed != null)
            {
                Destroy(consumed.gameObject);
            }
        }

        /// <summary>창문이 난 모든 벽의 분할 지오메트리를 다시 짓는다 (확장/복원 직후).</summary>
        private void RebuildAllWindowWalls()
        {
            if (_windowContainers == null)
            {
                return; // Start 이전 (복원 경로에서는 호출되지 않지만 방어)
            }
            for (int i = 0; i < _walls.Count; i++)
            {
                RebuildWindowWall(i);
            }
        }

        /// <summary>
        /// 벽 하나를 창문 상태에 맞춰 재구성한다.
        /// 창문이 있으면: 원래 벽 렌더러/콜라이더를 끄고, 구멍들을 남긴 조각 벽 + 창문별
        /// 프레임/유리/채광 라이트(+커튼)를 컨테이너로 조립한다. 조각은 벽의 인스턴스
        /// 머티리얼을 공유하므로 벽지를 바르면 조각도 함께 물든다. 창문이 없으면 원래 벽으로 되돌린다.
        /// </summary>
        private void RebuildWindowWall(int wallIndex)
        {
            if (_windowContainers[wallIndex] != null)
            {
                Destroy(_windowContainers[wallIndex]);
                _windowContainers[wallIndex] = null;
            }

            Renderer wall = _walls[wallIndex];
            Collider wallCollider = wall.GetComponent<Collider>();
            List<WindowData> wallWindows = FindWindows(wallIndex);

            bool hasWindow = wallWindows.Count > 0;
            wall.enabled = !hasWindow;
            if (wallCollider != null)
            {
                wallCollider.enabled = !hasWindow;
            }
            if (!hasWindow)
            {
                return;
            }

            Transform wallTransform = wall.transform;
            bool runsAlongX = wallTransform.localScale.x > wallTransform.localScale.z;
            float length = runsAlongX ? wallTransform.localScale.x : wallTransform.localScale.z;
            float across = runsAlongX ? wallTransform.localPosition.z : wallTransform.localPosition.x;

            // 오프셋 한계 보정: 모서리 여백 확보 (남쪽 벽은 구 세이브 호환 — 문과 겹치지 않게 중앙 회피)
            float maxOffset = length * 0.5f - WINDOW_WIDTH * 0.5f - WINDOW_EDGE_MARGIN;
            foreach (WindowData window in wallWindows)
            {
                window.offset = Mathf.Clamp(window.offset, -maxOffset, maxOffset);
                if (wall.name == "Wall_S")
                {
                    const float doorClearance = 2.4f; // 문 반폭(0.9) + 창 반폭(1.3) + 여유
                    float side = window.offset >= 0f ? 1f : -1f;
                    window.offset = side * Mathf.Clamp(Mathf.Max(Mathf.Abs(window.offset), doorClearance), doorClearance, maxOffset);
                }
            }
            wallWindows.Sort((a, b) => a.offset.CompareTo(b.offset)); // 보정 후 순서 재확정 (Hole_n 매핑 기준)

            var container = new GameObject("WindowWall_" + wall.name);
            container.transform.SetParent(transform, false);
            _windowContainers[wallIndex] = container;

            var segments = new GameObject("Segments");
            segments.transform.SetParent(container.transform, false);

            float wallBottom = wallTransform.localPosition.y - WALL_HEIGHT * 0.5f;
            float wallTop = wallTransform.localPosition.y + WALL_HEIGHT * 0.5f;
            float sillY = wallBottom + WINDOW_SILL;
            float headY = sillY + WINDOW_HEIGHT;

            // 구멍들을 왼쪽부터 훑으며 조각을 깐다: [벽끝~구멍] 전체 높이 조각 + 구멍 위/아래 조각 반복
            float cursor = -length * 0.5f;
            foreach (WindowData window in wallWindows)
            {
                float holeLeft = window.offset - WINDOW_WIDTH * 0.5f;
                float holeRight = window.offset + WINDOW_WIDTH * 0.5f;

                AddWallSegment(segments, wall, runsAlongX, across,
                    (cursor + holeLeft) * 0.5f, holeLeft - cursor,
                    wallTransform.localPosition.y, WALL_HEIGHT);
                AddWallSegment(segments, wall, runsAlongX, across,
                    window.offset, WINDOW_WIDTH, (wallBottom + sillY) * 0.5f, WINDOW_SILL);
                AddWallSegment(segments, wall, runsAlongX, across,
                    window.offset, WINDOW_WIDTH, (headY + wallTop) * 0.5f, wallTop - headY);
                cursor = holeRight;
            }
            AddWallSegment(segments, wall, runsAlongX, across,
                (cursor + length * 0.5f) * 0.5f, length * 0.5f - cursor,
                wallTransform.localPosition.y, WALL_HEIGHT);

            for (int n = 0; n < wallWindows.Count; n++)
            {
                BuildWindowHole(container, runsAlongX, across, wallWindows[n], n, sillY, headY);
            }
        }

        /// <summary>창문 하나의 구멍 어셈블리(프레임 4개 + 유리 + 채광 라이트 + 커튼)를 조립한다.</summary>
        private void BuildWindowHole(GameObject container, bool runsAlongX, float across,
            WindowData window, int holeIndex, float sillY, float headY)
        {
            float holeLeft = window.offset - WINDOW_WIDTH * 0.5f;
            float holeRight = window.offset + WINDOW_WIDTH * 0.5f;

            // 이름 뒤 인덱스는 커튼 조준 판정(TryGetAimedWindow)이 창문 목록과 맞춰 보는 기준
            var hole = new GameObject("Hole_" + holeIndex);
            hole.transform.SetParent(container.transform, false);

            var frameColor = new Color(0.9f, 0.91f, 0.93f);
            float frameDepth = WALL_THICKNESS + 0.18f;
            AddBox(hole, PlaceOnWall(runsAlongX, window.offset, headY, across),
                WallScale(runsAlongX, WINDOW_WIDTH + WINDOW_FRAME * 2f, WINDOW_FRAME, frameDepth), frameColor);
            AddBox(hole, PlaceOnWall(runsAlongX, window.offset, sillY, across),
                WallScale(runsAlongX, WINDOW_WIDTH + WINDOW_FRAME * 2f, WINDOW_FRAME, frameDepth), frameColor);
            AddBox(hole, PlaceOnWall(runsAlongX, holeLeft, (sillY + headY) * 0.5f, across),
                WallScale(runsAlongX, WINDOW_FRAME, WINDOW_HEIGHT, frameDepth), frameColor);
            AddBox(hole, PlaceOnWall(runsAlongX, holeRight, (sillY + headY) * 0.5f, across),
                WallScale(runsAlongX, WINDOW_FRAME, WINDOW_HEIGHT, frameDepth), frameColor);

            GameObject glass = AddBox(hole, PlaceOnWall(runsAlongX, window.offset, (sillY + headY) * 0.5f, across),
                WallScale(runsAlongX, WINDOW_WIDTH, WINDOW_HEIGHT, 0.06f), Color.white);
            glass.name = "Glass";
            glass.GetComponent<Renderer>().sharedMaterial = GetGlassMaterial();

            // 채광 라이트 — 실제 햇빛은 구멍을 통해 들어오지만, 그늘진 시간대에도 창가가 밝도록 보조한다
            var lightGo = new GameObject("WindowLight");
            lightGo.transform.SetParent(hole.transform, false);
            float inward = -Mathf.Sign(across) * (WALL_THICKNESS * 0.5f + 0.5f);
            lightGo.transform.localPosition = runsAlongX
                ? new Vector3(window.offset, sillY + WINDOW_HEIGHT * 0.6f, across + inward)
                : new Vector3(across + inward, sillY + WINDOW_HEIGHT * 0.6f, window.offset);
            Light windowLight = lightGo.AddComponent<Light>();
            windowLight.type = LightType.Point;
            // 창문이 여러 개면 라이트가 가산 누적된다 — 세게 주면 벽이 하얗게 타서
            // "안개 낀 것처럼 밝은 벽"이 되므로 은은한 보조광 수준으로 억제한다
            windowLight.range = 5.5f;
            windowLight.intensity = 0.45f;
            windowLight.color = new Color(1f, 0.97f, 0.9f);
            windowLight.shadows = LightShadows.None;

            // ── 커튼 (봉 + 양옆 천) ──
            if (window.hasCurtain)
            {
                var curtain = new GameObject("Curtain");
                curtain.transform.SetParent(hole.transform, false);
                float curtainAcross = across + -Mathf.Sign(across) * (WALL_THICKNESS * 0.5f + 0.16f);

                GameObject rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rod.name = "Rod";
                rod.transform.SetParent(curtain.transform, false);
                rod.transform.localPosition = PlaceOnWall(runsAlongX, window.offset, headY + 0.35f, curtainAcross);
                rod.transform.localScale = new Vector3(0.12f, (WINDOW_WIDTH + 1f) * 0.5f, 0.12f);
                rod.transform.localRotation = runsAlongX ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);
                ApplyMatteColor(rod, new Color(0.5f, 0.4f, 0.3f));

                float panelHeight = WINDOW_HEIGHT + 0.9f;
                float panelTop = headY + 0.3f;
                for (int side = -1; side <= 1; side += 2)
                {
                    GameObject panel = AddBox(curtain,
                        PlaceOnWall(runsAlongX, window.offset + side * (WINDOW_WIDTH * 0.5f + 0.05f), panelTop - panelHeight * 0.5f, curtainAcross),
                        WallScale(runsAlongX, WINDOW_WIDTH * 0.35f, panelHeight, 0.1f), window.curtainColor);
                    panel.name = "CurtainPanel";
                }
            }
        }

        /// <summary>벽 조각 큐브 하나를 만든다. 길이가 0 이하면(창문이 벽 끝에 닿음) 건너뛴다.</summary>
        private void AddWallSegment(GameObject parent, Renderer wall, bool runsAlongX, float across,
            float alongCenter, float alongLength, float yCenter, float height)
        {
            if (alongLength <= 0.01f || height <= 0.01f)
            {
                return;
            }

            GameObject segment = GameObject.CreatePrimitive(PrimitiveType.Cube);
            segment.name = "Seg";
            segment.transform.SetParent(parent.transform, false);
            segment.transform.localPosition = PlaceOnWall(runsAlongX, alongCenter, yCenter, across);
            segment.transform.localScale = WallScale(runsAlongX, alongLength, height, WALL_THICKNESS);
            // 벽의 인스턴스 머티리얼을 공유한다 — 벽지를 바르면 조각도 같은 색으로 물든다
            segment.GetComponent<Renderer>().sharedMaterial = wall.material;
        }

        /// <summary>벽 방향(along/y/across)을 방 로컬 좌표로 바꾼다.</summary>
        private static Vector3 PlaceOnWall(bool runsAlongX, float along, float y, float across)
        {
            return runsAlongX ? new Vector3(along, y, across) : new Vector3(across, y, along);
        }

        /// <summary>벽 방향 기준의 크기(길이·높이·두께)를 방 로컬 스케일로 바꾼다.</summary>
        private static Vector3 WallScale(bool runsAlongX, float along, float height, float thickness)
        {
            return runsAlongX ? new Vector3(along, height, thickness) : new Vector3(thickness, height, along);
        }

        /// <summary>단색 큐브 하나를 만든다 (프레임/커튼용 — 무광 인스턴스 머티리얼).</summary>
        private static GameObject AddBox(GameObject parent, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(parent.transform, false);
            box.transform.localPosition = localPosition;
            box.transform.localScale = localScale;
            ApplyMatteColor(box, color);
            return box;
        }

        private static void ApplyMatteColor(GameObject target, Color color)
        {
            var material = new Material(Shader.Find("Standard")) { color = color };
            material.SetFloat("_Glossiness", 0f);
            material.SetFloat("_Metallic", 0f);
            target.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>반투명 유리 머티리얼 (1회 생성 후 재사용).</summary>
        private Material GetGlassMaterial()
        {
            if (_glassMaterial != null)
            {
                return _glassMaterial;
            }

            _glassMaterial = new Material(Shader.Find("Standard"));
            _glassMaterial.color = new Color(0.75f, 0.88f, 1f, 0.16f);
            _glassMaterial.SetFloat("_Mode", 2f);
            _glassMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _glassMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _glassMaterial.SetInt("_ZWrite", 0);
            _glassMaterial.DisableKeyword("_ALPHATEST_ON");
            _glassMaterial.EnableKeyword("_ALPHABLEND_ON");
            _glassMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            _glassMaterial.renderQueue = 3000;
            return _glassMaterial;
        }

        // ─────────────────────── 펫 급식 ───────────────────────

        /// <summary>
        /// 펫 사료 F 처리 — 사료 그릇을 조준하면 밥을 담는다 (펫은 그릇에서 알아서 먹는다).
        /// 사료는 1끼 소모품이라 성공 시 손에서 사라진다.
        /// </summary>
        private void HandleFeeding(PickupableItem held)
        {
            if (_camera == null)
            {
                return;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // 사료 그릇 채우기 — 그릇의 Kibble 자식을 켜서 "밥이 담긴 상태"로 만든다
            PickupableItem aimedItem = hit.collider.GetComponentInParent<PickupableItem>();
            if (aimedItem != null && aimedItem.name.StartsWith(FOOD_BOWL_PREFIX))
            {
                Transform kibble = aimedItem.transform.Find("Kibble");
                if (kibble == null)
                {
                    return;
                }

                _interactConsumedFrame = Time.frameCount;
                if (kibble.gameObject.activeSelf)
                {
                    ScreenToast.Show("그릇에 이미 밥이 있습니다");
                    return;
                }

                kibble.gameObject.SetActive(true);
                ConsumeHeldItem();
                ScreenToast.Show("그릇에 밥을 담았습니다");
            }
        }

        /// <summary>
        /// 방을 한 단계 넓힌다. 최대 단계이거나 잔액이 부족하면 실패 사유를 담아 false를 반환한다.
        /// 상점 UI(RoomShopUI)가 호출한다.
        /// </summary>
        public bool TryExpandRoom(out string failReason)
        {
            if (_expandLevel >= MAX_EXPAND_LEVEL)
            {
                failReason = $"이미 최대 크기입니다 ({MAX_EXPAND_LEVEL}/{MAX_EXPAND_LEVEL})";
                return false;
            }

            if (!MoneyManager.TrySpend(EXPAND_PRICE))
            {
                failReason = $"잔액 부족 — ${EXPAND_PRICE} 필요 (보유 ${MoneyManager.Balance:0.##})";
                return false;
            }

            _expandLevel++;
            ApplyRoomSize();
            failReason = null;
            Debug.Log($"[RoomDecor] 방 확장 {_expandLevel}/{MAX_EXPAND_LEVEL} — 한 변 {RoomHalf * 2f:0.0}m");
            return true;
        }

        /// <summary>조준한 바닥에 롤의 색을 바르고 롤을 소모한다 (벽지와 같은 규약).</summary>
        private void ApplyFloorColor(PickupableItem roll)
        {
            Renderer rollRenderer = roll.GetComponentInChildren<Renderer>();
            _floor.material.color = rollRenderer != null ? rollRenderer.material.color : Color.white;

            PickupableItem consumed = _playerActor.TakeHeldItem();
            if (consumed != null)
            {
                Destroy(consumed.gameObject);
            }

            Debug.Log("[RoomDecor] 바닥재 시공 완료");
        }

        /// <summary>화면 중앙 레이가 이 방의 바닥을 조준 중인지 판정한다.</summary>
        private bool IsAimingAtFloor()
        {
            if (_camera == null || _floor == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore)
                   && hit.collider.transform == _floor.transform;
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
            data.expandLevel = _expandLevel;
            data.floorColor = _floor != null ? _floor.material.color : Color.white;
            data.windows = new List<WindowData>(_windows);
            data.storage = new List<StoredItem>(_storage); // 아직 안 꺼낸 보관함 재고

            // 방 안(자식 계층 무관)에 놓인 가구·펫을 위치로 훑어 수집한다.
            // 손에 든 것은 플레이어를 따라다니므로 제외한다 — 저장 후 방 밖에 복원되는 것을 막는다
            PickupableItem held = _playerActor != null && _playerActor.IsHoldingItem ? _playerActor.HeldItem : null;
            foreach (PickupableItem item in FindObjectsByType<PickupableItem>(FindObjectsSortMode.None))
            {
                bool saveTarget = item.name.StartsWith(FURNITURE_PREFIX) || item.name.StartsWith(PET_PREFIX);
                if (item == held || !saveTarget)
                {
                    continue;
                }
                if (!IsInsideRoom(item.transform.position))
                {
                    continue;
                }

                // 펫이면 배고픔 상태도 함께 남긴다 (가출 판정이 날짜를 넘어 이어지도록)
                Pet pet = item.GetComponent<Pet>();
                ItemTint tintMarker = item.GetComponent<ItemTint>();
                data.furniture.Add(new PlacedFurniture
                {
                    prefabName = item.name,
                    position = item.transform.position,
                    euler = item.transform.eulerAngles,
                    petHungryDays = pet != null ? pet.HungryDays : 0,
                    petFedToday = pet != null && pet.FedToday,
                    tint = tintMarker != null ? tintMarker.Value : new Color(0f, 0f, 0f, 0f),
                });
            }

            return JsonUtility.ToJson(data);
        }

        /// <summary>
        /// 저장된 벽 색이 "벽지를 바르지 않은 기본색"인지 판정한다.
        /// 원본 기본색(0.95 부근)과 톤다운된 기본색(×WALL_TONE) 둘 다 기본으로 본다 —
        /// 톤다운 도입 전/후 세이브가 섞여 있어도 벽지 색만 정확히 복원되게 하기 위함이다.
        /// </summary>
        private bool IsDefaultWallColor(Color saved)
        {
            return ColorsClose(saved, _wallDefaultColor)
                   || ColorsClose(saved, new Color(_wallDefaultColor.r * WALL_TONE, _wallDefaultColor.g * WALL_TONE, _wallDefaultColor.b * WALL_TONE));
        }

        private static bool ColorsClose(Color a, Color b)
        {
            const float epsilon = 0.02f;
            return Mathf.Abs(a.r - b.r) < epsilon && Mathf.Abs(a.g - b.g) < epsilon && Mathf.Abs(a.b - b.b) < epsilon;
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

            // 확장 단계: 세이브가 최대치보다 크더라도(밸런스 조정 등) 현재 상한으로 잘라 복원한다
            _expandLevel = Mathf.Clamp(data.expandLevel, 0, MAX_EXPAND_LEVEL);

            // 보관함 복원 — 보관함이 없던 시절의 세이브는 이 필드가 비어 있으므로 null 검사로 넘긴다
            _storage.Clear();
            if (data.storage != null)
            {
                _storage.AddRange(data.storage);
            }

            if (_floor != null && data.floorColor.a > 0f)
            {
                _floor.material.color = data.floorColor;
            }

            // 창문 복원 — 실제 지오메트리는 Start 말미의 ApplyRoomSize → RebuildAllWindowWalls가 짓는다
            _windows.Clear();
            if (data.windows != null)
            {
                foreach (WindowData window in data.windows)
                {
                    if (window != null && window.wallIndex >= 0 && window.wallIndex < _walls.Count
                        && FindWindows(window.wallIndex).Count < MAX_WINDOWS_PER_WALL)
                    {
                        _windows.Add(window);
                    }
                }
            }

            // 벽 색: 저장 당시보다 벽 수가 줄었을 수 있으므로 짧은 쪽에 맞춘다.
            // "벽지를 바른 적 없는 기본색"이 저장된 구 세이브는 건너뛴다 — 그대로 덮어쓰면
            // 톤다운 전의 밝은 기본색이 되살아나 벽이 다시 하얗게 타 보인다.
            int wallCount = Mathf.Min(_walls.Count, data.wallColors.Count);
            for (int i = 0; i < wallCount; i++)
            {
                if (IsDefaultWallColor(data.wallColors[i]))
                {
                    continue;
                }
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
                item.SetActive(true);    // 코드 카탈로그(RoomExtraCatalog) 템플릿은 비활성이라 복제본을 깨워야 한다

                PickupableItem pickupable = item.GetComponent<PickupableItem>();
                if (pickupable == null)
                {
                    pickupable = item.AddComponent<PickupableItem>();
                }
                pickupable.OriginReturnEnabled = false;

                // 펫이면 저장해 둔 배고픔 상태를 되살린다
                Pet pet = item.GetComponent<Pet>();
                if (pet != null)
                {
                    pet.RestoreHungerState(placed.petHungryDays, placed.petFedToday);
                }

                // 구매 시 고른 색이 있으면 되살린다 (알파 0 = 기본색)
                if (placed.tint.a > 0.5f)
                {
                    ApplyItemTint(item, placed.tint);
                }
            }

            Debug.Log($"[RoomDecor] 방 복원 — 벽 {wallCount}면, 가구 {data.furniture.Count}개, 창문 {_windows.Count}개");
        }

        /// <summary>
        /// 아이템에 플레이어가 고른 색을 입힌다 (펫 침대/사료 그릇 등).
        /// 파트의 원래 밝기에 따라 밝은 부분(쿠션 등)은 밝은 톤, 어두운 부분은 진한 톤으로 칠해
        /// 입체감을 유지한다. 담긴 사료(Kibble)는 색을 유지한다. 상점 구매와 세이브 복원이 공용한다.
        /// </summary>
        public static void ApplyItemTint(GameObject item, Color tint)
        {
            ItemTint marker = item.GetComponent<ItemTint>();
            if (marker == null)
            {
                marker = item.AddComponent<ItemTint>();
            }
            marker.Value = tint;

            foreach (Renderer partRenderer in item.GetComponentsInChildren<Renderer>(true))
            {
                if (partRenderer.name == "Kibble")
                {
                    continue;
                }
                bool bright = partRenderer.material.color.grayscale > 0.55f;
                Color applied = tint * (bright ? 1.2f : 0.85f);
                partRenderer.material.color = new Color(
                    Mathf.Clamp01(applied.r), Mathf.Clamp01(applied.g), Mathf.Clamp01(applied.b), 1f);
            }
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
            // 씬 배열에 없으면 코드 카탈로그(소파·펫 등 프리미티브 조립 품목)에서 찾는다
            return RoomExtraCatalog.FindTemplate(prefabName);
        }

        /// <summary>월드 좌표가 이 방 내부인지 판정한다 (방은 맵과 멀리 떨어져 있어 여유 있게 잡아도 안전하다).</summary>
        private bool IsInsideRoom(Vector3 worldPosition)
        {
            // 판정 범위는 확장 단계를 따라간다 — 고정값으로 두면 넓힌 방의 바깥쪽에 놓은
            // 가구가 "방 밖"으로 판정돼 저장에서 누락된다
            float margin = RoomHalf + 2f;
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return Mathf.Abs(local.x) < margin && Mathf.Abs(local.z) < margin && local.y > -2f && local.y < WALL_HEIGHT + 2f;
        }
    }
}
