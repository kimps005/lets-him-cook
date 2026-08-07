using Scripts;
using Scripts.Camera;
using Scripts.VLA;
using System.Reflection;
using UnityEngine;

namespace FSMTest
{
    /// <summary>
    /// FSM_TEST 전용 읽기 전용 픽업 진단기.
    /// VLA interact 직후 실제 중앙 레이 대상과 AI_Movement의 픽업 후보를 기록한다.
    /// </summary>
    [DefaultExecutionOrder(11000)]
    [DisallowMultipleComponent]
    public sealed class FSMTestPickupProbe : MonoBehaviour
    {
        private VlaInferenceClient _policy;
        private AI_Movement _movement;
        private Camera _camera;
        private AICameraRig _cameraRig;
        private int _seenFires;
        private float _nextViewLogTime;
        private FieldInfo _activeChunkField;
        private FieldInfo _activeCursorField;
        private object _observedChunk;
        private int _observedStartCursor;
        private int _observedEndCursor;

        public void Configure(
            VlaInferenceClient policy,
            AI_Movement movement,
            Camera observationCamera)
        {
            _policy = policy;
            _movement = movement;
            _camera = observationCamera;
            _cameraRig = observationCamera != null
                ? observationCamera.GetComponent<AICameraRig>()
                : null;
            _seenFires = policy != null ? policy.InteractFireCount : 0;
            _nextViewLogTime = Time.time;
            _activeChunkField = typeof(VlaInferenceClient).GetField(
                "_activeChunk",
                BindingFlags.Instance | BindingFlags.NonPublic);
            _activeCursorField = typeof(VlaInferenceClient).GetField(
                "_activeCursor",
                BindingFlags.Instance | BindingFlags.NonPublic);
            _observedChunk = null;
            _observedStartCursor = 0;
            _observedEndCursor = 0;
        }

        private void LateUpdate()
        {
            if (_policy == null || _movement == null || _camera == null)
            {
                return;
            }

            ObserveActionChunk();
            LogViewPeriodically();

            int fires = _policy.InteractFireCount;
            if (fires < _seenFires)
            {
                // 새 롤아웃에서 정책 카운터가 0으로 초기화되는 경우를 허용한다.
                _seenFires = fires;
            }
            if (fires <= _seenFires)
            {
                return;
            }
            _seenFires = fires;

            _movement.RefreshFirstPersonPickupCandidate();
            PickupableItem candidate = _movement.CurrentFirstPersonPickupCandidate;
            PickupableItem held = _movement.IsHoldingItem ? _movement.HeldItem : null;

            Ray ray = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            string hitName = "none";
            string hitPickupable = "none";
            float hitDistance = -1f;
            if (Physics.Raycast(
                ray,
                out RaycastHit hit,
                8f,
                ~0,
                QueryTriggerInteraction.Ignore))
            {
                hitName = hit.collider.name;
                hitDistance = hit.distance;
                PickupableItem hitItem = hit.collider.GetComponentInParent<PickupableItem>();
                hitPickupable = hitItem != null ? hitItem.name : "none";
            }

            ServingTray nearestReadyTray = null;
            float nearestHorizontal = float.PositiveInfinity;
            ServingTray[] trays = FindObjectsByType<ServingTray>(FindObjectsSortMode.None);
            for (int index = 0; index < trays.Length; index++)
            {
                ServingTray tray = trays[index];
                TrayOrderTag tag = tray != null ? tray.GetComponent<TrayOrderTag>() : null;
                if (tray == null || tag == null || tag.Number <= 0)
                {
                    continue;
                }

                float distance = HorizontalDistance(
                    _movement.transform.position,
                    tray.transform.position);
                if (distance < nearestHorizontal)
                {
                    nearestHorizontal = distance;
                    nearestReadyTray = tray;
                }
            }

            float aimAngle = -1f;
            if (nearestReadyTray != null)
            {
                Renderer renderer = nearestReadyTray.GetComponentInChildren<Renderer>();
                Vector3 targetPoint = renderer != null
                    ? renderer.bounds.center
                    : nearestReadyTray.transform.position;
                aimAngle = Vector3.Angle(
                    _camera.transform.forward,
                    targetPoint - _camera.transform.position);
            }

            Debug.Log(
                $"[FSM_TEST][PickupProbe] fire={fires} " +
                $"held={(held != null ? held.name : "none")} " +
                $"candidate={(candidate != null ? candidate.name : "none")} " +
                $"rayHit={hitName} rayPickupable={hitPickupable} " +
                $"rayDistance={hitDistance:F2}m " +
                $"nearestReadyTray={(nearestReadyTray != null ? nearestReadyTray.name : "none")} " +
                $"trayDistance={(float.IsInfinity(nearestHorizontal) ? -1f : nearestHorizontal):F2}m " +
                $"aimAngle={aimAngle:F1}deg",
                this);
        }

        private void ObserveActionChunk()
        {
            if (_activeChunkField == null || _activeCursorField == null)
            {
                return;
            }

            object activeChunk = _activeChunkField.GetValue(_policy);
            int cursor = (int)_activeCursorField.GetValue(_policy);
            if (ReferenceEquals(activeChunk, _observedChunk))
            {
                _observedEndCursor = Mathf.Max(_observedEndCursor, cursor);
                return;
            }

            if (_observedChunk != null)
            {
                LogChunkExecution(_observedChunk, _observedStartCursor, _observedEndCursor);
            }

            _observedChunk = activeChunk;
            _observedStartCursor = activeChunk != null ? Mathf.Max(0, cursor - 1) : 0;
            _observedEndCursor = cursor;
        }

        private void LogChunkExecution(object chunk, int startCursor, int endCursor)
        {
            System.Type type = chunk.GetType();
            FieldInfo actionsField = type.GetField("actions_flat");
            FieldInfo lengthField = type.GetField("chunk_len");
            FieldInfo obsField = type.GetField("obs_id");
            if (actionsField == null || lengthField == null || obsField == null)
            {
                return;
            }

            float[] actions = actionsField.GetValue(chunk) as float[];
            int length = (int)lengthField.GetValue(chunk);
            int obsId = (int)obsField.GetValue(chunk);
            if (actions == null || actions.Length < length * 5)
            {
                return;
            }

            int executedEnd = Mathf.Clamp(endCursor, startCursor, length);
            float skippedMax = MaxChannel(actions, 4, 0, startCursor);
            float executedMax = MaxChannel(actions, 4, startCursor, executedEnd);
            float discardedMax = MaxChannel(actions, 4, executedEnd, length);
            float executedPitchMean = MeanChannel(actions, 3, startCursor, executedEnd);
            int fullArgMax = ArgMaxChannel(actions, 4, 0, length);

            Debug.Log(
                $"[FSM_TEST][ChunkProbe] obs={obsId} skip={startCursor} " +
                $"executed=[{startCursor},{executedEnd}) " +
                $"interact skippedMax={skippedMax:F3} executedMax={executedMax:F3} " +
                $"discardedMax={discardedMax:F3} fullArgMax={fullArgMax} " +
                $"executedPitchMean={executedPitchMean:F3}",
                this);
        }

        private void LogViewPeriodically()
        {
            if (Time.time < _nextViewLogTime)
            {
                return;
            }
            _nextViewLogTime = Time.time + 2f;

            _movement.RefreshFirstPersonPickupCandidate();
            Ray ray = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            string hitName = "none";
            if (Physics.Raycast(ray, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                hitName = hit.collider.name;
            }

            Debug.Log(
                $"[FSM_TEST][ViewProbe] pitch={(_cameraRig != null ? _cameraRig.PitchDegrees : 0f):F1} " +
                $"rayHit={hitName} " +
                $"candidate={(_movement.CurrentFirstPersonPickupCandidate != null ? _movement.CurrentFirstPersonPickupCandidate.name : "none")} " +
                $"fires={_policy.InteractFireCount}",
                this);
        }

        private static float MaxChannel(float[] actions, int channel, int start, int end)
        {
            if (end <= start)
            {
                return -1f;
            }
            float maximum = float.NegativeInfinity;
            for (int index = start; index < end; index++)
            {
                maximum = Mathf.Max(maximum, actions[index * 5 + channel]);
            }
            return maximum;
        }

        private static float MeanChannel(float[] actions, int channel, int start, int end)
        {
            if (end <= start)
            {
                return 0f;
            }
            float sum = 0f;
            for (int index = start; index < end; index++)
            {
                sum += actions[index * 5 + channel];
            }
            return sum / (end - start);
        }

        private static int ArgMaxChannel(float[] actions, int channel, int start, int end)
        {
            int bestIndex = -1;
            float bestValue = float.NegativeInfinity;
            for (int index = start; index < end; index++)
            {
                float value = actions[index * 5 + channel];
                if (value > bestValue)
                {
                    bestValue = value;
                    bestIndex = index;
                }
            }
            return bestIndex;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
