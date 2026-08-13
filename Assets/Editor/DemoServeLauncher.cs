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
            StartRehearsalBatch(50);
        }

        // 신설(2026-08-12): 종전 스모크는 인스펙터에서 _cycles를 손으로 바꿔 돌렸다 — 재현이
        // 안 되고 되돌리기를 잊으면 본배치가 10판으로 돈다. 판수를 메뉴가 명시적으로 설정한다.
        [MenuItem(MENU_ROOT + "리허설 스모크 10회 시작", priority = 2)]
        private static void StartRehearsalSmoke()
        {
            StartRehearsalBatch(10);
        }

        // 신설(2026-08-12): "일치해서 줬다"와 "정면이라 줬다"를 가르는 판별 실험.
        // 홀수 판은 일치(대조군), 짝수 판은 데코이 정면(실험군) — 5:5. 판정은
        // 실험군의 '주문과 다른 음식이 왔다' 로그(데코이 발화) 유무로 한다.
        [MenuItem(MENU_ROOT + "판별 교차 실험 10회 시작", priority = 2)]
        private static void StartBadgeCrossCheck()
        {
            StartRehearsalBatch(10, badgeCrossCheck: true);
        }

        // 신설(2026-08-12): 전 판 불일치 속행판 — 대조군(일치)은 같은 날의 VLA 단독 스모크
        // 7/10이 대신한다. 부대 단계를 줄여 시간을 아낀다: 모델 픽업 off(대본이 즉시 들려줌),
        // 배선대 판독 생략(게임 값 사용 — Qwen 불필요). 손님 스폰·조리는 배지·트레이의
        // 전제라 뺄 수 없다.
        [MenuItem(MENU_ROOT + "판별 불일치 10회 시작 (속행)", priority = 2)]
        private static void StartBadgeMismatchOnly()
        {
            StartRehearsalBatch(10, badgeCrossCheck: true, mismatchOnly: true);
        }

        private static void StartRehearsalBatch(
            int cycles, bool badgeCrossCheck = false, bool mismatchOnly = false)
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
            // 항상 명시 설정 — 직전 실행(스모크 등)이 남긴 값이 다음 배치로 새지 않게 한다.
            SetField(batch, "_cycles", cycles);
            // 교차 실험 상태·홀짝 카운터도 매 배치 명시 리셋 — 이전 배치의 패리티가 새지 않게 한다.
            SetField(director, "_badgeCrossCheck", badgeCrossCheck);
            SetField(director, "_crossCheckMismatchOnly", mismatchOnly);
            SetField(director, "_crossCheckCycleIndex", 0);
            // 속행 여부도 항상 명시 설정 — 같은 플레이 세션에서 메뉴를 바꿔 눌러도 잔여값이 없다.
            SetField(director, "_modelPickup", !mismatchOnly);
            if (mismatchOnly)
            {
                SetField(director, "_vlm", (QwenVlmFsmClient)null);   // 배선대 판독 생략(게임 값 사용)
            }
            batch.Configure(director, runner, spawner);
            batch.StartBatch();
            string mode = mismatchOnly ? ", 판별 불일치 전판 (속행)"
                : badgeCrossCheck ? ", 판별 교차 실험 5:5" : "";
            Debug.Log($"[DemoLauncher] 데모 리허설 배치 시작 ({cycles}회{mode}) — " +
                      "사이클별 결과는 콘솔, 최종 집계는 완료 시 출력됩니다.");
        }

        [MenuItem(MENU_ROOT + "수거 스모크 10회 시작", priority = 3)]
        private static void StartCollectionSmoke()
        {
            StartCollectionSmoke(mixed: false);
        }

        // 신설(2026-08-12): 수거 판별 스모크 — 홀수 판은 정상(빈 트레이 배치 후 수거),
        // 짝수 판은 음성(빈 트레이가 없는 테이블 앞 조사). "빈 트레이가 보일 때만
        // 상호작용하는가"를 5:5로 가른다. 판정: 정상 판=success, 음성 판=correct_reject
        // (제한 시간 동안 VLM 오확정·VLA 발화·픽업이 전부 없어야 한다).
        [MenuItem(MENU_ROOT + "수거 판별 스모크 10회 시작 (정상5·음성5)", priority = 3)]
        private static void StartCollectionDiscriminationSmoke()
        {
            StartCollectionSmoke(mixed: true);
        }

        private static void StartCollectionSmoke(bool mixed)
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
            if (mixed)
            {
                smoke.StartMixedSmoke(director, bootstrap, 10);
                Debug.Log("[DemoLauncher] 트레이 수거 판별 스모크 10회 시작 (정상5·음성5) — " +
                          "회차별 결과를 콘솔에 출력합니다.");
            }
            else
            {
                smoke.StartSmoke(director, bootstrap, 10);
                Debug.Log("[DemoLauncher] 트레이 수거 스모크 10회 시작 — 회차별 결과를 콘솔에 출력합니다.");
            }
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

            // ── ⑥ 배지 확인 주체 실험 (2026-08-12 — 이 브랜치 한정) ──
            //
            // VLM-FSM 게이트를 배제하고 지시문을 SERVE+TARGET_CONFIRMED로 고정한다.
            // VLA가 관측 화면만으로 옳은 손님을 골라 발화하는지 측정한다 — 서빙 성공은
            // 게임의 번호 일치 검사를 통과했다는 뜻이고, 판별력은 오배달 시도율로 읽는다.
            // 배선대 판독(①, 위의 _vlm)은 그대로 VLM이다. 되돌릴 때는 이 블록만 지운다.
            // 비교 기준선: 아래 회전 실험(yaw 90°/s)도 함께 주입되므로 **같은 조건의
            // 34/50(68%)**이 짝이다 (회전 180 기준선은 35/50=70%).
            SetField(director, "_vlaBadgeConfirm", true);
            Debug.Log("[DemoLauncher] ⑥ 배지 확인 = VLA 단독 주입 — 지시문 SERVE+CONFIRMED 고정, " +
                      "VLM 게이트·확정 대기 배제 (짝 기준선: 회전 90 + VLM 게이트 68%).");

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
