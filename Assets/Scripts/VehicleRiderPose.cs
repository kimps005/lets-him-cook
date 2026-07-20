using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 차량 탑승자(운전자/라이더)에게 앉은 포즈를 한 번 적용하는 컴포넌트.
    /// SimplePeople 계열 에셋에 애니메이션 클립이 없어, CustomerAnimator·Player_Movement와 동일한
    /// "바인드 포즈 기준 + transform 축 AngleAxis" 뼈대 직접 제어 규약을 따른다.
    /// 프리팹 원본을 수정하지 않기 위해 VehiclePatrol이 Awake에서 자식 캐릭터에 런타임 부착한다.
    /// </summary>
    public class VehicleRiderPose : MonoBehaviour
    {
        [Header("착석 포즈 각도")]
        [Tooltip("허벅지를 앞으로 올리는 각도 (음수가 전방)")]
        [SerializeField] private float _thighAngle = -80f;
        [Tooltip("정강이를 다시 아래로 굽히는 각도")]
        [SerializeField] private float _shinAngle = 80f;
        [Tooltip("T포즈의 팔을 몸 옆으로 내리는 각도 (핸들을 잡도록 완전히 내리지 않는다)")]
        [SerializeField] private float _armDownAngle = 60f;
        [Tooltip("팔을 앞으로 뻗는 각도 (음수가 전방 — 운전대/핸들 방향)")]
        [SerializeField] private float _armForwardAngle = -40f;

        private void Start()
        {
            // 클립 없는 Animator가 힙 본을 간섭해 캐릭터를 주저앉히므로 끈다 (CustomerAnimator와 동일 규약)
            Animator animator = GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = false;
            }

            Transform upperLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt");
            Transform upperLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt");
            Transform lowerLegLeft = transform.Find("Hips_jnt/UpperLeg_Left_jnt/LowerLeg_Left_jnt");
            Transform lowerLegRight = transform.Find("Hips_jnt/UpperLeg_Right_jnt/LowerLeg_Right_jnt");
            Transform upperArmLeft = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Left_jnt/Arm_Left_jnt");
            Transform upperArmRight = transform.Find("Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt");

            // 방어적 검증: 뼈대 구조가 다른 프리팹이면 포즈만 포기한다 (차량 주행에는 영향 없음)
            if (upperLegLeft == null || upperLegRight == null || lowerLegLeft == null || lowerLegRight == null)
            {
                Debug.LogWarning("[VehicleRiderPose] 다리 뼈대를 찾지 못해 착석 포즈를 건너뜁니다: " + name, this);
                return;
            }

            // 부모부터 순서대로 적용해야 자식 본의 중립(부모 현재 회전 × 바인드 로컬 회전)이 올바르다
            RotateBone(upperLegLeft, _thighAngle);
            RotateBone(upperLegRight, _thighAngle);
            RotateBone(lowerLegLeft, _shinAngle);
            RotateBone(lowerLegRight, _shinAngle);
            RotateArm(upperArmLeft, 1f);
            RotateArm(upperArmRight, -1f);
        }

        /// <summary>현재(바인드) 자세를 중립으로 삼아 캐릭터 오른쪽 축 기준으로 각도를 더한다.</summary>
        private void RotateBone(Transform bone, float angle)
        {
            bone.rotation = Quaternion.AngleAxis(angle, transform.right) * bone.rotation;
        }

        /// <summary>팔 전용: T포즈 팔을 몸 옆으로 내린 뒤(forward 축) 앞으로 뻗는다(right 축). downSign: 왼팔 +1, 오른팔 -1.</summary>
        private void RotateArm(Transform bone, float downSign)
        {
            if (bone == null)
            {
                return;
            }
            Quaternion armDown = Quaternion.AngleAxis(downSign * _armDownAngle, transform.forward);
            bone.rotation = Quaternion.AngleAxis(_armForwardAngle, transform.right) * armDown * bone.rotation;
        }
    }
}
