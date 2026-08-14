using System.Collections;
using System.Text.RegularExpressions;
using Scripts;
using Scripts.ServeMode.Demo;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// 음성 명령 → 하이브리드 서빙 파이프라인 브리지 (4단계 ② — ai_prd.md §4.9).
    ///
    /// STT 정규화 텍스트에서 서빙 의도를 결정적 키워드로 검출하고, §4.9 번호 우선순위
    /// 정책(음성 번호 우선, 배선대 불일치 시 실행 보류 + 사용자 재확인)을 적용한 뒤
    /// <see cref="DemoServeDirector.RunOneCycle"/>을 발차한다.
    ///
    /// 말과 행동은 병렬이다 — 행동은 STT 완료 즉시 출발하고, 복명복창("네, 가져다드릴게요")은
    /// Qwen이 병렬로 생성한다. 단 보류·바쁨처럼 행동이 없는 경우는 브리지가 안내 발화까지
    /// 책임지고 true를 반환해 Qwen 질의를 생략시킨다 (모순 발화 방지).
    ///
    /// 재학습 대비: 기존 게임 코드는 공개 표면만 소비한다 — RunOneCycle / IsDemoRunning /
    /// EnsureReady / ServingMat.CurrentTray / TrayOrderTag.Number / ServingTray.HasLoadedItems.
    /// 파이프라인 내부가 바뀌어도 이 표면이 살아 있으면 브리지는 무수정이다.
    /// </summary>
    public class VoiceServeBridge : MonoBehaviour
    {
        [Header("서빙 사이클")]
        [Tooltip("RunOneCycle의 트레이 대기 한도(초) — 브리지가 배선대를 먼저 확인하므로 짧게 둔다")]
        [SerializeField] private float _trayWaitTimeoutSeconds = 10f;

        [Header("발차 연출 (말 먼저, 몸은 반박자 뒤)")]
        [Tooltip("맞장구가 끝나고 진짜 응답(TTS 스트림) 재생이 시작된 뒤 이 시간(초) 지나서 움직인다")]
        [SerializeField] private float _actionDelayAfterSpeechSeconds = 0.1f;
        [Tooltip("응답 오디오가 이 시간(초) 안에 안 오면(서버 장애 등) 발화 없이 그냥 출발한다")]
        [SerializeField] private float _speechWaitTimeoutSeconds = 8f;

        // 서빙 의도 동사 — 오탐(멋대로 서빙 출발)이 미탐보다 해로우므로 보수적 집합을 유지한다
        private static readonly string[] SERVE_KEYWORDS = { "서빙", "가져다", "갖다", "전달", "배달" };

        // STT 숫자 정규화("삼 번"→"3번") 이후 형태를 잡는다 — 공백 허용은 방어
        private static readonly Regex ORDER_NUMBER = new Regex(@"(\d+)\s*번");

        // TTS는 아라비아 숫자 읽기가 불안정해 대사에는 한글 수사를 쓴다 (tts_service.py 권고)
        private static readonly string[] HANGUL_DIGITS =
            { "", "일", "이", "삼", "사", "오", "육", "칠", "팔", "구" };

        private AiVoiceRig _rig;
        private TtsAudioPlayer _player;
        private ServingMat _mat;
        private DemoServeDirector _director; // 에디터 메뉴 조립 후에야 생기므로 지연 조회
        private bool _cycleRunning;

        private void Awake()
        {
            _rig = GetComponent<AiVoiceRig>();
            _player = GetComponent<TtsAudioPlayer>();

            // 샌드박스 호환: 배선대가 없는 씬(VoiceSandbox)에서는 스스로 비활성 —
            // 서빙 명령도 일반 잡담으로 흘러가 기존 동작이 100% 유지된다
            _mat = FindFirstObjectByType<ServingMat>();
            if (_mat == null)
            {
                Debug.Log("[VoiceServeBridge] 배선대(ServingMat) 없는 씬 — 서빙 브리지 비활성.");
                enabled = false;
            }
        }

        /// <summary>
        /// STT 인식 텍스트를 처리한다. true를 반환하면 브리지가 안내 발화까지 책임진 것이므로
        /// 호출부(AiVoiceRig)는 Qwen 질의를 생략해야 한다 — 보류/바쁨 안내와 Qwen의
        /// "가져다드릴게요"가 모순되는 것을 막는다. 행동이 정상 발차된 경우는 false를
        /// 반환해 복명복창이 병렬로 이어지게 한다.
        /// </summary>
        public bool TryHandleTranscript(string text)
        {
            if (!enabled || string.IsNullOrEmpty(text) || !HasServeIntent(text))
            {
                return false; // 서빙 의도 없음 — 기존 대화 흐름 그대로
            }

            // 중복 발차 방지 — 직전 명령의 사이클이나 F9 데모 루프가 도는 중이면 드롭
            if (_cycleRunning || (_director != null && _director.IsDemoRunning))
            {
                Say("지금 가고 있어요, 사장님!");
                return true;
            }

            int voiceNumber = ParseOrderNumber(text);
            int trayNumber = ReadTrayNumberOnMat(out bool trayLoaded);

            // §4.9 임의 실행 금지: 배선대에 나갈 트레이가 없으면 실행 보류 + 재확인
            if (trayNumber <= 0)
            {
                Say(voiceNumber > 0
                    ? $"사장님, {ToHangul(voiceNumber)} 번 트레이가 배선대에 안 보이는데요?"
                    : "사장님, 배선대에 나갈 트레이가 없는데요?");
                return true;
            }
            if (!trayLoaded)
            {
                Say($"{ToHangul(trayNumber)} 번 트레이가 아직 비어 있는데요?");
                return true;
            }

            // §4.9 음성 번호 우선: 단 배선대 트레이와 다르면 실행 보류 + 재확인
            if (voiceNumber > 0 && voiceNumber != trayNumber)
            {
                Say($"어? 배선대엔 {ToHangul(trayNumber)} 번 트레이가 있는데요, " +
                    $"{ToHangul(voiceNumber)} 번은 안 보여요!");
                return true;
            }

            // 파이프라인 확보 — 디렉터는 에디터 메뉴(음성 리그 부착)가 조립한다
            if (_director == null)
            {
                _director = FindFirstObjectByType<DemoServeDirector>();
            }
            // EnsureReady 없이 사이클 진입 금지 — 배선 검증 + NavMesh 베이크
            // (DemoRehearsalBatch와 동일한 이유: 생략 시 널 참조로 죽는다, 실측).
            // alignRigToStart=false: 배치용 시작 지점 순간이동을 끄고 현 위치에서 걸어가게 한다
            if (_director == null || !_director.EnsureReady(alignRigToStart: false))
            {
                Say("사장님, 아직 서빙 준비가 안 됐어요. 잠시만요!");
                return true;
            }

            _cycleRunning = true; // 연출 대기 중의 재명령도 "지금 가고 있어요"로 드롭한다
            StartCoroutine(LaunchCycleAfterSpeech());
            Debug.Log($"[VoiceServeBridge] 서빙 접수 — 음성 번호 {voiceNumber}, 배선대 {trayNumber} " +
                      "(응답 발화 시작 후 출발)");
            return false; // 복명복창은 Qwen이 생성하고, 몸은 그 발화가 시작된 뒤에 움직인다
        }

        /// <summary>
        /// 발차 연출 — 맞장구가 끝나고 진짜 응답(TTS 스트림) 재생이 **시작**된 뒤
        /// 반박자(_actionDelayAfterSpeechSeconds) 지나서 사이클을 출발시킨다 (사용자 결정:
        /// 말 먼저, 몸은 뒤 — 맞장구 도중에 걸어나가는 부자연스러움 제거). 맞장구·응답이
        /// 같은 재생 큐를 쓰므로 스트림 재생 시작은 맞장구 종료를 함께 보장한다.
        /// Qwen 기각·TTS 장애로 응답 오디오가 안 오면 타임아웃 후 그냥 출발한다.
        /// </summary>
        private IEnumerator LaunchCycleAfterSpeech()
        {
            float waitStarted = Time.time;
            while (!_player.IsStreamedClipPlaying
                   && Time.time - waitStarted < _speechWaitTimeoutSeconds)
            {
                yield return null;
            }
            yield return new WaitForSeconds(_actionDelayAfterSpeechSeconds);

            Debug.Log("[VoiceServeBridge] 서빙 발차");
            yield return _director.RunOneCycle(_trayWaitTimeoutSeconds, HandleCycleDone);
        }

        private void HandleCycleDone(DemoServeDirector.DemoCycleResult result)
        {
            _cycleRunning = false;
            Say(BuildResultLine(result));
        }

        /// <summary>사이클 결과 → 페르소나 보고 대사. detail 분류는 DemoCycleResult 주석 참조.</summary>
        private static string BuildResultLine(DemoServeDirector.DemoCycleResult result)
        {
            if (result.served && !result.wrongServe)
            {
                return $"{ToHangul(result.targetOrderNumber)} 번 손님께 전달 완료했어요!";
            }
            switch (result.detail)
            {
                case "wrong_serve":
                    return "앗... 죄송해요, 엉뚱한 손님께 드린 것 같아요.";
                case "target_left":
                    return "어라, 손님이 자리를 뜨셨어요...";
                case "tray_lost":
                    return "죄송해요, 오다가 트레이를 놓쳤어요...";
                case "pickup_failed":
                    return "트레이가 잘 안 집혀요, 사장님...";
                case "vla_timeout_exhausted":
                case "vla_target_search_timeout":
                    return "죄송해요, 손님을 못 찾겠어요...";
                case "mat_navigate_failed":
                case "anchor_navigate_failed":
                    return "길이 막혔어요, 사장님...";
                case "tray_wait_timeout":
                    return "배선대에서 트레이를 못 받았어요...";
                default:
                    return "죄송해요, 이번엔 실패했어요...";
            }
        }

        private static bool HasServeIntent(string text)
        {
            foreach (string keyword in SERVE_KEYWORDS)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }
            return false;
        }

        private static int ParseOrderNumber(string text)
        {
            Match match = ORDER_NUMBER.Match(text);
            return match.Success && int.TryParse(match.Groups[1].Value, out int number)
                ? number
                : -1;
        }

        /// <summary>배선대 위 트레이의 번호. 트레이가 없거나 번호 미배정이면 -1.</summary>
        private int ReadTrayNumberOnMat(out bool trayLoaded)
        {
            trayLoaded = false;
            ServingTray tray = _mat != null ? _mat.CurrentTray : null;
            if (tray == null)
            {
                return -1;
            }
            trayLoaded = tray.HasLoadedItems;
            TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
            return tag != null ? tag.Number : -1;
        }

        private static string ToHangul(int number)
        {
            if (number >= 1 && number <= 9)
            {
                return HANGUL_DIGITS[number];
            }
            if (number >= 10 && number <= 19)
            {
                return number == 10 ? "십" : "십" + HANGUL_DIGITS[number - 10];
            }
            return number.ToString();
        }

        private void Say(string line)
        {
            Debug.Log($"[VoiceServeBridge] {line}");
            if (_rig != null)
            {
                _rig.Speak(line);
            }
        }
    }
}
