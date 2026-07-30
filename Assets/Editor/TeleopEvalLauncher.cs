using System.IO;
using System.Reflection;
using Scripts;
using Scripts.ServeMode;
using Scripts.VLA;
using UnityEditor;
using UnityEngine;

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
        private static void RunSmoke() => Launch(10);

        [MenuItem(MENU_ROOT + "게이트 100회 시작", priority = 1)]
        private static void RunGate() => Launch(100);

        [MenuItem(MENU_ROOT + "배관만 조립 (수동 확인용)", priority = 20)]
        private static void AssembleOnly() => Assemble(out _, out _);

        private static void Launch(int rollouts)
        {
            if (!Assemble(out TeleopEvalRunner runner, out TeleopEvalBatch batch))
            {
                return;
            }

            string path = Path.Combine(
                Application.persistentDataPath,
                $"teleop_eval_{rollouts}회_{System.DateTime.Now:yyyyMMdd_HHmmss}.json");
            batch.Configure(runner, rollouts, path);
            batch.StartBatch();
            Debug.Log($"[EvalLauncher] {rollouts}회 배치 시작 — 리포트 예정 경로: {path}");
        }

        /// <summary>필요한 컴포넌트를 찾아 붙이고 참조를 연결한다.</summary>
        private static bool Assemble(out TeleopEvalRunner runner, out TeleopEvalBatch batch)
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

            GameObject harness = GameObject.Find(HARNESS_NAME) ?? new GameObject(HARNESS_NAME);
            var policy = harness.GetComponent<VlaInferenceClient>() ?? harness.AddComponent<VlaInferenceClient>();
            runner = harness.GetComponent<TeleopEvalRunner>() ?? harness.AddComponent<TeleopEvalRunner>();
            batch = harness.GetComponent<TeleopEvalBatch>() ?? harness.AddComponent<TeleopEvalBatch>();

            // private [SerializeField]는 인스펙터 전용이라 코드에서 직접 못 넣는다. 리플렉션으로 채운다 —
            // 평가 전용 조립이므로 필드를 public으로 여는 것보다 이쪽이 침습이 적다.
            SetField(policy, "_movement", movement);
            SetField(policy, "_observationCamera", observation);
            SetField(runner, "_spawner", spawner);
            SetField(runner, "_policy", policy);
            SetField(runner, "_policyRig", rig.transform);
            SetField(runner, "_wrongServeHandler", wrongServe);

            Debug.Log($"[EvalLauncher] 조립 완료 — 리그={rig.name}, 카메라={observation.name}, 서버는 " +
                      "serve_xvla 기본 주소(ws://127.0.0.1:8765/infer)를 사용합니다.");
            return true;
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
