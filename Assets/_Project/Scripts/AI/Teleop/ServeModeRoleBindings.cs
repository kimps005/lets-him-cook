using Scripts;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// ServeMode의 CookRig와 TeleopWorkerRig를 씬 계층 순서나 이름 없이 명시적으로 연결한다.
    /// 기존 단일 AI 씬에서는 게임 연출을 보존하는 제한적 폴백을 제공하지만,
    /// 녹화 검증은 동일 rig 공유를 허용하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ServeModeRoleBindings : MonoBehaviour
    {
        public const string BINDING_VERSION = "serve_mode_explicit_v1";

        [Header("AI 역할")]
        [SerializeField] private AI_Movement _cookRig;
        [SerializeField] private AI_Movement _teleopWorkerRig;
        [SerializeField] private AIActor _teleopWorkerActor;

        [Header("Teleop 조작 카메라")]
        [SerializeField] private UnityEngine.Camera _teleopCamera;
        [SerializeField] private Transform _teleopFirstPersonAnchor;

        [Header("Teleop 단일 모델 관측 카메라")]
        [SerializeField] private UnityEngine.Camera _teleopThirdPersonCamera;
        [SerializeField] private Transform _teleopThirdPersonAnchor;

        [Header("ServeMode 소비자")]
        [SerializeField] private ServeModeCookNpc _cookNpc;
        [SerializeField] private ServeModeCharacterSwap _characterSwap;

        private bool _usesLegacySingleRigFallback;

        /// <summary>요리사 NPC만 제어할 AI 이동 컴포넌트다.</summary>
        public AI_Movement CookRig => _cookRig;

        /// <summary>사람 시연·추론·리플레이만 제어할 AI 이동 컴포넌트다.</summary>
        public AI_Movement TeleopWorkerRig => _teleopWorkerRig;

        /// <summary>TeleopWorkerRig의 상호작용 Actor 어댑터다.</summary>
        public AIActor TeleopWorkerActor => _teleopWorkerActor;

        /// <summary>사람 화면과 pitch·상호작용 조준이 사용하는 1인칭 Teleop 카메라다.</summary>
        public UnityEngine.Camera TeleopCamera => _teleopCamera;

        /// <summary>Teleop 카메라가 따라갈 Worker rig의 1인칭 앵커다.</summary>
        public Transform TeleopFirstPersonAnchor => _teleopFirstPersonAnchor;

        /// <summary>학습과 추론의 단일 RGB 입력으로 사용하는 3인칭 카메라다.</summary>
        public UnityEngine.Camera TeleopThirdPersonCamera => _teleopThirdPersonCamera;

        /// <summary>TeleopWorkerRig 기준 3인칭 상대 자세를 보관하는 앵커다.</summary>
        public Transform TeleopThirdPersonAnchor => _teleopThirdPersonAnchor;

        /// <summary>현재 구성이 기존 단일 AI 폴백인지 나타낸다. 폴백은 녹화 검증을 통과하지 못한다.</summary>
        public bool UsesLegacySingleRigFallback => _usesLegacySingleRigFallback;

        private void Awake()
        {
            // 씬에 직렬화한 명시 참조를 실행 순서와 무관하게 소비자와 카메라에 먼저 전파한다.
            ApplyRuntimeReferences();
        }

        /// <summary>
        /// 역할과 카메라 참조를 명시적으로 구성하고, Teleop 전용 카메라 rig를 현재 Worker 앵커에
        /// 연결한다. 공용 AICameraRig는 건드리지 않는다.
        /// </summary>
        public void Configure(
            AI_Movement cookRig,
            AI_Movement teleopWorkerRig,
            AIActor teleopWorkerActor,
            UnityEngine.Camera teleopCamera,
            Transform teleopFirstPersonAnchor)
        {
            Configure(
                cookRig,
                teleopWorkerRig,
                teleopWorkerActor,
                teleopCamera,
                teleopFirstPersonAnchor,
                _teleopThirdPersonCamera,
                _teleopThirdPersonAnchor);
        }

        /// <summary>1인칭 조작과 3인칭 모델 관측 역할을 분리해 명시적으로 구성한다.</summary>
        public void Configure(
            AI_Movement cookRig,
            AI_Movement teleopWorkerRig,
            AIActor teleopWorkerActor,
            UnityEngine.Camera teleopCamera,
            Transform teleopFirstPersonAnchor,
            UnityEngine.Camera teleopThirdPersonCamera,
            Transform teleopThirdPersonAnchor)
        {
            _cookRig = cookRig;
            _teleopWorkerRig = teleopWorkerRig;
            _teleopWorkerActor = teleopWorkerActor;
            _teleopCamera = teleopCamera;
            _teleopFirstPersonAnchor = teleopFirstPersonAnchor;
            _teleopThirdPersonCamera = teleopThirdPersonCamera;
            _teleopThirdPersonAnchor = teleopThirdPersonAnchor;
            _usesLegacySingleRigFallback = false;

            ApplyRuntimeReferences();
        }

        /// <summary>역할을 소비하는 ServeMode 전용 컴포넌트를 명시적으로 연결한다.</summary>
        public void ConfigureConsumers(
            ServeModeCookNpc cookNpc,
            ServeModeCharacterSwap characterSwap)
        {
            _cookNpc = cookNpc;
            _characterSwap = characterSwap;
            ApplyConsumerReferences();
        }

        /// <summary>
        /// AI_Movement가 정확히 한 개인 기존 ServeMode에서만 같은 rig를 두 역할의 폴백으로 연결한다.
        /// AI가 둘 이상이면 임의로 첫 객체를 고르지 않고 실패하여 역할 뒤바뀜을 방지한다.
        /// </summary>
        public bool TryResolveLegacySingleRigFallback()
        {
            AI_Movement[] rigs = Object.FindObjectsByType<AI_Movement>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            if (rigs.Length != 1)
            {
                return false;
            }

            AI_Movement singleRig = rigs[0];
            if ((_cookRig != null && _cookRig != singleRig) ||
                (_teleopWorkerRig != null && _teleopWorkerRig != singleRig))
            {
                return false;
            }

            _cookRig = singleRig;
            _teleopWorkerRig = singleRig;
            _teleopWorkerActor = _teleopWorkerActor != null
                ? _teleopWorkerActor
                : singleRig.GetComponent<AIActor>();

            if (_teleopCamera == null)
            {
                try
                {
                    _teleopCamera = ServeModeReflection.GetField<UnityEngine.Camera>(singleRig, "_aiCamera");
                }
                catch (System.Exception)
                {
                    // 기존 씬 연출 폴백에서는 카메라 누락을 허용하되 Validate가 녹화를 거부한다.
                }
            }

            _usesLegacySingleRigFallback = true;
            ApplyRuntimeReferences();
            Debug.LogWarning(
                "[ServeModeRoleBindings] 단일 AI legacy 폴백을 사용합니다. 게임 연출은 유지되지만 녹화는 역할 분리 검증에서 거부됩니다.",
                this);
            return true;
        }

        /// <summary>명시 역할을 기존 CookNpc와 CharacterSwap 구성 API로 전달한다.</summary>
        public void ApplyConsumerReferences()
        {
            if (_cookNpc != null && _cookRig != null)
            {
                _cookNpc.ConfigureCookRig(_cookRig);
            }

            if (_characterSwap != null && _cookRig != null && _teleopWorkerRig != null)
            {
                _characterSwap.ConfigureRoles(_cookRig, _teleopWorkerRig);
            }
        }

        /// <summary>
        /// 녹화 P0 불변조건을 검사한다. 역할 수·동일 movement·AIActor·카메라·앵커와
        /// CookNpc/CharacterSwap의 실제 참조가 모두 일치해야 true다.
        /// </summary>
        public bool Validate(out string error)
        {
            ServeModeRoleBindings[] bindingComponents =
                Object.FindObjectsByType<ServeModeRoleBindings>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);
            if (bindingComponents.Length != 1 || bindingComponents[0] != this)
            {
                error = $"ServeModeRoleBindings는 정확히 1개여야 합니다. 현재 {bindingComponents.Length}개입니다.";
                return false;
            }

            AI_Movement[] allRigs = Object.FindObjectsByType<AI_Movement>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (allRigs.Length != 2)
            {
                error = $"CookRig와 TeleopWorkerRig를 위해 AI_Movement가 정확히 2개여야 합니다. 현재 {allRigs.Length}개입니다.";
                return false;
            }

            if (_cookRig == null || _teleopWorkerRig == null)
            {
                error = "CookRig 또는 TeleopWorkerRig 참조가 누락되었습니다.";
                return false;
            }

            if (_cookRig == _teleopWorkerRig)
            {
                error = "CookRig와 TeleopWorkerRig가 같은 AI_Movement를 참조합니다.";
                return false;
            }

            int cookMatches = 0;
            int teleopMatches = 0;
            for (int index = 0; index < allRigs.Length; index++)
            {
                cookMatches += allRigs[index] == _cookRig ? 1 : 0;
                teleopMatches += allRigs[index] == _teleopWorkerRig ? 1 : 0;
            }
            if (cookMatches != 1 || teleopMatches != 1)
            {
                error = "CookRig 또는 TeleopWorkerRig가 현재 로드된 ServeMode의 고유 AI가 아닙니다.";
                return false;
            }

            if (_teleopWorkerActor == null ||
                _teleopWorkerActor.GetComponent<AI_Movement>() != _teleopWorkerRig ||
                _teleopWorkerRig.GetComponents<AIActor>().Length != 1)
            {
                error = "TeleopWorkerRig에는 정확히 하나의 연결된 AIActor가 필요합니다.";
                return false;
            }

            if (_teleopCamera == null || _teleopFirstPersonAnchor == null ||
                _teleopThirdPersonCamera == null || _teleopThirdPersonAnchor == null)
            {
                error = "Teleop 1인칭 조작 또는 3인칭 관측 카메라 역할 참조가 누락되었습니다.";
                return false;
            }

            if (_teleopCamera == _teleopThirdPersonCamera)
            {
                error = "1인칭 조작 카메라와 3인칭 관측 카메라는 서로 달라야 합니다.";
                return false;
            }

            if (_teleopFirstPersonAnchor != _teleopWorkerRig.transform &&
                !_teleopFirstPersonAnchor.IsChildOf(_teleopWorkerRig.transform))
            {
                error = "Teleop 1인칭 앵커가 TeleopWorkerRig 계층에 속하지 않습니다.";
                return false;
            }

            if (_teleopThirdPersonAnchor != _teleopWorkerRig.transform &&
                !_teleopThirdPersonAnchor.IsChildOf(_teleopWorkerRig.transform))
            {
                error = "Teleop 3인칭 앵커가 TeleopWorkerRig 계층에 속하지 않습니다.";
                return false;
            }

            try
            {
                UnityEngine.Camera movementCamera =
                    ServeModeReflection.GetField<UnityEngine.Camera>(_teleopWorkerRig, "_aiCamera");
                if (movementCamera != _teleopCamera)
                {
                    error = "TeleopWorkerRig의 AI_Movement 카메라 참조가 Teleop 카메라와 다릅니다.";
                    return false;
                }

                TeleopFirstPersonCameraRig cameraRig =
                    _teleopCamera.GetComponent<TeleopFirstPersonCameraRig>();
                if (cameraRig == null)
                {
                    error = "Teleop 카메라에 ServeMode 전용 TeleopFirstPersonCameraRig가 없습니다.";
                    return false;
                }

                if (cameraRig.FirstPersonAnchor != _teleopFirstPersonAnchor)
                {
                    error = "TeleopFirstPersonCameraRig의 앵커가 TeleopWorkerRig 앵커와 다릅니다.";
                    return false;
                }

                TeleopThirdPersonCameraRig thirdPersonRig =
                    _teleopThirdPersonCamera.GetComponent<TeleopThirdPersonCameraRig>();
                if (thirdPersonRig == null ||
                    thirdPersonRig.WorkerAnchor != _teleopThirdPersonAnchor)
                {
                    error = "3인칭 관측 카메라 리그와 Worker 앵커 참조가 일치하지 않습니다.";
                    return false;
                }

                if (_teleopThirdPersonCamera.transform != _teleopThirdPersonAnchor &&
                    !_teleopThirdPersonCamera.transform.IsChildOf(_teleopThirdPersonAnchor))
                {
                    error = "3인칭 관측 카메라가 3인칭 Worker 앵커 아래에 있지 않습니다.";
                    return false;
                }
            }
            catch (System.Exception exception)
            {
                error = $"카메라 직렬화 참조를 검증하지 못했습니다: {exception.Message}";
                return false;
            }

            if (_cookNpc == null || _cookNpc.ConfiguredCookRig != _cookRig ||
                _cookNpc.ConfiguredCookRig == _teleopWorkerRig)
            {
                error = "ServeModeCookNpc가 CookRig만 참조하도록 구성되지 않았습니다.";
                return false;
            }

            if (_cookRig.GetComponent<AIWorkerBoundary>() != null ||
                _teleopWorkerRig.GetComponent<AIWorkerBoundary>() == null)
            {
                error = "홀 경계는 TeleopWorkerRig에만 있어야 하며 CookRig에는 없어야 합니다.";
                return false;
            }

            if (_characterSwap == null ||
                _characterSwap.ConfiguredCookRig != _cookRig ||
                _characterSwap.ConfiguredTeleopWorkerRig != _teleopWorkerRig)
            {
                error = "ServeModeCharacterSwap의 Cook/Teleop 역할 참조가 일치하지 않습니다.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        private void ApplyRuntimeReferences()
        {
            // 홀 출입 경계는 역할이 명확히 분리된 Teleop 직원에게만 적용한다.
            // 모든 AI_Movement에 붙이면 CookRig도 주방 경계 밖(홀)으로 밀려난다.
            if (_teleopWorkerRig != null &&
                _cookRig != null &&
                _teleopWorkerRig != _cookRig)
            {
                AIWorkerBoundary.EnsureFor(_teleopWorkerRig);
            }

            if (_teleopWorkerRig != null && _teleopCamera != null)
            {
                ServeModeReflection.SetField(_teleopWorkerRig, "_aiCamera", _teleopCamera);
            }

            if (_teleopCamera != null && _teleopFirstPersonAnchor != null)
            {
                TeleopFirstPersonCameraRig cameraRig =
                    _teleopCamera.GetComponent<TeleopFirstPersonCameraRig>();
                if (cameraRig != null)
                {
                    cameraRig.Initialize(_teleopFirstPersonAnchor, cameraRig.PitchDegrees);
                }
            }

            if (_teleopThirdPersonCamera != null && _teleopThirdPersonAnchor != null)
            {
                TeleopThirdPersonCameraRig thirdPersonRig =
                    _teleopThirdPersonCamera.GetComponent<TeleopThirdPersonCameraRig>();
                if (thirdPersonRig != null)
                {
                    thirdPersonRig.Initialize(_teleopThirdPersonAnchor);
                }
            }

            ApplyConsumerReferences();
        }
    }
}
