using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 소파/의자에 앉고 침대에 눕는 상호작용.
    /// 빈손으로 소파(Furniture_Sofa)/의자(Furniture_Chair)를 조준해 F → 앉기,
    /// 침대(Furniture_Bed)를 조준해 F → 눕기. 다시 F를 누르면 일어나 원래 자리로 돌아온다.
    /// 침대에 누웠을 때 취침 가능(마감 후)이면 현관 귀가와 같은 취침 시퀀스
    /// (페이드아웃 → 정산 → 아침 8시 페이드인)로 곧바로 이어진다 — Home_Entrance.TrySleepFromBed.
    /// RoomDecor가 플레이어에 런타임 부착한다 (프리팹 무수정 규약 — PlayerActor와 동일).
    /// 실행 순서 -50: F를 먼저 소비 표시(ConsumedThisFrame)해, 같은 프레임의
    /// 줍기(Player_ItemPickup)/시공·급식(RoomDecor)/문 확인(Home_Entrance)과 겹치지 않게 한다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class Player_Sitting : MonoBehaviour
    {
        private enum SeatKind { None, Sit, Lie }

        [SerializeField] private KeyCode _interactKey = KeyCode.F;

        [Tooltip("앉기 대상(가구 중심)까지 허용하는 최대 수평 거리")]
        [SerializeField] private float _sitRange = 3.5f;

        [SerializeField] private float _aimRayDistance = 6f;

        /// <summary>현재 앉거나 누워 있는지 — 가구 회수(E) 등 외부 시스템이 양보 기준으로 쓴다.</summary>
        public static bool IsSeated { get; private set; }

        private static int _consumedFrame = -1;

        /// <summary>이번 프레임의 F를 앉기/일어나기가 소비했는지 여부.</summary>
        public static bool ConsumedThisFrame
        {
            get { return _consumedFrame == Time.frameCount; }
        }

        private Player_Movement _movement;
        private CharacterController _controller;
        private UnityEngine.Camera _camera;
        private Actor _playerActor;
        private Home_Entrance _home;

        // 앉은 자세용 다리 뼈대 — 허벅지는 이동 스크립트가 매 프레임 재계산하지만
        // 정강이는 아니므로, 일어날 때 바인드 포즈로 직접 되돌린다
        private Transform _hips;
        private Transform _upperLegLeft;
        private Transform _upperLegRight;
        private Transform _lowerLegLeft;
        private Transform _lowerLegRight;
        private Quaternion _upperLegLeftBind;
        private Quaternion _upperLegRightBind;
        private Quaternion _lowerLegLeftBind;
        private Quaternion _lowerLegRightBind;

        private SeatKind _kind = SeatKind.None;
        private PickupableItem _seatItem;
        private Vector3 _standPosition;
        private Quaternion _standRotation;
        private Vector3 _seatedPosition;  // 앉힌 직후 좌표 — 외부 텔레포트(취침 등) 감지 기준
        private float _seatBaseYaw;       // 좌석 정면 yaw — 앉은 시선 회전의 기준
        private float _seatLookYaw;       // 좌석 기준 좌우 시선 각 (±SEAT_LOOK_LIMIT)
        private Scripts.Camera.CameraRig _cameraRig;

        private const float SEAT_LOOK_LIMIT = 80f;

        private void Awake()
        {
            _movement = GetComponent<Player_Movement>();
            _controller = GetComponent<CharacterController>();

            _hips = transform.Find("Hips_jnt");
            _upperLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt");
            _upperLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt");
            _lowerLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt/LowerLeg_Left_jnt");
            _lowerLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt/LowerLeg_Right_jnt");

            if (_upperLegLeft != null)
            {
                _upperLegLeftBind = _upperLegLeft.localRotation;
            }
            if (_upperLegRight != null)
            {
                _upperLegRightBind = _upperLegRight.localRotation;
            }
            if (_lowerLegLeft != null)
            {
                _lowerLegLeftBind = _lowerLegLeft.localRotation;
            }
            if (_lowerLegRight != null)
            {
                _lowerLegRightBind = _lowerLegRight.localRotation;
            }
        }

        private void Start()
        {
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
            _playerActor = PlayerActor.GetOrAttach(GetComponent<Player_ItemPickup>());
            _home = FindFirstObjectByType<Home_Entrance>();
            _cameraRig = FindFirstObjectByType<Scripts.Camera.CameraRig>();
        }

        private void OnDisable()
        {
            IsSeated = false;
        }

        private void Update()
        {
            if (_kind != SeatKind.None)
            {
                // 앉은 가구가 사라졌으면(폐기 등) 원래 자리로 일어난다
                if (_seatItem == null)
                {
                    StandUp(true);
                    return;
                }

                // 외부(UI 잠금 해제, 자정 쓰러짐 등)가 이동을 되살렸다면 앉기를 정리한다.
                // 제자리 그대로면 원위치 복귀, 외부가 텔레포트시켰다면(취침 기상 등) 정리만 한다.
                if (_movement != null && _movement.enabled)
                {
                    bool stillAtSeat = (transform.position - _seatedPosition).sqrMagnitude < 0.04f;
                    StandUp(stillAtSeat);
                    return;
                }

                // 앉아 있을 때는 마우스 좌우로 몸을 돌려 주변을 본다 (좌석 정면 ±80°)
                if (_kind == SeatKind.Sit)
                {
                    HandleSeatedLook();
                }

                // F 또는 이동/점프 키로 일어난다 — 이동 키는 어떤 상황에서도 빠져나오는 보험이다
                bool wantsUp = Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey))
                    || Input.GetKey(KeyBindings.Forward) || Input.GetKey(KeyBindings.Backward)
                    || Input.GetKey(KeyBindings.Left) || Input.GetKey(KeyBindings.Right)
                    || Input.GetKeyDown(KeyCode.Space);
                if (wantsUp)
                {
                    _consumedFrame = Time.frameCount;
                    StandUp(true);
                }
                return;
            }

            if (!Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            TrySit();
        }

        /// <summary>앉은 채 마우스 좌우 입력으로 몸(=시점)을 좌석 정면 기준 ±80° 돌린다.</summary>
        private void HandleSeatedLook()
        {
            float sensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
            _seatLookYaw = Mathf.Clamp(
                _seatLookYaw + Input.GetAxis("Mouse X") * sensitivity, -SEAT_LOOK_LIMIT, SEAT_LOOK_LIMIT);
            transform.rotation = Quaternion.Euler(0f, _seatBaseYaw + _seatLookYaw, 0f);
        }

        private void TrySit()
        {
            // 이동이 잠긴 상태(전환 연출·UI·정산서 등)에서는 앉기를 시작하지 않는다.
            // 앉기는 빈손 전용 — 손에 든 아이템의 F(시공/급식/적재)와 겹치지 않게 한다.
            if (_camera == null || _movement == null || !_movement.enabled ||
                Cursor.lockState != CursorLockMode.Locked ||
                _playerActor == null || _playerActor.IsHoldingItem)
            {
                return;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            PickupableItem item = hit.collider.GetComponentInParent<PickupableItem>();
            if (item == null)
            {
                return;
            }

            SeatKind kind =
                item.name.StartsWith("Furniture_Sofa") || item.name.StartsWith("Furniture_Chair") ? SeatKind.Sit :
                item.name.StartsWith("Furniture_Bed") ? SeatKind.Lie : SeatKind.None;
            if (kind == SeatKind.None)
            {
                return;
            }

            Vector3 delta = item.transform.position - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude > _sitRange * _sitRange)
            {
                return;
            }

            _consumedFrame = Time.frameCount;
            if (kind == SeatKind.Sit)
            {
                SitOn(item);
            }
            else
            {
                LieOn(item);
            }
        }

        /// <summary>소파/의자: 좌면 위에 가구가 보는 방향으로 앉고 무릎을 굽힌다.</summary>
        private void SitOn(PickupableItem seat)
        {
            if (!TryGetBounds(seat.transform, out Bounds bounds))
            {
                return;
            }
            float surfaceY = GetTopSurfaceY(bounds);

            BeginSeat(seat, SeatKind.Sit);

            // 엉덩이(Hips) 높이가 좌면에 오도록 루트를 내린다 — 서 있는 자세 기준으로 먼저 잰다
            float hipHeight = _hips != null ? _hips.position.y - transform.position.y : 1f;
            transform.rotation = Quaternion.Euler(0f, seat.transform.eulerAngles.y, 0f);
            transform.position = new Vector3(bounds.center.x, surfaceY - hipHeight + 0.04f, bounds.center.z);
            _seatBaseYaw = seat.transform.eulerAngles.y;
            _seatLookYaw = 0f;
            _seatedPosition = transform.position;

            // 허벅지를 앞으로 90° 들어 올리고(음의 각이 앞 방향 — 점프 팔 포즈와 같은 규약),
            // 정강이는 다시 아래로 내려 무릎을 굽힌다. 반드시 허벅지 → 정강이 순서로 적용한다.
            RotateLegBone(_upperLegLeft, _upperLegLeftBind, -90f);
            RotateLegBone(_upperLegRight, _upperLegRightBind, -90f);
            RotateLegBone(_lowerLegLeft, _lowerLegLeftBind, 90f);
            RotateLegBone(_lowerLegRight, _lowerLegRightBind, 90f);
        }

        /// <summary>침대: 긴 축을 따라 얼굴이 천장을 보게 눕는다. 마감 후면 곧바로 취침 시퀀스로 이어진다.</summary>
        private void LieOn(PickupableItem bed)
        {
            if (!TryGetBounds(bed.transform, out Bounds bounds))
            {
                return;
            }
            float surfaceY = GetTopSurfaceY(bounds);

            BeginSeat(bed, SeatKind.Lie);

            // 침대의 두 수평 축 중 더 긴 쪽을 몸 축으로 삼는다
            Vector3 forward = bed.transform.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = bed.transform.right;
            right.y = 0f;
            right.Normalize();
            Vector3 axis = AabbExtentAlong(bounds.extents, forward) >= AabbExtentAlong(bounds.extents, right)
                ? forward
                : right;

            // 머리가 베개 쪽을 향하도록 축의 부호를 베개 위치로 정한다 — 축은 "발→머리" 방향이므로
            // 침대 중심에서 베개로 가는 방향과 같은 쪽이어야 한다 (예전에는 부호가 임의라 항상 반대로 누웠다)
            Transform pillow = bed.transform.Find("Pillow");
            if (pillow != null)
            {
                Vector3 toPillow = pillow.position - bounds.center;
                toPillow.y = 0f;
                if (Vector3.Dot(axis, toPillow) < 0f)
                {
                    axis = -axis;
                }
            }

            // 피벗(발끝)을 침대 한쪽에 두어 몸(발→머리 = axis 방향)이 침대 중앙에 오게 한다.
            // 몸 길이는 실제 모델 렌더러 높이로 잰다 — 컨트롤러 높이(1.9m)는 모델(약 3.4m)보다
            // 훨씬 짧아 몸이 침대 밖으로 밀려 나갔다.
            float bodyHalf = _controller != null ? _controller.height * 0.5f : 0.95f;
            if (TryGetBounds(transform, out Bounds selfBounds))
            {
                bodyHalf = selfBounds.size.y * 0.5f;
            }
            transform.rotation = Quaternion.LookRotation(Vector3.up, axis); // 얼굴은 천장, 머리는 axis 쪽
            transform.position = new Vector3(
                bounds.center.x - axis.x * bodyHalf,
                surfaceY + 0.12f,
                bounds.center.z - axis.z * bodyHalf);

            _seatedPosition = transform.position;

            // 마감 후라면 그대로 잠든다 — 페이드아웃 → 정산 → 아침 8시 페이드인 (Home_Entrance)
            if (_home != null && _home.TrySleepFromBed())
            {
                // 취침 루틴이 텔레포트·컨트롤러·이동 복구를 담당한다 — 앉기 상태만 해제한다
                _kind = SeatKind.None;
                _seatItem = null;
                IsSeated = false;
                return;
            }

            // 누워 있는 자신이 보이도록 시점을 바꾼다. 등 뒤 3인칭 앵커는 누우면 정면이 천장을
            // 향해 시점이 뒤집힌 것처럼 보이므로, 몸 위에서 수직으로 내려다보는 부감 시점을 쓴다.
            // 화면 위쪽은 머리 방향(axis)에 맞춰 몸이 세로로 서 보이게 한다.
            if (_cameraRig != null)
            {
                _cameraRig.SetOverheadView(true, new Vector3(bounds.center.x, surfaceY, bounds.center.z), axis);
            }
        }

        private void BeginSeat(PickupableItem seat, SeatKind kind)
        {
            _standPosition = transform.position;
            _standRotation = transform.rotation;
            _seatItem = seat;
            _kind = kind;
            IsSeated = true;

            if (_movement != null)
            {
                _movement.enabled = false;
            }
            if (_controller != null)
            {
                _controller.enabled = false;
            }
        }

        /// <summary>
        /// 일어난다. restorePosition이면 앉기 전 자리·방향으로 되돌아간다.
        /// 컨트롤러/이동은 어느 경로든 반드시 복구한다 — 예전에 위치 비복원 경로가 컨트롤러를
        /// 꺼 둔 채 방치해 "누운 채 아무 키도 안 먹는" 상태가 생겼다.
        /// </summary>
        private void StandUp(bool restorePosition)
        {
            // 굽혔던 다리를 바인드 포즈로 되돌린다 (정강이는 이동 스크립트가 다시 계산하지 않는다)
            if (_upperLegLeft != null)
            {
                _upperLegLeft.localRotation = _upperLegLeftBind;
            }
            if (_upperLegRight != null)
            {
                _upperLegRight.localRotation = _upperLegRightBind;
            }
            if (_lowerLegLeft != null)
            {
                _lowerLegLeft.localRotation = _lowerLegLeftBind;
            }
            if (_lowerLegRight != null)
            {
                _lowerLegRight.localRotation = _lowerLegRightBind;
            }

            if (restorePosition)
            {
                transform.SetPositionAndRotation(_standPosition, _standRotation);
            }

            if (_controller != null)
            {
                _controller.enabled = true;
            }
            if (_movement != null)
            {
                _movement.enabled = true;
            }

            // 눕기로 켰던 부감 시점을 원래 시점으로 되돌린다
            if (_kind == SeatKind.Lie && _cameraRig != null)
            {
                _cameraRig.SetOverheadView(false);
            }

            _kind = SeatKind.None;
            _seatItem = null;
            IsSeated = false;
        }

        /// <summary>다리 뼈를 부모의 현재 회전 기준 바인드 자세에서 플레이어 우측 축으로 회전시킨다.</summary>
        private void RotateLegBone(Transform bone, Quaternion bindLocal, float angle)
        {
            if (bone == null)
            {
                return;
            }
            bone.rotation = Quaternion.AngleAxis(angle, transform.right) * (bone.parent.rotation * bindLocal);
        }

        /// <summary>대상의 렌더러 합산 월드 바운드를 구한다.</summary>
        private static bool TryGetBounds(Transform target, out Bounds bounds)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                bounds = default;
                return false;
            }
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return true;
        }

        /// <summary>가구 중심 위에서 내리쏜 레이로 실제 좌면/매트리스 높이를 잰다. 실패 시 바운드 최고점.</summary>
        private static float GetTopSurfaceY(Bounds bounds)
        {
            Vector3 origin = bounds.center + Vector3.up * (bounds.extents.y + 1f);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, bounds.size.y + 2f, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.point.y;
            }
            return bounds.max.y;
        }

        /// <summary>축 정렬 바운드가 지정 방향으로 갖는 반지름(투영 절반 길이)을 구한다.</summary>
        private static float AabbExtentAlong(Vector3 extents, Vector3 direction)
        {
            return extents.x * Mathf.Abs(direction.x)
                 + extents.y * Mathf.Abs(direction.y)
                 + extents.z * Mathf.Abs(direction.z);
        }
    }
}
