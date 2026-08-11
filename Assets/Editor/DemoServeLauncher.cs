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
    /// 데모 서빙 배관을 **플레이 중에** 원클릭 조립·시작한다 — 씬 파일을 수정하지 않는
    /// <see cref="TeleopEvalLauncher"/>의 관례(§5.4.3)를 그대로 따른다.
    ///
    /// 조립 자체는 평가 런처의 `Assemble`을 재사용한다: 리그·관측 카메라(AICameraRig 부착)·
    /// VlaInferenceClient·그림자 실루엣 정렬·몸 마스크까지 이미 검증된 절차라 중복 구현하면
    /// 두 경로가 어긋날 때 관측 분포 버그(그림자·몸 노출)가 조용히 재발한다.
    /// `Assemble`이 private인 것은 팀원 코드 무수정 원칙상 노출을 바꾸지 않고
    /// 리플렉션으로 호출한다 (ServeMode의 private 접근 관례와 동일).
    /// </summary>
    public static class DemoServeLauncher
    {
        private const string MENU_ROOT = "Tools/데모 서빙/";

        /// <summary>평가 런처가 만드는 하네스 오브젝트 이름 — 데모 디렉터도 여기에 얹는다.</summary>
        private const string HARNESS_NAME = "TeleopEvalHarness";

        [MenuItem(MENU_ROOT + "시작 (배관 조립 포함)", priority = 0)]
        private static void StartDemo()
        {
            DemoServeDirector director = AssembleDirector(out _);
            if (director != null)
            {
                director.StartDemo();
            }
        }

        [MenuItem(MENU_ROOT + "리허설 배치 시작", priority = 2)]
        private static void StartRehearsal()
        {
            DemoServeDirector director = AssembleDirector(out TeleopEvalRunner runner);
            if (director == null)
            {
                return;
            }

            if (director.IsDemoRunning)
            {
                director.StopDemo();   // F9 상시 루프와 배치가 같은 사이클을 두 번 돌면 안 된다
            }

            var spawner = Object.FindFirstObjectByType<ManualCustomerSpawner>(FindObjectsInactive.Include);
            GameObject harness = GameObject.Find(HARNESS_NAME);
            var batch = harness.GetComponent<DemoRehearsalBatch>()
                ?? harness.AddComponent<DemoRehearsalBatch>();
            batch.Configure(director, runner, spawner);
            batch.StartBatch();
            Debug.Log("[DemoLauncher] 데모 리허설 배치 시작 — 사이클별 결과는 콘솔, 최종 집계는 완료 시 출력됩니다.");
        }

        [MenuItem(MENU_ROOT + "수거 스모크 10회 시작", priority = 3)]
        private static void StartCollectionSmoke()
        {
            DemoServeDirector director = AssembleDirector(out _);
            if (director == null)
            {
                return;
            }

            var bootstrap = Object.FindFirstObjectByType<ServeModeBootstrap>(FindObjectsInactive.Include);
            if (bootstrap == null)
            {
                Debug.LogError("[DemoLauncher] ServeModeBootstrap을 찾지 못했습니다.");
                return;
            }

            GameObject harness = GameObject.Find(HARNESS_NAME);
            var smoke = harness.GetComponent<DemoTrayCollectionSmokeRunner>()
                ?? harness.AddComponent<DemoTrayCollectionSmokeRunner>();
            smoke.StartSmoke(director, bootstrap, 10);
            Debug.Log("[DemoLauncher] 트레이 수거 스모크 10회 시작 — 회차별 결과를 콘솔에 출력합니다.");
        }

        /// <summary>
        /// 데모 디렉터까지의 공용 조립 — 평가 배관 조립(Assemble) 재사용 + 디렉터 부착·배선.
        /// </summary>
        private static DemoServeDirector AssembleDirector(out TeleopEvalRunner runner)
        {
            runner = null;

            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[DemoLauncher] 플레이 모드에서 실행하십시오.");
                return null;
            }

            // ① 평가 배관 조립 재사용 — out 매개변수(runner, batch)는 리플렉션 규약상 배열로 받는다.
            MethodInfo assemble = typeof(TeleopEvalLauncher).GetMethod(
                "Assemble", BindingFlags.NonPublic | BindingFlags.Static);
            if (assemble == null)
            {
                Debug.LogError("[DemoLauncher] TeleopEvalLauncher.Assemble을 찾지 못했습니다 — 시그니처 변경 여부를 확인하십시오.");
                return null;
            }

            // 인자 개수 사전 검증 — 리플렉션 호출은 시그니처가 바뀌어도 **컴파일러가 못 잡는다**.
            // 실제로 2026-08-07 pull에서 `fsm` 인자가 앞에 추가돼 런타임 예외로 죽었다.
            // 조용한 파손 대신 원인이 적힌 에러로 끊는다.
            ParameterInfo[] parameters = assemble.GetParameters();
            if (parameters.Length != 3)
            {
                Debug.LogError($"[DemoLauncher] TeleopEvalLauncher.Assemble의 인자가 {parameters.Length}개입니다(기대 3개) — " +
                               "시그니처가 바뀌었습니다. DemoServeLauncher의 호출 규약을 맞추십시오.");
                return null;
            }

            // fsm=false로 부른다: 데모의 VLA 서버는 기존 8765를 쓰고, FSM 상태의 주인은
            // DemoServeDirector 하나로 유지한다. 실제 화면 판정은 아래 QwenVlmFsmClient가 담당한다.
            object[] args = { false, null, null };
            if (!(bool)assemble.Invoke(null, args))
            {
                return null;   // 실패 사유는 Assemble이 이미 콘솔에 남겼다
            }

            runner = (TeleopEvalRunner)args[1];

            // ② 조립 결과에서 데모가 쓸 참조를 그대로 물려받는다 — 같은 카메라·같은 리그여야
            //    힌트 판정 기하가 모델이 보는 프레임과 일치한다(러너 주석과 동일한 이유).
            GameObject harness = GameObject.Find(HARNESS_NAME);
            var policy = harness.GetComponent<VlaInferenceClient>();
            var hintCamera = ServeModeReflection.GetField<UnityEngine.Camera>(runner, "_hintCamera");
            var policyRig = ServeModeReflection.GetField<Transform>(runner, "_policyRig");
            var movement = policyRig != null
                ? policyRig.GetComponentInChildren<AI_Movement>(true)
                : null;
            if (movement == null || hintCamera == null)
            {
                Debug.LogError("[DemoLauncher] VLM 조준 픽업에 필요한 AI_Movement 또는 관측 카메라가 없습니다.");
                return null;
            }

            // 서빙 트레이와 빈 트레이 수거 모두 VLM이 화면 중앙을 기준으로 확인한다.
            // 실제 a4 상호작용도 텔레옵 학습과 같은 화면 중앙 광선으로 대상을 고른다.
            movement.EnableFirstPersonPickupTargeting(hintCamera, 3f, 8f);
            var bridge = harness.GetComponent<VlaInferenceFSMInstructionBridge>()
                ?? harness.AddComponent<VlaInferenceFSMInstructionBridge>();
            var vlm = harness.GetComponent<QwenVlmFsmClient>()
                ?? harness.AddComponent<QwenVlmFsmClient>();
            vlm.Configure(hintCamera);
            var fsmDriver = harness.GetComponent<TeleopEvalVlmFsmDriver>()
                ?? harness.AddComponent<TeleopEvalVlmFsmDriver>();
            fsmDriver.Configure(bridge, policy, vlm, hintCamera);

            // 데모는 NavMesh가 좌석 앞 앵커(2.5m)까지 운반한 뒤 모델에게 넘기므로 접근 단계가 없다.
            // 끄고 두면 VLM이 ProposedStage=APPROACH_CUSTOMER를 계속 제안해 SERVE에 도달하지
            // 못하고 RECHECK_TARGET 루프에 빠진다 (2026-08-07 실측: SERVE 0회).
            // 평가 러너(모델 단독 트랙)는 접근부터 모델의 몫이므로 이 값을 켜지 않는다.
            //
            // ⚠ true → false (2026-08-10, PRD 원설계 복원 + 사다리 재측정): PRD §2.1은
            // "X-VLA가 배지 <N> 손님을 탐색(필요 시 회전)해 접근·서빙"이다. 접근 단계를 끈 것은
            // 거리 사다리(4.5m 1/10) 때문이었는데, 그 사다리는 관측 배지 결함 수정(8/07) 이전 값이다.
            // 8/07의 RECHECK_TARGET 교착은 "NavMesh가 이미 2.5m에 데려다 놓았는데 모델이 더
            // 접근하려" 한 모순 탓이었으므로, _handoffDistanceMeters를 4.5m로 함께 늘려 해소한다.
            // **두 값은 반드시 짝으로 움직인다.** 되돌릴 때는 true + 2.5f.
            fsmDriver.ApproachAlreadyDone = false;

            var director = harness.GetComponent<DemoServeDirector>()
                ?? harness.AddComponent<DemoServeDirector>();
            SetField(director, "_policy", policy);
            SetField(director, "_fsmDriver", fsmDriver);
            SetField(director, "_hintCamera", hintCamera);
            SetField(director, "_policyRig", policyRig);
            // 배선대 번호 판독(PRD §2.1)용. 서빙 판정과 **같은 인스턴스**를 넘겨야 요청 잠금이
            // 공유돼 두 경로가 동시에 요청하는 일이 없다. null이면 디렉터가 판독을 건너뛴다.
            SetField(director, "_vlm", vlm);

            // ── 회전 속도 실험 (2026-08-11, plan_yaw_latency.md — 이 브랜치 한정 미측정 조건) ──
            //
            // 가설: RTT 749ms × 회전 180°/s = 지연당 최대 135° 오버슈트가 배지 조준을 방해한다.
            // 회전을 절반으로 낮추고, 느려진 만큼 창을 늘려 총 행동 시간을 유지한다(9초×4 = 36초).
            //
            // **런처 주입인 이유**: `_maxYawSpeedDegPerSec`는 씬(AI_Maps.unity)에 180으로
            // 직렬화돼 있어 소스 기본값을 바꿔도 반영되지 않는다. 여기서 주입하면 데모 실행에만
            // 적용되고, 소스 기본값·씬·다른 트랙(평가/V2)은 180 그대로다(기획서 5.1의 안 B).
            //
            // 되돌릴 때는 이 블록만 지우면 된다. 기준선: vlm-track-fixes @ 2fb84c61 (180/6초×6, 70%).
            SetField(policy, "_maxYawSpeedDegPerSec", 90f);
            SetField(director, "_vlaTimeoutSeconds", 9f);
            SetField(director, "_vlaRetryCount", 3);
            Debug.Log("[DemoLauncher] 회전 실험 조건 주입 — yaw 90°/s, 창 9초×4 (기준선 180°/s, 6초×6).");

            return director;
        }

        [MenuItem(MENU_ROOT + "정지", priority = 1)]
        private static void StopDemo()
        {
            var director = Object.FindFirstObjectByType<DemoServeDirector>(FindObjectsInactive.Include);
            if (director == null)
            {
                Debug.LogWarning("[DemoLauncher] 데모 디렉터가 없습니다 — 시작한 적이 없는 상태입니다.");
                return;
            }
            director.StopDemo();
        }

        /// <summary>private [SerializeField] 배선 — 평가 런처의 SetField와 같은 방식.</summary>
        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null)
            {
                Debug.LogError($"[DemoLauncher] {target.GetType().Name}.{fieldName} 필드를 찾지 못했습니다.");
                return;
            }
            field.SetValue(target, value);
        }
    }
}
