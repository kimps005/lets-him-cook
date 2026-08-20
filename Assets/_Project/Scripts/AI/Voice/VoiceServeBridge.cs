using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Gameplay;
using AI.Maps;
using AI.Teleop.Core;
using Scripts;
using Scripts.ServeMode.Demo;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace AI.Voice
{
    /// <summary>
    /// 음성 명령 → 서빙 연동 브리지.
    ///
    /// **모드 자동 감지**:
    /// - **ServeMode**: DemoServeDirector 발견 → RunOneCycle 호출 (기존 13단계 로직)
    /// - **Maps**: InteractionSystem 발견 → TakeTray/Serve 호출 (신규 14단계 로직)
    ///
    /// STT 정규화 텍스트에서 서빙 의도를 결정적 키워드로 검출, §4.9 번호 우선순위
    /// 정책(배선대 대조)을 적용 뒤 발차.
    ///
    /// 발차 연출: 응답 TTS 재생 시작(맞장구 후) → 0.1초 뒤 몸 이동 (말 먼저, 몸은 반박자 뒤).
    /// </summary>
    public class VoiceServeBridge : MonoBehaviour
    {
        [Header("발차 연출 (말 먼저, 몸은 반박자 뒤)")]
        [Tooltip("맞장구가 끝나고 진짜 응답(TTS 스트림) 재생이 시작된 뒤 이 시간(초) 지나서 움직인다")]
        [SerializeField] private float _actionDelayAfterSpeechSeconds = 0.1f;
        [Tooltip("응답 오디오가 이 시간(초) 안에 안 오면(서버 장애 등) 발화 없이 그냥 출발한다")]
        [SerializeField] private float _speechWaitTimeoutSeconds = 8f;

        // 서빙 의도 동사 — 보수적 집합
        private static readonly string[] SERVE_KEYWORDS = { "서빙", "가져다", "갖다", "전달", "배달" };
        // 이동만(서빙 아님) 의도 — 서빙 키워드와 겹치지 않는 구절만 골라 오탐을 막는다(Maps 전용)
        // 배선대 이동 — **모든 항목이 "배선대"를 포함한다(불변식)**. 이 덕분에
        // "배선대 앞으로 와줘"처럼 호출 표현이 섞여도 배선대를 먼저 검사해 정확히 갈리고,
        // "나한테 와줘"가 배선대에 잘못 걸리는 일이 없다.
        // 예외는 "이동해" 하나 — 목적지를 말하지 않은 경우의 기본값이다(기존 동작 보존).
        private static readonly string[] MOVE_ONLY_KEYWORDS =
            {
                "배선대로 가", "배선대로 와", "배선대 앞", "배선대 가", "배선대에 가",
                "이동해",
            };
        // 플레이어 호출 — "이리 와"류는 뜻으로 보면 배선대가 아니라 사장님 쪽이므로
        // 15단계에서 배선대에 묶여 있던 것을 이쪽으로 옮겼다(사용자 결정, 2026-08-19).
        private static readonly string[] COME_KEYWORDS =
            {
                "이리 와", "이리로", "여기로", "와줘", "앞으로 와",
                "나한테", "내 쪽", "내쪽", "나 있는", "내가 있는",
            };
        // 빈 트레이 치우기 의도 — "치워"와 "치우"는 서로 부분문자열이 아니라 둘 다 필요하다
        // ("치워줘"/"치우고" 양쪽 어미를 모두 잡기 위함). Maps 전용.
        private static readonly string[] CLEAN_KEYWORDS = { "치워", "치우", "정리" };
        // 중단 의도 — 사이클 도중에도 받아야 하므로 의도 분기의 맨 앞에서 검사한다.
        private static readonly string[] CANCEL_KEYWORDS = { "잠깐", "멈춰", "그만", "스톱" };
        // 현황 보고 의도 — 이동이 없는 읽기 전용 명령.
        private static readonly string[] STATUS_KEYWORDS =
            { "현황", "상황", "뭐 있어", "몇 개", "남았어" };
        // 연속 서빙 표지 — 서빙 키워드에 이 말이 붙으면 단건이 아니라 배치로 해석한다.
        // "다"는 "가져다"에도 들어 있어 단독으로 쓰면 오탐이므로 구절로 제한한다.
        private static readonly string[] BATCH_KEYWORDS = { "전부", "모두", "다 서빙" };
        private static readonly Regex ORDER_NUMBER = new Regex(@"(\d+)\s*번");
        // 2026-08-20: X-VLA-FSM 서빙 경로(MapsVlaServeCoordinator)가 아직 미완성 상태라
        // (병합 커밋 91d60030 "stt/tts 모델 병합 수정 필요") 사용자 요청으로 어제까지
        // 실기동 검증된 스크립트 걷기·전달 경로로 임시 전환한다. 코디네이터가 준비되면
        // 이 상수만 true로 되돌리면 된다 — 아래 두 분기(HandleServeIntent·TryHandleTaskPlan)만 참조한다.
        private const bool USE_VLA_SERVE_COORDINATOR = false;
        // 현황 보고에서 한 번에 읽어 줄 최대 건수 — 넘으면 TTS가 길어져 체감이 나빠진다
        private const int STATUS_SPEAK_LIMIT = 3;
        // 플레이어 위치를 NavMesh 위로 스냅할 때 허용 반경(m) — BuildNavMeshWaypoints와 동일 기준
        private const float PLAYER_SAMPLE_RADIUS = 2f;
        private static readonly string[] HANGUL_DIGITS =
            { "", "일", "이", "삼", "사", "오", "육", "칠", "팔", "구" };

        // ━━━━━━━━━ ServeMode 전용 ━━━━━━━━━
        [Header("ServeMode 전용")]
        [Tooltip("RunOneCycle의 트레이 대기 한도(초)")]
        [SerializeField] private float _trayWaitTimeoutSeconds = 10f;
        private DemoServeDirector _director;
        private bool _isServeMode;

        // ━━━━━━━━━ Maps 전용 (자연스러운 도보 이동 서빙) ━━━━━━━━━
        [Header("Maps 전용 — 도보 이동 (순간이동 금지)")]
        [Tooltip("목표 지점을 향해 몸을 돌리는 속도(도/초)")]
        [SerializeField] private float _walkTurnSpeedDegrees = 200f;
        [Tooltip("손님 도착 판정 거리(m)")]
        [SerializeField] private float _walkArriveDistance = 1.3f;
        [Tooltip("배선대 도착 판정 거리(m) — 손님보다 넉넉하게 잡는다. 배선대·카운터 콜라이더가 " +
                 "1.2m보다 넓어서 좁게 잡으면 도착 판정 전에 콜라이더에 부딪혀 제자리걸음한다")]
        [SerializeField] private float _matArriveDistance = 2.2f;
        [Tooltip("NavMesh 경로 중간 경유점 통과 판정 거리(m) — 최종 목적지보다 좁게 잡아 코너를 자연스럽게 돈다")]
        [SerializeField] private float _walkCornerRadius = 0.5f;
        [Tooltip("한 구간(배선대까지/손님까지) 이동의 최대 허용 시간(초) — 초과 시 포기")]
        [SerializeField] private float _walkTimeoutSeconds = 15f;
        [Tooltip("손님 앞 트레이 배치 지점까지의 거리(m) — 팀 코드 ServingTray._tableDistance와 동일값(0.82m)")]
        [SerializeField] private float _tablePlacementDistance = 0.82f;
        [Tooltip("트레이 배치 폴백 높이(m) — 팀 코드 ServingTray._fallbackTableHeight와 동일값")]
        [SerializeField] private float _tablePlacementHeight = 0.75f;
        [Tooltip("홀 NavMesh 런타임 베이크 시 배선대·좌석 바깥으로 남길 여유(m) — 팀 코드 DemoServeDirector.HALL_BAKE_MARGIN과 동일값")]
        [SerializeField] private float _hallBakeMargin = 3f;

        // ━━━━━━━━━ 공통 ━━━━━━━━━
        private AiVoiceRig _rig;
        private TtsAudioPlayer _player;
        private ServingMat _mat;
        private InteractionSystem _interaction;
        private Actor _aiActor;
        private AI_Movement _aiMovement;
        private NavMeshSurface _hallSurface; // Maps 홀 NavMesh — 런타임 1회 베이크 후 재사용
        private TrayStation _trayStation;    // 빈 트레이 반납처 (Maps 전용)
        private Player_ItemPickup _playerPickup; // 플레이어 위치 기준점 (Maps 전용)
        private bool _cycleRunning;
        private bool _batchRunning;    // 연속 서빙 진행 중 — 개별 사이클 사이의 빈틈을 메운다
        private bool _cancelRequested; // 협조적 취소 플래그 — 걷기 루프와 각 단계가 스스로 확인한다
        private MapsVlaServeCoordinator _mapsVlaCoordinator;

        private void Awake()
        {
            _rig = GetComponent<AiVoiceRig>();
            _player = GetComponent<TtsAudioPlayer>();
            _mat = FindFirstObjectByType<ServingMat>();

            // 모드 감지
            _director = FindFirstObjectByType<DemoServeDirector>();
            _interaction = InteractionSystem.Instance;

            // 배선대가 없는 씬(VoiceSandbox) → 브리지 비활성
            if (_mat == null)
            {
                Debug.Log("[VoiceServeBridge] 배선대(ServingMat) 없음 — 브리지 비활성");
                enabled = false;
                return;
            }

            // 모드 결정 — 씬 이름이 최우선 기준이다. DemoServeDirector 존재만으로 판단하면,
            // ServeMode 전용 구메뉴(Tools/데모 서빙/음성 리그 부착)를 Maps 씬에서 잘못 눌러
            // 디렉터가 조립돼버린 경우(그 메뉴는 AiVoiceRig 중복 검사보다 먼저 디렉터부터
            // 조립한다) Maps에서도 계속 ServeMode/VLA 경로로 빠지는 결함이 있었다(실기동 확인,
            // 2026-08-19 — "5초 픽업 대기"는 VLA 재시도 타이머 _vlaPickupWindowSeconds였다).
            bool inMapsScene =
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Maps";
            _isServeMode = _director != null && !inMapsScene;
            if (inMapsScene && _director != null)
            {
                Debug.LogWarning("[VoiceServeBridge] Maps 씬인데 DemoServeDirector가 있습니다 — " +
                    "ServeMode 구메뉴를 잘못 눌렀을 가능성이 큽니다. Maps 경로로 강제 전환합니다 " +
                    "(다음 플레이부터는 Tools/Maps/음성 시스템 강제 부착만 쓰거나, 자동 부트스트랩만 두세요).");
            }
            if (!_isServeMode && _interaction == null)
            {
                Debug.LogWarning("[VoiceServeBridge] Maps 모드인데 InteractionSystem 없음");
                enabled = false;
                return;
            }

            // Maps 모드에서 AI 직원 역할 객체 찾기
            if (!_isServeMode)
            {
                var aiMovement = FindFirstObjectByType<AI_Movement>();
                _aiMovement = aiMovement;
                _aiActor = aiMovement != null ? aiMovement.GetComponent<Actor>() : null;
                if (_aiActor == null)
                {
                    Debug.LogError("[VoiceServeBridge] Maps 모드: AI 직원 찾기 실패");
                    enabled = false;
                }

                // 빈 트레이 반납처. 없어도 서빙·이동은 정상 동작하므로 브리지를 끄지 않고
                // 치우기 명령만 못 쓰게 둔다(부분 실패 격리).
                _trayStation = FindFirstObjectByType<TrayStation>();
                if (_trayStation == null)
                {
                    Debug.LogWarning("[VoiceServeBridge] TrayStation 없음 — 치우기 명령 비활성");
                }

                // 플레이어 호출("나한테 와")의 목적지 기준점. 위치는 명령 시점에 읽으므로
                // 여기서는 컴포넌트만 캐싱한다.
                _playerPickup = FindFirstObjectByType<Player_ItemPickup>();
                if (_playerPickup == null)
                {
                    Debug.LogWarning("[VoiceServeBridge] 플레이어 없음 — 호출 명령 비활성");
                }
            }

            Debug.Log($"[VoiceServeBridge] 모드 감지: {(_isServeMode ? "ServeMode (RunOneCycle)" : "Maps (InteractionSystem)")}");

            // 플레이 시작 즉시 홀 NavMesh를 굽는다 — 첫 서빙 명령까지 기다리지 않는다.
            // 손님(콜라이더 없음)이 스폰되기 전에 구워도 안전하지만, 어차피 손님은 걷기 영역에
            // 섞이지 않으므로 타이밍 자체는 덜 민감하다(팀 코드 DemoServeDirector 주석 참고).
            if (!_isServeMode && _aiActor != null)
            {
                EnsureHallNavMeshBaked();
            }
        }

        /// <summary>
        /// STT 인식 텍스트를 처리한다. 서빙 의도·이동 의도 어느 쪽도 아니면 false(호출부가
        /// Qwen에게 일반 대화로 넘긴다). 둘 중 하나면 성공·실패 모두 브리지가 안내 발화까지
        /// 직접 책임지고 true를 반환한다 — 복명복창을 Qwen에 맡기면 왕복 지연만큼 응답이
        /// 느려지므로, 결정론적으로 정해지는 이 대사는 Qwen을 거치지 않는다(사용자 결정, 2026-08-19).
        /// </summary>
        public bool TryHandleTranscript(string text)
        {
            if (!enabled || string.IsNullOrEmpty(text))
            {
                return false;
            }
            // 중단은 사이클 도중에 들어오는 명령이므로 무엇보다 먼저 검사한다.
            if (HasCancelIntent(text))
            {
                return HandleCancelIntent();
            }
            if (HasStatusIntent(text))
            {
                return HandleStatusIntent();
            }
            if (HasServeIntent(text))
            {
                return HandleServeIntent(text);
            }
            // 이동 전용 명령("배선대 앞으로 와" 등)은 Maps 모드에서만 의미가 있다 —
            // ServeMode는 이 AI_Movement 기반 도보 경로 자체가 없다.
            if (!_isServeMode && HasMoveOnlyIntent(text))
            {
                return HandleMoveOnlyIntent();
            }
            // 배선대보다 뒤에 둔다 — "배선대 앞으로 와줘"는 배선대가 목적지다.
            if (!_isServeMode && HasComeToPlayerIntent(text))
            {
                return HandleComeToPlayerIntent();
            }
            // 치우기도 Maps 전용 — 도보 이동과 TrayStation 반납이 둘 다 필요하다.
            if (!_isServeMode && HasCleanIntent(text))
            {
                return HandleCleanIntent();
            }
            return false; // 서빙·이동·치우기 의도 없음
        }

        /// <summary>
        /// text VLM이 생성한 구조화 작업 계획을 모드별 실행기로 라우팅한다.
        /// Maps의 서빙·수거는 이 경로에서만 X-VLA-FSM 코디네이터로 전달한다.
        /// </summary>
        public bool TryHandleTaskPlan(VoiceTaskPlan plan)
        {
            if (!enabled || plan == null)
            {
                return false;
            }

            switch (plan.Task)
            {
                case VoiceCommandKind.Serve:
                case VoiceCommandKind.CollectAndReturnTray:
                    if (!_isServeMode && USE_VLA_SERVE_COORDINATOR)
                    {
                        MapsVlaServeCoordinator coordinator = GetMapsVlaServeCoordinator();
                        if (coordinator != null)
                        {
                            return coordinator.TryHandleTaskPlan(plan);
                        }

                        Say("사장님, 작업 모델이 아직 준비되지 않았어요.");
                        return true;
                    }

                    // planner는 Maps에서만 주입되므로 ServeMode에서는 기존 호환 경로를
                    // 사용한다. 이는 Maps 공식 파이프라인에 영향을 주지 않는다.
                    return TryHandleTranscript(plan.SourceText);

                case VoiceCommandKind.Cancel:
                    return HandleCancelIntent();
                case VoiceCommandKind.Status:
                    return HandleStatusIntent();
                case VoiceCommandKind.MoveToServingMat:
                    return !_isServeMode && HandleMoveOnlyIntent();
                case VoiceCommandKind.ComeToPlayer:
                    return !_isServeMode && HandleComeToPlayerIntent();
                case VoiceCommandKind.Clean:
                    return !_isServeMode && HandleCleanIntent();
                case VoiceCommandKind.None:
                default:
                    return false;
            }
        }

        private bool HandleServeIntent(string text)
        {
            // Maps의 공식 서빙 경로는 현재 ServeMode X-VLA-FSM 코어에 위임한다.
            // 이 분기가 활성화되면 아래의 레거시 직접 이동/전달 코루틴은 호출하지 않는다.
            if (!_isServeMode && USE_VLA_SERVE_COORDINATOR)
            {
                MapsVlaServeCoordinator coordinator = GetMapsVlaServeCoordinator();
                if (coordinator != null)
                {
                    return coordinator.TryHandleServeCommand(text);
                }

                Debug.LogError(
                    "[VoiceServeBridge] Maps X-VLA 코디네이터가 없어 직접 전달 경로를 실행하지 않습니다.",
                    this);
                Say("사장님, 서빙 모델이 아직 준비되지 않았어요.");
                return true;
            }

            // 중복 발차 방지
            if (IsBusy())
            {
                Say("지금 가고 있어요, 사장님!");
                return true;
            }

            // "다 서빙해"/"전부 서빙" — 배선대에 트레이가 올라오는 대로 연속 처리한다.
            // ServeMode에는 배치 개념이 없으므로 Maps에서만 분기한다.
            if (!_isServeMode && HasBatchIntent(text))
            {
                return HandleBatchServeIntent();
            }

            int voiceNumber = ParseOrderNumber(text);
            int trayNumber = ReadTrayNumberOnMat(out bool trayLoaded);

            // §4.9 배선대 대조 — 음성에 번호가 없으면(voiceNumber<=0) 배선대 트레이 번호를
            // 그대로 쓴다("서빙해!"만 말해도 되는 번호 생략 경로).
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

            if (voiceNumber > 0 && voiceNumber != trayNumber)
            {
                Say($"어? 배선대엔 {ToHangul(trayNumber)} 번 트레이가 있는데요, " +
                    $"{ToHangul(voiceNumber)} 번은 안 보여요!");
                return true;
            }

            // 복명복창은 Qwen을 거치지 않고 브리지가 직접 즉답한다 — 서빙 명령의 응답 지연은
            // 대부분 Qwen 왕복(네트워크+LLM 추론)이 원인이라, 결정론적으로 정해지는 이 대사까지
            // 그 왕복을 기다릴 이유가 없다(사용자 결정, 2026-08-19). 로컬 TTS 합성만 기다리면 되므로
            // 훨씬 빠르다. true를 반환해 호출부(AiVoiceRig)가 Qwen 질의를 생략하게 한다.
            Say($"네, {ToHangul(trayNumber)} 번 손님께 바로 가져다드릴게요!");

            _cycleRunning = true;
            StartCoroutine(LaunchCycleAfterSpeech(trayNumber));
            Debug.Log($"[VoiceServeBridge] 발차 — 음성 번호 {voiceNumber}, 배선대 {trayNumber}");
            return true; // 복명복창까지 브리지가 책임짐 — Qwen 생략
        }

        /// <summary>
        /// 서빙 없이 배선대 앞까지만 걸어가는 이동 전용 명령("배선대 앞으로 와" 등)을 처리한다.
        /// </summary>
        private bool HandleMoveOnlyIntent()
        {
            if (IsBusy())
            {
                Say("지금 가고 있어요, 사장님!");
                return true;
            }

            Say("네, 배선대로 갈게요!");
            _cycleRunning = true;
            StartCoroutine(LaunchMoveToMatAfterSpeech());
            Debug.Log("[VoiceServeBridge] 이동 전용 발차 — 배선대로");
            return true;
        }

        /// <summary>
        /// 손님이 남긴 빈 트레이를 테이블에서 회수해 트레이 스테이션 스택에 반납하는
        /// 명령("치워줘" 등)을 처리한다. 대상 탐색까지 여기서 끝내고 실패면 즉답으로 끊는다 —
        /// 없는 트레이를 향해 걸어갔다가 되돌아오는 헛걸음을 막기 위함.
        /// </summary>
        private bool HandleCleanIntent()
        {
            if (IsBusy())
            {
                Say("지금 가고 있어요, 사장님!");
                return true;
            }
            if (_trayStation == null)
            {
                Say("사장님, 트레이 놓을 데를 못 찾겠어요...");
                return true;
            }

            ServingTray target = FindNearestEmptyTray();
            if (target == null)
            {
                Say("치울 빈 트레이가 없는데요, 사장님?");
                return true;
            }

            Say("네, 빈 트레이 치울게요!");
            _cycleRunning = true;
            StartCoroutine(LaunchCleanupAfterSpeech(target));
            Debug.Log($"[VoiceServeBridge] 치우기 발차 — 대상 {target.name}");
            return true;
        }

        /// <summary>
        /// "나한테 와" — 명령 시점의 플레이어 위치까지 걸어간다.
        /// 목적지가 NavMesh 밖이면(주방·매장 밖 등 베이크 범위 밖) 걷기 전에 즉답으로 끊는다 —
        /// 그냥 출발하면 직선 폴백으로 벽을 밀며 _walkTimeoutSeconds(15초)를 허비한다.
        /// 목적지는 명령 순간의 좌표로 고정되므로, 그 뒤 사장님이 움직이면 원래 자리로 간다.
        /// </summary>
        private bool HandleComeToPlayerIntent()
        {
            if (IsBusy())
            {
                Say("지금 가고 있어요, 사장님!");
                return true;
            }
            if (_playerPickup == null)
            {
                Say("사장님이 어디 계신지 모르겠어요...");
                return true;
            }

            Vector3 target = _playerPickup.transform.position;
            if (!NavMesh.SamplePosition(target, out NavMeshHit hit,
                                        PLAYER_SAMPLE_RADIUS, NavMesh.AllAreas))
            {
                Say("사장님 계신 데까진 못 가겠어요...");
                Debug.LogWarning($"[VoiceServeBridge] 플레이어 호출 — NavMesh 밖: {target:F1}");
                return true;
            }

            Say("네, 그쪽으로 갈게요!");
            _cycleRunning = true;
            StartCoroutine(LaunchComeToPlayerAfterSpeech(hit.position));
            Debug.Log($"[VoiceServeBridge] 플레이어 호출 발차 — {hit.position:F1}");
            return true;
        }

        /// <summary>단건 사이클이든 연속 서빙이든 지금 몸이 묶여 있으면 true.</summary>
        private bool IsBusy()
        {
            return _cycleRunning || _batchRunning ||
                   GetMapsVlaServeCoordinator()?.IsBusy == true;
        }

        /// <summary>
        /// 진행 중인 사이클을 중단한다. Unity의 StopCoroutine은 finally 실행 시점이
        /// 보장되지 않아 DebugControlSuppressed가 켜진 채 남을 수 있으므로, 강제 종료 대신
        /// 협조적 취소(플래그)를 쓴다 — 걷기 루프와 각 단계가 플래그를 보고 스스로 빠져나오면
        /// finally가 정상 실행되어 조작권과 상태가 확실히 복구된다.
        /// </summary>
        private bool HandleCancelIntent()
        {
            MapsVlaServeCoordinator mapsCoordinator = GetMapsVlaServeCoordinator();
            if (mapsCoordinator != null && mapsCoordinator.IsBusy)
            {
                mapsCoordinator.RequestCancel();
                Say("네, 멈출게요! 트레이는 들고 있을게요.");
                return true;
            }

            if (!IsBusy())
            {
                Say("지금 하는 일 없어요, 사장님!");
                return true;
            }

            _cancelRequested = true;
            // 손에 트레이가 있으면 그대로 들고 선다 — 임의로 내려놓으면 바닥에 뜬 채
            // 남을 수 있어(팀 코드의 배치 로직을 거치지 않으므로) 들고 있는 편이 안전하다.
            Say(_aiMovement != null && _aiMovement.HeldItem != null
                ? "네, 멈출게요! 트레이는 들고 있을게요."
                : "네, 멈출게요!");
            Debug.Log("[VoiceServeBridge] 중단 요청 접수");
            return true;
        }

        private MapsVlaServeCoordinator GetMapsVlaServeCoordinator()
        {
            if (_mapsVlaCoordinator == null)
            {
                _mapsVlaCoordinator = GetComponent<MapsVlaServeCoordinator>();
            }

            return _mapsVlaCoordinator;
        }

        /// <summary>
        /// 대기 손님과 배선대 상태를 읽어 말로 보고한다. 이동이 없는 읽기 전용 명령이라
        /// 사이클 진행 중에도 받는다(바쁨 판정을 하지 않는다).
        /// 발화가 길어지면 TTS 지연이 그대로 체감되므로 최대 3건까지만 읽는다.
        /// </summary>
        private bool HandleStatusIntent()
        {
            var waiting = new List<Customer>();
            foreach (Customer customer in Customer.Active)
            {
                if (customer.State == CustomerState.WaitingForFood &&
                    customer.CurrentOrder != null)
                {
                    waiting.Add(customer);
                }
            }

            int matNumber = ReadTrayNumberOnMat(out bool matLoaded);
            string matLine = matNumber > 0 && matLoaded
                ? $" 배선대엔 {ToHangul(matNumber)} 번 트레이가 나와 있어요!"
                : string.Empty;

            if (waiting.Count == 0)
            {
                Say(matLine.Length > 0
                    ? "기다리는 손님은 없어요." + matLine
                    : "지금은 기다리는 손님 없어요, 사장님!");
                return true;
            }

            // 번호 오름차순 — 사장이 모니터로 보는 순서와 맞춘다
            waiting.Sort((a, b) => a.CurrentOrder.Number.CompareTo(b.CurrentOrder.Number));

            var parts = new List<string>();
            int spoken = Mathf.Min(waiting.Count, STATUS_SPEAK_LIMIT);
            for (int i = 0; i < spoken; i++)
            {
                Order order = waiting[i].CurrentOrder;
                parts.Add($"{ToHangul(order.Number)} 번 {order.GetSummary()}");
            }

            string line = string.Join(", ", parts) + " 기다리세요.";
            if (waiting.Count > spoken)
            {
                line += " 뒤에 몇 분 더 계세요.";
            }
            Say(line + matLine);
            return true;
        }

        /// <summary>
        /// "다 서빙해" — 배선대에 나온 트레이를 손님이 없어질 때까지 연속으로 처리한다.
        /// 트레이가 더 없으면 기다리지 않고 끝낸다(주방이 다음 트레이를 올릴 때까지
        /// 무한정 서 있으면 중단 명령 외에는 빠져나올 길이 없어진다).
        /// </summary>
        private bool HandleBatchServeIntent()
        {
            Say("네, 순서대로 다 돌게요!");
            _batchRunning = true;
            StartCoroutine(LaunchBatchServeAfterSpeech());
            Debug.Log("[VoiceServeBridge] 연속 서빙 발차");
            return true;
        }

        /// <summary>
        /// 발차 연출 공통부 — 응답 TTS 재생이 시작될 때까지 기다렸다가(맞장구 종료 보장)
        /// _actionDelayAfterSpeechSeconds만큼 더 기다린다("말 먼저, 몸은 반박자 뒤").
        /// 응답 오디오가 안 오면(서버 장애 등) 타임아웃 후 발화 없이 진행한다.
        /// </summary>
        private IEnumerator WaitForSpeechStart()
        {
            float waitStarted = Time.time;
            while (!_player.IsStreamedClipPlaying
                   && Time.time - waitStarted < _speechWaitTimeoutSeconds)
            {
                yield return null;
            }
            yield return new WaitForSeconds(_actionDelayAfterSpeechSeconds);
        }

        /// <summary>
        /// 발차 연출 — 응답 TTS 재생 시작 → 0.1초 뒤 서빙 동작.
        /// 모드별로 다른 파이프라인을 실행한다. trayNumber는 Maps 경로(RunMapsServeCycle)에서만 쓰인다.
        /// </summary>
        private IEnumerator LaunchCycleAfterSpeech(int trayNumber)
        {
            yield return WaitForSpeechStart();

            if (_isServeMode)
            {
                // ━━━━━━━━━ ServeMode 경로 ━━━━━━━━━
                if (_director != null && _director.IsDemoRunning)
                {
                    Say("지금 가고 있어요, 사장님!");
                    _cycleRunning = false;
                    yield break;
                }
                if (!_director.EnsureReady(alignRigToStart: false))
                {
                    Say("사장님, 아직 서빙 준비가 안 됐어요.");
                    _cycleRunning = false;
                    yield break;
                }
                yield return _director.RunOneCycle(_trayWaitTimeoutSeconds, result =>
                {
                    _cycleRunning = false;
                    Say(BuildServeModeLine(result));
                });
            }
            else
            {
                // ━━━━━━━━━ Maps 경로: 배선대 → 손님까지 실제로 걸어가 전달 ━━━━━━━━━
                yield return RunMapsServeCycle(trayNumber);
            }
        }

        /// <summary>이동 전용 명령의 발차 연출 — 공통 대기 후 배선대까지만 걷는다(픽업·서빙 없음).</summary>
        private IEnumerator LaunchMoveToMatAfterSpeech()
        {
            yield return WaitForSpeechStart();
            yield return RunMoveToMatCycle();
        }

        /// <summary>배선대 앞까지 걸어가기만 한다 — 트레이 픽업·서빙 없음.</summary>
        private IEnumerator RunMoveToMatCycle()
        {
            bool wasSuppressed = _aiMovement.DebugControlSuppressed;
            _aiMovement.DebugControlSuppressed = true;
            try
            {
                Vector3 matApproach = _mat.transform.position + _mat.transform.forward * 1.2f;
                yield return WalkTowards(matApproach, _matArriveDistance);
                if (_cancelRequested)
                {
                    yield break;
                }
                Say("네, 다 왔어요!");
            }
            finally
            {
                _aiMovement.DebugControlSuppressed = wasSuppressed;
                _cycleRunning = false;
                _cancelRequested = false;
            }
        }

        /// <summary>플레이어 호출의 발차 연출 — 공통 대기 후 지정 좌표까지 걷는다.</summary>
        private IEnumerator LaunchComeToPlayerAfterSpeech(Vector3 destination)
        {
            yield return WaitForSpeechStart();
            yield return RunComeToPlayerCycle(destination);
        }

        /// <summary>플레이어 위치까지 걸어가기만 한다 — 손님 접근과 같은 도착 반경을 쓴다.</summary>
        private IEnumerator RunComeToPlayerCycle(Vector3 destination)
        {
            bool wasSuppressed = _aiMovement.DebugControlSuppressed;
            _aiMovement.DebugControlSuppressed = true;
            try
            {
                yield return WalkTowards(destination, _walkArriveDistance);
                if (_cancelRequested)
                {
                    yield break;
                }
                Say("네, 왔어요 사장님!");
            }
            finally
            {
                _aiMovement.DebugControlSuppressed = wasSuppressed;
                _cycleRunning = false;
                _cancelRequested = false;
            }
        }

        /// <summary>치우기 명령의 발차 연출 — 공통 대기 후 회수 사이클을 돈다.</summary>
        private IEnumerator LaunchCleanupAfterSpeech(ServingTray tray)
        {
            yield return WaitForSpeechStart();
            yield return RunCleanupCycle(tray);
        }

        /// <summary>
        /// 빈 트레이 회수 사이클 — 테이블까지 도보 → 픽업 → 트레이 스테이션까지 도보 →
        /// 스택 반납. 서빙 사이클(RunMapsServeCycle)과 같은 구조이며, 마지막 단계만
        /// 손님 전달 대신 팀 코드의 공개 API TrayStation.ReturnTrayFrom을 호출한다.
        /// 걷는 사이 대상이 사라질 수 있으므로 각 구간 뒤에 재확인한다.
        /// </summary>
        private IEnumerator RunCleanupCycle(ServingTray tray)
        {
            bool wasSuppressed = _aiMovement.DebugControlSuppressed;
            _aiMovement.DebugControlSuppressed = true;
            try
            {
                // ① 빈 트레이가 놓인 테이블까지 걸어간다. 테이블도 배선대처럼 콜라이더가 넓어
                // 손님용 도착 반경(1.3m)으로는 상판에 부딪혀 제자리걸음하므로 _matArriveDistance를 쓴다.
                // TryReceiveItem은 거리 검증이 없는 공개 API라 조금 멀리서 집어도 무방하다.
                if (tray == null)
                {
                    Say("어, 트레이가 없어졌어요, 사장님...");
                    yield break;
                }
                yield return WalkTowards(tray.transform.position, _matArriveDistance);
                if (_cancelRequested)
                {
                    yield break;
                }

                // ② 집는다 — 걷는 동안 플레이어가 먼저 치웠을 수 있으니 다시 확인
                PickupableItem trayItem = tray != null ? tray.GetComponent<PickupableItem>() : null;
                if (trayItem == null)
                {
                    Say("어, 트레이가 없어졌어요, 사장님...");
                    yield break;
                }
                if (!_aiMovement.TryReceiveItem(trayItem))
                {
                    Say("트레이가 잘 안 집혀요, 사장님...");
                    yield break;
                }

                // ③ 트레이 스테이션까지 걸어간다 (카운터라 도착 반경은 배선대와 동일 기준)
                Vector3 stationApproach =
                    _trayStation.transform.position + _trayStation.transform.forward * 1.2f;
                yield return WalkTowards(stationApproach, _matArriveDistance);
                if (_cancelRequested)
                {
                    yield break; // 트레이는 손에 든 채로 멈춘다
                }

                // ④ 스택 맨 위에 반납 — 번호표 초기화·콜라이더 차단은 팀 코드가 알아서 한다
                ActionResult result = _trayStation.ReturnTrayFrom(_aiActor);
                Say(result.Success
                    ? "빈 트레이 정리했어요!"
                    : "어라, 트레이를 제자리에 못 놓겠어요...");
            }
            finally
            {
                _aiMovement.DebugControlSuppressed = wasSuppressed;
                _cycleRunning = false;
                _cancelRequested = false;
            }
        }

        /// <summary>연속 서빙의 발차 연출 — 공통 대기 후 배치 루프를 돈다.</summary>
        private IEnumerator LaunchBatchServeAfterSpeech()
        {
            yield return WaitForSpeechStart();
            yield return RunBatchServeCycle();
        }

        /// <summary>
        /// 배선대에 트레이가 있고 그 번호의 대기 손님이 있는 동안 단건 사이클을 반복한다.
        /// 단건 사이클(RunMapsServeCycle)을 그대로 재사용하므로 전달 성공 대사도 매번 나온다 —
        /// 한 명씩 끝낼 때마다 보고하는 편이 진행 상황을 알기 쉬워 의도한 동작이다.
        /// _batchRunning이 켜져 있어 사이클 사이의 빈틈에 다른 명령이 끼어들지 않는다.
        /// </summary>
        private IEnumerator RunBatchServeCycle()
        {
            int served = 0;
            try
            {
                while (!_cancelRequested)
                {
                    int trayNumber = ReadTrayNumberOnMat(out bool trayLoaded);
                    if (trayNumber <= 0 || !trayLoaded)
                    {
                        break; // 더 나갈 트레이가 없다
                    }
                    if (FindWaitingCustomerByNumber(trayNumber) == null)
                    {
                        break; // 번호에 맞는 대기 손님이 없다
                    }

                    _cycleRunning = true; // 단건 사이클이 자기 종료 시 스스로 내린다
                    yield return RunMapsServeCycle(trayNumber);
                    served++;
                }

                if (_cancelRequested)
                {
                    Say("여기까지 하고 멈췄어요, 사장님.");
                }
                else if (served == 0)
                {
                    Say("지금 나갈 트레이가 없는데요, 사장님?");
                }
                else
                {
                    Say("기다리시던 분들 다 서빙했어요!");
                }
            }
            finally
            {
                _batchRunning = false;
                _cancelRequested = false;
                Debug.Log($"[VoiceServeBridge] 연속 서빙 종료 — {served}건");
            }
        }

        /// <summary>
        /// 손님이 식사를 마치고 테이블에 남긴 빈 트레이 중 AI 직원에게 가장 가까운 것을 찾는다.
        /// 없으면 null. 팀 코드를 수정하지 않고 기존 상태만 읽어 조합한 판정이다:
        /// - TakenFromServingMat: 배선대에서 반출된 트레이만 대상(스택 미사용분·배선대 위 제외).
        /// - !HasLoadedItems: 음식이 남아 있으면 아직 서빙 전 단계다.
        /// - 콜라이더 활성: 서빙 시점에 꺼두었다가(식사 중 회수 방지) 식사가 끝나면 Customer가
        ///   되살린다. 즉 "콜라이더가 켜져 있다 == 식사 종료"이며, 스택에 쌓인 트레이도
        ///   콜라이더가 꺼져 있으므로 이 조건 하나로 함께 걸러진다.
        /// 대상 수가 많아야 씬의 트레이 십여 개라 선형 탐색으로 충분하다(O(n), n≈10).
        /// </summary>
        private ServingTray FindNearestEmptyTray()
        {
            ServingTray nearest = null;
            float nearestSqr = float.MaxValue;
            Vector3 origin = _aiMovement.transform.position;
            PickupableItem held = _aiMovement.HeldItem;

            foreach (ServingTray tray in
                     FindObjectsByType<ServingTray>(FindObjectsSortMode.None))
            {
                if (!tray.TakenFromServingMat || tray.HasLoadedItems)
                {
                    continue;
                }
                if (_mat != null && _mat.CurrentTray == tray)
                {
                    continue;
                }

                PickupableItem item = tray.GetComponent<PickupableItem>();
                if (item == null || item == held)
                {
                    continue;
                }

                Collider trayCollider = tray.GetComponentInChildren<Collider>();
                if (trayCollider == null || !trayCollider.enabled)
                {
                    continue; // 식사 중이거나 스택 안에 있는 트레이
                }

                float sqr = (tray.transform.position - origin).sqrMagnitude;
                if (sqr < nearestSqr)
                {
                    nearestSqr = sqr;
                    nearest = tray;
                }
            }
            return nearest;
        }

        /// <summary>
        /// Maps 경로 — 배선대 트레이를 실제로 집어 손님 앞까지 걸어가 전달한다.
        /// 팀 코드 ServingTray.TryServeFrom은 카메라 조준 + 메뉴 전량 일치를 요구해
        /// (기존 코드 무수정 원칙상 손댈 수 없음) 여기서는 쓰지 않고, 주문 번호만 대조하는
        /// 간이 서빙을 브리지가 직접 수행한다(사용자 결정: 메뉴가 달라도 번호만 맞으면 서빙).
        /// 이동은 AI_Movement의 공개 API(SetMoveInput/RotateBy)만 매 프레임 갱신 — 순간이동 없음.
        /// </summary>
        private IEnumerator RunMapsServeCycle(int trayNumber)
        {
            // 복명복창은 Qwen이 이미 생성한다(QwenDialogueClient 페르소나 규칙 3번 —
            // "네, N 번 손님께 바로 가져다드릴게요" 형태). 여기서 또 말하면 두 번 말하는
            // 꼴이라 체감 응답 시간만 늘어난다 — 실패 시에만 브리지가 직접 말한다.

            Customer target = FindWaitingCustomerByNumber(trayNumber);
            if (target == null)
            {
                _cycleRunning = false;
                Say($"사장님, {ToHangul(trayNumber)} 번 손님을 못 찾겠어요...");
                yield break;
            }

            bool wasSuppressed = _aiMovement.DebugControlSuppressed;
            _aiMovement.DebugControlSuppressed = true;
            try
            {
                // ① 배선대 앞까지 걸어간다
                Vector3 matApproach = _mat.transform.position + _mat.transform.forward * 1.2f;
                yield return WalkTowards(matApproach, _matArriveDistance);
                if (_cancelRequested)
                {
                    yield break; // 중단 안내는 요청 시점에 이미 했다
                }

                // 걷는 동안 배선대 상태가 바뀌었을 수 있으니 도착 후 다시 확인
                ServingTray tray = _mat.CurrentTray;
                TrayOrderTag tag = tray != null ? tray.GetComponent<TrayOrderTag>() : null;
                if (tray == null || tag == null || tag.Number != trayNumber)
                {
                    _cycleRunning = false;
                    Say("어, 트레이가 없어졌어요, 사장님...");
                    yield break;
                }

                // ② 트레이를 손에 든다 (공개 API — ServingMat이 다음 프레임에 반출을 스스로 감지한다)
                PickupableItem trayItem = tray.GetComponent<PickupableItem>();
                if (trayItem == null || !_aiMovement.TryReceiveItem(trayItem))
                {
                    _cycleRunning = false;
                    Say("트레이가 잘 안 집혀요, 사장님...");
                    yield break;
                }

                // ③ 손님 앞까지 걸어간다 (테이블 건너편에서 손님을 마주 보는 지점)
                Vector3 customerApproach =
                    target.transform.position + target.transform.forward * 1.3f;
                yield return WalkTowards(customerApproach, _walkArriveDistance);
                if (_cancelRequested)
                {
                    yield break; // 트레이는 손에 든 채로 멈춘다
                }

                // 걷는 동안 손님이 자리를 떴는지 재확인
                if (target.State != CustomerState.WaitingForFood ||
                    target.CurrentOrder == null || target.CurrentOrder.Number != trayNumber)
                {
                    _aiMovement.TakeHeldItem(); // 손에서라도 내려 다음 명령에 지장 없게
                    _cycleRunning = false;
                    Say("어라, 손님이 자리를 뜨셨어요...");
                    yield break;
                }

                // ④ 번호만 확인하고 전달 (메뉴 불일치는 무시)
                DeliverTrayToCustomer(tray, trayItem, target);
                _cycleRunning = false;
                Say($"{ToHangul(trayNumber)} 번 손님께 전달 완료했어요!");
            }
            finally
            {
                _aiMovement.DebugControlSuppressed = wasSuppressed;
                _cycleRunning = false;
                if (!_batchRunning)
                {
                    _cancelRequested = false; // 배치 중이면 배치 루프가 소비한 뒤 내린다
                }
            }
        }

        /// <summary>대기 중(WaitingForFood)이고 주문 번호가 일치하는 손님을 찾는다. 없으면 null.</summary>
        private static Customer FindWaitingCustomerByNumber(int number)
        {
            foreach (Customer customer in Customer.Active)
            {
                if (customer.State == CustomerState.WaitingForFood &&
                    customer.CurrentOrder != null &&
                    customer.CurrentOrder.Number == number)
                {
                    return customer;
                }
            }
            return null;
        }

        /// <summary>
        /// _aiMovement를 목표 지점까지 걷게 한다 — 순간이동 없음. NavMesh로 경로(코너 목록)를
        /// 먼저 계산해 그 경유점을 순서대로 따라가므로, 목적지까지 직선에 장애물(예: 배선대
        /// 자체 콜라이더)이 걸려도 부딪힌 채 제자리걸음하지 않고 돌아서 간다. 경로 계산이
        /// 실패하면(메시 밖 등) 목적지로 직행하는 직선 이동으로 폴백한다.
        /// 각 구간은 RotateBy(각도 클램프)+SetMoveInput(정면 정렬도 비례 전진)만 쓴다.
        /// <paramref name="finalArriveDistance"/>는 최종 목적지의 도착 판정 거리 — 배선대처럼
        /// 콜라이더가 넓은 대상은 값을 넉넉히 줘야 도착 판정 전에 부딪혀 제자리걸음하지 않는다.
        /// 도착하거나 타임아웃(_walkTimeoutSeconds)이면 멈추고 반환한다.
        /// </summary>
        private IEnumerator WalkTowards(Vector3 destination, float finalArriveDistance)
        {
            Transform body = _aiMovement.transform;
            Vector3[] waypoints = BuildNavMeshWaypoints(body.position, destination);
            float elapsed = 0f;

            for (int i = 0;
                 i < waypoints.Length && elapsed < _walkTimeoutSeconds && !_cancelRequested;
                 i++)
            {
                Vector3 waypoint = waypoints[i];
                bool isFinal = i == waypoints.Length - 1;
                float arriveRadius = isFinal ? finalArriveDistance : _walkCornerRadius;

                while (elapsed < _walkTimeoutSeconds && !_cancelRequested)
                {
                    Vector3 toTarget = waypoint - body.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude <= arriveRadius * arriveRadius)
                    {
                        break;
                    }

                    Vector3 direction = toTarget.normalized;
                    float signedAngle = Vector3.SignedAngle(body.forward, direction, Vector3.up);
                    float turnStep = Mathf.Clamp(
                        signedAngle,
                        -_walkTurnSpeedDegrees * Time.deltaTime,
                        _walkTurnSpeedDegrees * Time.deltaTime);
                    _aiMovement.RotateBy(turnStep);

                    // 목표 방향으로 어느 정도 돌아선 만큼만 전진 — 급회전 중 미끄러지듯 가지 않는다
                    float forwardAlignment = Mathf.Clamp01(Vector3.Dot(body.forward, direction));
                    _aiMovement.SetMoveInput(new Vector2(0f, forwardAlignment));

                    elapsed += Time.deltaTime;
                    yield return null;
                }
            }

            _aiMovement.SetMoveInput(Vector2.zero);
        }

        /// <summary>주방 방향 절단면이 배선대 대기 지점 뒤로 남기는 여유(m) — 팀 코드 KITCHEN_CUT_SLACK과 동일값.</summary>
        private const float KITCHEN_CUT_SLACK = 0.6f;

        /// <summary>출입문(길) 방향 절단면이 최전방 좌석 앞으로 남기는 통행 여유(m) — 팀 코드 ENTRANCE_CUT_SLACK과 동일값.</summary>
        private const float ENTRANCE_CUT_SLACK = 3.5f;

        /// <summary>길 방향 판별용 가로등 프랍 접두사 — 팀 코드 DayNightVisuals·DemoServeDirector와 동일 규약.</summary>
        private const string STREET_LAMP_PREFIX = "street lamp";

        /// <summary>
        /// Maps 홀 NavMesh를 플레이 시작 직후 런타임에 굽는다 — 팀 코드
        /// DemoServeDirector.EnsureNavMeshBaked와 같은 방식(NavMeshSurface.BuildNavMesh, 물리
        /// 콜라이더 기준, 볼륨 높이 1m로 테이블·배선대 상판을 걷기 영역에서 제외)이며, 주방·출입문
        /// 절단 로직도 동일하게 이식했다 — Maps는 ServeMode가 애초에 복사해 만든 씬이라 좌석·
        /// 가로등 배치 규약이 같다. Maps는 손님도 NavMesh 대신 자체 웨이포인트로 걷어서 이 씬엔
        /// 베이크된 NavMesh가 원래 없었다 — 그래서 직선 이동이 배선대 콜라이더에 막혀 제자리걸음
        /// 하던 것(사용자 실기동 확인, 2026-08-19). 한 번만 굽고 재사용한다 — 좌석은 게임 중
        /// 위치가 바뀌지 않는 고정 가구라 다시 구울 필요가 없다.
        /// </summary>
        private void EnsureHallNavMeshBaked()
        {
            if (_hallSurface != null)
            {
                return;
            }

            Vector3 stand = _mat.transform.position + _mat.transform.forward * 1.2f; // 배선대 앞 대기 지점
            var hall = new Bounds(stand, Vector3.zero);
            var seatBounds = new Bounds();
            Vector3 seatCentroid = Vector3.zero;
            int seatCount = 0;
            foreach (Seat seat in FindObjectsByType<Seat>(FindObjectsSortMode.None))
            {
                Vector3 seatPos = seat.transform.position;
                if (seatCount == 0) { seatBounds = new Bounds(seatPos, Vector3.zero); }
                else { seatBounds.Encapsulate(seatPos); }
                hall.Encapsulate(seatPos);
                seatCentroid += seatPos;
                seatCount++;
            }

            hall.Expand(new Vector3(_hallBakeMargin * 2f, 0f, _hallBakeMargin * 2f));

            if (seatCount > 0)
            {
                seatCentroid /= seatCount;
                Vector3 min = hall.min;
                Vector3 max = hall.max;

                // ① 주방 차단 — "좌석 중심 → 배선대 대기 지점" 방향의 면을 대기 지점 바로 뒤에서 자른다.
                Vector3 toMat = stand - seatCentroid;
                if (Mathf.Abs(toMat.x) >= Mathf.Abs(toMat.z))
                {
                    if (toMat.x > 0f) { max.x = stand.x + KITCHEN_CUT_SLACK; }
                    else { min.x = stand.x - KITCHEN_CUT_SLACK; }
                }
                else
                {
                    if (toMat.z > 0f) { max.z = stand.z + KITCHEN_CUT_SLACK; }
                    else { min.z = stand.z - KITCHEN_CUT_SLACK; }
                }

                // ② 출입문 차단 — 가로등 프랍(street lamp*)이 길을 따라 늘어선 축을 찾아 그 반대편
                // (가게 쪽) 면을 최전방 좌석 + 여유에서 자른다.
                var lampBounds = new Bounds();
                Vector3 lampCentroid = Vector3.zero;
                int lampCount = 0;
                foreach (Transform prop in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if (prop.name.StartsWith(STREET_LAMP_PREFIX, StringComparison.OrdinalIgnoreCase))
                    {
                        if (lampCount == 0) { lampBounds = new Bounds(prop.position, Vector3.zero); }
                        else { lampBounds.Encapsulate(prop.position); }
                        lampCentroid += prop.position;
                        lampCount++;
                    }
                }

                if (lampCount > 0)
                {
                    lampCentroid /= lampCount;
                    if (lampBounds.size.x >= lampBounds.size.z)
                    {
                        if (lampCentroid.z > seatCentroid.z) { max.z = Mathf.Min(max.z, seatBounds.max.z + ENTRANCE_CUT_SLACK); }
                        else { min.z = Mathf.Max(min.z, seatBounds.min.z - ENTRANCE_CUT_SLACK); }
                    }
                    else
                    {
                        if (lampCentroid.x > seatCentroid.x) { max.x = Mathf.Min(max.x, seatBounds.max.x + ENTRANCE_CUT_SLACK); }
                        else { min.x = Mathf.Max(min.x, seatBounds.min.x - ENTRANCE_CUT_SLACK); }
                    }
                }

                hall.SetMinMax(min, max);
                Debug.Log($"[VoiceServeBridge] 홀 베이크 진단 — stand={stand:F1}, seats={seatCount}개 " +
                          $"[{seatBounds.min:F1}~{seatBounds.max:F1}], lamps={lampCount}개");
            }
            else
            {
                Debug.LogWarning("[VoiceServeBridge] 홀 베이크 — Seat을 하나도 찾지 못해 절단 없이 굽습니다.");
            }

            // 바닥 기준 y — 배선대(stand)는 카운터 위에 놓여 있어 그 y는 바닥이 아니라 카운터
            // 높이다(실기동 확인: 베이크가 배선대 옆 컨베이어 위에만 좁게 잡혔던 원인). 의자는
            // 실제 바닥에 다리를 딛고 서 있으므로 좌석 y 평균을 바닥 기준으로 쓴다.
            float floorY = seatCount > 0 ? seatCentroid.y : stand.y;
            var surfaceObject = new GameObject("VoiceServeBridge_HallNavMesh");
            surfaceObject.transform.position = new Vector3(hall.center.x, floorY, hall.center.z);

            _hallSurface = surfaceObject.AddComponent<NavMeshSurface>();
            _hallSurface.collectObjects = CollectObjects.Volume;
            _hallSurface.center = Vector3.zero;
            _hallSurface.size = new Vector3(hall.size.x, 1f, hall.size.z);
            _hallSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            float started = Time.realtimeSinceStartup;
            _hallSurface.BuildNavMesh();
            Debug.Log($"[VoiceServeBridge] 홀 NavMesh 베이크 완료 ({Time.realtimeSinceStartup - started:F2}초) — " +
                      $"x[{hall.min.x:F1}..{hall.max.x:F1}] z[{hall.min.z:F1}..{hall.max.z:F1}] " +
                      "(주방·매장 밖 절단 적용)");
        }

        /// <summary>
        /// NavMesh로 from→to 경로를 계산해 경유점 배열(코너 목록, 시작점 제외)을 반환한다.
        /// 시작·도착점이 메시 밖이면 가까운 메시 위 지점으로 스냅해서 계산한다. 마지막 경유점도
        /// **스냅된 좌표를 그대로 쓴다** — 원래 목적지(to, 배선대·손님 앞 1.2~1.3m 지점) 좌표로
        /// 덮어썼더니, 그 지점이 카운터·가구 콜라이더 안쪽이라 마지막 한 걸음만 벽을 미는 듯
        /// 제자리걸음하다 타임아웃되는 결함이 있었다(사용자 실기동 확인, 2026-08-19). 도착
        /// 반경(_walkArriveDistance)이 넉넉해 스냅 좌표로도 상호작용에는 지장이 없다.
        /// 경로 계산에 실패하면(베이크 안 됨 등) 목적지 하나만 담은 배열로 직선 폴백한다.
        /// </summary>
        private static Vector3[] BuildNavMeshWaypoints(Vector3 from, Vector3 to)
        {
            const float SAMPLE_RADIUS = 2f;

            Vector3 start = NavMesh.SamplePosition(from, out NavMeshHit fromHit, SAMPLE_RADIUS, NavMesh.AllAreas)
                ? fromHit.position
                : from;
            Vector3 end = NavMesh.SamplePosition(to, out NavMeshHit toHit, SAMPLE_RADIUS, NavMesh.AllAreas)
                ? toHit.position
                : to;

            var path = new NavMeshPath();
            if (NavMesh.CalculatePath(start, end, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete && path.corners.Length > 1)
            {
                var waypoints = new Vector3[path.corners.Length - 1];
                for (int i = 1; i < path.corners.Length; i++)
                {
                    waypoints[i - 1] = path.corners[i];
                }
                return waypoints;
            }

            return new[] { end };
        }

        /// <summary>
        /// 트레이를 손님 앞 테이블에 내려놓고 주문을 완료 처리한다 — ServingTray.TryServeFrom의
        /// 메뉴 전량 일치 요구를 건너뛰고 번호만으로 전달한다(사용자 결정).
        /// 배치 지점은 팀 코드 ServingTray.PlaceTrayOnTable과 같은 방식(위에서 아래로 레이캐스트해
        /// 실제 상판을 찾고, 못 찾으면 발밑 기준 폴백 높이)으로 계산한다 — 고정 높이만 쓰면
        /// 실제 테이블 표면과 어긋나 트레이가 손님 몸 쪽으로 파고들거나 붕 떠 보인다.
        /// </summary>
        private void DeliverTrayToCustomer(ServingTray tray, PickupableItem trayItem, Customer target)
        {
            var servedFoods = new List<GameObject>();
            foreach (PickupableItem food in tray.GetComponentsInChildren<PickupableItem>())
            {
                if (food != trayItem)
                {
                    servedFoods.Add(food.gameObject);
                }
            }

            _aiMovement.TakeHeldItem();
            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = false;
            }

            Vector3 tableCenter =
                target.transform.position + target.transform.forward * _tablePlacementDistance;
            float surfaceY = target.transform.position.y + _tablePlacementHeight; // 폴백 높이

            Vector3 rayOrigin = new Vector3(tableCenter.x, target.transform.position.y + 3f, tableCenter.z);
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                && hit.point.y > target.transform.position.y + 0.2f)
            {
                surfaceY = hit.point.y;
            }

            trayItem.transform.SetParent(null);
            trayItem.transform.rotation = Quaternion.Euler(0f, target.transform.eulerAngles.y, 0f);
            trayItem.transform.position = new Vector3(tableCenter.x, surfaceY, tableCenter.z);

            // 트레이 밑면이 상판에 밀착되도록 렌더러 바운드 기준으로 보정한다 (팀 코드와 동일 방식)
            Renderer[] renderers = trayItem.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
                Vector3 boundsOffset = bounds.center - trayItem.transform.position;
                trayItem.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                trayItem.transform.position += Vector3.up * (surfaceY + 0.002f - bounds.min.y);
            }

            target.CurrentOrder.Complete();
            target.ReceiveMeal(tray.gameObject, servedFoods);
        }

        /// <summary>ServeMode 사이클 결과 → 대사. detail 분류는 DemoCycleResult 주석 참조.</summary>
        private static string BuildServeModeLine(DemoServeDirector.DemoCycleResult result)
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

        private static bool HasMoveOnlyIntent(string text)
        {
            foreach (string keyword in MOVE_ONLY_KEYWORDS)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasCancelIntent(string text)
        {
            foreach (string keyword in CANCEL_KEYWORDS)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasStatusIntent(string text)
        {
            foreach (string keyword in STATUS_KEYWORDS)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasBatchIntent(string text)
        {
            foreach (string keyword in BATCH_KEYWORDS)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasComeToPlayerIntent(string text)
        {
            foreach (string keyword in COME_KEYWORDS)
            {
                if (text.Contains(keyword))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasCleanIntent(string text)
        {
            foreach (string keyword in CLEAN_KEYWORDS)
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
