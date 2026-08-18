using System.IO;
using System.Reflection;
using Scripts;
using Scripts.ServeMode;
using Scripts.VLA;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Editor
{
    /// <summary>
    /// 평가 배관을 **런타임에** 조립한다 (vla_spec §5.4.3 Phase 1).
    ///
    /// 씬 파일(`ServeMode.unity`, 97,760줄)을 수정하지 않는 이유:
    ///   ① 씬은 텍스트 병합이 사실상 불가능해 팀 규칙 6-5가 동시 작업을 금지한다.
    ///   ② 평가 배관은 출시 빌드에 들어갈 물건이 아니다 — 에디터 전용으로 두는 편이 정직하다.
    ///   ③ 되돌리기가 "플레이 중지"로 끝난다.
    ///
    /// `ServeModeBootstrap`이 `ManualCustomerSpawner`를 런타임에 `GetOrAdd`하는 것과 같은 방식이다.
    /// </summary>
    public static class TeleopEvalLauncher
    {
        private const string HARNESS_NAME = "TeleopEvalHarness";
        private const string MENU_ROOT = "Tools/VLA 평가/";

        [MenuItem(MENU_ROOT + "스모크 10회 시작", priority = 0)]
        private static void RunSmoke() => Launch(10, oracleHint: false);

        [MenuItem(MENU_ROOT + "게이트 100회 시작", priority = 1)]
        private static void RunGate() => Launch(100, oracleHint: false);

        // oracle 진단(ai_prd §4.8): 정답 시각 힌트를 지시문에 합성해 실패 원인(인지 vs 제어)을
        // 격리한다. **진단 전용** — 이 결과를 게이트 수치로 집계하면 안 된다.
        [MenuItem(MENU_ROOT + "스모크 10회 (oracle 힌트) 시작", priority = 2)]
        private static void RunSmokeOracle() => Launch(10, oracleHint: true);

        // X-VLA-FSM 평가(§FSM 파이프라인): 지시문 규약이 TASK_STAGE/VLM_RESULT라 V2와 배타다.
        // 서버는 `serve_xvla_FSM.py`의 기본 포트 8766을 그대로 쓴다.
        [MenuItem(MENU_ROOT + "FSM 스모크 10회 시작", priority = 10)]
        private static void RunFsmSmoke() => Launch(10, oracleHint: false, fsm: true);

        [MenuItem(MENU_ROOT + "FSM 스모크 10회 (VLM 프레임 저장) 시작", priority = 13)]
        private static void RunFsmSmokeWithVlmFrames() =>
            Launch(10, oracleHint: false, fsm: true, diagnostic: true);

        [MenuItem(MENU_ROOT + "FSM 스모크 5회 (VLM 프레임 저장) 시작", priority = 14)]
        private static void RunFsmSmokeFiveWithVlmFrames() =>
            Launch(5, oracleHint: false, fsm: true, diagnostic: true);

        [MenuItem(MENU_ROOT + "FSM 주문번호 판독 진단 1회", priority = 12)]
        private static void RunFsmOrderNumberDiagnostic() =>
            Launch(1, oracleHint: false, fsm: true, diagnostic: true);

        [MenuItem(MENU_ROOT + "FSM 게이트 100회 시작", priority = 11)]
        private static void RunFsmGate() => Launch(100, oracleHint: false, fsm: true);

        [MenuItem(MENU_ROOT + "배관만 조립 (수동 확인용)", priority = 20)]
        private static void AssembleOnly() => Assemble(false, out _, out _);

        private static void Launch(int rollouts, bool oracleHint, bool fsm = false, bool diagnostic = false)
        {
            if (!Assemble(fsm, out TeleopEvalRunner runner, out TeleopEvalBatch batch, diagnostic))
            {
                return;
            }

            if (diagnostic && fsm)
            {
                var diagnosticVlm = runner.GetComponent<QwenVlmFsmClient>();
                SetField(diagnosticVlm, "_debugDumpFrames", true);
                SetField(diagnosticVlm, "_debugDumpFrameLimit", Mathf.Max(1, rollouts));
            }

            // 하네스 오브젝트가 플레이 세션 동안 살아남으므로, oracle 플래그는 **매번 명시 설정**한다.
            // 켠 채로 두면 다음 일반 스모크가 oracle 상태를 물려받아 게이트 수치가 오염된다.
            SetField(runner, "_oracleHintEnabled", oracleHint);

            string suffix = oracleHint ? "_oracle" : (fsm ? "_fsm" : string.Empty);
            string path = Path.Combine(
                Application.persistentDataPath,
                $"teleop_eval_{rollouts}회{suffix}_{System.DateTime.Now:yyyyMMdd_HHmmss}.json");
            batch.Configure(runner, rollouts, path);
            batch.StartBatch();
            string mode = oracleHint ? " (oracle 힌트)" : (fsm ? " (X-VLA-FSM)" : string.Empty);
            Debug.Log($"[EvalLauncher] {rollouts}회 배치 시작{mode} — 리포트 예정 경로: {path}");
        }

        /// <summary>필요한 컴포넌트를 찾아 붙이고 참조를 연결한다.</summary>
        private static bool Assemble(
            bool fsm,
            out TeleopEvalRunner runner,
            out TeleopEvalBatch batch,
            bool diagnostic = false)
        {
            runner = null;
            batch = null;

            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[EvalLauncher] 플레이 모드에서 실행하십시오 — 손님 스폰·시간 진행이 필요합니다.");
                return false;
            }

            GameObject rig = GameObject.Find("TeleopWorkerRig");
            if (rig == null)
            {
                Debug.LogError("[EvalLauncher] TeleopWorkerRig을 찾지 못했습니다. ServeMode 씬인지 확인하십시오.");
                return false;
            }

            var movement = rig.GetComponentInChildren<AI_Movement>(true);
            var spawner = Object.FindFirstObjectByType<ManualCustomerSpawner>(FindObjectsInactive.Include);
            var wrongServe = Object.FindFirstObjectByType<ServeModeWrongServeHandler>(FindObjectsInactive.Include);

            if (movement == null || spawner == null || wrongServe == null)
            {
                Debug.LogError(
                    $"[EvalLauncher] 구성요소 누락 — AI_Movement={movement != null}, " +
                    $"ManualCustomerSpawner={spawner != null}, ServeModeWrongServeHandler={wrongServe != null}. " +
                    "ServeModeBootstrap이 먼저 초기화됐는지(플레이 시작 직후인지) 확인하십시오.");
                return false;
            }

            // 관측 카메라 — 학습 관측과 같은 눈높이여야 한다(§5.4.3).
            // ServeMode에는 `AICameraRig` 컴포넌트가 없다(§1.1.1이 기록한 사실). 카메라 오브젝트만
            // 존재하므로 리그를 런타임에 붙이고 1인칭 앵커를 물린다.
            UnityEngine.Camera observation = FindObservationCamera();
            if (observation == null)
            {
                Debug.LogError("[EvalLauncher] 관측 카메라(AICamera)를 찾지 못했습니다.");
                return false;
            }

            var cameraRig = observation.GetComponent<Scripts.Camera.AICameraRig>();
            if (cameraRig == null)
            {
                cameraRig = observation.gameObject.AddComponent<Scripts.Camera.AICameraRig>();
                Transform anchor = rig.transform.Find("FirstPersonCameraAnchor");
                if (anchor == null)
                {
                    Debug.LogError("[EvalLauncher] TeleopWorkerRig/FirstPersonCameraAnchor를 찾지 못했습니다.");
                    return false;
                }
                SetField(cameraRig, "_firstPersonAnchor", anchor);
                Debug.Log($"[EvalLauncher] AICameraRig을 런타임에 부착했습니다 (앵커 {anchor.position:F3}).");
            }

            // 카메라 컴포넌트는 **끈 채로 둔다** — 관측은 ObservationFrameCapture가 camera.Render()로
            // 수동 렌더한다. 켜면 게임 뷰에 중복 렌더가 걸려 비용만 는다.

            MatchRecordingSilhouette(rig);

            GameObject harness = GameObject.Find(HARNESS_NAME) ?? new GameObject(HARNESS_NAME);
            var policy = harness.GetComponent<VlaInferenceClient>() ?? harness.AddComponent<VlaInferenceClient>();
            runner = harness.GetComponent<TeleopEvalRunner>() ?? harness.AddComponent<TeleopEvalRunner>();
            batch = harness.GetComponent<TeleopEvalBatch>() ?? harness.AddComponent<TeleopEvalBatch>();
            var navMeshAssist = harness.GetComponent<TeleopEvalHallNavMeshAssist>()
                ?? harness.AddComponent<TeleopEvalHallNavMeshAssist>();

            // private [SerializeField]는 인스펙터 전용이라 코드에서 직접 못 넣는다. 리플렉션으로 채운다 —
            // 평가 전용 조립이므로 필드를 public으로 여는 것보다 이쪽이 침습이 적다.
            SetField(policy, "_movement", movement);
            SetField(policy, "_observationCamera", observation);
            SetField(runner, "_spawner", spawner);
            SetField(runner, "_policy", policy);
            SetField(runner, "_policyRig", rig.transform);
            SetField(runner, "_wrongServeHandler", wrongServe);
            navMeshAssist.Configure(movement, rig.transform, observation.GetComponent<Scripts.Camera.AICameraRig>());
            SetField(runner, "_navMeshAssist", navMeshAssist);
            // oracle 힌트의 가시성 판정 카메라 = 관측 카메라. 다른 카메라를 쓰면 판정 기하가
            // 모델이 보는 프레임과 어긋나 힌트 의미가 학습 때와 달라진다.
            SetField(runner, "_hintCamera", observation);

            // 지시문 규약 배관 — oracle 플래그와 같은 이유로 **매번 명시 설정**한다. 하네스가 플레이
            // 세션 동안 살아남으므로, FSM 실행 뒤 V2를 돌리면 드라이버와 8766 포트를 그대로 물려받아
            // 모든 관측이 반려된다(반대 방향도 마찬가지다).
            string serverUrl;
            if (fsm)
            {
                var bridge = harness.GetComponent<VlaInferenceFSMInstructionBridge>()
                    ?? harness.AddComponent<VlaInferenceFSMInstructionBridge>();
                var vlm = harness.GetComponent<QwenVlmFsmClient>()
                    ?? harness.AddComponent<QwenVlmFsmClient>();
                var driver = harness.GetComponent<TeleopEvalVlmFsmDriver>()
                    ?? harness.AddComponent<TeleopEvalVlmFsmDriver>();

                vlm.Configure(observation);
                if (diagnostic)
                {
                    // 1회 진단에서만 관측 프레임을 저장해 모니터가 실제로 보이는지 검증한다.
                    SetField(vlm, "_debugDumpFrames", true);
                    SetField(vlm, "_debugDumpFrameLimit", 3);
                }
                driver.Configure(bridge, policy, vlm, observation, navMeshAssist);
                SetField(runner, "_fsmDriver", driver);
                // VLM은 관측 화면 중앙의 목표를 확인한다. 상호작용도 같은 광선 규약을 써야
                // 확인한 빈 트레이가 아닌 단순 최근접 물체를 집는 판정 불일치가 생기지 않는다.
                movement.EnableFirstPersonPickupTargeting(observation, 3f, 8f);
                serverUrl = "ws://127.0.0.1:8766/infer";
            }
            else
            {
                SetField(runner, "_fsmDriver", null);
                // 기존 V2 평가는 최근접 픽업 규약을 유지한다. 데모 런처는 Assemble 이후
                // 별도로 화면 중앙 픽업을 다시 켠다.
                movement.DisableFirstPersonPickupTargeting();
                serverUrl = "ws://127.0.0.1:8765/infer";
            }
            SetField(policy, "_serverUrl", serverUrl);

            Debug.Log($"[EvalLauncher] 조립 완료 — 리그={rig.name}, 카메라={observation.name}, " +
                      $"서버={serverUrl} ({(fsm ? "serve_xvla_FSM" : "serve_xvla")}).");
            return true;
        }

        /// <summary>
        /// 관측 프레임의 자기 그림자를 녹화 조건과 일치시킨다 (2026-07-30 실측으로 발견한 갭).
        ///
        /// **녹화**: 조종 대상은 `Player`이고, `Player_BodyVisibility`가 1인칭에서 스킨을
        /// `ShadowsOnly`로 바꾼다 — 몸은 안 보이지만 **그림자는 바닥에 드리운다**.
        /// 한편 `TeleopWorkerRig`는 활성 스킨이 하나도 없어 씬에서 완전히 투명했다.
        ///
        /// **평가(수정 전)**: 조종 대상이 `TeleopWorkerRig`인데 스킨이 없어 그림자가 아예 없었다.
        /// 같은 좌표·같은 자세로 렌더해 비교한 결과 아래를 볼수록 갈라졌다 —
        /// 아래 15°에서 평균 4.48/255, 아래 35°에서 **7.65/255·픽셀 32%**가 어긋났고,
        /// 차이가 몰린 곳이 배선대(빨간 매트)와 그 앞 바닥, 즉 트레이 획득 구간의 화면이다.
        /// (근접평면 0.3↔0.05 차이는 같은 실측에서 0.07/255였으므로 건드리지 않는다.)
        ///
        /// 따라서 두 리그의 역할을 녹화와 **대칭**으로 맞춘다.
        ///   조종 대상(TeleopWorkerRig) → 녹화 때 Player가 입던 스킨을 켜고 `ShadowsOnly`
        ///   비조종 대상(Player)        → 렌더러를 끄고 그림자도 남기지 않는다
        ///
        /// `ServeModeCharacterSwap`(본편 런타임 경로) 대신 여기서 처리하는 이유: 거기서 스킨을 켜면
        /// `TeleopWorkerRig`가 씬에 상시 보이게 되어 **향후 녹화 프레임에 엉뚱한 NPC로 찍힌다.**
        /// 평가 전용 조립에 두면 되돌리기가 "플레이 중지"로 끝난다.
        /// </summary>
        private static void MatchRecordingSilhouette(GameObject rig)
        {
            var player = Object.FindFirstObjectByType<Player_Movement>();
            if (player == null)
            {
                Debug.LogWarning("[EvalLauncher] Player를 찾지 못해 그림자 조건을 맞추지 못했습니다 — " +
                                 "관측이 학습 분포와 어긋납니다.");
                return;
            }

            // 녹화 실루엣의 정체는 "그 시점 Player의 활성 스킨"이다. ServeModeCharacterSwap이 런타임에
            // 이식하므로 이름을 상수로 박지 않고 실제 활성 스킨에서 읽는다.
            GameObject recordedSkin = FindActiveSkinRoot(player.transform);
            if (recordedSkin == null)
            {
                Debug.LogWarning("[EvalLauncher] Player의 활성 스킨을 찾지 못했습니다 — " +
                                 "ServeModeCharacterSwap이 아직 돌지 않았을 수 있습니다(플레이 시작 직후 확인).");
                return;
            }

            Transform rigSkin = rig.transform.Find(recordedSkin.name);
            if (rigSkin == null)
            {
                Debug.LogWarning($"[EvalLauncher] TeleopWorkerRig에 {recordedSkin.name} 스킨이 없어 " +
                                 "그림자 실루엣을 일치시키지 못했습니다.");
                return;
            }

            // 몸은 **사람에게 보이게** 켠다(On). 관측 카메라에서의 숨김(학습 분포 유지)은
            // ServeModeObservationBodyMask가 그 카메라의 렌더 순간에만 ShadowsOnly로 바꿔 처리한다 —
            // 전 카메라 ShadowsOnly(이전 방식)는 관전자에게 유령이라 실행 관찰이 불가능했다.
            rigSkin.gameObject.SetActive(true);
            Renderer[] rigRenderers = rigSkin.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in rigRenderers)
            {
                renderer.enabled = true;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }

            UnityEngine.Camera observationCamera = FindObservationCamera();
            if (observationCamera != null)
            {
                var mask = observationCamera.GetComponent<ServeModeObservationBodyMask>()
                    ?? observationCamera.gameObject.AddComponent<ServeModeObservationBodyMask>();
                mask.Initialize(observationCamera, rigRenderers);
            }
            else
            {
                Debug.LogWarning("[EvalLauncher] 관측 카메라를 찾지 못해 몸 마스크를 걸지 못했습니다 — " +
                                 "관측 프레임에 학습에 없던 자기 몸이 찍힙니다.");
            }

            // 비조종 리그는 완전히 감춘다. `Player_BodyVisibility`는 shadowCastingMode만 만지므로
            // enabled를 끄는 것과 충돌하지 않는다 (매 프레임 되살려 놓지 않는다).
            int hidden = 0;
            foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = false;
                hidden++;
            }

            Debug.Log($"[EvalLauncher] 몸 가시성 정렬 — TeleopWorkerRig가 {recordedSkin.name} 착용" +
                      $"(사람 화면 표시, 관측 렌더 순간만 ShadowsOnly 마스크), Player 렌더러 {hidden}개 숨김.");
        }

        /// <summary>rig 아래에서 켜져 있는 스킨의 최상위 컨테이너(rig 루트 직계 자식)를 찾는다.</summary>
        /// <remarks><see cref="ServeModeCharacterSwap"/>의 동명 함수와 같은 규약이다.</remarks>
        private static GameObject FindActiveSkinRoot(Transform rig)
        {
            foreach (SkinnedMeshRenderer renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                Transform current = renderer.transform;
                while (current.parent != null && current.parent != rig)
                {
                    current = current.parent;
                }
                if (current.parent == rig)
                {
                    return current.gameObject;
                }
            }
            return null;
        }

        /// <summary>관측 카메라를 찾는다 — 비활성 컴포넌트라 이름으로 뒤진다.</summary>
        private static UnityEngine.Camera FindObservationCamera()
        {
            GameObject go = GameObject.Find("AICamera");
            if (go != null)
            {
                return go.GetComponent<UnityEngine.Camera>();
            }

            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t.name == "AICamera" && t.gameObject.scene.IsValid())
                {
                    return t.GetComponent<UnityEngine.Camera>();
                }
            }
            return null;
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null)
            {
                Debug.LogError($"[EvalLauncher] 필드를 찾지 못했습니다: {target.GetType().Name}.{fieldName}");
                return;
            }
            field.SetValue(target, value);
        }
    }
}
