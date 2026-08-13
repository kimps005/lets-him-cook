using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Gameplay;
using Scripts;
using Scripts.ServeMode;
using Scripts.ServeMode.Demo;
using Scripts.VLA;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Editor
{
    /// <summary>
    /// 홀 "끝에서 끝" 관측 프레임 수동 캡처 — VLM이 보는 512×288 원본에서 원거리 손님 배지가
    /// 실제 몇 픽셀로 보이는지 실물로 확인하기 위한 1회성 진단 도구다 (2026-08-12).
    ///
    /// 동작 요약:
    ///   ① 관측 카메라(VLM이 보는 그 카메라)를 찾는다 — 없으면 데모 배관을 조립만 한다(StartDemo 없음).
    ///   ② 대기 손님(배지 표시 상태)이 없으면 3명 스폰하고 반환한다 — 착석·주문에 시간이 걸리므로
    ///      사용자가 잠시 후 메뉴를 다시 클릭하는 2클릭 구조다.
    ///   ③ 좌석 분포 경계의 코너 4곳 × 대기 손님 조합에서 수평 거리 최대 짝을 고른다.
    ///   ④ 리그를 그 코너로 순간이동시키고 손님 쪽으로 yaw·pitch를 조준한다.
    ///   ⑤ 본편 VLM과 동일한 캡처 경로(ObservationFrameCapture — 관측 배지 규격 강제 포함)로
    ///      JPG를 저장한다: persistentDataPath/vlm_frames_manual/
    ///
    /// 본편·서빙 모드 코드는 수정하지 않는다 — private 접근은 리플렉션(프로젝트 관례).
    /// 진단이 끝나면 이 파일은 삭제해도 된다 (런타임 코드가 참조하지 않는다).
    /// </summary>
    public static class HallEndFrameCapture
    {
        private const string MENU = "Tools/데모 서빙/홀 끝-끝 프레임 캡처";

        // QwenVlmFsmClient의 기본 캡처 규격과 동일해야 "VLM이 보는 실물"이 된다.
        private const int CAPTURE_WIDTH = 512;
        private const int CAPTURE_HEIGHT = 288;
        private const int JPG_QUALITY = 85;

        /// <summary>배지 조준 높이(m) — 손님 루트 기준 머리 위 배지의 대략적 중심.</summary>
        private const float BADGE_AIM_HEIGHT = 1.7f;

        /// <summary>코너를 걷기 영역으로 스냅할 때 허용하는 최대 이탈(m).</summary>
        private const float NAVMESH_SNAP_RADIUS = 3f;

        [MenuItem(MENU, priority = 40)]
        private static void Capture()
        {
            // Play 모드 밖에서는 손님도 리그도 없다 — 조용히 실패하지 않고 이유를 알린다.
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[HallEndFrameCapture] Play 모드에서만 동작합니다 — Play 진입 후 다시 클릭하세요.");
                return;
            }

            // ① 관측 카메라 확보 — 없으면 배관 조립(StartDemo 없이)까지만 시도한다.
            Camera camera = ResolveObservationCamera();
            if (camera == null)
            {
                camera = TryAssembleAndResolveCamera();
            }
            if (camera == null)
            {
                Debug.LogWarning("[HallEndFrameCapture] 관측 카메라를 찾지 못했습니다 — " +
                                 "Tools > 데모 서빙 > 시작(배관 조립 포함)을 먼저 실행한 뒤 다시 클릭하세요.");
                return;
            }

            // ② 배지가 표시된 대기 손님 수집 — 없으면 스폰만 하고 반환 (2클릭 구조).
            List<Customer> waiting = CollectWaitingCustomers();
            if (waiting.Count == 0)
            {
                SpawnCustomersAndAskRetry();
                return;
            }

            // ③ 손님의 착석 위치는 게임이 정하므로 홀 중앙일 수 있다 — "끝과 끝" 구도를 강제하기
            //    위해 (코너, 좌석) 수평 거리가 최대인 짝을 고르고, 손님 한 명을 그 좌석으로 옮긴다.
            //    배지 UI는 손님의 자식이라 함께 따라온다.
            List<Transform> seats = CollectSeats();
            if (seats.Count == 0)
            {
                Debug.LogWarning("[HallEndFrameCapture] 좌석(Seat)을 찾지 못해 홀 경계를 계산할 수 없습니다.");
                return;
            }

            Transform rig = ResolveRigTransform();
            if (rig == null)
            {
                Debug.LogWarning("[HallEndFrameCapture] 서빙 로봇 리그를 찾지 못했습니다.");
                return;
            }

            Customer subject = waiting[0];
            Vector3[] corners = BuildCornerCandidates(ComputeBounds(seats), rig.position.y);
            Transform bestSeat = null;
            Vector3 bestCorner = Vector3.zero;
            float bestDistance = -1f;
            foreach (Transform seat in seats)
            {
                if (IsSeatOccupied(seat, subject)) { continue; }
                foreach (Vector3 corner in corners)
                {
                    // 코너 근처에 다른 손님이 앉아 있으면 카메라가 가려진다 — 그 코너는 버린다.
                    if (IsCornerBlocked(corner, subject)) { continue; }
                    Vector3 delta = seat.position - corner;
                    float horizontal = new Vector2(delta.x, delta.z).magnitude;
                    if (horizontal > bestDistance)
                    {
                        bestDistance = horizontal;
                        bestSeat = seat;
                        bestCorner = corner;
                    }
                }
            }
            if (bestSeat == null)
            {
                Debug.LogWarning("[HallEndFrameCapture] 빈 좌석이 없어 손님을 옮길 수 없습니다.");
                return;
            }

            // 걷기 영역으로 스냅 — 코너가 벽·가구 안이면 근처 걷기 지점으로 옮긴다.
            // NavMesh가 아직 안 구워진 세션이면 실패할 수 있는데, 그 경우 코너를 그대로 쓴다
            // (캡처는 카메라 시야만 중요하므로 몸이 프랍에 살짝 겹쳐도 무방하다).
            if (NavMesh.SamplePosition(bestCorner, out NavMeshHit hit, NAVMESH_SNAP_RADIUS, NavMesh.AllAreas))
            {
                bestCorner = hit.position;
            }

            // ④ 순간이동 + 조준. yaw는 몸(리그) 회전으로, pitch는 데모 디렉터의 조준 헬퍼를 재사용.
            //    조준 기준은 손님의 현재 위치가 아니라 **목표 좌석**이다 — 착석 로직이 손님을
            //    매 프레임 원래 좌석으로 되돌리므로, 손님의 최종 이동은 캡처 직전에 다시 한다.
            Vector3 badgePoint = bestSeat.position + Vector3.up * BADGE_AIM_HEIGHT;
            Vector3 look = badgePoint - bestCorner;
            look.y = 0f;
            TeleportRig(rig, bestCorner, Quaternion.LookRotation(look.normalized, Vector3.up));
            TryAimPitch(badgePoint);

            // ⑤ 카메라 팔로우(LateUpdate)가 새 위치를 반영하도록 한두 프레임 뒤에 캡처한다.
            //    손님 이동은 SaveFrame 안(렌더 직전)에서 최종 적용한다 — 수동 Render는 그 순간의
            //    transform을 찍으므로, 다음 프레임에 게임이 손님을 되돌려도 사진에는 남지 않는다.
            int number = subject.CurrentOrder != null ? subject.CurrentOrder.Number : 0;
            Vector3 finalDelta = bestSeat.position - bestCorner;
            float distance = new Vector2(finalDelta.x, finalDelta.z).magnitude;
            Transform seatForCapture = bestSeat;
            EditorApplication.delayCall += () =>
            {
                EditorApplication.delayCall += () => SaveFrame(camera, subject, seatForCapture, distance, number);
            };
            Debug.Log($"[HallEndFrameCapture] 손님 #{number}을(를) 최원거리 좌석으로 옮기고 " +
                      $"{distance:F1}m 떨어진 반대편 코너로 이동 — 캡처 예약됨.");
        }

        /// <summary>VLM이 실제로 쓰는 관측 카메라를 우선순위대로 찾는다.</summary>
        private static Camera ResolveObservationCamera()
        {
            // 1순위: VLM 클라이언트에 연결된 바로 그 카메라.
            var vlmClient = Object.FindFirstObjectByType<QwenVlmFsmClient>(FindObjectsInactive.Include);
            if (vlmClient != null)
            {
                try
                {
                    var wired = ServeModeReflection.GetField<Camera>(vlmClient, "_observationCamera");
                    if (wired != null) { return wired; }
                }
                catch { /* 필드명이 바뀌었으면 아래 폴백으로 */ }
            }

            // 2순위: 관측 카메라 레지스트리에 등록된 활성 카메라.
            foreach (Camera candidate in Camera.allCameras)
            {
                if (AI.Teleop.ObservationCameraRegistry.IsObservation(candidate)) { return candidate; }
            }
            return null;
        }

        /// <summary>
        /// 데모 배관을 조립만 한다 — DemoServeLauncher.AssembleDirector를 리플렉션으로 호출한다.
        /// StartDemo는 부르지 않으므로 서빙 루프는 돌지 않는다(캡처 중 로봇이 움직이면 안 된다).
        /// </summary>
        private static Camera TryAssembleAndResolveCamera()
        {
            try
            {
                MethodInfo assemble = typeof(DemoServeLauncher).GetMethod(
                    "AssembleDirector", BindingFlags.NonPublic | BindingFlags.Static);
                if (assemble == null) { return null; }
                assemble.Invoke(null, new object[assemble.GetParameters().Length]);
                return ResolveObservationCamera();
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("[HallEndFrameCapture] 배관 자동 조립 실패: " + exception.GetBaseException().Message);
                return null;
            }
        }

        /// <summary>배지(주문 번호)가 표시된 식사 대기 손님만 모은다.</summary>
        private static List<Customer> CollectWaitingCustomers()
        {
            var waiting = new List<Customer>();
            foreach (Customer customer in Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer.State == CustomerState.WaitingForFood && customer.CurrentOrder != null)
                {
                    waiting.Add(customer);
                }
            }
            return waiting;
        }

        private static void SpawnCustomersAndAskRetry()
        {
            var spawner = Object.FindFirstObjectByType<ManualCustomerSpawner>(FindObjectsInactive.Include);
            if (spawner == null)
            {
                Debug.LogWarning("[HallEndFrameCapture] ManualCustomerSpawner가 없습니다 — 서빙 모드 씬인지 확인하세요.");
                return;
            }
            // 1명만 스폰한다 — 여러 명이면 그중 하나가 로봇이 설 코너 좌석에 앉아 카메라를
            // 가로막는 사고가 난다 (2026-08-12 실측: 코너 테이블의 #3이 프레임 전체를 가림).
            spawner.SpawnCustomer();
            Debug.Log("[HallEndFrameCapture] 손님 1명 스폰 — 착석해서 주문할 때까지 10~20초 기다린 뒤 " +
                      "메뉴를 다시 클릭하세요.");
        }

        /// <summary>SeatGuard 더미를 제외한 실제 좌석 목록 — DemoServeDirector의 베이크 진단과 같은 규칙.</summary>
        private static List<Transform> CollectSeats()
        {
            var seats = new List<Transform>();
            foreach (Seat seat in Object.FindObjectsByType<Seat>(FindObjectsSortMode.None))
            {
                if (seat.name.StartsWith("SeatGuard_", System.StringComparison.Ordinal)) { continue; }
                seats.Add(seat.transform);
            }
            return seats;
        }

        private static Bounds ComputeBounds(List<Transform> seats)
        {
            var bounds = new Bounds(seats[0].position, Vector3.zero);
            for (int i = 1; i < seats.Count; i++) { bounds.Encapsulate(seats[i].position); }
            return bounds;
        }

        /// <summary>좌석 반경 0.8m 안에 다른 손님이 있으면 점유로 본다 (옮길 손님 자신은 제외).</summary>
        private static bool IsSeatOccupied(Transform seat, Customer exclude)
        {
            foreach (Customer customer in Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer == exclude) { continue; }
                Vector3 delta = customer.transform.position - seat.position;
                if (new Vector2(delta.x, delta.z).magnitude < 0.8f) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 손님을 지정 좌석 포즈로 옮긴다. NavMeshAgent가 켜져 있으면 transform 직접 이동이
        /// 에이전트 내부 위치와 어긋나므로 Warp를 쓴다 — 리그의 CharacterController 토글과 같은 원리다.
        /// </summary>
        private static void TeleportCustomer(Customer customer, Transform seat)
        {
            var agent = customer.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled)
            {
                agent.Warp(seat.position);
                customer.transform.rotation = seat.rotation;
            }
            else
            {
                customer.transform.SetPositionAndRotation(seat.position, seat.rotation);
            }
        }

        private static Vector3[] BuildCornerCandidates(Bounds seatBounds, float groundY)
        {
            // 좌석 경계 코너는 정확히 코너 테이블 위라 로봇이 테이블·손님과 겹친다 —
            // 홀 중심 기준 바깥쪽으로 밀어 여유를 두고, 벽을 뚫었으면 NavMesh 스냅이 되돌린다.
            const float OUTWARD_MARGIN = 1.2f;
            Vector3 center = seatBounds.center;
            var corners = new[]
            {
                new Vector3(seatBounds.min.x, groundY, seatBounds.min.z),
                new Vector3(seatBounds.min.x, groundY, seatBounds.max.z),
                new Vector3(seatBounds.max.x, groundY, seatBounds.min.z),
                new Vector3(seatBounds.max.x, groundY, seatBounds.max.z),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 outward = corners[i] - center;
                outward.y = 0f;
                if (outward.sqrMagnitude > 0.001f)
                {
                    corners[i] += outward.normalized * OUTWARD_MARGIN;
                }
            }
            return corners;
        }

        /// <summary>코너 반경 2.5m 안에 (옮길 손님이 아닌) 다른 손님이 있으면 시야가 가려진 코너로 본다.</summary>
        private static bool IsCornerBlocked(Vector3 corner, Customer exclude)
        {
            foreach (Customer customer in Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer == exclude) { continue; }
                Vector3 delta = customer.transform.position - corner;
                if (new Vector2(delta.x, delta.z).magnitude < 2.5f) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 서빙 로봇 리그를 찾는다. 씬에는 AI_Movement가 둘(CookRig·TeleopWorkerRig) 있으므로
        /// 이름이 아니라 역할 바인딩으로 골라야 한다 — 요리사를 순간이동시키면 안 된다.
        /// </summary>
        private static Transform ResolveRigTransform()
        {
            // 1순위: 데모 디렉터에 이미 배선된 리그 (StartDemo를 거친 세션).
            var director = Object.FindFirstObjectByType<DemoServeDirector>(FindObjectsInactive.Include);
            if (director != null)
            {
                try
                {
                    var movement = ServeModeReflection.GetField<Component>(director, "_movement");
                    if (movement != null) { return movement.transform; }
                }
                catch { /* 아래 폴백으로 */ }
            }

            // 2순위: 캐릭터 스왑의 명시적 역할 바인딩 — 서빙 로봇(TeleopWorkerRig) 쪽.
            var swap = Object.FindFirstObjectByType<ServeModeCharacterSwap>(FindObjectsInactive.Include);
            if (swap != null && swap.ConfiguredTeleopWorkerRig != null)
            {
                return swap.ConfiguredTeleopWorkerRig.transform;
            }

            // 3순위: 씬의 AI_Movement 중 요리사(CookRig)가 아닌 것 — 바인딩 전 세션 대비.
            AI_Movement cook = swap != null ? swap.ConfiguredCookRig : null;
            foreach (AI_Movement candidate in
                     Object.FindObjectsByType<AI_Movement>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (candidate == cook) { continue; }
                if (candidate.name.Contains("Cook")) { continue; }
                return candidate.transform;
            }
            return null;
        }

        /// <summary>DemoServeDirector.TeleportRig와 동일한 절차 — CC가 켜진 채 옮기면 위치가 되돌므로 잠시 끈다.</summary>
        private static void TeleportRig(Transform rig, Vector3 position, Quaternion rotation)
        {
            var controller = rig.GetComponent<CharacterController>();
            if (controller != null) { controller.enabled = false; }
            rig.SetPositionAndRotation(position, rotation);
            if (controller != null) { controller.enabled = true; }
        }

        /// <summary>
        /// 카메라 pitch를 배지 앙각에 맞춘다 — 디렉터의 AimPitchToward를 리플렉션으로 재사용.
        /// 디렉터 배선이 안 된 세션이면 조용히 건너뛴다 (원거리에서 앙각은 1~2°라 영향이 작다).
        /// </summary>
        private static void TryAimPitch(Vector3 badgePoint)
        {
            var director = Object.FindFirstObjectByType<DemoServeDirector>(FindObjectsInactive.Include);
            if (director == null) { return; }
            try { ServeModeReflection.Invoke(director, "AimPitchToward", badgePoint); }
            catch { /* 배선 전이면 pitch는 현 상태 유지 */ }
        }

        private static void SaveFrame(Camera camera, Customer subject, Transform seat, float distance, int orderNumber)
        {
            if (!Application.isPlaying || camera == null) { return; }

            // 렌더 직전 최종 이동 — 착석 로직이 손님을 되돌렸어도 이 프레임의 수동 렌더에는
            // 여기서 옮긴 위치가 찍힌다.
            if (subject != null && seat != null)
            {
                TeleportCustomer(subject, seat);
            }

            // 관측 배지 규격(네모·×2·게이지 링 숨김)은 이 카메라가 레지스트리에 "관측용"으로
            // 등록돼 있을 때만 적용된다. 등록은 원래 녹화·추론 시작 시점에 일어나므로, 유휴
            // 세션인 지금은 우리가 직접 등록했다가 캡처 후 해제한다 — 그러지 않으면 일반 규격
            // (원형·×1·링 포함)으로 찍힌다 (2026-08-12 실측).
            bool registeredHere = !AI.Teleop.ObservationCameraRegistry.IsObservation(camera);
            if (registeredHere)
            {
                AI.Teleop.ObservationCameraRegistry.Register(camera);
            }

            var capture = new ObservationFrameCapture(CAPTURE_WIDTH, CAPTURE_HEIGHT);
            try
            {
                byte[] jpg = capture.CaptureJpg(camera, JPG_QUALITY);
                string directory = Path.Combine(Application.persistentDataPath, "vlm_frames_manual");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, $"hall_end_{orderNumber}번_{distance:F1}m.jpg");
                File.WriteAllBytes(path, jpg);
                Debug.Log($"[HallEndFrameCapture] 저장 완료: {path} (손님 #{orderNumber}, 수평 거리 {distance:F1}m)");
            }
            catch (System.Exception exception)
            {
                Debug.LogError("[HallEndFrameCapture] 캡처 실패: " + exception.GetBaseException().Message);
            }
            finally
            {
                capture.Dispose();
                // 우리가 등록한 경우에만 해제한다 — 실제 녹화·추론이 등록해 둔 상태를 지우면 안 된다.
                if (registeredHere)
                {
                    AI.Teleop.ObservationCameraRegistry.Release(camera);
                }
            }
        }
    }
}
