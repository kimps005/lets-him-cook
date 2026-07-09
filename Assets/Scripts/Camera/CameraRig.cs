using Scripts;
using UnityEngine;

namespace Scripts.Camera
{
    /// <summary>
    /// 플레이어의 감정표현 상태 및 수동 토글 키에 따라 메인 카메라를 1인칭/3인칭 앵커 위치로 전환하는 스크립트.
    /// 평소에는 1인칭 앵커를, 토글 키로 3인칭을 켠 경우에는 후면 3인칭 앵커를 따라간다.
    /// 1인칭/수동 3인칭 상태에서는 마우스 상하 움직임으로 카메라 피치를 추가로 조절할 수 있다(좌우 회전은 Player_Movement가 담당).
    /// 감정표현(춤) 중에는 플레이어와의 거리(오프셋)만 유지하고 플레이어의 회전은 따라가지 않는 고정 관찰 시점을 사용한다.
    /// (전환은 컷으로 즉시 처리)
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private UnityEngine.Camera _camera;
        [SerializeField] private Player_Movement _playerMovement;

        [Header("시점 앵커")]
        [SerializeField] private Transform _firstPersonAnchor;
        [SerializeField] private Transform _manualThirdPersonAnchor;

        [Header("감정표현 관찰 시점 설정")]
        [SerializeField] private float _emotionFrontDistance = 4.6f;
        [SerializeField] private float _emotionCameraHeight = 1.9f;
        [SerializeField] private float _emotionLookHeight = 1f;

        [Header("수동 시점 전환")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.B;

        [Header("마우스 시점 회전 설정 (1인칭/수동 3인칭 전용)")]
        [SerializeField] private float _mousePitchSensitivity = 2f;
        [SerializeField] private float _minPitch = -60f;
        [SerializeField] private float _maxPitch = 80f;

        private bool _manualThirdPerson;
        private bool _wasPerformingEmotion;
        private Vector3 _emotionForwardCache;
        private float _pitch;

        /// <summary>
        /// 현재 1인칭 시점이 활성화된 상태인지 여부. (수동 3인칭도 아니고 감정표현 관찰 시점도 아닐 때)
        /// 1인칭 전용 연출(들고 있는 손 표시 등)을 하는 외부 시스템이 구독한다.
        /// </summary>
        public bool IsFirstPersonActive => !_manualThirdPerson && (_playerMovement == null || !_playerMovement.IsPerformingEmotion);

        private void Reset()
        {
            _camera = GetComponent<UnityEngine.Camera>();
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _mousePitchSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
        }

        private void Update()
        {
            if (Input.GetKeyDown(_toggleKey))
            {
                _manualThirdPerson = !_manualThirdPerson;
            }

            if (_playerMovement != null && !_playerMovement.IsPerformingEmotion)
            {
                HandleMousePitch();
            }
        }

        /// <summary>
        /// 마우스 상하 움직임으로 카메라 피치(pitch)를 조절한다. 플레이어 몸통 회전(yaw)과 별개로 카메라에만 적용된다.
        /// </summary>
        private void HandleMousePitch()
        {
            float mouseY = Input.GetAxis("Mouse Y") * _mousePitchSensitivity;
            _pitch = Mathf.Clamp(_pitch - mouseY, _minPitch, _maxPitch);
        }

        private void LateUpdate()
        {
            if (_camera == null || _firstPersonAnchor == null || _manualThirdPersonAnchor == null || _playerMovement == null)
            {
                return;
            }

            bool isPerformingEmotion = _playerMovement.IsPerformingEmotion;
            if (isPerformingEmotion && !_wasPerformingEmotion)
            {
                CacheEmotionCameraOffset();
            }

            _wasPerformingEmotion = isPerformingEmotion;

            if (isPerformingEmotion)
            {
                ApplyEmotionCameraPose();
                return;
            }

            Transform activeAnchor = _manualThirdPerson ? _manualThirdPersonAnchor : _firstPersonAnchor;
            Quaternion pitchedRotation = activeAnchor.rotation * Quaternion.AngleAxis(_pitch, Vector3.right);
            _camera.transform.SetPositionAndRotation(activeAnchor.position, pitchedRotation);
        }

        /// <summary>
        /// 감정표현이 시작되는 순간 플레이어가 바라보던 수평 방향만 캐싱한다.
        /// 이후 스핀 등으로 플레이어가 회전해도 이 방향은 갱신하지 않으므로 카메라가 회전을 따라가지 않는다.
        /// 거리/높이 값은 캐싱하지 않고 매 프레임 필드 값을 그대로 사용하므로, 춤추는 도중에도 인스펙터 조절이 바로 반영된다.
        /// </summary>
        private void CacheEmotionCameraOffset()
        {
            Vector3 forwardFlat = _playerMovement.transform.forward;
            forwardFlat.y = 0f;

            if (forwardFlat.sqrMagnitude < 0.0001f)
            {
                forwardFlat = Vector3.forward;
            }

            _emotionForwardCache = forwardFlat.normalized;
        }

        /// <summary>
        /// 캐싱된 정면 방향과 현재 거리/높이 값으로 카메라를 배치한다. 거리는 유지하되,
        /// 플레이어의 회전(스핀 등)은 그대로 무시하고 항상 플레이어 쪽을 바라보게 한다.
        /// </summary>
        private void ApplyEmotionCameraPose()
        {
            Vector3 playerPosition = _playerMovement.transform.position;
            Vector3 targetPosition = playerPosition + _emotionForwardCache * _emotionFrontDistance + Vector3.up * _emotionCameraHeight;
            Vector3 lookTarget = playerPosition + Vector3.up * _emotionLookHeight;
            Quaternion targetRotation = Quaternion.LookRotation((lookTarget - targetPosition).normalized, Vector3.up);

            _camera.transform.SetPositionAndRotation(targetPosition, targetRotation);
        }
    }
}
