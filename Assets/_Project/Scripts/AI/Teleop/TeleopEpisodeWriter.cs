using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using AI.Teleop.Core;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// RGB 원본과 JSONL 메타데이터를 전용 작업 스레드에서 순차 저장한다.
    /// 작성 중인 디렉터리는 <c>.partial</c> 접미사로 격리하고, 무결성 검사가 끝난 뒤에만
    /// 완료 디렉터리로 원자적으로 전환한다.
    /// </summary>
    public sealed class TeleopEpisodeWriter : MonoBehaviour
    {
        private const string STEPS_PARTIAL_FILE = "steps.partial.jsonl";
        private const string EVENTS_PARTIAL_FILE = "events.partial.jsonl";
        private const string CAPTURE_LOG_PARTIAL_FILE = "capture_log.partial.jsonl";
        private const string MANIFEST_PARTIAL_FILE = "manifest.partial.json";

        private static readonly Encoding UTF8_NO_BOM = new UTF8Encoding(false);

        private readonly object _lifecycleLock = new object();
        private readonly object _frameCapacityLock = new object();

        private ConcurrentQueue<WriteRequest> _requests;
        private AutoResetEvent _requestSignal;
        private Thread _workerThread;
        private volatile bool _completeRequested;
        private volatile Exception _workerException;

        private string _partialEpisodeDirectory;
        private string _finalEpisodeDirectory;
        private int _maximumQueuedFrames;
        private int _queuedFrameCount;
        private int _stepCount;
        private int _eventCount;
        private int _captureLogCount;
        private int _frameCount;
        private int _nextExpectedStepIndex;

        /// <summary>현재 에피소드 파일을 받을 수 있는 상태인지 여부다.</summary>
        public bool IsWriting { get; private set; }

        /// <summary>아직 디스크에 쓰이지 않은 RGB 프레임 수다.</summary>
        public int QueuedFrameCount
        {
            get
            {
                lock (_frameCapacityLock)
                {
                    return _queuedFrameCount;
                }
            }
        }

        /// <summary>작업 스레드에서 발생한 저장 오류다. 오류가 없으면 null이다.</summary>
        public Exception WorkerException => _workerException;

        /// <summary>완료 요청 뒤 작업 스레드가 모든 큐를 비우고 종료했는지 여부다.</summary>
        public bool IsFlushComplete
        {
            get
            {
                Thread worker = _workerThread;
                return IsWriting &&
                       _completeRequested &&
                       worker != null &&
                       !worker.IsAlive;
            }
        }

        /// <summary>
        /// 새 에피소드의 부분 디렉터리와 백그라운드 저장 스레드를 준비한다.
        /// </summary>
        public bool BeginEpisode(
            string datasetRoot,
            string sessionId,
            string episodeId,
            int maximumQueuedFrames,
            out string error)
        {
            lock (_lifecycleLock)
            {
                if (TryRecoverCompletedWriteWithoutLock())
                {
                    Debug.LogWarning(
                        "[TeleopEpisodeWriter] 이전 flush 제한시간 초과 작업이 종료되어 " +
                        "부분 디렉터리를 보존하고 저장기 상태를 회수했습니다.",
                        this);
                }

                if (IsWriting)
                {
                    error = "이미 다른 에피소드를 저장하고 있습니다.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(datasetRoot) ||
                    string.IsNullOrWhiteSpace(sessionId) ||
                    string.IsNullOrWhiteSpace(episodeId))
                {
                    error = "데이터셋 루트, 세션 ID, 에피소드 ID가 모두 필요합니다.";
                    return false;
                }

                if (maximumQueuedFrames < 1)
                {
                    error = "RGB 저장 큐 크기는 1 이상이어야 합니다.";
                    return false;
                }

                try
                {
                    string sessionDirectory = Path.Combine(datasetRoot, SanitizePathSegment(sessionId));
                    _finalEpisodeDirectory = Path.Combine(
                        sessionDirectory,
                        SanitizePathSegment(episodeId));
                    _partialEpisodeDirectory = _finalEpisodeDirectory + ".partial";

                    if (Directory.Exists(_partialEpisodeDirectory) ||
                        Directory.Exists(_finalEpisodeDirectory))
                    {
                        error = "동일한 에피소드 디렉터리가 이미 존재합니다.";
                        return false;
                    }

                    Directory.CreateDirectory(Path.Combine(_partialEpisodeDirectory, "frames"));

                    _requests = new ConcurrentQueue<WriteRequest>();
                    _requestSignal = new AutoResetEvent(false);
                    _workerException = null;
                    _completeRequested = false;
                    _maximumQueuedFrames = maximumQueuedFrames;
                    _queuedFrameCount = 0;
                    _stepCount = 0;
                    _eventCount = 0;
                    _captureLogCount = 0;
                    _frameCount = 0;
                    _nextExpectedStepIndex = 0;

                    _workerThread = new Thread(WorkerLoop)
                    {
                        IsBackground = true,
                        Name = "ServeMode-TeleopEpisodeWriter",
                    };
                    IsWriting = true;
                    _workerThread.Start();
                    error = string.Empty;
                    return true;
                }
                catch (Exception exception)
                {
                    ResetRuntimeState();
                    error = "에피소드 저장 준비 실패: " + exception.Message;
                    return false;
                }
            }
        }

        /// <summary>프레임 인덱스 순서로 저장할 JSONL 스텝을 큐에 넣는다.</summary>
        public bool TryEnqueueStep(int frameIndex, string json, out string error)
        {
            return TryEnqueueMetadata(
                new WriteRequest(WriteRequestKind.Step, frameIndex, json, null),
                out error);
        }

        /// <summary>게임플레이 판정 이벤트 JSONL을 큐에 넣는다.</summary>
        public bool TryEnqueueEvent(string json, out string error)
        {
            return TryEnqueueMetadata(
                new WriteRequest(WriteRequestKind.Event, -1, json, null),
                out error);
        }

        /// <summary>GPU readback 및 저장 지연 로그 JSONL을 큐에 넣는다.</summary>
        public bool TryEnqueueCaptureLog(string json, out string error)
        {
            return TryEnqueueMetadata(
                new WriteRequest(WriteRequestKind.CaptureLog, -1, json, null),
                out error);
        }

        /// <summary>
        /// 무손실 RGB24 프레임을 제한된 큐에 넣는다.
        /// 큐가 가득 차면 메인 스레드를 막지 않고 false를 반환해 dropped frame으로 기록하게 한다.
        /// </summary>
        public bool TryEnqueueFrame(int frameIndex, byte[] rgb24, out string relativePath, out string error)
        {
            relativePath = $"frames/frame_{frameIndex:D6}.rgb";

            if (!CanAcceptRequests(out error))
            {
                return false;
            }

            if (rgb24 == null || rgb24.Length == 0)
            {
                error = "RGB 프레임 데이터가 비어 있습니다.";
                return false;
            }

            lock (_frameCapacityLock)
            {
                if (_queuedFrameCount >= _maximumQueuedFrames)
                {
                    error = "RGB 저장 큐가 가득 찼습니다.";
                    return false;
                }

                _queuedFrameCount++;
            }

            _requests.Enqueue(new WriteRequest(WriteRequestKind.Frame, frameIndex, null, rgb24));
            _requestSignal.Set();
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 남은 큐를 모두 flush한 뒤 manifest를 만들고 에피소드 디렉터리를 완료 상태로 전환한다.
        /// </summary>
        /// <param name="manifestFactory">
        /// 실제 디스크 통계를 전달받아 최종 manifest DTO를 만드는 함수다.
        /// </param>
        public bool CompleteEpisode(
            int writerFlushTimeoutMilliseconds,
            int imageWidth,
            int imageHeight,
            Func<TeleopWriterStatistics, TeleopEpisodeManifest> manifestFactory,
            out string completedEpisodeDirectory,
            out string error)
        {
            completedEpisodeDirectory = string.Empty;

            lock (_lifecycleLock)
            {
                if (!IsWriting)
                {
                    error = "완료할 에피소드가 없습니다.";
                    return false;
                }

                if (manifestFactory == null)
                {
                    error = "manifest 생성 함수가 없습니다.";
                    return false;
                }

                RequestCompletionWithoutLock();

                int timeout = Math.Max(1000, writerFlushTimeoutMilliseconds);
                if (!_workerThread.Join(timeout))
                {
                    error = $"저장 큐 flush가 {timeout}ms 안에 끝나지 않았습니다.";
                    return false;
                }

                if (_workerException != null)
                {
                    error = "백그라운드 저장 실패: " + _workerException.Message;
                    ResetRuntimeState();
                    return false;
                }

                try
                {
                    var statistics = new TeleopWriterStatistics
                    {
                        stepCount = _stepCount,
                        eventCount = _eventCount,
                        captureLogCount = _captureLogCount,
                        frameCount = _frameCount,
                    };

                    TeleopEpisodeManifest manifest = manifestFactory(statistics);
                    if (manifest == null)
                    {
                        error = "manifest 생성 함수가 null을 반환했습니다.";
                        ResetRuntimeState();
                        return false;
                    }

                    TeleopIntegrityResult integrity =
                        TeleopDatasetIntegrityValidator.ValidatePartialEpisode(
                            _partialEpisodeDirectory,
                            manifest,
                            imageWidth,
                            imageHeight,
                            out List<TeleopStepRecord> steps,
                            out TeleopFileEntry[] fileEntries);

                    manifest.files = fileEntries;
                    manifest.integrity = integrity;
                    string manifestJson = JsonUtility.ToJson(manifest, true);
                    File.WriteAllText(
                        Path.Combine(_partialEpisodeDirectory, MANIFEST_PARTIAL_FILE),
                        manifestJson,
                        UTF8_NO_BOM);

                    if (!integrity.isValid)
                    {
                        error = "무결성 검사 실패: " + string.Join(" | ", integrity.errors);
                        ResetRuntimeState();
                        return false;
                    }

                    // 검증에 사용한 메모리 스텝도 Core validator 결과와 동일한지 마지막으로 확인한다.
                    TeleopIntegrityResult contractIntegrity =
                        TeleopDatasetValidator.ValidateEpisode(manifest, steps);
                    if (!contractIntegrity.isValid)
                    {
                        manifest.integrity = contractIntegrity;
                        File.WriteAllText(
                            Path.Combine(_partialEpisodeDirectory, MANIFEST_PARTIAL_FILE),
                            JsonUtility.ToJson(manifest, true),
                            UTF8_NO_BOM);
                        error = "데이터 계약 검사 실패: " + string.Join(" | ", contractIntegrity.errors);
                        ResetRuntimeState();
                        return false;
                    }

                    RenamePartialContents();
                    Directory.Move(_partialEpisodeDirectory, _finalEpisodeDirectory);
                    completedEpisodeDirectory = _finalEpisodeDirectory;
                    error = string.Empty;
                    ResetRuntimeState();
                    return true;
                }
                catch (Exception exception)
                {
                    error = "에피소드 완료 처리 실패: " + exception.Message;
                    ResetRuntimeState();
                    return false;
                }
            }
        }

        /// <summary>
        /// 남은 저장 큐를 비운 뒤 작성 중인 부분 에피소드 디렉터리를 폐기한다.
        /// 완료 디렉터리는 건드리지 않아 이미 확정된 정상 데이터를 보호한다.
        /// </summary>
        /// <param name="writerFlushTimeoutMilliseconds">저장 스레드 종료를 기다릴 최대 시간(ms).</param>
        /// <param name="error">폐기하지 못했을 때의 원인.</param>
        /// <returns>부분 에피소드가 없어진 경우 true.</returns>
        public bool DiscardEpisode(
            int writerFlushTimeoutMilliseconds,
            out string error)
        {
            lock (_lifecycleLock)
            {
                if (!IsWriting)
                {
                    error = "폐기할 에피소드가 없습니다.";
                    return false;
                }

                RequestCompletionWithoutLock();

                int timeout = Math.Max(1000, writerFlushTimeoutMilliseconds);
                if (!_workerThread.Join(timeout))
                {
                    error =
                        $"저장 큐 flush가 {timeout}ms 안에 끝나지 않아 부분 데이터를 보존했습니다.";
                    return false;
                }

                try
                {
                    if (Directory.Exists(_partialEpisodeDirectory))
                    {
                        Directory.Delete(_partialEpisodeDirectory, true);
                    }

                    error = string.Empty;
                    ResetRuntimeState();
                    return true;
                }
                catch (Exception exception)
                {
                    error =
                        "부분 에피소드 폐기 실패: " + exception.Message +
                        " 부분 데이터를 보존했습니다.";
                    ResetRuntimeState();
                    return false;
                }
            }
        }

        /// <summary>
        /// 더 이상 새 요청을 받지 않고 현재 큐를 끝까지 비우도록 작업 스레드에 알린다.
        /// 호출자는 <see cref="IsFlushComplete"/>를 폴링해 메인 스레드 블로킹 없이 기다릴 수 있다.
        /// </summary>
        public bool TryRequestCompletion(out string error)
        {
            lock (_lifecycleLock)
            {
                if (!IsWriting)
                {
                    error = "완료를 요청할 에피소드가 없습니다.";
                    return false;
                }

                RequestCompletionWithoutLock();
                error = string.Empty;
                return true;
            }
        }

        private void RequestCompletionWithoutLock()
        {
            _completeRequested = true;
            _requestSignal?.Set();
        }

        private bool TryEnqueueMetadata(WriteRequest request, out string error)
        {
            if (!CanAcceptRequests(out error))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(request.json))
            {
                error = "JSONL 레코드가 비어 있습니다.";
                return false;
            }

            _requests.Enqueue(request);
            _requestSignal.Set();
            error = string.Empty;
            return true;
        }

        private bool CanAcceptRequests(out string error)
        {
            if (!IsWriting || _completeRequested)
            {
                error = "현재 저장 요청을 받을 수 없습니다.";
                return false;
            }

            if (_workerException != null)
            {
                error = "백그라운드 저장기가 실패 상태입니다: " + _workerException.Message;
                return false;
            }

            error = string.Empty;
            return true;
        }

        private void WorkerLoop()
        {
            var pendingSteps = new SortedDictionary<int, string>();

            try
            {
                string stepsPath = Path.Combine(_partialEpisodeDirectory, STEPS_PARTIAL_FILE);
                string eventsPath = Path.Combine(_partialEpisodeDirectory, EVENTS_PARTIAL_FILE);
                string captureLogPath = Path.Combine(
                    _partialEpisodeDirectory,
                    CAPTURE_LOG_PARTIAL_FILE);

                using (var stepsWriter = new StreamWriter(stepsPath, false, UTF8_NO_BOM))
                using (var eventsWriter = new StreamWriter(eventsPath, false, UTF8_NO_BOM))
                using (var captureLogWriter = new StreamWriter(captureLogPath, false, UTF8_NO_BOM))
                {
                    while (!_completeRequested || !_requests.IsEmpty)
                    {
                        if (!_requests.TryDequeue(out WriteRequest request))
                        {
                            _requestSignal.WaitOne(50);
                            continue;
                        }

                        ProcessRequest(
                            request,
                            pendingSteps,
                            stepsWriter,
                            eventsWriter,
                            captureLogWriter);
                    }

                    FlushContiguousSteps(pendingSteps, stepsWriter);
                    if (pendingSteps.Count > 0)
                    {
                        throw new InvalidDataException(
                            $"스텝 인덱스 {_nextExpectedStepIndex}부터 연속 데이터가 누락되었습니다.");
                    }

                    stepsWriter.Flush();
                    eventsWriter.Flush();
                    captureLogWriter.Flush();
                }
            }
            catch (Exception exception)
            {
                _workerException = exception;
            }
        }

        private void ProcessRequest(
            WriteRequest request,
            SortedDictionary<int, string> pendingSteps,
            StreamWriter stepsWriter,
            StreamWriter eventsWriter,
            StreamWriter captureLogWriter)
        {
            switch (request.kind)
            {
                case WriteRequestKind.Step:
                    if (request.frameIndex < _nextExpectedStepIndex ||
                        pendingSteps.ContainsKey(request.frameIndex))
                    {
                        throw new InvalidDataException(
                            $"중복 또는 역행한 스텝 인덱스입니다: {request.frameIndex}");
                    }

                    pendingSteps.Add(request.frameIndex, request.json);
                    FlushContiguousSteps(pendingSteps, stepsWriter);
                    break;

                case WriteRequestKind.Event:
                    eventsWriter.WriteLine(ToSingleLine(request.json));
                    _eventCount++;
                    break;

                case WriteRequestKind.CaptureLog:
                    captureLogWriter.WriteLine(ToSingleLine(request.json));
                    _captureLogCount++;
                    break;

                case WriteRequestKind.Frame:
                    WriteFrame(request.frameIndex, request.bytes);
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private void FlushContiguousSteps(
            SortedDictionary<int, string> pendingSteps,
            StreamWriter stepsWriter)
        {
            while (pendingSteps.TryGetValue(_nextExpectedStepIndex, out string json))
            {
                stepsWriter.WriteLine(ToSingleLine(json));
                pendingSteps.Remove(_nextExpectedStepIndex);
                _nextExpectedStepIndex++;
                _stepCount++;
            }
        }

        private void WriteFrame(int frameIndex, byte[] bytes)
        {
            try
            {
                string framePath = Path.Combine(
                    _partialEpisodeDirectory,
                    "frames",
                    $"frame_{frameIndex:D6}.rgb.partial");
                File.WriteAllBytes(framePath, bytes);
                _frameCount++;
            }
            finally
            {
                lock (_frameCapacityLock)
                {
                    _queuedFrameCount = Math.Max(0, _queuedFrameCount - 1);
                }
            }
        }

        private void RenamePartialContents()
        {
            RenameFile(STEPS_PARTIAL_FILE, "steps.jsonl");
            RenameFile(EVENTS_PARTIAL_FILE, "events.jsonl");
            RenameFile(CAPTURE_LOG_PARTIAL_FILE, "capture_log.jsonl");

            string framesDirectory = Path.Combine(_partialEpisodeDirectory, "frames");
            foreach (string partialFrame in Directory.GetFiles(framesDirectory, "*.rgb.partial"))
            {
                string finalFrame = partialFrame.Substring(
                    0,
                    partialFrame.Length - ".partial".Length);
                File.Move(partialFrame, finalFrame);
            }

            RenameFile(MANIFEST_PARTIAL_FILE, "manifest.json");
        }

        private void RenameFile(string sourceName, string destinationName)
        {
            File.Move(
                Path.Combine(_partialEpisodeDirectory, sourceName),
                Path.Combine(_partialEpisodeDirectory, destinationName));
        }

        private void ResetRuntimeState()
        {
            IsWriting = false;
            _completeRequested = false;
            _requests = null;

            _requestSignal?.Dispose();
            _requestSignal = null;
            _workerThread = null;
        }

        private bool TryRecoverCompletedWriteWithoutLock()
        {
            if (!IsWriting || !_completeRequested)
            {
                return false;
            }

            Thread worker = _workerThread;
            if (worker == null || worker.IsAlive)
            {
                return false;
            }

            // CompleteEpisode의 Join 제한시간을 넘긴 작업도 스레드가 실제 종료된 뒤에는
            // 안전하게 핸들을 폐기할 수 있다. 실패한 .partial 데이터는 삭제하지 않는다.
            ResetRuntimeState();
            return true;
        }

        private void OnDestroy()
        {
            if (!IsWriting)
            {
                return;
            }

            Thread worker;
            lock (_lifecycleLock)
            {
                RequestCompletionWithoutLock();
                worker = _workerThread;
            }

            // 살아 있는 작업 스레드가 큐나 wait handle을 참조하는 동안 이를 폐기하지 않는다.
            if (worker != null && worker.IsAlive && !worker.Join(5000))
            {
                Debug.LogError(
                    "[TeleopEpisodeWriter] 종료 시 저장 스레드가 5초 안에 끝나지 않아 " +
                    "부분 디렉터리를 보존하고 런타임 자원을 폐기하지 않습니다.",
                    this);
                return;
            }

            lock (_lifecycleLock)
            {
                ResetRuntimeState();
            }
        }

        private static string SanitizePathSegment(string value)
        {
            string sanitized = value.Trim();
            foreach (char invalidCharacter in Path.GetInvalidFileNameChars())
            {
                sanitized = sanitized.Replace(invalidCharacter, '_');
            }

            return sanitized;
        }

        private static string ToSingleLine(string json)
        {
            return json.Replace("\r", string.Empty).Replace("\n", string.Empty);
        }

        private enum WriteRequestKind
        {
            Step,
            Event,
            CaptureLog,
            Frame,
        }

        private readonly struct WriteRequest
        {
            public readonly WriteRequestKind kind;
            public readonly int frameIndex;
            public readonly string json;
            public readonly byte[] bytes;

            public WriteRequest(
                WriteRequestKind kind,
                int frameIndex,
                string json,
                byte[] bytes)
            {
                this.kind = kind;
                this.frameIndex = frameIndex;
                this.json = json;
                this.bytes = bytes;
            }
        }
    }

    /// <summary>manifest 생성을 위해 저장 스레드가 확정한 실제 파일 개수다.</summary>
    public sealed class TeleopWriterStatistics
    {
        public int stepCount;
        public int eventCount;
        public int captureLogCount;
        public int frameCount;
    }
}
