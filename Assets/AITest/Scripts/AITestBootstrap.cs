using System.Collections;
using AI.Teleop;
using Gameplay;
using Scripts;
using Scripts.ServeMode;
using UnityEngine;

namespace AITest
{
    /// <summary>
    /// AIModelTest 씬에서만 로컬 X-VLA 클라이언트와 평가기를 런타임 배선한다.
    /// 원본 ServeMode 씬과 팀 공용 Bootstrap/클라이언트 코드는 수정하지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-9000)]
    [DisallowMultipleComponent]
    public sealed class AITestBootstrap : MonoBehaviour
    {
        private VlaServeCollectEvalRunner _runner;
        private VlaServeCollectEvalBatch _batch;
        private AITestTeleopEvalRunner _serveRunner;
        private AITestWideHintCamera _hintCamera;
        private bool _initializing;

        public bool IsReady { get; private set; }
        public bool IsRunning => _batch != null && _batch.IsRunning;
        public string StatusMessage => _batch != null ? _batch.StatusMessage : "AI 평가: 초기화 중";
        public string LastReportPath => _batch != null ? _batch.LastReportPath : string.Empty;

        private IEnumerator Start()
        {
            ConfigurePlayerChefAndAIEmployee();
            yield return InitializeWhenReady();
        }

        /// <summary>
        /// AIModelTest 전용 역할 배치.
        /// 원본 ServeMode는 사람 시연 녹화를 위해 플레이어를 직원 외형으로 바꾸고 CookRig를
        /// 자동 요리사로 움직인다. 이 테스트 씬은 실제 배치처럼 플레이어가 요리사이고,
        /// TeleopWorkerRig 직원만 X-VLA가 제어해야 하므로 그 연출을 시작 전에 차단한다.
        /// </summary>
        private void ConfigurePlayerChefAndAIEmployee()
        {
            ServeModeBootstrap baseBootstrap = FindFirstObjectByType<ServeModeBootstrap>();
            ServeModeRoleBindings roles = baseBootstrap != null
                ? baseBootstrap.GetComponent<ServeModeRoleBindings>()
                : null;
            Player_Movement player = FindFirstObjectByType<Player_Movement>();

            if (baseBootstrap == null || roles == null || player == null ||
                roles.CookRig == null || roles.TeleopWorkerRig == null)
            {
                Debug.LogError(
                    "[AITest] 역할 전환 실패 — Player/CookRig/TeleopWorkerRig 배선을 확인하십시오.",
                    this);
                return;
            }

            // 두 컴포넌트는 ServeModeBootstrap.Awake에서 동적으로 추가된다. 이 Bootstrap의
            // 실행 순서를 앞당겨 상대 컴포넌트의 Start/Update 전에 비활성화한다.
            ServeModeCharacterSwap characterSwap =
                baseBootstrap.GetComponent<ServeModeCharacterSwap>();
            ServeModeCookNpc automaticCook = baseBootstrap.GetComponent<ServeModeCookNpc>();
            if (characterSwap != null)
            {
                characterSwap.enabled = false;
            }
            if (automaticCook != null)
            {
                automaticCook.enabled = false;
            }

            // 자동 CookRig는 테스트에서 역할이 없으므로 숨긴다. 플레이어는 원래 요리사 외형과
            // 입력을 그대로 유지하고, 별도 TeleopWorkerRig의 직원 외형은 모델이 제어한다.
            roles.CookRig.SetMoveInput(Vector2.zero);
            roles.CookRig.gameObject.SetActive(false);

            Debug.Log(
                $"[AITest] 역할 전환 완료 — 내가 조작={player.name}(요리사), " +
                $"X-VLA 조작={roles.TeleopWorkerRig.name}(직원), 자동 CookRig=비활성");
        }

        private IEnumerator InitializeWhenReady()
        {
            if (IsReady || _initializing)
            {
                yield break;
            }
            _initializing = true;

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
                    OrderManager.Instance != null && TimeManager.Instance != null)
                {
                    break;
                }
                yield return null;
            }

            if (baseBootstrap == null || roles == null ||
                roles.TeleopWorkerRig == null || roles.TeleopCamera == null)
            {
                Debug.LogError("[AITest] ServeMode 런타임 역할 배선이 준비되지 않았습니다.", this);
                _initializing = false;
                yield break;
            }

            GameObject runtimeRoot = baseBootstrap.gameObject;
            ManualCustomerSpawner spawner = runtimeRoot.GetComponent<ManualCustomerSpawner>();
            ServeModeSeatGuard seatGuard = runtimeRoot.GetComponent<ServeModeSeatGuard>();
            ServeModeWrongServeHandler wrongServe = runtimeRoot.GetComponent<ServeModeWrongServeHandler>();
            TeleopEpisodeRecorder recorder = runtimeRoot.GetComponent<TeleopEpisodeRecorder>();
            TeleopFirstPersonCameraRig cameraRig =
                roles.TeleopCamera.GetComponent<TeleopFirstPersonCameraRig>();
            TeleopActionApplier actionApplier = runtimeRoot.GetComponent<TeleopActionApplier>();
            TeleopInputOwnership inputOwnership = runtimeRoot.GetComponent<TeleopInputOwnership>();
            TeleopCameraOwnership cameraOwnership = runtimeRoot.GetComponent<TeleopCameraOwnership>();

            if (spawner == null || seatGuard == null || wrongServe == null || recorder == null ||
                cameraRig == null || actionApplier == null || inputOwnership == null ||
                cameraOwnership == null)
            {
                Debug.LogError("[AITest] 텔레옵 공용 제어 구성요소가 빠져 평가를 배선할 수 없습니다.", this);
                _initializing = false;
                yield break;
            }

            AITestVlaInferenceClient policy = GetOrAdd<AITestVlaInferenceClient>(runtimeRoot);
            policy.Configure(
                roles.TeleopWorkerRig,
                roles.TeleopCamera,
                cameraRig,
                actionApplier,
                inputOwnership,
                cameraOwnership,
                recorder);

            // 힌트 판정 기준을 1인칭 관측 카메라(60°)에서 광각 카메라로 바꾼다.
            // 좁은 화각 탓에 힌트가 not_visible로만 나와 진단이 무력해지던 문제를 푼다 —
            // 근거와 한계는 AITestWideHintCamera 주석 참조. 모델 관측 이미지는 그대로다.
            _hintCamera = AITestWideHintCamera.CreateUnder(roles.TeleopCamera);

            _serveRunner = GetOrAdd<AITestTeleopEvalRunner>(runtimeRoot);
            _serveRunner.Configure(
                spawner,
                policy,
                roles.TeleopWorkerRig.transform,
                wrongServe,
                _hintCamera != null ? _hintCamera.Camera : roles.TeleopCamera);

            _runner = GetOrAdd<VlaServeCollectEvalRunner>(runtimeRoot);
            _runner.Configure(
                _serveRunner,
                policy,
                roles.TeleopWorkerRig.transform,
                seatGuard,
                _hintCamera != null ? _hintCamera.Camera : roles.TeleopCamera);
            _batch = GetOrAdd<VlaServeCollectEvalBatch>(runtimeRoot);

            IsReady = true;
            _initializing = false;
            Debug.Log("[AITest] 전용 X-VLA 평가 배선 완료 — 원본 ServeMode에는 영향 없음");
        }

        public void StartEvaluation(
            int rolloutCount,
            int requiredSuccesses,
            int maxBatches,
            bool oracleServeHint = false)
        {
            if (IsRunning)
            {
                Debug.LogWarning("[AITest] 평가가 이미 진행 중입니다.", this);
                return;
            }
            StartCoroutine(StartEvaluationWhenReady(
                rolloutCount,
                requiredSuccesses,
                maxBatches,
                oracleServeHint));
        }

        private IEnumerator StartEvaluationWhenReady(
            int rolloutCount,
            int requiredSuccesses,
            int maxBatches,
            bool oracleServeHint)
        {
            if (!IsReady)
            {
                yield return InitializeWhenReady();
            }
            if (!IsReady)
            {
                yield break;
            }

            _serveRunner.SetOracleHintEnabled(oracleServeHint);

            string outputDirectory = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(Application.dataPath, "..", "Logs", "VlaEvaluation"));
            _batch.Configure(
                _runner,
                rolloutCount,
                requiredSuccesses,
                outputDirectory,
                VlaServeCollectEvalBatch.DEFAULT_SEED_BASE,
                maxBatches,
                oracleServeHint
                    // 화각을 표기에 남긴다 — 60° 힌트로 돌린 2026-08-01 결과와 섞이면
                    // "힌트를 줬는데도 0/10"이라는 잘못된 결론이 다시 나온다.
                    ? $"serve_oracle_hint_fov{HintFovLabel()}_collect_unavailable"
                    : "serve_unavailable_collect_unavailable");
            _batch.StartBatch();
        }

        /// <summary>
        /// 서빙 성공 여부와 분리된 빈 트레이 수거·반납 평가를 시작한다.
        /// oracle 힌트는 수거 전에는 빈 트레이, 수거 후에는 TrayStation의 화면 방향만 제공한다.
        /// </summary>
        public void StartCollectionEvaluation(
            int rolloutCount,
            int requiredSuccesses,
            int maxBatches,
            bool oracleCollectHint = false)
        {
            if (IsRunning)
            {
                Debug.LogWarning("[AITest] 평가가 이미 진행 중입니다.", this);
                return;
            }
            StartCoroutine(StartCollectionEvaluationWhenReady(
                rolloutCount,
                requiredSuccesses,
                maxBatches,
                oracleCollectHint));
        }

        private IEnumerator StartCollectionEvaluationWhenReady(
            int rolloutCount,
            int requiredSuccesses,
            int maxBatches,
            bool oracleCollectHint)
        {
            if (!IsReady)
            {
                yield return InitializeWhenReady();
            }
            if (!IsReady)
            {
                yield break;
            }

            string outputDirectory = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(Application.dataPath, "..", "Logs", "VlaEvaluation"));
            _batch.Configure(
                _runner,
                rolloutCount,
                requiredSuccesses,
                outputDirectory,
                VlaServeCollectEvalBatch.DEFAULT_SEED_BASE,
                maxBatches,
                oracleCollectHint
                    ? $"collect_only_oracle_hint_fov{HintFovLabel()}"
                    : "collect_only_unavailable",
                collectionOnly: true,
                oracleCollectHint: oracleCollectHint);
            _batch.StartBatch();
        }

        public void StopEvaluation()
        {
            _batch?.StopBatch();
        }

        /// <summary>리포트 표기에 쓸 힌트 화각 라벨. 배선 실패로 광각 카메라가 없으면 60(1인칭)이다.</summary>
        private string HintFovLabel()
        {
            float fov = _hintCamera != null
                ? _hintCamera.VerticalFieldOfViewDegrees
                : 60f;
            return Mathf.RoundToInt(fov).ToString();
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : target.AddComponent<T>();
        }
    }
}
