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
        [SerializeField] private int _cycles = 10;

        [Tooltip("사이클마다 소환할 손님 수 — 데모 실전 무대 구성과 동일하게 잰다.")]
        // 5→3 (2026-08-03): 5명 밀집은 스트레스 조건이었다 — 조준 혼선(오배달)의 지배 요인이
        // 손님 밀도임이 확인돼(5차 리허설), 데모 확정 수치는 실전 연출 밀도(3명)로 측정한다.
        [SerializeField] private int _customersPerCycle = 3;

        [Tooltip("트레이가 깔개에 오를 때까지 기다리는 상한(초). 평가 러너의 조리 대기 45초 + 여유.")]
        [SerializeField] private float _trayWaitTimeoutSeconds = 60f;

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
                // A/B 교차 — 짝수 사이클 = 각도 탐색, 홀수 사이클 = 단순 정면(4차 조건).
                // 같은 배치 안에서 번갈아 돌려야 시간대·서버 상태 등 외부 요인이 두 조건에 공평해진다.
                _director.ActiveAnchorStrategy = (i % 2 == 0)
                    ? DemoServeDirector.AnchorStrategy.AngleSearch
                    : DemoServeDirector.AnchorStrategy.Frontal;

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
