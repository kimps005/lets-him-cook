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

        [Header("부감 시점 (침대 눕기 전용)")]
        [Tooltip("누운 몸 위 몇 m에서 내려다볼지")]
        [SerializeField] private float _overheadHeight = 5f;

        [Header("3인칭 오비탈 피치 설정")]
        [Tooltip("3인칭에서 상하 시점 회전의 중심이 되는 피벗 높이(플레이어 기준). 대략 어깨~머리 높이.")]
        [SerializeField] private float _thirdPersonPivotHeight = 1.6f;

        [Tooltip("카메라 벽 충돌 판정용 구체 반지름. 벽에 파묻히지 않게 near plane보다 넉넉하게 잡는다.")]
        [SerializeField] private float _cameraCollisionRadius = 0.25f;

        [Header("마우스 시점 회전 설정 (1인칭/수동 3인칭 전용)")]
        [SerializeField] private float _mousePitchSensitivity = 2f;
        [SerializeField] private float _minPitch = -60f;
        [SerializeField] private float _maxPitch = 80f;

        private bool _manualThirdPerson;
        private bool _wasPerformingEmotion;
        private Vector3 _emotionForwardCache;
        private float _pitch;

        private bool _overheadView;          // 침대에 누운 동안의 부감 시점
        private Vector3 _overheadFocus;      // 내려다볼 지점 (누운 몸 중심)
        private Vector3 _overheadHeadDirection; // 머리가 향한 수평 방향 — 화면에서 몸이 세로로 서 보이게 하는 기준

        /// <summary>
        /// 현재 1인칭 시점이 활성화된 상태인지 여부. (수동 3인칭도, 부감 시점도, 감정표현 관찰 시점도 아닐 때)
        /// 1인칭 전용 연출(들고 있는 손 표시 등)을 하는 외부 시스템이 구독한다.
        /// </summary>
        public bool IsFirstPersonActive => !_manualThirdPerson && !_overheadView
            && (_playerMovement == null || !_playerMovement.IsPerformingEmotion);

        /// <summary>
        /// 침대에 누운 동안 쓰는 부감(위에서 내려다보기) 시점을 켜고 끈다.
        /// 누우면 플레이어의 정면이 천장을 향하므로, 등 뒤를 따라가는 3인칭 앵커로는
        /// 시점이 뒤집힌 것처럼 보인다 — 몸 위에서 수직으로 내려다보는 전용 포즈를 쓴다.
        /// </summary>
        /// <param name="enabled">켜기/끄기</param>
        /// <param name="focusPoint">내려다볼 중심 지점 (보통 침대 위 몸 중심)</param>
        /// <param name="headDirection">머리가 향한 수평 방향 — 화면 위쪽이 이 방향이 된다</param>
        public void SetOverheadView(bool enabled, Vector3 focusPoint = default, Vector3 headDirection = default)
        {
            _overheadView = enabled;
            if (!enabled)
            {
                return;
            }

            _overheadFocus = focusPoint;
            Vector3 flat = headDirection;
            flat.y = 0f;
            // 머리 방향이 수직에 가까우면(정보 없음) 화면 기준 기본 축으로 대체한다
            _overheadHeadDirection = flat.sqrMagnitude < 0.0001f ? Vector3.forward : flat.normalized;
        }

        /// <summary>현재 플레이 카메라에 적용된 상하 회전각이다.</summary>
        public float PitchDegrees => _pitch;

        /// <summary>
        /// 외부 연출(침대 눕기 등)이 수동 3인칭 시점을 켜고 끈다 — B 토글과 같은 상태를 공유하므로
        /// 몸 표시(Player_BodyVisibility)도 함께 전환된다.
        /// </summary>
        public void SetManualThirdPerson(bool enabled)
        {
            _manualThirdPerson = enabled;
        }

        /// <summary>플레이 카메라가 허용하는 최소 상하 회전각이다.</summary>
        public float MinPitchDegrees => _minPitch;

        /// <summary>플레이 카메라가 허용하는 최대 상하 회전각이다.</summary>
        public float MaxPitchDegrees => _maxPitch;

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
            // 레시피 북이 펼쳐진 동안에는 마우스가 커서 몫이다 (Player_Movement의 yaw 차단과 동일 규약)
            if (Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            _mousePitchSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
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
            if (_camera == null || _firstPersonAnchor == null || _manualThirdPersonAnchor == null || _playerMovement == null)
            {
                return;
            }

            // 부감 시점(침대)은 마우스 피치·앵커와 무관하게 몸 바로 위에서 수직으로 내려다본다
            if (_overheadView)
            {
                Vector3 overheadPosition = _overheadFocus + Vector3.up * _overheadHeight;
                _camera.transform.SetPositionAndRotation(
                    overheadPosition, Quaternion.LookRotation(Vector3.down, _overheadHeadDirection));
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
            Vector3 cameraPosition = activeAnchor.position;

            if (_manualThirdPerson)
            {
                // 오비탈 피치: 카메라가 제자리에서 고개만 드는 대신, 어깨 높이 피벗을 중심으로 공전한다.
                // 위를 보면 카메라가 내려가고 아래를 보면 올라가서, 캐릭터가 항상 화면 부근에 유지된다(배그식 3인칭).
                Vector3 pivot = _playerMovement.transform.TransformPoint(new Vector3(0f, _thirdPersonPivotHeight, 0f));
                cameraPosition = pivot + Quaternion.AngleAxis(_pitch, activeAnchor.right) * (activeAnchor.position - pivot);

                // 위를 크게 올려다볼 때 공전 궤도가 지면 아래로 내려가 맵 밑이 보이는 것을 방지한다.
                float minCameraHeight = _playerMovement.transform.position.y + 0.2f;
                cameraPosition.y = Mathf.Max(cameraPosition.y, minCameraHeight);

                // 벽 충돌 처리: 피벗→카메라 경로에 장애물이 있으면 그 앞까지 카메라를 당긴다(배그식).
                // 스피어캐스트는 시작 시 이미 겹쳐 있는 콜라이더(플레이어 자신)를 무시하며, 트리거(차량 등)도 제외한다.
                Vector3 pivotToCamera = cameraPosition - pivot;
                float desiredDistance = pivotToCamera.magnitude;

                if (desiredDistance > 0.001f)
                {
                    RaycastHit hit;
                    if (Physics.SphereCast(pivot, _cameraCollisionRadius, pivotToCamera / desiredDistance,
                            out hit, desiredDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        cameraPosition = pivot + pivotToCamera / desiredDistance * Mathf.Max(hit.distance, 0.1f);
                    }
                }
            }

            _camera.transform.SetPositionAndRotation(cameraPosition, pitchedRotation);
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
