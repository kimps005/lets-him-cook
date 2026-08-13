using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// STT WebSocket 클라이언트 (ai_prd.md §4.9).
    /// 녹음 샘플을 PCM16+base64 JSON으로 서버(vla_server/stt_service.py)에 보내고
    /// 인식·정규화된 텍스트를 받는다. 발화는 드물게 일어나므로 재접속 관리 대신
    /// <b>요청 1건 = 연결 1회</b>의 단순 수명 주기를 쓴다 (VlaInferenceClient의 상주
    /// 연결과 달리 10Hz 루프가 아니라 지연 요건이 느슨하다).
    /// </summary>
    public class SttStreamClient : MonoBehaviour
    {
        [Header("서버 (vla_server/stt_service.py)")]
        [SerializeField] private string _serverUrl = "ws://127.0.0.1:8767/stt";
        [SerializeField] private float _timeoutSeconds = 20f;

        /// <summary>인식 완료 텍스트(숫자 정규화 적용 후). 메인 스레드에서 호출된다.</summary>
        public event Action<string> OnTranscript;

        /// <summary>타임아웃·연결 실패 등 오류 사유. 메인 스레드에서 호출된다.</summary>
        public event Action<string> OnError;

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();
        private int _inFlight; // 0|1 — Interlocked로만 접근

        [Serializable]
        private class SttRequest
        {
            public string type;
            public int sample_rate;
            public string pcm16_b64;
        }

        [Serializable]
        private class SttResponse
        {
            public string type;
            public string text;
            public string normalized;
        }

        /// <summary>녹음 샘플 1건을 서버로 보낸다. 이전 요청이 진행 중이면 버린다(중복 발화 방지).</summary>
        public void SendAudio(float[] samples, int sampleRate)
        {
            if (samples == null || samples.Length == 0)
            {
                return;
            }
            // 동시 요청 차단 — PTT를 연타해도 서버에는 한 번에 한 발화만 나간다
            if (Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0)
            {
                Debug.LogWarning("[SttStreamClient] 이전 인식이 진행 중이라 이번 발화를 버립니다.");
                return;
            }

            string payload = JsonUtility.ToJson(new SttRequest
            {
                type = "audio",
                sample_rate = sampleRate,
                pcm16_b64 = Convert.ToBase64String(VoiceWsUtil.FloatToPcm16(samples)),
            });
            _ = RequestAsync(payload);
        }

        private void Update()
        {
            // 스레드 풀 → 메인 스레드 마샬링 펌프
            while (_mainThreadQueue.TryDequeue(out Action action))
            {
                action();
            }
        }

        private async Task RequestAsync(string payload)
        {
            try
            {
                using (ClientWebSocket socket = new ClientWebSocket())
                using (CancellationTokenSource cts =
                    new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds)))
                {
                    await socket.ConnectAsync(new Uri(_serverUrl), cts.Token);
                    await socket.SendAsync(
                        new ArraySegment<byte>(Encoding.UTF8.GetBytes(payload)),
                        WebSocketMessageType.Text, true, cts.Token);

                    string reply = await VoiceWsUtil.ReceiveTextAsync(socket, cts.Token);
                    if (string.IsNullOrEmpty(reply))
                    {
                        throw new InvalidOperationException("서버가 응답 없이 연결을 닫았습니다.");
                    }

                    SttResponse response = JsonUtility.FromJson<SttResponse>(reply);
                    if (response == null || response.type != "transcript")
                    {
                        throw new InvalidOperationException($"예상 밖 응답: {reply}");
                    }

                    // 정규화 텍스트 우선, 없으면 원문 (서버 구버전 방어)
                    string text = string.IsNullOrEmpty(response.normalized)
                        ? response.text
                        : response.normalized;
                    _mainThreadQueue.Enqueue(() => OnTranscript?.Invoke(text));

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
                Interlocked.Exchange(ref _inFlight, 0);
            }
        }
    }
}
