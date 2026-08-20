using System;
using System.Text.RegularExpressions;

namespace AI.Teleop.Core
{
    /// <summary>STT transcript를 FSM 작업으로 변환한 구조화 명령의 종류다.</summary>
    public enum VoiceCommandKind
    {
        None = 0,
        Serve = 1,
        CollectAndReturnTray = 2,
        Cancel = 3,
        Status = 4,
        MoveToServingMat = 5,
        ComeToPlayer = 6,
        Clean = 7,
    }

    /// <summary>
    /// text VLM이 반환한 작업 계획이다. 이 객체는 이동·상호작용을 실행하지 않고,
    /// 호출자가 허용된 FSM 진입점으로 넘길 수 있는 데이터만 보유한다.
    /// </summary>
    public sealed class VoiceTaskPlan
    {
        private static readonly Regex STRING_FIELD_PATTERN = new Regex(
            "\\\"(?<field>[A-Za-z]+)\\\"\\s*:\\s*\\\"(?<value>(?:\\\\.|[^\\\"\\\\])*)\\\"",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex INTEGER_FIELD_PATTERN = new Regex(
            "\\\"(?<field>[A-Za-z]+)\\\"\\s*:\\s*(?<value>-?\\d+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public VoiceCommandKind Task { get; private set; }
        public string InitialStage { get; private set; }
        public int OrderNumber { get; private set; }
        public string SourceText { get; private set; }

        private VoiceTaskPlan(
            VoiceCommandKind task,
            string initialStage,
            int orderNumber,
            string sourceText)
        {
            Task = task;
            InitialStage = initialStage;
            OrderNumber = orderNumber;
            SourceText = sourceText;
        }

        /// <summary>
        /// Qwen chat 응답 content에서 작업 계획을 파싱하고 FSM 진입 계약을 검증한다.
        /// 코드 펜스는 허용하지만, 필수 필드가 없거나 작업·단계가 불일치하면 거부한다.
        /// </summary>
        public static bool TryParse(
            string responseText,
            string sourceText,
            out VoiceTaskPlan plan,
            out string error)
        {
            plan = null;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(responseText))
            {
                error = "VLM 작업 계획 응답이 비어 있습니다.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(sourceText))
            {
                error = "원본 STT 텍스트가 비어 있습니다.";
                return false;
            }

            string json = RemoveCodeFence(responseText);
            if (!TryReadString(json, "task", out string rawTask))
            {
                error = "VLM 작업 계획에 task가 없습니다.";
                return false;
            }

            if (!TryMapTask(rawTask, out VoiceCommandKind task))
            {
                error = $"지원하지 않는 VLM 작업입니다: {rawTask}";
                return false;
            }

            string initialStage = string.Empty;
            if (TryReadString(json, "initialStage", out string rawStage))
            {
                initialStage = NormalizeStage(rawStage);
            }

            int orderNumber = -1;
            if (TryReadInteger(json, "orderNumber", out int parsedOrderNumber))
            {
                orderNumber = parsedOrderNumber;
            }

            if (!ValidateTaskContract(task, initialStage, orderNumber, out error))
            {
                return false;
            }

            plan = new VoiceTaskPlan(
                task,
                initialStage,
                orderNumber,
                sourceText.Trim());
            return true;
        }

        private static bool ValidateTaskContract(
            VoiceCommandKind task,
            string initialStage,
            int orderNumber,
            out string error)
        {
            error = string.Empty;
            if (orderNumber != -1 && (orderNumber < 1 || orderNumber > 15))
            {
                error = $"주문 번호가 허용 범위를 벗어났습니다: {orderNumber}";
                return false;
            }

            switch (task)
            {
                case VoiceCommandKind.Serve:
                    if (initialStage != FirstPersonFSMTaskStateMachine.SERVE_PICKUP_SERVING_TRAY)
                    {
                        error = "서빙 명령의 초기 FSM 단계는 PICKUP_SERVING_TRAY여야 합니다.";
                        return false;
                    }
                    return true;

                case VoiceCommandKind.CollectAndReturnTray:
                    if (initialStage != FirstPersonFSMTaskStateMachine.COLLECT_SEARCH_EMPTY_TRAY)
                    {
                        error = "수거 명령의 초기 FSM 단계는 SEARCH_EMPTY_TRAY여야 합니다.";
                        return false;
                    }
                    return true;

                case VoiceCommandKind.None:
                case VoiceCommandKind.Cancel:
                case VoiceCommandKind.Status:
                case VoiceCommandKind.MoveToServingMat:
                case VoiceCommandKind.ComeToPlayer:
                case VoiceCommandKind.Clean:
                    if (!string.IsNullOrEmpty(initialStage) && initialStage != "NONE")
                    {
                        error = "보조 음성 명령에는 FSM 초기 단계가 없어야 합니다.";
                        return false;
                    }
                    return true;

                default:
                    error = $"처리할 수 없는 음성 작업입니다: {task}";
                    return false;
            }
        }

        private static bool TryMapTask(string rawTask, out VoiceCommandKind task)
        {
            string normalized = (rawTask ?? string.Empty).Trim().ToLowerInvariant();
            switch (normalized)
            {
                case "none":
                    task = VoiceCommandKind.None;
                    return true;
                case "serve":
                    task = VoiceCommandKind.Serve;
                    return true;
                case "collect":
                case "collect_and_return_tray":
                    task = VoiceCommandKind.CollectAndReturnTray;
                    return true;
                case "cancel":
                    task = VoiceCommandKind.Cancel;
                    return true;
                case "status":
                    task = VoiceCommandKind.Status;
                    return true;
                case "move_to_serving_mat":
                    task = VoiceCommandKind.MoveToServingMat;
                    return true;
                case "come_to_player":
                    task = VoiceCommandKind.ComeToPlayer;
                    return true;
                case "clean":
                    task = VoiceCommandKind.Clean;
                    return true;
                default:
                    task = VoiceCommandKind.None;
                    return false;
            }
        }

        private static bool TryReadString(string json, string fieldName, out string value)
        {
            foreach (Match match in STRING_FIELD_PATTERN.Matches(json))
            {
                if (!string.Equals(
                    match.Groups["field"].Value,
                    fieldName,
                    StringComparison.Ordinal))
                {
                    continue;
                }

                value = Regex.Unescape(match.Groups["value"].Value);
                return true;
            }

            value = string.Empty;
            return false;
        }

        private static bool TryReadInteger(string json, string fieldName, out int value)
        {
            foreach (Match match in INTEGER_FIELD_PATTERN.Matches(json))
            {
                if (!string.Equals(
                    match.Groups["field"].Value,
                    fieldName,
                    StringComparison.Ordinal))
                {
                    continue;
                }

                if (int.TryParse(match.Groups["value"].Value, out value))
                {
                    return true;
                }
            }

            value = -1;
            return false;
        }

        private static string NormalizeStage(string value)
        {
            string normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
            return normalized == "NONE" ? "NONE" : normalized;
        }

        private static string RemoveCodeFence(string value)
        {
            string trimmed = value.Trim();
            if (!trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                return trimmed;
            }

            int firstLineEnd = trimmed.IndexOf('\n');
            int lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (firstLineEnd < 0 || lastFence <= firstLineEnd)
            {
                return trimmed;
            }

            return trimmed.Substring(firstLineEnd + 1, lastFence - firstLineEnd - 1).Trim();
        }
    }
}
