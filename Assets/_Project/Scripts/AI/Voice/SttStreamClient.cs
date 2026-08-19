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
    /// 인식·정규화된 텍스트를 받는다.
    ///
    /// 연결 수명: <b>상시 연결</b> — Start에서 미리 열고 발화 간 재사용한다.
    /// 원격 서버(해외 리전) 실측에서 요청당 재연결의 핸드셰이크 왕복이 지연의
    /// 최대 항목(~1.5초)이었기 때문. 끊겨 있으면 요청 시점에 1회 재연결을 시도한다.
    /// 요청은 한 번에 1건만 진행되므로 수신 펌프 없이 송신→수신 순차 처리로 충분하다.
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
        private ClientWebSocket _socket;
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

        private void Start()
        {
            // 워밍업 선연결 — 첫 발화가 핸드셰이크 비용을 내지 않게 한다
            _ = WarmupAsync();
        }

        private void OnDestroy()
        {
            DisposeSocket();
        }

        /// <summary>녹음 샘플 1건을 서버로 보낸다. 이전 요청이 진행 중이면 버린다(중복 발화 방지).</summary>
        public void SendAudio(float[] samples, int sampleRate)
        {
            if (samples == null || samples.Length == 0)
            {
                return;
            }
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
                // 워밍업 실패는 치명적이지 않다 — 첫 발화 때 재시도된다
                Debug.LogWarning($"[SttStreamClient] 선연결 실패(무해): {e.Message}");
            }
        }

        /// <summary>연결이 없거나 닫혀 있으면 새로 연다. 요청 직렬화(_inFlight) 하에서만 호출된다.</summary>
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

        private async Task RequestAsync(string payload)
        {
            try
            {
                string reply = await SendAndReceiveAsync(payload, retryOnce: true);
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

        /// <summary>
        /// 상시 소켓으로 송신 후 응답 1건을 받는다. 유휴 중 프록시가 소켓을 끊었을 수 있으므로
        /// 실패 시 소켓을 버리고 <b>딱 한 번</b> 재연결·재시도한다.
        /// </summary>
        private async Task<string> SendAndReceiveAsync(string payload, bool retryOnce)
        {
            using (CancellationTokenSource cts =
                new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds)))
            {
                try
                {
                    await EnsureConnectedAsync(cts.Token);
                    await _socket.SendAsync(
                        new ArraySegment<byte>(Encoding.UTF8.GetBytes(payload)),
                        WebSocketMessageType.Text, true, cts.Token);
                    string reply = await VoiceWsUtil.ReceiveTextAsync(_socket, cts.Token);
                    if (string.IsNullOrEmpty(reply))
                    {
                        throw new InvalidOperationException("서버가 응답 없이 연결을 닫았습니다.");
                    }
                    return reply;
                }
                catch (Exception) when (retryOnce)
                {
                    DisposeSocket();
                    return await SendAndReceiveAsync(payload, retryOnce: false);
                }
            }
        }
    }
}
