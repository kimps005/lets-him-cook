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

        public const string SERVE_ACQUIRE_TRAY = "ACQUIRE_SERVING_TRAY";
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

        public TaskKind CurrentTask { get; private set; } = TaskKind.None;
        public string CurrentStage { get; private set; } = string.Empty;
        public string VlmResult { get; private set; } = RESULT_UNCLEAR;

        public void BeginServe()
        {
            CurrentTask = TaskKind.Serve;
            _checkKind = CheckKind.None;
            Set(SERVE_ACQUIRE_TRAY, RESULT_UNCLEAR);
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
                _checkKind = CheckKind.None;
                Set(SERVE_SEARCH_CUSTOMER, RESULT_UNCLEAR);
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
                // 기존 수거 300편에는 부정 판정 문자열이 없다. 행동 의미는 계속 탐색으로
                // TARGET_UNCLEAR와 같으므로 학습 분포에 맞춰 정규화한다.
                Set(COLLECT_SEARCH_EMPTY_TRAY, RESULT_UNCLEAR);
            }
            else
            {
                _checkKind = CheckKind.None;
                Set(COLLECT_SEARCH_EMPTY_TRAY, RESULT_UNCLEAR);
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
                Set(COLLECT_SEARCH_STATION, RESULT_UNCLEAR);
            }
            else
            {
                _checkKind = CheckKind.None;
                Set(COLLECT_SEARCH_STATION, RESULT_UNCLEAR);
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
            ValidateStageResult(normalizedStage, vlmResult);
            bool serveInstruction = baseInstruction.StartsWith(
                "serve customer ", StringComparison.Ordinal);
            bool collectInstruction = string.Equals(
                baseInstruction,
                "collect and return the tray",
                StringComparison.Ordinal);
            bool serveStage = normalizedStage == FirstPersonFSMTaskStateMachine.DONE ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_ACQUIRE_TRAY ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_INTERACT ||
                normalizedStage == FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET;
            bool collectStage = normalizedStage == FirstPersonFSMTaskStateMachine.DONE ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_EMPTY_TRAY ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_EMPTY_TRAY ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_CHECK_STATION ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY ||
                normalizedStage == FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION;
            if ((!serveInstruction || !serveStage) &&
                (!collectInstruction || !collectStage))
            {
                throw new ArgumentException(
                    $"FSM 기본 명령과 단계가 맞지 않습니다: {baseInstruction}+{normalizedStage}");
            }
            return $"{baseInstruction} TASK_STAGE={normalizedStage} VLM_RESULT={vlmResult}";
        }

        private static void ValidateStageResult(string stage, string result)
        {
            bool valid;
            switch (stage)
            {
                case FirstPersonFSMTaskStateMachine.SERVE_ACQUIRE_TRAY:
                case FirstPersonFSMTaskStateMachine.SERVE_CHECK_NUMBER:
                case FirstPersonFSMTaskStateMachine.SERVE_RECHECK_TARGET:
                case FirstPersonFSMTaskStateMachine.COLLECT_CHECK_EMPTY_TRAY:
                case FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_EMPTY_TRAY:
                case FirstPersonFSMTaskStateMachine.COLLECT_CHECK_STATION:
                case FirstPersonFSMTaskStateMachine.COLLECT_RECHECK_STATION:
                    valid = result == FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
                    break;
                case FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER:
                    valid = result == FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR ||
                            result == FirstPersonFSMTaskStateMachine.RESULT_NOT_CONFIRMED;
                    break;
                case FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY:
                case FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_STATION:
                    valid = result == FirstPersonFSMTaskStateMachine.RESULT_UNCLEAR;
                    break;
                case FirstPersonFSMTaskStateMachine.SERVE_TARGET_CONFIRMED:
                case FirstPersonFSMTaskStateMachine.SERVE_APPROACH_CUSTOMER:
                case FirstPersonFSMTaskStateMachine.SERVE_INTERACT:
                case FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY:
                case FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY:
                case FirstPersonFSMTaskStateMachine.DONE:
                    valid = result == FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED;
                    break;
                default:
                    throw new ArgumentException($"지원하지 않는 FSM 단계입니다: {stage}");
            }
            if (!valid)
            {
                throw new ArgumentException(
                    $"Unity FSM에서 만들 수 없는 단계/판정 조합입니다: {stage}+{result}");
            }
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
