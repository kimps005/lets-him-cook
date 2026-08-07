using AI.Teleop.Core;
using Scripts;
using Scripts.VLA;
using System.Reflection;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// FSM_TEST 전용 interact 안전 게이트.
    /// 서빙 트레이 획득 단계에서는 화면 중앙 조준 후보가 주문 태그를 가진 ServingTray일 때만
    /// VlaInferenceClient의 interact 상승 에지를 통과시킨다.
    /// 공용 VLA 클라이언트의 동작은 변경하지 않는다.
    /// </summary>
    // VLA의 Update/ApplyTick보다 먼저 이전 interact 상태를 잠가야 같은 프레임의
    // 잘못된 rising edge를 차단할 수 있다.
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class FSMTestInteractGate : MonoBehaviour
    {
        private static readonly FieldInfo PreviousInteractField =
            typeof(VlaInferenceClient).GetField(
                "_prevInteractFiring",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo PickupCandidateField =
            typeof(AI_Movement).GetField(
                "_firstPersonPickupCandidate",
                BindingFlags.Instance | BindingFlags.NonPublic);

        private VlaInferenceClient _policy;
        private VlaInferenceFSMInstructionBridge _bridge;
        private AI_Movement _movement;
        private bool _gateWasClosed;
        private bool _blockedHigh;
        private int _blockedRisingEdges;

        public int BlockedRisingEdges => _blockedRisingEdges;

        public void Configure(
            VlaInferenceClient policy,
            VlaInferenceFSMInstructionBridge bridge,
            AI_Movement movement)
        {
            _policy = policy;
            _bridge = bridge;
            _movement = movement;

            if (PreviousInteractField == null || PickupCandidateField == null)
            {
                Debug.LogError(
                    "[FSM_TEST] interact 게이트가 필요한 private 필드를 찾지 못했습니다.",
                    this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (_policy == null || _bridge == null || _movement == null)
            {
                return;
            }

            if (_bridge.CurrentTask ==
                FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray)
            {
                // 수거 중 원시 interact는 잠그고, 근접정렬기가 정확한 목표에
                // TryInteract/ReturnTray를 직접 실행한다.
                PreviousInteractField.SetValue(_policy, true);
                _gateWasClosed = true;
                _blockedHigh = true;
                return;
            }

            if (_bridge.CurrentStage !=
                FirstPersonFSMTaskStateMachine.SERVE_ACQUIRE_TRAY)
            {
                _gateWasClosed = false;
                _blockedHigh = false;
                return;
            }

            bool allow = TryGetAimedReadyTray(out ServingTray aimedTray);
            bool modelFiring = (bool)PreviousInteractField.GetValue(_policy);

            if (!allow)
            {
                if (modelFiring && !_blockedHigh)
                {
                    _blockedRisingEdges++;
                    Debug.Log(
                        $"[FSM_TEST][InteractGate] 먼 거리/비조준 interact 차단 " +
                        $"#{_blockedRisingEdges}",
                        this);
                }

                // 다음 틱도 high이면 상승 에지가 되지 않도록 잠근다.
                PreviousInteractField.SetValue(_policy, true);
                _gateWasClosed = true;
                _blockedHigh = modelFiring;
                return;
            }

            if (_gateWasClosed)
            {
                // 조준 가능한 준비 트레이에 들어온 첫 틱만 상승 에지를 다시 허용한다.
                PreviousInteractField.SetValue(_policy, false);
                float distance = HorizontalDistance(
                    _movement.transform.position,
                    aimedTray.transform.position);
                Debug.Log(
                    $"[FSM_TEST][InteractGate] 트레이 조준 확인, interact 허용: " +
                    $"{aimedTray.name}, 거리={distance:F2}m",
                    this);
            }

            _gateWasClosed = false;
            _blockedHigh = false;
        }

        private bool TryGetAimedReadyTray(out ServingTray tray)
        {
            tray = null;
            if (_movement.IsHoldingItem)
            {
                return false;
            }

            _movement.RefreshFirstPersonPickupCandidate();
            PickupableItem candidate =
                PickupCandidateField.GetValue(_movement) as PickupableItem;
            if (candidate == null)
            {
                return false;
            }

            tray = candidate.GetComponent<ServingTray>();
            if (tray == null)
            {
                return false;
            }

            TrayOrderTag orderTag = candidate.GetComponent<TrayOrderTag>();
            return orderTag != null && orderTag.Number > 0;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
