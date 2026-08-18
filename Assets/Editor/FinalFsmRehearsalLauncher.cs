using System.IO;
using System.Reflection;
using Scripts;
using Scripts.ServeMode;
using Scripts.ServeMode.Demo;
using Scripts.VLA;
using UnityEditor;
using UnityEngine;

namespace Editor
{
    /// <summary>
    /// 최종 서빙 FSM(4단계 픽셀 계약) 리허설 런처 —
    /// 체크포인트 <c>TeamMechu/xvla-FSM-final-1110-30k</c> + `serve_xvla_FSM.py` 포트 8765 전용.
    ///
    /// 평가 배관 조립은 <see cref="TeleopEvalLauncher"/>의 검증된 `Assemble`을 리플렉션으로
    /// 재사용한다(DemoServeLauncher와 동일 관례 — private 노출을 바꾸지 않는다).
    /// `fsm=false`로 조립하는 이유: fsm=true는 구계약 VLM 드라이버(_fsmDriver)와 8766 포트를
    /// 배선하는데, 새 계약 지시문은 <see cref="FinalFsmRehearsalDriver"/>가 직접 소유하며
    /// 서버도 8765를 쓴다. 조립 후 화면 중앙 픽업만 다시 켠다(수집 규약과 동일).
    /// </summary>
    public static class FinalFsmRehearsalLauncher
    {
        private const string MENU_ROOT = "Tools/VLA 평가/";
        private const string HARNESS_NAME = "TeleopEvalHarness";

        // 기본은 VLM 번호 판독(실전 구성). oracle 변형은 VLM 요인을 뺀 A/B 대조용이다.
        [MenuItem(MENU_ROOT + "최종 FSM 리허설 1회 (진단)", priority = 29)]
        private static void RunSingle() => Launch(1, vlmNumber: true);

        [MenuItem(MENU_ROOT + "최종 FSM 리허설 스모크 10회", priority = 30)]
        private static void RunSmoke() => Launch(10, vlmNumber: true);

        [MenuItem(MENU_ROOT + "최종 FSM 리허설 스모크 10회 (oracle 번호)", priority = 31)]
        private static void RunSmokeOracle() => Launch(10, vlmNumber: false);

        [MenuItem(MENU_ROOT + "최종 FSM 리허설 50회", priority = 32)]
        private static void RunBatch() => Launch(50, vlmNumber: true);

        private static void Launch(int rollouts, bool vlmNumber)
        {
            // ① 평가 배관 조립 재사용 — 시그니처가 바뀌면 조용한 파손 대신 원인 로그로 끊는다
            //    (DemoServeLauncher의 인자 개수 사전 검증과 동일 방어).
            MethodInfo assemble = typeof(TeleopEvalLauncher).GetMethod(
                "Assemble", BindingFlags.NonPublic | BindingFlags.Static);
            if (assemble == null || assemble.GetParameters().Length != 3)
            {
                Debug.LogError("[FinalFsmRehearsal] TeleopEvalLauncher.Assemble 시그니처가 바뀌었습니다 — 호출 규약을 갱신하십시오.");
                return;
            }

            object[] args = { false, null, null };
            if (!(bool)assemble.Invoke(null, args))
            {
                return;   // 실패 사유는 Assemble이 콘솔에 남겼다
            }
            var runner = (TeleopEvalRunner)args[1];
            var batch = (TeleopEvalBatch)args[2];

            // ② 하네스가 플레이 세션 동안 살아남으므로 모드는 매번 명시 설정한다
            //    (직전 실행의 oracle/FSM 상태를 물려받으면 지시문 규약이 오염된다).
            ServeModeReflection.SetField(runner, "_oracleHintEnabled", false);
            ServeModeReflection.SetField(runner, "_fsmDriver", null);

            var policy = ServeModeReflection.GetField<VlaInferenceClient>(runner, "_policy");
            var policyRig = ServeModeReflection.GetField<Transform>(runner, "_policyRig");
            var observation = ServeModeReflection.GetField<UnityEngine.Camera>(runner, "_hintCamera");
            var movement = policyRig != null
                ? policyRig.GetComponentInChildren<AI_Movement>(true)
                : null;
            if (policy == null || policyRig == null || observation == null || movement == null)
            {
                Debug.LogError("[FinalFsmRehearsal] 조립 결과에서 정책/리그/카메라/이동을 찾지 못했습니다.");
                return;
            }

            // ③ 픽업 규약 = 화면 중앙 광선 — PICKUP_SERVING_TRAY 데이터가 트레이를 중앙에 두고
            //    a4를 눌러 수집됐으므로, 평가도 같은 규약이어야 발화가 같은 대상을 집는다.
            movement.EnableFirstPersonPickupTargeting(observation, 3f, 8f);

            // ④ 홀 한정 NavMesh 런타임 베이크 — 8/5 데모 리허설과 동일 환경 요청(사용자 지시).
            //    베이크 로직은 데모 디렉터의 검증본(EnsureNavMeshBaked: 좌석 유도 볼륨 +
            //    주방·출입문 절단)을 리플렉션으로 재사용한다. 이 리허설의 이동은 모델 직접
            //    제어(CharacterController)라 NavMesh 소비자는 없지만, 환경을 데모 리허설과
            //    동일하게 맞춘다. 베이크 후 디렉터는 비활성화 — Update의 F9 토글로 데모
            //    루프가 리허설과 겹쳐 돌면 안 된다.
            GameObject harness = GameObject.Find(HARNESS_NAME);
            var director = harness.GetComponent<DemoServeDirector>()
                ?? harness.AddComponent<DemoServeDirector>();
            ServeModeReflection.SetField(director, "_movement", movement);
            ServeModeReflection.Invoke(director, "EnsureNavMeshBaked");
            director.enabled = false;

            // ⑤ 외부 VLM(번호 판독) — 실전 구성. oracle 모드는 null을 넘긴다.
            QwenVlmFsmClient vlm = null;
            if (vlmNumber)
            {
                vlm = harness.GetComponent<QwenVlmFsmClient>()
                    ?? harness.AddComponent<QwenVlmFsmClient>();
            }

            // ⑥ 새 계약 지시문 드라이버 부착·배선.
            var driver = harness.GetComponent<FinalFsmRehearsalDriver>()
                ?? harness.AddComponent<FinalFsmRehearsalDriver>();
            if (!driver.Configure(policy, policyRig, observation, vlm, out string driverError))
            {
                Debug.LogError($"[FinalFsmRehearsal] 드라이버 배선 실패 — {driverError}");
                return;
            }

            string path = Path.Combine(
                Application.persistentDataPath,
                $"teleop_eval_{rollouts}회_finalfsm_{System.DateTime.Now:yyyyMMdd_HHmmss}.json");
            batch.Configure(runner, rollouts, path);
            batch.StartBatch();
            string numberSource = vlmNumber ? "VLM 번호 판독" : "oracle 번호";
            Debug.Log($"[FinalFsmRehearsal] {rollouts}회 배치 시작 (최종 4단계 픽셀 계약, {numberSource}) — " +
                      $"서버는 run_serve_FSM_final.bat(8765)이어야 합니다. 리포트 예정 경로: {path}");
        }
    }
}
