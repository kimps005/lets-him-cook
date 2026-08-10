using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Scripts.ServeMode.Demo
{
    /// <summary>
    /// 데모 파이프라인 리허설 배치 — <see cref="DemoServeDirector.RunOneCycle"/>를 N회 반복하고
    /// 성공률·오배달률을 집계한다. 측정 대상은 **데모 조건**(내비메시 운반 + 좌석 앞 핸드오프 + VLA 마무리)이다.
    /// 평가 러너(TeleopEvalRunner)의 배치와 다른 점: 그쪽은 배선대부터 VLA가 전 과정을 수행하는
    /// 모델 단독 시험이고, 이쪽은 실제 데모에서 보여줄 하이브리드 흐름을 시험한다.
    ///
    /// 사이클 경계 처리(홀 리셋·스폰)는 평가 배치의 검증된 절차를 그대로 쓴다 —
    /// 리셋은 러너의 ResetHall(사설)을 리플렉션으로 재사용한다(프로젝트의 private 접근 관례).
    /// </summary>
    [DisallowMultipleComponent]
    public class DemoRehearsalBatch : MonoBehaviour
    {
        // 10 → 50 (2026-08-06): 재시도 구조 개선(6초×6창) 검증 측정.
        // 50 → 10 (2026-08-07): VLM(Qwen/DashScope) 조건 첫 측정. VLM은 0.75초 주기로 과금 호출을
        // 하므로 50판이면 800~2400회에 달한다 — 무료 토큰 한도에서 배치가 중간에 끊기면 그때까지
        // 쓴 토큰이 통째로 낭비된다. 10판으로 실제 소진 속도를 먼저 재고 판수를 정한다.
        // 중간에 죽어도 사이클별 결과는 콘솔 로그에 남으므로 집계는 가능하다
        // (JSON 리포트만 배치 완료 시점에 저장된다).
        // 30 → 15 (2026-08-07): 무료 토큰 잔량에 맞춘다. 실측 소모가 사이클당 약 31K인데 남은
        // 잔량이 495K라 16판이 한계다. 30판으로 두면 중간에 토큰이 끊겨 ① JSON 리포트가 저장되지
        // 않고(완주 시점에만 저장) ② 끊긴 뒤 판들은 VLM이 죽은 채 돌아 무효 데이터가 섞인다.
        // **완주하는 15판이 끊기는 30판보다 낫다.**
        // 15 → 5 (2026-08-10): 탐색 실측 스모크. 조건이 바뀌었으므로 앞선 15판과 합산 불가.
        // 5 → 15 (2026-08-10): 탐색을 끄고 발표용 구성이 확정됐으므로 본배치 판수로 되돌린다.
        // 15 → 50 (2026-08-10): 발표용 확정 수치. 근거 셋 —
        //   ① 팀 기준이 "조건 비교는 조건당 50판 이상"(HANDOFF 5절)
        //   ② 비교 대상 오라클이 46/50이라 같은 n으로 맞춰야 비교가 대칭이 된다
        //   ③ 8/06에 50판 배치를 완주한 전례가 있다(demo_rehearsal_50회_20260806_201439.json)
        // n=15는 80% 기준 신뢰구간 폭이 38%p로 너무 넓다(50판이면 22%p).
        //
        // 50 유지 (2026-08-10, 사용자 결정): 무료 토큰 잔량은 479.54K이고 사이클당 약 31K이므로
        // **15판 안팎에서 소진된다.** 그 뒤 판들은 VLM이 죽은 채 돌아 무효이고, 완주하지 못하므로
        // JSON 리포트도 저장되지 않는다. 다만 사이클별 결과는 콘솔 로그에 남으므로,
        // **토큰 소진 시점을 로그에서 찾아 그 앞 구간만 수동 집계**한다.
        [SerializeField] private int _cycles = 50;

        [Tooltip("사이클마다 소환할 손님 수 — 데모 실전 무대 구성과 동일하게 잰다.")]
        // 5→3 (2026-08-03): 5명 밀집은 스트레스 조건이었다 — 조준 혼선(오배달)의 지배 요인이
        // 손님 밀도임이 확인돼(5차 리허설), 데모 확정 수치는 실전 연출 밀도(3명)로 측정한다.
        [SerializeField] private int _customersPerCycle = 3;

        [Tooltip("트레이가 깔개에 오를 때까지 기다리는 상한(초). 평가 러너의 조리 대기 45초 + 여유.")]
        [SerializeField] private float _trayWaitTimeoutSeconds = 60f;

        [Tooltip("모든 사이클에 쓸 앵커 전략 (교차 끄기 상태에서 적용).")]
        [SerializeField] private DemoServeDirector.AnchorStrategy _fixedStrategy =
            DemoServeDirector.AnchorStrategy.Frontal;

        [Tooltip("켜면 한 배치 안에서 두 전략을 번갈아 쓴다 (A/B 비교용). 끄면 _fixedStrategy 단일 조건.")]
        [SerializeField] private bool _alternateStrategies;

        private DemoServeDirector _director;
        private TeleopEvalRunner _runner;
        private ManualCustomerSpawner _spawner;
        private Coroutine _run;

        public bool IsRunning => _run != null;

        public void Configure(DemoServeDirector director, TeleopEvalRunner runner, ManualCustomerSpawner spawner)
        {
            _director = director;
            _runner = runner;
            _spawner = spawner;
        }

        public void StartBatch()
        {
            if (IsRunning)
            {
                Debug.LogWarning("[DemoRehearsal] 이미 배치가 돌고 있습니다.");
                return;
            }
            if (_director == null || _runner == null || _spawner == null)
            {
                Debug.LogError("[DemoRehearsal] Configure가 먼저 호출돼야 합니다.");
                return;
            }
            // 디렉터의 배선 검증 + NavMesh 베이크 — 이것 없이 사이클에 들어가면 널 참조로 죽는다(실측).
            if (!_director.EnsureReady())
            {
                return;
            }
            _run = StartCoroutine(Run());
        }

        public void StopBatch()
        {
            if (_run != null)
            {
                StopCoroutine(_run);
                _run = null;
            }
        }

        private IEnumerator Run()
        {
            var results = new List<DemoServeDirector.DemoCycleResult>();
            float batchStarted = Time.realtimeSinceStartup;

            for (int i = 0; i < _cycles; i++)
            {
                // 앵커 전략 — 기본은 단일 조건(_fixedStrategy)이다.
                //
                // A/B 교차(짝수=각도 탐색, 홀수=정면)는 두 전략을 공평하게 비교하려고 넣었던 것인데,
                // 그 상태로는 배치 수치가 두 조건의 **평균**이라 단일 조건 성적을 알 수 없다
                // (2026-08-06 실측: Frontal 16/20=80%, AngleSearch 12/20=60% → 배치는 늘 7/10).
                // 비교가 끝났으므로 기본을 단일 조건으로 되돌리고, 교차는 스위치로만 남긴다.
                _director.ActiveAnchorStrategy = _alternateStrategies
                    ? ((i % 2 == 0)
                        ? DemoServeDirector.AnchorStrategy.AngleSearch
                        : DemoServeDirector.AnchorStrategy.Frontal)
                    : _fixedStrategy;

                // 홀을 사이클 시작 상태로 — 잔여 손님·트레이·시각(개점) 정리. 러너의 검증된 절차 재사용.
                ServeModeReflection.Invoke(_runner, "ResetHall");
                yield return null;   // 리셋 이벤트(despawn 등)가 한 프레임 소화되도록

                for (int c = 0; c < _customersPerCycle; c++)
                {
                    _spawner.SpawnCustomer();
                }

                var result = new DemoServeDirector.DemoCycleResult { detail = "no_result" };
                yield return _director.RunOneCycle(_trayWaitTimeoutSeconds, r => result = r);
                results.Add(result);

                Debug.Log($"[DemoRehearsal] {i + 1}/{_cycles}: " +
                          $"{(result.served ? "✅ 성공" : "❌ 실패")} " +
                          $"[{result.anchorStrategy}] " +
                          $"(#{result.targetOrderNumber}, {result.detail}, {result.elapsedSeconds:F0}초)");

                // 이동 실패는 대부분 문틀 끼임 — 리그를 시작점으로 복구해 남은 판의 연쇄 실패를 막는다
                // (2026-08-05 실측: 낀 몸이 안 풀려 배치 후반 4판이 전부 mat_navigate_failed).
                if (result.detail != null && result.detail.Contains("navigate_failed"))
                {
                    _director.RecoverActorToHome();
                }
            }

            // ── 집계 ──
            int served = 0, wrongServe = 0;
            var detailCounts = new Dictionary<string, int>();
            foreach (var r in results)
            {
                if (r.served) served++;
                if (r.wrongServe) wrongServe++;
                detailCounts.TryGetValue(r.detail, out int n);
                detailCounts[r.detail] = n + 1;
            }

            // A/B 전략별 집계 — 이 배치의 목적은 총점이 아니라 두 전략의 분리 비교다.
            var byStrategy = new Dictionary<string, (int served, int total)>();
            foreach (var r in results)
            {
                string key = string.IsNullOrEmpty(r.anchorStrategy) ? "unknown" : r.anchorStrategy;
                byStrategy.TryGetValue(key, out (int served, int total) tally);
                byStrategy[key] = (tally.served + (r.served ? 1 : 0), tally.total + 1);
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[DemoRehearsal] ===== 배치 완료 ({_cycles}회, {(Time.realtimeSinceStartup - batchStarted) / 60f:F1}분) =====");
            sb.AppendLine($"서빙 성공: {served}/{_cycles} | 오배달: {wrongServe}/{_cycles}");

            // 픽업은 서빙과 **별도 지표**다 — 모델 픽업이 실패해도 대본 폴백으로 사이클이 이어지므로
            // 서빙 성공률에 섞이지 않는다. 모델에게 픽업을 맡긴 판만 분모로 센다.
            int pickupModel = 0, pickupFallback = 0;
            foreach (var r in results)
            {
                if (r.pickupMode == "model") pickupModel++;
                else if (r.pickupMode == "fallback") pickupFallback++;
            }
            if (pickupModel + pickupFallback > 0)
            {
                sb.AppendLine($"모델 픽업: {pickupModel}/{pickupModel + pickupFallback}");
            }

            // 배선대 번호 판독(PRD §2.1)도 서빙과 별도 지표다 — 오독해도 게임 값으로 폴백해
            // 사이클이 이어지므로 서빙 성공률에 섞이지 않는다. "AI가 몇 %를 스스로 읽었는가"를
            // 그대로 보고하려고 판독 시도가 있었던 판만 분모로 센다.
            int readMatched = 0, readAttempted = 0, readFailed = 0;
            foreach (var r in results)
            {
                if (r.vlmReadAttempts <= 0) continue;
                readAttempted++;
                if (r.vlmReadMatched) readMatched++;
                else if (r.vlmReadOrderNumber == 0) readFailed++;
            }
            if (readAttempted > 0)
            {
                // 오독(번호는 읽었으나 틀림)과 미판독(아예 못 읽음)은 성격이 다르므로 나눠 적는다.
                int misread = readAttempted - readMatched - readFailed;
                sb.AppendLine($"배선대 판독: {readMatched}/{readAttempted} " +
                              $"(미판독 {readFailed}, 오독 {misread})");
            }

            // ④ 타깃 탐색도 별도 지표다. "못 찾음"과 "엉뚱한 손님을 잠금"은 원인이 달라
            // (전자는 탐색·판독 실패, 후자는 배지 오판) 한 숫자로 묶으면 진단이 불가능해진다.
            int lockedCount = 0, lockCorrect = 0;
            foreach (var r in results)
            {
                if (r.targetLocked) lockedCount++;
                if (r.targetLockCorrect) lockCorrect++;
            }
            int searchFailed = results.Count - lockedCount;
            if (lockedCount > 0 || searchFailed > 0)
            {
                sb.AppendLine($"타깃 탐색: 잠금 {lockedCount}/{results.Count} " +
                              $"(정확 {lockCorrect}, 오잠금 {lockedCount - lockCorrect}, 미발견 {searchFailed})");
            }
            foreach (var kv in byStrategy)
            {
                sb.AppendLine($"  전략 {kv.Key}: 성공 {kv.Value.served}/{kv.Value.total}");
            }
            foreach (var kv in detailCounts)
            {
                sb.AppendLine($"  {kv.Key}: {kv.Value}회");
            }

            string path = Path.Combine(
                Application.persistentDataPath,
                $"demo_rehearsal_{_cycles}회_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            File.WriteAllText(path, JsonUtility.ToJson(new ResultList { results = results }, prettyPrint: true));
            sb.AppendLine($"리포트: {path}");

            Debug.Log(sb.ToString());
            _run = null;
        }

        /// <summary>JsonUtility는 최상위 배열을 못 다루므로 리스트를 감싼다.</summary>
        [Serializable]
        private struct ResultList
        {
            public List<DemoServeDirector.DemoCycleResult> results;
        }
    }
}
