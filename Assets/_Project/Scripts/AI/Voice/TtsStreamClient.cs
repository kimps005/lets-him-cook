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
    /// 나눠 합성하고, 클라이언트는 <b>첫 문장 오디오가 도착하는 즉시</b>
    /// <see cref="OnAudioChunk"/>로 흘려보낸다 — STT→Qwen→TTS 직렬 지연(2~4초)을
    /// 문장 스트리밍으로 은폐하는 4단계 검토의 필수 대응.
    /// 요청이 겹치면 대기열에 쌓아 순서대로 처리한다 (대사 유실 방지).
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

        private async Task RequestAsync(string text)
        {
            try
            {
                using (ClientWebSocket socket = new ClientWebSocket())
                using (CancellationTokenSource cts =
                    new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds)))
                {
                    await socket.ConnectAsync(new Uri(_serverUrl), cts.Token);
                    string payload = JsonUtility.ToJson(new TtsRequest { type = "speak", text = text });
                    await socket.SendAsync(
                        new ArraySegment<byte>(Encoding.UTF8.GetBytes(payload)),
                        WebSocketMessageType.Text, true, cts.Token);

                    // 문장 단위 청크를 final까지 순차 수신 — 도착 즉시 재생 큐로 넘긴다
                    while (true)
                    {
                        string message = await VoiceWsUtil.ReceiveTextAsync(socket, cts.Token);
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
                            _mainThreadQueue.Enqueue(() => OnAudioChunk?.Invoke(samples, sampleRate));
                        }
                        if (chunk.final)
                        {
                            break;
                        }
                    }

                    _mainThreadQueue.Enqueue(() => OnSpeechCompleted?.Invoke());
                    await socket.CloseAsync(
                        WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
                }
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
    }
}
