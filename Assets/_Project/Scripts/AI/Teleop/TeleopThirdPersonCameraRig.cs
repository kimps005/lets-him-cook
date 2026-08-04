using UnityEngine;
using UnityEngine.Rendering;

namespace AI.Teleop
{
    /// <summary>
    /// TeleopWorkerRig에 고정된 3인칭 관측 카메라를 사람 시연 중에는 Player의 같은 상대 자세로
    /// 이동시킨다. 화면 표시용 1인칭 카메라와 모델 입력용 관측 카메라를 분리하기 위한 리그다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnityEngine.Camera))]
    public sealed class TeleopThirdPersonCameraRig : MonoBehaviour
    {
        [SerializeField] private Transform _workerAnchor;

        private UnityEngine.Camera _camera;
        private Transform _followTarget;
        private SkinnedMeshRenderer[] _followTargetRenderers;
        private ShadowCastingMode[] _restoreShadowModes;
        private bool _bodyVisibilityOverridden;

        /// <summary>배포 시 TeleopWorkerRig에 붙어 있는 3인칭 기준 앵커다.</summary>
        public Transform WorkerAnchor => _workerAnchor;

        /// <summary>사람 시연 중 같은 시점을 복제할 대상. 평상시에는 null이다.</summary>
        public Transform FollowTarget => _followTarget;

        private void Awake()
        {
            _camera = GetComponent<UnityEngine.Camera>();
        }

        /// <summary>씬에 직렬화한 Worker 앵커를 연결하고 카메라를 앵커 원점으로 맞춘다.</summary>
        public void Initialize(Transform workerAnchor)
        {
            _workerAnchor = workerAnchor;
            if (_followTarget == null)
            {
                SnapBackToWorkerAnchor();
            }
        }

        /// <summary>
        /// F4 사람 시연 동안 Player를 Worker 앵커와 동일한 로컬 오프셋으로 추적한다.
        /// 카메라 오브젝트의 씬 부모는 바꾸지 않아 역할 바인딩이 런타임에도 안정적으로 유지된다.
        /// </summary>
        public bool TryBeginFollowing(Transform target, out string error)
        {
            if (_workerAnchor == null)
            {
                error = "3인칭 관측 카메라의 Worker 앵커가 없습니다.";
                return false;
            }

            if (target == null)
            {
                error = "3인칭 관측 카메라가 따라갈 Player가 없습니다.";
                return false;
            }

            RestoreBodyVisibility();
            _followTarget = target;
            _followTargetRenderers =
                target.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            _restoreShadowModes = new ShadowCastingMode[_followTargetRenderers.Length];
            SnapToTarget();
            error = string.Empty;
            return true;
        }

        /// <summary>현재 Player 자세에 3인칭 기준 앵커의 상대 위치·회전을 적용한다.</summary>
        public void SnapToTarget()
        {
            if (_followTarget == null || _workerAnchor == null)
            {
                return;
            }

            transform.SetPositionAndRotation(
                _followTarget.TransformPoint(_workerAnchor.localPosition),
                _followTarget.rotation * _workerAnchor.localRotation);
        }

        /// <summary>사람 시연 추적을 끝내고 배포 시점인 TeleopWorkerRig 앵커로 복귀한다.</summary>
        public void EndFollowing()
        {
            RestoreBodyVisibility();
            _followTarget = null;
            _followTargetRenderers = null;
            _restoreShadowModes = null;
            SnapBackToWorkerAnchor();
        }

        private void LateUpdate()
        {
            SnapToTarget();
        }

        private void OnEnable()
        {
            UnityEngine.Camera.onPreCull += HandleCameraPreCull;
            UnityEngine.Camera.onPostRender += HandleCameraPostRender;
        }

        private void OnDisable()
        {
            UnityEngine.Camera.onPreCull -= HandleCameraPreCull;
            UnityEngine.Camera.onPostRender -= HandleCameraPostRender;
            EndFollowing();
        }

        private void HandleCameraPreCull(UnityEngine.Camera renderingCamera)
        {
            if (renderingCamera != _camera ||
                _followTargetRenderers == null ||
                _bodyVisibilityOverridden)
            {
                return;
            }

            _bodyVisibilityOverridden = true;
            for (int index = 0; index < _followTargetRenderers.Length; index++)
            {
                SkinnedMeshRenderer renderer = _followTargetRenderers[index];
                if (renderer == null)
                {
                    continue;
                }

                _restoreShadowModes[index] = renderer.shadowCastingMode;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        private void HandleCameraPostRender(UnityEngine.Camera renderingCamera)
        {
            if (renderingCamera == _camera)
            {
                RestoreBodyVisibility();
            }
        }

        private void RestoreBodyVisibility()
        {
            if (!_bodyVisibilityOverridden ||
                _followTargetRenderers == null ||
                _restoreShadowModes == null)
            {
                _bodyVisibilityOverridden = false;
                return;
            }

            _bodyVisibilityOverridden = false;
            for (int index = 0; index < _followTargetRenderers.Length; index++)
            {
                if (_followTargetRenderers[index] != null)
                {
                    _followTargetRenderers[index].shadowCastingMode =
                        _restoreShadowModes[index];
                }
            }
        }

        private void SnapBackToWorkerAnchor()
        {
            if (_workerAnchor == null)
            {
                return;
            }

            transform.SetParent(_workerAnchor, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
        }
    }
}
