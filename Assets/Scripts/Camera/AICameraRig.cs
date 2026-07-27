using UnityEngine;

namespace Scripts.Camera
{
    /// <summary>
    /// AI 직원 전용 1인칭 카메라 스크립트.
    /// AI의 1인칭 앵커(FirstPersonCameraAnchor)를 매 프레임 그대로 따라가는 단순 추적 카메라다.
    /// 마우스 상하(피치) 회전만 카메라가 직접 처리하고, 좌우(요) 회전은 AI 몸통 회전이 담당한다.
    /// 현재는 Player_Movement로 AI를 직접 조종하며 테스트하지만, 추후 음성 명령 기반 AI 이동 로직으로
    /// 교체되어도 앵커 Transform만 참조하므로 이 스크립트는 수정 없이 그대로 동작한다.
    /// </summary>
    public class AICameraRig : MonoBehaviour
    {
        [Header("시점 앵커")]
        [SerializeField] private Transform _firstPersonAnchor;

        [Header("마우스 시점 회전 설정")]
        [SerializeField] private float _mousePitchSensitivity = 2f;
        [SerializeField] private float _minPitch = -60f;
        [SerializeField] private float _maxPitch = 80f;

        private float _pitch;

        // 관측 카메라 등록은 AI.Teleop.ObservationCameraRegistry가 소유한다.
        // 이 리그가 정적 등록을 겸하던 구조는 녹화 카메라(ServeMode의 Main Camera)와 무관해
        // ServeMode에서 배지 확대가 미작동하는 원인이었다 (vla_spec §1.1.1).

        /// <summary>
        /// 외부 제어자(VLA 추론 클라이언트)가 pitch를 소유하는 동안 true.
        /// true인 동안 마우스 입력을 무시하므로 사람 입력과 모델 명령이 같은 틱에 충돌하지 않는다.
        /// 기본값 false — 사람이 조종하는 기존 경로의 동작은 그대로다.
        /// </summary>
        public bool ExternalPitchControl { get; set; }

        /// <summary>
        /// 현재 pitch(도). <b>양수는 위쪽</b>으로, 데이터셋 schema v3의 camera_pitch 채널 및
        /// TeleopFirstPersonCameraRig와 부호 규약이 같다.
        /// 내부 <c>_pitch</c>는 Quaternion.AngleAxis(+X) 기준이라 양수가 아래쪽이므로 부호를 뒤집어 노출한다.
        /// </summary>
        public float PitchDegrees => -_pitch;

        /// <summary>
        /// 한 제어 틱의 pitch 변화량을 적용한다. 양수는 위쪽이다.
        /// 한계는 학습 데이터와 동일하게 <b>의미론적 값(양수=위)</b> 기준으로 [_minPitch, _maxPitch]에 클램프한다
        /// — 마우스 경로의 클램프는 내부 부호 기준이라 위/아래 허용각이 서로 반대다(아래 주의 참조).
        /// </summary>
        /// <param name="lookUpDeltaDegrees">위쪽을 양수로 하는 틱당 각도 변화량.</param>
        public void ApplyPitchDelta(float lookUpDeltaDegrees)
        {
            // 방어: 모델이 NaN/Infinity를 뱉으면 카메라 회전이 영구 오염되므로 무시한다
            if (float.IsNaN(lookUpDeltaDegrees) || float.IsInfinity(lookUpDeltaDegrees))
            {
                return;
            }

            float clampedSemanticPitch = Mathf.Clamp(
                PitchDegrees + lookUpDeltaDegrees,
                _minPitch,
                _maxPitch);
            _pitch = -clampedSemanticPitch;
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _mousePitchSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
        }

        private void Update()
        {
            // 외부 제어(추론) 중에는 마우스를 읽지 않는다 — 모델 pitch 명령을 사람 입력이 덮어쓰지 않게 한다
            if (ExternalPitchControl)
            {
                return;
            }

            // 마우스 상하 움직임으로 카메라 피치(pitch)만 조절한다. (좌우 요 회전은 AI 몸통이 담당)
            float mouseY = Input.GetAxis("Mouse Y") * _mousePitchSensitivity;
            // 설정: 상하 반전 (1이면 반전)
            if (PlayerPrefs.GetInt("InvertY", 0) == 1)
            {
                mouseY = -mouseY;
            }
            _pitch = Mathf.Clamp(_pitch - mouseY, _minPitch, _maxPitch);
        }

        private void LateUpdate()
        {
            // 앵커가 아직 연결되지 않은 경우(프리팹 재구성 중 등)를 방어한다.
            if (_firstPersonAnchor == null)
            {
                return;
            }

            // 위치는 앵커를 그대로 쓰고, 회전은 앵커의 요(yaw) 위에 카메라 피치를 얹는다.
            Quaternion pitchedRotation = _firstPersonAnchor.rotation * Quaternion.AngleAxis(_pitch, Vector3.right);
            transform.SetPositionAndRotation(_firstPersonAnchor.position, pitchedRotation);
        }
    }
}
