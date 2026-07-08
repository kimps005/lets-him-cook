using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 1인칭 시점에서 아이템을 들고 있을 때, 오른팔을 카메라 앞(화면 오른쪽 아래)으로 들어 올려
    /// 들고 있는 손과 아이템이 보이도록 하는 프로시저럴 뷰모델 연출 스크립트.
    /// CameraRig(기본 실행 순서 0)가 카메라 포즈를 확정한 뒤에 팔을 정렬해야 하므로 실행 순서를 늦춘다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class Player_FirstPersonHand : MonoBehaviour
    {
        [Header("참조 (비워두면 자동 탐색)")]
        [SerializeField] private Scripts.Camera.CameraRig _cameraRig;
        [SerializeField] private Player_ItemPickup _itemPickup;

        [Header("1인칭 손 위치 (카메라 기준 오프셋)")]
        [SerializeField] private float _forwardOffset = 0.6f;
        [SerializeField] private float _rightOffset = 0.32f;
        [SerializeField] private float _downOffset = 0.38f;

        private Transform _cameraTransform;
        private Transform _upperArmRight;
        private Transform _handRight;
        private Quaternion _upperArmRightBindLocalRotation;

        private void Awake()
        {
            _itemPickup = _itemPickup != null ? _itemPickup : GetComponent<Player_ItemPickup>();

            _upperArmRight = transform.Find(
                "Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt");
            _handRight = transform.Find(
                "Hips_jnt/Spine_jnt/Spine_jnt 1/Chest_jnt/Shoulder_Right_jnt/Arm_Right_jnt/Forearm_Right_jnt/Hand_Right_jnt");

            if (_upperArmRight != null)
            {
                _upperArmRightBindLocalRotation = _upperArmRight.localRotation;
            }
        }

        private void Start()
        {
            // 메인 카메라와 CameraRig는 씬 로드 이후에 확정되므로 Start 시점에 캐싱한다.
            UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
            if (mainCamera != null)
            {
                _cameraTransform = mainCamera.transform;

                if (_cameraRig == null)
                {
                    _cameraRig = mainCamera.GetComponent<Scripts.Camera.CameraRig>();
                }
            }
        }

        private void LateUpdate()
        {
            if (_cameraTransform == null || _cameraRig == null || _itemPickup == null
                || _upperArmRight == null || _handRight == null)
            {
                return;
            }

            // 1인칭 + 아이템 보유 상태가 아니면 개입하지 않는다.
            // (Player_Movement가 매 프레임 Update에서 팔 포즈를 다시 쓰므로 별도 복원이 필요 없다.)
            if (!_itemPickup.IsHoldingItem || !_cameraRig.IsFirstPersonActive)
            {
                return;
            }

            // 걷기 스윙 등으로 팔 롤(비틀림)이 프레임마다 달라지지 않도록,
            // 먼저 바인드 포즈 기준 중립 자세로 되돌린 뒤 목표 방향으로 정렬한다.
            _upperArmRight.rotation = _upperArmRight.parent.rotation * _upperArmRightBindLocalRotation;

            // 카메라 기준 화면 오른쪽 아래 지점을 손의 목표 위치로 삼는다. (카메라 피치를 그대로 따라간다)
            Vector3 handTargetPosition = _cameraTransform.position
                + _cameraTransform.forward * _forwardOffset
                + _cameraTransform.right * _rightOffset
                - _cameraTransform.up * _downOffset;

            Vector3 currentHandDirection = _handRight.position - _upperArmRight.position;
            Vector3 targetHandDirection = handTargetPosition - _upperArmRight.position;

            // 방향 벡터가 유효하지 않으면(길이 0에 가까움) 회전 계산이 불안정하므로 건너뛴다.
            if (currentHandDirection.sqrMagnitude < 0.0001f || targetHandDirection.sqrMagnitude < 0.0001f)
            {
                return;
            }

            // 어깨를 피벗으로 손이 목표 지점을 향하도록 팔 전체를 회전시킨다.
            _upperArmRight.rotation =
                Quaternion.FromToRotation(currentHandDirection, targetHandDirection) * _upperArmRight.rotation;
        }
    }
}
