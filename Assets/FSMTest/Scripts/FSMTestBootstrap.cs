using AI.Teleop;
using Gameplay;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using Scripts.VLA;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace FSMTest
{
    /// <summary>FSM_TEST 씬에서만 FSM VLA 서버와 Qwen Cloud VLM을 런타임 배선한다.</summary>
    [DefaultExecutionOrder(-8500)]
    [DisallowMultipleComponent]
    public sealed class FSMTestBootstrap : MonoBehaviour
    {
        private TeleopEvalRunner _serveRunner;
        private TeleopEvalBatch _serveBatch;
        private FSMTestServeCollectRunner _combinedRunner;
        private FSMTestCombinedBatch _combinedBatch;
        private FSMTestRandomTrayCollectRunner _randomCollectRunner;
        private FSMTestRandomTrayCollectBatch _randomCollectBatch;
        private VlaInferenceClient _policy;
        private IFSMTestVlmVerifier _verifier;
        private FSMTestQwenVlmVerifier _qwenVerifier;
        private AI_Movement _movement;
        private ServeModeSeatGuard _seatGuard;
        private bool _budgetStopIssued;

        public bool IsReady { get; private set; }
        public bool IsRunning =>
            (_serveBatch != null && _serveBatch.IsRunning) ||
            (_combinedBatch != null && _combinedBatch.IsRunning) ||
            (_randomCollectBatch != null && _randomCollectBatch.IsRunning);

        private IEnumerator Start()
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            ServeModeBootstrap baseBootstrap = null;
            ServeModeRoleBindings roles = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                baseBootstrap = FindFirstObjectByType<ServeModeBootstrap>();
                roles = baseBootstrap != null
                    ? baseBootstrap.GetComponent<ServeModeRoleBindings>()
                    : null;
                if (baseBootstrap != null && roles != null &&
                    roles.TeleopWorkerRig != null && roles.TeleopCamera != null &&
                    roles.TeleopFirstPersonAnchor != null)
                {
                    break;
                }
                yield return null;
            }
            if (baseBootstrap == null || roles == null ||
                roles.TeleopWorkerRig == null || roles.TeleopCamera == null)
            {
                Debug.LogError("[FSM_TEST] ServeMode 역할 배선이 준비되지 않았습니다.", this);
                yield break;
            }

            GameObject runtimeRoot = baseBootstrap.gameObject;
            ManualCustomerSpawner spawner = runtimeRoot.GetComponent<ManualCustomerSpawner>();
            ServeModeSeatGuard seatGuard = runtimeRoot.GetComponent<ServeModeSeatGuard>();
            ServeModeWrongServeHandler wrongServe = runtimeRoot.GetComponent<ServeModeWrongServeHandler>();
            if (spawner == null || seatGuard == null || wrongServe == null)
            {
                Debug.LogError("[FSM_TEST] 스폰/좌석/오배달 구성요소가 빠졌습니다.", this);
                yield break;
            }
            _movement = roles.TeleopWorkerRig;
            _seatGuard = seatGuard;

            UnityEngine.Camera observationCamera = roles.TeleopCamera;
            AICameraRig cameraRig = observationCamera.GetComponent<AICameraRig>()
                ?? observationCamera.gameObject.AddComponent<AICameraRig>();
            ServeModeReflection.SetField(
                cameraRig,
                "_firstPersonAnchor",
                roles.TeleopFirstPersonAnchor);
            // 조리 대기 중 마우스 입력으로 카메라가 바닥/천장에 고정되는 반복 플레이 문제를 막는다.
            cameraRig.ExternalPitchControl = true;
            cameraRig.ApplyPitchDelta(-cameraRig.PitchDegrees);
            TeleopFirstPersonCameraRig teleopCameraRig =
                observationCamera.GetComponent<TeleopFirstPersonCameraRig>();
            if (teleopCameraRig != null)
            {
                teleopCameraRig.EnsureHeldItemAnchor();
                teleopCameraRig.enabled = false;
            }

            _policy = GetOrAdd<VlaInferenceClient>(gameObject);
            ServeModeReflection.SetField(_policy, "_movement", roles.TeleopWorkerRig);
            ServeModeReflection.SetField(_policy, "_observationCamera", observationCamera);
            roles.TeleopWorkerRig.EnableFirstPersonPickupTargeting(
                observationCamera,
                3f,
                8f);
            VlaInferenceFSMInstructionBridge bridge =
                GetOrAdd<VlaInferenceFSMInstructionBridge>(gameObject);

            FSMTestInteractGate interactGate =
                GetOrAdd<FSMTestInteractGate>(gameObject);
            // 기존 진단용 게이트는 VLA private 래치를 관찰하면서 동시에 덮어써 발화 수를
            // 오판할 수 있다. 근접정렬 보조기가 FSM 상호작용을 단독 소유하므로 비활성화한다.
            interactGate.Configure(
                _policy,
                bridge,
                roles.TeleopWorkerRig);
            interactGate.enabled = false;

            FSMTestServingTrayPrecisionAligner precisionAligner =
                GetOrAdd<FSMTestServingTrayPrecisionAligner>(gameObject);
            precisionAligner.Configure(
                _policy,
                bridge,
                roles.TeleopWorkerRig,
                observationCamera);

            FSMTestCustomerPrecisionAligner customerAligner =
                GetOrAdd<FSMTestCustomerPrecisionAligner>(gameObject);
            customerAligner.Configure(
                _policy,
                bridge,
                roles.TeleopWorkerRig,
                observationCamera);

            FSMTestCollectPrecisionAligner collectAligner =
                GetOrAdd<FSMTestCollectPrecisionAligner>(gameObject);
            collectAligner.Configure(
                _policy,
                bridge,
                roles.TeleopWorkerRig,
                seatGuard,
                observationCamera);

            FSMTestPickupProbe pickupProbe =
                GetOrAdd<FSMTestPickupProbe>(gameObject);
            pickupProbe.Configure(_policy, roles.TeleopWorkerRig, observationCamera);

            FSMTestInteractionRouter interactionRouter =
                GetOrAdd<FSMTestInteractionRouter>(gameObject);
            interactionRouter.Configure(_policy, bridge, roles.TeleopWorkerRig);
            interactionRouter.enabled = false;

            FSMTestQwenVlmVerifier qwenVerifier =
                GetOrAdd<FSMTestQwenVlmVerifier>(gameObject);
            qwenVerifier.Configure(
                _policy,
                bridge,
                observationCamera,
                roles.TeleopWorkerRig);
            _verifier = qwenVerifier;
            _qwenVerifier = qwenVerifier;
            // VLM 관측을 끊지 않도록 기본 실시간 주기를 유지한다. 계정 과금 방지는
            // 요청 빈도 제한이 아니라 Qwen verifier의 절대 토큰 안전선이 담당한다.
            ServeModeReflection.SetField(qwenVerifier, "_requestIntervalSeconds", 2.0f);

            _serveRunner = GetOrAdd<TeleopEvalRunner>(gameObject);
            ServeModeReflection.SetField(_serveRunner, "_spawner", spawner);
            ServeModeReflection.SetField(_serveRunner, "_policy", _policy);
            ServeModeReflection.SetField(
                _serveRunner,
                "_policyRig",
                roles.TeleopWorkerRig.transform);
            ServeModeReflection.SetField(_serveRunner, "_wrongServeHandler", wrongServe);
            ServeModeReflection.SetField(_serveRunner, "_hintCamera", observationCamera);
            ServeModeReflection.SetField(_serveRunner, "_oracleHintEnabled", false);
            ServeModeReflection.SetField(_serveRunner, "_instantServingScenarioSetup", true);
            _serveBatch = GetOrAdd<TeleopEvalBatch>(gameObject);

            _combinedRunner = GetOrAdd<FSMTestServeCollectRunner>(gameObject);
            _combinedRunner.Configure(
                _serveRunner,
                _policy,
                bridge,
                _verifier,
                _movement,
                _seatGuard);
            _combinedBatch = GetOrAdd<FSMTestCombinedBatch>(gameObject);

            _randomCollectRunner =
                GetOrAdd<FSMTestRandomTrayCollectRunner>(gameObject);
            _randomCollectRunner.Configure(
                _serveRunner,
                spawner,
                _policy,
                bridge,
                _verifier,
                _movement,
                _seatGuard,
                collectAligner);
            _randomCollectBatch =
                GetOrAdd<FSMTestRandomTrayCollectBatch>(gameObject);

            // ServeModeCharacterSwap의 Start가 외형을 배치한 뒤 관측 실루엣을 맞춘다.
            yield return null;
            MatchRecordingSilhouette(roles.TeleopWorkerRig.gameObject, observationCamera);
            IsReady = true;
            Debug.Log(
                "[FSM_TEST] 준비 완료 — ws://127.0.0.1:8766/infer / " +
                $"Qwen VLM={_verifier.ModelName} + FSM + VLA");
        }

        private void Update()
        {
            if (_budgetStopIssued || !IsRunning || _qwenVerifier == null ||
                !_qwenVerifier.BudgetExhausted)
            {
                return;
            }

            _budgetStopIssued = true;
            Debug.LogWarning(
                "[FSM_TEST] Qwen safe budget stop: " +
                $"tracked={_qwenVerifier.TrackedAccountTokens}, " +
                $"safeCeiling={_qwenVerifier.SafeTokenCeiling}, " +
                $"remaining={_qwenVerifier.RemainingSafeTokens}",
                this);
            StopEvaluation("qwen_safe_budget_stop");
        }

        public void StartServeEvaluation(int rolloutCount)
        {
            if (!TryStart())
            {
                return;
            }
            string directory = ResolveOutputDirectory();
            string path = Path.Combine(
                directory,
                $"fsm_test_serve_{rolloutCount}회_{System.DateTime.Now:yyyyMMdd_HHmmss}.json");
            _serveBatch.Configure(_serveRunner, rolloutCount, path);
            _serveBatch.StartBatch();
        }

        public void StartServeCollectEvaluation(int rolloutCount)
        {
            if (!TryStart())
            {
                return;
            }
            _combinedBatch.Configure(_combinedRunner, rolloutCount, ResolveOutputDirectory());
            _combinedBatch.StartBatch();
        }

        public void StartRandomTrayCollectEvaluation(int rolloutCount)
        {
            if (!TryStart())
            {
                return;
            }
            _randomCollectRunner.Configure(
                _serveRunner,
                FindFirstObjectByType<ManualCustomerSpawner>(),
                _policy,
                GetComponent<VlaInferenceFSMInstructionBridge>(),
                _verifier,
                _movement,
                _seatGuard,
                GetComponent<FSMTestCollectPrecisionAligner>());
            _randomCollectBatch.Configure(
                _randomCollectRunner,
                rolloutCount,
                ResolveOutputDirectory());
            _randomCollectBatch.StartBatch();
        }

        public void StopEvaluation()
        {
            StopEvaluation("stopped_by_user");
        }

        private void StopEvaluation(string reason)
        {
            if (_randomCollectBatch != null && _randomCollectBatch.IsRunning)
            {
                _randomCollectBatch.StopBatch(reason);
            }
            if (_combinedBatch != null && _combinedBatch.IsRunning)
            {
                _combinedBatch.StopBatch();
            }
            if (_serveBatch != null && _serveBatch.IsRunning)
            {
                _serveBatch.StopBatch(reason);
            }
            _serveRunner?.AbortRollout();
            if (_policy != null && _policy.IsRunning)
            {
                _policy.StopInference();
            }
        }

        private bool TryStart()
        {
            if (!IsReady)
            {
                Debug.LogError("[FSM_TEST] 초기화가 끝나지 않았습니다.", this);
                return false;
            }
            _budgetStopIssued = false;
            if (_verifier == null)
            {
                _verifier = GetComponent<FSMTestQwenVlmVerifier>();
            }
            if (OrderManager.Instance == null)
            {
                OrderManager orderManager = FindFirstObjectByType<OrderManager>();
                if (orderManager != null)
                {
                    orderManager.SendMessage(
                        "Awake",
                        SendMessageOptions.DontRequireReceiver);
                }
            }
            if (OrderManager.Instance == null)
            {
                Debug.LogError("[FSM_TEST] OrderManager 싱글턴을 복구하지 못했습니다.", this);
                return false;
            }
            if (_combinedRunner != null)
            {
                // 반복 Play/도메인 수명주기에서 인터페이스 참조가 유실돼도 평가 직전에 복구한다.
                _combinedRunner.Configure(
                    _serveRunner,
                    _policy,
                    GetComponent<VlaInferenceFSMInstructionBridge>(),
                    _verifier,
                    _movement,
                    _seatGuard);
            }
            if (IsRunning)
            {
                Debug.LogWarning("[FSM_TEST] 평가가 이미 진행 중입니다.", this);
                return false;
            }
            _verifier?.ReloadConfiguration();
            if (_verifier == null || !_verifier.IsConfigured)
            {
                Debug.LogError(
                    "[FSM_TEST] Qwen VLM 설정이 필요합니다: " +
                    (_verifier != null
                        ? _verifier.ConfigurationError
                        : "VLM verifier 없음"),
                    this);
                return false;
            }
            if (_qwenVerifier == null)
            {
                _qwenVerifier = GetComponent<FSMTestQwenVlmVerifier>();
            }
            if (_qwenVerifier != null && _qwenVerifier.BudgetExhausted)
            {
                Debug.LogError(
                    "[FSM_TEST] Qwen safe budget가 부족해 평가를 시작하지 않습니다. " +
                    $"tracked={_qwenVerifier.TrackedAccountTokens}, " +
                    $"safeCeiling={_qwenVerifier.SafeTokenCeiling}, " +
                    $"remaining={_qwenVerifier.RemainingSafeTokens}",
                    this);
                return false;
            }
            return true;
        }

        private static string ResolveOutputDirectory()
        {
            return Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", "Logs", "FSMTest"));
        }

        private static void MatchRecordingSilhouette(
            GameObject workerRig,
            UnityEngine.Camera observationCamera)
        {
            Player_Movement player = FindFirstObjectByType<Player_Movement>();
            if (player == null)
            {
                Debug.LogWarning("[FSM_TEST] Player를 찾지 못해 관측 실루엣을 맞추지 못했습니다.");
                return;
            }
            GameObject activeSkin = FindActiveSkinRoot(player.transform);
            Transform workerSkin = activeSkin != null
                ? workerRig.transform.Find(activeSkin.name)
                : null;
            if (workerSkin != null)
            {
                workerSkin.gameObject.SetActive(true);
                Renderer[] renderers = workerSkin.GetComponentsInChildren<Renderer>(true);
                for (int index = 0; index < renderers.Length; index++)
                {
                    renderers[index].enabled = true;
                    renderers[index].shadowCastingMode = ShadowCastingMode.On;
                }
                ServeModeObservationBodyMask mask =
                    observationCamera.GetComponent<ServeModeObservationBodyMask>()
                    ?? observationCamera.gameObject.AddComponent<ServeModeObservationBodyMask>();
                mask.Initialize(observationCamera, renderers);
            }
            Renderer[] playerRenderers = player.GetComponentsInChildren<Renderer>(true);
            for (int index = 0; index < playerRenderers.Length; index++)
            {
                playerRenderers[index].enabled = false;
            }
        }

        private static GameObject FindActiveSkinRoot(Transform root)
        {
            SkinnedMeshRenderer[] renderers =
                root.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            for (int index = 0; index < renderers.Length; index++)
            {
                Transform current = renderers[index].transform;
                while (current.parent != null && current.parent != root)
                {
                    current = current.parent;
                }
                if (current.parent == root)
                {
                    return current.gameObject;
                }
            }
            return null;
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : target.AddComponent<T>();
        }
    }
}
