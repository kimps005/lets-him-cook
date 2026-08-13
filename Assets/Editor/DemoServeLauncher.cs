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
            DemoServeDirector director = AssembleDirector(v2Oracle: false, v2Vlm: false, out _);
            if (director != null)
            {
                director.StartDemo();
            }
        }

        [MenuItem(MENU_ROOT + "트레이 수거 interact 감사 10회", priority = 7)]
        private static void StartTrayCollectionAudit()
        {
            DemoServeDirector director = AssembleDirector(false, false, out _);
            if (director == null)
            {
                return;
            }
            if (director.IsDemoRunning)
            {
                director.StopDemo();
            }
            director.StartTrayCollectionAudit(
                10,
                5,
                result => Debug.Log(
                    $"[TrayCollectionAudit] episode={result.episode}, group={result.group}, " +
                    $"pickup={result.pickupConfirmed}, return={result.returnConfirmed}, " +
                    $"fires={result.interactFires}, heldTrayFires={result.heldTrayFires}, " +
                    $"falsePositive={result.falsePositiveFires}, detail={result.detail}"),
                summary => Debug.Log(summary));
        }

        [MenuItem(MENU_ROOT + "리허설 배치 시작", priority = 2)]
        private static void StartRehearsal() =>
            StartRehearsalCore(v2Oracle: false, v2Vlm: false, cycles: 50, modelPickup: false);

        // 오라클 + V2 기준선 (plan_v2_track §5.3) — VLM 없이 oracle 방향을 VISUAL_HINT로 공급한다.
        // 서버는 8765(serve_xvla.py, V2 체크포인트)여야 한다.
        [MenuItem(MENU_ROOT + "리허설 스모크 10회 (V2 oracle)", priority = 3)]
        private static void StartRehearsalV2Smoke() =>
            StartRehearsalCore(v2Oracle: true, v2Vlm: false, cycles: 10, modelPickup: false);

        // 트레이 획득까지 모델에게 맡기는 변형 — 시작 위치는 배선대 앞 2~5m 랜덤(수집 분포),
        // 실패 시 대본 폴백이라 서빙 성공률은 오염되지 않고 pickupMode로 분리 집계된다.
        [MenuItem(MENU_ROOT + "리허설 스모크 10회 (V2 oracle + 모델 픽업)", priority = 4)]
        private static void StartRehearsalV2SmokePickup() =>
            StartRehearsalCore(v2Oracle: true, v2Vlm: false, cycles: 10, modelPickup: true);

        // VLM + V2 (plan §4.2 최종 목표 구성) — 서빙 힌트를 실제 VLM 방향 판정으로 공급한다.
        // 픽업은 대본 유지: 변수를 힌트 출처 하나만 바꿔야 성능 변화의 원인을 가릴 수 있다.
        // Qwen API 키(Tools > VLM > FSM 연결 설정)와 인터넷이 필요하며 토큰을 소모한다.
        [MenuItem(MENU_ROOT + "리허설 스모크 10회 (V2 VLM)", priority = 5)]
        private static void StartRehearsalV2VlmSmoke() =>
            StartRehearsalCore(v2Oracle: true, v2Vlm: true, cycles: 10, modelPickup: false);

        [MenuItem(MENU_ROOT + "V2 VLM 모델 픽업 스모크 10회", priority = 6)]
        private static void StartRehearsalV2VlmSmokePickup() =>
            StartRehearsalCore(v2Oracle: true, v2Vlm: true, cycles: 10, modelPickup: true);

        /// <summary>
        /// 리허설 배치 공통 시작 절차. cycles·modelPickup을 **매번 명시 설정**한다 — 배치·디렉터가
        /// 하네스에서 살아남으므로, 직전 실행의 값을 물려받으면 다음 측정 조건이 조용히 오염된다
        /// (평가 런처의 oracle 플래그와 같은 원칙).
        /// </summary>
        private static void StartRehearsalCore(bool v2Oracle, bool v2Vlm, int cycles, bool modelPickup)
        {
            DemoServeDirector director = AssembleDirector(v2Oracle, v2Vlm, out TeleopEvalRunner runner);
            if (director == null)
            {
                return;
            }

            if (director.IsDemoRunning)
            {
                director.StopDemo();   // F9 상시 루프와 배치가 같은 사이클을 두 번 돌면 안 된다
            }

            SetField(director, "_modelPickup", modelPickup);

            var spawner = Object.FindFirstObjectByType<ManualCustomerSpawner>(FindObjectsInactive.Include);
            GameObject harness = GameObject.Find(HARNESS_NAME);
            var batch = harness.GetComponent<DemoRehearsalBatch>()
                ?? harness.AddComponent<DemoRehearsalBatch>();
            batch.Configure(director, runner, spawner);
            SetField(batch, "_cycles", cycles);
            batch.StartBatch();
            string mode = v2Vlm ? ", V2 VLM" : (v2Oracle ? ", V2 oracle" : string.Empty);
            Debug.Log($"[DemoLauncher] 데모 리허설 배치 시작 ({cycles}회{mode}" +
                      $"{(modelPickup ? ", 모델 픽업" : "")}) — " +
                      "사이클별 결과는 콘솔, 최종 집계는 완료 시 출력됩니다.");
        }

        /// <summary>
        /// 데모 디렉터까지의 공용 조립 — 평가 배관 조립(Assemble) 재사용 + 디렉터 부착·배선.
        /// <paramref name="v2Oracle"/>가 참이면 FSM 드라이버를 배선하지 않고 디렉터를
        /// V2 힌트 모드로 켠다 (지시문 규약이 배타라 함께 두면 안 된다).
        /// <paramref name="v2Vlm"/>까지 참이면 힌트 출처를 oracle 대신 VLM 방향 판정으로 바꾼다.
        /// </summary>
        private static DemoServeDirector AssembleDirector(bool v2Oracle, bool v2Vlm, out TeleopEvalRunner runner)
        {
            runner = null;

            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[DemoLauncher] 플레이 모드에서 실행하십시오.");
                return null;
            }

            // 부트스트랩 초기화 순서가 늦거나 이전 도메인 상태가 남은 경우에도
            // 평가 런처가 오배달 판정기를 누락한 채 시작하지 않도록 보강한다.
            if (Object.FindFirstObjectByType<ServeModeWrongServeHandler>(FindObjectsInactive.Include) == null)
            {
                ServeModeBootstrap bootstrap =
                    Object.FindFirstObjectByType<ServeModeBootstrap>(FindObjectsInactive.Include);
                if (bootstrap != null)
                {
                    bootstrap.gameObject.AddComponent<ServeModeWrongServeHandler>();
                    Debug.Log("[DemoLauncher] 누락된 ServeModeWrongServeHandler를 런타임에 보강했습니다.");
                }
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

            var director = harness.GetComponent<DemoServeDirector>()
                ?? harness.AddComponent<DemoServeDirector>();

            // 지시문 규약 배선 — 하네스가 플레이 세션 동안 살아남으므로 모드는 **매번 명시 설정**한다
            // (평가 런처의 FSM/oracle 배선과 같은 원칙 — 물려받은 상태가 다음 실행을 오염시키면 안 된다).
            if (v2Oracle)
            {
                // V2 힌트 모드 — FSM 드라이버를 배선하지 않는다. 픽업 규약도 V2 평가와 동일한
                // 최근접 방식 그대로 둔다(Assemble(fsm=false)가 이미 화면 중앙 픽업을 껐고,
                // 어차피 픽업은 대본이 TryReceiveItem으로 직접 건넨다).
                SetField(director, "_fsmDriver", null);
                SetField(director, "_v2OracleHintMode", true);

                if (v2Vlm)
                {
                    // 힌트 출처 = VLM 방향 판정 (plan §4.2). 캡처·API 인프라는 FSM 클라이언트를 재사용한다.
                    var vlm = harness.GetComponent<QwenVlmFsmClient>()
                        ?? harness.AddComponent<QwenVlmFsmClient>();
                    vlm.Configure(hintCamera);
                    var v2Driver = harness.GetComponent<V2VlmHintDriver>()
                        ?? harness.AddComponent<V2VlmHintDriver>();
                    v2Driver.Configure(vlm);
                    // OCR 진단 프레임은 일회성 점검이 끝났으므로 기본 실행에서는 저장하지 않는다.
                    SetField(vlm, "_debugDumpFrames", false);
                    SetField(vlm, "_debugDumpFrameLimit", 12);
                    SetField(vlm, "_debugDumpCount", 0);
                    SetField(director, "_v2VlmDriver", v2Driver);
                    SetField(director, "_v2ModelTargetSearch", true);
                }
                else
                {
                    SetField(director, "_v2VlmDriver", null);
                    SetField(director, "_v2ModelTargetSearch", false);
                }
            }
            else
            {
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
                SetField(director, "_fsmDriver", fsmDriver);
                SetField(director, "_v2OracleHintMode", false);
                SetField(director, "_v2VlmDriver", null);
                SetField(director, "_v2ModelTargetSearch", false);
            }

            SetField(director, "_policy", policy);
            SetField(director, "_hintCamera", hintCamera);
            SetField(director, "_policyRig", policyRig);
            // 기본은 대본 픽업 — 모델 픽업은 리허설 시작 절차(StartRehearsalCore)가 명시적으로만 켠다.
            SetField(director, "_modelPickup", false);
            return director;
        }

        [MenuItem(MENU_ROOT + "정지", priority = 1)]
        private static void StopDemo()
        {
            var harness = GameObject.Find(HARNESS_NAME);
            var batch = harness != null
                ? harness.GetComponent<DemoRehearsalBatch>()
                : null;
            batch?.StopBatch();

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
