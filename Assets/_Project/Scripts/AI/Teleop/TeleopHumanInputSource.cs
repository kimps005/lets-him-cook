using System;
using Scripts;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 한 제어 구간 동안 수집한 키보드·마우스 원시 입력 스냅샷.
    /// 이 DTO는 행동 정답과 분리된 디버깅 데이터이며 월드 상태를 포함하지 않는다.
    /// </summary>
    [Serializable]
    public struct TeleopRawInputSnapshot
    {
        public bool wHeld;
        public bool aHeld;
        public bool sHeld;
        public bool dHeld;
        public bool fPressed;
        public bool fHeld;
        public bool fReleased;
        public float mouseDeltaX;
        public float mouseDeltaY;
        public float mouseSensitivity;
        public bool invertY;
        public float yawDegreesBeforeClamp;
        public float pitchDegreesBeforeClamp;
        public float yawDegreesAfterClamp;
        public float pitchDegreesAfterClamp;
        public bool yawClamped;
        public bool pitchClamped;
        public double intervalStartedAt;
        public double intervalEndedAt;
        public double lastInputEventAt;
        public int renderSampleCount;
        public string inputDevice;
    }

    /// <summary>
    /// 렌더 프레임마다 사람의 원시 입력만 버퍼링한다.
    /// 이동·회전·상호작용은 실행하지 않으며 10Hz 소비자가 스냅샷을 가져갈 때만 버퍼를 비운다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopHumanInputSource : MonoBehaviour
    {
        private const string MOUSE_X_AXIS = "Mouse X";
        private const string MOUSE_Y_AXIS = "Mouse Y";
        private const string INPUT_DEVICE = "keyboard_mouse";

        [Header("키 바인딩")]
        [SerializeField] private KeyCode _forwardKey = KeyCode.W;
        [SerializeField] private KeyCode _backwardKey = KeyCode.S;
        [SerializeField] private KeyCode _leftKey = KeyCode.A;
        [SerializeField] private KeyCode _rightKey = KeyCode.D;
        [SerializeField] private KeyCode _interactKey = KeyCode.F;

        private bool _wHeld;
        private bool _aHeld;
        private bool _sHeld;
        private bool _dHeld;
        private bool _fHeld;
        private bool _fPressedLatched;
        private bool _fReleasedLatched;
        private float _mouseDeltaX;
        private float _mouseDeltaY;
        private double _intervalStartedAt;
        private double _lastInputEventAt;
        private int _renderSampleCount;
        private AI_Movement _realtimeMovement;
        private TeleopFirstPersonCameraRig _realtimeCameraRig;

        /// <summary>현재 원시 입력을 수집 중인지 여부.</summary>
        public bool IsSampling { get; private set; }

        /// <summary>
        /// 사람 시연 중 화면 조작만 렌더 프레임 주기로 반영할 작업자 리그를 연결한다.
        /// 데이터 레코드는 계속 10Hz 누적 스냅샷을 사용한다.
        /// </summary>
        public void InitializeRealtimeControl(
            AI_Movement movement,
            TeleopFirstPersonCameraRig cameraRig)
        {
            _realtimeMovement = movement;
            _realtimeCameraRig = cameraRig;
        }

        /// <summary>새 입력 구간을 시작하고 이전 구간의 래치와 마우스 누적값을 제거한다.</summary>
        public void BeginSampling()
        {
            ResetInterval(Time.realtimeSinceStartupAsDouble);
            SampleHeldKeys();
            ApplyRealtimeMovement();
            IsSampling = true;
        }

        /// <summary>입력 수집을 중단하고 남은 일회성 입력을 폐기한다.</summary>
        public void StopSampling()
        {
            IsSampling = false;
            _realtimeMovement?.SetMoveInput(Vector2.zero);
            ResetInterval(Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>
        /// 직전 소비 시점부터 누적된 원시 입력을 반환하고 다음 10Hz 구간을 연다.
        /// </summary>
        /// <param name="snapshot">수집된 원시 입력 구간.</param>
        /// <returns>수집 상태에서 정상적으로 스냅샷을 만든 경우 true.</returns>
        public bool TryConsumeSnapshot(out TeleopRawInputSnapshot snapshot)
        {
            if (!IsSampling)
            {
                snapshot = default;
                return false;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            snapshot = new TeleopRawInputSnapshot
            {
                wHeld = _wHeld,
                aHeld = _aHeld,
                sHeld = _sHeld,
                dHeld = _dHeld,
                fPressed = _fPressedLatched,
                fHeld = _fHeld,
                fReleased = _fReleasedLatched,
                mouseDeltaX = _mouseDeltaX,
                mouseDeltaY = _mouseDeltaY,
                mouseSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f),
                invertY = PlayerPrefs.GetInt("InvertY", 0) == 1,
                intervalStartedAt = _intervalStartedAt,
                intervalEndedAt = now,
                lastInputEventAt = _lastInputEventAt,
                renderSampleCount = _renderSampleCount,
                inputDevice = INPUT_DEVICE
            };

            ResetInterval(now);
            return true;
        }

        private void Update()
        {
            if (!IsSampling)
            {
                return;
            }

            SampleHeldKeys();

            float mouseX = Input.GetAxisRaw(MOUSE_X_AXIS);
            float mouseY = Input.GetAxisRaw(MOUSE_Y_AXIS);
            _mouseDeltaX += mouseX;
            _mouseDeltaY += mouseY;
            _renderSampleCount++;

            ApplyRealtimeMovement();
            ApplyRealtimeLook(mouseX, mouseY);

            bool fPressed = Input.GetKeyDown(_interactKey);
            bool fReleased = Input.GetKeyUp(_interactKey);
            _fPressedLatched |= fPressed;
            _fReleasedLatched |= fReleased;

            bool keyEdge =
                Input.GetKeyDown(_forwardKey) || Input.GetKeyUp(_forwardKey) ||
                Input.GetKeyDown(_backwardKey) || Input.GetKeyUp(_backwardKey) ||
                Input.GetKeyDown(_leftKey) || Input.GetKeyUp(_leftKey) ||
                Input.GetKeyDown(_rightKey) || Input.GetKeyUp(_rightKey) ||
                fPressed || fReleased;

            if (keyEdge || !Mathf.Approximately(mouseX, 0f) || !Mathf.Approximately(mouseY, 0f))
            {
                _lastInputEventAt = Time.realtimeSinceStartupAsDouble;
            }
        }

        private void OnDisable()
        {
            StopSampling();
        }

        private void SampleHeldKeys()
        {
            _wHeld = Input.GetKey(_forwardKey);
            _sHeld = Input.GetKey(_backwardKey);
            _aHeld = Input.GetKey(_leftKey);
            _dHeld = Input.GetKey(_rightKey);
            _fHeld = Input.GetKey(_interactKey);
        }

        private void ApplyRealtimeMovement()
        {
            if (_realtimeMovement == null)
            {
                return;
            }

            Vector2 movement = new Vector2(
                (_dHeld ? 1f : 0f) - (_aHeld ? 1f : 0f),
                (_wHeld ? 1f : 0f) - (_sHeld ? 1f : 0f));
            _realtimeMovement.SetMoveInput(Vector2.ClampMagnitude(movement, 1f));
        }

        private void ApplyRealtimeLook(float mouseX, float mouseY)
        {
            if (_realtimeMovement == null || _realtimeCameraRig == null)
            {
                return;
            }

            float sensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2f);
            if (float.IsNaN(sensitivity) || float.IsInfinity(sensitivity))
            {
                sensitivity = 2f;
            }
            sensitivity = Mathf.Max(0f, sensitivity);

            _realtimeMovement.RotateBy(mouseX * sensitivity);
            float pitchSign = PlayerPrefs.GetInt("InvertY", 0) == 1 ? -1f : 1f;
            _realtimeCameraRig.ApplyPitchDelta(mouseY * sensitivity * pitchSign);
        }

        private void ResetInterval(double startedAt)
        {
            _fPressedLatched = false;
            _fReleasedLatched = false;
            _mouseDeltaX = 0f;
            _mouseDeltaY = 0f;
            _renderSampleCount = 0;
            _intervalStartedAt = startedAt;
            _lastInputEventAt = 0d;
        }
    }
}
