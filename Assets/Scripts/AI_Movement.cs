using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// AI 직원의 이동·상호작용·모션 기능(API)을 담당하는 스크립트.
    /// 최종적으로는 VLM(비전-언어 모델)이 public 메서드(SetMoveInput/RotateBy/TryPickup/TryPlace 등)를
    /// 호출해 AI를 조종하며, 개발 단계에서는 디버그 키보드 조작(_debugControlEnabled)으로 같은 API를 검증한다.
    /// 점프·대쉬·인벤토리는 의도적으로 제외 — 이동·상호작용(줍기/배치)·모션(숨쉬기/걷기 스윙)만 제공한다.
    /// 애니메이션 클립이 없는 프로젝트 특성상 Player_Movement와 동일하게 뼈대(Transform)를 직접 제어한다.
    /// 카메라는 AICameraRig(1인칭 앵커 추적 + 피치)를 그대로 사용하고, 몸통 좌우 회전(yaw)만 이 스크립트가 담당한다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class AI_Movement : MonoBehaviour
    {
        [Header("이동 설정")]
        [SerializeField] private float _moveSpeed = 3.5f;
        [SerializeField] private float _gravity = -20f;

        [Header("상호작용 설정")]
        [SerializeField] private float _pickupRange = 2f;

        [Tooltip("배치 지점 조준용 AI 카메라(AI의 눈). 레이가 닿은 윗면 위에 아이템을 내려놓는다.")]
        [SerializeField] private UnityEngine.Camera _aiCamera;

        [Tooltip("배치 조준 레이의 최대 사거리")]
        [SerializeField] private float _aimRayDistance = 8f;

        [Header("아이템을 부착할 손 뼈대 (비워두면 자동 탐색)")]
        [SerializeField] private Transform _handBone;

        [Header("Idle 숨쉬기 설정")]
        [SerializeField] private Transform _chestBone;
        [SerializeField] private float _breathSpeed = 1.2f;
        [SerializeField] private float _breathHeight = 0.045f;

        [Header("Walk 다리 스윙 설정")]
        [SerializeField] private float _legSwingAngle = 25f;
        [SerializeField] private float _legSwingFrequency = 6f;

        [Header("Walk 팔 스윙 설정")]
        [SerializeField] private float _armSwingAngle = 30f;

        [Header("디버그 키보드 조작 (VLM 연동 시 체크 해제)")]
        [SerializeField] private bool _debugControlEnabled = true;
        [SerializeField] private KeyCode _debugInteractKey = KeyCode.F;
        [SerializeField] private float _debugMouseYawSensitivity = 2f;

        [Header("상호작용 발화 쿨다운 (ai_prd.md §4.4)")]
        [Tooltip("interact(F 상당) 발화 후 재발화까지의 대기 시간(초) — 연속 액션 청크의 다중 발화 방지")]
        [SerializeField] private float _interactCooldownSeconds = 0.3f;

        private CharacterController _controller;
        private AIActor _actor; // 서빙 공용 함수(ServingTray.TryServeFrom)에 넘길 행위자
        private float _lastInteractTime = float.NegativeInfinity;
        private Vector2 _moveInput;
        private float _verticalVelocity;
        private PickupableItem _heldItem;
        private PickupableItem _firstPersonPickupCandidate;
        private bool _firstPersonPickupTargetingEnabled;
        private float _pickupRangeBeforeFirstPersonTargeting;
        private float _aimRayDistanceBeforeFirstPersonTargeting;
        private UnityEngine.Camera _aimCameraBeforeFirstPersonTargeting;
        private Transform _heldItemAnchorBeforeOverride;
        private bool _heldItemAnchorIsOverridden;

        private Transform _upperLegLeft;
        private Transform _upperLegRight;
        private Transform _upperArmLeft;
        private Transform _upperArmRight;

        private Vector3 _chestInitialLocalPosition;
        private Quaternion _upperLegLeftBindLocalRotation;
        private Quaternion _upperLegRightBindLocalRotation;
        private Quaternion _upperArmLeftBindLocalRotation;
        private Quaternion _upperArmRightBindLocalRotation;

        private float _walkCycle;

        /// <summary>현재 아이템을 손에 들고 있는지 여부. VLM 브리지·행동 로직이 구독한다.</summary>
        public bool IsHoldingItem => _heldItem != null;

        /// <summary>현재 이동 입력 스냅샷 — 텔레옵 레코더가 행동 라벨(a0/a1)로 읽는다.</summary>
        public Vector2 CurrentMoveInput => _moveInput;

        /// <summary>마지막 interact 발화 시각(Time.time) — 레코더의 a3 구간 판정용. 발화 이력 없으면 음의 무한대.</summary>
        public float LastInteractTime => _lastInteractTime;

        /// <summary>현재 손에 든 아이템. 없으면 null.</summary>
        public PickupableItem HeldItem => _heldItem;

        /// <summary>원본 Player와 같은 화면 중앙 조준으로 선택된 픽업 후보.</summary>
        public PickupableItem CurrentFirstPersonPickupCandidate =>
            _firstPersonPickupTargetingEnabled
                ? _firstPersonPickupCandidate
                : null;

        /// <summary>AI 직원의 화면 중앙 에임 판정에 사용하는 1인칭 카메라.</summary>
        public UnityEngine.Camera AimCamera => _aiCamera;

        /// <summary>
        /// true면 디버그 키보드 조작을 일시 정지한다. AIExecutor가 move_to로 주행하는 동안 설정해,
        /// 디버그 입력(매 프레임 SetMoveInput 덮어쓰기)이 API 주행과 충돌하지 않게 한다.
        /// </summary>
        public bool DebugControlSuppressed { get; set; }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _actor = GetComponent<AIActor>();

            // 손 뼈대 미지정 시 캐릭터 리그 경로에서 자동 탐색한다. (Player_ItemPickup과 동일한 규약)
            if (_handBone == null)
            {
                _handBone = transform.Find(
                    "Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt/Forearm_Right_jnt/Hand_Right_jnt");
            }

            // 절차적 모션에 쓰는 뼈대들을 캐싱하고, 원래 자세(Bind Pose)를 기억해 둔다. (Player_Movement와 동일)
            if (_chestBone == null)
            {
                _chestBone = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt");
            }

            _upperLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt");
            _upperLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt");
            _upperArmLeft = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Left_jnt/Arm_Left_jnt");
            _upperArmRight = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt");

            if (_chestBone != null)
            {
                _chestInitialLocalPosition = _chestBone.localPosition;
            }

            if (_upperLegLeft != null)
            {
                _upperLegLeftBindLocalRotation = _upperLegLeft.localRotation;
            }

            if (_upperLegRight != null)
            {
                _upperLegRightBindLocalRotation = _upperLegRight.localRotation;
            }

            if (_upperArmLeft != null)
            {
                _upperArmLeftBindLocalRotation = _upperArmLeft.localRotation;
            }

            if (_upperArmRight != null)
            {
                _upperArmRightBindLocalRotation = _upperArmRight.localRotation;
            }
        }

        private void Update()
        {
            if (_debugControlEnabled && !DebugControlSuppressed)
            {
                HandleDebugInput();
            }

            bool isWalking = ApplyMovement();
            float walkSin = HandleWalkCycle(isWalking);
            HandleLegSwing(walkSin);
            HandleArmSwing(walkSin);
            HandleBreath();
        }

        // 절차적 팔 동작 이후에도 아이템이 항상 똑바로 서 있도록 월드 기준으로 회전을 재계산한다.
        private void LateUpdate()
        {
            KeepHeldItemUpright();
        }

        // ─────────────────────────── 기능 API (VLM/행동 로직이 호출) ───────────────────────────

        /// <summary>
        /// 이동 입력을 설정한다. x=좌우(스트레이프), y=전후. AI 몸통 기준 로컬 방향이며,
        /// 다시 호출해 갱신하기 전까지 유지된다. 정지하려면 Vector2.zero를 전달한다.
        /// </summary>
        /// <param name="input">이동 방향 벡터 (크기 1 초과 시 1로 클램프)</param>
        public void SetMoveInput(Vector2 input)
        {
            _moveInput = Vector2.ClampMagnitude(input, 1f);
        }

        /// <summary>
        /// 보유 아이템 부착점을 명시적으로 바꾼다. 1인칭 텔레옵에서는 카메라 상대
        /// 앵커를 전달해 트레이가 손뼈 옆 화면 밖으로 사라지지 않게 한다.
        /// </summary>
        public void SetHeldItemAnchor(Transform heldItemAnchor)
        {
            if (heldItemAnchor != null)
            {
                if (!_heldItemAnchorIsOverridden)
                {
                    _heldItemAnchorBeforeOverride = _handBone;
                    _heldItemAnchorIsOverridden = true;
                }
                _handBone = heldItemAnchor;
            }
        }

        /// <summary>텔레옵 전에 사용하던 실제 손뼈 부착점으로 복원한다.</summary>
        public void RestoreHeldItemAnchor()
        {
            if (!_heldItemAnchorIsOverridden)
            {
                return;
            }

            _handBone = _heldItemAnchorBeforeOverride;
            _heldItemAnchorBeforeOverride = null;
            _heldItemAnchorIsOverridden = false;

            if (_heldItem != null && _handBone != null)
            {
                _heldItem.transform.SetParent(_handBone);
                _heldItem.transform.localPosition = _heldItem.HeldLocalPosition;
            }
        }

        /// <summary>
        /// 텔레옵 제어 중에만 원본 Player_ItemPickup과 같은 화면 중앙 조준 픽업을 사용한다.
        /// 일반 AI와 본게임 Player의 동작은 바꾸지 않는다.
        /// </summary>
        public void EnableFirstPersonPickupTargeting(
            UnityEngine.Camera aimCamera,
            float pickupRange,
            float aimRayDistance)
        {
            if (!_firstPersonPickupTargetingEnabled)
            {
                _pickupRangeBeforeFirstPersonTargeting = _pickupRange;
                _aimRayDistanceBeforeFirstPersonTargeting = _aimRayDistance;
                _aimCameraBeforeFirstPersonTargeting = _aiCamera;
            }
            if (aimCamera != null)
            {
                _aiCamera = aimCamera;
            }
            _pickupRange = Mathf.Max(0f, pickupRange);
            _aimRayDistance = Mathf.Max(0f, aimRayDistance);
            _firstPersonPickupTargetingEnabled = true;
            RefreshFirstPersonPickupCandidate();
        }

        /// <summary>텔레옵 조준 픽업을 끝내고 일반 AI의 기존 최근접 픽업 규칙으로 복원한다.</summary>
        public void DisableFirstPersonPickupTargeting()
        {
            if (_firstPersonPickupTargetingEnabled)
            {
                _pickupRange = _pickupRangeBeforeFirstPersonTargeting;
                _aimRayDistance = _aimRayDistanceBeforeFirstPersonTargeting;
                _aiCamera = _aimCameraBeforeFirstPersonTargeting;
            }
            _firstPersonPickupTargetingEnabled = false;
            _firstPersonPickupCandidate = null;
        }

        /// <summary>현재 카메라 포즈로 원본 Player와 동일한 픽업 후보를 다시 계산한다.</summary>
        public void RefreshFirstPersonPickupCandidate()
        {
            if (!_firstPersonPickupTargetingEnabled)
            {
                _firstPersonPickupCandidate = null;
                return;
            }

            _firstPersonPickupCandidate = FindAimedItem();
            if (_heldItem != null &&
                HorizontalSqrDistance(_heldItem.OriginPosition) <=
                _pickupRange * _pickupRange)
            {
                _firstPersonPickupCandidate = null;
            }
        }

        /// <summary>
        /// 몸통을 좌우(yaw)로 회전시킨다. 양수 = 시계 방향. AICameraRig가 이 회전 위에 피치를 얹는다.
        /// </summary>
        /// <param name="yawDegrees">회전할 각도(도)</param>
        public void RotateBy(float yawDegrees)
        {
            transform.Rotate(Vector3.up, yawDegrees, Space.World);
        }

        /// <summary>
        /// 상호작용 범위 내에서 가장 가까운 PickupableItem을 오른손에 든다.
        /// 이미 들고 있거나 범위 내 아이템이 없으면 실패(false).
        /// </summary>
        public bool TryPickup()
        {
            if (_heldItem != null)
            {
                return false;
            }

            if (_firstPersonPickupTargetingEnabled)
            {
                RefreshFirstPersonPickupCandidate();
                return TryReceiveItem(_firstPersonPickupCandidate);
            }

            return TryReceiveItem(FindNearestItemInRange());
        }

        /// <summary>
        /// 아이템을 AI의 오른손에 들려준다 (Actor 규약). AI는 인벤토리 없이 한 손에 하나만 들므로
        /// 이미 들고 있으면 실패(false)한다.
        /// </summary>
        public bool TryReceiveItem(PickupableItem item)
        {
            if (item == null || _heldItem != null || _handBone == null)
            {
                return false;
            }

            // 손 안에서 물리 충돌을 일으키지 않도록 콜라이더를 비활성화한다. (Player_ItemPickup과 동일한 규약)
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = false;
            }

            item.gameObject.SetActive(true);
            item.transform.SetParent(_handBone);
            item.transform.localPosition = item.HeldLocalPosition;
            _heldItem = item;
            return true;
        }

        /// <summary>
        /// 손에 든 아이템의 소유권을 꺼내 넘긴다 (Actor 규약). 들고 있지 않으면 null.
        /// 콜라이더는 꺼진 상태로 유지된다 — 받는 쪽(스테이션)이 필요 시 되살린다.
        /// </summary>
        public PickupableItem TakeHeldItem()
        {
            if (_heldItem == null)
            {
                return null;
            }

            PickupableItem item = _heldItem;
            _heldItem = null;
            item.transform.SetParent(null);
            return item;
        }

        /// <summary>
        /// 손에 든 아이템을 내려놓는다. AI 카메라(눈) 중앙 레이가 범위 내의 "위를 향한 면"(테이블 등)에
        /// 닿으면 그 표면 위에, 아니면 전방 발밑 바닥에 배치한다. 들고 있지 않으면 실패(false).
        /// </summary>
        public bool TryPlace()
        {
            if (_heldItem == null)
            {
                return false;
            }

            PickupableItem item = _heldItem;
            _heldItem = null;

            item.transform.SetParent(null);

            // 기본값: AI의 발 높이를 바닥 기준으로 전방 0.6m 지점
            Vector3 dropPosition = transform.position + transform.forward * 0.6f;
            float surfaceY = transform.position.y;

            // 조준 지점이 범위 안의 윗면이면 그 표면 위에 놓는다 (Player_ItemPickup.DropHeldItem과 동일한 규칙)
            if (_aiCamera != null)
            {
                Ray aimRay = _aiCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore) &&
                    hit.normal.y > 0.5f &&
                    HorizontalSqrDistance(hit.point) <= _pickupRange * _pickupRange)
                {
                    dropPosition = hit.point;
                    surfaceY = hit.point.y;
                }
            }

            item.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            item.transform.position = dropPosition;

            // 렌더러 바운즈 기준으로 아이템의 밑면이 표면에 밀착되도록 y를 보정한다.
            Renderer itemRenderer = item.GetComponentInChildren<Renderer>();
            if (itemRenderer != null)
            {
                float bottomOffset = itemRenderer.bounds.min.y - item.transform.position.y;
                item.transform.position = new Vector3(
                    dropPosition.x, surfaceY - bottomOffset + 0.001f, dropPosition.z);
            }

            // 줍기 시 꺼두었던 콜라이더를 다시 활성화하여 상태 대칭을 유지한다.
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }

            return true;
        }

        /// <summary>
        /// interact(F키 상당) 통합 진입점 — VLA a3 채널·디버그 F키·텔레옵 레코더가 모두 이 함수를
        /// 경유해 학습-추론 상호작용 경로를 일치시킨다 (ai_prd.md §4.4). 손 상태로 분기한다:
        /// 빈손 → 줍기(TryPickup) / 음식이 든 서빙 트레이 → 서빙(ServingTray.TryServeFrom) /
        /// 빈 서빙 트레이 → 반납(InteractionSystem.ReturnTray) /
        /// 일반 아이템 보유 → 내려놓기(TryPlace).
        /// 상승 에지 판정은 호출자 책임이고(키 입력은 GetKeyDown이 곧 에지, VLA 클라이언트는
        /// a3 임계값 상승 에지 판정 후 호출), 발화 후 쿨다운은 이 함수가 공통 적용한다.
        /// </summary>
        public ActionResult TryInteract()
        {
            // 연속 청크에서 interact가 여러 프레임 켜져 있어도 한 번만 발화하도록 쿨다운으로 격리한다
            if (Time.time - _lastInteractTime < _interactCooldownSeconds)
            {
                return ActionResult.Fail(ActionResult.REASON_COOLDOWN,
                    "interact 쿨다운 중 (" + _interactCooldownSeconds + "초)");
            }
            _lastInteractTime = Time.time;

            // 빈손: 범위 내 최근접 아이템 줍기
            if (_heldItem == null)
            {
                return TryPickup()
                    ? ActionResult.Ok(_heldItem.name + " 줍기", _heldItem.transform)
                    : ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "범위 내 주울 아이템 없음");
            }

            // 서빙 트레이 보유: 반경 내 번호·구성 일치 손님에게 서빙 (판정은 공용 함수가 담당)
            ServingTray heldTray = _heldItem.GetComponent<ServingTray>();
            if (heldTray != null)
            {
                if (_actor == null)
                {
                    return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "AIActor 컴포넌트 없음 — 트레이 상호작용 불가");
                }
                if (heldTray.HasLoadedItems)
                {
                    return heldTray.TryServeFrom(_actor);
                }
                if (InteractionSystem.Instance == null)
                {
                    return ActionResult.Fail(
                        ActionResult.REASON_NOT_FOUND,
                        "InteractionSystem 없음 — 빈 트레이 반납 불가");
                }
                return InteractionSystem.Instance.ReturnTray(_actor);
            }

            // 일반 아이템 보유: 조준 지점(윗면) 또는 전방 바닥에 내려놓기
            string placedName = _heldItem.name;
            return TryPlace()
                ? ActionResult.Ok(placedName + " 내려놓기")
                : ActionResult.Fail(ActionResult.REASON_NOT_FOUND, placedName + " 내려놓기 실패");
        }

        // ─────────────────────────── 내부 로직 ───────────────────────────

        /// <summary>
        /// 디버그 키보드 조작: WASD → SetMoveInput, 마우스 좌우 → RotateBy, F → 통합 상호작용.
        /// 실제 기능은 전부 public API(TryInteract 포함)를 경유하므로 VLM 연동 시 이 블록만 꺼지면 되고,
        /// 텔레옵 레코더의 F키도 추론(a3)과 동일한 TryInteract 경로를 지난다.
        /// </summary>
        private void HandleDebugInput()
        {
            SetMoveInput(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")));
            RotateBy(Input.GetAxis("Mouse X") * _debugMouseYawSensitivity);

            if (Input.GetKeyDown(_debugInteractKey))
            {
                TryInteract();
            }
        }

        /// <summary>
        /// 현재 이동 입력과 중력을 CharacterController에 적용한다. (점프 없음)
        /// 실제로 걷고 있는지(입력 + 접지) 여부를 반환한다.
        /// </summary>
        private bool ApplyMovement()
        {
            bool isMoving = _moveInput.sqrMagnitude > 0.0001f;

            Vector3 horizontalMove = Vector3.zero;
            if (isMoving)
            {
                Vector3 moveDirection = transform.right * _moveInput.x + transform.forward * _moveInput.y;
                horizontalMove = moveDirection * _moveSpeed;
            }

            // 접지 상태에서는 수직 속도를 살짝 눌러 지면에 붙이고, 공중에서는 중력을 누적한다.
            bool isGrounded = _controller.isGrounded;
            if (isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }

            _verticalVelocity += _gravity * Time.deltaTime;

            _controller.Move((horizontalMove + Vector3.up * _verticalVelocity) * Time.deltaTime);

            return isMoving && isGrounded;
        }

        /// <summary>
        /// 걷기 주기(0~1 사이를 왕복하는 Sin 값)를 갱신한다. 걷지 않으면 주기를 리셋한다.
        /// </summary>
        private float HandleWalkCycle(bool isWalking)
        {
            if (!isWalking)
            {
                _walkCycle = 0f;
                return 0f;
            }

            _walkCycle += Time.deltaTime * _legSwingFrequency;
            return Mathf.Sin(_walkCycle);
        }

        /// <summary>
        /// 걷는 중에는 양쪽 다리를 앞뒤로 흔들고, 그렇지 않으면 원래 자세(Bind Pose)로 되돌린다.
        /// </summary>
        private void HandleLegSwing(float walkSin)
        {
            if (_upperLegLeft == null || _upperLegRight == null)
            {
                return;
            }

            float swing = walkSin * _legSwingAngle;

            // 부모(Hips)의 현재 월드 회전을 기준으로 삼아, 캐릭터가 방향을 틀어도 다리가 몸을 따라간다.
            Quaternion neutralLeft = _upperLegLeft.parent.rotation * _upperLegLeftBindLocalRotation;
            Quaternion neutralRight = _upperLegRight.parent.rotation * _upperLegRightBindLocalRotation;

            _upperLegLeft.rotation = Quaternion.AngleAxis(swing, transform.right) * neutralLeft;
            _upperLegRight.rotation = Quaternion.AngleAxis(-swing, transform.right) * neutralRight;
        }

        /// <summary>
        /// 걷는 중에는 다리와 반대 위상으로 양팔을 앞뒤로 흔들어 자연스러운 보행 모션을 만든다.
        /// (점프가 없으므로 Player_Movement의 점프 팔 포즈 블렌딩은 두지 않는다)
        /// </summary>
        private void HandleArmSwing(float walkSin)
        {
            if (_upperArmLeft == null || _upperArmRight == null)
            {
                return;
            }

            float swing = walkSin * _armSwingAngle;

            Quaternion neutralLeft = _upperArmLeft.parent.rotation * _upperArmLeftBindLocalRotation;
            Quaternion neutralRight = _upperArmRight.parent.rotation * _upperArmRightBindLocalRotation;

            // 다리와 반대 부호로 회전시켜 왼다리-오른팔이 함께 앞으로 나가도록 한다.
            _upperArmLeft.rotation = Quaternion.AngleAxis(-swing, transform.right) * neutralLeft;
            _upperArmRight.rotation = Quaternion.AngleAxis(swing, transform.right) * neutralRight;
        }

        /// <summary>
        /// Idle 상태에서 가슴 뼈대를 위아래로 천천히 움직여 숨쉬는 모션을 만든다.
        /// </summary>
        private void HandleBreath()
        {
            if (_chestBone == null)
            {
                return;
            }

            float breathOffset = Mathf.Sin(Time.time * _breathSpeed) * _breathHeight;
            _chestBone.localPosition = _chestInitialLocalPosition + new Vector3(0f, breathOffset, 0f);
        }

        /// <summary>
        /// 상호작용 범위 내 최근접 아이템을 찾는다. 가슴 높이 기준 OverlapSphere라
        /// 런타임에 새로 생성된 아이템(조리 결과물 등)도 캐싱 없이 감지된다.
        /// </summary>
        private PickupableItem FindNearestItemInRange()
        {
            Collider[] hits = Physics.OverlapSphere(
                transform.position + Vector3.up, _pickupRange, ~0, QueryTriggerInteraction.Collide);

            PickupableItem nearest = null;
            float nearestSqrDistance = float.MaxValue;

            foreach (Collider hit in hits)
            {
                PickupableItem item = hit.GetComponentInParent<PickupableItem>();
                if (item == null || !item.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float sqrDistance = HorizontalSqrDistance(item.transform.position);
                if (sqrDistance < nearestSqrDistance)
                {
                    nearestSqrDistance = sqrDistance;
                    nearest = item;
                }
            }

            return nearest;
        }

        /// <summary>
        /// Player_ItemPickup.FindAimedItem과 같은 화면 중앙 레이·ShelfSlot·거리 규칙을 사용한다.
        /// 녹화/추론 작업자에게만 활성화된다.
        /// </summary>
        private PickupableItem FindAimedItem()
        {
            if (_aiCamera == null)
            {
                return null;
            }

            Ray aimRay = _aiCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(
                    aimRay,
                    out RaycastHit hit,
                    _aimRayDistance,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            PickupableItem item = hit.collider.GetComponentInParent<PickupableItem>();
            if (item == null)
            {
                return null;
            }

            item = ShelfSlot.RedirectToTop(item);
            if ((item.AimPickupRequiresEmptyHand && _heldItem != null) ||
                item == _heldItem ||
                HorizontalSqrDistance(item.transform.position) >
                _pickupRange * _pickupRange)
            {
                return null;
            }

            return item;
        }

        /// <summary>
        /// 손에 든 아이템을 손 뼈대의 축 방향과 무관하게 월드 기준으로 똑바로 세운다.
        /// </summary>
        private void KeepHeldItemUpright()
        {
            if (_heldItem == null)
            {
                return;
            }

            Quaternion uprightFacing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            _heldItem.transform.rotation = uprightFacing * _heldItem.HeldLocalRotation;
        }

        /// <summary>AI와 지정 지점 사이의 수평(XZ) 제곱 거리를 반환한다.</summary>
        private float HorizontalSqrDistance(Vector3 point)
        {
            Vector3 delta = point - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude;
        }
    }
}
