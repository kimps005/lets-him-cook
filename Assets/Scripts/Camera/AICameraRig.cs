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

        /// <summary>
        /// AI 관측 카메라 (씬당 1대 전제). CustomerStatusUI가 관측 전용 배지 배율(vla_spec.md §1.1 B안)
        /// 판별에 사용한다 — 매 렌더 콜백에서 GetComponent 탐색을 피하기 위한 정적 등록.
        /// </summary>
        public static UnityEngine.Camera ObservationCamera { get; private set; }

        private void Awake()
        {
            ObservationCamera = GetComponent<UnityEngine.Camera>();
        }

        private void OnDestroy()
        {
            // 다른 씬의 새 리그가 이미 등록을 갱신했을 수 있으므로 내 카메라일 때만 해제한다
            if (ObservationCamera != null && ObservationCamera.gameObject == gameObject)
            {
                ObservationCamera = null;
            }
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _mousePitchSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
        }

        private void Update()
        {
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
