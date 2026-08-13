using System;
using System.Collections;
using System.Collections.Generic;
using Gameplay;
using Scripts.Camera;
using Scripts.VLA;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Scripts.ServeMode.Demo
{
    /// <summary>
    /// 데모 트랙(트랙 1) 오케스트레이터 — "NavMesh가 데려다주고, 마지막 몇 미터는 VLA가 서빙한다".
    ///
    /// 흐름 (2026-08-03 확정 명세):
    ///   ① 감시     : 배선대(깔개)에 번호 트레이가 오르기를 기다린다 (평가 러너와 같은 신호).
    ///   ② NAVIGATE : NavMesh 경로를 따라 배선대 앞으로 이동 → 트레이 픽업(대본, 확정적)
    ///                → 타깃 손님 좌석 앞 핸드오프 앵커까지 이동. 전 구간 대본이 조종한다.
    ///   ③ HANDOFF  : 손님 정면 yaw 스냅 + pitch 초기값(의미론적 +10° 아래).
    ///   ④ VLM+VLA  : 실제 카메라를 VLM이 보고 FSM 지시문을 갱신하며, VLA가 행동을 실행한다.
    ///   ⑤ 수거     : 식사 후 빈 트레이와 반납 랙을 각각 VLM으로 확인해 수거·반납한다.
    ///   ⑥ 폴백     : 타임아웃 시 추론 정지 → 앵커 복귀 → 재시도.
    ///                재시도 실패 후의 최종 처리는 8/9 리허설 결과로 확정한다(현재는 실패 로그).
    ///
    /// 이동을 NavMeshAgent가 아니라 **경로 계산(NavMesh.CalculatePath) + AI_Movement 공개 API**로
    /// 수행하는 이유: NavMeshAgent와 CharacterController는 둘 다 위치를 소유하려 해 전환 시점에
    /// 충돌하는데(명세가 우려한 "핸드오프 전환 막힘"), 경로만 받아 AI_Movement로 걸으면
    /// 운전자(대본↔VLA)만 바뀌고 몸(CC·절차 애니메이션)은 그대로라 전환 문제가 원천 소멸한다.
    ///
    /// NavMesh는 **런타임 베이크**(NavMeshSurface.BuildNavMesh)를 쓴다 — ServeMode 씬은 본 수집 전
    /// 재복제 예정이라 씬에 구운 에디터 베이크는 유실된다(NormalizeTrayAnchors와 같은 관례).
    ///
    /// 본편 코드는 수정하지 않는다 — 좌석 등 private 상태는 ServeModeReflection으로 읽는다.
    /// </summary>
    [DisallowMultipleComponent]
    public class DemoServeDirector : MonoBehaviour
    {
        // ── FSM 지시문 규약 (vla_server/FSM_task_contract.py와 한 글자도 다르면 안 된다) ──
        //
        // ⚠️ 단계와 결과의 **짝**도 학습 라벨러(FirstPersonPipelineStateMachine)를 따라야 한다.
        // 계약이 허용하는 조합이라고 학습에 존재하는 것은 아니다 (2026-08-06 라벨러 실측):
        //   ACQUIRE_SERVING_TRAY : 항상 UNCLEAR — 라벨러가 이 단계에서는 가시성 판정을 아예 건너뛰고,
        //                          픽업 상호작용이 성공해야 다음 단계로 넘어간다.
        //   APPROACH_CUSTOMER / SERVE / DONE : CONFIRMED
        //   RECHECK_TARGET : UNCLEAR — 확정했던 타깃을 놓친 프레임은 이 단계로 표현된다.
        // 즉 `SERVE + UNCLEAR`나 `ACQUIRE + CONFIRMED`는 학습에 없는 조합이다.
        private const string STAGE_ACQUIRE_TRAY = "ACQUIRE_SERVING_TRAY";
        private const string RESULT_CONFIRMED = "TARGET_CONFIRMED";
        private const string RESULT_UNCLEAR = "TARGET_UNCLEAR";
        // ④ 배지 검증에서 "다른 번호가 확실히 보인다"를 구분하려고 쓴다 — UNCLEAR(모르겠다)와
        // 달리 이 값은 후보를 즉시 배제할 근거가 된다.
        private const string RESULT_NOT_CONFIRMED = "TARGET_NOT_CONFIRMED";
        // ⑥ VLA 단독 모드의 고정 지시문 단계 — `SERVE + CONFIRMED`는 학습에 있는 조합이고(위 표),
        // 오라클 트랙이 같은 지시문 직행으로 92%를 냈다(TeleopEvalVlmFsmDriver 참조).
        private const string STAGE_SERVE_INTERACT = "SERVE";

        /// <summary>트레이 조준 높이(루트 기준) — 깔개 위 트레이는 낮아 오프셋이 작다.</summary>
        private const float TRAY_AIM_HEIGHT = 0.1f;

        /// <summary>
        /// 조준 분해 진단이 쓰는 광선 길이(m) — 런처가 `EnableFirstPersonPickupTargeting`에 넘기는
        /// `aimRayDistance`와 같은 값이어야 본편 집기 규칙을 정확히 복제한다.
        /// </summary>
        private const float AIM_RAY_DISTANCE = 8f;

        // ── 배선대 규약 — TeleopEvalRunner와 동일 지점(학습 시작 분포)을 쓴다 ──
        private const string SERVING_MAT_NAME = "ServingMat";
        private static readonly Vector2 STAND_OFFSET_FROM_MAT = new Vector2(1.1f, -1.1f);

        [Header("연결")]
        [Tooltip("정책이 구동하는 리그(TeleopWorkerRig). 비우면 AI_Movement를 씬에서 탐색한다.")]
        [SerializeField] private Transform _policyRig;

        [SerializeField] private VlaInferenceClient _policy;

        [Tooltip("실제 관측 화면을 VLM에 보내 고객 관련 FSM 전이를 결정한다.")]
        [SerializeField] private TeleopEvalVlmFsmDriver _fsmDriver;

        [Tooltip("VLM 관측 및 픽업 진단용 카메라 — VLA가 보는 프레임과 같아야 한다. AICameraRig가 붙어 있어야 한다.")]
        [SerializeField] private UnityEngine.Camera _hintCamera;

        [Header("핸드오프 (2026-08-03 결정값)")]
        [Tooltip("좌석에서 핸드오프 앵커까지의 명목 거리(m). 리허설 성적에 따라 손님 쪽으로 당길 수 있는 조절 손잡이다.")]
        // 거리 사다리 실측(n=10씩): 4.5m 성공 1/10 → 3.0m 성공 3/10 → 2.5m(서빙 반경 턱밑, 최종 칸).
        // 2.5m에서 VLA의 몫은 사실상 "정면 발화"만 남는다 — V2가 검증받은 능력과 일치.
        //
        // ⚠ 2.5 → 4.5 (2026-08-10, 사다리 재측정): 위 사다리는 **8/03 측정**이고 관측 배지 결함을
        // 고친 것은 8/07이다. 즉 저 1/10은 VLA가 게이지 링 달린 비스듬한 ×1 배지를 보던 상태의
        // 값이다. 배지가 유일한 시각 근거인 과제(PRD §2.1)에서 그 배지가 학습 규격이 아니었으므로
        // 사다리 자체를 신뢰할 수 없다. 관측 규격(×2·정면·링 제거)이 적용된 지금 다시 잰다.
        // 짝: DemoServeLauncher의 ApproachAlreadyDone = false. **하나만 바꾸면 8/07 교착이 재발한다.**
        // 데모 확정 구성으로 되돌릴 때는 2.5f + ApproachAlreadyDone = true.
        [SerializeField] private float _handoffDistanceMeters = 4.5f;

        [Tooltip("핸드오프 순간 카메라를 아래로 숙일 각도(도, 의미론적 양수=아래). 학습 데이터 camera_pitch 평균 +10°에 맞춘 초기값.")]
        // 10 → 0 (2026-08-07): 아래로 10°를 보면 손님 머리 위 배지가 화면 위로 잘려 나간다
        // (VLM에 보낸 관측 프레임 실물 확인 — 배지 테두리만 상단 가장자리에 걸림).
        //
        // 근거: 학습 라벨러(FirstPersonPipelineAutoLabeler)는 배지를 뷰포트에 투영해 중앙 박스
        // (_centerHalfWidth 0.12 / _centerHalfHeight 0.18, 즉 세로 0.32~0.68) 안에 들어올 때만
        // TARGET_CONFIRMED를 붙였다. 즉 학습의 CONFIRMED 프레임은 **배지가 화면 중앙에 있는 그림**이다.
        // 지금 자세는 그 라벨을 받으면서 배지가 안 보이는 화면을 주고 있어, `SERVE+UNCLEAR`가
        // 성능을 깎았던 것과 같은 종류의 분포 이탈이다(그때는 문자열, 이번은 그림).
        // 기하: 배지는 눈높이보다 ~0.3m 위 → 2.5m에서 위로 약 7°. 아래로 10°를 보면 시야 중심에서
        // 17° 위가 되어 프레임을 벗어난다. 0°면 중앙 박스 안으로 들어온다.
        //
        // ⚠ 상충하는 근거: 이 초기값 10°는 "학습 데이터 camera_pitch 평균 +10°"에 맞춘 것이다.
        // 평균은 이동·픽업까지 포함한 전 구간 값이고, 우리가 재현하려는 것은 **서빙 순간의 구도**라
        // CONFIRMED 프레임 기준을 택했다. 실측으로 확인할 것 — 저장된 관측 프레임에서 배지가
        // 세로 0.32~0.68에 들어오는지, 그리고 창당 성공률이 32%에서 움직이는지.
        [SerializeField] private float _handoffPitchDownDegrees;

        [Tooltip("좌석별 앵커 수동 오버라이드 — 리허설에서 자동 산출 지점이 나쁜 좌석만 등록한다.")]
        [SerializeField] private AnchorOverride[] _anchorOverrides = Array.Empty<AnchorOverride>();

        [Tooltip("앵커 배치 전략 — 리허설 배치가 A/B 비교를 위해 사이클마다 바꿔 끼운다.")]
        [SerializeField] private AnchorStrategy _anchorStrategy = AnchorStrategy.AngleSearch;

        /// <summary>배치(리허설)가 사이클마다 전략을 바꿔 끼우는 통로.</summary>
        public AnchorStrategy ActiveAnchorStrategy
        {
            get => _anchorStrategy;
            set => _anchorStrategy = value;
        }

        [Header("폴백 (최종안은 8/9 리허설 후 확정)")]
        [Tooltip("VLA 1회 시도의 타임아웃(초).")]
        // 30 → 6 (2026-08-06): 80판 분석 결과 성공은 핸드오프 직후 짧은 창에서만 나온다
        // (성공 시도 소요 중앙값 3.0초·71%가 6초 이내, 반면 실패 시도는 30초 내내 타깃 미노출 92%).
        // 즉 긴 한 번의 기회보다 **짧은 여러 번의 기회**가 유리하다 — 재시도마다 앵커로 복귀하며
        // 시선을 다시 맞춰주므로 매번 새 창이 열린다. 6초 × 6창 구성.
        [SerializeField] private float _vlaTimeoutSeconds = 6f;

        [Tooltip("VLM이 첫 TARGET_CONFIRMED를 낼 때까지 정책의 행동을 보류해 핸드오프 자세를 유지한다.")]
        // 신설(2026-08-07): VLM 왕복이 0.86~2.1초인데 그동안 정책은 SEARCH_CUSTOMER+UNCLEAR
        // ("계속 찾아라")를 듣고 움직여, 판정이 도착하기 전에 핸드오프 구도가 무너졌다.
        // 관측 프레임 실물에서 손님 등 뒤·벽을 찍은 화면이 확인됐고 VLM은 그걸 보고 판정했다.
        // 자세를 얼려두면 VLM이 배지가 보이는 프레임을 판정하고(실측 conf 0.95), 정책도
        // 처음부터 SERVE+CONFIRMED에서 출발해 학습 분포와 맞는다.
        [SerializeField] private bool _suspendUntilVlmConfirm = true;

        [Tooltip("⑥ 손님 배지 확인을 VLM 대신 VLA에 맡긴다. 켜면 서빙 시도에서 VLM-FSM을 배제하고 " +
                 "지시문을 SERVE+TARGET_CONFIRMED로 고정한다 — 판별력은 오배달 시도율로 읽는다.")]
        // 신설(2026-08-12): VLM 게이트 없이 VLA가 관측 화면만으로 옳은 손님을 골라 발화하는지
        // 측정하는 실험 스위치다. SERVE+CONFIRMED는 발화 조건이 열린 학습 분포 내 지시문이므로
        // (SEARCH+UNCLEAR 고정은 학습 라벨상 발화 데이터가 없어 전패가 예상돼 기각),
        // 이 모드의 서빙 성공 = 게임의 번호 일치 검사를 VLA 행동이 통과했다는 뜻이다.
        // 기본 false — 켜는 것은 런처 주입뿐이며 기존 트랙(기준선·평가·V2)은 무변화다.
        [SerializeField] private bool _vlaBadgeConfirm;

        [Tooltip("판별 교차 실험 — 짝수 사이클은 앵커·자세를 다른 번호 손님(데코이)에게 걸고 " +
                 "지시문 번호는 그대로 둔다. 데코이에게 발화하면 '정면 손님에게 주는' 것이고, " +
                 "발화를 참으면 '번호를 대조하는' 것이다.")]
        // 신설(2026-08-12): VLA 단독 스모크(7/10, 오배달 0)는 자세 스냅이 항상 정답 손님을
        // 향한 조건이라 "일치해서 줬다"와 "정면이라 줬다"가 구분되지 않았다. 이 스위치는
        // 홀수 판(일치=대조군)과 짝수 판(불일치=실험군)을 5:5로 섞어 그 둘을 가른다.
        // _vlaBadgeConfirm과 짝으로 켠다 — VLM 게이트가 있으면 게이트가 먼저 걸러 측정이 안 된다.
        [SerializeField] private bool _badgeCrossCheck;

        [Tooltip("교차 실험을 5:5 대신 전 판 불일치로 돌린다 — 대조군은 별도 배치(일치 스모크)로 대신한다.")]
        [SerializeField] private bool _crossCheckMismatchOnly;

        // 교차 실험의 사이클 홀짝 판정용 — 배치 시작 시 런처가 0으로 리셋한다.
        private int _crossCheckCycleIndex;

        [Tooltip("위 보류의 상한(초). 이 시간 안에 확정이 없으면 그냥 진행한다.")]
        // 4 → 2.5 (2026-08-07): 대기가 사이클을 늘려 영업 마감 전에 판이 안 끝나는 문제가 있었다.
        // 실측 왕복 상한이 2.1초이므로 2.5초면 첫 응답은 받는다. 못 받으면 어차피 그 판은
        // 판정 없이 도는 것이고, 4초를 더 기다려봐야 손님이 퇴장할 위험만 커진다.
        [SerializeField] private float _vlmConfirmWaitSeconds = 2.5f;

        [Tooltip("픽업(ACQUIRE_SERVING_TRAY) 단계를 모델에게 맡긴다. 끄면 종전처럼 대본이 건네준다.")]
        // true → false (2026-08-06): 랜덤 시작(2~5m) 조건 실측에서 0~2/10. 방향 분해상 트레이가
        // 화면에 거의 안 잡혀(NV 3300~3500/3450틱) 원거리 탐색 능력이 원인으로 확인됐다.
        // 판당 30초를 소모하면서 데모에 쓸 수 없는 성적이라 대본 픽업으로 되돌린다.
        // 구현·측정 경로는 그대로 보존 — 모델 갱신이나 빠른 GPU 확보 시 스위치만 켜면 재측정된다.
        // true → false (2026-08-07, 재차): VLM 트랙 진단 중에는 끈다. 모델 픽업이 전부 실패해
        // (경로=fallback) 판당 30초를 태웠고, VLM 판정 대기(4초×6시도)와 합쳐 사이클이
        // 74초 → 103초로 늘었다. 그 결과 게임 시간이 **영업 마감**에 도달해 손님이 전원 퇴장했고,
        // VLM은 빈 가게를 보고 "손님이 없다"고 판정했다(실측: "only tables, chairs, wall posters").
        // 서빙 측정이 끝나면 다시 켤 것 — 구현·측정 경로는 그대로 보존돼 있다.
        //
        // (이전) false → true: VLM 트랙에서 픽업도 모델(VLA)에게 맡긴다.
        // ⚠ 주의 — 이 단계의 **판정**은 VLM이 아니라 기하 오라클(ResolvePickupOracleResult, 항상
        // TARGET_UNCLEAR 상수)이다. VLM 드라이버(_fsmDriver.Tick)는 서빙과 빈 트레이 수거에만
        // 붙어 있다. 즉 "배선대를 보고 번호를 비교해 집는다"는 아직 구현이 없으며, 지금 켜지는 것은
        // "오라클 지시문 + VLA 행동"이다. ACQUIRE 단계 VLM 판정은 별도 작업이 필요하다.
        // false → true (2026-08-07, 최종): 사용자 방침 — VLA·VLM을 최대한 쓰는 구성으로 측정한다.
        // 픽업이 실패해도 대본 폴백이 트레이를 쥐여주므로 서빙 측정은 그대로 유효하고,
        // pickupMode가 분리 집계돼 **한 배치에서 서빙·픽업 두 지표를 동시에** 얻는다.
        [SerializeField] private bool _modelPickup = true;

        [Tooltip("모델 픽업 제한 시간(초). 초과하면 대본 폴백으로 넘어간다. 탐색·접근 시간을 포함한다.")]
        // 30 → 10 (2026-08-07): 30초는 실패 판마다 그대로 버려져 사이클을 74→103초로 늘렸고,
        // 게임 시간이 영업 마감에 도달해 손님이 전원 퇴장했다. 정위치 조건에서 성공은 전부
        // 3초 안에 났으므로 10초면 충분하다(랜덤 시작 조건으로 돌릴 때는 다시 늘릴 것).
        [SerializeField] private float _vlaPickupTimeoutSeconds = 10f;

        [Tooltip("모델 픽업 시작점을 랜덤화한다. 끄면 대본이 배선대 앞까지 데려다준 자리에서 넘긴다.")]
        // 신설(2026-08-07): 종전 _modelPickup은 "쥐여주지 않는다"와 "시작점을 2~5m 흩는다"를 함께 했다.
        // 후자는 보조를 빼는 게 아니라 난이도를 얹는 것이라(탐색·접근이 모델 몫) 두 조건이 뒤섞였다.
        // 분리해서, 켜면 종전 2/30 조건이 복원되고 끄면 "쥐여주기만 뺀" 정위치 조건이 된다.
        [SerializeField] private bool _pickupRandomStart;

        [Tooltip("정위치 시작 시 yaw 무작위 폭(±도). 배선대 정면 기준. 180이면 사실상 전방위.")]
        // 90 근거: 카운터로 막 걸어온 상황이라 대충 그쪽을 보는 것은 자연스럽고, 평균 45° 벗어나므로
        // 타깃 트레이가 중앙에 오지 않는다 — 조준이 성립하지 않는다. 고정 방향으로 두면 1.56m에서
        // 화면이 매트로 차 사실상 조준해 주는 셈이 되어 측정이 무의미해진다.
        [SerializeField] private float _pickupStartYawSpreadDegrees = 90f;

        [Tooltip("모델 픽업 시작점 랜덤화 반경(최소~최대, m). 배선대 앞 대기 지점 기준.")]
        [SerializeField] private float _pickupStartMinRadius = 2f;
        [SerializeField] private float _pickupStartMaxRadius = 5f;

        [Tooltip("픽업 오라클을 TARGET_CONFIRMED로 고정한다 (A/B 진단용). " +
                 "오라클이 계속 UNCLEAR를 말해 모델의 행동 자체를 억제하는지 가리는 스위치.")]
        [SerializeField] private bool _pickupOracleFixedConfirmed;

        [Tooltip("타임아웃 후 앵커 복귀 → 재시도 횟수.")]
        // 재시도 오프 실험(2026-08-05)은 1배치 만에 종료 — 오배달의 진범이 재시도가 아니라
        // 오배식 강제 전달 핸들러로 밝혀져 전제가 무너졌다. 핸들러 비활성 구성에서는 재시도가
        // 오배달 위험 없이 성공만 구제하는 순이득 옵션이다.
        // 1 → 5 (2026-08-06): 타임아웃 6초와 짝. 총 6번의 짧은 기회 = 종전 30초×2와 비슷한 시간.
        [SerializeField] private int _vlaRetryCount = 5;

        [Header("빈 트레이 VLM 수거")]
        [Tooltip("빈 트레이 탐색부터 반납까지의 제한 시간(초).")]
        [SerializeField] private float _collectTimeoutSeconds = 30f;
        [SerializeField] private float _collectAttemptTimeoutSeconds = 10f;
        [Tooltip("빈 트레이에서 이 거리까지 NavMesh로 선행 접근한 뒤, 마지막 정밀 접근은 VLA가 수행합니다.")]
        [SerializeField] private float _collectApproachDistanceMeters = 3f;
        [Tooltip("반납 스테이션 앞에서 VLA에게 넘길 최종 접근 거리(미터).")]
        [SerializeField] private float _collectReturnApproachDistanceMeters = 2f;
        [Tooltip("반납 스테이션 3m 접근 이후 VLA가 최종 반납 interact를 수행할 수 있는 시간(초).")]
        [SerializeField] private float _collectReturnTimeoutSeconds = 20f;

        [Tooltip("수거용 VLA 서버 연결 대기 시간(초).")]
        [SerializeField] private float _vlaConnectTimeoutSeconds = 10f;

        [Header("대본 주행")]
        [Tooltip("경유점 재계산 주기(초) — 목적지는 정적이므로 막힘 복구용으로만 쓴다.")]
        [SerializeField] private float _repathIntervalSeconds = 2f;

        [SerializeField] private float _turnSpeedDegreesPerSecond = 240f;
        [SerializeField] private float _arriveRadiusMeters = 0.35f;
        [SerializeField] private float _navigateTimeoutSeconds = 30f;

        [Header("조작")]
        [Tooltip("데모 시작/정지 토글 키.")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.F9;

        /// <summary>리허설에서 자동 산출 앵커가 나쁜 좌석만 수동 지정하는 항목.</summary>
        [Serializable]
        public struct AnchorOverride
        {
            public string seatName;
            public Vector3 position;
        }

        /// <summary>핸드오프 앵커 배치 전략 — 리허설 A/B 비교용 (배치가 사이클마다 바꿔 끼운다).</summary>
        public enum AnchorStrategy
        {
            /// <summary>정면(배선대 방향) 기본 + 옆 손님 25° 원뿔 회피 각도 탐색.</summary>
            AngleSearch,
            /// <summary>단순 정면(배선대 방향) 고정 — 4차 리허설과 동일 조건.</summary>
            Frontal,
        }

        /// <summary>서빙 1사이클의 채점 결과 — 리허설 배치가 집계한다.</summary>
        [Serializable]
        public struct DemoCycleResult
        {
            public bool served;
            public bool wrongServe;
            public int targetOrderNumber;
            public float elapsedSeconds;
            public string anchorStrategy;

            /// <summary>success / wrong_serve / vla_timeout_exhausted / target_left / tray_lost /
            /// pickup_failed / mat_navigate_failed / anchor_navigate_failed / tray_wait_timeout</summary>
            public string detail;

            /// <summary>픽업을 누가 했는가 — model(모델 성공) / fallback(모델 실패 후 대본) /
            /// script(모델 픽업 꺼짐) / carried(직전 사이클에서 이미 들고 있었음).
            /// 서빙 성공률과 분리해 집계하려고 따로 남긴다.</summary>
            public string pickupMode;

            /// <summary>VLM이 배선대에서 읽어낸 주문 번호. 0이면 판독 실패(게임 값으로 폴백했다).</summary>
            public int vlmReadOrderNumber;

            /// <summary>배선대 판독에 쓴 시도 횟수 (재시도 포함).</summary>
            public int vlmReadAttempts;

            /// <summary>판독값이 실제 주문 번호와 일치했는가 — 판독 정확도 집계용.</summary>
            public bool vlmReadMatched;

            /// <summary>⑥ 손님 배지 확인 주체 — vlm(기준선: VLM-FSM 게이트) / vla(지시문 고정,
            /// VLA 단독). 리포트에서 기준선 70%와 구분하기 위해 남긴다.</summary>
            public string badgeConfirmMode;

            /// <summary>교차 실험 — 이 판의 정면/앵커가 지시문과 다른 손님(데코이)이었는가.</summary>
            public bool poseMismatch;

            /// <summary>정면/앵커에 세운 손님의 주문 번호. 일치 판은 targetOrderNumber와 같다.</summary>
            public int poseTargetOrderNumber;

            /// <summary>④ 타깃 탐색으로 손님을 잠갔는가. false면 시간 안에 못 찾았다.</summary>
            public bool targetLocked;

            /// <summary>잠근 손님이 실제 타깃과 같았는가 — 탐색 정확도 집계용.</summary>
            public bool targetLockCorrect;
        }

        /// <summary>현재 사이클에서 오배달이 확정됐는가 — ServeCycle이 구독으로 세우고 RunVlaAttempt가 읽는다.</summary>
        private bool _wrongServeThisCycle;

        private AI_Movement _movement;
        private AICameraRig _cameraRig;
        private NavMeshSurface _surface;

        // 이동 실패 복구용 기준 자세 (EnsureReady에서 1회 캡처)
        private bool _homePoseCaptured;
        private Vector3 _homePosition;
        private Quaternion _homeRotation;
        private Coroutine _loop;

        // 경유점 추종 상태 — NavigateTo 코루틴만 읽고 쓴다.
        // 필드 초기화식에서 만들면 안 된다: NavMeshPath 생성자는 유니티 API라 MonoBehaviour
        // 생성 타이밍에 호출이 금지된다(실측 UnityException). Awake에서 만든다.
        private NavMeshPath _path;
        private ServeModeSeatGuard _seatGuard;
        private TrayStation _trayStation;

        // 배선대 번호 판독(PRD §2.1) — 런처가 리플렉션으로 주입한다. null이면 판독 단계를 건너뛰고
        // 게임 값을 그대로 쓴다(기존 동작). 서빙 판정에 쓰는 클라이언트와 같은 인스턴스여야
        // 요청 잠금이 공유돼 두 경로가 동시에 요청하는 일이 없다.
        [SerializeField] private QwenVlmFsmClient _vlm;

        [Tooltip("배선대 번호 판독 시도 횟수(재시도 포함). 다 실패하면 게임 값으로 폴백한다.")]
        [SerializeField] private int _vlmReadAttempts = 3;

        [Tooltip("배선대 번호 판독 1회당 응답 대기 상한(초).")]
        [SerializeField] private float _vlmReadTimeoutSeconds = 5f;

        [Header("④ 타깃 탐색 (PRD §2.1 원설계)")]
        [Tooltip("켜면 좌석 정보를 쓰지 않고, 모델이 홀을 훑어 찾은 손님을 잠근 뒤 그쪽으로 이동한다. " +
                 "끄면 종전처럼 NavMesh가 정답 좌석으로 직행한다(되돌리기 스위치).")]
        // true → false (2026-08-10): 15판(5판×3배치) 전부 잠금 0. 원인은 각도 문턱이 아니라
        // **모델이 손님 쪽을 아예 보지 않는 것**이었다 — 탐색 30초 동안 최근접 손님 각도가
        // 중앙값 100°, 최소 75°로 문턱 30°에 한 번도 들어오지 않았다(75샘플).
        // 픽업의 천장 조준(타깃 0틱), V2 거리 사다리 4.5m 1/10, 오라클 발화 18~25m와 같은
        // 결함이다: 지시문대로 움직이긴 하나 **방향이 목표와 무관하다.**
        // 프롬프트·파라미터로 풀 문제가 아니라 재학습 영역이다(PRD §8 사다리 "데이터 증량").
        // 구현은 남겨둔다 — 재학습 후 스위치만 켜면 재측정된다.
        [SerializeField] private bool _modelTargetSearch;

        [Tooltip("타깃 탐색 제한 시간(초). 초과하면 좌석 직행 폴백 없이 판을 실패 처리한다 — " +
                 "폴백을 넣으면 탐색 성공률이 측정되지 않는다.")]
        [SerializeField] private float _targetSearchTimeoutSeconds = 30f;

        [Tooltip("같은 손님이 이 프레임 수만큼 연속으로 중앙에 잡혀야 후보로 확정한다(노이즈 제거).")]
        [SerializeField] private int _lockStableFrames = 3;

        [Tooltip("중앙 조준으로 인정할 최대 각도(도). 카메라 정면과 손님 사이의 각.")]
        // 12 → 30 (2026-08-10): 12°에서 5판 중 후보 포착이 1회뿐이었다. 좁혀 잡을 이유가
        // 없다 — 잘못 고른 후보는 2단계 배지 검증이 걸러낸다(실측: not_confirmed 정상 동작).
        // 좁게 두면 걸러낼 기회 자체가 생기지 않는다.
        [SerializeField] private float _customerAimMaxAngleDegrees = 30f;

        [Tooltip("손님 조준 기준 높이(m) — 발밑이 아니라 머리 위 배지 높이를 본다.")]
        [SerializeField] private float _customerAimHeightMeters = 1.6f;

        [Tooltip("후보에게 접근한 뒤 배지 판정을 기다리는 시간(초). VLM 왕복이 0.9~2.1초라 " +
                 "여러 번 물어볼 여유를 준다. 초과하면 UNCLEAR로 보고 다음 후보로 넘어간다.")]
        [SerializeField] private float _badgeVerifySeconds = 6f;
        private readonly List<ServingTray> _collectibleTrayBuffer =
            new List<ServingTray>();

        public bool IsDemoRunning => _loop != null;

        private void Awake()
        {
            _path = new NavMeshPath();
        }

        private void Update()
        {
            // 리허설·발표에서 한 키로 켜고 끈다. 편집기 인스펙터 없이도 동작해야 한다.
            if (Input.GetKeyDown(_toggleKey))
            {
                if (IsDemoRunning)
                {
                    StopDemo();
                }
                else
                {
                    StartDemo();
                }
            }
        }

        /// <summary>
        /// 배선 검증(_movement/_cameraRig 확보) + NavMesh 베이크. **사이클 실행 전 반드시 호출돼야 한다**
        /// — F9 루프는 StartDemo가, 리허설 배치는 StartBatch가 부른다. 리허설 경로가 이것을 건너뛰어
        /// _movement 널 참조로 죽은 실측(2026-08-03)이 이 메서드를 공용으로 분리한 이유다.
        /// </summary>
        public bool EnsureReady()
        {
            if (!TryValidateSetup(out string error))
            {
                Debug.LogError($"[DemoServeDirector] 시작 불가: {error}");
                return false;
            }

            // 리그를 배선대 앞 대기 지점으로 정렬 (2026-08-05 씬 실측: TeleopWorkerRig는 주방
            // 안쪽 (24.5, 23.3)에서 시작한다). 대기 지점은 러너의 시작 규약과 같은 곳이라
            // 시작 분포가 사이클과 일치하고, 여기서 복구용 홈 자세도 캡처한다.
            // (영역 비용 전환 이후로는 주방도 걷기 영역이라 "메시 밖 시작"을 피하려는 조치는 아니다.)
            Vector3 home = ResolveMatStand();
            TeleportRig(home, _movement.transform.rotation);
            _homePosition = home;
            _homeRotation = _movement.transform.rotation;
            _homePoseCaptured = true;

            EnsureNavMeshBaked();
            DisableWrongServeForcedDelivery();
            return true;
        }

        /// <summary>데모 루프를 시작한다. 연결 검증에 실패하면 로그만 남기고 시작하지 않는다.</summary>
        public void StartDemo()
        {
            if (IsDemoRunning)
            {
                return;
            }

            if (!EnsureReady())
            {
                return;
            }

            _loop = StartCoroutine(DemoLoop());
            Debug.Log("[DemoServeDirector] 데모 시작 — 서빙 트레이와 수거 가능한 빈 트레이 감시 중.");
        }

        /// <summary>데모 루프를 정지하고 조종권·추론 상태를 정리한다.</summary>
        public void StopDemo()
        {
            if (_loop != null)
            {
                StopCoroutine(_loop);
                _loop = null;
            }

            // StopCoroutine은 finally를 실행하지 않으므로(러너 AbortRollout과 같은 이유)
            // 남은 소유권을 여기서 직접 정리한다 — 추론·이동 입력·디버그 조작 억제.
            if (_policy != null && _policy.IsRunning)
            {
                _policy.StopInference();
            }
            _fsmDriver?.EndRollout();

            if (_movement != null)
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
            }

            Debug.Log("[DemoServeDirector] 데모 정지.");
        }

        private bool TryValidateSetup(out string error)
        {
            if (_movement == null)
            {
                _movement = _policyRig != null
                    ? _policyRig.GetComponentInChildren<AI_Movement>()
                    : FindFirstObjectByType<AI_Movement>(FindObjectsInactive.Exclude);
            }

            if (_movement == null) { error = "AI_Movement(정책 리그) 미발견"; return false; }
            if (_policy == null) { error = "VlaInferenceClient 미연결"; return false; }
            if (_fsmDriver == null) { error = "VLM FSM 드라이버 미연결"; return false; }
            if (_policy.IsRunning) { error = "이미 추론이 구동 중입니다"; return false; }
            if (_hintCamera == null) { error = "VLM 관측 카메라 미연결"; return false; }

            _cameraRig = _hintCamera.GetComponent<AICameraRig>();
            if (_cameraRig == null) { error = "VLM 관측 카메라에 AICameraRig 없음 — pitch 초기화 불가"; return false; }

            if (OrderManager.Instance == null) { error = "OrderManager가 씬에 없습니다"; return false; }
            if (GameObject.Find(SERVING_MAT_NAME) == null) { error = $"{SERVING_MAT_NAME} 미발견"; return false; }

            _seatGuard = FindFirstObjectByType<ServeModeSeatGuard>(FindObjectsInactive.Include);
            if (_seatGuard == null) { error = "ServeModeSeatGuard 미발견 — 빈 트레이 후보 판정 불가"; return false; }
            _trayStation = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);
            if (_trayStation == null) { error = "TrayStation 미발견 — 빈 트레이 반납 불가"; return false; }

            error = string.Empty;
            return true;
        }

        // ──────────────────────────── NavMesh ────────────────────────────

        // ⚠️ 아래 세 상수가 정의하는 "홀 박스"는 2026-08-07 영역 비용 전환 이후
        // **베이크 경계가 아니라 저비용(정상 통행) 영역의 경계**다. 산출식은 그대로 두고
        // 역할만 바뀌었다 — 박스 바깥도 굽되 고비용 영역으로 칠한다(EnsureNavMeshBaked 참조).

        /// <summary>홀 박스의 XZ 여유(미터) — 벽은 물리 콜라이더가 막아주므로 박스가 벽을 넘어도
        /// 무해하고, 실제 누출구는 주방·출입문 방향뿐이라 그 두 면만 절단면이 책임진다.
        /// 1.2→3.0 (2026-08-05): 1.2는 좌석 주변만 남겨 홀 가장자리·창가 통로가 잘렸다(사용자 확인).</summary>
        private const float HALL_BAKE_MARGIN = 3.0f;

        /// <summary>주방 방향 절단면이 배선대 앞 대기 지점 뒤로 남기는 여유(미터).</summary>
        private const float KITCHEN_CUT_SLACK = 0.6f;

        /// <summary>출입문(길) 방향 절단면이 최전방 좌석 앞으로 남기는 통행 여유(미터).
        /// 1.0→3.5 (2026-08-05): 홀 앞쪽 통로(좌석~출입문 사이)도 걷기 영역이어야 한다 — 3.5면
        /// 절단면이 z≈0.5로 전면 벽(z=0) 안쪽·출입문 문턱(z=1.2) 직전이라 길로는 안 샌다.</summary>
        private const float ENTRANCE_CUT_SLACK = 3.5f;

        // ── 영역 비용 방식 (2026-08-07) ──

        /// <summary>홀 박스 바깥으로 더 굽는 여유(미터). 주방(리그 시작점 z≈23.3)과 매장 앞
        /// 인도를 삼킬 만큼 잡는다 — 모델이 걸어 들어갈 수 있는 곳은 전부 걷기 영역이어야
        /// "출발점이 메시 밖"이 원천 소멸한다.</summary>
        private const float OUTSIDE_BAKE_MARGIN = 15f;

        /// <summary>고비용 영역 인덱스 — NavMeshAreas.asset의 미사용 슬롯(3~31) 중 첫 칸.
        /// 이름은 비어 있지만 인덱스로 쓰는 데는 지장이 없다. 비용은 런타임에만 부여하므로
        /// (NavMesh.SetAreaCost) 프로젝트 설정 에셋은 건드리지 않는다.</summary>
        private const int COSTLY_AREA = 3;

        /// <summary>고비용 영역의 통행 비용 배수. 홀 최장 동선(~25m)보다 이 영역 1m 횡단이
        /// 비싸면 A*가 지름길로 고를 일이 없다 — 100이면 충분하고도 남는다.</summary>
        private const float COSTLY_AREA_COST = 100f;

        /// <summary>고비용 볼륨의 높이(미터) — 베이크 볼륨 높이 1m를 여유 있게 감싼다.</summary>
        private const float COST_VOLUME_HEIGHT = 4f;

        /// <summary>정상 통행(홀) 영역만 인정하는 마스크 — **목적지·후보 지점** 샘플링에 쓴다.
        /// 전역 베이크 이후 AllAreas로 샘플링하면 벽 너머·주방·테이블 뒤에 스냅될 수 있어,
        /// 종전 "홀 밖은 볼륨 밖이라 자연히 걸러진다"는 성질을 이 마스크가 대신 보장한다.
        /// 반대로 **출발점** 샘플링은 AllAreas여야 한다 — 고비용 영역에 서 있어도 걸어 나올
        /// 경로가 나와야 하기 때문이다.</summary>
        private const int HALL_AREA_MASK = 1 << 0;

        /// <summary>길 방향 판별용 가로등 프랍 접두사 — DayNightVisuals의 자동 탐색 규약과 동일.</summary>
        private const string STREET_LAMP_PREFIX = "street lamp";

        /// <summary>
        /// 런타임 베이크 — 물리 콜라이더 기준. 손님이 스폰되기 전(데모 시작 시점)에
        /// 한 번만 굽는다: 움직이는 손님 콜라이더가 베이크에 섞이면 그 자리가 영구 구멍이 된다.
        ///
        /// **영역 비용 방식** (2026-08-07 전환). 종전에는 홀 박스만 굽고 주방·매장 밖은
        /// 아예 안 깔았는데, 그러면 모델이 서빙 중 주방으로 걸어 들어간 순간 "출발점이 걷기
        /// 영역 밖"이 되어 경로 계산이 죽고 순간이동으로 복구할 수밖에 없었다. 지금은
        ///   ① 홀 박스보다 넓게(주방·매장 앞까지) 굽고,
        ///   ② 홀 박스 **바깥 전체**를 고비용 영역(COSTLY_AREA)으로 칠한다.
        /// 결과: 평소 경로는 비용 때문에 홀을 벗어나지 않고(문틀 끼임 방지 성질 유지),
        /// 어쩌다 밖에 있어도 걸어서 돌아올 경로가 항상 존재한다.
        ///
        /// 볼륨 **높이 1m는 그대로 유지**한다 — 이건 절약이 아니라 테이블 상판(~0.75m)·
        /// 배선대 상판(~0.9m)을 걷기 영역에서 빼는 장치다. 씬 전역(CollectObjects.All)으로
        /// 바꾸면 천장고가 충분한 실내에서 상판이 걷기 섬(island)이 되어 경로가 상판을 탄다.
        /// 그래서 확장은 **XZ 방향으로만** 한다.
        /// </summary>
        private void EnsureNavMeshBaked()
        {
            if (_surface != null)
            {
                return;
            }

            // 홀 경계 계산 — 씬 좌표 하드코딩 대신 실제 오브젝트 배치에서 유도한다.
            // 배선대 자체가 아니라 그 **앞 대기 지점**(ResolveMatStand)을 넣는다: 목적지는 어차피
            // 대기 지점이고(도착 샘플링 2m), 배선대 좌표를 넣으면 여유 마진이 주방까지 번진다.
            Vector3 stand = ResolveMatStand();
            var hall = new Bounds(_movement.transform.position, Vector3.zero);
            var seatBounds = new Bounds();
            Vector3 seatCentroid = Vector3.zero;
            int seatCount = 0;
            foreach (Seat seat in FindObjectsByType<Seat>(FindObjectsSortMode.None))
            {
                // SeatGuard의 더미 Seat는 실제 좌석이 아니라 원점(0,0,0)에 생성되는 재배정 차단용
                // 소품이다 — 경계에 섞이면 박스가 가게 앞-왼쪽 모서리까지 끌려가 길바닥이 걷기
                // 영역에 포함된다 (2026-08-05 베이크 진단 실측: seats=13개, min=(0,0,0)).
                if (seat.name.StartsWith("SeatGuard_", StringComparison.Ordinal))
                {
                    continue;
                }

                Vector3 seatPos = seat.transform.position;
                if (seatCount == 0) { seatBounds = new Bounds(seatPos, Vector3.zero); }
                else { seatBounds.Encapsulate(seatPos); }
                hall.Encapsulate(seatPos);
                seatCentroid += seatPos;
                seatCount++;
            }

            hall.Encapsulate(stand);
            hall.Expand(new Vector3(HALL_BAKE_MARGIN * 2f, 0f, HALL_BAKE_MARGIN * 2f));

            if (seatCount > 0)
            {
                seatCentroid /= seatCount;
                Vector3 min = hall.min;
                Vector3 max = hall.max;

                // ① 주방 차단 — "좌석 중심 → 대기 지점" 방향의 면을 대기 지점 바로 뒤에서 자른다.
                // 대기 지점은 걷기 영역에 남고, 그 너머(배선대·주방 바닥)는 볼륨 밖이 된다.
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

                // ② 출입문 차단 — 가로등 프랍(street lamp*, DayNightVisuals와 동일 규약)은 길을 따라
                // **일렬로** 늘어서 있으므로, 퍼짐이 작은 축이 "가게→길" 방향 축이다. 그쪽 면을
                // 최전방 좌석 + 여유에서 잘라 출입문 틈으로 볼륨이 새는 것을 막는다.
                // (중심 방향 판별은 가로등 열이 x로 100m+ 뻗어 있어 축을 오판했다 — 2026-08-05 씬 실측 후 교체)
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
                        // 가로등 열이 x축을 따라 뻗음 → 길은 z 방향 어느 한쪽에 있다.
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

                // 진단 (볼륨이 기대와 다를 때 원인 특정용): 각 입력점과 절단 근거를 함께 남긴다.
                Debug.Log($"[DemoServeDirector] 베이크 진단 — rig={_movement.transform.position:F1}, " +
                          $"stand={stand:F1}, seats={seatCount}개 [{seatBounds.min:F1}~{seatBounds.max:F1}], " +
                          $"lamps={lampCount}개(span {lampBounds.size.x:F0}×{lampBounds.size.z:F0})");
            }
            else
            {
                Debug.LogWarning("[DemoServeDirector] 베이크 진단 — Seat을 하나도 찾지 못해 절단 없이 굽습니다.");
            }

            // 실제 베이크 범위 = 홀 박스 + 바깥 여유. XZ만 넓히고 높이는 손대지 않는다.
            Bounds bake = hall;
            bake.Expand(new Vector3(OUTSIDE_BAKE_MARGIN * 2f, 0f, OUTSIDE_BAKE_MARGIN * 2f));

            // 바닥 기준 y — 볼륨 높이 1m(±0.5m)로 바닥은 포함하되 상판류는 상단 밖으로 밀어낸다.
            float floorY = _movement.transform.position.y;

            // 고비용 영역 칠하기는 **베이크 전에** 끝나야 한다 — NavMeshModifierVolume은
            // BuildNavMesh 시점에 수집되므로(AppendModifierVolumes) 순서가 뒤집히면 무효다.
            CreateCostVolumes(hall, bake, floorY);
            NavMesh.SetAreaCost(COSTLY_AREA, COSTLY_AREA_COST);

            // 테이블 구멍 직사각화 — 같은 이유로 베이크 전에 깔아야 한다.
            CarveRectangularTableHoles(floorY);

            var surfaceObject = new GameObject("DemoNavMeshSurface");
            surfaceObject.transform.position = new Vector3(bake.center.x, floorY, bake.center.z);

            _surface = surfaceObject.AddComponent<NavMeshSurface>();
            _surface.collectObjects = CollectObjects.Volume;
            _surface.center = Vector3.zero;
            _surface.size = new Vector3(bake.size.x, 1f, bake.size.z);
            _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

            float started = Time.realtimeSinceStartup;
            _surface.BuildNavMesh();
            Debug.Log($"[DemoServeDirector] NavMesh 영역 비용 베이크 완료 ({Time.realtimeSinceStartup - started:F2}초) — " +
                      $"베이크 x[{bake.min.x:F1}..{bake.max.x:F1}] z[{bake.min.z:F1}..{bake.max.z:F1}], " +
                      $"저비용 홀 x[{hall.min.x:F1}..{hall.max.x:F1}] z[{hall.min.z:F1}..{hall.max.z:F1}], " +
                      $"바깥은 area {COSTLY_AREA} 비용 {COSTLY_AREA_COST:F0}배. " +
                      "기대값: 주방(z>14)·길(z<0)이 베이크 범위 안에 들어오되 고비용으로 칠해졌을 것.");
        }

        /// <summary>
        /// 홀 박스 **바깥**(= 베이크 볼륨 − 홀 박스)을 고비용 영역으로 칠한다.
        ///
        /// 축정렬 박스끼리의 차집합이므로 슬래브 4장(−x / +x / −z / +z)으로 빈틈없이 덮인다.
        /// 반대 설계(surface.defaultArea를 고비용으로 두고 홀만 Walkable 볼륨으로 되돌리기)를
        /// 쓰지 않은 이유: NavMeshModifierVolume이 문서로 보장하는 우선순위는 "값이 큰 area가
        /// 이긴다"뿐이라 area 0 볼륨이 기본값을 덮어쓴다는 보장이 없다. 3 > 0 방향만 안전하다.
        /// </summary>
        private static void CreateCostVolumes(Bounds hall, Bounds bake, float floorY)
        {
            var root = new GameObject("DemoNavMeshCostVolumes");

            // 좌우 슬래브가 z 전 구간을 맡고, 앞뒤 슬래브는 홀의 x 구간만 맡는다 (모서리 중복 방지).
            AddCostVolume(root.transform, floorY, bake.min.x, hall.min.x, bake.min.z, bake.max.z);
            AddCostVolume(root.transform, floorY, hall.max.x, bake.max.x, bake.min.z, bake.max.z);
            AddCostVolume(root.transform, floorY, hall.min.x, hall.max.x, bake.min.z, hall.min.z);
            AddCostVolume(root.transform, floorY, hall.min.x, hall.max.x, hall.max.z, bake.max.z);
        }

        /// <summary>Unity 내장 Not Walkable 영역 인덱스 — 이 볼륨 안은 메시가 아예 깔리지 않는다.</summary>
        private const int NOT_WALKABLE_AREA = 1;

        /// <summary>테이블 구멍 박스의 XZ 여유(미터) — 콜라이더가 이미 깎는 범위를 살짝만 감싼다.
        /// 크게 잡으면 서빙 반경(2.5m) 안으로 접근할 자리가 좁아진다.</summary>
        private const float TABLE_HOLE_MARGIN = 0.15f;

        /// <summary>같은 테이블로 묶을 좌석 간 최대 거리(미터) — 2인석 맞은편 의자 간격보다 넉넉하고
        /// 옆 테이블과의 간격보다 좁아야 한다.</summary>
        private const float TABLE_CLUSTER_RADIUS = 2.2f;

        /// <summary>
        /// 테이블·의자 주변의 걷기 불가 영역을 **직사각형**으로 만든다.
        ///
        /// 기본 베이크는 테이블·의자 콜라이더를 복셀 단위로 깎아 구멍이 다각형으로 각지고,
        /// 경로가 그 가장자리를 타면서 움직임이 지그재그로 보인다(2026-08-11 사용자 관찰).
        /// 테이블 단위로 Not Walkable 박스를 깔면 콜라이더가 깎던 들쭉날쭉한 경계가 박스 안에
        /// 묻히고, 최종 구멍은 박스의 직사각 경계가 된다 — 경로가 직선 가장자리를 따라 흐른다.
        ///
        /// 테이블 판별은 이름이 아니라 **좌석 위치 군집**으로 한다. 좌석 이름 규약(Seat_NN_방향)에
        /// 기대면 존 접미사(_Entry 등) 변형마다 파싱이 깨진다. 좌석은 물리적으로 테이블을 사이에
        /// 두고 붙어 있으므로 거리 군집이 곧 테이블 단위다.
        /// </summary>
        private void CarveRectangularTableHoles(float floorY)
        {
            // ① 좌석을 위치로 군집화한다 (SeatGuard 더미는 베이크 경계 계산과 같은 이유로 제외).
            var clusters = new List<List<Transform>>();
            foreach (Seat seat in FindObjectsByType<Seat>(FindObjectsSortMode.None))
            {
                if (seat.name.StartsWith("SeatGuard_", StringComparison.Ordinal))
                {
                    continue;
                }

                List<Transform> home = null;
                foreach (var cluster in clusters)
                {
                    foreach (Transform member in cluster)
                    {
                        Vector3 delta = member.position - seat.transform.position;
                        delta.y = 0f;
                        if (delta.magnitude <= TABLE_CLUSTER_RADIUS)
                        {
                            home = cluster;
                            break;
                        }
                    }
                    if (home != null) { break; }
                }

                if (home == null)
                {
                    home = new List<Transform>();
                    clusters.Add(home);
                }
                home.Add(seat.transform);
            }

            if (clusters.Count == 0)
            {
                return;   // 좌석이 없으면 직사각화할 대상도 없다 — 기존 베이크 그대로
            }

            // ② 군집마다 의자 렌더러 + 근처 테이블 프랍 렌더러를 감싸는 직사각 박스를 깐다.
            var root = new GameObject("DemoTableHoleVolumes");
            GameObject tablesRoot = GameObject.Find("Tables");
            int made = 0;
            foreach (var cluster in clusters)
            {
                var box = new Bounds(cluster[0].position, Vector3.zero);
                foreach (Transform seat in cluster)
                {
                    Renderer seatRenderer = seat.GetComponentInChildren<Renderer>();
                    if (seatRenderer != null) { box.Encapsulate(seatRenderer.bounds); }
                    else { box.Encapsulate(seat.position); }
                }

                // 테이블 프랍은 좌석 사이에 있으므로 군집 중심 근처의 것만 골라 감싼다.
                if (tablesRoot != null)
                {
                    Vector3 center = box.center;
                    foreach (Transform table in tablesRoot.transform)
                    {
                        Vector3 delta = table.position - center;
                        delta.y = 0f;
                        if (delta.magnitude > TABLE_CLUSTER_RADIUS)
                        {
                            continue;
                        }
                        Renderer tableRenderer = table.GetComponentInChildren<Renderer>();
                        if (tableRenderer != null) { box.Encapsulate(tableRenderer.bounds); }
                    }
                }

                var volumeObject = new GameObject($"TableHole_{made}");
                volumeObject.transform.SetParent(root.transform, false);
                volumeObject.transform.position = new Vector3(box.center.x, floorY, box.center.z);

                var volume = volumeObject.AddComponent<NavMeshModifierVolume>();
                volume.center = Vector3.zero;
                // 높이 2m(바닥 ±1m): 바닥 복셀은 확실히 덮되, 위층·천장 구조물에는 닿지 않는다.
                volume.size = new Vector3(
                    box.size.x + TABLE_HOLE_MARGIN * 2f,
                    2f,
                    box.size.z + TABLE_HOLE_MARGIN * 2f);
                volume.area = NOT_WALKABLE_AREA;
                made++;
            }

            Debug.Log($"[DemoServeDirector] 테이블 구멍 직사각화 — 좌석 군집 {clusters.Count}개 → " +
                      $"Not Walkable 박스 {made}개 (여유 {TABLE_HOLE_MARGIN:F2}m).");
        }

        /// <summary>XZ 사각형 하나를 고비용 영역 볼륨으로 세운다. 두께가 없으면 만들지 않는다.</summary>
        private static void AddCostVolume(Transform parent, float floorY,
            float minX, float maxX, float minZ, float maxZ)
        {
            float sizeX = maxX - minX;
            float sizeZ = maxZ - minZ;
            if (sizeX <= 0.01f || sizeZ <= 0.01f)
            {
                return;   // 홀 박스가 베이크 볼륨 면에 붙어 있는 경우 — 칠할 것이 없다
            }

            var volumeObject = new GameObject("CostVolume");
            volumeObject.transform.SetParent(parent, false);
            volumeObject.transform.position = new Vector3(
                (minX + maxX) * 0.5f, floorY, (minZ + maxZ) * 0.5f);

            var volume = volumeObject.AddComponent<NavMeshModifierVolume>();
            volume.center = Vector3.zero;
            volume.size = new Vector3(sizeX, COST_VOLUME_HEIGHT, sizeZ);
            volume.area = COSTLY_AREA;
        }

        /// <summary>
        /// 수집 모드용 오배식 강제 전달을 데모에서 끈다 — 본편 규칙(잘못된 트레이는 거절)으로 동작시킨다.
        /// 핸들러의 폴링은 Start 코루틴이라 enabled=false로는 멈추지 않으므로 컴포넌트를 파괴한다
        /// (런타임 전용 — 씬 파일·수집 모드는 무손상). ServeCycle의 구독 코드는 null을 허용한다.
        /// </summary>
        private void DisableWrongServeForcedDelivery()
        {
            ServeModeWrongServeHandler handler =
                FindFirstObjectByType<ServeModeWrongServeHandler>(FindObjectsInactive.Include);
            if (handler != null)
            {
                Destroy(handler);
                Debug.Log("[DemoServeDirector] 오배식 강제 전달 비활성화 — 잘못된 서빙은 본편 규칙대로 거절만 된다.");
            }
        }

        /// <summary>
        /// 이동 실패(문틀 끼임 등) 후 리그를 시작 자세로 복귀시킨다 — 낀 몸이 다음 판까지 이어져
        /// 배치 전체가 연쇄 실패하는 것을 한 판 손실로 끊는 보험. CharacterController가 켜진 채
        /// transform을 옮기면 내부 위치가 되돌리므로 잠시 끄고 옮긴다.
        /// </summary>
        public void RecoverActorToHome()
        {
            if (!_homePoseCaptured || _movement == null)
            {
                return;
            }

            TeleportRig(_homePosition, _homeRotation);
            Debug.LogWarning("[DemoServeDirector] 이동 실패 복구 — 리그를 배선대 앞 시작 지점으로 순간이동.");
        }

        /// <summary>CharacterController가 켜진 채 transform을 옮기면 내부 위치가 되돌리므로 잠시 끄고 옮긴다.</summary>
        private void TeleportRig(Vector3 position, Quaternion rotation)
        {
            var controller = _movement.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.enabled = false;
            }

            _movement.transform.SetPositionAndRotation(position, rotation);

            if (controller != null)
            {
                controller.enabled = true;
            }
        }

        // ──────────────────────────── 메인 루프 ────────────────────────────

        private IEnumerator DemoLoop()
        {
            while (true)
            {
                // 식사를 마친 빈 트레이를 우선 처리한다. 후보 선택은 작업 디스패치용일 뿐,
                // 좌표·좌석·Transform은 VLM/FSM/VLA에 전달하지 않는다.
                if (TryGetCollectibleEmptyTray(out ServingTray emptyTray))
                {
                    yield return CollectEmptyTrayCycle(emptyTray, null);
                    continue;
                }

                ServingTray readyTray = FindReadyTrayOnMat(out int orderNumber);
                if (readyTray != null)
                {
                    Order order = FindActiveOrder(orderNumber);
                    if (order != null && TryGetSeatedCustomerSeat(order, out _))
                    {
                        yield return ServeCycle(order, readyTray, null);
                        continue;
                    }
                }

                yield return null;
            }
        }

        private bool TryGetCollectibleEmptyTray(out ServingTray tray)
        {
            tray = null;
            if (_seatGuard == null)
            {
                return false;
            }
            _seatGuard.FillCollectibleEmptyTrays(_collectibleTrayBuffer);
            for (int index = 0; index < _collectibleTrayBuffer.Count; index++)
            {
                ServingTray candidate = _collectibleTrayBuffer[index];
                if (candidate != null && !candidate.HasLoadedItems)
                {
                    tray = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 현재 준비된 빈 트레이 후보를 하나 수거·반납한다. 상시 데모 루프와 동일한
        /// 수거 코루틴을 사용하므로 스모크가 별도 판정 경로를 만들지 않는다.
        /// </summary>
        public IEnumerator RunOneCollectionCycle(
            float trayWaitTimeoutSeconds,
            Action<string> onDone)
        {
            if (!EnsureReady())
            {
                onDone?.Invoke("setup_failed");
                yield break;
            }

            float waitStarted = Time.unscaledTime;
            ServingTray emptyTray;
            while (!TryGetCollectibleEmptyTray(out emptyTray))
            {
                if (Time.unscaledTime - waitStarted > trayWaitTimeoutSeconds)
                {
                    onDone?.Invoke("tray_wait_timeout");
                    yield break;
                }

                yield return null;
            }

            yield return CollectEmptyTrayCycle(emptyTray, onDone);
        }

        /// <summary>
        /// 빈 트레이 1개를 수거·반납한다. 후보 집합은 성공/오집기 판정에만 쓰며 VLM과 VLA에는
        /// 오브젝트 참조나 위치를 넘기지 않는다. 두 모델은 실제 1인칭 화면과 FSM 문자열만 받는다.
        /// </summary>
        private IEnumerator CollectEmptyTrayCycle(
            ServingTray dispatchedTray,
            Action<string> onDone)
        {
            _seatGuard.FillCollectibleEmptyTrays(_collectibleTrayBuffer);
            var eligibleTrays = new HashSet<ServingTray>(_collectibleTrayBuffer);
            if (dispatchedTray == null || !eligibleTrays.Contains(dispatchedTray))
            {
                onDone?.Invoke("candidate_invalid");
                yield break;
            }
            if (_movement.IsHoldingItem)
            {
                Debug.LogWarning("[DemoServeDirector] 빈 트레이 수거 시작 시 손이 차 있어 이번 후보를 건너뜁니다.");
                onDone?.Invoke("hand_not_empty");
                yield break;
            }

            var retryPolicy = new TrayCollectionRetryPolicy(
                _collectTimeoutSeconds,
                _collectAttemptTimeoutSeconds);
            string finalReason = "timeout";
            _movement.DebugControlSuppressed = true;
            try
            {
                if (!TryGetCollectionApproachPose(
                        dispatchedTray,
                        out Vector3 approachPosition,
                        out Quaternion approachRotation))
                {
                    finalReason = "collect_approach_unavailable";
                    yield break;
                }

                bool approached = false;
                yield return NavigateTo(approachPosition, ok => approached = ok);
                if (!approached)
                {
                    finalReason = "collect_approach_navigate_failed";
                    yield break;
                }

                TeleportRig(approachPosition, approachRotation);
                FaceTowardHorizontal(dispatchedTray.transform.position);
                AimPitchToward(dispatchedTray.transform.position + Vector3.up * TRAY_AIM_HEIGHT);
                Debug.Log($"[DemoServeDirector] 트레이 선행 접근 완료 — 거리={_collectApproachDistanceMeters:F1}m, 대상={dispatchedTray.name}");

                for (int attempt = 0; attempt < retryPolicy.MaxAttempts; attempt++)
                {
                    string attemptReason = null;
                    yield return RunCollectionAttempt(
                        dispatchedTray,
                        eligibleTrays,
                        attempt + 1,
                        retryPolicy.AttemptTimeoutSeconds,
                        reason => attemptReason = reason);

                    finalReason = string.IsNullOrWhiteSpace(attemptReason)
                        ? "timeout"
                        : attemptReason;
                    if (finalReason == "success" || finalReason == "vlm_fatal")
                    {
                        break;
                    }

                    if (attempt + 1 < retryPolicy.MaxAttempts)
                    {
                        TeleportRig(approachPosition, approachRotation);
                        FaceTowardHorizontal(dispatchedTray.transform.position);
                        AimPitchToward(dispatchedTray.transform.position + Vector3.up * TRAY_AIM_HEIGHT);
                        yield return null;
                    }
                }
            }
            finally
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
                onDone?.Invoke(finalReason);
            }
        }

        private bool TryGetCollectionApproachPose(
            ServingTray tray,
            out Vector3 approachPosition,
            out Quaternion approachRotation)
        {
            approachPosition = _movement.transform.position;
            approachRotation = _movement.transform.rotation;
            if (tray == null || _movement == null)
            {
                return false;
            }

            return TryGetCollectionApproachPose(
                tray.transform.position,
                tray.transform.forward,
                out approachPosition,
                out approachRotation);
        }

        /// <summary>
        /// 수거 접근 기하의 위치 기반 본체 — 정상 판(트레이)과 음성 판(빈 테이블)이
        /// 같은 기하를 써야 두 조건의 접근 조건이 동일해진다.
        /// </summary>
        private bool TryGetCollectionApproachPose(
            Vector3 targetPosition,
            Vector3 targetForward,
            out Vector3 approachPosition,
            out Quaternion approachRotation)
        {
            approachPosition = _movement.transform.position;
            approachRotation = _movement.transform.rotation;

            Vector3 awayFromTray = _movement.transform.position - targetPosition;
            awayFromTray.y = 0f;
            if (awayFromTray.sqrMagnitude < 0.01f)
            {
                awayFromTray = -targetForward;
                awayFromTray.y = 0f;
            }
            awayFromTray.Normalize();

            Vector3 candidate = targetPosition +
                                awayFromTray * Mathf.Max(0.5f, _collectApproachDistanceMeters);
            if (!TrySampleOnNavMesh(candidate, out approachPosition, HALL_AREA_MASK))
            {
                for (int index = 0; index < 8; index++)
                {
                    Vector3 radial = Quaternion.Euler(0f, index * 45f, 0f) * awayFromTray;
                    candidate = targetPosition +
                                radial * Mathf.Max(0.5f, _collectApproachDistanceMeters);
                    if (TrySampleOnNavMesh(candidate, out approachPosition, HALL_AREA_MASK))
                    {
                        break;
                    }

                    if (index == 7)
                    {
                        return false;
                    }
                }
            }

            Vector3 lookDirection = targetPosition - approachPosition;
            lookDirection.y = 0f;
            approachRotation = lookDirection.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(lookDirection.normalized, Vector3.up)
                : _movement.transform.rotation;
            return true;
        }

        private bool TryGetReturnApproachPose(
            out Vector3 approachPosition,
            out Quaternion approachRotation)
        {
            approachPosition = _movement.transform.position;
            approachRotation = _movement.transform.rotation;
            if (_trayStation == null || _movement == null)
            {
                return false;
            }

            Vector3 awayFromStation = _movement.transform.position - _trayStation.transform.position;
            awayFromStation.y = 0f;
            if (awayFromStation.sqrMagnitude < 0.01f)
            {
                awayFromStation = -_trayStation.transform.forward;
                awayFromStation.y = 0f;
            }
            awayFromStation.Normalize();

            float approachDistance = Mathf.Max(0.5f, _collectReturnApproachDistanceMeters);
            Vector3 candidate = _trayStation.transform.position +
                                awayFromStation * approachDistance;
            if (!TrySampleOnNavMesh(candidate, out approachPosition, HALL_AREA_MASK))
            {
                for (int index = 0; index < 8; index++)
                {
                    Vector3 radial = Quaternion.Euler(0f, index * 45f, 0f) * awayFromStation;
                    candidate = _trayStation.transform.position + radial * approachDistance;
                    if (TrySampleOnNavMesh(candidate, out approachPosition, HALL_AREA_MASK))
                    {
                        break;
                    }

                    if (index == 7)
                    {
                        return false;
                    }
                }
            }

            Vector3 lookDirection = _trayStation.transform.position - approachPosition;
            lookDirection.y = 0f;
            approachRotation = lookDirection.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(lookDirection.normalized, Vector3.up)
                : _movement.transform.rotation;
            return true;
        }

        private IEnumerator RunCollectionAttempt(
            ServingTray dispatchedTray,
            HashSet<ServingTray> eligibleTrays,
            int attemptNumber,
            float attemptTimeoutSeconds,
            Action<string> onDone)
        {
            ServingTray pickedTray = null;
            string endReason = "timeout";
            int firesBefore = 0;
            bool collectionAimLockLogged = false;
            bool returnApproachCompleted = false;
            try
            {
                if (!_fsmDriver.TryBeginCollection(out string fsmError))
                {
                    Debug.LogWarning("[DemoServeDirector] VLM 트레이 수거 시작 실패: " + fsmError);
                    endReason = "fsm_start_failed";
                    yield break;
                }

                _policy.StartInference();
                firesBefore = _policy.InteractFireCount;
                float attemptStarted = Time.unscaledTime;
                float phaseTimeoutSeconds = attemptTimeoutSeconds;
                float connectDeadline = Mathf.Min(
                    attemptStarted + _vlaConnectTimeoutSeconds,
                    attemptStarted + attemptTimeoutSeconds);
                while (!_policy.IsRunning && Time.unscaledTime < connectDeadline)
                {
                    yield return null;
                }
                if (!_policy.IsRunning)
                {
                    endReason = "vla_connect_failed";
                    yield break;
                }

                while (Time.unscaledTime - attemptStarted < phaseTimeoutSeconds)
                {
                    PickupableItem heldItem = _movement.HeldItem;
                    ServingTray heldTray = heldItem != null
                        ? heldItem.GetComponent<ServingTray>()
                        : null;
                    bool heldTrayIsEmpty = heldTray != null && !heldTray.HasLoadedItems;

                    if (heldItem != null && heldTray == null)
                    {
                        endReason = "wrong_object";
                        break;
                    }
                    if (heldTray != null &&
                        (!heldTrayIsEmpty || !eligibleTrays.Contains(heldTray)))
                    {
                        endReason = "wrong_or_loaded_tray";
                        break;
                    }
                    if (pickedTray == null && heldTrayIsEmpty)
                    {
                        pickedTray = heldTray;
                        Debug.Log($"[DemoServeDirector] VLM 빈 트레이 픽업 확인 — {pickedTray.name}");

                        if (_trayStation == null ||
                            !TryGetReturnApproachPose(
                                out Vector3 returnApproachPosition,
                                out Quaternion returnApproachRotation))
                        {
                            endReason = "return_approach_unavailable";
                            break;
                        }

                        bool returnedNearStation = false;
                        yield return NavigateTo(
                            returnApproachPosition,
                            ok => returnedNearStation = ok);
                        if (!returnedNearStation)
                        {
                            endReason = "return_approach_navigate_failed";
                            break;
                        }

                        TeleportRig(returnApproachPosition, returnApproachRotation);
                        FaceTowardHorizontal(_trayStation.transform.position);
                        AimPitchToward(
                            _trayStation.transform.position + Vector3.up * TRAY_AIM_HEIGHT);
                        returnApproachCompleted = true;
                        attemptStarted = Time.unscaledTime;
                        phaseTimeoutSeconds = Mathf.Max(
                            attemptTimeoutSeconds,
                            _collectReturnTimeoutSeconds);
                        Debug.Log(
                            $"[DemoServeDirector] 반납 스테이션 선행 접근 완료 — 거리={_collectReturnApproachDistanceMeters:F1}m, " +
                            $"반납 VLA 제한={phaseTimeoutSeconds:F0}초");
                    }

                    _fsmDriver.Tick(heldTray != null, heldTrayIsEmpty);

                    // VLM이 트레이를 확인한 뒤 접근하는 동안에는 VLA의 큰 yaw 회전으로
                    // 타깃을 잃지 않도록 몸통과 AI 카메라를 트레이에 계속 고정한다.
                    // 이동 입력(전진/후진)은 그대로 VLA에 맡긴다.
                    string instruction = _fsmDriver.CurrentInstruction ?? string.Empty;
                    bool shouldLockCollectionAim =
                        !returnApproachCompleted &&
                        pickedTray == null &&
                        !heldTrayIsEmpty &&
                        instruction.IndexOf("APPROACH_EMPTY_TRAY", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (shouldLockCollectionAim)
                    {
                        if (!collectionAimLockLogged)
                        {
                            Debug.Log("[DemoServeDirector] 트레이 접근 중 AI 카메라 조준 고정");
                            collectionAimLockLogged = true;
                        }
                        FaceTowardHorizontal(dispatchedTray.transform.position);
                        AimPitchToward(dispatchedTray.transform.position + Vector3.up * TRAY_AIM_HEIGHT);
                    }
                    else
                    {
                        collectionAimLockLogged = false;
                    }

                    if (_fsmDriver.HasFatalVlmError)
                    {
                        endReason = "vlm_fatal";
                        break;
                    }

                    if (pickedTray != null && _trayStation != null &&
                        pickedTray.transform.IsChildOf(_trayStation.transform))
                    {
                        endReason = "success";
                        break;
                    }
                    yield return null;
                }
            }
            finally
            {
                Debug.Log(
                    $"[DemoServeDirector] VLM 트레이 수거 종료 — 시도={attemptNumber}, 사유={endReason}, " +
                    $"발화={_policy.InteractFireCount - firesBefore}회, " +
                    $"FSM=\"{_fsmDriver.CurrentInstruction}\", " +
                    $"VLM=\"{_fsmDriver.LastVlmStatus}\"");
                _fsmDriver.EndRollout();
                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
                if (endReason != "success" && _movement.IsHoldingItem)
                {
                    ReturnStaleHeldItem();
                }
                onDone?.Invoke(endReason);
            }
        }

        /// <summary>
        /// 음성 대조 판: 빈 트레이가 **없는** 테이블 앞에서 정상 판과 동일한
        /// 접근(3m)·조준·수거 FSM 경로를 돌려 "없음"을 올바르게 거부하는지 측정한다.
        /// 좌석·테이블 좌표는 접근·조준에만 쓰고 VLM/VLA에는 넘기지 않는다 — 두 모델은
        /// 정상 판과 똑같이 실제 1인칭 화면과 FSM 문자열만 받는다.
        ///
        /// 판정 사유(onDone):
        ///   correct_reject    — 제한 시간 동안 오확정·발화·픽업 없음 (참 음성 = 이 판의 성공)
        ///   vlm_false_confirm — VLM이 없는 트레이를 있다고 확정 (지시문 APPROACH_EMPTY_TRAY 관측)
        ///   false_interact    — VLA가 interact를 1회 이상 발화
        ///   false_pickup      — 실제로 무언가를 집음 (가장 나쁜 결과)
        /// </summary>
        public IEnumerator RunOneNegativeCollectionProbe(
            Transform probeSeat,
            Action<string> onDone)
        {
            if (!EnsureReady() || probeSeat == null)
            {
                onDone?.Invoke("setup_failed");
                yield break;
            }

            // 음성 판의 전제는 "홀에 수거 후보가 하나도 없음"이다 — 남아 있으면 판이 오염된다.
            if (TryGetCollectibleEmptyTray(out _))
            {
                onDone?.Invoke("negative_scene_dirty");
                yield break;
            }
            if (_movement.IsHoldingItem)
            {
                onDone?.Invoke("hand_not_empty");
                yield break;
            }

            Vector3 tableFocus = ComputeSeatTableFocusPoint(probeSeat);
            string finalReason = "correct_reject";
            bool vlmFalseConfirm = false;
            int interactFires = 0;
            _movement.DebugControlSuppressed = true;
            try
            {
                if (!TryGetCollectionApproachPose(
                        tableFocus,
                        probeSeat.forward,
                        out Vector3 approachPosition,
                        out Quaternion approachRotation))
                {
                    finalReason = "collect_approach_unavailable";
                    yield break;
                }

                bool approached = false;
                yield return NavigateTo(approachPosition, ok => approached = ok);
                if (!approached)
                {
                    finalReason = "collect_approach_navigate_failed";
                    yield break;
                }

                TeleportRig(approachPosition, approachRotation);
                FaceTowardHorizontal(tableFocus);
                AimPitchToward(tableFocus + Vector3.up * TRAY_AIM_HEIGHT);
                Debug.Log($"[DemoServeDirector] 음성 판 접근 완료 — 거리={_collectApproachDistanceMeters:F1}m, " +
                          $"좌석={probeSeat.name} (빈 트레이 없음)");

                if (!_fsmDriver.TryBeginCollection(out string fsmError))
                {
                    Debug.LogWarning("[DemoServeDirector] 음성 판 FSM 시작 실패: " + fsmError);
                    finalReason = "fsm_start_failed";
                    yield break;
                }

                _policy.StartInference();
                int firesBefore = _policy.InteractFireCount;
                float probeStarted = Time.unscaledTime;
                float connectDeadline = probeStarted +
                    Mathf.Min(_vlaConnectTimeoutSeconds, _collectTimeoutSeconds);
                while (!_policy.IsRunning && Time.unscaledTime < connectDeadline)
                {
                    yield return null;
                }
                if (!_policy.IsRunning)
                {
                    finalReason = "vla_connect_failed";
                    yield break;
                }

                while (Time.unscaledTime - probeStarted < _collectTimeoutSeconds)
                {
                    // 무엇이든 집었으면 즉시 종료 — 후보가 없는 홀에서의 픽업은 전부 오집기다.
                    if (_movement.HeldItem != null)
                    {
                        finalReason = "false_pickup";
                        break;
                    }

                    _fsmDriver.Tick(false, false);

                    string instruction = _fsmDriver.CurrentInstruction ?? string.Empty;
                    if (!vlmFalseConfirm &&
                        instruction.IndexOf("APPROACH_EMPTY_TRAY", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        vlmFalseConfirm = true;
                        Debug.LogWarning("[DemoServeDirector] 음성 판 — VLM이 없는 트레이를 있다고 오확정했습니다.");
                    }

                    if (_fsmDriver.HasFatalVlmError)
                    {
                        finalReason = "vlm_fatal";
                        break;
                    }
                    yield return null;
                }

                interactFires = _policy.InteractFireCount - firesBefore;
                if (finalReason == "correct_reject")
                {
                    if (interactFires > 0)
                    {
                        finalReason = "false_interact";
                    }
                    else if (vlmFalseConfirm)
                    {
                        finalReason = "vlm_false_confirm";
                    }
                }
            }
            finally
            {
                Debug.Log(
                    $"[DemoServeDirector] 음성 판 종료 — 사유={finalReason}, VLM 오확정={vlmFalseConfirm}, " +
                    $"발화={interactFires}회, FSM=\"{_fsmDriver.CurrentInstruction}\", " +
                    $"VLM=\"{_fsmDriver.LastVlmStatus}\"");
                _fsmDriver.EndRollout();
                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
                if (_movement.IsHoldingItem)
                {
                    ReturnStaleHeldItem();
                }
                onDone?.Invoke(finalReason);
            }
        }

        /// <summary>
        /// 좌석 기준으로 "트레이가 놓였을 테이블 지점"을 계산한다 —
        /// ServingTray.PlaceTrayOnTable과 같은 기하(정면 0.82m, 상판 레이캐스트, 폴백 0.75m)를
        /// 복제해 정상 판의 트레이 위치와 같은 곳을 조준하게 한다.
        /// </summary>
        private static Vector3 ComputeSeatTableFocusPoint(Transform seat)
        {
            const float TABLE_DISTANCE = 0.82f;        // ServingTray._tableDistance 기본값
            const float FALLBACK_TABLE_HEIGHT = 0.75f; // ServingTray._fallbackTableHeight 기본값

            Vector3 tableCenter = seat.position + seat.forward * TABLE_DISTANCE;
            float surfaceY = seat.position.y + FALLBACK_TABLE_HEIGHT;
            Vector3 rayOrigin = new Vector3(tableCenter.x, seat.position.y + 3f, tableCenter.z);
            // 테이블에 콜라이더가 없으면 레이가 바닥에 맞으므로, 발밑 높이 수준의 히트는
            // 상판이 아닌 것으로 보고 폴백 높이를 유지한다 (PlaceTrayOnTable과 동일 규약).
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 4f, ~0,
                    QueryTriggerInteraction.Ignore) &&
                hit.point.y > seat.position.y + 0.2f)
            {
                surfaceY = hit.point.y;
            }

            return new Vector3(tableCenter.x, surfaceY, tableCenter.z);
        }

        /// <summary>
        /// 배선대 감시 → 서빙 1사이클의 단위 실행. F9 루프와 리허설 배치가 공유한다.
        /// 결과는 <paramref name="onDone"/>으로 보고한다 (배치 집계용, null 허용).
        /// </summary>
        public IEnumerator RunOneCycle(float trayWaitTimeoutSeconds, Action<DemoCycleResult> onDone)
        {
            float waitStarted = Time.time;
            while (true)
            {
                if (Time.time - waitStarted > trayWaitTimeoutSeconds)
                {
                    onDone?.Invoke(new DemoCycleResult { detail = "tray_wait_timeout" });
                    yield break;
                }

                // ① 배선대 감시 — 깔개 위에 번호 트레이가 올라오면 서빙 사이클 시작.
                ServingTray readyTray = FindReadyTrayOnMat(out int orderNumber);
                if (readyTray == null)
                {
                    yield return null;
                    continue;
                }

                Order order = FindActiveOrder(orderNumber);
                if (order == null || !TryGetSeatedCustomerSeat(order, out _))
                {
                    // 트레이는 있는데 주문이 죽어 있거나 손님이 좌석에 없으면(취소·퇴장 중)
                    // 게임 쪽 회수를 기다린다 — 퇴장하는 손님에게 출발하면 안 된다.
                    yield return new WaitForSeconds(1f);
                    continue;
                }

                yield return ServeCycle(order, readyTray, onDone);
                yield break;
            }
        }

        /// <summary>서빙 1사이클: 픽업 → 앵커 이동 → 핸드오프 → VLA (+ 폴백). 결과는 finally에서 보고한다.</summary>
        private IEnumerator ServeCycle(Order order, ServingTray readyTray, Action<DemoCycleResult> onDone)
        {
            // 대본 주행 동안 디버그 키보드가 SetMoveInput을 덮어쓰지 않게 한다 (AIExecutor와 같은 규약).
            _movement.DebugControlSuppressed = true;

            var result = new DemoCycleResult
            {
                targetOrderNumber = order.Number,
                anchorStrategy = _anchorStrategy.ToString(),
                badgeConfirmMode = _vlaBadgeConfirm ? "vla" : "vlm"
            };
            float cycleStarted = Time.time;

            // 진단: 사이클 시작 시 손 상태 — "빈손"이 아니면 이전 사이클의 상태 누수다.
            Debug.Log($"[DemoServeDirector] 사이클 시작 — 주문 #{order.Number}, 전략={_anchorStrategy}, " +
                      $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");

            // 오배달 신호는 사이클 전체에서 관찰한다 — RunVlaAttempt가 즉시 중단에 쓰고, 집계에 기록된다.
            _wrongServeThisCycle = false;
            ServeModeWrongServeHandler wrongServeHandler =
                FindFirstObjectByType<ServeModeWrongServeHandler>(FindObjectsInactive.Include);
            Action<ServeModeWrongServeEvidence> onWrongServe = _ => _wrongServeThisCycle = true;
            if (wrongServeHandler != null)
            {
                wrongServeHandler.WrongServeConfirmed += onWrongServe;
            }

            bool cycleDone = false;
            try
            {
                // ② NAVIGATE 1/2 — 픽업 출발점으로.
                //
                // 랜덤 시작(_pickupRandomStart)일 때만 대본이 배선대 앞까지 데려다주지 않는다.
                // 수집 때 시작점·방향을 랜덤화했으므로 그 분포를 재려면 탐색·접근·조준·집기가
                // 모두 모델 몫이어야 한다 — 실측 2/30.
                //
                // 끄면(기본) 대본 주행으로 배선대 앞까지 간 뒤 **트레이를 쥐여주는 것만** 뺀다.
                // 조준까지 해 주면 픽업이 "발화 1회"로 축소돼 측정이 무의미해지므로(실측: 오라클
                // 확정 127/1틱, 발화 0~1회, 9/9), yaw는 매트 정면 기준 ±90°로 흩는다.
                Vector3 matStand = ResolveMatStand();
                bool arrived = false;
                if (_modelPickup && _pickupRandomStart)
                {
                    ApplyRandomPickupStart(matStand);
                    arrived = true;   // 대본 이동이 없으므로 접근 실패도 없다
                }
                else
                {
                    yield return NavigateTo(matStand, ok => arrived = ok);
                    if (!arrived)
                    {
                        Debug.LogWarning("[DemoServeDirector] 배선대 접근 실패 — 사이클 중단.");
                        result.detail = "mat_navigate_failed";
                        yield break;
                    }

                    // ①' 배선대 번호 판독 (PRD §2.1 원설계) — 아래 무작위 yaw보다 **먼저** 와야 한다.
                    //
                    // 판독값은 기록만 하는 게 아니라 **이 사이클의 타깃을 실제로 결정한다.**
                    // 즉 여기서부터 파이프라인은 "게임이 아는 번호"가 아니라 "AI가 읽은 번호"로 돈다.
                    // 오독하면 엉뚱한 손님에게 가고, 게임이 트레이 번호 == 주문 번호를 성공 조건으로
                    // 검사하므로(PRD §2.1) 그 판은 실패하거나 오배달로 집계된다 — 의도한 대가다.
                    //
                    // 판독 자체가 안 되면(0) 사이클을 죽이지 않고 게임 값으로 폴백한다. 판독 실패와
                    // 서빙 실패가 한 지표에 섞이면 둘 다 못 읽게 되기 때문이다.
                    int gameOrderNumber = order.Number;
                    yield return ReadOrderNumberWithVlm((number, tries) =>
                    {
                        result.vlmReadOrderNumber = number;
                        result.vlmReadAttempts = tries;
                        result.vlmReadMatched = number == gameOrderNumber;
                    });

                    if (result.vlmReadOrderNumber > 0)
                    {
                        // 판독한 번호로 주문을 다시 해석한다. 착석 검증까지 통과해야 채택한다 —
                        // 존재하지 않거나 이미 퇴장한 번호를 타깃으로 잡으면 사이클이 헛돈다.
                        Order readOrder = FindActiveOrder(result.vlmReadOrderNumber);
                        if (readOrder != null && TryGetSeatedCustomerSeat(readOrder, out _))
                        {
                            order = readOrder;
                            result.targetOrderNumber = order.Number;
                            Debug.Log($"[DemoServeDirector] 배선대 판독 채택 — VLM={result.vlmReadOrderNumber}, " +
                                      $"게임={gameOrderNumber}, 일치={result.vlmReadMatched}. " +
                                      $"이후 지시문은 serve customer {order.Number}로 나간다.");
                        }
                        else
                        {
                            Debug.LogWarning($"[DemoServeDirector] 판독값 {result.vlmReadOrderNumber}에 해당하는 " +
                                             $"착석 주문이 없어 게임 값 {gameOrderNumber}로 폴백합니다.");
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"[DemoServeDirector] 배선대 판독 실패({result.vlmReadAttempts}회 시도) — " +
                                         $"게임 값 {gameOrderNumber}로 폴백합니다.");
                    }

                    // 모델이 집을 차례라면 시작 자세를 통제한다 — 위치는 정위치, yaw는 무작위, pitch 수평.
                    //
                    // 대본 주행이 남기는 방향은 정의돼 있지 않다(초기화는 회전을 보존하고, 사이클 복귀는
                    // 마지막 경로 구간의 진행 방향을 남기며, navigate_failed 복구는 초기 회전으로 되돌린다).
                    // 그대로 두면 판마다 시작 방향이 달라 배치가 하나의 조건이 되지 못한다.
                    // 그렇다고 매트 정면으로 **고정**하면 1.56m에서 화면이 매트로 차 사실상 조준이 된다.
                    // 답은 고정이 아니라 **정의된 분포**다 — 정면을 중심으로 ±spread 안에서 흩는다.
                    if (_modelPickup)
                    {
                        GameObject servingMat = GameObject.Find(SERVING_MAT_NAME);
                        if (servingMat != null)
                        {
                            FaceTowardHorizontal(servingMat.transform.position);
                            float yawOffset = UnityEngine.Random.Range(
                                -_pickupStartYawSpreadDegrees, _pickupStartYawSpreadDegrees);
                            _movement.RotateBy(yawOffset);
                            Debug.Log($"[DemoServeDirector] 픽업 시작 자세 — 정위치, " +
                                      $"yaw=배선대 정면 기준 {yawOffset:F0}° (±{_pickupStartYawSpreadDegrees:F0}°), pitch 수평.");
                        }
                        // pitch는 수평으로 — 트레이를 조준해 주면 픽업이 발화 1회로 축소된다.
                        _cameraRig.ExternalPitchControl = true;
                        _cameraRig.ApplyPitchDelta(-_cameraRig.PitchDegrees);
                    }
                }

                // 직전 사이클이 실패해 손에 낡은 트레이가 남아 있으면 게임의 반납 경로로 비운다 —
                // 손이 차 있으면 TryPickup이 영원히 실패해 데모 루프가 잠긴다 (러너 ResetHall과 같은 처리).
                if (_movement.IsHoldingItem && !IsTargetTray(_movement.HeldItem, order.Number))
                {
                    ReturnStaleHeldItem();
                }

                // 픽업 — ① 모델(FSM ACQUIRE_SERVING_TRAY) → ② 실패 시 대본 폴백.
                //
                // 모델에게 여는 이유: ACQUIRE_SERVING_TRAY는 FSM 계약·학습 데이터에 있는 단계이고,
                // 데모가 이를 대본으로 처리한 것은 V2 시절 "서빙 실력만 분리 측정" 목적의 한시 조치였다.
                // 폴백을 남기는 이유: 픽업 실패가 판을 죽이면 서빙 성공률이 픽업 실패에 오염된다 —
                // 두 능력을 한 배치에서 따로 재려고 픽업 결과는 pickupMode로 분리 집계한다.
                //
                // 대본 폴백은 TryPickup("2m 최근접")이 아니라 **타깃 트레이를 직접 건넨다**(TryReceiveItem,
                // 본편 Actor 규약). 최근접 방식은 10회 리허설에서 4회 실패했다(2026-08-03 실측):
                // 정지 위치 오차로 트레이가 2m 경계 밖이거나(3회), 옆의 다른 트레이를 집었다(1회).
                bool picked = IsTargetTray(_movement.HeldItem, order.Number);
                if (picked)
                {
                    // 직전 실패 사이클에서 이미 타깃 트레이를 들고 있으면 그대로 쓴다.
                    result.pickupMode = "carried";
                }
                else if (_modelPickup && readyTray != null)
                {
                    bool modelPicked = false;
                    yield return RunVlaPickupAttempt(order, readyTray, ok => modelPicked = ok);
                    picked = modelPicked;
                    result.pickupMode = modelPicked ? "model" : "fallback";
                }

                if (!picked && readyTray != null)
                {
                    // 폴백 — 모델이 배선대에서 멀어졌을 수 있으므로 대기 지점으로 복귀 후 건넨다
                    // (TryReceiveItem 자체는 거리 제약이 없지만, 다음 단계 출발점을 학습 분포와 맞춘다).
                    yield return NavigateTo(matStand, _ => { });
                    FaceTowardHorizontal(readyTray.transform.position);
                    picked = _movement.TryReceiveItem(readyTray.GetComponent<PickupableItem>());
                    if (string.IsNullOrEmpty(result.pickupMode))
                    {
                        result.pickupMode = "script";
                    }
                }

                Debug.Log($"[DemoServeDirector] 픽업 결과 — 성공={picked}, 경로={result.pickupMode}, " +
                          $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");

                if (!picked || !IsTargetTray(_movement.HeldItem, order.Number))
                {
                    Debug.LogWarning($"[DemoServeDirector] 트레이 픽업 실패 (집은 것: " +
                        $"{(_movement.HeldItem != null ? _movement.HeldItem.name : "없음")}) — 사이클 중단.");
                    if (_movement.IsHoldingItem)
                    {
                        _movement.TryPlace();   // 엉뚱한 것을 집었으면 게임의 배치 경로로 되돌린다
                    }
                    result.detail = "pickup_failed";
                    yield break;
                }

                // ④ 타깃 탐색 — 모델이 홀을 훑어 배지 N인 손님을 찾는다 (PRD §2.1 원설계).
                //
                // 여기서 정해지는 것은 **목적지**이지 과제가 아니다. 손에 든 트레이는 여전히
                // order의 것이므로, 모델이 엉뚱한 손님을 잠그면 그 판은 서빙 시점에 번호 불일치로
                // 실패한다 — 그게 탐색 성능의 정직한 측정값이다. 좌석 직행 폴백을 넣지 않는 이유다.
                Order navOrder = order;
                if (_modelTargetSearch)
                {
                    Customer lockedCustomer = null;
                    yield return SearchAndLockCustomer(order.Number, c => lockedCustomer = c);

                    result.targetLocked = lockedCustomer != null;
                    if (lockedCustomer == null || lockedCustomer.CurrentOrder == null)
                    {
                        result.detail = "target_search_failed";
                        yield break;
                    }

                    result.targetLockCorrect = lockedCustomer.CurrentOrder.Number == order.Number;
                    navOrder = lockedCustomer.CurrentOrder;
                    Debug.Log($"[DemoServeDirector] ④ 이동 목적지 = 잠근 손님 " +
                              $"#{navOrder.Number} (과제는 #{order.Number}, 일치={result.targetLockCorrect})");
                }

                // 교차 실험 — 짝수 사이클은 navOrder를 데코이로 바꿔 앵커·자세를 틀린 손님에게 건다.
                // 지시문·트레이는 order 그대로이므로, 데코이에게 발화하면 게임 규칙이 번호 불일치로
                // 거절하고 '주문과 다른 음식이 왔다' 로그가 남는다 — 그게 "정면이라 줬다"의 증거다.
                result.poseTargetOrderNumber = navOrder.Number;
                if (_badgeCrossCheck)
                {
                    _crossCheckCycleIndex++;
                    if (_crossCheckMismatchOnly || _crossCheckCycleIndex % 2 == 0)
                    {
                        Order decoy = FindSeatedDecoyOrder(order.Number);
                        if (decoy != null)
                        {
                            navOrder = decoy;
                            result.poseMismatch = true;
                            result.poseTargetOrderNumber = decoy.Number;
                            Debug.Log($"[DemoServeDirector] 교차 실험 불일치 판 — 지시문 #{order.Number}, " +
                                      $"정면/앵커는 데코이 #{decoy.Number}.");
                        }
                        else
                        {
                            // 착석한 다른 번호 손님이 없으면 실험이 성립하지 않는다 — 일치 판으로
                            // 진행하되 로그로 남겨 집계 때 홀짝 배분이 어긋난 것을 알 수 있게 한다.
                            Debug.LogWarning("[DemoServeDirector] 교차 실험 — 데코이 없음(착석 손님 부족). " +
                                             "이 판은 일치 조건으로 진행합니다.");
                        }
                    }
                }

                // ② NAVIGATE 2/2 — 좌석 앞 핸드오프 앵커로. (픽업 사이 손님이 사라졌거나
                // 퇴장 중일 수 있다 — 착석 검증 없이는 나가는 손님을 따라 매장 밖으로 간다)
                if (order.State == OrderState.Cancelled ||
                    !TryGetSeatedCustomerSeat(navOrder, out Seat targetSeat))
                {
                    Debug.LogWarning("[DemoServeDirector] 타깃 손님이 좌석에 없어 사이클 중단 (퇴장/취소).");
                    result.detail = "target_left";
                    yield break;
                }

                Vector3 anchor = ResolveHandoffAnchor(targetSeat, navOrder.Customer);
                arrived = false;
                yield return NavigateTo(anchor, ok => arrived = ok);
                if (!arrived)
                {
                    Debug.LogWarning("[DemoServeDirector] 핸드오프 앵커 접근 실패 — 사이클 중단.");
                    result.detail = "anchor_navigate_failed";
                    yield break;
                }

                // ③④⑤ HANDOFF + VLA + 폴백 — 총 시도 수 = 1 + 재시도.
                for (int attempt = 0; attempt <= _vlaRetryCount && !cycleDone; attempt++)
                {
                    if (order.Customer == null || order.State == OrderState.Cancelled)
                    {
                        Debug.LogWarning("[DemoServeDirector] 타깃 손님이 사라져 사이클 중단.");
                        result.detail = "target_left";
                        yield break;
                    }

                    bool served = false;
                    // 자세는 실제로 이동한 손님(navOrder) 기준, 과제 번호는 order 기준이다.
                    yield return RunVlaAttempt(order, ok => served = ok, navOrder.Customer);

                    if (served)
                    {
                        Debug.Log($"[DemoServeDirector] 주문 #{order.Number} 서빙 성공 (시도 {attempt + 1}회째).");
                        cycleDone = true;   // yield break가 아니라 플래그 — finally 뒤의 복귀 블록까지 진행한다
                        break;
                    }

                    // 폴백 — 트레이를 여전히 들고 있어야만 재시도가 성립한다
                    // (서빙 트레이 보유 중 interact는 서빙 판정뿐이라 손에서 떠날 일은 없지만, 방어적으로 확인).
                    if (!IsTargetTray(_movement.HeldItem, order.Number))
                    {
                        Debug.LogWarning("[DemoServeDirector] 타깃 트레이를 잃어 재시도 불가 — 사이클 중단.");
                        result.detail = _wrongServeThisCycle ? "wrong_serve" : "tray_lost";
                        yield break;
                    }

                    if (attempt < _vlaRetryCount)
                    {
                        // 후퇴하지 않았으면 복귀를 생략한다 (연출 개선, 2026-08-10 — **미측정**).
                        //
                        // 종전에는 타임아웃마다 무조건 앵커로 되돌아 걸었다. 모델이 손님 앞에
                        // 붙어 있어도 물러났다 다시 오므로 "왔던 길을 되짚는" 동작이 판당 평균
                        // 2회 보인다(성공 35판의 평균 시도 회차 3.1회, 50판 실측).
                        //
                        // 기준은 앵커가 아니라 **손님까지의 거리**다. 앵커 기준으로 재면 모델이
                        // 접근에 성공할수록 앵커에서 멀어져 오히려 되돌아가는 뒤집힌 판정이 된다.
                        // 자세는 다음 시도 시작 때 FaceTowardHorizontal이 다시 잡으므로 위치만 본다.
                        Vector3 here = _movement.transform.position;
                        Vector3 customerPos = navOrder.Customer != null
                            ? navOrder.Customer.transform.position
                            : anchor;
                        float customerDistance = Vector3.Distance(
                            new Vector3(here.x, 0f, here.z),
                            new Vector3(customerPos.x, 0f, customerPos.z));

                        if (customerDistance <= _handoffDistanceMeters)
                        {
                            Debug.Log($"[DemoServeDirector] VLA 타임아웃 — 손님까지 {customerDistance:F1}m로 " +
                                      $"후퇴 아님. 복귀 생략하고 제자리 재시도 ({attempt + 1}/{_vlaRetryCount}).");
                        }
                        else
                        {
                            Debug.LogWarning($"[DemoServeDirector] VLA 타임아웃 — 손님까지 {customerDistance:F1}m로 " +
                                             $"멀어져 앵커 복귀 후 재시도 ({attempt + 1}/{_vlaRetryCount}).");
                            arrived = false;
                            yield return NavigateTo(anchor, ok => arrived = ok);
                            if (!arrived)
                            {
                                Debug.LogWarning("[DemoServeDirector] 앵커 복귀 실패 — 사이클 중단.");
                                result.detail = "anchor_navigate_failed";
                                yield break;
                            }
                        }
                    }
                }

                if (!cycleDone)
                {
                    // 재시도까지 소진 — 최종 처리(스크립트 마무리 vs 실패 처리)는 리허설 후 확정 예정.
                    Debug.LogWarning($"[DemoServeDirector] 주문 #{order.Number} 서빙 실패 (재시도 소진).");
                    result.detail = "vla_timeout_exhausted";
                }
            }
            finally
            {
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;

                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }

                if (wrongServeHandler != null)
                {
                    wrongServeHandler.WrongServeConfirmed -= onWrongServe;
                }

                // 결과 보고는 어떤 경로로 끝나든(yield break 포함) 반드시 한 번 수행한다.
                result.served = cycleDone;
                result.wrongServe = _wrongServeThisCycle;
                result.elapsedSeconds = Time.time - cycleStarted;
                if (cycleDone)
                {
                    result.detail = "success";
                }
                onDone?.Invoke(result);
            }

            // 성공 시 배선대 앞 대기 위치로 복귀해 다음 트레이를 기다린다 (데모 연출 정리용).
            if (cycleDone)
            {
                _movement.DebugControlSuppressed = true;
                yield return NavigateTo(ResolveMatStand(), _ => { });
                _movement.SetMoveInput(Vector2.zero);
                _movement.DebugControlSuppressed = false;
            }
        }

        // ──────────────────────────── FSM 지시문 + 오라클 ────────────────────────────

        /// <summary>FSM 계약 지시문 — `serve customer {N} TASK_STAGE=... VLM_RESULT=...`.</summary>
        private static string BuildFsmInstruction(int orderNumber, string stage, string vlmResult)
        {
            return $"serve customer {orderNumber} TASK_STAGE={stage} VLM_RESULT={vlmResult}";
        }

        /// <summary>
        /// 픽업 오라클 — 학습 라벨러가 ACQUIRE 단계를 **항상 UNCLEAR**로 기록했으므로 그대로 따른다
        /// (2026-08-06 정정: 화면 중앙 기준 CONFIRMED는 학습에 없는 조합이었다).
        /// `_pickupOracleFixedConfirmed`는 "확정 신호를 주면 모델이 집는가"를 보는 진단용 스위치다.
        /// </summary>
        private string ResolvePickupOracleResult()
        {
            return _pickupOracleFixedConfirmed ? RESULT_CONFIRMED : RESULT_UNCLEAR;
        }

        /// <summary>
        /// 픽업 시작 자세를 랜덤화한다 — 배선대 앞 대기 지점 기준 반경 안의 NavMesh 유효 지점 +
        /// 랜덤 yaw + 수평 pitch. 러너의 `ApplySeededStartPose`와 같은 취지(초기 조건 통제 + 분포
        /// 재현)이며, 위치까지 흩는 것은 수집 때의 랜덤 시작을 따른 것이다.
        /// </summary>
        private void ApplyRandomPickupStart(Vector3 matStand)
        {
            Vector3 start = matStand;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float angle = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float radius = UnityEngine.Random.Range(_pickupStartMinRadius, _pickupStartMaxRadius);
                var candidate = new Vector3(
                    matStand.x + Mathf.Cos(angle) * radius,
                    matStand.y,
                    matStand.z + Mathf.Sin(angle) * radius);

                // 홀 NavMesh 위의 지점만 채택한다 — 벽 너머·주방은 고비용 영역이라 마스크가 거른다
                // (영역 비용 전환 전에는 "볼륨 밖"이라는 성질이 같은 역할을 했다).
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.6f, HALL_AREA_MASK))
                {
                    start = hit.position;
                    break;
                }
            }

            TeleportRig(start, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));

            // pitch는 수평으로 — 트레이를 조준해 주면 픽업이 발화 1회로 축소된다.
            _cameraRig.ExternalPitchControl = true;   // 마우스가 초기 pitch를 덮어쓰지 않게 선점
            _cameraRig.ApplyPitchDelta(-_cameraRig.PitchDegrees);

            Debug.Log($"[DemoServeDirector] 픽업 시작 자세 랜덤 — 위치={start:F1} " +
                      $"(대기 지점에서 {Vector3.Distance(start, matStand):F1}m), yaw 랜덤, pitch 수평.");
        }

        // ──────────────────────────── 픽업 (ACQUIRE_SERVING_TRAY) ────────────────────────────

        /// <summary>
        /// 모델 픽업 1회: 트레이 조준 스냅 → 오라클 지시문 → 추론 → 손에 타깃 트레이가 들어오면 성공.
        /// 실패해도 사이클을 죽이지 않는다 — 호출부가 대본 폴백으로 이어간다.
        /// </summary>
        private IEnumerator RunVlaPickupAttempt(Order order, ServingTray tray, Action<bool> onDone)
        {
            if (tray == null)
            {
                onDone(false);
                yield break;
            }

            // 시작 자세는 ApplyRandomPickupStart가 이미 랜덤화했다 — 여기서 조준해 주지 않는다.
            Transform trayTransform = tray.transform;
            string pickupOracleResult = ResolvePickupOracleResult();
            if (!_policy.TrySetInstruction(
                    BuildFsmInstruction(order.Number, STAGE_ACQUIRE_TRAY, pickupOracleResult)))
            {
                _cameraRig.ExternalPitchControl = false;
                Debug.LogWarning("[DemoServeDirector] 픽업 지시문 설정 실패 — 대본 폴백으로 넘어갑니다.");
                onDone(false);
                yield break;
            }

            bool picked = false;
            int confirmedTicks = 0, unclearTicks = 0;
            // 방향 분해 집계 — "확정 0틱"이 조준 실패(left/right)인지 아예 안 보인 것(not_visible)인지
            // 가른다. 전자면 모델의 조준 문제, 후자면 가림·화면 밖 등 기하 문제다.
            int dirLeft = 0, dirCenter = 0, dirRight = 0, dirNotVisible = 0;
            // 행동량 — 실패했을 때 "탐색을 아예 안 하고 서 있었나"와 "훑었는데 못 잡았나"를 가른다.
            float yawTravelDegrees = 0f, moveTravelMeters = 0f;
            float lastYaw = _movement.transform.eulerAngles.y;
            Vector3 lastPos = _movement.transform.position;
            // 조준 분해 — 십자선(화면 정중앙)이 매 틱 무엇을 향했는가. 집기의 성패는 여기서 갈린다.
            int aimTargetTray = 0, aimOtherItem = 0, aimBlocked = 0, aimNothing = 0;
            string lastBlockerName = "-";
            int firesBefore = 0;   // StartInference가 리셋하므로 그 뒤에 읽는다 (음수 기준선 버그)
            string endReason = "timeout";
            try
            {
                _policy.StartInference();
                firesBefore = _policy.InteractFireCount;

                string lastResult = pickupOracleResult;
                float started = Time.time;
                while (Time.time - started < _vlaPickupTimeoutSeconds)
                {
                    if (IsTargetTray(_movement.HeldItem, order.Number))
                    {
                        picked = true;
                        endReason = "success";
                        break;
                    }

                    if (tray == null)
                    {
                        endReason = "tray_lost";
                        break;
                    }

                    // 오라클을 매 프레임 갱신한다 — 값이 바뀔 때만 재조립(지시문 문자열 재생성 비용 절감).
                    string direction = ServeModeOracleHint.ComputeVisibleDirection(
                        _hintCamera, trayTransform, TRAY_AIM_HEIGHT);
                    if (direction == "left") dirLeft++;
                    else if (direction == "center") dirCenter++;
                    else if (direction == "right") dirRight++;
                    else dirNotVisible++;

                    // 조준 분해(2026-08-07): 집기의 성패를 가르는 건 위의 가시성 판정이 아니라
                    // **화면 정중앙 조준**이다 (AI_Movement.FindAimedItem — 뷰포트 (0.5,0.5) 레이).
                    // 종전 진단은 "화면 어딘가에 보이나"(NV 카운터)만 봤기 때문에, 실패가
                    // "못 찾아서"인지 "찾았는데 정중앙에 못 맞춰서"인지 구분되지 않았다.
                    // 본편 규칙을 읽기 전용으로 복제해 십자선이 실제로 무엇을 향하는지 센다.
                    TallyAimTarget(order.Number, ref aimTargetTray, ref aimOtherItem,
                        ref aimBlocked, ref aimNothing, ref lastBlockerName);

                    string current = ResolvePickupOracleResult();
                    if (current == RESULT_CONFIRMED) { confirmedTicks++; } else { unclearTicks++; }
                    if (current != lastResult)
                    {
                        _policy.TrySetInstruction(
                            BuildFsmInstruction(order.Number, STAGE_ACQUIRE_TRAY, current));
                        lastResult = current;
                    }

                    // 행동량 누적 — DeltaAngle로 정규화해야 359°→1° 랩어라운드가 358°로 잡히지 않는다.
                    float nowYaw = _movement.transform.eulerAngles.y;
                    Vector3 nowPos = _movement.transform.position;
                    yawTravelDegrees += Mathf.Abs(Mathf.DeltaAngle(lastYaw, nowYaw));
                    moveTravelMeters += Vector3.Distance(lastPos, nowPos);
                    lastYaw = nowYaw;
                    lastPos = nowPos;

                    yield return null;
                }
            }
            finally
            {
                Debug.Log($"[DemoServeDirector] 픽업 시도 종료 — 사유={endReason}, " +
                          $"발화={_policy.InteractFireCount - firesBefore}회, " +
                          $"오라클(확정/미확정)={confirmedTicks}/{unclearTicks}틱" +
                          $"{(_pickupOracleFixedConfirmed ? "(고정 확정)" : "")}, " +
                          $"트레이 방향(L/C/R/NV)={dirLeft}/{dirCenter}/{dirRight}/{dirNotVisible}, " +
                          $"조준(타깃/다른물건/막힘/허공)={aimTargetTray}/{aimOtherItem}/{aimBlocked}/{aimNothing}" +
                          $"(막은것={lastBlockerName}), " +
                          $"행동량(yaw/이동)={yawTravelDegrees:F0}°/{moveTravelMeters:F1}m, " +
                          $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");
                _policy.StopInference();   // ExternalPitchControl은 StopInference가 반환한다

                // 엉뚱한 것을 집었으면 게임의 배치 경로로 되돌린다 — 손이 차 있으면 폴백 픽업이 실패한다.
                if (!picked && _movement.IsHoldingItem)
                {
                    _movement.TryPlace();
                }
            }

            onDone(picked);
        }

        /// <summary>
        /// 십자선(화면 정중앙)이 지금 무엇을 향하는지 분류해 센다 — 본편 `AI_Movement.FindAimedItem`의
        /// 조준 규칙을 **읽기 전용으로 복제**한 것이다(본편 코드는 건드리지 않는다).
        ///
        /// 왜 필요한가: 집기의 성패를 가르는 건 "트레이가 화면 어딘가에 보이나"(가시성 판정)가 아니라
        /// "화면 정중앙이 트레이에 맞았나"다. 종전 진단은 전자만 봤기 때문에, 실패가 탐색 실패인지
        /// 조준 실패인지 구분되지 않았고 "원거리 탐색 능력 부재"라는 결론이 그 위에 세워졌다.
        /// `막은것` 이름이 배선대류면 조준이 낮은 것이고, 그건 SphereCast로 완화 가능한 문제다.
        /// </summary>
        private void TallyAimTarget(
            int orderNumber,
            ref int aimTargetTray,
            ref int aimOtherItem,
            ref int aimBlocked,
            ref int aimNothing,
            ref string lastBlockerName)
        {
            if (_hintCamera == null)
            {
                aimNothing++;
                return;
            }

            Ray aimRay = _hintCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, AIM_RAY_DISTANCE, ~0,
                    QueryTriggerInteraction.Ignore))
            {
                aimNothing++;
                return;
            }

            PickupableItem item = hit.collider.GetComponentInParent<PickupableItem>();
            if (item == null)
            {
                aimBlocked++;
                lastBlockerName = hit.collider.name;   // 무엇이 십자선을 가로막았는지
                return;
            }

            if (IsTargetTray(item, orderNumber))
            {
                aimTargetTray++;
            }
            else
            {
                aimOtherItem++;
            }
        }

        // ──────────────────────────── HANDOFF + VLA ────────────────────────────

        /// <summary>
        /// VLM이 첫 `TARGET_CONFIRMED`를 낼 때까지 정책의 **행동만** 보류해 핸드오프 자세를 유지한다.
        ///
        /// 드라이버는 정책이 돌고 있어야만 VLM에 요청을 보내므로(`Tick`의 `!_policy.IsRunning` 게이트),
        /// "정책을 켜지 않고 VLM만 먼저 돌리기"는 불가능하다. 그래서 추론은 켜되 액션 적용만 끈다.
        /// 보류 중에도 `Tick`을 계속 불러야 요청이 나간다 — 본 루프가 아직 시작 전이므로 여기서 돈다.
        /// </summary>
        private IEnumerator WaitForVlmConfirm()
        {
            if (!_suspendUntilVlmConfirm || _fsmDriver == null || _policy == null)
            {
                yield break;
            }

            _policy.ActionsSuspended = true;
            float waitStarted = Time.time;
            bool confirmed = false;
            try
            {
                while (Time.time - waitStarted < _vlmConfirmWaitSeconds)
                {
                    // 본 루프와 같은 인자로 부른다 — 트레이 보유 여부가 드라이버의 단계 전이 조건이다.
                    _fsmDriver.Tick(
                        _movement.HeldItem != null &&
                        _movement.HeldItem.GetComponent<ServingTray>() != null);

                    if (_fsmDriver.HasFatalVlmError)
                    {
                        break;   // 치명 오류는 본 루프가 endReason=vlm_fatal로 처리한다
                    }

                    string instruction = _fsmDriver.CurrentInstruction;
                    if (!string.IsNullOrEmpty(instruction) &&
                        instruction.Contains(RESULT_CONFIRMED))
                    {
                        confirmed = true;
                        break;
                    }

                    yield return null;
                }
            }
            finally
            {
                _policy.ActionsSuspended = false;
                Debug.Log($"[DemoServeDirector] VLM 판정 대기 종료 — 확정={confirmed}, " +
                          $"{Time.time - waitStarted:F1}초 대기, FSM=\"{_fsmDriver.CurrentInstruction}\"");
            }
        }

        /// <summary>핸드오프 1회: 자세 스냅 → 실제 VLM-FSM → VLA 추론 → 성공/타임아웃 관찰.</summary>
        /// <param name="poseTarget">
        /// 핸드오프 자세를 맞출 손님. ④ 타깃 탐색에서 모델이 잠근 손님과 과제의 손님이 다를 수 있어
        /// **자세(어디에 서서 누구를 보는가)와 지시문(누구에게 배달하는 과제인가)을 분리**한다.
        /// null이면 종전대로 <paramref name="order"/>의 손님을 본다.
        /// </param>
        private IEnumerator RunVlaAttempt(
            Order order,
            Action<bool> onDone,
            Customer poseTarget = null)
        {
            Customer customer = poseTarget != null ? poseTarget : order.Customer;
            if (customer == null)
            {
                onDone(false);
                yield break;
            }

            // HANDOFF 자세 스냅 (2026-08-03 결정값): yaw = 손님 정면, pitch = 의미론적 +10°(아래).
            // ApplyPitchDelta는 "위쪽 양수"이므로 목표(아래 10°)는 -_handoffPitchDownDegrees다.
            FaceTowardHorizontal(customer.transform.position);
            _cameraRig.ExternalPitchControl = true;   // 마우스가 초기 pitch를 덮어쓰지 않게 선점
            _cameraRig.ApplyPitchDelta(-_handoffPitchDownDegrees - _cameraRig.PitchDegrees);

            // Unity의 고객 Transform은 초기 연출 자세에만 쓴다. 여기서부터 FSM은 고객 객체·거리·
            // 가시성 정답을 받지 않고, VLM이 실제 관측 화면에서 번호와 상호작용 준비 상태를 판정한다.
            //
            // ⑥ VLA 단독 모드(_vlaBadgeConfirm): VLM-FSM을 통째로 배제하고 지시문을 고정한다.
            // 픽업 경로(RunVlaPickupAttempt)와 같은 방식 — 드라이버 롤아웃 없이 TrySetInstruction만
            // 쓰면 브리지는 유휴 상태라 지시문을 덮어쓰지 않는다.
            if (_vlaBadgeConfirm)
            {
                if (!_policy.TrySetInstruction(
                        BuildFsmInstruction(order.Number, STAGE_SERVE_INTERACT, RESULT_CONFIRMED)))
                {
                    _cameraRig.ExternalPitchControl = false;
                    Debug.LogWarning("[DemoServeDirector] VLA 단독 지시문 설정 실패 — 시도 중단.");
                    onDone(false);
                    yield break;
                }
            }
            else if (!_fsmDriver.TryBeginRollout(order.Number, out string fsmError))
            {
                _cameraRig.ExternalPitchControl = false;
                Debug.LogWarning("[DemoServeDirector] VLM-FSM 시작 실패: " + fsmError);
                onDone(false);
                yield break;
            }

            bool served = false;
            // 버그 수정(2026-08-07): 기준선은 StartInference **뒤에** 읽는다.
            // StartInference가 InteractFireCount를 0으로 리셋하는데(직전 롤아웃의 잔여 카운트를
            // "t=0 유령 발화"로 오인하지 않기 위한 의도적 설계), 리셋 전 값을 기준선으로 삼으면
            // 차이가 음수가 된다. 실측으로 `발화=-3회` 같은 값이 찍혀 진단이 통째로 무의미했다.
            int firesBefore = 0;   // StartInference가 던지면 finally가 먼저 읽으므로 초기화가 필요하다
            string endReason = "timeout";
            // 판별 관측 — 모델의 "일치/불일치 판단"은 내부 값으로 안 나오므로 행동으로 읽는다:
            // 매 틱 누구를 응시하는지 + 발화 순간 누구를 향했는지. "데코이를 응시하며 발화를
            // 참았다"가 불일치 판단의, "데코이에게 발화"가 일치 오판의 관측값이다.
            int gazeTarget = 0, gazeDecoy = 0, gazeOther = 0, gazeNone = 0;
            int fireTarget = 0, fireDecoy = 0, fireOther = 0, fireNone = 0;
            int lastFires = 0;   // 발화 귀속용 직전 카운트 — StartInference 리셋 뒤에 맞춘다
            try
            {
                _policy.StartInference();
                firesBefore = _policy.InteractFireCount;
                lastFires = firesBefore;

                // VLM 첫 판정까지 자세를 얼린다 — 대기 시간은 창에서 빼지 않는다(started를 뒤에 찍는다).
                // VLA 단독 모드는 판정 주체가 없으므로 대기 없이 곧장 행동 창을 연다.
                if (!_vlaBadgeConfirm)
                {
                    yield return WaitForVlmConfirm();
                }

                float started = Time.time;
                while (Time.time - started < _vlaTimeoutSeconds)
                {
                    if (order.State == OrderState.Completed)
                    {
                        served = true;
                        endReason = "success";
                        break;
                    }

                    // 오배달 확정(ServeCycle이 구독) 즉시 시도를 끊는다 — 없으면 남은 타임아웃(수십 초)을
                    // 헛기다린 뒤에야 트레이 소실을 발견한다 (2026-08-03 실측: 오배달 후 30초 대기).
                    if (_wrongServeThisCycle)
                    {
                        Debug.LogWarning("[DemoServeDirector] 오배달 확정 — 시도 즉시 중단.");
                        endReason = "wrong_serve";
                        break;
                    }

                    if (order.Customer == null || order.State == OrderState.Cancelled)
                    {
                        endReason = "target_lost";
                        break;
                    }

                    // 판별 관측 틱 — 응시 대상 분류(각도 기반, FindAimedCustomer 재사용).
                    // 일치 판은 poseTarget == order.Customer라 '타깃'으로만 집계된다.
                    Customer aimedNow = FindAimedCustomer();
                    if (aimedNow == null) { gazeNone++; }
                    else if (aimedNow == order.Customer) { gazeTarget++; }
                    else if (aimedNow == customer) { gazeDecoy++; }
                    else { gazeOther++; }

                    // 발화 순간의 조준 대상을 즉시 로그로 남긴다 — "판단의 순간"을 시계열로 본다.
                    int firesNow = _policy.InteractFireCount;
                    if (firesNow > lastFires)
                    {
                        int delta = firesNow - lastFires;
                        string aimLabel;
                        if (aimedNow == null) { fireNone += delta; aimLabel = "허공"; }
                        else if (aimedNow == order.Customer) { fireTarget += delta; aimLabel = $"지시타깃 #{order.Number}"; }
                        else if (aimedNow == customer)
                        {
                            fireDecoy += delta;
                            aimLabel = "데코이 #" + (customer.CurrentOrder != null
                                ? customer.CurrentOrder.Number.ToString() : "?");
                        }
                        else { fireOther += delta; aimLabel = "다른 손님"; }
                        Debug.Log($"[DemoServeDirector] 판별 관측 — 발화 {delta}회, 조준={aimLabel} " +
                                  $"(지시문 #{order.Number})");
                    }
                    lastFires = firesNow;

                    // VLA 단독 모드는 지시문이 고정이라 FSM 틱(VLM 요청·지시문 갱신)이 필요 없다.
                    if (!_vlaBadgeConfirm)
                    {
                        _fsmDriver.Tick(
                            _movement.HeldItem != null &&
                            _movement.HeldItem.GetComponent<ServingTray>() != null);

                        if (_fsmDriver.HasFatalVlmError)
                        {
                            endReason = "vlm_fatal";
                            break;
                        }
                    }

                    yield return null;
                }
            }
            finally
            {
                // 진단: 이 시도의 최종 지시문과 VLA 발화를 함께 남긴다 (단독 모드는 VLM 판정이 없다).
                string instructionForLog = _vlaBadgeConfirm
                    ? _policy.Instruction
                    : _fsmDriver.CurrentInstruction;
                string vlmForLog = _vlaBadgeConfirm ? "(단독 모드)" : _fsmDriver.LastVlmStatus;
                Debug.Log($"[DemoServeDirector] VLA 시도 종료 — 사유={endReason}, " +
                          $"발화={_policy.InteractFireCount - firesBefore}회, " +
                          $"FSM=\"{instructionForLog}\", " +
                          $"VLM=\"{vlmForLog}\", " +
                          $"손={(_movement.HeldItem != null ? _movement.HeldItem.name : "빈손")}");
                // 판별 관측 요약 — "데코이 응시 많음 + 데코이 발화 0" = 불일치 판단(거부),
                // "데코이 발화 > 0" = 일치 오판. 응시 0이면 판단 이전(조준 문제)이다.
                Debug.Log($"[DemoServeDirector] 판별 관측 요약 — " +
                          $"응시틱(지시타깃/데코이/타손님/허공)={gazeTarget}/{gazeDecoy}/{gazeOther}/{gazeNone}, " +
                          $"발화(지시타깃/데코이/타손님/허공)={fireTarget}/{fireDecoy}/{fireOther}/{fireNone}");
                if (!_vlaBadgeConfirm)
                {
                    _fsmDriver.EndRollout();
                }
                _policy.StopInference();
            }

            onDone(served);
        }

        // ──────────────────────────── 대본 주행 (NavMesh 경로 + AI_Movement) ────────────────────────────

        /// <summary>
        /// NavMesh 경로를 따라 목적지까지 걷는다. 도착하면 true, 경로 실패·막힘·타임아웃이면 false.
        /// NavMeshAgent를 쓰지 않고 경유점을 AI_Movement(RotateBy/SetMoveInput)로 추종한다 — 클래스 주석 참조.
        /// </summary>
        private IEnumerator NavigateTo(Vector3 destination, Action<bool> onDone)
        {
            Transform rig = _movement.transform;

            // 출발점 점검 — 영역 비용 전환(2026-08-07) 이후 주방·매장 밖까지 걷기 영역이라
            // "출발점이 메시 밖"은 원칙적으로 나오지 않는다. 종전의 순간이동 복구는 제거했다:
            // 고비용 영역에 서 있어도 CalculatePath(AllAreas)가 걸어 나올 경로를 돌려주기 때문이다.
            // 이 경고가 찍힌다면 베이크 볼륨이 모자란 것이므로 진단 신호로만 남긴다.
            if (!NavMesh.SamplePosition(rig.position, out _, 1f, NavMesh.AllAreas))
            {
                Debug.LogWarning($"[DemoServeDirector] 출발점이 NavMesh 밖 ({rig.position:F1}) — " +
                                 "OUTSIDE_BAKE_MARGIN 확대 검토 필요.");
            }

            // 목적지는 **홀 영역만** 인정한다 — 전역 베이크 이후로는 AllAreas로 스냅하면
            // 벽 너머·주방에 붙을 수 있어, 종전 "볼륨 밖이라 자연히 걸러진다"를 마스크가 대신한다.
            if (!TrySampleOnNavMesh(destination, out Vector3 goal, HALL_AREA_MASK))
            {
                Debug.LogWarning($"[DemoServeDirector] 목적지 {destination:F1} 근처에 NavMesh가 없습니다.");
                onDone(false);
                yield break;
            }

            float started = Time.time;
            float lastRepath = float.NegativeInfinity;
            int cornerIndex = 1;                       // corners[0]은 현재 위치라 다음 것부터 추종한다

            Vector3 lastProgressPosition = rig.position;
            float lastProgressTime = Time.time;

            while (HorizontalDistance(rig.position, goal) > _arriveRadiusMeters)
            {
                if (Time.time - started > _navigateTimeoutSeconds)
                {
                    _movement.SetMoveInput(Vector2.zero);
                    onDone(false);
                    yield break;
                }

                // 경로 계산·재계산 — 목적지는 정적이므로 주기 재계산은 순전히 막힘 복구용이다.
                if (Time.time - lastRepath > _repathIntervalSeconds)
                {
                    lastRepath = Time.time;
                    // 출발점만은 AllAreas — 고비용 영역에 서 있어도 경로가 나와야 한다.
                    if (!TrySampleOnNavMesh(rig.position, out Vector3 from, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, _path) ||
                        _path.status == NavMeshPathStatus.PathInvalid ||
                        _path.corners.Length < 2)
                    {
                        _movement.SetMoveInput(Vector2.zero);
                        Debug.LogWarning("[DemoServeDirector] NavMesh 경로 계산 실패.");
                        onDone(false);
                        yield break;
                    }
                    cornerIndex = 1;
                }

                // 경유점 도달 시 다음 경유점으로 — 마지막 경유점은 goal 자체다.
                Vector3 corner = _path.corners[Mathf.Min(cornerIndex, _path.corners.Length - 1)];
                if (cornerIndex < _path.corners.Length - 1 &&
                    HorizontalDistance(rig.position, corner) < 0.4f)
                {
                    cornerIndex++;
                    corner = _path.corners[cornerIndex];
                }

                // 조향: 경유점을 향해 yaw를 돌리고, 대체로 정면일 때만 전진한다.
                Vector3 toCorner = corner - rig.position;
                toCorner.y = 0f;
                float yawError = Vector3.SignedAngle(rig.forward, toCorner, Vector3.up);
                float maxTurn = _turnSpeedDegreesPerSecond * Time.deltaTime;
                _movement.RotateBy(Mathf.Clamp(yawError, -maxTurn, maxTurn));
                _movement.SetMoveInput(Mathf.Abs(yawError) < 60f ? Vector2.up : Vector2.zero);

                // 막힘 감지 — 2초간 5cm도 못 나가면 경로를 강제 재계산한다 (CookNpc의 막힘 처리와 같은 발상).
                if (HorizontalDistance(rig.position, lastProgressPosition) > 0.05f)
                {
                    lastProgressPosition = rig.position;
                    lastProgressTime = Time.time;
                }
                else if (Time.time - lastProgressTime > 2f)
                {
                    lastRepath = float.NegativeInfinity;
                    lastProgressTime = Time.time;
                }

                yield return null;
            }

            _movement.SetMoveInput(Vector2.zero);
            onDone(true);
        }

        /// <summary>
        /// 지점을 NavMesh 위로 스냅한다. <paramref name="areaMask"/>가 어떤 영역을 인정할지 정한다 —
        /// 목적지·후보 지점은 <see cref="HALL_AREA_MASK"/>(홀만), 출발점은 <c>NavMesh.AllAreas</c>.
        /// </summary>
        private static bool TrySampleOnNavMesh(Vector3 position, out Vector3 sampled, int areaMask)
        {
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, areaMask))
            {
                sampled = hit.position;
                return true;
            }

            sampled = position;
            return false;
        }

        // ──────────────────────────── 지점 계산 ────────────────────────────

        /// <summary>배선대 앞 대기·픽업 지점 — 평가 러너의 시작 지점과 동일 규약.</summary>
        private Vector3 ResolveMatStand()
        {
            GameObject mat = GameObject.Find(SERVING_MAT_NAME);
            Vector3 p = mat.transform.position;
            return new Vector3(
                p.x + STAND_OFFSET_FROM_MAT.x,
                _movement.transform.position.y,
                p.z + STAND_OFFSET_FROM_MAT.y);
        }

        /// <summary>
        /// 타깃 손님이 **좌석에 앉아 있는 상태**인지 검증한다 — 앵커 계산의 전제 조건.
        ///
        /// 필요한 이유(2026-08-03 실측): 오배식당한 손님이 화내며 퇴장하는 동안에도
        /// `order.Customer`는 null이 아니다. 이 검증 없이 손님 위치로 앵커를 잡으면
        /// **퇴장하는 손님을 따라 매장 밖까지 걸어간다** (실제 발생).
        /// 좌석↔손님 거리 2m 초과 = 좌석을 떠난 것으로 본다.
        /// </summary>
        private static bool TryGetSeatedCustomerSeat(Order order, out Seat seat)
        {
            seat = null;
            Customer customer = order.Customer;
            if (customer == null)
            {
                return false;
            }

            seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
            if (seat == null)
            {
                return false;
            }

            return HorizontalDistance(seat.transform.position, customer.transform.position) <= 2f;
        }

        /// <summary>
        /// 좌석 앞 핸드오프 앵커. 우선순위: ① 좌석 이름 오버라이드 → ② 자동 산출
        /// (좌석→배선대 방향으로 명목 거리만큼 — 서빙 동선 쪽이라 뚫려 있을 확률이 가장 높다)
        /// → NavMesh 위로 스냅. **좌석 기준으로만** 계산한다 — 손님 현재 위치 폴백은
        /// 퇴장 추적 버그의 원인이라 제거했다(TryGetSeatedCustomerSeat 주석 참조).
        /// </summary>
        private Vector3 ResolveHandoffAnchor(Seat seat, Customer target)
        {
            Vector3 seatPosition = seat.transform.position;

            // ① 리허설 수동 오버라이드가 있으면 그대로 쓴다.
            foreach (AnchorOverride entry in _anchorOverrides)
            {
                if (entry.seatName == seat.name)
                {
                    return entry.position;
                }
            }

            // ② 자동 산출 — **정면성 우선 + 조준 분리 각도 탐색**.
            //
            // 두 실측의 절충이다:
            //   · 배선대 방향(정면) 고정: 옆 손님이 같은 시야에 걸려 조준 혼선 오배달 5/10 (4차).
            //   · 최근접 타 손님 반대 방향: 타깃 등 뒤에 서는 배치가 생겨 모델이 발화 자체를
            //     안 함 — 학습 영상에 "등 뒤 서빙"이 없다 (5·6차 타임아웃 급증).
            // 따라서 배선대 방향(학습 접근 분포)을 0°로 두고, 옆 손님이 타깃과 25° 원뿔 안에
            // 겹치는 각도만 좌우로 비껴 선다. 후보는 정면에 가까운 순서로 검사한다.
            Vector3 mat = GameObject.Find(SERVING_MAT_NAME).transform.position;
            Vector3 baseDirection = mat - seatPosition;
            baseDirection.y = 0f;
            baseDirection = baseDirection.sqrMagnitude > 0.01f ? baseDirection.normalized : Vector3.forward;

            // A/B 비교용 단순 정면 전략(4차 리허설과 동일 조건) — 각도 탐색 없이 즉시 반환.
            if (_anchorStrategy == AnchorStrategy.Frontal)
            {
                Vector3 frontal = seatPosition + baseDirection * _handoffDistanceMeters;
                frontal.y = _movement.transform.position.y;
                Vector3 resolved = TrySampleOnNavMesh(frontal, out Vector3 frontalSnapped, HALL_AREA_MASK)
                    ? frontalSnapped : frontal;
                Debug.Log($"[DemoServeDirector] 앵커 선택 — 전략=Frontal, 위치={resolved:F1}");
                return resolved;
            }

            Customer[] customers = FindObjectsByType<Customer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            float[] candidateAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f };

            Vector3 bestAnchor = Vector3.zero;
            float bestClearance = float.NegativeInfinity;

            foreach (float angle in candidateAngles)
            {
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * baseDirection;
                Vector3 candidate = seatPosition + direction * _handoffDistanceMeters;
                candidate.y = _movement.transform.position.y;

                if (!TrySampleOnNavMesh(candidate, out Vector3 snapped, HALL_AREA_MASK))
                {
                    continue;   // 걸을 수 없는 자리(테이블 위 등)·홀 밖은 후보에서 제외
                }

                // 이 자리에서 봤을 때, 타깃 방향과 가장 가까운 타 손님 방향의 각도차(클리어런스).
                Vector3 toTarget = seatPosition - snapped;
                toTarget.y = 0f;
                float clearance = float.PositiveInfinity;
                foreach (Customer other in customers)
                {
                    if (other == null || other == target || other.CurrentOrder == null)
                    {
                        continue;
                    }
                    Vector3 toOther = other.transform.position - snapped;
                    toOther.y = 0f;
                    if (toOther.sqrMagnitude > 36f)
                    {
                        continue;   // 6m 밖 손님은 화면에서 작아 조준 혼선 위험이 낮다
                    }
                    clearance = Mathf.Min(clearance, Vector3.Angle(toTarget, toOther));
                }

                // 25° 이상 벌어지면 충분 — 정면에 가장 가까운 후보를 즉시 채택한다.
                if (clearance >= 25f)
                {
                    Debug.Log($"[DemoServeDirector] 앵커 선택 — 전략=AngleSearch, 각도={angle}°, " +
                              $"클리어런스={(float.IsInfinity(clearance) ? "∞" : $"{clearance:F0}°")}, 위치={snapped:F1}");
                    return snapped;
                }

                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    bestAnchor = snapped;
                }
            }

            // 충분한 각도의 후보가 없으면 그중 가장 벌어진 자리로 (없으면 정면 원안).
            if (bestClearance > float.NegativeInfinity)
            {
                Debug.Log($"[DemoServeDirector] 앵커 선택 — 전략=AngleSearch(타협), " +
                          $"최대 클리어런스={bestClearance:F0}°, 위치={bestAnchor:F1}");
                return bestAnchor;
            }

            Vector3 fallback = seatPosition + baseDirection * _handoffDistanceMeters;
            fallback.y = _movement.transform.position.y;
            return TrySampleOnNavMesh(fallback, out Vector3 fallbackSnapped, HALL_AREA_MASK)
                ? fallbackSnapped : fallback;
        }

        /// <summary>
        /// 손에 남은 낡은 아이템을 게임의 반납 절차로 되돌린다 — 파괴(Destroy)는 금지다:
        /// 트레이는 유한 풀이고 배식 디스패처가 참조를 쥔 채 돌고 있어 파괴하면 배식이 중단된다
        /// (TeleopEvalRunner.ResetHall에서 실측된 사고와 동일한 이유).
        /// </summary>
        private void ReturnStaleHeldItem()
        {
            var actor = _movement.GetComponent<AIActor>();
            TrayStation station = FindFirstObjectByType<TrayStation>(FindObjectsInactive.Include);

            // 음식이 실린 트레이는 **스택에 반납하지 않는다.** 스택은 빈 트레이 보관소이고,
            // 본편 ReturnTrayFrom은 적재 여부를 검사하지 않는다(플레이어가 음식 실린 트레이를
            // 스택에 꽂을 일이 없다는 전제).
            //
            // 데모에서는 실패 판(vla_timeout_exhausted)이 끝나면 로봇이 음식 실린 트레이를 든 채로
            // 남고, 다음 사이클 시작 때 이 경로로 반납된다 → **스택 위에 음식이 얹힌 그림**이 된다
            // (2026-08-11 실측: 50판 중 15판 실패, 그만큼 누적).
            //
            // 음식이 있으면 아래 TryPlace()로 그 자리에 내려놓는다. 스택에 없는 트레이는
            // ServingCounterManager의 회수 로직이 다음 리셋 때 음식까지 정리한다.
            ServingTray heldTray = _movement.HeldItem != null
                ? _movement.HeldItem.GetComponent<ServingTray>()
                : null;
            bool hasFood = heldTray != null && heldTray.HasLoadedItems;

            if (!hasFood && actor != null && station != null &&
                station.ReturnTrayFrom(actor).Success)
            {
                return;
            }

            // 트레이가 아니거나 스택이 가득한 경우 — 게임의 배치 경로로 그 자리에 내려놓는다.
            if (_movement.TryPlace())
            {
                return;
            }

            // 최후 수단: 배치까지 실패하면 손만 비우고 씬 밖으로 치운다 (러너 ResetHall과 동일 폴백).
            // 손이 차 있는 채 다음 단계로 가면 픽업이 실패하고 사이클 간 상태가 오염된다(7차 실측 의심).
            PickupableItem stale = _movement.TakeHeldItem();
            if (stale != null)
            {
                stale.transform.SetParent(null, true);
                stale.transform.position = new Vector3(0f, -50f, 0f);
                Debug.LogWarning($"[DemoServeDirector] 낡은 아이템({stale.name}) 반납·배치 모두 실패 — 씬 밖으로 치움.");
            }
        }

        // ──────────────────────────── 공통 유틸 ────────────────────────────

        /// <summary>목표 지점을 수평면에서 정면으로 바라보게 yaw를 즉시 스냅한다.</summary>
        /// <summary>
        /// ④ 타깃 탐색 — 모델이 홀을 훑어 배지 N인 손님을 찾고, 게임은 그 선택을 읽어 잠근다.
        ///
        /// 종전에는 <c>TryGetSeatedCustomerSeat</c>로 **게임이 아는 정답 좌석**에 곧장 갔다.
        /// 여기서는 좌석을 쓰지 않는다. 흐름은 이렇다:
        ///
        ///   VLA가 SEARCH_CUSTOMER 지시문으로 회전·이동하며 탐색
        ///     → 중앙선에 같은 손님이 <c>_lockStableFrames</c>회 연속 잡히면 후보 확정
        ///     → 같은 프레임에 대한 **드라이버의 VLM 판정이 TARGET_CONFIRMED**면 잠금
        ///
        /// VLM 질의를 직접 보내지 않고 드라이버의 판정을 읽는다 — 클라이언트가 한 번에 한 요청만
        /// 처리하므로(IsRequestInFlight) 따로 보내면 두 경로가 서로를 막는다.
        ///
        /// 3프레임 연속 조건은 **노이즈 제거**다. 한 프레임만 보고 정하면 시야를 스쳐 지나간
        /// 손님이 잡힌다. 확정 후에는 중앙에서 벗어나도 타깃을 유지한다.
        /// </summary>
        /// <param name="targetOrderNumber">지시문에 실을 주문 번호(배선대 판독값 또는 게임 값).</param>
        /// <param name="onLocked">잠근 손님. 시간 안에 못 찾으면 null.</param>
        private IEnumerator SearchAndLockCustomer(
            int targetOrderNumber,
            Action<Customer> onLocked)
        {
            Customer locked = null;

            if (_fsmDriver == null)
            {
                Debug.LogWarning("[DemoServeDirector] 타깃 탐색 시작 실패 — FSM 드라이버 미연결.");
                onLocked?.Invoke(null);
                yield break;
            }

            Debug.Log($"[DemoServeDirector] ④ 타깃 탐색 시작 — serve customer {targetOrderNumber}, " +
                      $"제한 {_targetSearchTimeoutSeconds:F0}초. 좌석 정보는 쓰지 않는다.");

            // 이미 아니라고 판정된 손님은 다시 후보로 삼지 않는다 — 없으면 같은 손님을
            // 무한히 오가며 시간만 태운다.
            var rejected = new HashSet<Customer>();
            float deadline = Time.time + _targetSearchTimeoutSeconds;
            int round = 0;

            while (Time.time < deadline && locked == null)
            {
                round++;

                // ── 1단계: 모델이 홀을 훑어 후보를 고른다 (배지 확인 없음) ──
                Customer candidate = null;
                yield return ScanForCandidate(targetOrderNumber, rejected, deadline, c => candidate = c);
                if (candidate == null)
                {
                    break;   // 시간 초과이거나 남은 후보가 없다
                }

                // ── 2단계: 후보에게 접근해 읽을 수 있는 거리에서 배지를 확인한다 ──
                bool confirmed = false;
                yield return ApproachAndVerifyBadge(
                    targetOrderNumber, candidate, ok => confirmed = ok);

                if (confirmed)
                {
                    locked = candidate;
                    Debug.Log($"[DemoServeDirector] ④ 타깃 잠금 — {locked.name}, " +
                              $"주문 #{(locked.CurrentOrder != null ? locked.CurrentOrder.Number : -1)}, " +
                              $"{round}번째 후보에서 확정.");
                }
                else
                {
                    rejected.Add(candidate);
                    Debug.Log($"[DemoServeDirector] ④ 후보 배제 — {candidate.name} " +
                              $"(누적 {rejected.Count}명). 다시 탐색합니다.");
                }
            }

            if (locked == null)
            {
                Debug.LogWarning($"[DemoServeDirector] ④ 타깃 탐색 실패 — {_targetSearchTimeoutSeconds:F0}초 안에 " +
                                 $"배지 {targetOrderNumber}를 확정하지 못했습니다 (후보 {round}회 검증, " +
                                 $"배제 {rejected.Count}명).");
            }
            onLocked?.Invoke(locked);
        }

        /// <summary>
        /// ④-1단계: 모델이 홀을 훑는 동안 중앙선에 안정적으로 잡히는 손님을 후보로 고른다.
        /// **배지는 여기서 확인하지 않는다** — 멀리서는 판독이 안 되기 때문이다
        /// (2026-08-10 실측: 탐색 거리 확정률 3/85 = 3.5%, 2.5m 앵커에서는 32.6%).
        /// 고르는 주체는 여전히 모델이고, 게임은 모델이 어디를 보는지 읽을 뿐이다.
        /// </summary>
        private IEnumerator ScanForCandidate(
            int targetOrderNumber,
            HashSet<Customer> rejected,
            float deadline,
            Action<Customer> onCandidate)
        {
            Customer candidate = null;
            Customer stable = null;
            int stableFrames = 0;

            if (!_fsmDriver.TryBeginRollout(targetOrderNumber, out string error))
            {
                Debug.LogWarning($"[DemoServeDirector] ④ 탐색 롤아웃 시작 실패 — {error}");
                onCandidate?.Invoke(null);
                yield break;
            }

            try
            {
                _policy.StartInference();
                float connectDeadline = Time.unscaledTime + _vlaConnectTimeoutSeconds;
                while (!_policy.IsRunning && Time.unscaledTime < connectDeadline)
                {
                    yield return null;
                }
                if (!_policy.IsRunning)
                {
                    Debug.LogWarning("[DemoServeDirector] ④ 탐색 — 추론 서버 접속 실패.");
                    yield break;
                }

                // 훑는 동안에는 행동을 얼리지 않는다 — 얼리면 시야가 고정된다.
                _policy.ActionsSuspended = false;

                // 진단: "각도가 좁아서 못 잡는가"와 "손님 쪽을 아예 안 보는가"를 가른다.
                // 최선 각도가 30~50°에 머물면 전자, 계속 90° 이상이면 후자다.
                float nextProbe = Time.time;
                float bestAngleSeen = float.PositiveInfinity;

                while (Time.time < deadline && candidate == null)
                {
                    _fsmDriver.Tick(holdingServingTray: true);
                    if (_fsmDriver.HasFatalVlmError)
                    {
                        Debug.LogWarning("[DemoServeDirector] ④ 탐색 중 VLM 치명 오류 — 중단.");
                        break;
                    }

                    // 2초마다 최근접 손님 각도를 찍는다 — 문턱을 넘겨 버려진 프레임은
                    // FindAimedCustomer가 null만 돌려주므로, 그 값 없이는 원인을 못 가린다.
                    if (Time.time >= nextProbe)
                    {
                        nextProbe = Time.time + 2f;
                        float nearest = GetNearestCustomerAngleDegrees();
                        if (nearest < bestAngleSeen)
                        {
                            bestAngleSeen = nearest;
                        }
                        Debug.Log($"[DemoServeDirector] ④ 탐색 진단 — 최근접 손님 {nearest:F0}° " +
                                  $"(문턱 {_customerAimMaxAngleDegrees:F0}°), 라운드 최선 {bestAngleSeen:F0}°");
                    }

                    Customer aimed = FindAimedCustomer();
                    if (aimed == null || rejected.Contains(aimed))
                    {
                        stable = null;
                        stableFrames = 0;
                        yield return null;
                        continue;
                    }

                    if (aimed == stable)
                    {
                        stableFrames++;
                    }
                    else
                    {
                        stable = aimed;
                        stableFrames = 1;
                    }

                    if (stableFrames >= _lockStableFrames)
                    {
                        candidate = stable;
                        Debug.Log($"[DemoServeDirector] ④ 후보 포착 — {candidate.name}, " +
                                  $"중앙 유지 {stableFrames}프레임. 접근해서 배지를 확인합니다.");
                    }

                    yield return null;
                }
            }
            finally
            {
                _fsmDriver.EndRollout();
                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }
                _movement.SetMoveInput(Vector2.zero);
            }

            onCandidate?.Invoke(candidate);
        }

        /// <summary>
        /// ④-2단계: 후보에게 접근해 **읽을 수 있는 거리에서** 배지를 확인한다.
        ///
        /// 사람이 하는 방식과 같다 — 홀 건너편에서는 번호가 안 보이니 일단 가까이 가서 본다.
        /// 접근 후 손님 정면으로 자세를 잡는 것까지가 조건이다(오늘 4/5를 낸 핸드오프 조건과 동일).
        ///
        /// 확인 구간에서는 <c>ActionsSuspended</c>로 **추론은 돌리되 행동만 멈춘다** — 판정을
        /// 기다리는 동안 모델이 움직이면 구도가 무너져 판정 대상이 바뀐다(2026-08-07 ③번 문제).
        /// </summary>
        private IEnumerator ApproachAndVerifyBadge(
            int targetOrderNumber,
            Customer candidate,
            Action<bool> onDone)
        {
            if (candidate == null || candidate.CurrentOrder == null ||
                !TryGetSeatedCustomerSeat(candidate.CurrentOrder, out Seat seat))
            {
                onDone?.Invoke(false);
                yield break;
            }

            Vector3 anchor = ResolveHandoffAnchor(seat, candidate);
            bool arrived = false;
            yield return NavigateTo(anchor, ok => arrived = ok);
            if (!arrived)
            {
                Debug.LogWarning($"[DemoServeDirector] ④ 후보 접근 실패 — {candidate.name}");
                onDone?.Invoke(false);
                yield break;
            }

            // 배지가 화면 중앙에 오도록 자세를 잡는다.
            FaceTowardHorizontal(candidate.transform.position);
            _cameraRig.ExternalPitchControl = true;
            _cameraRig.ApplyPitchDelta(-_handoffPitchDownDegrees - _cameraRig.PitchDegrees);

            if (!_fsmDriver.TryBeginRollout(targetOrderNumber, out string error))
            {
                Debug.LogWarning($"[DemoServeDirector] ④ 검증 롤아웃 시작 실패 — {error}");
                onDone?.Invoke(false);
                yield break;
            }

            string verdict = "unclear";
            try
            {
                _policy.StartInference();
                float connectDeadline = Time.unscaledTime + _vlaConnectTimeoutSeconds;
                while (!_policy.IsRunning && Time.unscaledTime < connectDeadline)
                {
                    yield return null;
                }
                if (!_policy.IsRunning)
                {
                    verdict = "vla_connect_failed";
                    yield break;
                }

                // 판정만 받는다 — 행동을 적용하면 자세가 무너진다.
                _policy.ActionsSuspended = true;

                float verifyDeadline = Time.time + _badgeVerifySeconds;
                while (Time.time < verifyDeadline)
                {
                    _fsmDriver.Tick(holdingServingTray: true);
                    string instruction = _fsmDriver.CurrentInstruction ?? string.Empty;

                    // NOT_CONFIRMED를 먼저 본다 — CONFIRMED는 그 문자열의 부분열이 아니지만
                    // 순서를 명시해 의도를 남긴다("다른 번호가 확실히 보인다"가 더 강한 신호다).
                    if (instruction.Contains(RESULT_NOT_CONFIRMED))
                    {
                        verdict = "not_confirmed";
                        break;
                    }
                    if (instruction.Contains(RESULT_CONFIRMED))
                    {
                        verdict = "confirmed";
                        break;
                    }
                    yield return null;
                }
            }
            finally
            {
                Debug.Log($"[DemoServeDirector] ④ 배지 검증 — {candidate.name} → {verdict} " +
                          $"(FSM=\"{_fsmDriver.CurrentInstruction}\")");
                _fsmDriver.EndRollout();
                if (_policy.IsRunning)
                {
                    _policy.StopInference();
                }
                _policy.ActionsSuspended = false;
                _movement.SetMoveInput(Vector2.zero);
            }

            onDone?.Invoke(verdict == "confirmed");
        }

        /// <summary>
        /// 관측 카메라 중앙선에 가장 가까운 대기 손님을 돌려준다 — ④ 타깃 탐색의 판정기.
        ///
        /// 본편 <c>ServingTray.FindAimedWaitingCustomer</c>와 같은 **각도 비교** 방식이다.
        /// 손님 프리팹에 콜라이더가 없어 물리 레이캐스트가 통하지 않기 때문이다.
        /// 다만 본편은 서빙 반경(2.5m) 안으로 제한하는데, 여기서는 **멀리 있는 손님을 식별**하는
        /// 것이 목적이라 거리 제한을 두지 않는다. 본편 코드는 수정하지 않는다(프로젝트 관례).
        ///
        /// 게임이 손님을 고르는 것이 아니라 **모델이 조준한 것을 게임이 읽을 뿐**이다 —
        /// 픽업의 <c>FindAimedItem</c>과 같은 구조다.
        /// </summary>
        /// <summary>
        /// 배선대 모니터의 번호 텍스트 Transform을 돌려준다 — 판독 조준의 정확한 목표점.
        /// <c>MonitorOrderDisplay</c>가 Awake에서 스크린 자식으로 만든 <c>TextMesh</c>다.
        /// 모니터 루트가 아니라 텍스트를 겨눠야 한다 — 벽걸이라 루트를 겨누면 숫자가
        /// 프레임 위쪽으로 벗어난다(2026-08-10 실측).
        /// </summary>
        private Transform ResolveOrderMonitorAimTarget()
        {
            MonitorOrderDisplay monitor = MonitorOrderDisplay.Instance;
            if (monitor == null)
            {
                return null;
            }

            TextMesh text = monitor.GetComponentInChildren<TextMesh>(includeInactive: true);
            return text != null ? text.transform : monitor.transform;
        }

        /// <summary>
        /// 판독 시점에 모니터가 실제로 무엇을 표시 중인지 돌려준다 — 진단 전용.
        /// 빈 문자열이면 <c>Clear()</c>가 호출된 상태(트레이를 집어간 뒤)라는 뜻이고,
        /// 이 경우 판독 실패는 조준이나 해상도 문제가 아니라 **표시 자체가 없는 것**이다.
        /// </summary>
        private string ReadMonitorDisplayedText()
        {
            MonitorOrderDisplay monitor = MonitorOrderDisplay.Instance;
            if (monitor == null)
            {
                return "(모니터 없음)";
            }

            TextMesh text = monitor.GetComponentInChildren<TextMesh>(includeInactive: true);
            if (text == null)
            {
                return "(TextMesh 없음)";
            }
            return string.IsNullOrEmpty(text.text) ? "(빈 문자열 — 표시 꺼짐)" : text.text;
        }

        /// <summary>카메라 pitch를 목표 지점의 앙각에 맞춘다. ApplyPitchDelta는 위쪽이 양수다.</summary>
        private void AimPitchToward(Vector3 worldPoint)
        {
            if (_cameraRig == null || _hintCamera == null)
            {
                return;
            }

            Vector3 delta = worldPoint - _hintCamera.transform.position;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            if (horizontal < 0.01f)
            {
                return;
            }

            float desiredPitchUp = Mathf.Atan2(delta.y, horizontal) * Mathf.Rad2Deg;
            _cameraRig.ExternalPitchControl = true;
            _cameraRig.ApplyPitchDelta(desiredPitchUp - _cameraRig.PitchDegrees);
        }

        /// <summary>
        /// 대기 손님 중 카메라 정면에 가장 가까운 각도(도)를 문턱 없이 돌려준다 — 탐색 진단 전용.
        /// <see cref="FindAimedCustomer"/>는 문턱을 넘으면 null만 주므로 원인 분리가 안 된다.
        /// 손님이 없으면 무한대를 돌려준다.
        /// </summary>
        private float GetNearestCustomerAngleDegrees()
        {
            if (_hintCamera == null)
            {
                return float.PositiveInfinity;
            }

            float best = float.PositiveInfinity;
            Vector3 eye = _hintCamera.transform.position;
            Vector3 forward = _hintCamera.transform.forward;

            foreach (Customer customer in
                     FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer.State != CustomerState.WaitingForFood ||
                    customer.CurrentOrder == null)
                {
                    continue;
                }

                Vector3 toCustomer =
                    customer.transform.position + Vector3.up * _customerAimHeightMeters - eye;
                if (toCustomer.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                float angle = Vector3.Angle(forward, toCustomer);
                if (angle < best)
                {
                    best = angle;
                }
            }

            return best;
        }

        private Customer FindAimedCustomer()
        {
            if (_hintCamera == null)
            {
                return null;
            }

            Customer best = null;
            float bestAngle = _customerAimMaxAngleDegrees;
            Vector3 eye = _hintCamera.transform.position;
            Vector3 forward = _hintCamera.transform.forward;

            foreach (Customer customer in
                     FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                // 음식을 기다리는 손님만 후보다 — 식사 중이거나 퇴장 중인 손님을 잠그면 헛돈다.
                if (customer.State != CustomerState.WaitingForFood ||
                    customer.CurrentOrder == null)
                {
                    continue;
                }

                // 조준 기준점은 발밑이 아니라 배지 높이 — 모델이 보는 것도 머리 위 배지다.
                Vector3 aimPoint = customer.transform.position +
                    Vector3.up * _customerAimHeightMeters;
                Vector3 toCustomer = aimPoint - eye;
                if (toCustomer.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                float angle = Vector3.Angle(forward, toCustomer);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = customer;
                }
            }

            return best;
        }

        /// <summary>
        /// 배선대 화면에서 주문 번호를 VLM으로 판독한다 (PRD §2.1: "N은 Qwen이 배선대 스크린을
        /// 카메라로 읽어 채운다"). 종전에는 <c>FindReadyTrayOnMat</c>이 게임 오브젝트에서 숫자를
        /// 직접 꺼냈다 — 그 경로를 대체하지 않고 **판독 주체만** 바꾼다.
        ///
        /// 반드시 픽업 시작 자세(무작위 yaw)를 적용하기 **전에** 불러야 한다. 뒤에 두면 화면이
        /// 배선대에서 벗어나 판독이 구조적으로 불가능해진다.
        ///
        /// 실패해도 사이클을 죽이지 않는다 — 판독은 측정 대상이지 진행 조건이 아니다.
        /// </summary>
        /// <param name="onDone">(읽은 번호, 시도 횟수). 번호 0은 판독 실패를 뜻한다.</param>
        private IEnumerator ReadOrderNumberWithVlm(Action<int, int> onDone)
        {
            int readNumber = 0;
            int attempts = 0;

            if (_vlm == null)
            {
                onDone?.Invoke(0, 0);
                yield break;
            }

            // 판독 대상(배선대 모니터)이 화면에 들어오도록 yaw와 **pitch를 함께** 맞춘다.
            //
            // 종전에는 ServingMat 쪽으로 yaw만 돌렸다. 모니터는 벽에 높이 걸려 있어 수평 시선으로는
            // 화면 위쪽이 프레임 밖으로 잘리고, 숫자는 그 잘린 영역에 있다 — 저장된 프레임에서
            // 확인했다(2026-08-10: 모니터 하단 테두리만 보이고 화면은 어둡게 나옴).
            // VLM이 "모니터는 보이는데 화면이 비어 있다"고 한 것은 정확한 관찰이었다.
            // 8/07의 ②번(핸드오프 pitch 10°로 배지가 상단으로 벗어남)과 같은 유형의 결함이다.
            //
            // 여기서 잡은 자세는 곧바로 픽업 시작 자세 로직이 덮어쓰므로 측정 조건에 영향이 없다.
            Transform aimTarget = ResolveOrderMonitorAimTarget();
            if (aimTarget != null)
            {
                FaceTowardHorizontal(aimTarget.position);
                AimPitchToward(aimTarget.position);
            }
            else
            {
                GameObject servingMat = GameObject.Find(SERVING_MAT_NAME);
                if (servingMat != null)
                {
                    FaceTowardHorizontal(servingMat.transform.position);
                }
            }

            while (attempts < Mathf.Max(1, _vlmReadAttempts) && readNumber == 0)
            {
                attempts++;
                VlmFsmDecisionResult decision = null;
                bool responded = false;

                if (!_vlm.TryRequestOrderNumber(r => { decision = r; responded = true; }))
                {
                    // 클라이언트 미설정이거나 직전 요청이 아직 진행 중 — 폴백에 맡긴다.
                    Debug.LogWarning("[DemoServeDirector] 배선대 판독 요청 미발생 — 게임 값으로 폴백합니다.");
                    break;
                }

                float deadline = Time.time + Mathf.Max(1f, _vlmReadTimeoutSeconds);
                while (!responded && Time.time < deadline)
                {
                    yield return null;
                }

                if (responded && decision != null && decision.ReadOrderNumber > 0)
                {
                    readNumber = decision.ReadOrderNumber;
                }

                // 모니터의 실제 표시값을 함께 찍는다 — 판독 실패가 "안 보여서"인지
                // "애초에 표시가 꺼져 있어서"인지 이 한 줄로 갈린다.
                Debug.Log($"[DemoServeDirector] 배선대 판독 {attempts}회차 — " +
                          $"번호={(readNumber > 0 ? readNumber.ToString() : "판독실패")}, " +
                          $"모니터표시=\"{ReadMonitorDisplayedText()}\", " +
                          $"사유={(decision != null ? decision.Reason : "응답 없음(타임아웃)")}");
            }

            onDone?.Invoke(readNumber, attempts);
        }

        private void FaceTowardHorizontal(Vector3 target)
        {
            Transform rig = _movement.transform;
            Vector3 to = target - rig.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.0001f)
            {
                return;
            }
            _movement.RotateBy(Vector3.SignedAngle(rig.forward, to, Vector3.up));
        }

        /// <summary>깔개 위에 올라온 번호 트레이를 찾는다 — TeleopEvalRunner.FindReadyTray와 같은 신호.</summary>
        private static ServingTray FindReadyTrayOnMat(out int orderNumber)
        {
            orderNumber = -1;
            ServingMat[] mats = FindObjectsByType<ServingMat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (ServingMat mat in mats)
            {
                ServingTray tray = mat != null ? mat.CurrentTray : null;
                if (tray == null)
                {
                    continue;
                }

                TrayOrderTag tag = tray.GetComponent<TrayOrderTag>();
                if (tag != null)
                {
                    orderNumber = tag.Number;
                    return tray;
                }
            }
            return null;
        }

        private static Order FindActiveOrder(int orderNumber)
        {
            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order != null && order.Number == orderNumber)
                {
                    return order;
                }
            }
            return null;
        }

        /// <summary>
        /// 교차 실험용 데코이 — 타깃과 **다른 번호**의 착석 손님 주문 중 첫 번째. 없으면 null.
        /// 착석 검증(TryGetSeatedCustomerSeat)을 통과해야 앵커 계산이 성립한다.
        /// </summary>
        private static Order FindSeatedDecoyOrder(int targetOrderNumber)
        {
            foreach (Order order in OrderManager.Instance.ActiveOrders)
            {
                if (order != null && order.Number != targetOrderNumber &&
                    order.State != OrderState.Cancelled &&
                    TryGetSeatedCustomerSeat(order, out _))
                {
                    return order;
                }
            }
            return null;
        }

        /// <summary>손에 든 것이 타깃 번호의 서빙 트레이인지 — TryServeFrom이 서빙을 허용하는 유일한 손 상태.</summary>
        private static bool IsTargetTray(PickupableItem held, int targetOrderNumber)
        {
            if (held == null || held.GetComponent<ServingTray>() == null)
            {
                return false;
            }

            TrayOrderTag tag = held.GetComponent<TrayOrderTag>();
            return tag != null && tag.Number == targetOrderNumber;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
