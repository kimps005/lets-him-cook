using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 평가 배치 (vla_spec §5.4.2 Phase 2) — 예약 시드로 롤아웃을 반복하고 게이트를 집계한다.
    /// 판정 자체는 <see cref="TeleopEvalRunner"/>가 하고, 이 클래스는 **반복·집계·기록**만 맡는다.
    /// </summary>
    public class TeleopEvalBatch : MonoBehaviour
    {
        /// <summary>
        /// §5.1 평가 전용 예약 시드의 시작값. 녹화분 367편의 `randomSeed`(전 int 범위 난수)와
        /// 겹치지 않음을 착수 전 확인했다. 연속 블록으로 두는 이유는 재현·공유가 쉽기 때문이다.
        /// </summary>
        public const int RESERVED_SEED_BASE = 900_000;

        [SerializeField] private TeleopEvalRunner _runner;

        [Tooltip("롤아웃 횟수. §5.1 게이트는 n >= 100을 요구한다(스모크는 10 권장).")]
        [SerializeField] private int _rolloutCount = 10;

        [Tooltip("결과 JSON 저장 경로. 비우면 persistentDataPath에 저장한다.")]
        [SerializeField] private string _outputPath = string.Empty;

        [Tooltip("롤아웃 하나의 벽시계 상한(초). 러너 내부 대기(주문 20 + 조리 45 + 타임아웃 60)의 합에 여유를 둔다.")]
        [SerializeField] private float _rolloutWallClockCapSeconds = 180f;

        private readonly List<TeleopEvalResult> _results = new List<TeleopEvalResult>();
        private Coroutine _activeRollout;
        private float _batchStartedRealtime;

        public bool IsRunning { get; private set; }
        public int CompletedCount => _results.Count;
        public string LastReportPath { get; private set; } = string.Empty;

        public void Configure(TeleopEvalRunner runner, int rolloutCount, string outputPath)
        {
            _runner = runner;
            _rolloutCount = Mathf.Max(1, rolloutCount);
            _outputPath = outputPath;
        }

        public Coroutine StartBatch()
        {
            return StartCoroutine(RunBatch());
        }

        public void StopBatch(string reason = "stopped_by_user")
        {
            if (!IsRunning)
            {
                return;
            }
            if (_activeRollout != null)
            {
                StopCoroutine(_activeRollout);
                _activeRollout = null;
            }
            _runner?.AbortRollout();
            StopAllCoroutines();
            IsRunning = false;
            WriteReport(Mathf.Max(0f,
                Time.realtimeSinceStartup - _batchStartedRealtime));
            Debug.LogWarning(
                $"[EvalBatch] stopped: reason={reason}, completed={_results.Count}/{_rolloutCount}",
                this);
        }

        /// <summary>예약 시드를 순서대로 돌리며 결과를 모은다.</summary>
        public IEnumerator RunBatch()
        {
            if (_runner == null)
            {
                Debug.LogError("[EvalBatch] TeleopEvalRunner가 연결되지 않았습니다.");
                yield break;
            }

            IsRunning = true;
            _results.Clear();
            _batchStartedRealtime = Time.realtimeSinceStartup;
            Debug.Log($"[EvalBatch] 시작 — {_rolloutCount}회, 시드 {RESERVED_SEED_BASE} ~ {RESERVED_SEED_BASE + _rolloutCount - 1}");

            for (int i = 0; i < _rolloutCount; i++)
            {
                int seed = RESERVED_SEED_BASE + i;
                TeleopEvalResult captured = default;
                bool done = false;

                // 롤아웃을 **자식 코루틴으로 분리**한다. `yield return 내부열거자`로 실행하면
                // 롤아웃의 예외가 배치 코루틴까지 함께 죽여 남은 시드가 통째로 사라지고 리포트도
                // 생성되지 않는다(2026-07-30 A/B 시도에서 22분간 정지 후 리포트 없음).
                // 분리하면 예외는 자식만 끝내고, 아래 벽시계 상한이 배치를 계속 진행시킨다.
                _activeRollout = StartCoroutine(
                    _runner.RunRollout(seed, r => { captured = r; done = true; }));

                // 벽시계 상한 — 러너 내부의 모든 대기(주문·조리·타임아웃)의 합에 여유를 더한 값이다.
                // `Time.time` 기반 판정이 어떤 이유로든 걸리지 않을 때의 최후 방어선이다.
                float deadline = Time.realtimeSinceStartup + _rolloutWallClockCapSeconds;
                while (!done && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                if (!done)
                {
                    StopCoroutine(_activeRollout);
                    _runner.AbortRollout();   // 추론을 확실히 정지시켜 다음 롤아웃이 오염되지 않게 한다
                    captured = new TeleopEvalResult
                    {
                        seed = seed,
                        terminationReason = "watchdog",
                        detail = $"롤아웃이 벽시계 상한 {_rolloutWallClockCapSeconds:F0}초를 넘겨 강제 종료했습니다.",
                        minDistanceMeters = float.PositiveInfinity,
                        minDistanceToServingMat = float.PositiveInfinity,
                        firstHoldSeconds = -1f,
                        targetTrayHoldSeconds = -1f,
                        minFireDistanceMeters = -1f
                    };
                    Debug.LogError($"[EvalBatch] seed={seed} {captured.detail}");
                }

                _activeRollout = null;

                _results.Add(captured);
                Debug.Log(
                    $"[EvalBatch] {i + 1}/{_rolloutCount} seed={seed} " +
                    $"타깃={captured.targetOrderNumber}({captured.targetSeatId}) " +
                    $"도달={(captured.reached ? "O" : "X")} 서빙={(captured.served ? "O" : "X")} " +
                    $"최소거리={FormatDistance(captured.minDistanceMeters)} " +
                    // "트레이"가 아니라 "아이템"으로 적는다 — everHeldItem은 종류를 가리지 않는다.
                    $"아이템={(captured.everHeldItem ? $"O({captured.firstHoldSeconds:F1}s,{captured.firstHeldItemName})" : "X")} " +
                    $"타깃트레이={(captured.everHeldTargetTray ? $"O({captured.targetTrayHoldSeconds:F1}s)" : "X")} " +
                    $"배선대최근접={FormatDistance(captured.minDistanceToServingMat)} " +
                    $"상호작용={captured.interactFires}회(타깃트레이보유 {captured.firesHoldingTargetTray}회) " +
                    $"발화최근접={FormatDistance(captured.minFireDistanceMeters)} " +
                    $"조리대기={captured.cookWaitSeconds:F1}s " +
                    $"{captured.elapsedSeconds:F1}s [{captured.terminationReason}]" +
                    (string.IsNullOrEmpty(captured.detail) ? string.Empty : $" — {captured.detail}") +
                    (string.IsNullOrEmpty(captured.hintStats) ? string.Empty : $"\n    힌트: {captured.hintStats}") +
                    (string.IsNullOrEmpty(captured.fireLog) ? string.Empty : $"\n    발화: {captured.fireLog}"));

                // 다음 롤아웃 전에 한 프레임 쉬어 종료 처리(추론 정지·이벤트 해제)가 반영되게 한다.
                yield return null;
            }

            IsRunning = false;
            WriteReport(Time.realtimeSinceStartup - _batchStartedRealtime);
        }

        // ──────────────────────────────────────────
        // 집계
        // ──────────────────────────────────────────

        /// <summary>
        /// Wilson 점수 구간 (95%). 표본이 작거나 비율이 0·1에 붙을 때
        /// 정규근사(Wald)는 구간이 [0,1]을 벗어나거나 폭이 0이 되어 못 쓴다.
        /// </summary>
        public static (double low, double high) WilsonInterval(int successes, int total, double z = 1.96)
        {
            if (total <= 0)
            {
                return (0.0, 0.0);
            }

            double p = (double)successes / total;
            double z2 = z * z;
            double denominator = 1.0 + z2 / total;
            double center = p + z2 / (2.0 * total);
            double margin = z * Math.Sqrt(p * (1.0 - p) / total + z2 / (4.0 * total * total));
            return (Math.Max(0.0, (center - margin) / denominator),
                    Math.Min(1.0, (center + margin) / denominator));
        }

        private void WriteReport(float wallSeconds)
        {
            int n = _results.Count;
            int reached = 0, served = 0, wrongServe = 0, heldItem = 0, heldTargetTray = 0, anyInteract = 0;
            var reasons = new Dictionary<string, int>();
            float distanceSum = 0f;
            int distanceCount = 0;

            foreach (TeleopEvalResult r in _results)
            {
                if (r.reached) reached++;
                if (r.served) served++;
                if (r.wrongServe) wrongServe++;
                if (r.everHeldItem) heldItem++;
                if (r.everHeldTargetTray) heldTargetTray++;
                if (r.interactFires > 0) anyInteract++;

                string reason = string.IsNullOrEmpty(r.terminationReason) ? "unknown" : r.terminationReason;
                reasons[reason] = reasons.TryGetValue(reason, out int c) ? c + 1 : 1;

                if (!float.IsInfinity(r.minDistanceMeters))
                {
                    distanceSum += r.minDistanceMeters;
                    distanceCount++;
                }
            }

            (double reachLow, double reachHigh) = WilsonInterval(reached, n);
            (double serveLow, double serveHigh) = WilsonInterval(served, n);

            var log = new StringBuilder();
            log.AppendLine($"[EvalBatch] 완료 — {n}회 / {wallSeconds / 60f:F1}분");
            log.AppendLine($"  도달률(1.2m)  {reached}/{n} = {Ratio(reached, n):P1}  95% CI [{reachLow:P1}, {reachHigh:P1}]");
            log.AppendLine($"  서빙 성공률   {served}/{n} = {Ratio(served, n):P1}  95% CI [{serveLow:P1}, {serveHigh:P1}]");
            log.AppendLine($"  오배달        {wrongServe}/{n}");
            log.AppendLine($"  평균 최소거리 {(distanceCount > 0 ? (distanceSum / distanceCount).ToString("F2") : "-")}m");
            // 획득 단계를 두 줄로 나눠 적는다 — 아이템은 집었는데 타깃 트레이가 아닌 경우가
            // "손은 찼지만 서빙은 구조적으로 불가능"한 상태이고, 한 줄로 합치면 그것이 가려진다.
            log.AppendLine($"  아이템 획득   {heldItem}/{n}      타깃 트레이 획득 {heldTargetTray}/{n}");
            log.AppendLine($"  상호작용 시도 {anyInteract}/{n}      " +
                           $"타깃 트레이 보유 발화 {_results.FindAll(r => r.firesHoldingTargetTray > 0).Count}/{n}");
            foreach (KeyValuePair<string, int> kv in reasons)
            {
                log.AppendLine($"  종료사유 {kv.Key}: {kv.Value}");
            }
            Debug.Log(log.ToString());

            string path = string.IsNullOrEmpty(_outputPath)
                ? Path.Combine(Application.persistentDataPath, $"teleop_eval_{DateTime.Now:yyyyMMdd_HHmmss}.json")
                : _outputPath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, BuildJson(n, reached, served, wrongServe, reachLow, reachHigh,
                    serveLow, serveHigh, wallSeconds, reasons), Encoding.UTF8);
                LastReportPath = path;
                Debug.Log($"[EvalBatch] 리포트 저장: {path}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[EvalBatch] 리포트 저장 실패: {e.Message}");
            }
        }

        private string BuildJson(int n, int reached, int served, int wrongServe,
            double reachLow, double reachHigh, double serveLow, double serveHigh,
            float wallSeconds, Dictionary<string, int> reasons)
        {
            // JsonUtility는 Dictionary와 구조체 배열 혼합을 다루지 못해 직접 조립한다.
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"generatedAt\": \"{DateTime.Now:yyyy-MM-ddTHH:mm:ss}\",");
            sb.AppendLine($"  \"rollouts\": {n},");
            sb.AppendLine($"  \"seedBase\": {RESERVED_SEED_BASE},");
            sb.AppendLine($"  \"wallSeconds\": {wallSeconds.ToString("F1", CultureInfo.InvariantCulture)},");
            sb.AppendLine("  \"gates\": {");
            sb.AppendLine($"    \"reachRate\": {Num(Ratio(reached, n))}, \"reachCI\": [{Num(reachLow)}, {Num(reachHigh)}],");
            sb.AppendLine($"    \"serveRate\": {Num(Ratio(served, n))}, \"serveCI\": [{Num(serveLow)}, {Num(serveHigh)}],");
            sb.AppendLine($"    \"wrongServeRate\": {Num(Ratio(wrongServe, n))}");
            sb.AppendLine("  },");

            sb.AppendLine("  \"terminationReasons\": {");
            int idx = 0;
            foreach (KeyValuePair<string, int> kv in reasons)
            {
                sb.AppendLine($"    \"{kv.Key}\": {kv.Value}{(++idx < reasons.Count ? "," : string.Empty)}");
            }
            sb.AppendLine("  },");

            sb.AppendLine("  \"results\": [");
            for (int i = 0; i < _results.Count; i++)
            {
                TeleopEvalResult r = _results[i];
                string distance = float.IsInfinity(r.minDistanceMeters) ? "null" : Num(r.minDistanceMeters);
                sb.Append($"    {{\"seed\": {r.seed}, \"order\": {r.targetOrderNumber}, ");
                sb.Append($"\"seat\": \"{r.targetSeatId}\", \"reached\": {Bool(r.reached)}, ");
                sb.Append($"\"served\": {Bool(r.served)}, \"wrongServe\": {Bool(r.wrongServe)}, ");
                sb.Append($"\"minDistance\": {distance}, \"seconds\": {Num(r.elapsedSeconds)}, ");
                // `heldItem`은 종류 무관, `heldTargetTray`가 서빙 가능 여부를 답하는 필드다.
                sb.Append($"\"heldItem\": {Bool(r.everHeldItem)}, \"firstHoldSeconds\": {Num(r.firstHoldSeconds)}, ");
                sb.Append($"\"firstHeldItemName\": \"{Escape(r.firstHeldItemName)}\", ");
                sb.Append($"\"heldTargetTray\": {Bool(r.everHeldTargetTray)}, ");
                sb.Append($"\"targetTrayHoldSeconds\": {Num(r.targetTrayHoldSeconds)}, ");
                string matDistance = float.IsInfinity(r.minDistanceToServingMat) ? "null" : Num(r.minDistanceToServingMat);
                sb.Append($"\"minDistanceToMat\": {matDistance}, \"interactFires\": {r.interactFires}, ");
                sb.Append($"\"interactionRecoveryAttempts\": {r.interactionRecoveryAttempts}, ");
                sb.Append($"\"interactionRecoverySuccesses\": {r.interactionRecoverySuccesses}, ");
                sb.Append($"\"cookWaitSeconds\": {Num(r.cookWaitSeconds)}, ");
                // 발화 시점 스냅샷 — minDistance(전체 최소)와 달리 "누른 순간"의 상태다.
                sb.Append($"\"firesHoldingTargetTray\": {r.firesHoldingTargetTray}, ");
                string fireDistance = r.minFireDistanceMeters < 0f ? "null" : Num(r.minFireDistanceMeters);
                sb.Append($"\"minFireDistance\": {fireDistance}, ");
                sb.Append($"\"fireLog\": \"{Escape(r.fireLog)}\", ");
                sb.Append($"\"hintStats\": \"{Escape(r.hintStats)}\", ");
                sb.Append($"\"reason\": \"{r.terminationReason}\", \"detail\": \"{Escape(r.detail)}\"}}");
                sb.AppendLine(i < _results.Count - 1 ? "," : string.Empty);
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static double Ratio(int part, int total) => total > 0 ? (double)part / total : 0.0;
        private static string Num(double v) => v.ToString("F4", CultureInfo.InvariantCulture);
        private static string Bool(bool v) => v ? "true" : "false";

        /// <summary>
        /// JSON 문자열 값으로 안전하게 넣는다 — `detail`은 사람이 쓴 한글 문장이라 따옴표·역슬래시·
        /// 개행이 섞일 수 있고, 그대로 붙이면 리포트 전체가 파싱 불가가 된다(직접 조립 JSON이므로 필수).
        /// </summary>
        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", string.Empty)
                .Replace("\n", " ")
                .Replace("\t", " ");
        }
        private static string FormatDistance(float d) => float.IsInfinity(d) ? "-" : $"{d:F2}m";
    }
}
