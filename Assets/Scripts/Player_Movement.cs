using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어 캐릭터의 이동, 점프, 그리고 Idle/Walk 상태에 따른 절차적(Procedural) 모션을 담당하는 스크립트.
    /// 이 프로젝트의 캐릭터 애니메이션 클립이 존재하지 않아 Animator 대신 뼈대(Transform)를 직접 제어한다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Player_Movement : MonoBehaviour
    {
        [Header("이동 설정")]
        [SerializeField] private float _moveSpeed = 3.5f;

        [Header("마우스 시점 회전 설정")]
        [SerializeField] private float _mouseYawSensitivity = 2f;

        [Header("점프 설정")]
        [SerializeField] private float _jumpHeight = 1.2f;
        [SerializeField] private float _gravity = -20f;

        [Header("넉백 설정")]
        [SerializeField] private float _knockbackDecayPerSecond = 12f;

        [Header("대쉬 설정")]
        [SerializeField] private KeyCode _dashKey = KeyCode.LeftShift;
        [SerializeField] private float _dashSpeedMultiplier = 1.8f;

        [Header("스테미너 설정")]
        [SerializeField] private float _maxStamina = 100f;
        [SerializeField] private float _dashStaminaCostPerSecond = 20f;
        [SerializeField] private float _jumpStaminaCost = 15f;
        [SerializeField] private float _staminaRegenPerSecond = 12f;

        [Tooltip("스테미너가 바닥난(탈진) 뒤 대쉬가 다시 가능해지는 회복 기준치")]
        [SerializeField] private float _dashRecoveryThreshold = 30f;

        [Header("Idle 숨쉬기 설정")]
        [SerializeField] private Transform _chestBone;
        [SerializeField] private float _breathSpeed = 1.2f;
        [SerializeField] private float _breathHeight = 0.045f;

        [Header("Walk 다리 스윙 설정")]
        [SerializeField] private float _legSwingAngle = 25f;
        [SerializeField] private float _legSwingFrequency = 6f;

        [Header("Walk 팔 스윙 설정")]
        [SerializeField] private float _armSwingAngle = 30f;

        [Header("점프 팔 포즈 설정")]
        [SerializeField] private float _jumpArmSpreadAngle = 50f;
        [SerializeField] private float _jumpArmRaiseAngle = 20f;
        [SerializeField] private float _jumpPoseBlendSpeed = 8f;

        [Header("댄스 설정")]
        [SerializeField] private KeyCode _danceKey = KeyCode.G;
        [SerializeField] private float _danceArmSwingAngle = 55f;
        [SerializeField] private float _danceArmSwingSpeed = 10f;
        [SerializeField] private float _danceArmJitterAngle = 20f;
        [SerializeField] private float _danceArmJitterSpeed = 22f;
        [SerializeField] private float _danceLegSwingAngle = 22f;
        [SerializeField] private float _danceLegSwingSpeed = 9f;
        [SerializeField] private float _danceHipSwayAngle = 18f;
        [SerializeField] private float _danceHipSwaySpeed = 13f;
        [SerializeField] private float _danceBounceHeight = 0.12f;
        [SerializeField] private float _danceBounceSpeed = 11f;
        [SerializeField] private float _danceCycleDuration = 2.4f;
        [SerializeField] private float _danceSpinDuration = 0.6f;
        [SerializeField] private float _danceSpinArmRaiseAngle = 160f;

        private CharacterController _controller;
        private Transform _upperLegLeft;
        private Transform _upperLegRight;
        private Transform _upperArmLeft;
        private Transform _upperArmRight;
        private Transform _hipsBone;

        private Vector3 _chestInitialLocalPosition;
        private Quaternion _upperLegLeftBindLocalRotation;
        private Quaternion _upperLegRightBindLocalRotation;
        private Quaternion _upperArmLeftBindLocalRotation;
        private Quaternion _upperArmRightBindLocalRotation;
        private Quaternion _hipsBindLocalRotation;

        private Vector3 _verticalVelocity;
        private Vector3 _knockbackVelocity;
        private float _walkCycle;
        private float _jumpPoseWeight;

        private float _currentStamina;
        private bool _isDashing;
        private bool _isExhausted; // 스테미너가 바닥나 회복 기준치까지 대쉬가 잠긴 상태

        private bool _isDancing;
        private bool _isInSpinPhase;
        private bool _danceSpinUsesRightArm;
        private float _danceTimer;

        /// <summary>
        /// 현재 감정표현(춤) 동작 중인지 여부. 카메라 시점 전환(CameraRig) 등 외부 시스템이 구독한다.
        /// </summary>
        public bool IsPerformingEmotion => _isDancing;

        /// <summary>현재 스테미너 비율(0~1). 스테미너 UI가 구독한다.</summary>
        public float StaminaNormalized => _currentStamina / _maxStamina;

        /// <summary>점프에 필요한 스테미너가 남아 있는지 여부. 스테미너 UI의 경고 표시가 구독한다.</summary>
        public bool HasStaminaForJump => _currentStamina >= _jumpStaminaCost;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _currentStamina = _maxStamina;
            _mouseYawSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);

            if (_chestBone == null)
            {
                _chestBone = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt");
            }

            _upperLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt");
            _upperLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt");
            _upperArmLeft = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Left_jnt/Arm_Left_jnt");
            _upperArmRight = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt");
            _hipsBone = transform.Find("Hips_jnt");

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

            if (_hipsBone != null)
            {
                _hipsBindLocalRotation = _hipsBone.localRotation;
            }
        }

        private void Update()
        {
            HandleDanceToggle();

            if (_isDancing)
            {
                // 춤추는 동안에는 대쉬 상태를 해제하고 스테미너만 회복시킨다.
                _isDashing = false;
                HandleStamina();
                HandleDance();
                return;
            }

            HandleMouseLook();
            bool isWalking = HandleMoveAndJump();
            HandleStamina();
            float walkSin = HandleWalkCycle(isWalking);
            HandleJumpPose();
            HandleLegSwing(walkSin);
            HandleArmSwing(walkSin);
            HandleBreath();
        }

        /// <summary>
        /// 외부(차량 등)에서 넉백을 가한다. VehiclePatrol이 SendMessage("ApplyKnockback", ...)로 호출한다.
        /// 수평 성분은 감쇠하는 넉백 속도로, 수직 성분은 기존 중력 처리 파이프라인(_verticalVelocity)로 넘긴다.
        /// </summary>
        /// <param name="velocity">넉백 속도 벡터 (수평 세기 + 위쪽 세기)</param>
        public void ApplyKnockback(Vector3 velocity)
        {
            _knockbackVelocity = new Vector3(velocity.x, 0f, velocity.z);

            if (velocity.y > 0f)
            {
                _verticalVelocity.y = velocity.y;
            }

            // 춤추는 중이었다면 즉시 취소한다. (춤 상태에서는 이동 처리가 생략되어 넉백이 적용되지 않기 때문)
            if (_isDancing)
            {
                _isDancing = false;
                ResetDancePose();
            }
        }

        /// <summary>
        /// 댄스 키 입력으로 춤 상태를 켜고 끈다. 춤추는 도중 이동/점프 입력이 들어오면 자동으로 취소한다.
        /// </summary>
        private void HandleDanceToggle()
        {
            if (Input.GetKeyDown(_danceKey))
            {
                _isDancing = !_isDancing;

                if (_isDancing)
                {
                    _danceTimer = 0f;
                    _isInSpinPhase = false;
                    _danceSpinUsesRightArm = true;
                }
                else
                {
                    ResetDancePose();
                }

                return;
            }

            if (!_isDancing)
            {
                return;
            }

            Vector2 moveInput = ReadMoveInput();
            bool wantsToMove = moveInput.sqrMagnitude > 0.01f || Input.GetButtonDown("Jump");

            if (wantsToMove)
            {
                _isDancing = false;
                ResetDancePose();
            }
        }

        /// <summary>
        /// 댄스 사이클을 진행시킨다. 사이클 끝부분에서는 한 손을 뻗으며 제자리 회전하는 스핀 동작을 넣고,
        /// 스핀이 끝날 때마다 다음 사이클에서는 반대쪽 손으로 스핀하도록 교대한다.
        /// </summary>
        private void HandleDance()
        {
            _danceTimer += Time.deltaTime;

            float spinStartTime = _danceCycleDuration - _danceSpinDuration;
            bool shouldSpinNow = _danceTimer >= spinStartTime;

            if (shouldSpinNow)
            {
                _isInSpinPhase = true;
                HandleDanceSpin(_danceTimer - spinStartTime);
            }
            else
            {
                if (_isInSpinPhase)
                {
                    _isInSpinPhase = false;
                    _danceSpinUsesRightArm = !_danceSpinUsesRightArm;
                }

                HandleDanceBase();
            }

            if (_danceTimer >= _danceCycleDuration)
            {
                _danceTimer -= _danceCycleDuration;
            }
        }

        /// <summary>
        /// 기본 댄스 스텝: 팔과 다리를 좌우로 흔들고, 엉덩이를 좌우로 스윙하며, 가슴을 위아래로 통통 튄다.
        /// </summary>
        private void HandleDanceBase()
        {
            float t = Time.time;
            float armSwing = Mathf.Sin(t * _danceArmSwingSpeed) * _danceArmSwingAngle;
            float armJitter = Mathf.Sin(t * _danceArmJitterSpeed) * _danceArmJitterAngle;
            float legSwing = Mathf.Sin(t * _danceLegSwingSpeed) * _danceLegSwingAngle;
            float hipSway = Mathf.Sin(t * _danceHipSwaySpeed) * _danceHipSwayAngle;
            float bounce = Mathf.Abs(Mathf.Sin(t * _danceBounceSpeed)) * _danceBounceHeight;

            if (_upperArmLeft != null && _upperArmRight != null)
            {
                Quaternion neutralLeft = _upperArmLeft.parent.rotation * _upperArmLeftBindLocalRotation;
                Quaternion neutralRight = _upperArmRight.parent.rotation * _upperArmRightBindLocalRotation;

                // 큰 스윙 위에 빠른 잔진동을 얹어 팔이 정신없이 흔들리는 느낌을 준다.
                Quaternion leftMotion = Quaternion.AngleAxis(-armSwing, transform.forward) * Quaternion.AngleAxis(armJitter, transform.right);
                Quaternion rightMotion = Quaternion.AngleAxis(armSwing, transform.forward) * Quaternion.AngleAxis(-armJitter, transform.right);

                _upperArmLeft.rotation = leftMotion * neutralLeft;
                _upperArmRight.rotation = rightMotion * neutralRight;
            }

            if (_upperLegLeft != null && _upperLegRight != null)
            {
                Quaternion neutralLeft = _upperLegLeft.parent.rotation * _upperLegLeftBindLocalRotation;
                Quaternion neutralRight = _upperLegRight.parent.rotation * _upperLegRightBindLocalRotation;
                _upperLegLeft.rotation = Quaternion.AngleAxis(legSwing, transform.right) * neutralLeft;
                _upperLegRight.rotation = Quaternion.AngleAxis(-legSwing, transform.right) * neutralRight;
            }

            if (_hipsBone != null)
            {
                Quaternion neutralHips = _hipsBone.parent.rotation * _hipsBindLocalRotation;
                _hipsBone.rotation = Quaternion.AngleAxis(hipSway, transform.forward) * neutralHips;
            }

            if (_chestBone != null)
            {
                _chestBone.localPosition = _chestInitialLocalPosition + new Vector3(0f, bounce, 0f);
            }
        }

        /// <summary>
        /// 스핀 동작: 캐릭터를 제자리에서 360도 회전시키면서, 한쪽 손을 위로 뻗어 올린다.
        /// 팔을 뻗는 각도는 스핀 도중 사인 곡선으로 부드럽게 올라갔다 내려온다.
        /// </summary>
        private void HandleDanceSpin(float elapsedInSpin)
        {
            float spinSpeedDegPerSec = 360f / _danceSpinDuration;
            transform.Rotate(Vector3.up, spinSpeedDegPerSec * Time.deltaTime, Space.World);

            float progress = Mathf.Clamp01(elapsedInSpin / _danceSpinDuration);
            float raiseAngle = Mathf.Sin(progress * Mathf.PI) * _danceSpinArmRaiseAngle;

            if (_upperArmLeft != null && _upperArmRight != null)
            {
                Quaternion neutralLeft = _upperArmLeft.parent.rotation * _upperArmLeftBindLocalRotation;
                Quaternion neutralRight = _upperArmRight.parent.rotation * _upperArmRightBindLocalRotation;
                Quaternion raisedLeft = Quaternion.AngleAxis(-raiseAngle, transform.right) * neutralLeft;
                Quaternion raisedRight = Quaternion.AngleAxis(-raiseAngle, transform.right) * neutralRight;

                _upperArmLeft.rotation = _danceSpinUsesRightArm ? neutralLeft : raisedLeft;
                _upperArmRight.rotation = _danceSpinUsesRightArm ? raisedRight : neutralRight;
            }

            if (_upperLegLeft != null && _upperLegRight != null)
            {
                _upperLegLeft.rotation = _upperLegLeft.parent.rotation * _upperLegLeftBindLocalRotation;
                _upperLegRight.rotation = _upperLegRight.parent.rotation * _upperLegRightBindLocalRotation;
            }

            if (_hipsBone != null)
            {
                _hipsBone.rotation = _hipsBone.parent.rotation * _hipsBindLocalRotation;
            }
        }

        /// <summary>
        /// 댄스 상태를 벗어날 때 엉덩이 뼈대를 바인드 포즈로 되돌린다.
        /// (팔/다리/가슴은 평상시 이동 로직이 매 프레임 다시 계산하므로 별도 리셋이 필요 없다.)
        /// </summary>
        private void ResetDancePose()
        {
            if (_hipsBone != null)
            {
                _hipsBone.localRotation = _hipsBindLocalRotation;
            }
        }

        /// <summary>
        /// 마우스 좌우 움직임으로 캐릭터의 좌우 시점(yaw)을 회전시킨다.
        /// </summary>
        private void HandleMouseLook()
        {
            // 레시피 북이 펼쳐진 동안에는 마우스가 커서(페이지 넘김 화살표) 몫이다.
            // 시점만 막고 이동(WASD)은 그대로 두어 책을 보며 걸어다닐 수 있게 한다.
            if (Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            _mouseYawSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
            float mouseX = Input.GetAxis("Mouse X") * _mouseYawSensitivity;
            transform.Rotate(Vector3.up, mouseX, Space.World);
        }

        /// <summary>
        /// 이동 입력(x=좌우, y=앞뒤)을 읽는다. 설정창에서 바꾼 이동 키(KeyBindings)를 따르고,
        /// 방향키는 보조 입력으로 유지하되 레시피 북이 펼쳐진 동안에는 페이지 넘김 몫이라 제외한다.
        /// </summary>
        private static Vector2 ReadMoveInput()
        {
            float x = KeyAxis(KeyBindings.Right, KeyBindings.Left);
            float z = KeyAxis(KeyBindings.Forward, KeyBindings.Backward);

            if (!Gameplay.RecipeBookUI.IsBookOpen)
            {
                if (x == 0f)
                {
                    x = KeyAxis(KeyCode.RightArrow, KeyCode.LeftArrow);
                }
                if (z == 0f)
                {
                    z = KeyAxis(KeyCode.UpArrow, KeyCode.DownArrow);
                }
            }
            return new Vector2(x, z);
        }

        /// <summary>두 키를 ±1 축 값으로 변환한다 (동시에 누르면 0).</summary>
        private static float KeyAxis(KeyCode positive, KeyCode negative)
        {
            return (Input.GetKey(positive) ? 1f : 0f) - (Input.GetKey(negative) ? 1f : 0f);
        }

        /// <summary>
        /// 이동 키/방향키 입력으로 이동하고 Space 키로 점프한다. 실제로 걷고 있는지 여부를 반환한다.
        /// 이동 방향은 (마우스로 회전하는) 캐릭터의 현재 정면을 기준으로 한다.
        /// </summary>
        private bool HandleMoveAndJump()
        {
            Vector2 moveInput = ReadMoveInput();
            Vector3 inputDirection = new Vector3(moveInput.x, 0f, moveInput.y);
            bool isMoving = inputDirection.sqrMagnitude > 0.01f;

            // 대쉬는 "이동 중 + 대쉬 키 유지 + 스테미너 잔량 + 탈진 아님"이 모두 충족될 때만 발동한다.
            // (탈진 게이트가 없으면 바닥나도 매 프레임 자동회복분을 소모하며 계속 달릴 수 있다)
            _isDashing = isMoving && Input.GetKey(_dashKey) && _currentStamina > 0f && !_isExhausted;

            Vector3 horizontalMove = Vector3.zero;
            if (isMoving)
            {
                inputDirection.Normalize();
                Vector3 moveDirection = transform.right * inputDirection.x + transform.forward * inputDirection.z;
                float currentSpeed = _isDashing ? _moveSpeed * _dashSpeedMultiplier : _moveSpeed;
                horizontalMove = moveDirection * currentSpeed;
            }

            bool isGrounded = _controller.isGrounded;
            if (isGrounded)
            {
                if (_verticalVelocity.y < 0f)
                {
                    _verticalVelocity.y = -2f;
                }

                // 점프는 필요한 스테미너가 남아 있을 때만 가능하며, 발동 즉시 소모한다.
                if (Input.GetButtonDown("Jump") && _currentStamina >= _jumpStaminaCost)
                {
                    _currentStamina -= _jumpStaminaCost;
                    _verticalVelocity.y = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
                }
            }

            _verticalVelocity.y += _gravity * Time.deltaTime;

            // 넉백 수평 속도는 매 프레임 0을 향해 감쇠시켜, 날아간 뒤 자연스럽게 멈추도록 한다.
            _knockbackVelocity = Vector3.MoveTowards(_knockbackVelocity, Vector3.zero, _knockbackDecayPerSecond * Time.deltaTime);

            Vector3 finalMove = horizontalMove + _knockbackVelocity + new Vector3(0f, _verticalVelocity.y, 0f);
            _controller.Move(finalMove * Time.deltaTime);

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

            // 대쉬 중에는 이동 속도에 맞춰 다리/팔 스윙 주기도 빨라지도록 배수를 적용한다.
            float cycleSpeedMultiplier = _isDashing ? _dashSpeedMultiplier : 1f;
            _walkCycle += Time.deltaTime * _legSwingFrequency * cycleSpeedMultiplier;
            return Mathf.Sin(_walkCycle);
        }

        /// <summary>
        /// 대쉬 중에는 스테미너를 초당 비용만큼 소모하고, 그 외에는 초당 회복량만큼 회복시킨다.
        /// </summary>
        private void HandleStamina()
        {
            if (_isDashing)
            {
                _currentStamina -= _dashStaminaCostPerSecond * Time.deltaTime;
            }
            else
            {
                _currentStamina += _staminaRegenPerSecond * Time.deltaTime;
            }

            _currentStamina = Mathf.Clamp(_currentStamina, 0f, _maxStamina);

            // 탈진 판정: 바닥나면 잠그고, 회복 기준치를 넘어야 다시 대쉬를 허용한다 (히스테리시스)
            if (_currentStamina <= 0f)
            {
                _isExhausted = true;
            }
            else if (_isExhausted && _currentStamina >= _dashRecoveryThreshold)
            {
                _isExhausted = false;
            }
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
        /// 공중에 떠 있는 동안 0→1로 부드럽게 차오르고, 착지하면 다시 0으로 돌아오는 점프 포즈 가중치를 갱신한다.
        /// </summary>
        private void HandleJumpPose()
        {
            float target = _controller.isGrounded ? 0f : 1f;
            _jumpPoseWeight = Mathf.MoveTowards(_jumpPoseWeight, target, Time.deltaTime * _jumpPoseBlendSpeed);
        }

        /// <summary>
        /// 걷는 중에는 다리와 반대 위상으로 양팔을 앞뒤로 흔들고(자연스러운 보행),
        /// 공중에 떠 있을 때는 양팔을 옆으로 벌려 입체감 있는 점프 포즈를 만든다.
        /// </summary>
        private void HandleArmSwing(float walkSin)
        {
            if (_upperArmLeft == null || _upperArmRight == null)
            {
                return;
            }

            float swing = walkSin * _armSwingAngle;
            float spread = _jumpPoseWeight * _jumpArmSpreadAngle;
            float raise = _jumpPoseWeight * _jumpArmRaiseAngle;

            Quaternion neutralLeft = _upperArmLeft.parent.rotation * _upperArmLeftBindLocalRotation;
            Quaternion neutralRight = _upperArmRight.parent.rotation * _upperArmRightBindLocalRotation;

            // 걷기: 다리와 반대 부호로 회전시켜 왼다리-오른팔이 함께 앞으로 나가도록 한다.
            Quaternion walkRotLeft = Quaternion.AngleAxis(-swing, transform.right);
            Quaternion walkRotRight = Quaternion.AngleAxis(swing, transform.right);

            // 점프: 옆으로 벌리고(transform.forward 축) 살짝 앞으로 들어올린다(transform.right 축).
            Quaternion jumpRotLeft = Quaternion.AngleAxis(-spread, transform.forward) * Quaternion.AngleAxis(-raise, transform.right);
            Quaternion jumpRotRight = Quaternion.AngleAxis(spread, transform.forward) * Quaternion.AngleAxis(-raise, transform.right);

            _upperArmLeft.rotation = jumpRotLeft * walkRotLeft * neutralLeft;
            _upperArmRight.rotation = jumpRotRight * walkRotRight * neutralRight;
        }

        private void HandleBreath()
        {
            if (_chestBone == null)
            {
                return;
            }

            float breathOffset = Mathf.Sin(Time.time * _breathSpeed) * _breathHeight;
            _chestBone.localPosition = _chestInitialLocalPosition + new Vector3(0f, breathOffset, 0f);
        }
    }
}
