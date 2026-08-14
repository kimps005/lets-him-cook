using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// TTS WebSocket 클라이언트 (prompts_dainyeyo.md 4단계 ADR-1).
    /// 대사 텍스트를 서버(vla_server/tts_service.py)로 보내면 서버가 문장 단위로
    /// 나눠 합성하고, 클라이언트는 첫 문장 오디오가 도착하는 즉시
    /// <see cref="OnAudioChunk"/>로 흘려보낸다.
    ///
    /// 연결 수명: <b>상시 연결</b> — SttStreamClient와 동일한 이유(요청당 핸드셰이크
    /// ~1.5초 제거). 요청이 겹치면 대기열에 쌓아 순서대로 처리한다 (대사 유실 방지).
    /// </summary>
    public class TtsStreamClient : MonoBehaviour
    {
        [Header("서버 (vla_server/tts_service.py)")]
        [SerializeField] private string _serverUrl = "ws://127.0.0.1:8768/tts";
        [SerializeField] private float _timeoutSeconds = 60f;

        /// <summary>문장 1개 분량의 합성 오디오 (샘플, 샘플레이트). 메인 스레드에서 호출된다.</summary>
        public event Action<float[], int> OnAudioChunk;

        /// <summary>요청 1건의 모든 문장 수신 완료. 메인 스레드에서 호출된다.</summary>
        public event Action OnSpeechCompleted;

        /// <summary>타임아웃·연결 실패 등 오류 사유. 메인 스레드에서 호출된다.</summary>
        public event Action<string> OnError;

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();
        private readonly Queue<string> _pendingTexts = new Queue<string>(); // 메인 스레드 전용
        private ClientWebSocket _socket;
        private bool _busy;

        [Serializable]
        private class TtsRequest
        {
            public string type;
            public string text;
        }

        [Serializable]
        private class TtsChunk
        {
            public string type;
            public int sample_rate;
            public string pcm16_b64;
            public bool final;
        }

        private void Start()
        {
            // 워밍업 선연결 — 첫 발화가 핸드셰이크 비용을 내지 않게 한다
            _ = WarmupAsync();
        }

        private void OnDestroy()
        {
            DisposeSocket();
        }

        /// <summary>대사 1건을 합성 대기열에 넣는다. 진행 중 요청이 있으면 끝난 뒤 이어서 처리된다.</summary>
        public void Speak(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            _pendingTexts.Enqueue(text);
        }

        private void Update()
        {
            // 스레드 풀 → 메인 스레드 마샬링 펌프
            while (_mainThreadQueue.TryDequeue(out Action action))
            {
                action();
            }

            // 대기열 소비 — 한 번에 한 요청만 (문장 순서 보장)
            if (!_busy && _pendingTexts.Count > 0)
            {
                _busy = true;
                string next = _pendingTexts.Dequeue();
                _ = RequestAsync(next);
            }
        }

        private async Task WarmupAsync()
        {
            try
            {
                using (CancellationTokenSource cts =
                    new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds)))
                {
                    await EnsureConnectedAsync(cts.Token);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[TtsStreamClient] 선연결 실패(무해): {e.Message}");
            }
        }

        /// <summary>연결이 없거나 닫혀 있으면 새로 연다. 요청 직렬화(_busy) 하에서만 호출된다.</summary>
        private async Task EnsureConnectedAsync(CancellationToken token)
        {
            if (_socket != null && _socket.State == WebSocketState.Open)
            {
                return;
            }
            DisposeSocket();
            _socket = new ClientWebSocket();
            await _socket.ConnectAsync(new Uri(_serverUrl), token);
        }

        private void DisposeSocket()
        {
            if (_socket != null)
            {
                try { _socket.Dispose(); } catch { /* 이미 파손된 소켓 정리 중 예외는 무시 */ }
                _socket = null;
            }
        }

        private async Task RequestAsync(string text)
        {
            try
            {
                await StreamSpeechAsync(text, retryOnce: true);
                _mainThreadQueue.Enqueue(() => OnSpeechCompleted?.Invoke());
            }
            catch (Exception e)
            {
                string reason = e.Message;
                _mainThreadQueue.Enqueue(() => OnError?.Invoke(reason));
            }
            finally
            {
                // _busy는 메인 스레드에서만 읽고 쓰므로 펌프를 통해 해제한다
                _mainThreadQueue.Enqueue(() => _busy = false);
            }
        }

        /// <summary>
        /// 상시 소켓으로 요청을 보내고 문장 청크를 final까지 수신한다. 유휴 중 끊긴 소켓은
        /// 버리고 딱 한 번 재연결·재시도한다. 단 <b>오디오를 하나라도 재생 큐에 넘긴 뒤에는
        /// 재시도하지 않는다</b> — 같은 대사의 앞부분이 두 번 들리는 사고 방지.
        /// </summary>
        private async Task StreamSpeechAsync(string text, bool retryOnce)
        {
            bool anyChunkDelivered = false;
            using (CancellationTokenSource cts =
                new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds)))
            {
                try
                {
                    await EnsureConnectedAsync(cts.Token);
                    string payload = JsonUtility.ToJson(new TtsRequest { type = "speak", text = text });
                    await _socket.SendAsync(
                        new ArraySegment<byte>(Encoding.UTF8.GetBytes(payload)),
                        WebSocketMessageType.Text, true, cts.Token);

                    // 문장 단위 청크를 final까지 순차 수신 — 도착 즉시 재생 큐로 넘긴다
                    while (true)
                    {
                        string message = await VoiceWsUtil.ReceiveTextAsync(_socket, cts.Token);
                        if (message == null)
                        {
                            throw new InvalidOperationException("서버가 완료 신호 없이 연결을 닫았습니다.");
                        }

                        TtsChunk chunk = JsonUtility.FromJson<TtsChunk>(message);
                        if (chunk == null || chunk.type != "audio_chunk")
                        {
                            // eos 등 제어 메시지 — 종료로 간주
                            break;
                        }

                        float[] samples = VoiceWsUtil.Pcm16ToFloat(Convert.FromBase64String(chunk.pcm16_b64));
                        int sampleRate = chunk.sample_rate;
                        if (samples.Length > 0 && sampleRate > 0)
                        {
                            anyChunkDelivered = true;
                            _mainThreadQueue.Enqueue(() => OnAudioChunk?.Invoke(samples, sampleRate));
                        }
                        if (chunk.final)
                        {
                            break;
                        }
                    }
                }
                catch (Exception) when (retryOnce && !anyChunkDelivered)
                {
                    DisposeSocket();
                    await StreamSpeechAsync(text, retryOnce: false);
                }
            }
        }
    }
}
