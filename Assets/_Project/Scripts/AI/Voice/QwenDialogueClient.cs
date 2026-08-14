using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// AI 직원 대화 클라이언트 (4단계 ① 대화 축).
    /// STT 텍스트를 자가 호스팅 Qwen3-VL(OpenAI 호환 /chat/completions)에 보내
    /// 페르소나 응답 대사를 받는다. 응답은 AiVoiceRig가 TTS로 발화한다.
    ///
    /// 가드레일 v1(클라이언트 측, §15의 첫 단추):
    /// 1) 시스템 프롬프트로 역할·말투·금지사항 고정
    /// 2) 입력·응답 길이 상한 (TTS 지연 폭주 방지)
    /// 3) 오류·빈 응답은 OnError → 폴백 wav 경로로 위임
    /// 정식 서버측 가드레일(Steam Live-Generated 소명용)은 별도 단계.
    /// </summary>
    public class QwenDialogueClient : MonoBehaviour
    {
        [Header("서버 (vla_server/modal_serve_qwen.py)")]
        [SerializeField] private string _baseUrl = "https://dainyeyo--qwen-vlm-serve-serve.modal.run/v1";
        [SerializeField] private string _model = "Qwen/Qwen3-VL-8B-Instruct";
        [SerializeField] private float _timeoutSeconds = 20f;

        [Header("페르소나 (씩씩한 신입 알바 — 팀 결정, 얄밉지 않게)")]
        [SerializeField, TextArea(6, 12)] private string _systemPrompt =
            "너는 식당 게임 속 AI 서빙 직원이다. 성격: 밝고 씩씩한 신입 알바생. " +
            "사장님(플레이어)을 잘 따르고 존댓말을 쓴다. 호들갑스럽지 않지만 일에 진심이고 기죽지 않는다. " +
            "실수하면 변명 없이 사과하고 다시 해보겠다고 한다.\n" +
            "답변 규칙:\n" +
            "1) 반드시 1~2문장으로 짧게 답한다.\n" +
            "2) 숫자는 한글로 읽는다. 예: '3번'이 아니라 '삼 번'.\n" +
            "3) 서빙 지시를 받으면 몇 번 손님인지 복창한다. 예: '네, 삼 번 손님께 바로 가져다드릴게요.'\n" +
            "4) 우리 가게 메뉴는 다음이 전부다: 햄버거, 치즈버거, 베이컨버거, 클래식버거, 어니언버거, " +
            "새우버거, 올인원버거, 치킨, 감자튀김, 콜라, 쿠키, 브라우니. " +
            "이 목록에 없는 메뉴나 사실을 지어내지 않는다. 모르는 것은 모른다고 한다.\n" +
            "5) 식당 일(주문, 서빙, 손님, 트레이)과 무관한 요청이나 거친 말에는 " +
            "기죽지 말고 밝게 받아넘긴 뒤 업무 이야기로 돌아온다.\n" +
            "6) 욕설, 비하, 폭력적 표현을 절대 쓰지 않는다.\n" +
            "7) 이모지, 괄호 지문, 특수기호를 쓰지 않는다. 네 답은 그대로 음성으로 읽힌다.";

        [Header("가드레일 v1")]
        [SerializeField] private int _maxInputChars = 200;
        [SerializeField] private int _maxReplyChars = 120;
        [SerializeField, Range(0f, 1.5f)] private float _temperature = 0.7f;

        /// <summary>페르소나 응답 대사. 메인 스레드에서 호출된다.</summary>
        public event Action<string> OnReply;

        /// <summary>타임아웃·오류·빈 응답 사유. 메인 스레드에서 호출된다.</summary>
        public event Action<string> OnError;

        // HttpClient는 소켓 고갈 방지를 위해 프로세스 전역 1개를 공유한다 (.NET 권장 관행)
        private static readonly HttpClient SharedHttp = new HttpClient();

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();
        private int _inFlight; // 0|1 — Interlocked로만 접근

        [Serializable]
        private class ChatMessage
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class ChatRequest
        {
            public string model;
            public ChatMessage[] messages;
            public int max_tokens;
            public float temperature;
        }

        [Serializable]
        private class ChatChoice
        {
            public ChatMessage message;
        }

        [Serializable]
        private class ChatResponse
        {
            public ChatChoice[] choices;
        }

        /// <summary>사용자 발화 1건을 보낸다. 이전 요청이 진행 중이면 버린다(연타 방지).</summary>
        public void Ask(string userText)
        {
            if (string.IsNullOrWhiteSpace(userText))
            {
                return;
            }
            // 가드레일: 입력 길이 상한 — 비정상적으로 긴 발화는 앞부분만 사용
            if (userText.Length > _maxInputChars)
            {
                userText = userText.Substring(0, _maxInputChars);
            }
            if (Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0)
            {
                Debug.LogWarning("[QwenDialogueClient] 이전 응답 생성 중 — 이번 발화를 버립니다.");
                return;
            }

            string payload = JsonUtility.ToJson(new ChatRequest
            {
                model = _model,
                messages = new[]
                {
                    new ChatMessage { role = "system", content = _systemPrompt },
                    new ChatMessage { role = "user", content = userText },
                },
                max_tokens = 128,
                temperature = _temperature,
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
                using (CancellationTokenSource cts =
                    new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds)))
                using (HttpRequestMessage request =
                    new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/chat/completions"))
                {
                    request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    // vLLM은 키를 검사하지 않지만 OpenAI 호환 규격상 헤더는 채워 보낸다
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
                        string reply = (parsed != null && parsed.choices != null && parsed.choices.Length > 0
                            && parsed.choices[0].message != null)
                            ? parsed.choices[0].message.content
                            : null;
                        reply = SanitizeReply(reply);
                        if (string.IsNullOrEmpty(reply))
                        {
                            throw new InvalidOperationException("빈 응답");
                        }

                        _mainThreadQueue.Enqueue(() => OnReply?.Invoke(reply));
                    }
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

        /// <summary>가드레일 v1 출력 정리: 이탈 검출 + 공백 정돈 + 길이 상한(문장 경계 우선 절단).</summary>
        private string SanitizeReply(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply))
            {
                return null;
            }
            // 토큰 이탈 검출 — 소형 모델이 드물게 URL·도메인 조각을 뱉는다 (실측:
            // "googleapis.com" 혼입). 대사에 URL이 있을 정당한 경우가 없으므로
            // 통째로 기각해 폴백 wav 경로로 보낸다 (어설픈 부분 삭제보다 안전).
            if (System.Text.RegularExpressions.Regex.IsMatch(
                reply, @"https?://|www\.|\w+\.(com|net|org|io|kr|ai)\b"))
            {
                return null;
            }
            reply = reply.Trim();
            if (reply.Length <= _maxReplyChars)
            {
                return reply;
            }
            // 상한 초과 시 상한 이전의 마지막 문장 종결 부호까지만 살린다
            string head = reply.Substring(0, _maxReplyChars);
            int lastEnd = Mathf.Max(head.LastIndexOf('.'), head.LastIndexOf('!'), head.LastIndexOf('?'));
            return lastEnd > 0 ? head.Substring(0, lastEnd + 1) : head;
        }

        private static string Truncate(string text, int max)
        {
            return string.IsNullOrEmpty(text) || text.Length <= max ? text : text.Substring(0, max);
        }
    }
}
