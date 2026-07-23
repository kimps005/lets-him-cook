using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// TeleopWorkerRig의 1인칭 앵커를 추적하는 ServeMode 전용 카메라 리그.
    /// 공용 AICameraRig와 달리 Update에서 마우스를 읽지 않고 10Hz pitch 명령만 수신한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopFirstPersonCameraRig : MonoBehaviour
    {
        [Header("명시적 앵커")]
        [SerializeField] private Transform _firstPersonAnchor;

        [Header("Pitch 제한")]
        [SerializeField] private float _minPitch = -60f;
        [SerializeField] private float _maxPitch = 80f;
        [SerializeField] private float _pitchDegrees;

        /// <summary>현재 명시적으로 연결된 TeleopWorkerRig의 1인칭 앵커.</summary>
        public Transform FirstPersonAnchor => _firstPersonAnchor;

        /// <summary>현재 의미론적 pitch. 양수는 위쪽, 음수는 아래쪽을 바라본다.</summary>
        public float PitchDegrees => _pitchDegrees;

        /// <summary>허용되는 최소 pitch.</summary>
        public float MinPitch => _minPitch;

        /// <summary>허용되는 최대 pitch.</summary>
        public float MaxPitch => _maxPitch;

        /// <summary>카메라가 추적할 TeleopWorkerRig의 1인칭 앵커를 명시적으로 연결한다.</summary>
        public void Initialize(Transform firstPersonAnchor, float initialPitchDegrees = 0f)
        {
            _firstPersonAnchor = firstPersonAnchor;
            SetPitchDegrees(initialPitchDegrees);
            SnapToAnchor();
        }

        /// <summary>현재 pitch를 절대각으로 설정한다. 리플레이 시작 상태 복원에 사용한다.</summary>
        public void SetPitchDegrees(float pitchDegrees)
        {
            if (float.IsNaN(pitchDegrees) || float.IsInfinity(pitchDegrees))
            {
                pitchDegrees = 0f;
            }

            _pitchDegrees = Mathf.Clamp(pitchDegrees, _minPitch, _maxPitch);
        }

        /// <summary>
        /// 틱당 pitch 변화량을 적용한다. 데이터셋·manifest와 동일하게 양수는 위쪽이다.
        /// </summary>
        public void ApplyPitchDelta(float lookUpDeltaDegrees)
        {
            if (float.IsNaN(lookUpDeltaDegrees) || float.IsInfinity(lookUpDeltaDegrees))
            {
                return;
            }

            _pitchDegrees = Mathf.Clamp(
                _pitchDegrees + lookUpDeltaDegrees,
                _minPitch,
                _maxPitch);
        }

        /// <summary>현재 앵커 위치·yaw와 저장된 pitch를 즉시 카메라에 반영한다.</summary>
        public void SnapToAnchor()
        {
            if (_firstPersonAnchor == null)
            {
                return;
            }

            transform.SetPositionAndRotation(
                _firstPersonAnchor.position,
                _firstPersonAnchor.rotation * Quaternion.Euler(-_pitchDegrees, 0f, 0f));
        }

        private void LateUpdate()
        {
            SnapToAnchor();
        }

        private void OnValidate()
        {
            if (_minPitch > _maxPitch)
            {
                float previousMin = _minPitch;
                _minPitch = _maxPitch;
                _maxPitch = previousMin;
            }

            _pitchDegrees = Mathf.Clamp(_pitchDegrees, _minPitch, _maxPitch);
        }
    }
}
