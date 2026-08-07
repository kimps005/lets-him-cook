using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FSMTest
{
    [Serializable]
    internal sealed class FSMTestBatchReport
    {
        public string generatedAt = string.Empty;
        public string evaluationMode = "qwen3_vl_flash_fsm_vla";
        public int rollouts;
        public int successes;
        public float successRate;
        public List<FSMTestRolloutResult> results = new List<FSMTestRolloutResult>();
    }

    [DisallowMultipleComponent]
    public sealed class FSMTestCombinedBatch : MonoBehaviour
    {
        public const int SeedBase = 960_000;

        [SerializeField] private float _rolloutWallClockCapSeconds = 240f;
        private FSMTestServeCollectRunner _runner;
        private int _rolloutCount;
        private string _outputDirectory = string.Empty;
        private Coroutine _activeRollout;

        public bool IsRunning { get; private set; }
        public string LastReportPath { get; private set; } = string.Empty;

        public void Configure(
            FSMTestServeCollectRunner runner,
            int rolloutCount,
            string outputDirectory)
        {
            _runner = runner;
            _rolloutCount = Mathf.Max(1, rolloutCount);
            _outputDirectory = outputDirectory;
        }

        public void StartBatch()
        {
            if (!IsRunning)
            {
                StartCoroutine(RunBatch());
            }
        }

        public void StopBatch()
        {
            if (_activeRollout != null)
            {
                StopCoroutine(_activeRollout);
                _activeRollout = null;
            }
            _runner?.Abort();
            StopAllCoroutines();
            IsRunning = false;
        }

        private IEnumerator RunBatch()
        {
            if (_runner == null)
            {
                Debug.LogError("[FSM_TEST] 결합 평가 러너가 없습니다.", this);
                yield break;
            }
            IsRunning = true;
            var report = new FSMTestBatchReport
            {
                generatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                rollouts = _rolloutCount,
            };

            for (int index = 0; index < _rolloutCount; index++)
            {
                int seed = SeedBase + index;
                FSMTestRolloutResult captured = null;
                bool done = false;
                _activeRollout = StartCoroutine(
                    _runner.RunRollout(seed, value =>
                    {
                        captured = value;
                        done = true;
                    }));
                float deadline = Time.realtimeSinceStartup + _rolloutWallClockCapSeconds;
                while (!done && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                if (!done)
                {
                    StopCoroutine(_activeRollout);
                    _runner.Abort();
                    captured = new FSMTestRolloutResult
                    {
                        seed = seed,
                        serveReason = "watchdog",
                        collectReason = "not_run",
                        detail = $"벽시계 상한 {_rolloutWallClockCapSeconds:F0}초를 넘겼습니다.",
                    };
                }
                _activeRollout = null;
                report.results.Add(captured);
                if (captured.success)
                {
                    report.successes++;
                }
                Debug.Log(
                    $"[FSM_TEST] {index + 1}/{_rolloutCount} seed={seed} " +
                    $"serve={(captured.serveSuccess ? "O" : "X")} " +
                    $"collect={(captured.collectReturned ? "O" : "X")} " +
                    $"[{captured.serveReason}/{captured.collectReason}] {captured.detail}");
                yield return null;
            }

            report.successRate = report.rollouts > 0
                ? (float)report.successes / report.rollouts
                : 0f;
            IsRunning = false;
            WriteReport(report);
        }

        private void WriteReport(FSMTestBatchReport report)
        {
            try
            {
                Directory.CreateDirectory(_outputDirectory);
                string path = Path.Combine(
                    _outputDirectory,
                    $"fsm_test_serve_collect_{DateTime.Now:yyyyMMdd_HHmmss}.json");
                File.WriteAllText(path, JsonUtility.ToJson(report, true));
                LastReportPath = path;
                Debug.Log(
                    $"[FSM_TEST] 완료 {report.successes}/{report.rollouts} " +
                    $"({report.successRate:P1}) — {path}");
            }
            catch (Exception exception)
            {
                Debug.LogError($"[FSM_TEST] 리포트 저장 실패: {exception.Message}", this);
            }
        }
    }
}
