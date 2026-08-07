using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 반려동물 (강아지/고양이) — 내 방 안에서만 자율 행동한다.
    /// 배회 ↔ 잠깐 쉬기를 기본으로, 사료 그릇에 밥이 담겨 있으면 가서 먹고(머리 까딱),
    /// 펫 침대가 있으면 가서 옆으로 누워 잔다. 꼬리는 깨어 있는 동안 살랑거린다.
    /// 방 밖(가게 등)으로 데려가면 얌전히 제자리에 있는다.
    /// 배치·저장은 가구와 동일한 규약(PickupableItem + RoomDecor)을 그대로 쓴다.
    ///
    /// 배고픔: 하루(게임 일) 동안 밥을 못 먹으면 머리 위 배고픔 이펙트 + 울음소리 + 화면 알림이 뜨고,
    /// 3일 연속 굶으면 보호소 쪽지를 남기고 가출한다. 상태는 방 세이브에 함께 저장된다.
    /// </summary>
    public class Pet : MonoBehaviour
    {
        public enum PetKind { Dog, Cat }

        private enum PetState { Idle, Wandering, Eating, Sleeping }

        [SerializeField] private PetKind _kind = PetKind.Dog;

        private const float TURN_SPEED_DEGREES = 420f;
        private const float ARRIVE_DISTANCE = 0.12f;
        private const float EXTERNAL_HOLD_SECONDS = 1.2f; // 플레이어가 들어 옮긴 직후 얌전히 있는 시간

        /// <summary>이 일수만큼 연속으로 굶으면 가출한다.</summary>
        private const int RUNAWAY_DAYS = 3;

        /// <summary>가출 시 남기는 쪽지 템플릿 이름 (RoomExtraCatalog 조립).</summary>
        private const string NOTE_TEMPLATE_NAME = "Furniture_PetNote";

        private RoomDecor _room;
        private float _roomSearchTimer;
        private PetState _state = PetState.Idle;
        private float _stateTimer = 1.5f;
        private Vector3 _destination;
        private PetState _stateAfterArrival = PetState.Idle; // 목적지 도착 후 이어질 행동 (식사/잠)
        private Transform _tail;
        private Transform _head;
        private Vector3 _headBasePosition;
        private Vector3 _expectedPosition;
        private float _externalHoldTimer;
        private Collider _anyCollider;       // 손에 들리면 꺼진다 — 들려 있는 동안 자율 행동 정지 판정용

        // ── 배고픔 상태 ──
        private int _hungryDays;             // 연속으로 굶은 일수 (0 = 정상)
        private bool _fedToday;              // 오늘 밥을 먹었는지
        private Transform _targetBowl;       // 식사하러 가는 대상 그릇 (도착 시 사료를 소모한다)
        private Transform _targetBed;        // 자러 가기로 점찍은 침대 — 점유 표시 (한 침대에 한 마리)
        private float _sleepFloorY;          // 침대에 오르기 전 바닥 높이 (기상 시 복원)
        private GameObject _hungerFx;        // 머리 위 배고픔 표시 (주황 느낌표)
        private Vector3 _hungerFxBase;
        private AudioSource _voiceSource;
        private Coroutine _voiceStopRoutine;

        private float MoveSpeed => _kind == PetKind.Dog ? 1.3f : 1.1f;

        /// <summary>연속으로 굶은 일수 — 방 세이브(RoomDecor)가 저장한다.</summary>
        public int HungryDays => _hungryDays;

        /// <summary>오늘 밥을 먹었는지 — 방 세이브(RoomDecor)가 저장한다.</summary>
        public bool FedToday => _fedToday;

        /// <summary>
        /// 이 펫이 점유 중인 침대 (자러 가는 중 포함). 다른 펫의 침대 선택에서 제외되는 기준 —
        /// 한 침대에는 한 마리만 잘 수 있다.
        /// </summary>
        public Transform ClaimedBed =>
            _state == PetState.Sleeping || (_state == PetState.Wandering && _stateAfterArrival == PetState.Sleeping)
                ? _targetBed
                : null;

        /// <summary>템플릿 조립(RoomExtraCatalog) 전용 — 종을 지정한다.</summary>
        public void Configure(PetKind kind)
        {
            _kind = kind;
        }

        /// <summary>세이브 복원 전용 — 저장해 둔 배고픔 상태를 되살린다 (RoomDecor가 호출).</summary>
        public void RestoreHungerState(int hungryDays, bool fedToday)
        {
            _hungryDays = Mathf.Max(0, hungryDays);
            _fedToday = fedToday;
            UpdateHungerFx();
        }

        // 눈 감기 표현 — 이름 규약("Eye"/"EyeShine")으로 모은 눈 파트와 원래 스케일
        private readonly System.Collections.Generic.List<Transform> _eyes =
            new System.Collections.Generic.List<Transform>();
        private readonly System.Collections.Generic.List<Vector3> _eyeOpenScales =
            new System.Collections.Generic.List<Vector3>();
        private readonly System.Collections.Generic.List<GameObject> _eyeShines =
            new System.Collections.Generic.List<GameObject>();

        private bool _nightSleeping; // 밤 10시 취침 — 아침까지 잠에서 깨지 않는다
        private const float NIGHT_SLEEP_HOUR = 22f;

        private void Awake()
        {
            _tail = transform.Find("Tail");
            _head = transform.Find("Head");

            foreach (Transform part in GetComponentsInChildren<Transform>(true))
            {
                if (part.name == "Eye")
                {
                    _eyes.Add(part);
                    _eyeOpenScales.Add(part.localScale);
                }
                else if (part.name == "EyeShine")
                {
                    _eyeShines.Add(part.gameObject);
                }
            }

            if (_head != null)
            {
                _headBasePosition = _head.localPosition;
            }
            _expectedPosition = transform.position;
            _anyCollider = GetComponentInChildren<Collider>();
        }

        private void Start()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += HandleDayStarted;
            }
        }

        private void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= HandleDayStarted;
            }
        }

        /// <summary>
        /// 새로운 날 아침 판정: 어제 밥을 먹었으면 정상, 못 먹었으면 배고픔이 하루 쌓인다.
        /// 3일 연속 굶으면 보호소 쪽지를 남기고 가출한다.
        /// </summary>
        private void HandleDayStarted()
        {
            if (_fedToday)
            {
                _hungryDays = 0;
            }
            else
            {
                _hungryDays++;
                if (_hungryDays >= RUNAWAY_DAYS)
                {
                    RunAway();
                    return;
                }

                ScreenToast.Show(_kind == PetKind.Dog ? "강아지가 배고파합니다" : "고양이가 배고파합니다");
                PlayHungryVoice();
            }

            _fedToday = false; // 오늘 급식 여부는 오늘 다시 채워야 한다
            UpdateHungerFx();
        }

        /// <summary>밥을 먹었다 — 배고픔이 풀리고 이펙트가 사라진다.</summary>
        private void MarkFed()
        {
            _fedToday = true;
            _hungryDays = 0;
            UpdateHungerFx();
        }

        /// <summary>가출: 그 자리에 보호소 쪽지를 남기고 사라진다.</summary>
        private void RunAway()
        {
            GameObject template = RoomExtraCatalog.FindTemplate(NOTE_TEMPLATE_NAME);
            if (template != null)
            {
                GameObject note = Instantiate(template, transform.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                note.name = template.name; // "(Clone)" 제거 — 방 세이브가 다시 인식하도록
                note.SetActive(true);
                var pickupable = note.GetComponent<Scripts.PickupableItem>();
                if (pickupable == null)
                {
                    pickupable = note.AddComponent<Scripts.PickupableItem>();
                }
                pickupable.OriginReturnEnabled = false;
            }

            ScreenToast.Show(_kind == PetKind.Dog ? "강아지가 사라졌습니다..." : "고양이가 사라졌습니다...");
            Debug.Log($"[Pet] {name}: {RUNAWAY_DAYS}일 연속 굶어 가출 — 보호소 쪽지를 남김");
            Destroy(gameObject);
        }

        /// <summary>배고픔 낑낑 소리 — 강아지는 앞 5초, 고양이는 앞 2초만 재생한다.</summary>
        private void PlayHungryVoice()
        {
            var clip = Resources.Load<AudioClip>(_kind == PetKind.Dog ? "Audio/PetHungryDog" : "Audio/PetHungryCat");
            if (clip == null)
            {
                return;
            }

            if (_voiceSource == null)
            {
                _voiceSource = gameObject.AddComponent<AudioSource>();
                _voiceSource.playOnAwake = false;
                _voiceSource.spatialBlend = 1f; // 펫 위치에서 나는 3D 소리
                _voiceSource.maxDistance = 25f;
            }

            if (_voiceStopRoutine != null)
            {
                StopCoroutine(_voiceStopRoutine);
            }
            _voiceSource.Stop();
            _voiceSource.clip = clip;
            _voiceSource.time = 0f;
            _voiceSource.Play();
            _voiceStopRoutine = StartCoroutine(StopVoiceAfter(_kind == PetKind.Dog ? 5f : 2f));
        }

        private System.Collections.IEnumerator StopVoiceAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (_voiceSource != null)
            {
                _voiceSource.Stop();
            }
            _voiceStopRoutine = null;
        }

        /// <summary>배고픔 이펙트(머리 위 주황 느낌표)를 상태에 맞춰 켜고 끈다.</summary>
        private void UpdateHungerFx()
        {
            bool show = _hungryDays >= 1;
            if (show && _hungerFx == null)
            {
                BuildHungerFx();
            }
            if (_hungerFx != null)
            {
                _hungerFx.SetActive(show);
            }
        }

        /// <summary>느낌표 모양(막대 + 점)을 프리미티브로 조립한다. 콜라이더는 줍기 조준을 방해하므로 제거한다.</summary>
        private void BuildHungerFx()
        {
            _hungerFx = new GameObject("HungerFx");
            _hungerFx.transform.SetParent(transform, false);
            _hungerFxBase = new Vector3(0f, 0.85f, 0f);
            _hungerFx.transform.localPosition = _hungerFxBase;

            var alertColor = new Color(1f, 0.55f, 0.15f);
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.transform.SetParent(_hungerFx.transform, false);
            bar.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            bar.transform.localScale = new Vector3(0.06f, 0.2f, 0.06f);
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.transform.SetParent(_hungerFx.transform, false);
            dot.transform.localPosition = new Vector3(0f, -0.06f, 0f);
            dot.transform.localScale = Vector3.one * 0.08f;

            foreach (Collider fxCollider in _hungerFx.GetComponentsInChildren<Collider>())
            {
                Destroy(fxCollider);
            }
            foreach (Renderer fxRenderer in _hungerFx.GetComponentsInChildren<Renderer>())
            {
                var material = new Material(Shader.Find("Standard")) { color = alertColor };
                material.SetFloat("_Glossiness", 0f);
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", alertColor * 0.6f); // 어두운 방에서도 눈에 띄게
                fxRenderer.sharedMaterial = material;
            }
        }

        private void Update()
        {
            // 손에 들려 있는 동안(콜라이더 꺼짐)은 자율 행동을 멈춘다 — 손 안에서 걸어 다니는 것 방지
            if (_anyCollider == null || !_anyCollider.enabled)
            {
                _expectedPosition = transform.position;
                return;
            }

            // 배고픔 이펙트는 살짝 둥둥 떠다닌다
            if (_hungerFx != null && _hungerFx.activeSelf)
            {
                _hungerFx.transform.localPosition = _hungerFxBase + Vector3.up * (Mathf.Sin(Time.time * 3f) * 0.05f);
            }

            // 방 참조는 씬에 늦게 생겨도 되도록 주기 재탐색 (매 프레임 Find 금지 규칙)
            if (_room == null)
            {
                _roomSearchTimer -= Time.deltaTime;
                if (_roomSearchTimer > 0f)
                {
                    return;
                }
                _roomSearchTimer = 3f;
                _room = FindFirstObjectByType<RoomDecor>();
                if (_room == null)
                {
                    return;
                }
            }

            // 외부 이동(플레이어가 들고 다님) 감지 — 잠깐 얌전히 있다가 재개.
            // 자던 중 옮겨졌을 수도 있으므로 침대 점유를 풀어준다 (y 복원은 내려놓기가 처리)
            if ((transform.position - _expectedPosition).sqrMagnitude > 0.05f)
            {
                _externalHoldTimer = EXTERNAL_HOLD_SECONDS;
                _targetBed = null;
                SetUpright();
                SetEyesClosed(false);
                _nightSleeping = false; // 옮겨졌으면 밤잠도 다시 잡는다 (아래 밤 판정이 재진입)
                _state = PetState.Idle;
                _stateTimer = 1f;
            }

            // 낙하 처리는 외부 이동 감지 "뒤"에 둔다 — 앞에 두면 떨어진 거리가 외부 이동으로
            // 오인돼 펫이 낙하 내내 얌전 모드에 갇힌다
            ApplyGravity();

            if (_externalHoldTimer > 0f)
            {
                _externalHoldTimer -= Time.deltaTime;
                _expectedPosition = transform.position;
                return;
            }

            // 방 밖에서는 아무 행동도 하지 않는다 (가게에 데려다 놓으면 조각상처럼 얌전)
            if (!IsInsideRoom(transform.position))
            {
                _expectedPosition = transform.position;
                return;
            }

            // 밤 10시가 되면 침대(없으면 바닥)에서 아침까지 잔다.
            // 방 안의 시계는 방 밖 상황에 따라 멈춰 있을 수 있지만, 멈춘 시각 기준으로 판정하면 된다.
            bool night = IsNightTime();
            if (night && !_nightSleeping)
            {
                BeginNightSleep();
            }
            else if (!night && _nightSleeping)
            {
                _nightSleeping = false; // 아침 — 일어난다
                if (_state == PetState.Sleeping)
                {
                    WakeUp();
                    EnterIdle();
                }
            }

            if (_state != PetState.Sleeping)
            {
                WagTail();
            }

            switch (_state)
            {
                case PetState.Idle:
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f)
                    {
                        ChooseNextActivity();
                    }
                    break;

                case PetState.Wandering:
                    if (MoveTowards(_destination))
                    {
                        BeginArrivalState();
                    }
                    break;

                case PetState.Eating:
                    _stateTimer -= Time.deltaTime;
                    BobHead();
                    if (_stateTimer <= 0f)
                    {
                        ResetHead();
                        EnterIdle();
                    }
                    break;

                case PetState.Sleeping:
                    if (_nightSleeping)
                    {
                        break; // 밤잠 — 아침(위 밤 판정 해제)까지 잔다
                    }
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f)
                    {
                        WakeUp();
                        EnterIdle();
                    }
                    break;
            }

            _expectedPosition = transform.position;
        }

        /// <summary>밤 10시(22시) 이후인지 판정한다.</summary>
        private static bool IsNightTime()
        {
            return TimeManager.Instance != null && TimeManager.Instance.CurrentHour >= NIGHT_SLEEP_HOUR;
        }

        /// <summary>
        /// 밤 취침 시작 — 빈 침대(1마리 1개)가 있으면 걸어가서 자고, 없으면 그 자리 바닥에서 잔다.
        /// 이미 자고 있었다면(낮잠) 그대로 밤잠으로 이어진다.
        /// </summary>
        private void BeginNightSleep()
        {
            _nightSleeping = true;

            if (_state == PetState.Sleeping)
            {
                return; // 낮잠 → 밤잠 전환 (자세/눈은 이미 취침 상태)
            }

            ResetHead();
            Transform bed = FindFreeBed();
            if (bed != null)
            {
                _targetBed = bed; // 점유 — 다른 펫은 이 침대를 고르지 못한다
                _destination = bed.position;
                _stateAfterArrival = PetState.Sleeping;
                _state = PetState.Wandering;
                return;
            }

            // 침대가 없으면 그 자리 바닥에서 옆으로 누워 잔다
            _targetBed = null;
            _sleepFloorY = transform.position.y;
            _state = PetState.Sleeping;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 75f);
            SetEyesClosed(true);
        }

        /// <summary>눈을 감기거나(납작하게 눌러 슬릿) 다시 뜬다. 강아지의 반짝임 점도 함께 끈다.</summary>
        private void SetEyesClosed(bool closed)
        {
            for (int i = 0; i < _eyes.Count; i++)
            {
                if (_eyes[i] == null)
                {
                    continue;
                }
                Vector3 open = _eyeOpenScales[i];
                _eyes[i].localScale = closed ? new Vector3(open.x, open.y * 0.15f, open.z) : open;
            }
            foreach (GameObject shine in _eyeShines)
            {
                if (shine != null)
                {
                    shine.SetActive(!closed);
                }
            }
        }

        /// <summary>다음 행동 추첨 — 사료 그릇에 밥이 있으면 먹으러 가고, 침대가 있으면 가끔 자러 간다.</summary>
        private void ChooseNextActivity()
        {
            float roll = Random.value;

            // 아직 오늘 밥을 못 먹었는데 그릇에 밥이 담겨 있으면 최우선으로 먹으러 간다
            Transform filledBowl = FindFilledBowl();
            if (filledBowl != null && (!_fedToday || roll < 0.18f))
            {
                _targetBowl = filledBowl;
                _destination = filledBowl.position + (transform.position - filledBowl.position).normalized * 0.3f;
                _stateAfterArrival = PetState.Eating;
                _state = PetState.Wandering;
                return;
            }

            if (roll < 0.32f)
            {
                Transform bed = FindFreeBed();
                if (bed != null)
                {
                    _targetBed = bed; // 지금부터 점유 — 다른 펫은 이 침대를 고르지 못한다
                    _destination = bed.position;
                    _stateAfterArrival = PetState.Sleeping;
                    _state = PetState.Wandering;
                    return;
                }
            }

            // 기본: 방 안 임의 지점으로 산책
            float range = Mathf.Max(1.5f, _room.RoomHalf - 0.8f);
            Vector3 local = new Vector3(Random.Range(-range, range), 0f, Random.Range(-range, range));
            Vector3 world = _room.transform.TransformPoint(local);
            _destination = new Vector3(world.x, transform.position.y, world.z);
            _stateAfterArrival = PetState.Idle;
            _state = PetState.Wandering;
        }

        private void BeginArrivalState()
        {
            switch (_stateAfterArrival)
            {
                case PetState.Eating:
                    // 도착했을 때 그릇에 아직 밥이 남아 있어야 먹는다 (다른 펫이 먼저 먹었을 수 있다)
                    Transform kibble = _targetBowl != null ? _targetBowl.Find("Kibble") : null;
                    if (kibble == null || !kibble.gameObject.activeSelf)
                    {
                        _targetBowl = null;
                        EnterIdle();
                        break;
                    }
                    kibble.gameObject.SetActive(false); // 1끼 소모 — 그릇이 빈다
                    MarkFed();
                    _targetBowl = null;
                    _state = PetState.Eating;
                    _stateTimer = Random.Range(3f, 5f);
                    break;
                case PetState.Sleeping:
                    if (_targetBed == null)
                    {
                        EnterIdle(); // 걸어오는 사이 침대가 치워졌다
                        break;
                    }
                    _state = PetState.Sleeping;
                    _stateTimer = Random.Range(6f, 11f);

                    // 침대 정중앙에, 방 중앙을 바라보고 눕는다. 쿠션 높이만큼 살짝 올라간다.
                    // 중앙 기준은 침대 피벗이 아니라 렌더러 바운드 중심이다 (피벗이 중앙이 아닐 수 있다).
                    _sleepFloorY = transform.position.y;
                    Vector3 bedCenter = GetRendererBoundsCenter(_targetBed);
                    Vector3 inward = _room.transform.position - bedCenter;
                    inward.y = 0f;
                    float lieYaw = inward.sqrMagnitude > 0.001f
                        ? Quaternion.LookRotation(inward).eulerAngles.y
                        : transform.eulerAngles.y;
                    transform.position = new Vector3(bedCenter.x, _sleepFloorY + 0.15f, bedCenter.z);
                    transform.rotation = Quaternion.Euler(0f, lieYaw, 75f);
                    CenterBodyOnBed(bedCenter);
                    SetEyesClosed(true);
                    break;
                default:
                    EnterIdle();
                    break;
            }
        }

        private void EnterIdle()
        {
            _state = PetState.Idle;
            _stateTimer = Random.Range(1.5f, 4f);
        }

        /// <summary>수평 직선 조향 이동. 도착하면 true. (방은 열린 공간이라 충돌 회피 없음)</summary>
        // ── 중력 ──────────────────────────────────────────────────────────────
        // 펫은 Rigidbody 없이 코드로만 위치를 옮기고 MoveTowards도 수평(delta.y = 0)으로만 움직인다.
        // 그래서 놓인 높이를 영원히 유지했고, 다른 펫·가구 위에 얹으면 공중에 뜬 채로 남았다
        // (탑처럼 쌓으면 공중에 생기던 문제). 발밑을 훑어 스스로 내려오게 한다.
        private const float FALL_ACCELERATION = 9.8f;
        private const float MAX_FALL_SPEED = 12f;
        private const float GROUND_EPSILON = 0.02f;

        // 매 프레임 배열을 새로 만들지 않도록 레이 결과 버퍼를 공유한다 (Update 경로 할당 금지)
        private static readonly RaycastHit[] _groundHits = new RaycastHit[8];
        private float _fallSpeed;

        /// <summary>
        /// 발밑의 바닥(또는 가구·다른 펫의 윗면)까지 떨어뜨린다.
        /// 아래에 아무것도 없으면 움직이지 않는다 — 방 밖 허공에서 무한히 낙하하지 않게 하기 위함이다.
        /// </summary>
        private void ApplyGravity()
        {
            // 발밑보다 살짝 위에서 쏜다 — 바닥에 붙어 있을 때도 그 바닥을 잡아야 한다
            Vector3 origin = transform.position + Vector3.up * 0.2f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _groundHits, 50f, ~0, QueryTriggerInteraction.Ignore);

            float groundY = float.NegativeInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                // 자기 몸은 건너뛴다 — 제 콜라이더를 짚고 서는 것을 막는다
                if (_groundHits[i].collider.transform.IsChildOf(transform))
                {
                    continue;
                }
                // 발 높이보다 위에 있는 면(머리 위 선반 등)은 디딜 대상이 아니다
                float y = _groundHits[i].point.y;
                if (y > groundY && y <= transform.position.y + GROUND_EPSILON)
                {
                    groundY = y;
                }
            }

            if (float.IsNegativeInfinity(groundY))
            {
                _fallSpeed = 0f;
                return; // 디딜 것이 없다 — 끝없이 떨어지게 두지 않는다
            }

            float gap = transform.position.y - groundY;
            if (gap <= GROUND_EPSILON)
            {
                _fallSpeed = 0f;
                return;
            }

            _fallSpeed = Mathf.Min(_fallSpeed + FALL_ACCELERATION * Time.deltaTime, MAX_FALL_SPEED);
            float nextY = Mathf.Max(transform.position.y - _fallSpeed * Time.deltaTime, groundY);
            transform.position = new Vector3(transform.position.x, nextY, transform.position.z);
        }

        private bool MoveTowards(Vector3 destination)
        {
            Vector3 delta = destination - transform.position;
            delta.y = 0f;
            if (delta.magnitude <= ARRIVE_DISTANCE)
            {
                return true;
            }

            // 가구 관통 방지 — 몸통 높이에서 진행 방향을 짧게 훑어 가로막는 콜라이더를 찾는다.
            // 목적지(침대/그릇) 자체에 막힌 것이면 도착으로 처리한다 (콜라이더 반경만큼 못 다가가므로).
            Vector3 direction = delta.normalized;
            Vector3 moveDirection = direction;
            if (IsPathBlocked(direction, out bool blockedByTarget))
            {
                if (blockedByTarget)
                {
                    return true;
                }
                // 좌/우 50°로 비껴 지나가 본다 — 둘 다 막혀 있으면 이번 이동을 포기한다
                Vector3 left = Quaternion.Euler(0f, -50f, 0f) * direction;
                Vector3 right = Quaternion.Euler(0f, 50f, 0f) * direction;
                if (!IsPathBlocked(left, out _))
                {
                    moveDirection = left;
                }
                else if (!IsPathBlocked(right, out _))
                {
                    moveDirection = right;
                }
                else
                {
                    AbandonMove();
                    return false;
                }
            }

            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(moveDirection), TURN_SPEED_DEGREES * Time.deltaTime);
            transform.position += moveDirection * (MoveSpeed * Time.deltaTime);
            return false;
        }

        // 몸통 반경(월드 폭 ~0.36m의 절반)과 전방 감지 여유 — 관통 직전이 아니라 한 발 앞에서 멈추게 한다
        private const float BODY_RADIUS = 0.18f;
        private const float BLOCK_LOOKAHEAD = 0.25f;
        private static readonly RaycastHit[] _moveHits = new RaycastHit[8];

        /// <summary>
        /// 진행 방향이 가구·벽·다른 펫에 막혀 있는지 몸통 높이 스피어캐스트로 판정한다.
        /// blockedByTarget: 막은 것이 지금 향하는 침대/그릇뿐일 때 true (도착 판정용).
        /// </summary>
        private bool IsPathBlocked(Vector3 direction, out bool blockedByTarget)
        {
            bool anyOther = false;
            bool anyTarget = false;
            Vector3 origin = transform.position + Vector3.up * 0.3f;
            float distance = MoveSpeed * Time.deltaTime + BLOCK_LOOKAHEAD;
            int hitCount = Physics.SphereCastNonAlloc(origin, BODY_RADIUS, direction, _moveHits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = _moveHits[i].collider.transform;
                if (hitTransform.IsChildOf(transform))
                {
                    continue; // 자기 몸
                }
                if (_targetBed != null && hitTransform.IsChildOf(_targetBed))
                {
                    anyTarget = true;
                    continue;
                }
                if (_targetBowl != null && hitTransform.IsChildOf(_targetBowl))
                {
                    anyTarget = true;
                    continue;
                }
                anyOther = true;
                break;
            }
            blockedByTarget = anyTarget && !anyOther;
            return anyOther || anyTarget;
        }

        /// <summary>
        /// 길이 완전히 막혔을 때 이번 이동을 포기한다. 밤잠 이동 중이었다면
        /// 침대를 포기하고 그 자리 바닥에서 잔다 (침대 없음 폴백과 동일한 자세).
        /// </summary>
        private void AbandonMove()
        {
            _targetBed = null;
            _targetBowl = null;

            if (_nightSleeping)
            {
                _sleepFloorY = transform.position.y;
                _state = PetState.Sleeping;
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 75f);
                SetEyesClosed(true);
                return;
            }

            EnterIdle();
        }

        /// <summary>대상(침대 등)의 렌더러 합산 바운드 중심을 구한다. 렌더러가 없으면 피벗 위치.</summary>
        private static Vector3 GetRendererBoundsCenter(Transform target)
        {
            Renderer[] parts = target.GetComponentsInChildren<Renderer>();
            if (parts.Length == 0)
            {
                return target.position;
            }
            Bounds bounds = parts[0].bounds;
            for (int i = 1; i < parts.Length; i++)
            {
                bounds.Encapsulate(parts[i].bounds);
            }
            return bounds.center;
        }

        /// <summary>
        /// 옆으로 눕는 롤 회전은 발밑 피벗 기준이라 몸이 피벗 옆으로 쏠린다(가장자리 눕기의 원인) —
        /// 회전을 마친 뒤 몸의 바운드 중심을 침대 중심 위로 수평 재정렬하고,
        /// 침대가 벽에 붙어 있으면 몸이 벽을 넘지 않게 방 안쪽으로 되민다.
        /// </summary>
        private void CenterBodyOnBed(Vector3 bedCenter)
        {
            Renderer[] parts = GetComponentsInChildren<Renderer>();
            if (parts.Length == 0)
            {
                return;
            }
            Bounds body = parts[0].bounds;
            for (int i = 1; i < parts.Length; i++)
            {
                body.Encapsulate(parts[i].bounds);
            }

            Vector3 offset = body.center - bedCenter;
            offset.y = 0f;
            transform.position -= offset;

            if (_room == null)
            {
                return;
            }

            // 벽을 넘어간 만큼 방 안쪽으로 클램프한다 (방은 회전·스케일이 없다)
            body.center -= offset;
            Vector3 local = _room.transform.InverseTransformPoint(body.center);
            float half = _room.RoomHalf - 0.02f;
            Vector3 shift = Vector3.zero;
            if (local.x + body.extents.x > half)
            {
                shift.x = half - (local.x + body.extents.x);
            }
            else if (local.x - body.extents.x < -half)
            {
                shift.x = -half - (local.x - body.extents.x);
            }
            if (local.z + body.extents.z > half)
            {
                shift.z = half - (local.z + body.extents.z);
            }
            else if (local.z - body.extents.z < -half)
            {
                shift.z = -half - (local.z - body.extents.z);
            }
            transform.position += _room.transform.TransformVector(shift);
        }

        /// <summary>잠에서 깬다 — 침대에 오르며 높였던 y를 바닥으로 되돌리고 침대 점유를 푼다.</summary>
        private void WakeUp()
        {
            SetEyesClosed(false);
            if (_state == PetState.Sleeping)
            {
                transform.position = new Vector3(transform.position.x, _sleepFloorY, transform.position.z);
            }
            _targetBed = null;
            SetUpright();
        }

        /// <summary>비어 있는(다른 펫이 점유하지 않은) 펫 침대를 방 안에서 찾는다. 없으면 null.</summary>
        private Transform FindFreeBed()
        {
            Pet[] pets = FindObjectsByType<Pet>(FindObjectsSortMode.None);
            foreach (Scripts.PickupableItem item in FindObjectsByType<Scripts.PickupableItem>(FindObjectsSortMode.None))
            {
                if (item == null || !item.name.StartsWith("Pet_Bed") || !IsInsideRoom(item.transform.position))
                {
                    continue;
                }

                bool taken = false;
                foreach (Pet other in pets)
                {
                    if (other != this && other.ClaimedBed == item.transform)
                    {
                        taken = true;
                        break;
                    }
                }
                if (!taken)
                {
                    return item.transform;
                }
            }
            return null;
        }

        /// <summary>방 안에서 밥이 담긴 사료 그릇을 찾는다. 없으면 null.</summary>
        private Transform FindFilledBowl()
        {
            foreach (Scripts.PickupableItem item in FindObjectsByType<Scripts.PickupableItem>(FindObjectsSortMode.None))
            {
                if (item == null || !item.name.StartsWith("Pet_FoodBowl") || !IsInsideRoom(item.transform.position))
                {
                    continue;
                }
                Transform kibble = item.transform.Find("Kibble");
                if (kibble != null && kibble.gameObject.activeSelf)
                {
                    return item.transform;
                }
            }
            return null;
        }

        /// <summary>방 안에 놓인 소품(사료 그릇/침대)을 이름 접두사로 찾는다 — 행동 전환 시에만 호출된다.</summary>
        private Transform FindRoomProp(string namePrefix)
        {
            foreach (Scripts.PickupableItem item in FindObjectsByType<Scripts.PickupableItem>(FindObjectsSortMode.None))
            {
                if (item != null && item.name.StartsWith(namePrefix) && IsInsideRoom(item.transform.position))
                {
                    return item.transform;
                }
            }
            return null;
        }

        private bool IsInsideRoom(Vector3 worldPosition)
        {
            Vector3 local = _room.transform.InverseTransformPoint(worldPosition);
            float half = _room.RoomHalf + 1f;
            return Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half && local.y > -2f && local.y < 4f;
        }

        private void WagTail()
        {
            if (_tail != null)
            {
                float wag = Mathf.Sin(Time.time * (_kind == PetKind.Dog ? 9f : 5f)) * 25f;
                _tail.localRotation = Quaternion.Euler(_kind == PetKind.Dog ? -35f : -25f, wag, 0f);
            }
        }

        private void BobHead()
        {
            if (_head != null)
            {
                _head.localPosition = _headBasePosition + Vector3.down * (Mathf.Abs(Mathf.Sin(Time.time * 7f)) * 0.06f);
            }
        }

        private void ResetHead()
        {
            if (_head != null)
            {
                _head.localPosition = _headBasePosition;
            }
        }

        private void SetUpright()
        {
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            ResetHead();
        }
    }
}
