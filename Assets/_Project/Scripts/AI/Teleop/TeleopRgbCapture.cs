using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AI.Teleop
{
    /// <summary>
    /// 모델의 단일 관측 카메라를 RGB24 RenderTexture로 수동 렌더링하고,
    /// AsyncGPUReadback으로 메인 스레드 정지를 피한다. 화면 표시 카메라와 같을 필요는 없다.
    /// </summary>
    public sealed class TeleopRgbCapture : MonoBehaviour
    {
        private readonly List<CaptureSlot> _slots = new List<CaptureSlot>();

        private Camera _sourceCamera;
        private int _width;
        private int _height;
        private int _pendingCount;
        private bool _acceptingCaptures;

        /// <summary>완료되지 않은 GPU readback 요청 수다.</summary>
        public int PendingCount => _pendingCount;

        /// <summary>현재 캡처 해상도의 가로 픽셀 수다.</summary>
        public int Width => _width;

        /// <summary>현재 캡처 해상도의 세로 픽셀 수다.</summary>
        public int Height => _height;

        /// <summary>
        /// 카메라와 고정 크기 RenderTexture 링 버퍼를 준비한다.
        /// </summary>
        public bool Initialize(
            Camera sourceCamera,
            int width,
            int height,
            int maximumPendingCaptures,
            out string error)
        {
            if (sourceCamera == null)
            {
                error = "RGB 원본 카메라가 없습니다.";
                return false;
            }

            if (width <= 0 || height <= 0 || maximumPendingCaptures <= 0)
            {
                error = "RGB 해상도와 pending 슬롯 수는 1 이상이어야 합니다.";
                return false;
            }

            if (_pendingCount > 0)
            {
                error = "이전 GPU readback 요청이 남아 있어 캡처기를 재초기화할 수 없습니다.";
                return false;
            }

            ReleaseSlots();

            try
            {
                _sourceCamera = sourceCamera;
                _width = width;
                _height = height;

                for (int index = 0; index < maximumPendingCaptures; index++)
                {
                    var renderTexture = new RenderTexture(
                        width,
                        height,
                        24,
                        RenderTextureFormat.ARGB32,
                        RenderTextureReadWrite.sRGB)
                    {
                        name = $"TeleopRgbCapture_{index}",
                        antiAliasing = 1,
                        useMipMap = false,
                        autoGenerateMips = false,
                    };
                    renderTexture.Create();
                    _slots.Add(new CaptureSlot(renderTexture));
                }

                _acceptingCaptures = true;
                error = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                ReleaseSlots();
                error = "RGB 캡처 초기화 실패: " + exception.Message;
                return false;
            }
        }

        /// <summary>
        /// 현재 카메라 pose를 한 번 렌더링하고 readback 완료 시 결과를 콜백한다.
        /// 슬롯이 모두 사용 중이면 즉시 dropped 결과를 반환한다.
        /// </summary>
        public bool TryCapture(
            int frameIndex,
            double requestedAtSeconds,
            Action<TeleopRgbCaptureResult> completed,
            out string error)
        {
            if (!_acceptingCaptures || _sourceCamera == null)
            {
                error = "RGB 캡처기가 요청을 받을 수 없는 상태입니다.";
                return false;
            }

            CaptureSlot slot = FindFreeSlot();
            if (slot == null)
            {
                error = "GPU readback 슬롯이 가득 찼습니다.";
                completed?.Invoke(TeleopRgbCaptureResult.Dropped(
                    frameIndex,
                    requestedAtSeconds,
                    error));
                return false;
            }

            slot.isBusy = true;
            _pendingCount++;

            RenderTexture originalTargetTexture = _sourceCamera.targetTexture;
            RenderTexture originalActiveTexture = RenderTexture.active;

            try
            {
                _sourceCamera.targetTexture = slot.texture;
                RenderTexture.active = slot.texture;
                _sourceCamera.Render();

                AsyncGPUReadback.Request(
                    slot.texture,
                    0,
                    TextureFormat.RGB24,
                    request =>
                    {
                        CompleteReadback(
                            request,
                            slot,
                            frameIndex,
                            requestedAtSeconds,
                            completed);
                    });

                error = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                slot.isBusy = false;
                _pendingCount = Math.Max(0, _pendingCount - 1);
                error = "RGB 렌더링 또는 readback 요청 실패: " + exception.Message;
                completed?.Invoke(TeleopRgbCaptureResult.Dropped(
                    frameIndex,
                    requestedAtSeconds,
                    error));
                return false;
            }
            finally
            {
                _sourceCamera.targetTexture = originalTargetTexture;
                RenderTexture.active = originalActiveTexture;
            }
        }

        /// <summary>새 요청만 막고 이미 요청한 readback 콜백은 정상 완료시킨다.</summary>
        public void StopAccepting()
        {
            _acceptingCaptures = false;
        }

        /// <summary>초기화된 캡처기가 다음 에피소드 요청을 다시 받을 수 있게 한다.</summary>
        public void ResumeAccepting()
        {
            if (_sourceCamera != null && _slots.Count > 0)
            {
                _acceptingCaptures = true;
            }
        }

        /// <summary>
        /// 씬 비활성화처럼 코루틴을 기다릴 수 없는 종료 경로에서 모든 GPU 요청을 동기 완료한다.
        /// 정상 종료에서는 PendingCount 폴링을 사용하고 이 메서드를 호출하지 않는다.
        /// </summary>
        public void WaitForAllRequestsInEmergency()
        {
            if (_pendingCount > 0)
            {
                AsyncGPUReadback.WaitAllRequests();
            }
        }

        private void CompleteReadback(
            AsyncGPUReadbackRequest request,
            CaptureSlot slot,
            int frameIndex,
            double requestedAtSeconds,
            Action<TeleopRgbCaptureResult> completed)
        {
            TeleopRgbCaptureResult result;
            double completedAtSeconds = Time.realtimeSinceStartupAsDouble;

            try
            {
                if (request.hasError)
                {
                    result = TeleopRgbCaptureResult.Dropped(
                        frameIndex,
                        requestedAtSeconds,
                        "AsyncGPUReadback이 GPU 오류를 반환했습니다.");
                }
                else
                {
                    byte[] bytes = request.GetData<byte>().ToArray();
                    int expectedByteCount = checked(_width * _height * 3);
                    if (bytes.Length != expectedByteCount)
                    {
                        result = TeleopRgbCaptureResult.Dropped(
                            frameIndex,
                            requestedAtSeconds,
                            $"RGB24 바이트 수 불일치: expected={expectedByteCount}, actual={bytes.Length}");
                    }
                    else
                    {
                        result = new TeleopRgbCaptureResult
                        {
                            frameIndex = frameIndex,
                            requestedAtSeconds = requestedAtSeconds,
                            completedAtSeconds = completedAtSeconds,
                            latencyMilliseconds =
                                (float)Math.Max(0d, (completedAtSeconds - requestedAtSeconds) * 1000d),
                            rgb24 = bytes,
                            dropped = false,
                            error = string.Empty,
                        };
                    }
                }
            }
            catch (Exception exception)
            {
                result = TeleopRgbCaptureResult.Dropped(
                    frameIndex,
                    requestedAtSeconds,
                    "readback 데이터 복사 실패: " + exception.Message);
            }
            finally
            {
                slot.isBusy = false;
                _pendingCount = Math.Max(0, _pendingCount - 1);
            }

            completed?.Invoke(result);
        }

        private CaptureSlot FindFreeSlot()
        {
            for (int index = 0; index < _slots.Count; index++)
            {
                if (!_slots[index].isBusy)
                {
                    return _slots[index];
                }
            }

            return null;
        }

        private void ReleaseSlots()
        {
            for (int index = 0; index < _slots.Count; index++)
            {
                RenderTexture texture = _slots[index].texture;
                if (texture == null)
                {
                    continue;
                }

                texture.Release();
                Destroy(texture);
            }

            _slots.Clear();
            _sourceCamera = null;
            _width = 0;
            _height = 0;
        }

        private void OnDestroy()
        {
            StopAccepting();
            WaitForAllRequestsInEmergency();
            ReleaseSlots();
        }

        private sealed class CaptureSlot
        {
            public readonly RenderTexture texture;
            public bool isBusy;

            public CaptureSlot(RenderTexture texture)
            {
                this.texture = texture;
            }
        }
    }

    /// <summary>단일 RGB 캡처 요청의 readback 결과다.</summary>
    public sealed class TeleopRgbCaptureResult
    {
        public int frameIndex;
        public double requestedAtSeconds;
        public double completedAtSeconds;
        public float latencyMilliseconds;
        public byte[] rgb24;
        public bool dropped;
        public string error;

        public static TeleopRgbCaptureResult Dropped(
            int frameIndex,
            double requestedAtSeconds,
            string error)
        {
            return new TeleopRgbCaptureResult
            {
                frameIndex = frameIndex,
                requestedAtSeconds = requestedAtSeconds,
                completedAtSeconds = Time.realtimeSinceStartupAsDouble,
                latencyMilliseconds = 0f,
                rgb24 = null,
                dropped = true,
                error = error ?? string.Empty,
            };
        }
    }

    /// <summary>capture_log.jsonl에 기록하는 GPU 및 파일 큐 상태다.</summary>
    [Serializable]
    public sealed class TeleopCaptureLogRecord
    {
        public int frameIndex;
        public double requestedAtSeconds;
        public double completedAtSeconds;
        public float latencyMilliseconds;
        public bool gpuReadbackDropped;
        public bool writerQueueDropped;
        public int pendingGpuRequests;
        public int queuedWriterFrames;
        public string error = string.Empty;
    }
}
