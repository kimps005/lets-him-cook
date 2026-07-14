using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 손님의 프로시저럴 애니메이션 담당.
    /// Customer의 상태를 읽어 이동 중에는 다리/팔 스윙을, 착석 상태에서는 앉은 자세를 적용한다.
    /// SimplePeople 에셋에 애니메이션 클립이 없어, 기존 Player_Movement와 동일한
    /// "바인드 포즈 기준 + transform.right 축 AngleAxis" 뼈대 직접 제어 규약을 따른다.
    /// </summary>
    [RequireComponent(typeof(Customer))]
    public class CustomerAnimator : MonoBehaviour
    {
        [Header("걷기 스윙")]
        [SerializeField] private float _legSwingAngle = 25f;
        [SerializeField] private float _armSwingAngle = 30f;
        [SerializeField] private float _swingFrequency = 6f;

        [Tooltip("T포즈(프리팹 바인드 포즈)의 팔을 몸 옆으로 내리는 각도")]
        [SerializeField] private float _armDownAngle = 75f;

        [Header("착석 자세")]
        [Tooltip("의자 앉는 면의 바닥 기준 높이")]
        [SerializeField] private float _seatSurfaceHeight = 1.055f;
        [Tooltip("허벅지를 앞으로 올리는 각도 (음수가 전방)")]
        [SerializeField] private float _thighSitAngle = -90f;
        [Tooltip("정강이를 다시 아래로 굽히는 각도 (허벅지의 반대 부호)")]
        [SerializeField] private float _shinSitAngle = 90f;
        [Tooltip("착석 시 팔을 앞으로 내리는 각도")]
        [SerializeField] private float _armSitAngle = -15f;

        private Customer _customer;

        // 제어 대상 뼈 (Awake에서 1회 캐싱 — 매 프레임 Find 금지 규칙 준수)
        private Transform _upperLegLeft;
        private Transform _upperLegRight;
        private Transform _lowerLegLeft;
        private Transform _lowerLegRight;
        private Transform _upperArmLeft;
        private Transform _upperArmRight;
        private Transform _hips;

        // 바인드 포즈(중립 자세) 로컬 회전 백업
        private Quaternion _upperLegLeftBind;
        private Quaternion _upperLegRightBind;
        private Quaternion _lowerLegLeftBind;
        private Quaternion _lowerLegRightBind;
        private Quaternion _upperArmLeftBind;
        private Quaternion _upperArmRightBind;

        private float _standingHipsOffsetY; // 서 있을 때 루트 기준 엉덩이 높이
        private float _walkPhase;
        private bool _wasSeated;
        private float _preSitRootY; // 착석 직전 루트 y (퇴장 시 복원용)
        private Vector3 _lastPosition; // 걷기 판정용 직전 프레임 위치 (계산대 줄에서 정지 시 스윙 방지)

        private void Awake()
        {
            _customer = GetComponent<Customer>();

            // 프리팹의 Animator(SimpleCharacter_5.0)는 클립이 비어 있는데도 힙 본을 간섭해
            // 캐릭터를 바닥에 주저앉히므로 비활성화한다. 손님 포즈는 전부 이 스크립트가 제어한다.
            Animator animator = GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = false;
            }

            _hips = transform.Find("Hips_jnt");
            _upperLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt");
            _upperLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt");
            _lowerLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt/LowerLeg_Left_jnt");
            _lowerLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt/LowerLeg_Right_jnt");
            _upperArmLeft = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Left_jnt/Arm_Left_jnt");
            _upperArmRight = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt");

            // 방어적 검증: 뼈대 구조가 다른 프리팹이면 애니메이션만 포기하고 FSM은 계속 동작하게 둔다
            if (_hips == null || _upperLegLeft == null || _upperLegRight == null ||
                _lowerLegLeft == null || _lowerLegRight == null)
            {
                Debug.LogWarning("[CustomerAnimator] 뼈대를 찾지 못해 애니메이션을 비활성화합니다: " + name, this);
                enabled = false;
                return;
            }

            _upperLegLeftBind = _upperLegLeft.localRotation;
            _upperLegRightBind = _upperLegRight.localRotation;
            _lowerLegLeftBind = _lowerLegLeft.localRotation;
            _lowerLegRightBind = _lowerLegRight.localRotation;
            if (_upperArmLeft != null) { _upperArmLeftBind = _upperArmLeft.localRotation; }
            if (_upperArmRight != null) { _upperArmRightBind = _upperArmRight.localRotation; }

            _standingHipsOffsetY = _hips.position.y - transform.position.y;
            _lastPosition = transform.position;
        }

        // Animator 등 다른 시스템이 뼈를 만진 뒤 최종 포즈를 확정하기 위해 LateUpdate에서 적용한다
        private void LateUpdate()
        {
            bool isSeated =
                _customer.State == CustomerState.Ordering ||
                _customer.State == CustomerState.WaitingForFood ||
                _customer.State == CustomerState.Eating;

            HandleRootHeight(isSeated);

            if (isSeated)
            {
                ApplySitPose();
            }
            else
            {
                ApplyWalkPose();
            }
        }

        /// <summary>착석 진입 시 엉덩이가 의자 면에 오도록 루트를 내리고, 일어설 때 원복한다.</summary>
        private void HandleRootHeight(bool isSeated)
        {
            if (isSeated && !_wasSeated)
            {
                _preSitRootY = transform.position.y;
                float rootOffset = _seatSurfaceHeight - _standingHipsOffsetY;
                Vector3 p = transform.position;
                p.y = _preSitRootY + rootOffset;
                transform.position = p;
            }
            else if (!isSeated && _wasSeated)
            {
                Vector3 p = transform.position;
                p.y = _preSitRootY;
                transform.position = p;
            }
            _wasSeated = isSeated;
        }

        /// <summary>이동 상태: 다리/팔을 반대 위상으로 흔든다. 정지 상태(계산대 줄 대기 등)에서는 중립.</summary>
        private void ApplyWalkPose()
        {
            // 상태만으로는 "줄에 서서 정지 중"을 구분할 수 없으므로 실제 프레임 이동량으로 걷기를 판정한다
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            _lastPosition = transform.position;
            bool isMoving = delta.sqrMagnitude > 0.0000001f;

            float swing = 0f;
            if (isMoving)
            {
                _walkPhase += Time.deltaTime * _swingFrequency;
                swing = Mathf.Sin(_walkPhase) * _legSwingAngle;
            }

            RotateFromBind(_upperLegLeft, _upperLegLeftBind, swing);
            RotateFromBind(_upperLegRight, _upperLegRightBind, -swing);
            RotateFromBind(_lowerLegLeft, _lowerLegLeftBind, 0f);
            RotateFromBind(_lowerLegRight, _lowerLegRightBind, 0f);

            float armSwing = isMoving ? Mathf.Sin(_walkPhase) * _armSwingAngle : 0f;
            RotateArmFromBind(_upperArmLeft, _upperArmLeftBind, -armSwing, 1f); // 팔은 반대쪽 다리와 동조
            RotateArmFromBind(_upperArmRight, _upperArmRightBind, armSwing, -1f);
        }

        /// <summary>착석 상태: 허벅지 전방 90도 + 정강이 하방 굽힘 + 팔 살짝 앞.</summary>
        private void ApplySitPose()
        {
            RotateFromBind(_upperLegLeft, _upperLegLeftBind, _thighSitAngle);
            RotateFromBind(_upperLegRight, _upperLegRightBind, _thighSitAngle);
            RotateFromBind(_lowerLegLeft, _lowerLegLeftBind, _shinSitAngle);
            RotateFromBind(_lowerLegRight, _lowerLegRightBind, _shinSitAngle);
            RotateArmFromBind(_upperArmLeft, _upperArmLeftBind, _armSitAngle, 1f);
            RotateArmFromBind(_upperArmRight, _upperArmRightBind, _armSitAngle, -1f);
        }

        /// <summary>
        /// 부모의 현재 월드 회전 × 바인드 로컬 회전을 중립으로 삼아,
        /// 캐릭터 오른쪽 축(transform.right) 기준으로 각도를 더해 적용한다.
        /// </summary>
        private void RotateFromBind(Transform bone, Quaternion bindLocalRotation, float angle)
        {
            if (bone == null)
            {
                return;
            }
            Quaternion neutral = bone.parent.rotation * bindLocalRotation;
            bone.rotation = Quaternion.AngleAxis(angle, transform.right) * neutral;
        }

        /// <summary>
        /// 팔 전용: 프리팹 바인드 포즈(T포즈)의 팔을 먼저 몸 옆으로 내린 뒤(transform.forward 축),
        /// 스윙/착석 각도를 적용한다(transform.right 축). downSign: 왼팔 +1, 오른팔 -1.
        /// </summary>
        private void RotateArmFromBind(Transform bone, Quaternion bindLocalRotation, float angle, float downSign)
        {
            if (bone == null)
            {
                return;
            }
            Quaternion neutral = bone.parent.rotation * bindLocalRotation;
            Quaternion armDown = Quaternion.AngleAxis(downSign * _armDownAngle, transform.forward);
            bone.rotation = Quaternion.AngleAxis(angle, transform.right) * armDown * neutral;
        }
    }
}
