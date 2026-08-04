using System.Collections.Generic;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 좌석 가드 — 트레이가 남은 자리에 새 손님이 앉지 못하게 한다 (치우면 자동 해제).
    /// 식당 규칙과 같다: 테이블을 치우기 전에는 새 손님을 안내하지 않는다.
    ///
    /// 구현: 트레이가 서빙된 손님의 좌석 참조(_seat)를 가드의 '더미 좌석'으로 바꿔치기한다.
    /// 손님은 떠날 때 더미 좌석을 반납하므로 진짜 좌석은 점유 상태 그대로 유지되고,
    /// 트레이가 치워지는 순간 가드가 직접 반납(Seat.Release)한다.
    /// (이전 방식 — 좌석이 풀리는 순간을 감지해 다시 잠그기 — 는 본편 스포너가 같은
    /// 프레임에 대기 손님을 앉혀버리는 경쟁 상태에 져서, 풀리는 순간 자체를 없앴다.)
    /// </summary>
    public class ServeModeSeatGuard : MonoBehaviour
    {
        // 바꿔치기는 식사 시간(최소 3초) 안에만 하면 되므로 주기 폴링으로 충분하다
        private const float CHECK_INTERVAL = 0.25f;

        /// <summary>테이블 위에 남은 트레이 1개와 그 좌석의 추적 정보.</summary>
        private class TrackedTray
        {
            public GameObject tray;
            public Seat seat;                  // 진짜 좌석 — 트레이가 치워질 때까지 점유 유지
            public Transform parentAtDelivery; // 배달 시점의 부모 — 바뀌면 "치워진 것"으로 판정
            public Customer customer;          // Eating 종료 전에는 빈 트레이 후보로 노출하지 않기 위한 관찰 참조
        }

        private readonly List<TrackedTray> _tracked = new List<TrackedTray>();
        private readonly Dictionary<ServingTray, string> _originalSeatNames =
            new Dictionary<ServingTray, string>();
        private float _checkTimer;
        private Seat _dummySeat; // 손님의 Release()를 대신 받아주는 무해한 좌석

        private void Awake()
        {
            // 더미 좌석: 손님이 퇴장하며 반납해도 아무 일도 일어나지 않는 격리된 Seat
            var dummyGo = new GameObject("SeatGuard_DummySeat");
            dummyGo.transform.SetParent(transform, false);
            _dummySeat = dummyGo.AddComponent<Seat>();
        }

        private void Update()
        {
            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f)
            {
                return;
            }
            _checkTimer = CHECK_INTERVAL;

            try
            {
                TrackDeliveredTrays();
                UpdateTrackedSeats();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServeModeSeatGuard] 좌석 감시 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                enabled = false;
            }
        }

        /// <summary>
        /// 서빙된 트레이-좌석 짝을 추적 목록에 등록하고, 그 손님의 좌석 참조를 더미로 바꿔치기한다
        /// — 이후 손님이 어떤 경로로 떠나든(BeginLeaving의 Release) 진짜 좌석은 풀리지 않는다.
        /// (퇴장 동선의 경유지들은 착석 시점에 이미 계산·저장되어 있어 좌석 참조 교체와 무관하다)
        /// </summary>
        private void TrackDeliveredTrays()
        {
            foreach (Customer customer in Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                GameObject tray = ServeModeReflection.GetField<GameObject>(customer, "_deliveredTray");
                if (tray == null || IsTracked(tray))
                {
                    continue;
                }

                Seat seat = ServeModeReflection.GetField<Seat>(customer, "_seat");
                if (seat == null || seat == _dummySeat)
                {
                    continue;
                }

                ServingTray servingTray = tray.GetComponent<ServingTray>();
                if (servingTray == null)
                {
                    continue;
                }

                ServeModeReflection.SetField(customer, "_seat", _dummySeat);

                // 좌석 이름은 ServeMode 씬의 Seat_01_West 같은 고유 authoring ID이며
                // InstanceID나 생성 순서와 달리 실행마다 바뀌지 않는다.
                _originalSeatNames[servingTray] = seat.name;
                _tracked.Add(new TrackedTray
                {
                    tray = tray,
                    seat = seat,
                    parentAtDelivery = tray.transform.parent,
                    customer = customer,
                });
            }
        }

        /// <summary>트레이가 치워졌으면(집음/파괴) 그제서야 진짜 좌석을 반납한다.</summary>
        private void UpdateTrackedSeats()
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                TrackedTray tracked = _tracked[i];

                bool trayCleared = tracked.tray == null ||
                    tracked.tray.transform.parent != tracked.parentAtDelivery;
                if (trayCleared)
                {
                    tracked.seat.Release();
                    _tracked.RemoveAt(i);
                }
            }
        }

        private bool IsTracked(GameObject tray)
        {
            foreach (TrackedTray tracked in _tracked)
            {
                if (tracked.tray == tray)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 트레이 수거 녹화 씬이 실제 테이블에 준비한 빈 트레이를 본편 수거 후보로 등록한다.
        /// 좌석은 트레이가 집혀 부모가 바뀔 때까지 점유되어 배경 손님이 같은 자리에 앉지 못한다.
        /// </summary>
        public bool TryRegisterRecordingCollectibleTray(
            ServingTray emptyTray,
            Seat seat,
            out string error)
        {
            if (emptyTray == null)
            {
                error = "등록할 빈 트레이가 없습니다.";
                return false;
            }

            if (seat == null || seat == _dummySeat)
            {
                error = "트레이를 놓은 실제 좌석이 없습니다.";
                return false;
            }

            if (!seat.IsAvailable)
            {
                error = $"좌석 '{seat.name}'은 이미 사용 중입니다.";
                return false;
            }

            if (IsTracked(emptyTray.gameObject))
            {
                error = $"트레이 '{emptyTray.name}'은 이미 수거 대상으로 등록됐습니다.";
                return false;
            }

            if (!IsTrayVisuallyEmpty(emptyTray))
            {
                error = $"트레이 '{emptyTray.name}'에 적재물이 남아 있습니다.";
                return false;
            }

            seat.Reserve();
            _originalSeatNames[emptyTray] = seat.name;
            _tracked.Add(new TrackedTray
            {
                tray = emptyTray.gameObject,
                seat = seat,
                parentAtDelivery = emptyTray.transform.parent,
                customer = null,
            });

            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 빈 트레이가 처음 배달됐던 실제 좌석의 안정 이름을 반환한다.
        /// 트레이를 집어 부모가 바뀐 직후에도 TaskTracker가 조회할 수 있도록 추적 종료 후 매핑을 유지한다.
        /// </summary>
        public bool TryGetOriginalSeatStableName(
            ServingTray emptyTray,
            out string stableSeatName)
        {
            stableSeatName = string.Empty;
            return emptyTray != null &&
                _originalSeatNames.TryGetValue(emptyTray, out stableSeatName) &&
                !string.IsNullOrWhiteSpace(stableSeatName);
        }

        /// <summary>
        /// 현재 테이블에 남아 있고 식사가 끝났으며 실제 슬롯이 비어 있는 트레이 후보를 채운다.
        /// 전달된 List를 재사용하므로 10Hz oracle 갱신에서 매 틱 컬렉션 할당을 만들지 않는다.
        /// </summary>
        public void FillCollectibleEmptyTrays(List<ServingTray> results)
        {
            if (results == null)
            {
                throw new System.ArgumentNullException(nameof(results));
            }

            results.Clear();
            for (int index = 0; index < _tracked.Count; index++)
            {
                TrackedTray tracked = _tracked[index];
                if (tracked.tray == null ||
                    tracked.tray.transform.parent != tracked.parentAtDelivery ||
                    (tracked.customer != null && tracked.customer.State == CustomerState.Eating))
                {
                    continue;
                }

                ServingTray servingTray = tracked.tray.GetComponent<ServingTray>();
                if (servingTray != null && IsTrayVisuallyEmpty(servingTray))
                {
                    results.Add(servingTray);
                }
            }
        }

        /// <summary>
        /// 본편 ServingTray의 적재 배열과 슬롯 자식을 읽어 논리 적재물·식사 장식물이 모두 없는지 확인한다.
        /// 빈 트레이 규칙을 새로 만들지 않고 본편이 관리하는 실제 상태만 관찰한다.
        /// </summary>
        private static bool IsTrayVisuallyEmpty(ServingTray tray)
        {
            PickupableItem[] loadedItems =
                ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
            if (loadedItems == null)
            {
                return false;
            }

            for (int index = 0; index < loadedItems.Length; index++)
            {
                if (loadedItems[index] != null)
                {
                    return false;
                }

                Transform slot = tray.GetSlotAnchor(index);
                if (slot != null && slot.childCount > 0)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
