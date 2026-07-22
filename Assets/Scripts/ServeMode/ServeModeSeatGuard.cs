using System.Collections.Generic;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 좌석 가드 — 손님이 떠난 자리에 빈 트레이가 남아 있으면
    /// 그 좌석을 예약 상태로 잠가 새 손님이 앉지 못하게 한다 (치우면 자동 해제).
    /// 식당 규칙과 같다: 테이블을 치우기 전에는 새 손님을 안내하지 않는다.
    /// 구현: 서빙된 트레이(_deliveredTray)와 좌석(_seat)의 짝을 기록해두고,
    /// 손님이 떠나 좌석이 풀리는 순간 본편 공개 API(Seat.Reserve)로 다시 잠근다.
    /// </summary>
    public class ServeModeSeatGuard : MonoBehaviour
    {
        // 매 프레임 전수 조사할 필요가 없는 감시 작업이라 주기를 두고 확인한다
        private const float CHECK_INTERVAL = 0.25f;

        /// <summary>테이블 위에 남은 트레이 1개와 그 좌석의 추적 정보.</summary>
        private class TrackedTray
        {
            public GameObject tray;
            public Seat seat;
            public Transform parentAtDelivery; // 배달 시점의 부모 — 바뀌면 "치워진 것"으로 판정
            public bool reservedByGuard;       // 가드가 잠근 좌석만 가드가 풀어준다
        }

        private readonly List<TrackedTray> _tracked = new List<TrackedTray>();
        private float _checkTimer;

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

        /// <summary>식사 중/완료 손님의 서빙된 트레이-좌석 짝을 추적 목록에 등록한다.</summary>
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
                if (seat == null)
                {
                    continue;
                }

                _tracked.Add(new TrackedTray
                {
                    tray = tray,
                    seat = seat,
                    parentAtDelivery = tray.transform.parent,
                });
            }
        }

        /// <summary>트레이가 치워졌으면 좌석을 풀고, 손님만 떠나고 트레이가 남았으면 좌석을 잠근다.</summary>
        private void UpdateTrackedSeats()
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                TrackedTray tracked = _tracked[i];

                // 트레이가 사라졌거나(파괴) 부모가 바뀌었으면(플레이어가 집음) 치워진 것 — 좌석 해제
                bool trayCleared = tracked.tray == null ||
                    tracked.tray.transform.parent != tracked.parentAtDelivery;
                if (trayCleared)
                {
                    if (tracked.reservedByGuard)
                    {
                        tracked.seat.Release();
                    }
                    _tracked.RemoveAt(i);
                    continue;
                }

                // 손님이 떠나 좌석이 풀렸는데 트레이가 아직 남아 있으면 좌석을 다시 잠근다
                if (!tracked.reservedByGuard && tracked.seat.IsAvailable)
                {
                    tracked.seat.Reserve();
                    tracked.reservedByGuard = true;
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
    }
}
