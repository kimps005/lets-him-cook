using System;
using System.Collections;
using AI.Teleop.Core;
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

        [Header("응답 대기 템포")]
        [Tooltip("맞장구 시작 지연(초) — 사람 반응 속도를 흉내내 기계적 즉답감을 없앤다")]
        [SerializeField] private float _ackDelaySeconds = 0.3f;
        [Tooltip("재생 큐가 빈 채 이 시간(초)이 지나면 틈새 필러로 침묵을 메운다")]
        [SerializeField] private float _gapGraceSeconds = 0.45f;
        [Tooltip("응답 1건을 기다리는 동안 틈새 필러 최대 재생 횟수")]
        [SerializeField] private int _maxGapFillers = 2;

        /// <summary>STT 인식 텍스트(숫자 정규화 적용 후). 메인 스레드에서 호출된다.</summary>
        public event Action<string> TranscriptReceived;

        private MicCaptureSource _mic;
        private SttStreamClient _stt;
        private TtsStreamClient _tts;
        private TtsAudioPlayer _player;
        private VoiceFallbackPlayer _fallback;
        private QwenDialogueClient _dialogue; // 선택적 — 없으면 일반 대화만 비활성화한다
        private QwenVoiceTaskPlanner _taskPlanner; // Maps 전용 — STT를 FSM 작업 계획으로 변환한다
        private VoiceServeBridge _serveBridge; // 선택적 — 구조화 계획의 실행 라우터
        private bool _taskPlannerSubscribed;

        // 틈새 필러 상태 — 맞장구가 끝났는데 응답 오디오가 아직 안 온 침묵 구간 감시
        private bool _awaitingReply;
        private float _gapSilenceSeconds;
        private int _gapFillersPlayed;

        private void Awake()
        {
            _mic = GetComponent<MicCaptureSource>();
            _stt = GetComponent<SttStreamClient>();
            _tts = GetComponent<TtsStreamClient>();
            _player = GetComponent<TtsAudioPlayer>();
            _fallback = GetComponent<VoiceFallbackPlayer>();
            _dialogue = GetComponent<QwenDialogueClient>();
            _taskPlanner = GetComponent<QwenVoiceTaskPlanner>();
            _serveBridge = GetComponent<VoiceServeBridge>();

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
            _tts.OnAudioChunk += HandleReplyChunkArrived;
            _tts.OnError += HandleVoiceError;
            if (_dialogue != null)
            {
                _dialogue.OnReply += Speak;
                _dialogue.OnError += HandleVoiceError;
            }
            SubscribeTaskPlanner();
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
            _tts.OnAudioChunk -= HandleReplyChunkArrived;
            _tts.OnError -= HandleVoiceError;
            if (_dialogue != null)
            {
                _dialogue.OnReply -= Speak;
                _dialogue.OnError -= HandleVoiceError;
            }
            UnsubscribeTaskPlanner();
        }

        /// <summary>
        /// Maps 부트스트랩이 런타임으로 조립한 text VLM planner를 연결한다.
        /// 이미 활성화된 리그에도 즉시 이벤트를 배선한다.
        /// </summary>
        public void AttachTaskPlanner(QwenVoiceTaskPlanner taskPlanner)
        {
            if (_taskPlanner == taskPlanner)
            {
                SubscribeTaskPlanner();
                return;
            }

            UnsubscribeTaskPlanner();
            _taskPlanner = taskPlanner;
            SubscribeTaskPlanner();
        }

        /// <summary>대사 1건을 TTS로 발화한다. 문장 단위로 스트리밍 재생된다.</summary>
        public void Speak(string text)
        {
            _tts.Speak(text);
        }

        private void Update()
        {
            WatchReplyGap();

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

        /// <summary>
        /// 틈새 필러 감시 — 맞장구는 끝났는데 응답 오디오가 아직 안 왔을 때의 침묵을
        /// "음…" 류 필러로 메운다. _gapGraceSeconds가 맞장구 지연(_ackDelaySeconds)보다
        /// 커야 맞장구 시작 전에 필러가 끼어들지 않는다.
        /// </summary>
        private void WatchReplyGap()
        {
            if (!_awaitingReply || _player.IsSpeaking)
            {
                _gapSilenceSeconds = 0f;
                return;
            }
            _gapSilenceSeconds += Time.deltaTime;
            if (_gapSilenceSeconds < _gapGraceSeconds || _gapFillersPlayed >= _maxGapFillers)
            {
                return;
            }
            _fallback.PlayFiller();
            _gapFillersPlayed++;
            _gapSilenceSeconds = 0f;
        }

        private void HandleMicCaptured(float[] samples, int sampleRate)
        {
            // 즉답 맞장구 — 인식·응답이 도는 수 초를 체감 0초로 만든다. 단 사람 반응
            // 속도만큼(_ackDelaySeconds) 늦춰 기계적 즉답감을 없앤다 (템포 보정).
            // 진짜 응답 오디오는 같은 재생 큐의 뒤에 자연히 이어진다.
            StartCoroutine(PlayAckAfterDelay());
            _awaitingReply = _dialogue != null || _taskPlanner != null;
            _gapSilenceSeconds = 0f;
            _gapFillersPlayed = 0;
            _stt.SendAudio(samples, sampleRate);
        }

        private IEnumerator PlayAckAfterDelay()
        {
            yield return new WaitForSeconds(_ackDelaySeconds);
            _fallback.PlayAck();
        }

        private void HandleReplyChunkArrived(float[] samples, int sampleRate)
        {
            // 응답 오디오 첫 도달 — 이후 침묵은 문장 사이 간격이므로 필러를 끼우지 않는다
            _awaitingReply = false;
        }

        private void HandleTranscript(string text)
        {
            Debug.Log($"[AiVoiceRig] STT 인식: \"{text}\"");
            TranscriptReceived?.Invoke(text);
            // Maps 공식 경로는 STT 텍스트를 먼저 VLM 작업 계획으로 변환한다.
            // planner가 있으면 문자열 키워드 브리지를 직접 호출하지 않아 FSM이 유일한
            // 작업 전이 권한을 갖는다.
            if (_taskPlanner != null)
            {
                _taskPlanner.Plan(text);
                return;
            }

            // planner가 없는 샌드박스·구버전 프리팹은 기존 브리지를 호환 경로로 유지한다.
            if (_serveBridge != null && _serveBridge.TryHandleTranscript(text))
            {
                return;
            }
            // 4단계 ① 대화 축: 인식 텍스트를 페르소나 응답으로 잇는다 (응답은 OnReply → Speak)
            if (_dialogue != null)
            {
                _dialogue.Ask(text);
            }
        }

        private void HandleTaskPlan(VoiceTaskPlan plan)
        {
            if (plan == null)
            {
                HandleTaskPlannerError("빈 작업 계획");
                return;
            }

            if (_serveBridge != null && _serveBridge.TryHandleTaskPlan(plan))
            {
                return;
            }

            // 작업과 무관한 발화만 기존 페르소나 대화축으로 보낸다.
            if (plan.Task == VoiceCommandKind.None && _dialogue != null)
            {
                _dialogue.Ask(plan.SourceText);
                return;
            }

            HandleTaskPlannerError("작업 계획을 실행할 Maps 라우터가 없습니다.");
        }

        private void HandleTaskPlannerError(string reason)
        {
            _awaitingReply = false;
            Debug.LogWarning($"[AiVoiceRig] VLM 작업 계획 오류: {reason}");
            Speak("음성 명령을 이해하지 못했어요.");
        }

        private void SubscribeTaskPlanner()
        {
            if (_taskPlannerSubscribed || _taskPlanner == null || !isActiveAndEnabled)
            {
                return;
            }

            _taskPlanner.OnPlan += HandleTaskPlan;
            _taskPlanner.OnError += HandleTaskPlannerError;
            _taskPlannerSubscribed = true;
        }

        private void UnsubscribeTaskPlanner()
        {
            if (!_taskPlannerSubscribed || _taskPlanner == null)
            {
                return;
            }

            _taskPlanner.OnPlan -= HandleTaskPlan;
            _taskPlanner.OnError -= HandleTaskPlannerError;
            _taskPlannerSubscribed = false;
        }

        private void HandleVoiceError(string reason)
        {
            // ADR-3: 침묵 대신 폴백 대사 — 원인은 로그로만 노출.
            // 오류 대사가 응답을 대신하므로 틈새 필러 감시도 함께 끝낸다.
            _awaitingReply = false;
            Debug.LogWarning($"[AiVoiceRig] 음성 서버 오류: {reason}");
            _fallback.PlayError();
        }
    }
}
