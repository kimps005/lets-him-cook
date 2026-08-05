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
        private GameObject _hungerFx;        // 머리 위 배고픔 표시 (주황 느낌표)
        private Vector3 _hungerFxBase;
        private AudioSource _voiceSource;
        private Coroutine _voiceStopRoutine;

        private float MoveSpeed => _kind == PetKind.Dog ? 1.3f : 1.1f;

        /// <summary>연속으로 굶은 일수 — 방 세이브(RoomDecor)가 저장한다.</summary>
        public int HungryDays => _hungryDays;

        /// <summary>오늘 밥을 먹었는지 — 방 세이브(RoomDecor)가 저장한다.</summary>
        public bool FedToday => _fedToday;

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

        /// <summary>플레이어가 사료를 들고 펫을 직접 조준해 먹였다 (RoomDecor 급식 처리에서 호출).</summary>
        public void FeedDirectly()
        {
            MarkFed();
            // 그 자리에서 잠깐 오물오물 — 식사 연출 재사용
            _state = PetState.Eating;
            _stateTimer = 2.5f;
        }

        private void Awake()
        {
            _tail = transform.Find("Tail");
            _head = transform.Find("Head");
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

            // 외부 이동(플레이어가 들고 다님) 감지 — 잠깐 얌전히 있다가 재개
            if ((transform.position - _expectedPosition).sqrMagnitude > 0.05f)
            {
                _externalHoldTimer = EXTERNAL_HOLD_SECONDS;
                SetUpright();
                _state = PetState.Idle;
                _stateTimer = 1f;
            }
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
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f)
                    {
                        SetUpright();
                        EnterIdle();
                    }
                    break;
            }

            _expectedPosition = transform.position;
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
                Transform bed = FindRoomProp("Pet_Bed");
                if (bed != null)
                {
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
                    _state = PetState.Sleeping;
                    _stateTimer = Random.Range(6f, 11f);
                    // 옆으로 누워 자는 자세
                    transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 75f);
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
        private bool MoveTowards(Vector3 destination)
        {
            Vector3 delta = destination - transform.position;
            delta.y = 0f;
            if (delta.magnitude <= ARRIVE_DISTANCE)
            {
                return true;
            }

            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(delta), TURN_SPEED_DEGREES * Time.deltaTime);
            transform.position += delta.normalized * (MoveSpeed * Time.deltaTime);
            return false;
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
