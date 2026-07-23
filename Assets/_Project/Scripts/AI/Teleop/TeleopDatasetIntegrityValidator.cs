using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using AI.Teleop.Core;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// 부분 에피소드의 JSONL, RGB 바이트 수, 파일 해시와 Core 데이터 계약을 함께 검증한다.
    /// Unity 객체를 직렬화하지 않고 명시적 DTO만 역직렬화한다.
    /// </summary>
    public static class TeleopDatasetIntegrityValidator
    {
        private const string STEPS_PARTIAL_FILE = "steps.partial.jsonl";
        private const string EVENTS_PARTIAL_FILE = "events.partial.jsonl";
        private const string CAPTURE_LOG_PARTIAL_FILE = "capture_log.partial.jsonl";

        /// <summary>완료 전 부분 디렉터리의 실제 파일과 manifest 선언을 교차 검증한다.</summary>
        public static TeleopIntegrityResult ValidatePartialEpisode(
            string partialEpisodeDirectory,
            TeleopEpisodeManifest manifest,
            int imageWidth,
            int imageHeight,
            out List<TeleopStepRecord> steps,
            out TeleopFileEntry[] fileEntries)
        {
            var fileErrors = new List<string>();
            steps = ReadSteps(partialEpisodeDirectory, fileErrors);

            if (manifest == null)
            {
                fileErrors.Add("manifest DTO가 없습니다.");
                fileEntries = Array.Empty<TeleopFileEntry>();
                return CreateResult(fileErrors, steps);
            }

            ValidateLineCount(
                Path.Combine(partialEpisodeDirectory, EVENTS_PARTIAL_FILE),
                manifest.eventCount,
                "events",
                fileErrors);
            ValidateCaptureLog(
                partialEpisodeDirectory,
                steps,
                fileErrors);
            ValidateRgbFiles(
                partialEpisodeDirectory,
                steps,
                imageWidth,
                imageHeight,
                fileErrors);

            fileEntries = BuildFileEntries(partialEpisodeDirectory, fileErrors);

            TeleopIntegrityResult contractResult =
                TeleopDatasetValidator.ValidateEpisode(manifest, steps);
            if (!contractResult.isValid)
            {
                fileErrors.AddRange(contractResult.errors);
            }

            return new TeleopIntegrityResult
            {
                isValid = fileErrors.Count == 0,
                errors = fileErrors.ToArray(),
                observedStepCount = contractResult.observedStepCount,
                observedActionCount = contractResult.observedActionCount,
                observedDroppedFrameCount = contractResult.observedDroppedFrameCount,
                observedDroppedTickCount = contractResult.observedDroppedTickCount,
            };
        }

        private static List<TeleopStepRecord> ReadSteps(
            string partialEpisodeDirectory,
            ICollection<string> errors)
        {
            var steps = new List<TeleopStepRecord>();
            string stepsPath = Path.Combine(partialEpisodeDirectory, STEPS_PARTIAL_FILE);
            if (!File.Exists(stepsPath))
            {
                errors.Add("steps.partial.jsonl 파일이 없습니다.");
                return steps;
            }

            int lineIndex = 0;
            foreach (string line in File.ReadLines(stepsPath))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    errors.Add($"steps {lineIndex + 1}행이 비어 있습니다.");
                    lineIndex++;
                    continue;
                }

                if (ContainsNonFiniteLiteral(line))
                {
                    errors.Add($"steps {lineIndex + 1}행에 NaN 또는 Infinity가 있습니다.");
                }

                try
                {
                    TeleopStepRecord step = JsonUtility.FromJson<TeleopStepRecord>(line);
                    if (step == null)
                    {
                        errors.Add($"steps {lineIndex + 1}행을 역직렬화하지 못했습니다.");
                    }
                    else
                    {
                        steps.Add(step);
                    }
                }
                catch (Exception exception)
                {
                    errors.Add($"steps {lineIndex + 1}행 JSON 오류: {exception.Message}");
                }

                lineIndex++;
            }

            return steps;
        }

        private static void ValidateLineCount(
            string path,
            int expectedCount,
            string label,
            ICollection<string> errors)
        {
            if (!File.Exists(path))
            {
                errors.Add($"{label} 파일이 없습니다.");
                return;
            }

            int actualCount = 0;
            foreach (string line in File.ReadLines(path))
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    actualCount++;
                }
            }

            if (actualCount != expectedCount)
            {
                errors.Add(
                    $"{label} 개수 불일치: manifest={expectedCount}, 실제={actualCount}");
            }
        }

        private static void ValidateCaptureLog(
            string partialEpisodeDirectory,
            IReadOnlyList<TeleopStepRecord> steps,
            ICollection<string> errors)
        {
            string path = Path.Combine(partialEpisodeDirectory, CAPTURE_LOG_PARTIAL_FILE);
            if (!File.Exists(path))
            {
                errors.Add("capture_log 파일이 없습니다.");
                return;
            }

            var stepsByFrameIndex = new Dictionary<int, TeleopStepRecord>();
            for (int index = 0; index < steps.Count; index++)
            {
                TeleopStepRecord step = steps[index];
                if (stepsByFrameIndex.ContainsKey(step.frameIndex))
                {
                    errors.Add($"steps에 중복 frame_index가 있습니다: {step.frameIndex}");
                }
                else
                {
                    stepsByFrameIndex.Add(step.frameIndex, step);
                }
            }

            var observedFrameIndices = new HashSet<int>();
            int actualCount = 0;
            int lineIndex = 0;
            foreach (string line in File.ReadLines(path))
            {
                lineIndex++;
                if (string.IsNullOrWhiteSpace(line))
                {
                    errors.Add($"capture_log {lineIndex}행이 비어 있습니다.");
                    continue;
                }

                actualCount++;
                if (ContainsNonFiniteLiteral(line))
                {
                    errors.Add(
                        $"capture_log {lineIndex}행에 NaN 또는 Infinity가 있습니다.");
                }

                try
                {
                    TeleopCaptureLogRecord record =
                        JsonUtility.FromJson<TeleopCaptureLogRecord>(line);
                    if (record == null ||
                        line.IndexOf("\"frameIndex\"", StringComparison.Ordinal) < 0)
                    {
                        errors.Add(
                            $"capture_log {lineIndex}행에 frameIndex가 없습니다.");
                        continue;
                    }

                    if (!observedFrameIndices.Add(record.frameIndex))
                    {
                        errors.Add(
                            $"capture_log에 중복 frame_index가 있습니다: {record.frameIndex}");
                    }

                    if (!stepsByFrameIndex.TryGetValue(
                            record.frameIndex,
                            out TeleopStepRecord step))
                    {
                        errors.Add(
                            $"capture_log frame_index={record.frameIndex}에 대응하는 step이 없습니다.");
                        continue;
                    }

                    bool logDropped =
                        record.gpuReadbackDropped || record.writerQueueDropped;
                    if (step.rgbDropped != logDropped)
                    {
                        errors.Add(
                            $"frame_index={record.frameIndex}: step.rgbDropped와 " +
                            "capture_log drop 원인이 일치하지 않습니다.");
                    }

                    if (!IsFinite(record.requestedAtSeconds) ||
                        !IsFinite(record.completedAtSeconds) ||
                        !IsFinite(record.latencyMilliseconds) ||
                        record.latencyMilliseconds < 0f ||
                        record.completedAtSeconds < record.requestedAtSeconds)
                    {
                        errors.Add(
                            $"frame_index={record.frameIndex}: capture timestamp/latency가 유효하지 않습니다.");
                    }

                    if (Math.Abs(
                            step.rgbCaptureTimestampSeconds -
                            record.requestedAtSeconds) > 1e-6d ||
                        Math.Abs(
                            step.rgbCaptureLatencyMilliseconds -
                            record.latencyMilliseconds) > 1e-3f)
                    {
                        errors.Add(
                            $"frame_index={record.frameIndex}: step과 capture_log의 " +
                            "캡처 시각 또는 지연 값이 다릅니다.");
                    }

                    if (record.pendingGpuRequests < 0 ||
                        record.queuedWriterFrames < 0)
                    {
                        errors.Add(
                            $"frame_index={record.frameIndex}: 캡처 큐 길이가 음수입니다.");
                    }
                }
                catch (Exception exception)
                {
                    errors.Add(
                        $"capture_log {lineIndex}행 JSON 오류: {exception.Message}");
                }
            }

            // 일반 스텝과 terminal observation 모두 RGB 캡처 결과 한 줄을 가져야 한다.
            if (actualCount != steps.Count)
            {
                errors.Add(
                    $"capture_log 개수 불일치: steps={steps.Count}, 실제={actualCount}");
            }

            foreach (int frameIndex in stepsByFrameIndex.Keys)
            {
                if (!observedFrameIndices.Contains(frameIndex))
                {
                    errors.Add(
                        $"capture_log에 frame_index={frameIndex}가 누락되었습니다.");
                }
            }
        }

        private static void ValidateRgbFiles(
            string partialEpisodeDirectory,
            IReadOnlyList<TeleopStepRecord> steps,
            int imageWidth,
            int imageHeight,
            ICollection<string> errors)
        {
            long expectedByteLength = checked((long)imageWidth * imageHeight * 3L);
            var referencedFrames = new HashSet<string>(StringComparer.Ordinal);

            for (int index = 0; index < steps.Count; index++)
            {
                TeleopStepRecord step = steps[index];
                if (step.rgbDropped)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(step.rgbRelativePath))
                {
                    errors.Add($"frame_index={step.frameIndex}: RGB 경로가 없습니다.");
                    continue;
                }

                string partialRelativePath = step.rgbRelativePath + ".partial";
                string fullPath = Path.Combine(
                    partialEpisodeDirectory,
                    partialRelativePath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(fullPath))
                {
                    errors.Add($"frame_index={step.frameIndex}: RGB 파일이 없습니다.");
                    continue;
                }

                if (new FileInfo(fullPath).Length != expectedByteLength)
                {
                    errors.Add(
                        $"frame_index={step.frameIndex}: RGB 바이트 수가 " +
                        $"{expectedByteLength}가 아닙니다.");
                }

                if (!referencedFrames.Add(partialRelativePath))
                {
                    errors.Add($"중복 RGB 경로입니다: {step.rgbRelativePath}");
                }
            }

            string framesDirectory = Path.Combine(partialEpisodeDirectory, "frames");
            int actualFrameCount = Directory.Exists(framesDirectory)
                ? Directory.GetFiles(framesDirectory, "*.rgb.partial").Length
                : 0;
            if (actualFrameCount != referencedFrames.Count)
            {
                errors.Add(
                    $"RGB 파일 개수 불일치: 참조={referencedFrames.Count}, 실제={actualFrameCount}");
            }
        }

        private static TeleopFileEntry[] BuildFileEntries(
            string partialEpisodeDirectory,
            ICollection<string> errors)
        {
            var entries = new List<TeleopFileEntry>();
            AddFileEntry(
                partialEpisodeDirectory,
                STEPS_PARTIAL_FILE,
                "steps.jsonl",
                entries,
                errors);
            AddFileEntry(
                partialEpisodeDirectory,
                EVENTS_PARTIAL_FILE,
                "events.jsonl",
                entries,
                errors);
            AddFileEntry(
                partialEpisodeDirectory,
                CAPTURE_LOG_PARTIAL_FILE,
                "capture_log.jsonl",
                entries,
                errors);

            string framesDirectory = Path.Combine(partialEpisodeDirectory, "frames");
            if (Directory.Exists(framesDirectory))
            {
                foreach (string framePath in Directory.GetFiles(framesDirectory, "*.rgb.partial"))
                {
                    string fileName = Path.GetFileName(framePath);
                    string finalFileName = fileName.Substring(
                        0,
                        fileName.Length - ".partial".Length);
                    AddFileEntry(
                        partialEpisodeDirectory,
                        Path.Combine("frames", fileName),
                        "frames/" + finalFileName,
                        entries,
                        errors);
                }
            }

            entries.Sort(
                (left, right) =>
                    string.CompareOrdinal(left.relativePath, right.relativePath));
            return entries.ToArray();
        }

        private static void AddFileEntry(
            string root,
            string sourceRelativePath,
            string finalRelativePath,
            ICollection<TeleopFileEntry> entries,
            ICollection<string> errors)
        {
            string fullPath = Path.Combine(root, sourceRelativePath);
            if (!File.Exists(fullPath))
            {
                errors.Add($"파일 목록 생성 실패: {sourceRelativePath} 없음");
                return;
            }

            try
            {
                using (FileStream stream = File.OpenRead(fullPath))
                using (SHA256 sha256 = SHA256.Create())
                {
                    byte[] hash = sha256.ComputeHash(stream);
                    entries.Add(new TeleopFileEntry
                    {
                        relativePath = finalRelativePath.Replace('\\', '/'),
                        byteLength = stream.Length,
                        sha256 = BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant(),
                    });
                }
            }
            catch (Exception exception)
            {
                errors.Add($"파일 해시 실패({sourceRelativePath}): {exception.Message}");
            }
        }

        private static bool ContainsNonFiniteLiteral(string json)
        {
            return json.IndexOf("NaN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   json.IndexOf("Infinity", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static TeleopIntegrityResult CreateResult(
            ICollection<string> errors,
            IReadOnlyCollection<TeleopStepRecord> steps)
        {
            return new TeleopIntegrityResult
            {
                isValid = errors.Count == 0,
                errors = new List<string>(errors).ToArray(),
                observedStepCount = steps.Count,
            };
        }
    }
}
