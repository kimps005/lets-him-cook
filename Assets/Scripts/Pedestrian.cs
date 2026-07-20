using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 길거리 행인 한 명. 인도 위를 X축 방향으로 걷다가 도로 끝을 벗어나면
    /// 반대편 끝으로 되돌아가 순환한다 (VehiclePatrol과 동일 규약).
    /// SimplePeople 계열 에셋에 애니메이션 클립이 없어, CustomerAnimator와 동일한
    /// "바인드 포즈 기준 + transform 축 AngleAxis" 뼈대 직접 제어로 걷기 스윙을 적용한다.
    /// PedestrianSpawner가 런타임에 부착/초기화한다 (프리팹 원본 무수정 규약).
    /// </summary>
    public class Pedestrian : MonoBehaviour
    {
        private const float ARM_DOWN_ANGLE = 75f;  // T포즈 팔을 몸 옆으로 내리는 각 (CustomerAnimator와 동일값)
        private const float LEG_SWING_ANGLE = 25f;
        private const float ARM_SWING_ANGLE = 30f;

        private float _minX;
        private float _maxX;
        private float _speed;
        private Vector3 _dir;
        private float _walkPhase;

        private Transform _upperLegLeft;
        private Transform _upperLegRight;
        private Transform _upperArmLeft;
        private Transform _upperArmRight;
        private Quaternion _upperLegLeftBind;
        private Quaternion _upperLegRightBind;
        private Quaternion _upperArmLeftBind;
        private Quaternion _upperArmRightBind;
        private bool _canSwing;

        /// <summary>스포너가 생성 직후 호출해 보행 범위/속도/방향을 주입한다.</summary>
        public void Initialize(float minX, float maxX, float speed, int direction)
        {
            _minX = minX;
            _maxX = maxX;
            _speed = speed;
            _dir = direction >= 0 ? Vector3.right : Vector3.left;
            transform.rotation = Quaternion.LookRotation(_dir);
        }

        private void Start()
        {
            // 클립 없는 Animator가 힙 본을 간섭해 캐릭터를 주저앉히므로 끈다 (CustomerAnimator와 동일 규약)
            Animator animator = GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = false;
            }

            _upperLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt");
            _upperLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt");
            _upperArmLeft = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Left_jnt/Arm_Left_jnt");
            _upperArmRight = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt");

            // 방어: 뼈대 구조가 다른 프리팹이면 스윙만 포기하고 이동은 계속한다
            _canSwing = _upperLegLeft != null && _upperLegRight != null;
            if (_canSwing)
            {
                _upperLegLeftBind = _upperLegLeft.localRotation;
                _upperLegRightBind = _upperLegRight.localRotation;
            }
            if (_upperArmLeft != null) { _upperArmLeftBind = _upperArmLeft.localRotation; }
            if (_upperArmRight != null) { _upperArmRightBind = _upperArmRight.localRotation; }

            // 행인끼리 걸음이 동기화돼 보이지 않도록 위상을 무작위로 시작한다
            _walkPhase = Random.value * Mathf.PI * 2f;
        }

        private void Update()
        {
            transform.position += _dir * (_speed * Time.deltaTime);

            // 도로 끝에 도달하면 반대쪽 끝으로 순간이동하여 루프 (VehiclePatrol과 동일)
            if (_dir.x > 0f && transform.position.x > _maxX)
            {
                transform.position = new Vector3(_minX, transform.position.y, transform.position.z);
            }
            else if (_dir.x < 0f && transform.position.x < _minX)
            {
                transform.position = new Vector3(_maxX, transform.position.y, transform.position.z);
            }

            if (!_canSwing)
            {
                return;
            }

            // 걷기 스윙: 다리는 반대 위상, 팔은 반대쪽 다리와 동조 — 보폭 빈도는 속도에 비례
            _walkPhase += Time.deltaTime * (_speed * 2f + 2.5f);
            float swing = Mathf.Sin(_walkPhase) * LEG_SWING_ANGLE;
            RotateFromBind(_upperLegLeft, _upperLegLeftBind, swing);
            RotateFromBind(_upperLegRight, _upperLegRightBind, -swing);

            float armSwing = Mathf.Sin(_walkPhase) * ARM_SWING_ANGLE;
            RotateArmFromBind(_upperArmLeft, _upperArmLeftBind, -armSwing, 1f);
            RotateArmFromBind(_upperArmRight, _upperArmRightBind, armSwing, -1f);
        }

        /// <summary>부모의 현재 회전 × 바인드 로컬 회전을 중립으로 삼아 오른쪽 축 기준 각도를 더한다.</summary>
        private void RotateFromBind(Transform bone, Quaternion bindLocalRotation, float angle)
        {
            Quaternion neutral = bone.parent.rotation * bindLocalRotation;
            bone.rotation = Quaternion.AngleAxis(angle, transform.right) * neutral;
        }

        /// <summary>팔 전용: T포즈 팔을 먼저 몸 옆으로 내린 뒤 스윙을 적용한다. downSign: 왼팔 +1, 오른팔 -1.</summary>
        private void RotateArmFromBind(Transform bone, Quaternion bindLocalRotation, float angle, float downSign)
        {
            if (bone == null)
            {
                return;
            }
            Quaternion neutral = bone.parent.rotation * bindLocalRotation;
            Quaternion armDown = Quaternion.AngleAxis(downSign * ARM_DOWN_ANGLE, transform.forward);
            bone.rotation = Quaternion.AngleAxis(angle, transform.right) * armDown * neutral;
        }
    }
}
