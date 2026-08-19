using System;
using System.Collections;
using System.Collections.Generic;
using AI.Teleop.Core;
using Gameplay;
using Scripts.Camera;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 평가 러너의 배식대 접근과 고객 핸드오프 구간을 담당하는 홀 전용 NavMesh 보조기입니다.
    /// NavMeshAgent 대신 경로 계산 결과를 AI_Movement 공개 API로 전달합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopEvalHallNavMeshAssist : MonoBehaviour
    {
        private const int HALL_AREA_MASK = 1 << 0;
        // 현재 ServeMode 씬의 식당 홀만 포함하는 고정 직사각형이다.
        // 배선대·주방·식당 외부 바닥은 이 범위 밖에 있으므로 NavMesh 입력에서 제외된다.
        private const float HALL_MIN_X = 0.5f;
        private const float HALL_MAX_X = 29.5f;
        private const float HALL_MIN_Z = 0.5f;
        private const float HALL_MAX_Z = 13.8f;
        private const float CHAIR_FOOTPRINT_WIDTH_METERS = 1.1f;
        private const float CHAIR_FOOTPRINT_DEPTH_METERS = 0.93f;
        private const float TABLE_BLOCKER_MARGIN_METERS = 0.15f;
        private const float TABLE_BLOCKER_HEIGHT_METERS = 2.1f;
        private const float REPATH_INTERVAL_SECONDS = 0.4f;
        private const float ARRIVE_RADIUS_METERS = 0.35f;
        private const float NAVIGATION_TIMEOUT_SECONDS = 25f;
        private const float CUSTOMER_APPROACH_SAMPLE_RADIUS_METERS = 2f;
        private const string SERVING_MAT_NAME = "ServingMat";
        private const string HALL_FLOOR_PROXY_NAME = "TeleopEvalHallFloorProxy";
        private const string TABLE_BLOCKER_PREFIX = "TeleopEvalRectangularTableBlocker_";
        private static readonly float[] CUSTOMER_APPROACH_CANDIDATE_ANGLES =
        {
            45f, -45f, 90f, -90f, 135f, -135f, 180f
        };
        private static readonly string[] TABLE_NAMES =
        {
            "Table_01", "Table_02", "Table_03", "Table_04", "Table_05", "Table_06"
        };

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
            yield return NavigateToGoal(
                goal,
                $"배식대 {approachDistanceMeters:F1}m 스테이징 지점",
                onDone);
        }

        /// <summary>
        /// 타깃 손님 좌석의 배선대 방향 핸드오프 지점까지 홀 NavMesh로 이동합니다.
        /// 도착 후에는 VLA가 화면에서 배지를 확인하고 최종 접근·서빙을 수행합니다.
        /// </summary>
        /// <param name="customer">내비게이션 핸드오프 대상 손님.</param>
        /// <param name="handoffDistanceMeters">손님 기준 핸드오프 거리.</param>
        /// <param name="onDone">경로 성공 여부 콜백.</param>
        public IEnumerator NavigateToCustomerApproach(
            Customer customer,
            float handoffDistanceMeters,
            Action<bool> onDone)
        {
            if (customer == null || _movement == null || _rig == null)
            {
                Debug.LogWarning("[EvalNavMesh] 고객 접근 준비 실패 — 고객/AI_Movement/리그를 확인하십시오.", this);
                onDone?.Invoke(false);
                yield break;
            }

            EnsureHallNavMeshBaked();
            if (_surface == null || !TryResolveServingMat(out Vector3 servingMatPosition))
            {
                onDone?.Invoke(false);
                yield break;
            }

            // 고객 루트는 애니메이션으로 미세하게 움직일 수 있으므로, 앉은 좌석을 우선 기준으로 삼는다.
            // 좌석 정보가 없을 때만 현재 고객 위치를 사용해 비정상 스폰을 방어한다.
            Seat seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
            Vector3 customerReference = seat != null
                ? seat.transform.position
                : customer.transform.position;

            Vector3 towardServingMat = servingMatPosition - customerReference;
            towardServingMat.y = 0f;
            Vector3[] candidates = BuildCustomerApproachCandidates(
                customerReference,
                _rig.position,
                servingMatPosition,
                handoffDistanceMeters);
            if (candidates.Length == 0)
            {
                Debug.LogWarning(
                    $"[EvalNavMesh] 고객 '{customer.name}'의 {handoffDistanceMeters:F1}m 핸드오프 방향을 계산하지 못했습니다.",
                    this);
                onDone?.Invoke(false);
                yield break;
            }

            if (!NavMesh.SamplePosition(
                    _rig.position,
                    out NavMeshHit fromHit,
                    CUSTOMER_APPROACH_SAMPLE_RADIUS_METERS,
                    HALL_AREA_MASK))
            {
                Debug.LogWarning(
                    $"[EvalNavMesh] 고객 '{customer.name}' 접근 시작점을 홀 NavMesh에서 찾지 못했습니다 — from={_rig.position:F2}",
                    this);
                onDone?.Invoke(false);
                yield break;
            }

            float[] pathLengths = new float[candidates.Length];
            for (int i = 0; i < pathLengths.Length; i++)
            {
                pathLengths[i] = float.PositiveInfinity;
                if (!NavMesh.SamplePosition(
                        candidates[i],
                        out NavMeshHit candidateHit,
                        CUSTOMER_APPROACH_SAMPLE_RADIUS_METERS,
                        HALL_AREA_MASK) ||
                    !NavMesh.CalculatePath(fromHit.position, candidateHit.position, HALL_AREA_MASK, _path) ||
                    _path.status != NavMeshPathStatus.PathComplete ||
                    _path.corners.Length < 2)
                {
                    continue;
                }

                pathLengths[i] = CalculatePathLength(_path.corners);
            }

            int selectedCandidateIndex = SelectShortestCustomerApproachCandidate(pathLengths);
            Vector3 goal;
            string selectionLabel;
            if (selectedCandidateIndex >= 0 &&
                NavMesh.SamplePosition(
                    candidates[selectedCandidateIndex],
                    out NavMeshHit selectedHit,
                    CUSTOMER_APPROACH_SAMPLE_RADIUS_METERS,
                    HALL_AREA_MASK))
            {
                goal = selectedHit.position;
                selectionLabel = $"직원 기준 최단 후보 {selectedCandidateIndex + 1}/{candidates.Length}, " +
                                 $"경로={pathLengths[selectedCandidateIndex]:F2}m";
            }
            else
            {
                // 후보 경로가 모두 막힌 경우에도 기존 배식대 방향 접근을 유지해 평가 흐름을 보존한다.
                Vector3 fallbackDirection = towardServingMat.sqrMagnitude >= 0.001f
                    ? towardServingMat.normalized
                    : (_rig.position - customerReference).normalized;
                Vector3 fallbackCandidate = customerReference +
                                            fallbackDirection * Mathf.Max(0.1f, handoffDistanceMeters);
                if (!NavMesh.SamplePosition(
                        fallbackCandidate,
                        out NavMeshHit fallbackHit,
                        CUSTOMER_APPROACH_SAMPLE_RADIUS_METERS,
                        HALL_AREA_MASK))
                {
                    Debug.LogWarning(
                        $"[EvalNavMesh] 고객 '{customer.name}'의 {handoffDistanceMeters:F1}m 핸드오프 지점을 홀 NavMesh에서 찾지 못했습니다 — candidate={fallbackCandidate:F2}",
                        this);
                    onDone?.Invoke(false);
                    yield break;
                }

                goal = fallbackHit.position;
                selectionLabel = "기존 배식대 방향 폴백";
            }

            Debug.Log(
                $"[EvalNavMesh] 고객 핸드오프 이동 시작 — target={customer.name}, " +
                $"distance={handoffDistanceMeters:F1}m, selection={selectionLabel}, goal={goal:F2}",
                this);
            yield return NavigateToGoal(
                goal,
                $"고객 {customer.name} 핸드오프 지점",
                onDone);
        }

        /// <summary>
        /// 고객 주변 핸드오프 후보를 직원 방향 우선으로 생성합니다.
        /// 첫 후보는 현재 직원 위치를 향하고, 두 번째 후보는 기존 배식대 방향을 보존합니다.
        /// </summary>
        /// <param name="customerReference">좌석 또는 고객 루트 기준 위치.</param>
        /// <param name="employeePosition">현재 직원 리그 위치.</param>
        /// <param name="servingMatPosition">기존 배식대 기준 위치.</param>
        /// <param name="handoffDistanceMeters">고객으로부터 떨어질 명목 거리.</param>
        /// <returns>중복을 제거한 고객 주변 접근 후보 위치 배열.</returns>
        public static Vector3[] BuildCustomerApproachCandidates(
            Vector3 customerReference,
            Vector3 employeePosition,
            Vector3 servingMatPosition,
            float handoffDistanceMeters)
        {
            var candidates = new List<Vector3>(CUSTOMER_APPROACH_CANDIDATE_ANGLES.Length + 2);
            Vector3 towardEmployee = employeePosition - customerReference;
            towardEmployee.y = 0f;
            Vector3 towardServingMat = servingMatPosition - customerReference;
            towardServingMat.y = 0f;
            Vector3 primaryDirection = towardEmployee.sqrMagnitude >= 0.001f
                ? towardEmployee.normalized
                : towardServingMat.normalized;
            float distance = Mathf.Max(0.1f, handoffDistanceMeters);

            AddCustomerApproachCandidate(candidates, customerReference, primaryDirection, distance);
            AddCustomerApproachCandidate(
                candidates,
                customerReference,
                towardServingMat.normalized,
                distance);

            if (primaryDirection.sqrMagnitude >= 0.001f)
            {
                foreach (float angle in CUSTOMER_APPROACH_CANDIDATE_ANGLES)
                {
                    Vector3 direction = Quaternion.Euler(0f, angle, 0f) * primaryDirection;
                    AddCustomerApproachCandidate(candidates, customerReference, direction, distance);
                }
            }

            return candidates.ToArray();
        }

        /// <summary>
        /// 후보별 NavMesh 경로 길이 중 유한하고 음수가 아닌 최단 후보의 인덱스를 반환합니다.
        /// </summary>
        /// <param name="pathLengths">직원 위치에서 각 후보까지 계산한 경로 길이.</param>
        /// <returns>선택된 후보 인덱스 또는 유효 후보가 없으면 -1.</returns>
        public static int SelectShortestCustomerApproachCandidate(float[] pathLengths)
        {
            if (pathLengths == null)
            {
                return -1;
            }

            int selectedIndex = -1;
            float shortestPath = float.PositiveInfinity;
            for (int i = 0; i < pathLengths.Length; i++)
            {
                float pathLength = pathLengths[i];
                if (float.IsNaN(pathLength) || pathLength < 0f || pathLength >= shortestPath)
                {
                    continue;
                }

                selectedIndex = i;
                shortestPath = pathLength;
            }

            return selectedIndex;
        }

        private static void AddCustomerApproachCandidate(
            List<Vector3> candidates,
            Vector3 customerReference,
            Vector3 direction,
            float distance)
        {
            if (direction.sqrMagnitude < 0.001f)
            {
                return;
            }

            Vector3 candidate = customerReference + direction.normalized * distance;
            foreach (Vector3 existing in candidates)
            {
                if (HorizontalDistance(existing, candidate) < 0.01f)
                {
                    return;
                }
            }

            candidates.Add(candidate);
        }

        private static float CalculatePathLength(Vector3[] corners)
        {
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
            {
                length += HorizontalDistance(corners[i - 1], corners[i]);
            }

            return length;
        }

        private IEnumerator NavigateToGoal(Vector3 goal, string targetLabel, Action<bool> onDone)
        {
            float started = Time.unscaledTime;
            float lastRepath = float.NegativeInfinity;
            int cornerIndex = 1;

            while (HorizontalDistance(_rig.position, goal) > ARRIVE_RADIUS_METERS)
            {
                if (Time.unscaledTime - started > NAVIGATION_TIMEOUT_SECONDS)
                {
                    StopMovement();
                    Debug.LogWarning($"[EvalNavMesh] {targetLabel} 접근 타임아웃 — goal={goal:F2}", this);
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
                        Debug.LogWarning(
                            $"[EvalNavMesh] 홀 NavMesh 경로 계산 실패 — target={targetLabel}, " +
                            $"from={_rig.position:F2}, goal={goal:F2}",
                            this);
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
            Debug.Log(
                $"[EvalNavMesh] 홀 NavMesh 접근 완료 — target={targetLabel}, " +
                $"distanceToGoal={HorizontalDistance(_rig.position, goal):F2}m",
                this);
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
        /// FSM 트레이 픽업 단계에서 현재 배식대 트레이를 화면 중앙에 배치합니다.
        /// 호출 시점마다 한 번만 정렬하고, 이후 트레이 접근과 interact는 VLA가 수행합니다.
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

            Debug.Log("[EvalNavMesh] FSM 서빙 트레이 중앙 정렬 1회 완료 — 이후 제어권은 VLA", this);
            return true;
        }

        /// <summary>
        /// FSM 고객 서빙 단계에서 고객의 실제 번호 배지를 화면 중앙에 배치합니다.
        /// 호출 시점마다 한 번만 정렬하고, 배지 번호 판독과 최종 접근·서빙은 VLA가 수행합니다.
        /// </summary>
        public bool AlignCustomerBadgeForFsm(Customer customer)
        {
            if (customer == null)
            {
                Debug.LogWarning("[EvalNavMesh] 초기 고객 배지 정렬 실패 — 고객이 없습니다.", this);
                return false;
            }

            CustomerStatusUI statusUi = customer.GetComponent<CustomerStatusUI>();
            if (statusUi == null || !statusUi.TryGetVisibleBadgeWorldPosition(out Vector3 badgePosition))
            {
                Debug.LogWarning(
                    $"[EvalNavMesh] 초기 고객 배지 정렬 실패 — '{customer.name}'의 배지가 보이지 않습니다.",
                    this);
                return false;
            }

            if (!AlignCameraToTarget(badgePosition, "고객 배지"))
            {
                return false;
            }

            Debug.Log("[EvalNavMesh] FSM 고객 배지 중앙 정렬 1회 완료 — 이후 제어권은 VLA", this);
            return true;
        }

        private bool AlignCameraToTarget(Vector3 targetPosition, string targetLabel)
        {
            Transform movementTransform = _movement != null ? _movement.transform : _rig;
            if (movementTransform == null || _movement == null)
            {
                Debug.LogWarning($"[EvalNavMesh] {targetLabel} 정렬 실패 — 이동기 또는 리그가 없습니다.", this);
                return false;
            }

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

            Bounds hall = new Bounds(
                new Vector3(
                    (HALL_MIN_X + HALL_MAX_X) * 0.5f,
                    0f,
                    (HALL_MIN_Z + HALL_MAX_Z) * 0.5f),
                new Vector3(HALL_MAX_X - HALL_MIN_X, 0f, HALL_MAX_Z - HALL_MIN_Z));
            float floorY = ResolveHallFloorY();
            GameObject surfaceObject = new GameObject("TeleopEvalHallNavMeshSurface");
            surfaceObject.transform.position = Vector3.zero;
            _surface = surfaceObject.AddComponent<NavMeshSurface>();
            // 씬 전체의 Default 레이어 콜라이더를 모으지 않고, 아래에서 만든 바닥 프록시만 수집한다.
            // 이 방식으로 식당 외부 바닥과 주방 콜라이더가 NavMesh에 섞이는 경로를 차단한다.
            _surface.collectObjects = CollectObjects.Children;
            _surface.center = Vector3.zero;
            _surface.size = hall.size;
            _surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            CreateHallFloorProxy(surfaceObject.transform, hall, floorY);
            int tableBlockerCount = CreateRectangularTableBlockers(surfaceObject.transform, floorY);
            _surface.BuildNavMesh();

            Debug.Log(
                $"[EvalNavMesh] 홀 직사각형 NavMesh 베이크 완료 — " +
                $"x[{HALL_MIN_X:F1}..{HALL_MAX_X:F1}] z[{HALL_MIN_Z:F1}..{HALL_MAX_Z:F1}], " +
                $"직사각형 테이블 차단 영역={tableBlockerCount}개",
                this);
        }

        private static float ResolveHallFloorY()
        {
            GameObject floor = GameObject.Find("RestaurantFloor_White");
            Collider collider = floor != null ? floor.GetComponent<Collider>() : null;
            return collider != null ? collider.bounds.max.y : 0f;
        }

        private static void CreateHallFloorProxy(Transform surfaceRoot, Bounds hall, float floorY)
        {
            GameObject floorProxy = new GameObject(HALL_FLOOR_PROXY_NAME);
            floorProxy.transform.SetParent(surfaceRoot, false);
            floorProxy.transform.position = new Vector3(hall.center.x, floorY - 0.1f, hall.center.z);
            BoxCollider collider = floorProxy.AddComponent<BoxCollider>();
            collider.size = new Vector3(hall.size.x, 0.2f, hall.size.z);
        }

        private static int CreateRectangularTableBlockers(Transform surfaceRoot, float floorY)
        {
            int notWalkableArea = NavMesh.GetAreaFromName("Not Walkable");
            if (notWalkableArea < 0)
            {
                Debug.LogWarning("[EvalNavMesh] 'Not Walkable' 영역을 찾지 못해 테이블 차단 영역을 만들지 못했습니다.");
                return 0;
            }

            int created = 0;
            Seat[] seats = FindObjectsByType<Seat>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (string tableName in TABLE_NAMES)
            {
                GameObject table = GameObject.Find(tableName);
                Collider tableCollider = table != null ? table.GetComponentInChildren<Collider>(true) : null;
                if (tableCollider == null)
                {
                    Debug.LogWarning($"[EvalNavMesh] '{tableName}' 테이블 콜라이더를 찾지 못했습니다.");
                    continue;
                }

                var nearbySeatPositions = new List<Vector3>(2);
                foreach (Seat seat in seats)
                {
                    Vector3 offset = seat.transform.position - table.transform.position;
                    offset.y = 0f;
                    if (offset.sqrMagnitude <= 2f * 2f)
                    {
                        nearbySeatPositions.Add(seat.transform.position);
                    }
                }

                Bounds blockerBounds = CalculateRectangularTableBlockerBounds(
                    tableCollider.bounds,
                    nearbySeatPositions.ToArray());
                GameObject blockerObject = new GameObject(TABLE_BLOCKER_PREFIX + tableName);
                blockerObject.transform.SetParent(surfaceRoot, false);
                blockerObject.transform.position = new Vector3(
                    blockerBounds.center.x,
                    floorY,
                    blockerBounds.center.z);
                NavMeshModifierVolume modifier = blockerObject.AddComponent<NavMeshModifierVolume>();
                modifier.center = new Vector3(0f, TABLE_BLOCKER_HEIGHT_METERS * 0.5f, 0f);
                modifier.size = new Vector3(
                    blockerBounds.size.x,
                    TABLE_BLOCKER_HEIGHT_METERS,
                    blockerBounds.size.z);
                modifier.area = notWalkableArea;
                created++;
            }

            return created;
        }

        /// <summary>
        /// 테이블과 양옆 좌석의 평면 footprint를 합친 뒤 작은 여유만 더한 직사각형을 계산합니다.
        /// 좌석 오브젝트에는 물리 콜라이더가 없으므로 녹화된 좌석 footprint를 기하적으로 반영합니다.
        /// </summary>
        /// <param name="tableBounds">테이블 물리 콜라이더 bounds.</param>
        /// <param name="seatPositions">해당 테이블에 가까운 좌석 중심 위치들.</param>
        /// <returns>NavMesh 차단 볼륨에 사용할 직사각형 bounds.</returns>
        public static Bounds CalculateRectangularTableBlockerBounds(
            Bounds tableBounds,
            Vector3[] seatPositions)
        {
            Bounds combined = tableBounds;
            if (seatPositions != null)
            {
                Vector3 chairFootprint = new Vector3(
                    CHAIR_FOOTPRINT_WIDTH_METERS,
                    0f,
                    CHAIR_FOOTPRINT_DEPTH_METERS);
                foreach (Vector3 seatPosition in seatPositions)
                {
                    combined.Encapsulate(new Bounds(seatPosition, chairFootprint));
                }
            }

            combined.Expand(new Vector3(
                TABLE_BLOCKER_MARGIN_METERS * 2f,
                0f,
                TABLE_BLOCKER_MARGIN_METERS * 2f));
            return new Bounds(
                new Vector3(
                    combined.center.x,
                    TABLE_BLOCKER_HEIGHT_METERS * 0.5f,
                    combined.center.z),
                new Vector3(
                    combined.size.x,
                    TABLE_BLOCKER_HEIGHT_METERS,
                    combined.size.z));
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
