using AI.Teleop.Core;
using System;
using UnityEngine;

namespace Scripts.VLA
{
    /// <summary>
    /// 기존 VlaInferenceClient를 변경하지 않고 X-VLA-FSM 작업 문자열을 공급한다.
    /// 실제 VLM 또는 녹화용 oracle은 공개 전이 메서드만 호출하며, Unity 내부 정답
    /// 좌표나 오브젝트 ID는 모델 지시문에 포함하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VlaInferenceClient))]
    public sealed class VlaInferenceFSMInstructionBridge : MonoBehaviour
    {
        public enum InitialTask
        {
            None = 0,
            Serve = 1,
            CollectAndReturnTray = 2,
        }

        [Header("기존 X-VLA 클라이언트")]
        [SerializeField] private VlaInferenceClient _client;
        [SerializeField] private string _fsmServerUrl =
            "ws://127.0.0.1:8766/infer";

        [Header("FSM 시작 작업")]
        [SerializeField] private InitialTask _initialTask = InitialTask.Serve;
        [SerializeField] private string _serveInstruction = "serve customer 1";
        [SerializeField] private string _collectInstruction =
            "collect and return the tray";

        private readonly FirstPersonFSMTaskStateMachine _fsm =
            new FirstPersonFSMTaskStateMachine();
        private string _baseInstruction = string.Empty;

        public FirstPersonFSMTaskStateMachine.TaskKind CurrentTask =>
            _fsm.CurrentTask;
        public string CurrentStage => _fsm.CurrentStage;
        public string VlmResult => _fsm.VlmResult;
        public string ModelInstruction => string.IsNullOrWhiteSpace(_baseInstruction) ||
            string.IsNullOrWhiteSpace(_fsm.CurrentStage)
            ? string.Empty
            : _fsm.BuildModelInstruction(_baseInstruction);

        private void Awake()
        {
            if (_client == null)
            {
                _client = GetComponent<VlaInferenceClient>();
            }
            if (_client == null)
            {
                Debug.LogError(
                    "[VlaInferenceFSMInstructionBridge] VlaInferenceClient가 없습니다.",
                    this);
                enabled = false;
                return;
            }
            if (!_client.TrySetServerUrl(_fsmServerUrl))
            {
                Debug.LogError(
                    $"[VlaInferenceFSMInstructionBridge] FSM 서버 주소를 적용하지 못했습니다: {_fsmServerUrl}",
                    this);
                enabled = false;
                return;
            }

            switch (_initialTask)
            {
                case InitialTask.Serve:
                    BeginServe(_serveInstruction);
                    break;
                case InitialTask.CollectAndReturnTray:
                    BeginCollectAndReturnTray(_collectInstruction);
                    break;
            }
        }

        public bool BeginServe(string normalizedInstruction)
        {
            if (!TrySetBaseInstruction(normalizedInstruction))
            {
                return false;
            }
            _fsm.BeginServe();
            return SyncInstruction();
        }

        public bool BeginCollectAndReturnTray(string normalizedInstruction)
        {
            if (!TrySetBaseInstruction(normalizedInstruction))
            {
                return false;
            }
            _fsm.BeginCollectAndReturnTray();
            return SyncInstruction();
        }

        public void NotifyServingTrayAcquired()
        {
            _fsm.NotifyServingTrayAcquired();
            SyncInstructionOrThrow();
        }

        public void NotifyCustomerCheckStarted(bool isRecheck = false)
        {
            _fsm.NotifyCustomerCheckStarted(isRecheck);
            SyncInstructionOrThrow();
        }

        /// <summary>
        /// VLM 요청 중에는 SEARCH 지시문을 유지하고, 응답이 도착했을 때만 내부 CHECK와
        /// 결과 적용을 한 번에 수행해 중간 CHECK 지시문이 VLA로 노출되지 않게 한다.
        /// </summary>
        public void ApplyCustomerCheckResult(string result, bool isRecheck = false)
        {
            _fsm.NotifyCustomerCheckStarted(isRecheck);
            _fsm.ApplyVlmResult(result);
            SyncInstructionOrThrow();
        }

        /// <summary>
        /// FSM 내부 확인 전이는 유지하되 APPROACH_CUSTOMER 지시문만 한 번 동기화한다.
        /// TARGET_CONFIRMED 중간 청크가 0.35초 뒤 폐기되는 이중 재계획을 방지한다.
        /// </summary>
        public void ApplyCustomerConfirmedAndBeginApproach(bool isRecheck = false)
        {
            string stage = _fsm.CurrentStage;
            if (stage == FirstPersonFSMTaskStateMachine.SERVE_SEARCH_CUSTOMER)
            {
                _fsm.NotifyCustomerCheckStarted(isRecheck);
            }
            _fsm.ApplyVlmResult(FirstPersonFSMTaskStateMachine.RESULT_CONFIRMED);
            _fsm.NotifyCustomerApproachStarted();
            SyncInstructionOrThrow();
        }

        public void NotifyCustomerApproachStarted()
        {
            _fsm.NotifyCustomerApproachStarted();
            SyncInstructionOrThrow();
        }

        public void NotifyCustomerLost()
        {
            _fsm.NotifyCustomerLost();
            SyncInstructionOrThrow();
        }

        public void NotifyServeInteractionStarted()
        {
            _fsm.NotifyServeInteractionStarted();
            SyncInstructionOrThrow();
        }

        public void NotifyEmptyTrayCheckStarted(bool isRecheck = false)
        {
            _fsm.NotifyEmptyTrayCheckStarted(isRecheck);
            SyncInstructionOrThrow();
        }

        public void ApplyEmptyTrayCheckResult(string result, bool isRecheck = false)
        {
            _fsm.NotifyEmptyTrayCheckStarted(isRecheck);
            _fsm.ApplyVlmResult(result);
            SyncInstructionOrThrow();
        }

        public void NotifyEmptyTrayPickedUp()
        {
            _fsm.NotifyEmptyTrayPickedUp();
            SyncInstructionOrThrow();
        }

        public void NotifyTrayStationCheckStarted(bool isRecheck = false)
        {
            _fsm.NotifyTrayStationCheckStarted(isRecheck);
            SyncInstructionOrThrow();
        }

        public void ApplyTrayStationCheckResult(string result, bool isRecheck = false)
        {
            _fsm.NotifyTrayStationCheckStarted(isRecheck);
            _fsm.ApplyVlmResult(result);
            SyncInstructionOrThrow();
        }

        public void NotifyReturnTrayInteractionStarted()
        {
            _fsm.NotifyReturnTrayInteractionStarted();
            SyncInstructionOrThrow();
        }

        public void ApplyVlmResult(string result)
        {
            _fsm.ApplyVlmResult(result);
            SyncInstructionOrThrow();
        }

        public void NotifyDone()
        {
            _fsm.NotifyDone();
            SyncInstructionOrThrow();
        }

        private bool TrySetBaseInstruction(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                Debug.LogWarning(
                    "[VlaInferenceFSMInstructionBridge] 빈 기본 지시문은 거부합니다.",
                    this);
                return false;
            }
            _baseInstruction = value.Trim();
            return true;
        }

        private bool SyncInstruction()
        {
            if (_client == null || string.IsNullOrWhiteSpace(_baseInstruction))
            {
                return false;
            }
            return _client.TrySetInstruction(
                _fsm.BuildModelInstruction(_baseInstruction));
        }

        private void SyncInstructionOrThrow()
        {
            if (!SyncInstruction())
            {
                throw new InvalidOperationException(
                    "X-VLA-FSM 지시문을 추론 클라이언트에 전달하지 못했습니다.");
            }
        }
    }
}
