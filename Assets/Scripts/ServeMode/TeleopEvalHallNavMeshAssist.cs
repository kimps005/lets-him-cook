using System;
using System.Collections;
using AI.Teleop.Core;
using Gameplay;
using Scripts.Camera;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 평가 러너의 배식대 접근 구간만 담당하는 홀 전용 NavMesh 보조기입니다.
    /// NavMeshAgent 대신 경로 계산 결과를 AI_Movement 공개 API로 전달합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopEvalHallNavMeshAssist : MonoBehaviour
    {
        private const int HALL_AREA_MASK = 1 << 0;
        private const float HALL_MARGIN_METERS = 3f;
        private const float REPATH_INTERVAL_SECONDS = 0.4f;
        private const float ARRIVE_RADIUS_METERS = 0.35f;
        private const float NAVIGATION_TIMEOUT_SECONDS = 25f;
        private const string SERVING_MAT_NAME = "ServingMat";

        private AI_Movement _movement;
        private Transform _rig;
        private AICameraRig _cameraRig;
        private NavMeshSurface _surface;
        private NavMeshPath _path;

        /// <summary>현재 서빙 트레이 목표 위치를 한 번 조회해 픽업 제약에 전달한다.</summary>
        public bool TryGetServingTrayTargetPosition(out Vector3 position)
        {
            ServingMat servingMat = FindFirstObjectByType<ServingMat>();
            ServingTray tray = servingMat != null ? servingMat.CurrentTray : null;
            position = tray != null ? tray.transform.position : Vector3.zero;
            return tray != null;
        }

        /// <summary>평가 러너가 사용하는 리그와 이동기를 연결합니다.</summary>
        public void Configure(AI_Movement movement, Transform rig, AICameraRig cameraRig = null)
        {
            _movement = movement;
            _rig = rig;
            _cameraRig = cameraRig;
            _path ??= new NavMeshPath();
        }

        /// <summary>
        /// 현재 위치에서 배식대 기준 지정 거리의 홀 스테이징 포인트까지 이동합니다.
        /// 도착하면 이후 VLM/VLA가 관측과 픽업을 이어받습니다.
        /// </summary>
        public IEnumerator NavigateToServingMatApproach(float approachDistanceMeters, Action<bool> onDone)
        {
            if (!TryResolveServingMat(out Vector3 servingMatPosition) || _movement == null || _rig == null)
            {
                Debug.LogWarning("[EvalNavMesh] 배식대 접근 준비 실패 — ServingMat/AI_Movement/리그를 확인하십시오.", this);
                onDone?.Invoke(false);
                yield break;
            }

            EnsureHallNavMeshBaked();
            if (_surface == null)
            {
                onDone?.Invoke(false);
                yield break;
            }

            Vector3 away = _rig.position - servingMatPosition;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f)
            {
                away = Vector3.back;
            }

            Vector3 candidate = servingMatPosition + away.normalized * approachDistanceMeters;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit goalHit, 2f, HALL_AREA_MASK))
            {
                Debug.LogWarning(
                    $"[EvalNavMesh] 배식대 {approachDistanceMeters:F1}m 스테이징 포인트를 홀 NavMesh에서 찾지 못했습니다 — candidate={candidate:F2}",
                    this);
                onDone?.Invoke(false);
                yield break;
            }

            Vector3 goal = goalHit.position;
            float started = Time.unscaledTime;
            float lastRepath = float.NegativeInfinity;
            int cornerIndex = 1;

            while (HorizontalDistance(_rig.position, goal) > ARRIVE_RADIUS_METERS)
            {
                if (Time.unscaledTime - started > NAVIGATION_TIMEOUT_SECONDS)
                {
                    StopMovement();
                    Debug.LogWarning($"[EvalNavMesh] 배식대 접근 타임아웃 — goal={goal:F2}", this);
                    onDone?.Invoke(false);
                    yield break;
                }

                if (Time.unscaledTime - lastRepath > REPATH_INTERVAL_SECONDS)
                {
                    lastRepath = Time.unscaledTime;
                    if (!NavMesh.SamplePosition(_rig.position, out NavMeshHit fromHit, 2f, HALL_AREA_MASK) ||
                        !NavMesh.CalculatePath(fromHit.position, goal, HALL_AREA_MASK, _path) ||
                        _path.status == NavMeshPathStatus.PathInvalid || _path.corners.Length < 2)
                    {
                        StopMovement();
                        Debug.LogWarning($"[EvalNavMesh] 홀 NavMesh 경로 계산 실패 — from={_rig.position:F2}, goal={goal:F2}", this);
                        onDone?.Invoke(false);
                        yield break;
                    }

                    cornerIndex = 1;
                }

                Vector3 corner = _path.corners[Mathf.Min(cornerIndex, _path.corners.Length - 1)];
                if (cornerIndex < _path.corners.Length - 1 && HorizontalDistance(_rig.position, corner) < 0.4f)
                {
                    cornerIndex++;
                    corner = _path.corners[cornerIndex];
                }

                Vector3 toCorner = corner - _rig.position;
                toCorner.y = 0f;
                float yawError = Vector3.SignedAngle(_rig.forward, toCorner, Vector3.up);
                float maxTurn = 180f * Time.unscaledDeltaTime;
                _movement.RotateBy(Mathf.Clamp(yawError, -maxTurn, maxTurn));
                _movement.SetMoveInput(Mathf.Abs(yawError) < 60f ? Vector2.up : Vector2.zero);
                yield return null;
            }

            StopMovement();
            Debug.Log($"[EvalNavMesh] 홀 NavMesh 접근 완료 — 배식대까지 {HorizontalDistance(_rig.position, servingMatPosition):F2}m", this);
            onDone?.Invoke(true);
        }

        /// <summary>
        /// FSM이 주문 모니터 단계에 진입할 때 한 번만 호출하는 초기 시점 정렬입니다.
        /// 이후 카메라와 몸통 제어권은 VLA가 이어받습니다.
        /// </summary>
        public bool AlignOrderMonitorForFsm()
        {
            if (Scripts.MonitorOrderDisplay.Instance == null)
            {
                Debug.LogWarning("[EvalNavMesh] 주문 모니터를 찾지 못해 최종 방향 정렬을 건너뜁니다.", this);
                return false;
            }

            Transform monitorTarget = Scripts.MonitorOrderDisplay.Instance.transform.Find("OrderNumberText");
            Vector3 monitorPosition = monitorTarget != null
                ? monitorTarget.position
                : Scripts.MonitorOrderDisplay.Instance.transform.position;
            if (!AlignCameraToTarget(monitorPosition, "주문 모니터"))
            {
                return false;
            }

            Debug.Log("[EvalNavMesh] FSM 주문 모니터 초기 중앙 정렬 1회 완료 — 이후 제어권은 VLA", this);
            return true;
        }

        /// <summary>
        /// FSM이 트레이 픽업 단계에 진입할 때 현재 배식대 트레이를 한 번만 화면 중앙에 배치합니다.
        /// 이후 트레이 접근과 interact는 VLA가 수행합니다.
        /// </summary>
        public bool AlignServingTrayForFsm()
        {
            ServingMat servingMat = FindFirstObjectByType<ServingMat>();
            ServingTray tray = servingMat != null ? servingMat.CurrentTray : null;
            if (tray == null)
            {
                Debug.LogWarning("[EvalNavMesh] 배식대 위 현재 트레이를 찾지 못해 초기 트레이 정렬을 건너뜁니다.", this);
                return false;
            }

            if (!AlignCameraToTarget(tray.transform.position, "서빙 트레이"))
            {
                return false;
            }

            Debug.Log("[EvalNavMesh] FSM 서빙 트레이 초기 중앙 정렬 1회 완료 — 이후 제어권은 VLA", this);
            return true;
        }

        private bool AlignCameraToTarget(Vector3 targetPosition, string targetLabel)
        {
            Transform movementTransform = _movement != null ? _movement.transform : _rig;
            Vector3 toTarget = targetPosition - movementTransform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f)
            {
                return false;
            }

            float yawError = Vector3.SignedAngle(movementTransform.forward, toTarget, Vector3.up);
            _movement.RotateBy(yawError);
            Debug.Log(
                $"[EvalNavMesh] {targetLabel} 방향 정렬 완료 — yaw={yawError:F1}도, " +
                $"수평오차={Vector3.Angle(movementTransform.forward, toTarget):F1}도", this);

            if (_cameraRig != null)
            {
                Vector3 cameraDelta = targetPosition - _cameraRig.transform.position;
                float horizontalDistance = new Vector2(cameraDelta.x, cameraDelta.z).magnitude;
                float desiredPitch = Mathf.Atan2(
                    cameraDelta.y,
                    Mathf.Max(0.01f, horizontalDistance)) * Mathf.Rad2Deg;
                _cameraRig.ExternalPitchControl = true;
                _cameraRig.ApplyPitchDelta(desiredPitch - _cameraRig.PitchDegrees);
                Debug.Log(
                    $"[EvalNavMesh] {targetLabel} pitch 정렬 완료 — 목표={desiredPitch:F1}도, " +
                    $"현재={_cameraRig.PitchDegrees:F1}도", this);
            }

            return true;
        }

        private void EnsureHallNavMeshBaked()
        {
            if (_surface != null)
            {
                return;
            }

            Seat[] seats = FindObjectsByType<Seat>(FindObjectsSortMode.None);
            if (seats.Length == 0)
            {
                Debug.LogWarning("[EvalNavMesh] 홀 테이블 좌석을 찾지 못해 NavMesh를 만들 수 없습니다.", this);
                return;
            }

            Bounds hall = new Bounds(seats[0].transform.position, Vector3.zero);
            for (int i = 1; i < seats.Length; i++)
            {
                hall.Encapsulate(seats[i].transform.position);
            }

            hall.Expand(new Vector3(HALL_MARGIN_METERS * 2f, 1f, HALL_MARGIN_METERS * 2f));
            GameObject surfaceObject = new GameObject("TeleopEvalHallNavMeshSurface");
            surfaceObject.transform.position = new Vector3(hall.center.x, _rig.position.y, hall.center.z);
            _surface = surfaceObject.AddComponent<NavMeshSurface>();
            _surface.collectObjects = CollectObjects.Volume;
            _surface.center = Vector3.zero;
            _surface.size = hall.size;
            _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            _surface.BuildNavMesh();

            Debug.Log($"[EvalNavMesh] 테이블 홀 전용 NavMesh 베이크 완료 — x[{hall.min.x:F1}..{hall.max.x:F1}] z[{hall.min.z:F1}..{hall.max.z:F1}]", this);
        }

        private static bool TryResolveServingMat(out Vector3 position)
        {
            GameObject servingMat = GameObject.Find(SERVING_MAT_NAME);
            position = servingMat != null ? servingMat.transform.position : Vector3.zero;
            return servingMat != null;
        }

        private void StopMovement()
        {
            _movement?.SetMoveInput(Vector2.zero);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
