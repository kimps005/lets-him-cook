using System;

namespace AI.Teleop.Core
{
    /// <summary>
    /// Tracks the single observation request whose response may still become an action chunk.
    /// Instruction changes and timeouts invalidate the active observation id so late responses
    /// cannot overwrite a chunk produced for a newer FSM stage.
    /// </summary>
    public sealed class VlaObservationRequestGate
    {
        public int Generation { get; private set; }
        public int ActiveObservationId { get; private set; } = -1;
        public bool IsRequestInFlight => ActiveObservationId >= 0;

        public void Reset()
        {
            ActiveObservationId = -1;
        }

        public void InvalidateForInstructionChange()
        {
            Generation++;
            ActiveObservationId = -1;
        }

        public void BeginRequest(int observationId)
        {
            if (observationId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(observationId));
            }
            if (IsRequestInFlight)
            {
                throw new InvalidOperationException(
                    "An observation request is already in flight.");
            }
            ActiveObservationId = observationId;
        }

        public bool IsCurrent(int observationId)
        {
            return observationId >= 0 && observationId == ActiveObservationId;
        }

        public bool TryComplete(int observationId)
        {
            if (!IsCurrent(observationId))
            {
                return false;
            }
            ActiveObservationId = -1;
            return true;
        }

        public bool TryCancel(int observationId)
        {
            return TryComplete(observationId);
        }
    }

    public enum VlaFsmInteractionKind
    {
        Blocked = 0,
        Pickup = 1,
        Serve = 2,
        ReturnTray = 3,
    }

    /// <summary>Pure FSM-stage gate for VLA interact rising edges.</summary>
    public static class VlaFsmInteractionPolicy
    {
        public static VlaFsmInteractionKind Decide(
            FirstPersonFSMTaskStateMachine.TaskKind task,
            string stage,
            bool isHoldingItem,
            bool isHoldingServingTray,
            bool servingTrayHasFood)
        {
            if (task == FirstPersonFSMTaskStateMachine.TaskKind.Serve)
            {
                if (stage == FirstPersonFSMTaskStateMachine.SERVE_ACQUIRE_TRAY &&
                    !isHoldingItem)
                {
                    return VlaFsmInteractionKind.Pickup;
                }
                if (stage == FirstPersonFSMTaskStateMachine.SERVE_INTERACT &&
                    isHoldingServingTray && servingTrayHasFood)
                {
                    return VlaFsmInteractionKind.Serve;
                }
                return VlaFsmInteractionKind.Blocked;
            }

            if (task ==
                FirstPersonFSMTaskStateMachine.TaskKind.CollectAndReturnTray)
            {
                if (stage ==
                        FirstPersonFSMTaskStateMachine.COLLECT_APPROACH_EMPTY_TRAY &&
                    !isHoldingItem)
                {
                    return VlaFsmInteractionKind.Pickup;
                }
                if (stage == FirstPersonFSMTaskStateMachine.COLLECT_RETURN_TRAY &&
                    isHoldingServingTray && !servingTrayHasFood)
                {
                    return VlaFsmInteractionKind.ReturnTray;
                }
            }

            return VlaFsmInteractionKind.Blocked;
        }
    }
}
