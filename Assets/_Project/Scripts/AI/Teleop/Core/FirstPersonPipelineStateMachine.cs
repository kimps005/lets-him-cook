using System;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 1인칭 서빙 데이터의 단계와 VLM 호환 판정값만 보관하는 순수 FSM이다.
    /// 화면 판정과 게임 오브젝트 조회는 상위 Unity 어댑터가 담당하며 이 클래스에는 들어오지 않는다.
    /// </summary>
    public sealed class FirstPersonPipelineStateMachine
    {
        public const string STAGE_ACQUIRE_SERVING_TRAY = "ACQUIRE_SERVING_TRAY";
        public const string STAGE_SEARCH_CUSTOMER = "SEARCH_CUSTOMER";
        public const string STAGE_CHECK_NUMBER = "CHECK_NUMBER";
        public const string STAGE_TARGET_CONFIRMED = "TARGET_CONFIRMED";
        public const string STAGE_APPROACH_CUSTOMER = "APPROACH_CUSTOMER";
        public const string STAGE_SERVE = "SERVE";
        public const string STAGE_RECHECK_TARGET = "RECHECK_TARGET";
        public const string STAGE_DONE = "DONE";

        public const string RESULT_CONFIRMED = "TARGET_CONFIRMED";
        public const string RESULT_NOT_CONFIRMED = "TARGET_NOT_CONFIRMED";
        public const string RESULT_UNCLEAR = "TARGET_UNCLEAR";

        /// <summary>현재 프레임에 기록할 작업 단계다.</summary>
        public string CurrentStage { get; private set; } = STAGE_ACQUIRE_SERVING_TRAY;

        /// <summary>실제 VLM과 같은 어휘로 기록하는 현재 목표 확인 결과다.</summary>
        public string VlmResult { get; private set; } = RESULT_UNCLEAR;

        /// <summary>새 서빙 에피소드의 초기 상태로 되돌린다.</summary>
        public void BeginServe()
        {
            Set(STAGE_ACQUIRE_SERVING_TRAY, RESULT_UNCLEAR);
        }

        /// <summary>서빙 트레이 획득 뒤 고객 탐색을 시작한다.</summary>
        public void NotifyTrayAcquired()
        {
            Set(STAGE_SEARCH_CUSTOMER, RESULT_UNCLEAR);
        }

        /// <summary>화면 중앙 후보의 번호 확인이 진행 중임을 기록한다.</summary>
        public void NotifyCheckStarted()
        {
            Set(STAGE_CHECK_NUMBER, RESULT_UNCLEAR);
        }

        /// <summary>중앙 후보가 목표 번호가 아닌 것으로 확인되면 다시 탐색한다.</summary>
        public void NotifyTargetRejected()
        {
            Set(STAGE_SEARCH_CUSTOMER, RESULT_NOT_CONFIRMED);
        }

        /// <summary>중앙 후보가 목표 번호임을 확인한다.</summary>
        public void NotifyTargetConfirmed()
        {
            Set(STAGE_TARGET_CONFIRMED, RESULT_CONFIRMED);
        }

        /// <summary>확인 결과를 기억한 채 동일 손님에게 접근한다.</summary>
        public void NotifyApproachStarted()
        {
            Set(STAGE_APPROACH_CUSTOMER, RESULT_CONFIRMED);
        }

        /// <summary>확정했던 손님을 놓쳐 번호를 다시 확인해야 함을 기록한다.</summary>
        public void NotifyTargetLost()
        {
            Set(STAGE_RECHECK_TARGET, RESULT_UNCLEAR);
        }

        /// <summary>서빙 상호작용이 발화했음을 기록한다.</summary>
        public void NotifyServeStarted()
        {
            Set(STAGE_SERVE, VlmResult);
        }

        /// <summary>성공한 서빙 에피소드를 종료한다.</summary>
        public void NotifyDone()
        {
            Set(STAGE_DONE, VlmResult);
        }

        /// <summary>후보가 중앙에서 사라진 탐색 프레임을 불확실 상태로 되돌린다.</summary>
        public void NotifySearchContinues()
        {
            Set(STAGE_SEARCH_CUSTOMER, RESULT_UNCLEAR);
        }

        private void Set(string stage, string result)
        {
            if (string.IsNullOrWhiteSpace(stage) || string.IsNullOrWhiteSpace(result))
            {
                throw new ArgumentException("FSM 단계와 VLM 결과는 비어 있을 수 없습니다.");
            }

            CurrentStage = stage;
            VlmResult = result;
        }
    }
}
