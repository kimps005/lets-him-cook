using System;
using System.Text.RegularExpressions;

namespace AI.Teleop.Core
{
    /// <summary>
    /// AI_Employee_FirstPerson_VLM_VLA_Pipeline의 서빙·빈 트레이 수거 공통 FSM이다.
    /// 기존 FirstPersonPipelineStateMachine을 변경하지 않는 별도 FSM 경로이며,
    /// 실제 VLM(또는 녹화용 oracle)의 세 값만 받아 현재 업무 단계를 기억한다.
    /// </summary>
    public sealed class FirstPersonFSMTaskStateMachine
    {
        public const string RESULT_CONFIRMED = "TARGET_CONFIRMED";
        public const string RESULT_NOT_CONFIRMED = "TARGET_NOT_CONFIRMED";
        public const string RESULT_UNCLEAR = "TARGET_UNCLEAR";

        public const string SERVE_LOOK_AT_ORDER_MONITOR = "LOOK_AT_ORDER_MONITOR";
        public const string SERVE_LOOK_AT_SERVING_TRAY = "LOOK_AT_SERVING_TRAY";
        public const string SERVE_PICKUP_SERVING_TRAY = "PICKUP_SERVING_TRAY";
        public const string SERVE_SEARCH_CUSTOMER = "SEARCH_CUSTOMER";
        public const string SERVE_CHECK_NUMBER = "CHECK_NUMBER";
        public const string SERVE_TARGET_CONFIRMED = "TARGET_CONFIRMED";
        public const string SERVE_APPROACH_CUSTOMER = "APPROACH_CUSTOMER";
        public const string SERVE_INTERACT = "SERVE";
        public const string SERVE_RECHECK_TARGET = "RECHECK_TARGET";

        public const string COLLECT_SEARCH_EMPTY_TRAY = "SEARCH_EMPTY_TRAY";
        public const string COLLECT_CHECK_EMPTY_TRAY = "CHECK_EMPTY_TRAY";
        public const string COLLECT_APPROACH_EMPTY_TRAY = "APPROACH_EMPTY_TRAY";
        public const string COLLECT_RECHECK_EMPTY_TRAY = "RECHECK_EMPTY_TRAY";
        public const string COLLECT_SEARCH_STATION = "SEARCH_TRAY_STATION";
        public const string COLLECT_CHECK_STATION = "CHECK_TRAY_STATION";
        public const string COLLECT_RETURN_TRAY = "RETURN_TRAY";
        public const string COLLECT_RECHECK_STATION = "RECHECK_TRAY_STATION";

        public const string DONE = "DONE";

        public enum TaskKind
        {
            None = 0,
            Serve = 1,
            CollectAndReturnTray = 2,
        }

        private enum CheckKind
        {
            None = 0,
            CustomerNumber = 1,
            EmptyTray = 2,
            TrayStation = 3,
        }

        private CheckKind _checkKind;
        private int _serveOrderNumber = -1;

        public TaskKind CurrentTask { get; private set; } = TaskKind.None;
        public string CurrentStage { get; private set; } = string.Empty;
        public string VlmResult { get; private set; } = RESULT_UNCLEAR;
        public int ServeOrderNumber => _serveOrderNumber;

        public void BeginServe()
        {
            CurrentTask = TaskKind.Serve;
            _checkKind = CheckKind.None;
            _serveOrderNumber = -1;
            Set(SERVE_LOOK_AT_ORDER_MONITOR, RESULT_UNCLEAR);
        }

        public void NotifyOrderNumberRead(int orderNumber)
        {
            RequireTask(TaskKind.Serve);
            if (orderNumber < 1 || orderNumber > 15)
            {
                throw new ArgumentOutOfRangeException(nameof(orderNumber),
                    "주문 번호는 1부터 15까지만 저장할 수 있습니다.");
            }
            _serveOrderNumber = orderNumber;
            _checkKind = CheckKind.None;
            Set(SERVE_LOOK_AT_SERVING_TRAY, RESULT_CONFIRMED);
        }

        public void NotifyServingTrayViewReady()
        {
            RequireTask(TaskKind.Serve);
            RequireConfirmed();
            _checkKind = CheckKind.None;
            Set(SERVE_PICKUP_SERVING_TRAY, RESULT_CONFIRMED);
        }

        public void NotifyServingTrayAcquired()
        {
            RequireTask(TaskKind.Serve);
            _checkKind = CheckKind.None;
            Set(SERVE_SEARCH_CUSTOMER, RESULT_UNCLEAR);
        }

        public void NotifyCustomerCheckStarted(bool isRecheck = false)
        {
            RequireTask(TaskKind.Serve);
            _checkKind = CheckKind.CustomerNumber;
            Set(isRecheck ? SERVE_RECHECK_TARGET : SERVE_CHECK_NUMBER, RESULT_UNCLEAR);
        }

        public void NotifyCustomerApproachStarted()
        {
            RequireTask(TaskKind.Serve);
            RequireConfirmed();
            _checkKind = CheckKind.None;
            Set(SERVE_APPROACH_CUSTOMER, RESULT_CONFIRMED);
        }

        public void NotifyCustomerLost()
        {
            RequireTask(TaskKind.Serve);
            _checkKind = CheckKind.CustomerNumber;
            Set(SERVE_RECHECK_TARGET, RESULT_UNCLEAR);
        }

        public void NotifyServeInteractionStarted()
        {
            RequireTask(TaskKind.Serve);
            RequireConfirmed();
            Set(SERVE_INTERACT, RESULT_CONFIRMED);
        }

        public void BeginCollectAndReturnTray()
        {
            CurrentTask = TaskKind.CollectAndReturnTray;
            _checkKind = CheckKind.None;
            Set(COLLECT_SEARCH_EMPTY_TRAY, RESULT_UNCLEAR);
        }

        public void NotifyEmptyTrayCheckStarted(bool isRecheck = false)
        {
            RequireTask(TaskKind.CollectAndReturnTray);
            _checkKind = CheckKind.EmptyTray;
            Set(
                isRecheck ? COLLECT_RECHECK_EMPTY_TRAY : COLLECT_CHECK_EMPTY_TRAY,
                RESULT_UNCLEAR);
        }

        public void NotifyEmptyTrayPickedUp()
        {
            RequireTask(TaskKind.CollectAndReturnTray);
            RequireConfirmed();
            _checkKind = CheckKind.None;
            Set(COLLECT_SEARCH_STATION, RESULT_UNCLEAR);
        }

        public void NotifyTrayStationCheckStarted(bool isRecheck = false)
        {
            RequireTask(TaskKind.CollectAndReturnTray);
            _checkKind = CheckKind.TrayStation;
            Set(
                isRecheck ? COLLECT_RECHECK_STATION : COLLECT_CHECK_STATION,
                RESULT_UNCLEAR);
        }

        public void NotifyReturnTrayInteractionStarted()
        {
            RequireTask(TaskKind.CollectAndReturnTray);
            RequireConfirmed();
            Set(COLLECT_RETURN_TRAY, RESULT_CONFIRMED);
        }

        /// <summary>
        /// 화면 중앙 대상에 대한 실제 VLM 또는 녹화용 oracle의 결과를 반영한다.
        /// 부정 응답은 검색으로, 확정 응답은 접근/반납 단계로 전이한다.
        /// </summary>
        public void ApplyVlmResult(string result)
        {
            ValidateResult(result);
            switch (_checkKind)
            {
                case CheckKind.CustomerNumber:
                    ApplyCustomerResult(result);
                    break;
                case CheckKind.EmptyTray:
                    ApplyEmptyTrayResult(result);
                    break;
                case CheckKind.TrayStation:
                    ApplyTrayStationResult(result);
                    break;
                default:
                    throw new InvalidOperationException(
                        "VLM 확인을 시작하지 않은 상태에서는 결과를 적용할 수 없습니다.");
            }
        }

        public void NotifyDone()
        {
            if (CurrentTask == TaskKind.None)
            {
                throw new InvalidOperationException("진행 중인 FSM 작업이 없습니다.");
            }
            _checkKind = CheckKind.None;
            Set(DONE, RESULT_CONFIRMED);
        }

        public string BuildModelInstruction(string normalizedInstruction)
        {
            if (CurrentTask == TaskKind.Serve)
            {
                // 최종 서빙 모델은 판정 토큰을 입력으로 받지 않는다. 내부 FSM의
                // 고객 확인 세부 상태는 유지하되 SEARCH_CUSTOMER 하나로 투영한다.
                return FirstPersonFinalServeTaskPrompt.Compose(
                    CurrentStage,
                    _serveOrderNumber);
            }

            return FirstPersonFSMTaskPrompt.Compose(
                normalizedInstruction,
                CurrentStage,
                VlmResult);
        }

        private void ApplyCustomerResult(string result)
        {
            RequireTask(TaskKind.Serve);
            if (result == RESULT_CONFIRMED)
            {
                _checkKind = CheckKind.None;
                Set(SERVE_TARGET_CONFIRMED, result);
            }
            else if (result == RESULT_NOT_CONFIRMED)
            {
                _checkKind = CheckKind.None;
                Set(SERVE_SEARCH_CUSTOMER, result);
            }
            else
            {
                Set(CurrentStage, result);
            }
        }

        private void ApplyEmptyTrayResult(string result)
        {
            RequireTask(TaskKind.CollectAndReturnTray);
            if (result == RESULT_CONFIRMED)
            {
                _checkKind = CheckKind.None;
                Set(COLLECT_APPROACH_EMPTY_TRAY, result);
            }
            else if (result == RESULT_NOT_CONFIRMED)
            {
                _checkKind = CheckKind.None;
                Set(COLLECT_SEARCH_EMPTY_TRAY, result);
            }
            else
            {
                Set(CurrentStage, result);
            }
        }

        private void ApplyTrayStationResult(string result)
        {
            RequireTask(TaskKind.CollectAndReturnTray);
            if (result == RESULT_CONFIRMED)
            {
                _checkKind = CheckKind.None;
                Set(COLLECT_RETURN_TRAY, result);
            }
            else if (result == RESULT_NOT_CONFIRMED)
            {
                _checkKind = CheckKind.None;
                Set(COLLECT_SEARCH_STATION, result);
            }
            else
            {
                Set(CurrentStage, result);
            }
        }

        private void RequireTask(TaskKind expected)
        {
            if (CurrentTask != expected)
            {
                throw new InvalidOperationException(
                    $"현재 FSM 작업은 {CurrentTask}이며 {expected} 전이를 적용할 수 없습니다.");
            }
        }

        private void RequireConfirmed()
        {
            if (VlmResult != RESULT_CONFIRMED)
            {
                throw new InvalidOperationException(
                    "TARGET_CONFIRMED 이전에는 접근 또는 상호작용 단계로 갈 수 없습니다.");
            }
        }

        private static void ValidateResult(string result)
        {
            if (result != RESULT_CONFIRMED &&
                result != RESULT_NOT_CONFIRMED &&
                result != RESULT_UNCLEAR)
            {
                throw new ArgumentException($"지원하지 않는 VLM 결과입니다: {result}");
            }
        }

        private void Set(string stage, string result)
        {
            if (string.IsNullOrWhiteSpace(stage))
            {
                throw new ArgumentException("FSM 단계는 비어 있을 수 없습니다.");
            }
            ValidateResult(result);
            CurrentStage = stage;
            VlmResult = result;
        }
    }

    /// <summary>
    /// 외부 주문번호 메모리를 사용하는 최종 픽셀 서빙 입력 계약이다.
    /// 모니터/트레이 단계에는 번호를 넣지 않고, 트레이 획득 이후에만 저장된 번호를 주입한다.
    /// </summary>
    public static class FirstPersonFinalServeTaskPrompt
    {
        private const string MONITOR_INSTRUCTION = "look at order monitor";
        private const string TRAY_INSTRUCTION = "acquire serving tray";

        public static string Compose(string stage, int orderNumber)
        {
            string normalizedStage = NormalizeToken(stage);
            switch (normalizedStage)
            {
                case FirstPersonFSMTaskStateMachine.SERVE_LOOK_AT_ORDER_MONITOR:
                    return $"{MONITOR_INSTRUCTION} TASK_STAGE={normalizedStage}";

                case FirstPersonFSMTaskStateMachine.SERVE_LOOK_AT_SERVING_TRAY:
                case FirstPersonFSMTaskStateMachine.SERVE_PICKUP_SERVING_TRAY:
                    return $"{TRAY_INSTRUCTION} TASK_STAGE={normalizedStage}";

                case FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER:
                case FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER:
                case FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED:
                case FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER:
                case FirstPersonFSMTaskStateMachine.SERVE_INTERACT:
                case FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET:
                case FirstPersonFSMTaskStateMachine.DONE:
                    if (orderNumber < 1 || orderNumber > 15)
                    {
                        throw new InvalidOperationException(
                            "고객 탐색 단계에는 외부 VLM이 저장한 1~15 주문 번호가 필요합니다.");
                    }
                    return $"serve customer {orderNumber} " +
                        $"TASK_STAGE={FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER}";

                default:
                    throw new InvalidOperationException(
                        $"최종 서빙 픽셀 계약에 없는 FSM 단계입니다: {stage}");
            }
        }

        private static string NormalizeToken(string value)
        {
            string token = Regex.Replace(
                (value ?? string.Empty).Trim().ToUpperInvariant(),
                @"[^A-Z0-9]+",
                "_").Trim('_');
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("FSM 단계는 비어 있을 수 없습니다.");
            }
            return token;
        }
    }

    /// <summary>Python FSM_task_contract와 동일한 X-VLA 언어 입력을 만든다.</summary>
    public static class FirstPersonFSMTaskPrompt
    {
        private static readonly Regex StageSuffix = new Regex(
            @"\s+TASK_STAGE=\S+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex ResultSuffix = new Regex(
            @"\s+VLM_RESULT=\S+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static string Compose(string instruction, string stage, string vlmResult)
        {
            if (string.IsNullOrWhiteSpace(instruction))
            {
                throw new ArgumentException("FSM 작업 명령은 비어 있을 수 없습니다.");
            }
            if (string.IsNullOrWhiteSpace(stage))
            {
                throw new ArgumentException("FSM 단계는 비어 있을 수 없습니다.");
            }
            if (vlmResult != FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED &&
                vlmResult != FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED &&
                vlmResult != FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR)
            {
                throw new ArgumentException($"지원하지 않는 VLM 결과입니다: {vlmResult}");
            }

            string baseInstruction = StageSuffix.Replace(instruction.Trim(), string.Empty);
            baseInstruction = ResultSuffix.Replace(baseInstruction, string.Empty).Trim();
            string normalizedStage = NormalizeToken(stage);
            return $"{baseInstruction} TASK_STAGE={normalizedStage} VLM_RESULT={vlmResult}";
        }

        private static string NormalizeToken(string value)
        {
            string token = Regex.Replace(
                value.Trim().ToUpperInvariant(),
                @"[^A-Z0-9]+",
                "_").Trim('_');
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("FSM 단계 정규화 결과가 비었습니다.");
            }
            return token;
        }
    }
}
