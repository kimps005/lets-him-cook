using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 반려동물 (강아지/고양이) — 내 방 안에서만 자율 행동한다.
    /// 배회 ↔ 잠깐 쉬기를 기본으로, 방에 사료 그릇이 있으면 가서 먹고(머리 까딱),
    /// 펫 침대가 있으면 가서 옆으로 누워 잔다. 꼬리는 깨어 있는 동안 살랑거린다.
    /// 방 밖(가게 등)으로 데려가면 얌전히 제자리에 있는다.
    /// 배치·저장은 가구와 동일한 규약(PickupableItem + RoomDecor)을 그대로 쓴다.
    /// </summary>
    public class Pet : MonoBehaviour
    {
        public enum PetKind { Dog, Cat }

        private enum PetState { Idle, Wandering, Eating, Sleeping }

        [SerializeField] private PetKind _kind = PetKind.Dog;

        private const float TURN_SPEED_DEGREES = 420f;
        private const float ARRIVE_DISTANCE = 0.12f;
        private const float EXTERNAL_HOLD_SECONDS = 1.2f; // 플레이어가 들어 옮긴 직후 얌전히 있는 시간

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

        private float MoveSpeed => _kind == PetKind.Dog ? 1.3f : 1.1f;

        /// <summary>템플릿 조립(RoomExtraCatalog) 전용 — 종을 지정한다.</summary>
        public void Configure(PetKind kind)
        {
            _kind = kind;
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
        }

        private void Update()
        {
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

        /// <summary>다음 행동 추첨 — 사료 그릇/침대가 방에 있으면 가끔 그리로 향한다.</summary>
        private void ChooseNextActivity()
        {
            float roll = Random.value;

            if (roll < 0.18f)
            {
                Transform bowl = FindRoomProp("Pet_FoodBowl");
                if (bowl != null)
                {
                    _destination = bowl.position + (transform.position - bowl.position).normalized * 0.3f;
                    _stateAfterArrival = PetState.Eating;
                    _state = PetState.Wandering;
                    return;
                }
            }
            else if (roll < 0.32f)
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
