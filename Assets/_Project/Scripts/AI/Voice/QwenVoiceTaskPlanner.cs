using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AI.Teleop.Core;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// STT transcript를 Maps 작업 계획으로 변환하는 text VLM 클라이언트다.
    /// VLM은 작업 종류와 FSM 진입 단계만 결정하고, 실제 이동·상호작용은 실행하지 않는다.
    /// </summary>
    public sealed class QwenVoiceTaskPlanner : MonoBehaviour
    {
        [Header("서버")]
        [SerializeField] private string _baseUrl =
            "https://teamechu--qwen-vlm-serve-serve.modal.run/v1";
        [SerializeField] private string _model = "Qwen/Qwen3-VL-8B-Instruct";
        [SerializeField] private float _timeoutSeconds = 20f;

        [Header("작업 계획 계약")]
        [SerializeField, TextArea(8, 16)] private string _systemPrompt =
            "너는 식당 게임의 음성 작업 계획기다. STT 텍스트를 읽고 JSON 하나만 반환한다. " +
            "절대로 이동·상호작용을 직접 실행하거나 설명을 붙이지 않는다.\n" +
            "허용 task: serve, collect_and_return_tray, cancel, status, none.\n" +
            "serve의 initialStage는 반드시 PICKUP_SERVING_TRAY, " +
            "collect_and_return_tray의 initialStage는 반드시 SEARCH_EMPTY_TRAY, " +
            "cancel/status/none의 initialStage는 NONE이다.\n" +
            "서빙·수거 외 대화는 none으로 반환한다. 주문 번호를 음성에서 확실히 들었으면 " +
            "1부터 15 사이 숫자를 orderNumber에 넣고, 없으면 -1을 넣는다.\n" +
            "반환 형식: {\"task\":\"serve|collect_and_return_tray|cancel|status|none\", " +
            "\"initialStage\":\"PICKUP_SERVING_TRAY|SEARCH_EMPTY_TRAY|NONE\", " +
            "\"orderNumber\":-1}";

        /// <summary>검증된 작업 계획이 메인 스레드에서 전달된다.</summary>
        public event Action<VoiceTaskPlan> OnPlan;

        /// <summary>네트워크·파싱·계약 오류가 메인 스레드에서 전달된다.</summary>
        public event Action<string> OnError;

        private static readonly HttpClient SharedHttp = new HttpClient();
        private readonly ConcurrentQueue<Action> _mainThreadQueue =
            new ConcurrentQueue<Action>();
        private int _inFlight;

        [Serializable]
        private sealed class ChatMessage
        {
            public string role;
            public string content;
        }

        [Serializable]
        private sealed class ChatRequest
        {
            public string model;
            public ChatMessage[] messages;
            public int max_tokens;
            public float temperature;
        }

        [Serializable]
        private sealed class ChatChoice
        {
            public ChatMessage message;
        }

        [Serializable]
        private sealed class ChatResponse
        {
            public ChatChoice[] choices;
        }

        /// <summary>
        /// STT 텍스트 한 건을 VLM에 보낸다. 이전 계획 생성 중이면 새 요청은 버린다.
        /// </summary>
        public void Plan(string transcript)
        {
            if (string.IsNullOrWhiteSpace(transcript))
            {
                return;
            }
            if (Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0)
            {
                Debug.LogWarning("[QwenVoiceTaskPlanner] 이전 작업 계획 생성 중 — 이번 발화를 버립니다.");
                return;
            }

            string boundedTranscript = transcript.Trim();
            if (boundedTranscript.Length > 200)
            {
                boundedTranscript = boundedTranscript.Substring(0, 200);
            }

            string payload = JsonUtility.ToJson(new ChatRequest
            {
                model = _model,
                messages = new[]
                {
                    new ChatMessage { role = "system", content = _systemPrompt },
                    new ChatMessage { role = "user", content = boundedTranscript },
                },
                max_tokens = 96,
                temperature = 0f,
            });
            _ = RequestAsync(payload, boundedTranscript);
        }

        private void Update()
        {
            while (_mainThreadQueue.TryDequeue(out Action action))
            {
                action();
            }
        }

        private async Task RequestAsync(string payload, string sourceText)
        {
            try
            {
                using (CancellationTokenSource cts = new CancellationTokenSource(
                    TimeSpan.FromSeconds(_timeoutSeconds)))
                using (HttpRequestMessage request = new HttpRequestMessage(
                    HttpMethod.Post,
                    NormalizeEndpoint(_baseUrl) + "/chat/completions"))
                {
                    request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    request.Headers.TryAddWithoutValidation("Authorization", "Bearer dummy");

                    using (HttpResponseMessage response = await SharedHttp.SendAsync(request, cts.Token))
                    {
                        string bodyText = await response.Content.ReadAsStringAsync();
                        if (!response.IsSuccessStatusCode)
                        {
                            throw new InvalidOperationException(
                                $"HTTP {(int)response.StatusCode}: {Truncate(bodyText, 200)}");
                        }

                        ChatResponse parsed = JsonUtility.FromJson<ChatResponse>(bodyText);
                        string content = parsed != null && parsed.choices != null &&
                            parsed.choices.Length > 0 && parsed.choices[0].message != null
                            ? parsed.choices[0].message.content
                            : null;
                        if (string.IsNullOrWhiteSpace(content))
                        {
                            throw new InvalidOperationException("VLM 작업 계획 content가 비어 있습니다.");
                        }

                        if (!VoiceTaskPlan.TryParse(
                            content,
                            sourceText,
                            out VoiceTaskPlan plan,
                            out string parseError))
                        {
                            throw new InvalidOperationException(parseError);
                        }

                        _mainThreadQueue.Enqueue(() =>
                        {
                            Debug.Log(
                                $"[QwenVoiceTaskPlanner] STT→VLM 계획 — text=\"{sourceText}\", " +
                                $"task={plan.Task}, initialStage={plan.InitialStage}, " +
                                $"order={plan.OrderNumber}",
                                this);
                            OnPlan?.Invoke(plan);
                        });
                    }
                }
            }
            catch (Exception exception)
            {
                string reason = exception.Message;
                _mainThreadQueue.Enqueue(() => OnError?.Invoke(reason));
            }
            finally
            {
                Interlocked.Exchange(ref _inFlight, 0);
            }
        }

        private static string NormalizeEndpoint(string value)
        {
            return (value ?? string.Empty).Trim().TrimEnd('/');
        }

        private static string Truncate(string value, int maxLength)
        {
            return string.IsNullOrEmpty(value) || value.Length <= maxLength
                ? value
                : value.Substring(0, maxLength);
        }
    }
}
