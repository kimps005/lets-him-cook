using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace AITest
{
    /// <summary>서빙+수거 폐루프 평가를 반복하고 매 회 결과를 JSON으로 영속화한다.</summary>
    [DisallowMultipleComponent]
    public sealed class VlaServeCollectEvalBatch : MonoBehaviour
    {
        public const int DEFAULT_SEED_BASE = 910_000;

        [SerializeField] private VlaServeCollectEvalRunner _runner;
        [SerializeField] private float _rolloutWallClockCapSeconds = 240f;

        private readonly List<VlaServeCollectEvalResult> _results =
            new List<VlaServeCollectEvalResult>();

        private int _rolloutCount = 30;
        private int _requiredSuccesses = 20;
        private int _seedBase = DEFAULT_SEED_BASE;
        private int _maxBatches = 1;

        // 이전 배치들의 누적 — 현재 배치분은 CompletedCount/SuccessCount로 따로 센다.
        private int _priorBatchRollouts;
        private int _priorBatchSuccesses;
        private string _outputDirectory = string.Empty;
        private string _evaluationMode = "serve_unavailable_collect_unavailable";
        private bool _collectionOnly;
        private bool _oracleCollectHint;

        public bool IsRunning { get; private set; }
        public int BatchIndex { get; private set; }
        public int CompletedCount { get; private set; }
        public int SuccessCount { get; private set; }
        public string LastReportPath { get; private set; } = string.Empty;
        public string StatusMessage { get; private set; } = "평가: 대기";

        public void Configure(
            VlaServeCollectEvalRunner runner,
            int rolloutCount,
            int requiredSuccesses,
            string outputDirectory,
            int seedBase = DEFAULT_SEED_BASE,
            int maxBatches = 1,
            string evaluationMode = "serve_unavailable_collect_unavailable",
            bool collectionOnly = false,
            bool oracleCollectHint = false)
        {
            _runner = runner;
            _rolloutCount = Mathf.Max(1, rolloutCount);
            _requiredSuccesses = Mathf.Clamp(requiredSuccesses, 1, _rolloutCount);
            _outputDirectory = outputDirectory;
            _seedBase = seedBase;
            _maxBatches = maxBatches;
            _evaluationMode = string.IsNullOrWhiteSpace(evaluationMode)
                ? "unspecified"
                : evaluationMode;
            _collectionOnly = collectionOnly;
            _oracleCollectHint = oracleCollectHint;
        }

        public Coroutine StartBatch()
        {
            if (IsRunning)
            {
                Debug.LogWarning("[VlaEval] 이미 평가가 진행 중입니다.");
                return null;
            }
            return StartCoroutine(RunUntilGate());
        }

        public void StopBatch()
        {
            if (!IsRunning)
            {
                return;
            }
            StopAllCoroutines();
            _runner?.AbortRollout();
            IsRunning = false;
            StatusMessage = $"평가: 사용자 중지 ({SuccessCount}/{CompletedCount})";
            WriteReport(false, "stopped_by_user");
        }

        private IEnumerator RunUntilGate()
        {
            if (_runner == null)
            {
                Debug.LogError("[VlaEval] VlaServeCollectEvalRunner가 연결되지 않았습니다.");
                yield break;
            }

            IsRunning = true;
            BatchIndex = 0;
            _priorBatchRollouts = 0;
            _priorBatchSuccesses = 0;
            bool gatePassed = false;

            while (!gatePassed && (_maxBatches <= 0 || BatchIndex < _maxBatches))
            {
                BatchIndex++;
                CompletedCount = 0;
                SuccessCount = 0;
                _results.Clear();
                float batchStarted = Time.realtimeSinceStartup;
                int batchSeedBase = _seedBase + (BatchIndex - 1) * _rolloutCount;
                LastReportPath = BuildReportPath(BatchIndex);

                Debug.Log(
                    $"[VlaEval] 배치 {BatchIndex} 시작 — {_rolloutCount}회, " +
                    $"통과 기준 {_requiredSuccesses}/{_rolloutCount}, " +
                    $"시드 {batchSeedBase}~{batchSeedBase + _rolloutCount - 1}");

                for (int index = 0; index < _rolloutCount; index++)
                {
                    int seed = batchSeedBase + index;
                    VlaServeCollectEvalResult captured = default;
                    bool done = false;
                    IEnumerator rolloutRoutine = _collectionOnly
                        ? _runner.RunCollectOnlyRollout(seed, _oracleCollectHint, value =>
                        {
                            captured = value;
                            done = true;
                        })
                        : _runner.RunRollout(seed, value =>
                        {
                            captured = value;
                            done = true;
                        });
                    Coroutine rollout = StartCoroutine(rolloutRoutine);

                    float deadline = Time.realtimeSinceStartup + _rolloutWallClockCapSeconds;
                    while (!done && Time.realtimeSinceStartup < deadline)
                    {
                        StatusMessage =
                            $"평가 {CompletedCount + 1}/{_rolloutCount} 진행 중 · 성공 {SuccessCount}";
                        yield return null;
                    }

                    if (!done)
                    {
                        StopCoroutine(rollout);
                        _runner.AbortRollout();
                        captured = new VlaServeCollectEvalResult
                        {
                            seed = seed,
                            collectPickupSeconds = -1f,
                            collectReason = "watchdog",
                            detail = $"롤아웃이 벽시계 상한 {_rolloutWallClockCapSeconds:F0}초를 넘었습니다.",
                            totalSeconds = _rolloutWallClockCapSeconds,
                        };
                    }

                    _results.Add(captured);
                    CompletedCount = _results.Count;
                    if (captured.success)
                    {
                        SuccessCount++;
                    }

                    StatusMessage =
                        $"평가 {CompletedCount}/{_rolloutCount} · 성공 {SuccessCount} · " +
                        $"최근 {(captured.success ? "성공" : captured.collectReason)}";
                    WriteReport(false, "running", Time.realtimeSinceStartup - batchStarted);
                    LogRollout(captured);

                    // 남은 롤아웃을 전부 성공해도 기준에 도달할 수 없는 경우에도 현재 묶음은
                    // 끝까지 채운다. 사용자가 요청한 분모(예: 10회)가 정확히 유지돼야 한다.
                    yield return null;
                }

                gatePassed = SuccessCount >= _requiredSuccesses;
                WriteReport(gatePassed, gatePassed ? "passed" : "failed",
                    Time.realtimeSinceStartup - batchStarted);

                Debug.Log(
                    $"[VlaEval] 배치 {BatchIndex} 완료 — 성공 {SuccessCount}/{_rolloutCount}, " +
                    $"판정={(gatePassed ? "통과" : "미달")}, 리포트={LastReportPath}");

                // 누적 집계 — 배치를 통과할 때까지 반복하면 우연히 통과한 묶음 하나만 남아
                // 성공률이 과대평가된다(실력 50%여도 8/10 확률이 5.5%라 평균 18묶음이면 통과한다).
                // 전체 시도를 분모로 남겨야 리포트가 실제 성능을 반영한다.
                _priorBatchRollouts += CompletedCount;
                _priorBatchSuccesses += SuccessCount;

                if (!gatePassed && (_maxBatches <= 0 || BatchIndex < _maxBatches))
                {
                    StatusMessage =
                        $"평가 배치 {BatchIndex} 미달 ({SuccessCount}/{_rolloutCount}) · " +
                        $"누적 {_priorBatchSuccesses}/{_priorBatchRollouts} · 다음 배치 준비";
                    yield return null;
                }
            }

            IsRunning = false;
            StatusMessage = gatePassed
                ? $"평가 통과: {SuccessCount}/{_rolloutCount} (배치 {BatchIndex})"
                : $"평가 미달: {SuccessCount}/{_rolloutCount}";
        }

        private void LogRollout(VlaServeCollectEvalResult result)
        {
            if (_collectionOnly)
            {
                Debug.Log(
                    $"[VlaCollectEval] {CompletedCount}/{_rolloutCount} seed={result.seed} " +
                    $"좌석={result.targetSeatId} 픽업={(result.collectPicked ? "O" : "X")} " +
                    $"반납={(result.collectReturned ? "O" : "X")} " +
                    $"오집기={(result.collectWrongObjectPicked ? result.collectWrongObjectName : "없음")} " +
                    $"상호작용={result.collectInteractFires} {result.totalSeconds:F1}s " +
                    $"[{result.collectReason}]" +
                    (string.IsNullOrWhiteSpace(result.detail) ? string.Empty : $" — {result.detail}"));
                return;
            }

            Debug.Log(
                $"[VlaEval] {CompletedCount}/{_rolloutCount} seed={result.seed} " +
                $"서빙={(result.serveSuccess ? "O" : "X")} " +
                $"수거준비={(result.collectReady ? "O" : "X")} " +
                $"픽업={(result.collectPicked ? "O" : "X")} " +
                $"반납={(result.collectReturned ? "O" : "X")} " +
                $"최종={(result.success ? "성공" : "실패")} " +
                $"상호작용={result.serveInteractFires}+{result.collectInteractFires} " +
                $"배선대={FormatDistance(result.serveMinDistanceToMatMeters)} " +
                $"손={(result.serveHeldAnyItem ? result.serveFirstHeldItemName : "없음")} " +
                $"타깃트레이={(result.serveHeldTargetTray ? "O" : "X")} " +
                $"{result.totalSeconds:F1}s [{result.serveReason}/{result.collectReason}]" +
                (string.IsNullOrWhiteSpace(result.detail) ? string.Empty : $" — {result.detail}") +
                (string.IsNullOrWhiteSpace(result.serveFireLog) ? string.Empty : $"\n    발화: {result.serveFireLog}"));
        }

        private string BuildReportPath(int batchIndex)
        {
            string directory = string.IsNullOrWhiteSpace(_outputDirectory)
                ? Path.Combine(Application.persistentDataPath, "VlaEvaluation")
                : _outputDirectory;
            Directory.CreateDirectory(directory);
            return Path.Combine(
                directory,
                $"{(_collectionOnly ? "vla_collect_only" : "vla_serve_collect")}_" +
                $"{DateTime.Now:yyyyMMdd_HHmmss}_batch{batchIndex:00}.json");
        }

        private void WriteReport(bool gatePassed, string status, float wallSeconds = 0f)
        {
            if (string.IsNullOrWhiteSpace(LastReportPath))
            {
                LastReportPath = BuildReportPath(Mathf.Max(1, BatchIndex));
            }

            try
            {
                string directory = Path.GetDirectoryName(LastReportPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                File.WriteAllText(
                    LastReportPath,
                    BuildJson(gatePassed, status, wallSeconds),
                    Encoding.UTF8);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[VlaEval] 결과 저장 실패: {exception.Message}");
            }
        }

        private string BuildJson(bool gatePassed, string status, float wallSeconds)
        {
            var json = new StringBuilder();
            json.AppendLine("{");
            json.AppendLine($"  \"generatedAt\": \"{DateTime.Now:yyyy-MM-ddTHH:mm:ss}\",");
            json.AppendLine($"  \"status\": \"{Escape(status)}\",");
            json.AppendLine($"  \"evaluationMode\": \"{Escape(_evaluationMode)}\",");
            json.AppendLine($"  \"batchIndex\": {BatchIndex},");
            json.AppendLine($"  \"requestedRollouts\": {_rolloutCount},");
            json.AppendLine($"  \"completedRollouts\": {CompletedCount},");
            json.AppendLine($"  \"requiredSuccesses\": {_requiredSuccesses},");
            json.AppendLine($"  \"successes\": {SuccessCount},");
            json.AppendLine($"  \"gatePassed\": {Bool(gatePassed)},");
            json.AppendLine($"  \"wallSeconds\": {Num(wallSeconds)},");

            // ── 누적 집계 (2026-08-02 추가)
            // `successes`/`gatePassed`는 **이 묶음만의** 값이다. 통과할 때까지 묶음을 반복하는
            // 구조라, 그 값만 인용하면 성공률이 부풀려진다. 성능을 주장할 때는 아래 누적값을 쓸 것.
            int cumulativeRollouts = _priorBatchRollouts + CompletedCount;
            int cumulativeSuccesses = _priorBatchSuccesses + SuccessCount;
            json.AppendLine($"  \"cumulativeRollouts\": {cumulativeRollouts},");
            json.AppendLine($"  \"cumulativeSuccesses\": {cumulativeSuccesses},");
            json.AppendLine($"  \"cumulativeSuccessRate\": " +
                $"{Num(cumulativeRollouts > 0 ? (float)cumulativeSuccesses / cumulativeRollouts : 0f)},");
            json.AppendLine("  \"reportingCaveat\": \"successes/gatePassed are this batch only; " +
                "batches repeat until the gate passes, so cite cumulativeSuccessRate for performance claims\",");
            json.AppendLine("  \"seedScope\": \"seed fixes the scenario layout only; policy execution is " +
                "nondeterministic (inference latency and chunk timing vary), so the same seed can differ between runs\",");
            json.AppendLine(_collectionOnly
                ? "  \"successDefinition\": \"independent empty tray pickup AND same tray returned to TrayStation\"," 
                : "  \"successDefinition\": \"correct serve AND same empty tray returned to TrayStation\",");
            json.AppendLine("  \"results\": [");

            for (int index = 0; index < _results.Count; index++)
            {
                VlaServeCollectEvalResult result = _results[index];
                json.Append("    {");
                json.Append($"\"seed\": {result.seed}, ");
                json.Append($"\"order\": {result.targetOrderNumber}, ");
                json.Append($"\"seat\": \"{Escape(result.targetSeatId)}\", ");
                json.Append($"\"serveSuccess\": {Bool(result.serveSuccess)}, ");
                json.Append($"\"collectReady\": {Bool(result.collectReady)}, ");
                json.Append($"\"collectPicked\": {Bool(result.collectPicked)}, ");
                json.Append($"\"collectReturned\": {Bool(result.collectReturned)}, ");
                json.Append($"\"collectWrongObjectPicked\": {Bool(result.collectWrongObjectPicked)}, ");
                json.Append($"\"collectWrongObjectName\": \"{Escape(result.collectWrongObjectName)}\", ");
                json.Append($"\"success\": {Bool(result.success)}, ");
                json.Append($"\"serveSeconds\": {Num(result.serveSeconds)}, ");
                json.Append($"\"emptyWaitSeconds\": {Num(result.waitForEmptySeconds)}, ");
                json.Append($"\"collectPickupSeconds\": {Num(result.collectPickupSeconds)}, ");
                json.Append($"\"collectSeconds\": {Num(result.collectSeconds)}, ");
                json.Append($"\"totalSeconds\": {Num(result.totalSeconds)}, ");
                json.Append($"\"serveInteractFires\": {result.serveInteractFires}, ");
                json.Append($"\"collectInteractFires\": {result.collectInteractFires}, ");
                json.Append($"\"collectMinDistance\": {NullableNum(result.collectMinDistanceMeters)}, ");
                json.Append($"\"collectMinDistanceToStation\": {NullableNum(result.collectMinDistanceToStationMeters)}, ");
                json.Append($"\"collectHintStats\": \"{Escape(result.collectHintStats)}\", ");
                json.Append($"\"collectHintResponse\": \"{Escape(result.collectHintResponse)}\", ");
                json.Append($"\"collectStalenessSkippedTicks\": {result.collectStalenessSkippedTicks}, ");
                json.Append($"\"collectUnderflowTicks\": {result.collectUnderflowTicks}, ");
                json.Append($"\"serveReached\": {Bool(result.serveReached)}, ");
                json.Append($"\"serveMinDistance\": {NullableNum(result.serveMinDistanceMeters)}, ");
                json.Append($"\"serveMinDistanceToMat\": {NullableNum(result.serveMinDistanceToMatMeters)}, ");
                json.Append($"\"serveHeldAnyItem\": {Bool(result.serveHeldAnyItem)}, ");
                json.Append($"\"serveFirstHeldItemName\": \"{Escape(result.serveFirstHeldItemName)}\", ");
                json.Append($"\"serveHeldTargetTray\": {Bool(result.serveHeldTargetTray)}, ");
                json.Append($"\"serveFiresHoldingTargetTray\": {result.serveFiresHoldingTargetTray}, ");
                json.Append($"\"serveMinFireDistance\": {NullableNum(result.serveMinFireDistanceMeters)}, ");
                json.Append($"\"serveFireLog\": \"{Escape(result.serveFireLog)}\", ");
                json.Append($"\"serveHintStats\": \"{Escape(result.serveHintStats)}\", ");
                json.Append($"\"serveA4Stats\": \"{Escape(result.serveA4Stats)}\", ");
                json.Append($"\"serveHintResponse\": \"{Escape(result.serveHintResponse)}\", ");
                json.Append($"\"serveStalenessSkippedTicks\": {result.serveStalenessSkippedTicks}, ");
                json.Append($"\"serveUnderflowTicks\": {result.serveUnderflowTicks}, ");
                json.Append($"\"serveReason\": \"{Escape(result.serveReason)}\", ");
                json.Append($"\"collectReason\": \"{Escape(result.collectReason)}\", ");
                json.Append($"\"detail\": \"{Escape(result.detail)}\"");
                json.Append("}");
                json.AppendLine(index < _results.Count - 1 ? "," : string.Empty);
            }

            json.AppendLine("  ]");
            json.AppendLine("}");
            return json.ToString();
        }

        private static string Bool(bool value) => value ? "true" : "false";
        private static string Num(float value) =>
            value.ToString("F3", CultureInfo.InvariantCulture);
        private static string NullableNum(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? "null" : Num(value);
        private static string FormatDistance(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? "-" : $"{value:F2}m";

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
    }
}
