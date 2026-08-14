using System;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// AI 음성 리그의 조립 루트(파사드). 같은 프리팹에 붙은 마이크·STT·TTS·재생·폴백
    /// 컴포넌트를 런타임에 찾아 배선한다 — 씬·프리팹 어디에도 직렬화 참조가 없어
    /// 어느 씬이든 프리팹 드래그 한 번으로 이식된다 (팀 결정).
    ///
    /// 외부 접점은 두 개뿐:
    /// - <see cref="TranscriptReceived"/>: STT 인식 텍스트 (추후 Qwen 브리지가 구독)
    /// - <see cref="Speak"/>: 발화 요청 진입점
    /// </summary>
    public class AiVoiceRig : MonoBehaviour
    {
        [Header("샌드박스 검증용 (VoiceSandbox 씬)")]
        [Tooltip("T=디버그 대사 TTS, G=폴백 필러 재생")]
        [SerializeField] private bool _enableDebugHotkeys = true;
        [SerializeField] private string _debugSpeakText = "삼 번 손님, 주문하신 메뉴 나왔습니다. 잠시만 기다려 주세요.";

        /// <summary>STT 인식 텍스트(숫자 정규화 적용 후). 메인 스레드에서 호출된다.</summary>
        public event Action<string> TranscriptReceived;

        private MicCaptureSource _mic;
        private SttStreamClient _stt;
        private TtsStreamClient _tts;
        private TtsAudioPlayer _player;
        private VoiceFallbackPlayer _fallback;
        private QwenDialogueClient _dialogue; // 선택적 — 없으면 STT는 이벤트 중계만 한다

        private void Awake()
        {
            _mic = GetComponent<MicCaptureSource>();
            _stt = GetComponent<SttStreamClient>();
            _tts = GetComponent<TtsStreamClient>();
            _player = GetComponent<TtsAudioPlayer>();
            _fallback = GetComponent<VoiceFallbackPlayer>();
            _dialogue = GetComponent<QwenDialogueClient>(); // 없어도 정상 (대화 기능만 비활성)

            // 방어: 프리팹 구성이 깨졌으면 어떤 컴포넌트가 빠졌는지 즉시 알린다
            if (_mic == null || _stt == null || _tts == null || _player == null || _fallback == null)
            {
                Debug.LogError(
                    "[AiVoiceRig] 프리팹 구성 불완전 — 누락: "
                    + (_mic == null ? "MicCaptureSource " : "")
                    + (_stt == null ? "SttStreamClient " : "")
                    + (_tts == null ? "TtsStreamClient " : "")
                    + (_player == null ? "TtsAudioPlayer " : "")
                    + (_fallback == null ? "VoiceFallbackPlayer" : ""));
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (!enabled)
            {
                return;
            }
            _mic.OnClipCaptured += HandleMicCaptured;
            _stt.OnTranscript += HandleTranscript;
            _stt.OnError += HandleVoiceError;
            _tts.OnAudioChunk += _player.EnqueueSamples;
            _tts.OnError += HandleVoiceError;
            if (_dialogue != null)
            {
                _dialogue.OnReply += Speak;
                _dialogue.OnError += HandleVoiceError;
            }
        }

        private void OnDisable()
        {
            if (_mic == null)
            {
                return;
            }
            _mic.OnClipCaptured -= HandleMicCaptured;
            _stt.OnTranscript -= HandleTranscript;
            _stt.OnError -= HandleVoiceError;
            _tts.OnAudioChunk -= _player.EnqueueSamples;
            _tts.OnError -= HandleVoiceError;
            if (_dialogue != null)
            {
                _dialogue.OnReply -= Speak;
                _dialogue.OnError -= HandleVoiceError;
            }
        }

        /// <summary>대사 1건을 TTS로 발화한다. 문장 단위로 스트리밍 재생된다.</summary>
        public void Speak(string text)
        {
            _tts.Speak(text);
        }

        private void Update()
        {
            if (!_enableDebugHotkeys)
            {
                return;
            }
            // 샌드박스 검증 단축키 — 서버 없이(G) / 서버 왕복(T) 확인용
            if (Input.GetKeyDown(KeyCode.T))
            {
                Speak(_debugSpeakText);
            }
            if (Input.GetKeyDown(KeyCode.G))
            {
                _fallback.PlayFiller();
            }
        }

        private void HandleMicCaptured(float[] samples, int sampleRate)
        {
            // 즉답 맞장구 — 인식·응답이 도는 수 초를 체감 0초로 만든다.
            // 진짜 응답 오디오는 같은 재생 큐의 뒤에 자연히 이어진다.
            _fallback.PlayAck();
            _stt.SendAudio(samples, sampleRate);
        }

        private void HandleTranscript(string text)
        {
            Debug.Log($"[AiVoiceRig] STT 인식: \"{text}\"");
            TranscriptReceived?.Invoke(text);
            // 4단계 ① 대화 축: 인식 텍스트를 페르소나 응답으로 잇는다 (응답은 OnReply → Speak)
            if (_dialogue != null)
            {
                _dialogue.Ask(text);
            }
        }

        private void HandleVoiceError(string reason)
        {
            // ADR-3: 침묵 대신 폴백 대사 — 원인은 로그로만 노출
            Debug.LogWarning($"[AiVoiceRig] 음성 서버 오류: {reason}");
            _fallback.PlayError();
        }
    }
}
