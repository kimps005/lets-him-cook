using AI.Teleop.Core;
using Gameplay;
using Scripts.VLA;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// X-VLA-FSM 평가용 지시문 공급기 — 게임 상태를 정답(oracle)으로 읽어 FSM 단계를 전이시킨다.
    ///
    /// 왜 필요한가: <see cref="TeleopEvalRunner"/>는 V2 규약인 <c>VISUAL_HINT=</c> 접미사를 붙이는데,
    /// FSM 서버(`serve_xvla_FSM.py`)는 <c>TASK_STAGE=</c>/<c>VLM_RESULT=</c>가 없는 관측을 **거부**한다.
    /// 게다가 FSM 체크포인트의 `train_meta.json`은 `visual_hint_token_omitted=true`라 모델은
    /// VISUAL_HINT 토큰을 본 적조차 없다. 그대로 돌리면 매 관측이 error로 반려되고 정책은 정지한다.
    ///
    /// **방출 단계를 3종으로 제한하는 이유** (2026-08-05 실측):
    /// 로컬 녹화 코퍼스(서빙 437편·49,626스텝)에 `relabel_fsm_steps`를 그대로 적용해 보면
    /// 서빙 태스크의 라벨은 아래 4종이 전부다 — 기존 녹화가 레거시 라벨이라 `legacy_stage_map`을
    /// 타고 접히기 때문이다.
    ///   APPROACH_CUSTOMER/CONFIRMED 60.9% · ACQUIRE_SERVING_TRAY/UNCLEAR 37.4% ·
    ///   DONE/CONFIRMED 0.9% · SERVE/CONFIRMED 0.9%
    /// `SEARCH_CUSTOMER`, `CHECK_NUMBER`, `TARGET_CONFIRMED`, `RECHECK_TARGET`은 **0개**다.
    /// 따라서 그 단계들을 방출하면 모델이 학습에서 본 적 없는 토큰 조합으로 추론하게 된다.
    ///
    /// 한계: 학습 코퍼스는 600편·80,271프레임으로 로컬 녹화본(585편)과 완전히 같지 않다.
    /// 데이터셋 repo(`TeamMechu/serve-tray-FSM`)는 HF에 없고 Modal 볼륨도 이 계정에 없어
    /// 교차 검증을 못 했다. 다만 차이분이 전부 신형 FSM 레코더 녹화라 해도 위 지배 구간은
    /// 변하지 않으므로, 3종으로 좁히는 쪽이 어느 경우에나 분포 안쪽이다.
    ///
    /// <see cref="FirstPersonFSMTaskStateMachine"/>은 ACQUIRE에서 APPROACH로 바로 못 간다
    /// (SEARCH_CUSTOMER → CHECK_NUMBER → TARGET_CONFIRMED를 반드시 경유한다). 그래서 전이를
    /// **한 프레임 안에서 연쇄 호출**한다 — <see cref="VlaInferenceClient.TrySetInstruction"/>은
    /// 필드만 갱신하고 관측은 다음 캡처에 실리므로, 중간 단계 문자열은 서버로 나가지 않고
    /// 마지막 값만 전송된다. 기어를 1→4단으로 올리며 중간 단수를 밟되 클러치를 떼지 않는 것과 같다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VlaInferenceFSMInstructionBridge))]
    public sealed class TeleopEvalFsmOracleDriver : MonoBehaviour
    {
        /// <summary>
        /// SERVE 단계 전환 거리(m) — 레코더 <c>FirstPersonPipelineAutoLabeler._serveReadyDistance</c>와
        /// 같은 값이어야 한다. 다르면 평가의 SERVE 구간이 학습 때와 다른 화면에서 시작한다.
        /// </summary>
        private const float SERVE_READY_DISTANCE = 2.6f;

        private const string INSTRUCTION_TEMPLATE = "serve customer {0}";

        /// <summary>방출 중인 단계 — 레코더와 같이 단조 증가하며 되돌아가지 않는다.</summary>
        private enum OracleStage
        {
            None = 0,
            AcquireServingTray = 1,
            ApproachCustomer = 2,
            Serve = 3,
        }

        [Header("연결")]
        [SerializeField] private VlaInferenceFSMInstructionBridge _bridge;

        [Tooltip("거리 판정 기준 카메라 — 레코더가 관측 카메라 기준으로 판정하므로 동일해야 한다.")]
        [SerializeField] private UnityEngine.Camera _observationCamera;

        private OracleStage _stage = OracleStage.None;

        /// <summary>현재 방출 중인 모델 지시문 — 리포트·로그 확인용이다.</summary>
        public string CurrentInstruction => _bridge != null ? _bridge.ModelInstruction : string.Empty;

        private void Awake()
        {
            if (_bridge == null)
            {
                _bridge = GetComponent<VlaInferenceFSMInstructionBridge>();
            }
        }

        /// <summary>
        /// 롤아웃 1회를 시작한다 — 지시문을 <c>ACQUIRE_SERVING_TRAY</c>/<c>TARGET_UNCLEAR</c>로 초기화한다.
        /// </summary>
        public bool TryBeginRollout(int targetOrderNumber, out string error)
        {
            if (_bridge == null)
            {
                error = "VlaInferenceFSMInstructionBridge 미연결";
                return false;
            }
            if (_observationCamera == null)
            {
                error = "관측 카메라(_observationCamera) 미연결 — SERVE 거리 판정을 할 수 없습니다";
                return false;
            }
            if (targetOrderNumber <= 0)
            {
                error = $"타깃 주문 번호가 유효하지 않습니다: {targetOrderNumber}";
                return false;
            }

            // BeginServe가 FSM을 ACQUIRE_SERVING_TRAY/TARGET_UNCLEAR로 되돌리므로,
            // 이전 롤아웃이 SERVE에서 끝났더라도 상태가 새어 나가지 않는다.
            if (!_bridge.BeginServe(string.Format(INSTRUCTION_TEMPLATE, targetOrderNumber)))
            {
                error = "FSM 브리지가 기본 지시문을 거부했습니다";
                return false;
            }

            _stage = OracleStage.AcquireServingTray;
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 매 프레임 게임 상태로 단계를 갱신한다.
        /// </summary>
        /// <param name="holdingTargetTray">타깃 주문 번호가 붙은 서빙 트레이를 지금 들고 있는가.</param>
        /// <param name="targetCustomer">타깃 손님. 퇴장했으면 null.</param>
        public void Tick(bool holdingTargetTray, Customer targetCustomer)
        {
            // SERVE는 종착 단계다 — 레코더도 SERVE 진입 후에는 판정을 멈추고 이탈하지 않는다
            // (FirstPersonPipelineAutoLabeler.Tick의 조기 반환). 평가도 같은 단조성을 지킨다.
            if (_stage == OracleStage.None || _stage == OracleStage.Serve)
            {
                return;
            }

            if (_stage == OracleStage.AcquireServingTray)
            {
                // **타깃** 트레이를 들 때까지 기다린다. 레코더는 아무 ServingTray나 집으면 번호 확인
                // 단계로 넘어갔지만, 그 확인 단계(CHECK_NUMBER 등)는 학습 라벨에 존재하지 않는다.
                // 오답 트레이를 든 상태는 어차피 서빙이 성립하지 않으므로 획득 단계로 유지한다.
                if (!holdingTargetTray)
                {
                    return;
                }

                // 한 프레임 안에서 SEARCH_CUSTOMER → CHECK_NUMBER → TARGET_CONFIRMED를 통과해
                // APPROACH_CUSTOMER까지 간다. 중간 문자열은 서버로 나가지 않는다(클래스 주석 참조).
                _bridge.NotifyServingTrayAcquired();
                _bridge.NotifyCustomerCheckStarted();
                _bridge.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
                _bridge.NotifyCustomerApproachStarted();
                _stage = OracleStage.ApproachCustomer;
            }

            // 서빙 가능 반경 진입 판정 — 레코더의 IsWithinServeReadyDistance와 같은 기하다.
            if (targetCustomer == null)
            {
                return;
            }

            Vector3 delta = targetCustomer.transform.position - _observationCamera.transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude <= SERVE_READY_DISTANCE * SERVE_READY_DISTANCE)
            {
                _bridge.NotifyServeInteractionStarted();
                _stage = OracleStage.Serve;
            }
        }
    }
}
