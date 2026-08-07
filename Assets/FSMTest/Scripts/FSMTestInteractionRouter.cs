using AI.Teleop.Core;
using Scripts;
using Scripts.VLA;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// 기존 VlaInferenceClient의 빈 트레이 interact를 FSM_TEST에서만 본편 반납 API로 연결한다.
    /// 공용 클라이언트는 트레이를 항상 서빙 대상으로 처리하므로, 수거 학습과 같은 반납 분기는
    /// FSM의 RETURN_TRAY 단계에서 발생한 상승 에지에만 추가 적용한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FSMTestInteractionRouter : MonoBehaviour
    {
        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private AIActor _actor;
        private int _lastSeenInteractFires;

        public void Configure(
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            AI_Movement movement)
        {
            _policy = policy;
            _bridge = bridge;
            _actor = movement != null ? movement.GetComponent<AIActor>() : null;
            _lastSeenInteractFires = policy != null ? policy.InteractFireCount : 0;
        }

        private void LateUpdate()
        {
            if (_policy == null || _bridge == null || _actor == null)
            {
                return;
            }

            int fires = _policy.InteractFireCount;
            if (!_policy.IsRunning || fires <= _lastSeenInteractFires)
            {
                _lastSeenInteractFires = fires;
                return;
            }
            _lastSeenInteractFires = fires;

            if (_bridge.CurrentTask !=
                    FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray ||
                _bridge.CurrentStage !=
                    FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY)
            {
                return;
            }

            PickupableItem held = _actor.HeldItem;
            ServingTray emptyTray = held != null ? held.GetComponent<ServingTray>() : null;
            if (emptyTray == null || InteractionSystem.Instance == null)
            {
                return;
            }

            ActionResult result = InteractionSystem.Instance.ReturnTray(_actor);
            if (result.Success)
            {
                Debug.Log("[FSM_TEST] VLA interact를 빈 트레이 반납으로 처리했습니다.", this);
            }
        }
    }
}
