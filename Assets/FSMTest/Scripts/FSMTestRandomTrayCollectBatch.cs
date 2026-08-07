using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FSMTest
{
    [Serializable]
    internal sealed class FSMTestRandomTrayCollectReport
    {
        public string generatedAt = string.Empty;
        public string evaluationMode =
            "independent_random_empty_tray_qwen3_vl_flash_fsm_near_align_vla";
        public string status = "running";
        public int requestedRollouts;
        public int completedRollouts;
        public int successes;
        public float successRate;
        public int qwenRequests;
        public int qwenTotalTokens;
        public List<FSMTestRandomTrayCollectResult> results =
            new List<FSMTestRandomTrayCollectResult>();
    }

    [DisallowMultipleComponent]
    public sealed class FSMTestRandomTrayCollectBatch : MonoBehaviour
    {
        public const int SeedBase = 970_000;

        [SerializeField, Min(30f)] private float _rolloutWallClockCapSeconds = 125f;
        private FSMTestRandomTrayCollectRunner _runner;
        private int _rolloutCount;
        private string _outputDirectory = string.Empty;
        private Coroutine _activeRollout;
        private FSMTestRandomTrayCollectReport _report;

        public bool IsRunning { get; private set; }
        public int CompletedCount => _report != null ? _report.completedRollouts : 0;
        public int SuccessCount => _report != null ? _report.successes : 0;
        public int CurrentSeed { get; private set; }
        public string CurrentTargetSeat { get; private set; } = "setup";
        public string LastReportPath { get; private set; } = string.Empty;

        public void Configure(
            FSMTestRandomTrayCollectRunner runner,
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
            _runner?.Abort();
            StopAllCoroutines();
            IsRunning = false;
            if (_report != null)
            {
                _report.status = reason;
                WriteReport();
            }
        }

        private IEnumerator RunBatch()
        {
            if (_runner == null)
            {
                Debug.LogError("[FSM_TEST][RandomCollect] 평가 러너가 없습니다.", this);
                yield break;
            }

            IsRunning = true;
            _report = new FSMTestRandomTrayCollectReport
            {
                generatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                requestedRollouts = _rolloutCount,
            };
            Directory.CreateDirectory(_outputDirectory);
            LastReportPath = Path.Combine(
                _outputDirectory,
                $"fsm_test_random_tray_collect_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            WriteReport();

            for (int index = 0; index < _rolloutCount; index++)
            {
                CurrentSeed = SeedBase + index;
                CurrentTargetSeat = "randomizing";
                FSMTestRandomTrayCollectResult captured = null;
                bool done = false;
                _activeRollout = StartCoroutine(_runner.RunRollout(CurrentSeed, value =>
                {
                    captured = value;
                    CurrentTargetSeat = value.targetSeatId;
                    done = true;
                }));

                float deadline = Time.realtimeSinceStartup + _rolloutWallClockCapSeconds;
                while (!done && Time.realtimeSinceStartup < deadline)
                {
                    CurrentTargetSeat = _runner.CurrentTargetSeat;
                    yield return null;
                }
                if (!done)
                {
                    StopCoroutine(_activeRollout);
                    _runner.Abort();
                    captured = new FSMTestRandomTrayCollectResult
                    {
                        seed = CurrentSeed,
                        reason = "watchdog",
                        detail = $"회차 실행이 {_rolloutWallClockCapSeconds:F0}초 상한을 넘었습니다.",
                        totalSeconds = _rolloutWallClockCapSeconds,
                    };
                }
                _activeRollout = null;

                _report.results.Add(captured);
                _report.completedRollouts = _report.results.Count;
                if (captured.success)
                {
                    _report.successes++;
                }
                _report.qwenRequests += captured.vlmRequests;
                _report.qwenTotalTokens += captured.vlmTotalTokens;
                _report.successRate = (float)_report.successes /
                    Mathf.Max(1, _report.completedRollouts);
                WriteReport();

                Debug.Log(
                    $"[FSM_TEST][RandomCollect] {index + 1}/{_rolloutCount} " +
                    $"seed={captured.seed} seat={captured.targetSeatId} " +
                    $"pickup={(captured.picked ? "O" : "X")} " +
                    $"return={(captured.returned ? "O" : "X")} " +
                    $"qwen={captured.vlmRequests}req/{captured.vlmTotalTokens}tok " +
                    $"fsmAlign={captured.pickupAssistSuccesses}+" +
                    $"{captured.stationConfirmationAssistActivations}+" +
                    $"{captured.stationAssistSuccesses} " +
                    $"{captured.totalSeconds:F1}s [{captured.reason}] {captured.detail}");
                yield return null;
            }

            IsRunning = false;
            _report.status = "completed";
            WriteReport();
            Debug.Log(
                $"[FSM_TEST][RandomCollect] 완료 {_report.successes}/{_report.requestedRollouts} " +
                $"({_report.successRate:P1}), Qwen {_report.qwenRequests}req/" +
                $"{_report.qwenTotalTokens}tok -> {LastReportPath}");
        }

        private void WriteReport()
        {
            if (_report == null || string.IsNullOrWhiteSpace(LastReportPath))
            {
                return;
            }
            try
            {
                Directory.CreateDirectory(_outputDirectory);
                File.WriteAllText(
                    LastReportPath,
                    JsonUtility.ToJson(_report, true));
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[FSM_TEST][RandomCollect] 리포트 저장 실패: " + exception.Message,
                    this);
            }
        }

        private void OnGUI()
        {
            if (!IsRunning || _report == null)
            {
                return;
            }
            GUI.Box(new Rect(16f, 182f, 620f, 82f), string.Empty);
            GUI.Label(
                new Rect(28f, 190f, 596f, 24f),
                $"RANDOM TRAY COLLECTION: {CompletedCount + 1}/{_rolloutCount}  " +
                $"success={SuccessCount}/{CompletedCount}");
            GUI.Label(
                new Rect(28f, 216f, 596f, 24f),
                $"seed={CurrentSeed}  target=random table ({CurrentTargetSeat})  " +
                "mode=Qwen + VLA + FSM near-align");
            GUI.Label(
                new Rect(28f, 240f, 596f, 20f),
                $"batch Qwen={_report.qwenRequests} req / {_report.qwenTotalTokens} tokens");
        }
    }
}
