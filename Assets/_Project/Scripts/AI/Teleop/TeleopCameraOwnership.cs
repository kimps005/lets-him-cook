using System;
using System.Collections.Generic;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 에피소드 동안 Main Camera 소유권을 TeleopWorkerRig 카메라로 전환한다.
    /// Camera, 태그, AudioListener, targetTexture, 전용/레거시 rig, 커서를 모두 스냅샷해 복원한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopCameraOwnership : MonoBehaviour
    {
        [Header("명시적 카메라 바인딩")]
        [SerializeField] private UnityEngine.Camera _mainCamera;
        [SerializeField] private UnityEngine.Camera _teleopCamera;
        [SerializeField] private TeleopFirstPersonCameraRig _teleopCameraRig;
        [SerializeField] private Behaviour _legacyAiCameraRig;

        private readonly List<AudioListenerState> _listenerStates = new List<AudioListenerState>();
        private CameraState _mainCameraState;
        private CameraState _teleopCameraState;
        private BehaviourState _teleopRigState;
        private BehaviourState _legacyRigState;
        private AudioListener _createdTeleopListener;
        private CursorLockMode _cursorLockState;
        private bool _cursorVisible;

        /// <summary>현재 텔레옵 카메라가 화면·오디오 소유권을 보유하는지 여부.</summary>
        public bool IsOwned { get; private set; }

        /// <summary>런타임에 Main/Teleop 카메라와 상호 배타적인 rig를 연결한다.</summary>
        public void Initialize(
            UnityEngine.Camera mainCamera,
            UnityEngine.Camera teleopCamera,
            TeleopFirstPersonCameraRig teleopCameraRig,
            Behaviour legacyAiCameraRig = null)
        {
            _mainCamera = mainCamera;
            _teleopCamera = teleopCamera;
            _teleopCameraRig = teleopCameraRig;
            _legacyAiCameraRig = legacyAiCameraRig;
        }

        /// <summary>
        /// MainCamera 태그와 유일한 AudioListener를 Teleop 카메라로 옮긴다.
        /// 이미 소유 중이면 상태를 중복 저장하지 않는다.
        /// </summary>
        public bool TryAcquire(out string error)
        {
            if (IsOwned)
            {
                error = null;
                return true;
            }

            if (_mainCamera == null || _teleopCamera == null || _teleopCameraRig == null)
            {
                error = "Main/Teleop Camera 또는 TeleopFirstPersonCameraRig 참조가 없습니다.";
                return false;
            }

            if (_mainCamera == _teleopCamera)
            {
                error = "Main Camera와 Teleop Camera가 같은 컴포넌트입니다.";
                return false;
            }

            Snapshot();
            IsOwned = true;

            try
            {
                _teleopCamera.gameObject.SetActive(true);
                _mainCamera.enabled = false;
                _teleopCamera.enabled = true;
                _mainCamera.targetTexture = null;
                _teleopCamera.targetTexture = null;

                _mainCamera.gameObject.tag = "Untagged";
                _teleopCamera.gameObject.tag = "MainCamera";

                if (_legacyAiCameraRig != null)
                {
                    _legacyAiCameraRig.enabled = false;
                }
                _teleopCameraRig.enabled = true;
                _teleopCameraRig.SnapToAnchor();

                AudioListener teleopListener =
                    _teleopCamera.GetComponentInChildren<AudioListener>(true);
                if (teleopListener == null)
                {
                    _createdTeleopListener = _teleopCamera.gameObject.AddComponent<AudioListener>();
                    teleopListener = _createdTeleopListener;
                }

                for (int index = 0; index < _listenerStates.Count; index++)
                {
                    if (_listenerStates[index].listener != null)
                    {
                        _listenerStates[index].listener.enabled = false;
                    }
                }
                teleopListener.enabled = true;

                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;

                if (CountActiveListeners() != 1)
                {
                    throw new InvalidOperationException("활성 AudioListener가 정확히 하나가 아닙니다.");
                }

                error = null;
                return true;
            }
            catch (Exception exception)
            {
                Restore();
                error = "카메라 소유권 전환 실패: " + exception.Message;
                return false;
            }
        }

        /// <summary>스냅샷한 카메라·태그·리스너·렌더 타깃·커서 상태를 멱등 복원한다.</summary>
        public void Restore()
        {
            if (!IsOwned)
            {
                return;
            }

            // GameObject 활성 상태 복원이 OnDisable을 재호출해도 Restore가 중첩되지 않게 먼저 해제한다.
            IsOwned = false;

            if (_createdTeleopListener != null)
            {
                _createdTeleopListener.enabled = false;
            }

            RestoreCamera(_mainCameraState);
            RestoreCamera(_teleopCameraState);
            RestoreBehaviour(_teleopRigState);
            RestoreBehaviour(_legacyRigState);

            for (int index = 0; index < _listenerStates.Count; index++)
            {
                AudioListenerState state = _listenerStates[index];
                if (state.listener != null)
                {
                    state.listener.enabled = state.enabled;
                }
            }

            if (_createdTeleopListener != null)
            {
                Destroy(_createdTeleopListener);
                _createdTeleopListener = null;
            }

            Cursor.lockState = _cursorLockState;
            Cursor.visible = _cursorVisible;

            _listenerStates.Clear();
        }

        private void OnDisable()
        {
            Restore();
        }

        private void OnDestroy()
        {
            Restore();
        }

        private void Snapshot()
        {
            _mainCameraState = CaptureCamera(_mainCamera);
            _teleopCameraState = CaptureCamera(_teleopCamera);
            _teleopRigState = CaptureBehaviour(_teleopCameraRig);
            _legacyRigState = CaptureBehaviour(_legacyAiCameraRig);
            _cursorLockState = Cursor.lockState;
            _cursorVisible = Cursor.visible;

            _listenerStates.Clear();
            AudioListener[] listeners = FindObjectsByType<AudioListener>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < listeners.Length; index++)
            {
                _listenerStates.Add(new AudioListenerState
                {
                    listener = listeners[index],
                    enabled = listeners[index].enabled
                });
            }
        }

        private static CameraState CaptureCamera(UnityEngine.Camera camera)
        {
            return new CameraState
            {
                camera = camera,
                gameObjectActive = camera.gameObject.activeSelf,
                enabled = camera.enabled,
                tag = camera.gameObject.tag,
                targetTexture = camera.targetTexture
            };
        }

        private static void RestoreCamera(CameraState state)
        {
            if (state.camera == null)
            {
                return;
            }

            state.camera.targetTexture = state.targetTexture;
            state.camera.enabled = state.enabled;
            state.camera.gameObject.tag = state.tag;
            state.camera.gameObject.SetActive(state.gameObjectActive);
        }

        private static BehaviourState CaptureBehaviour(Behaviour behaviour)
        {
            return new BehaviourState
            {
                behaviour = behaviour,
                enabled = behaviour != null && behaviour.enabled
            };
        }

        private static void RestoreBehaviour(BehaviourState state)
        {
            if (state.behaviour != null)
            {
                state.behaviour.enabled = state.enabled;
            }
        }

        private static int CountActiveListeners()
        {
            AudioListener[] listeners = FindObjectsByType<AudioListener>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            int count = 0;
            for (int index = 0; index < listeners.Length; index++)
            {
                if (listeners[index].enabled && listeners[index].gameObject.activeInHierarchy)
                {
                    count++;
                }
            }
            return count;
        }

        private struct CameraState
        {
            public UnityEngine.Camera camera;
            public bool gameObjectActive;
            public bool enabled;
            public string tag;
            public RenderTexture targetTexture;
        }

        private struct BehaviourState
        {
            public Behaviour behaviour;
            public bool enabled;
        }

        private struct AudioListenerState
        {
            public AudioListener listener;
            public bool enabled;
        }
    }
}
