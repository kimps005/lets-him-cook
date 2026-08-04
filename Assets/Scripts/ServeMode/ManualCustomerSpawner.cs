using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 수동 손님 생성기 — 본편 CustomerSpawner를 "수정 없이" 재사용한다.
    /// - 자동 스폰 차단: 스포너의 스폰 타이머/일차별 규칙을 리플렉션으로 무한대로 바꿔
    ///   저절로 손님이 오는 일만 막는다 (컴포넌트는 켜둔다 — 대기줄 착석/퇴장 정리는 계속 동작).
    /// - 수동 생성: 버튼/F2가 스포너의 TrySpawnCustomer()를 직접 호출 → 프리팹 선택,
    ///   입장 동선, 좌석 배정, 주문까지 본편과 100% 동일한 흐름으로 손님이 생성된다.
    /// 주의: CustomerSpawner의 필드/메서드 이름이 바뀌면 여기가 깨진다 — 실패 시 명확한 에러 로그.
    /// </summary>
    public class ManualCustomerSpawner : MonoBehaviour
    {
        private CustomerSpawner _autoSpawner;
        private bool _bridgeReady;

        private void Awake()
        {
            // 스포너의 Start()가 실행되기 전(모든 Awake가 끝난 뒤 Start가 돈다)에 자동 스폰을 무력화해야
            // 첫 스폰 대기시간(기본 3초) 후 자동 손님이 튀어나오는 것을 막을 수 있다
            _autoSpawner = Object.FindFirstObjectByType<CustomerSpawner>();
            if (_autoSpawner == null)
            {
                Debug.LogError("[ManualCustomerSpawner] 씬에서 본편 CustomerSpawner를 찾지 못했습니다.", this);
                return;
            }

            try
            {
                // 첫 스폰 지연·스폰 간격을 무한대로 → 자동 스폰 타이머가 영원히 만료되지 않는다
                ServeModeReflection.SetField(_autoSpawner, "_firstSpawnDelaySeconds", float.PositiveInfinity);
                ServeModeReflection.SetField(_autoSpawner, "_spawnTimer", float.PositiveInfinity);
                ServeModeReflection.SetField(_autoSpawner, "_dailySpawnIntervals", new[] { float.PositiveInfinity });

                // 일차별 손님 상한 해제 — 수동 생성은 수집자가 원하는 만큼 가능해야 한다
                ServeModeReflection.SetField(_autoSpawner, "_dailyMaxCustomers", new[] { int.MaxValue });

                _bridgeReady = true;
                Debug.Log("[ManualCustomerSpawner] 본편 자동 스폰을 무력화했습니다 — 손님은 F2/버튼으로만 생성됩니다.");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ManualCustomerSpawner] 자동 스폰 무력화 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
            }
        }

        private void Start()
        {
            // 실행 순서 보험: 스포너의 Start()가 타이머를 되돌려 놓았을 경우를 대비해 한 번 더 무한대로
            if (_bridgeReady)
            {
                ServeModeReflection.SetField(_autoSpawner, "_spawnTimer", float.PositiveInfinity);
            }
        }

        /// <summary>
        /// 손님 1명을 생성한다 — '손님 생성 [F2]' 버튼이 호출.
        /// 본편 스포너의 스폰 흐름을 그대로 사용하며, 영업 중(주문 마감 전)에만 동작한다.
        /// </summary>
        public void SpawnCustomer()
        {
            // 방어: 영업 중(주문 마감 17:30 이전)에만 손님을 받는다 — 본편과 동일 규칙
            if (TimeManager.Instance != null && !TimeManager.Instance.IsOpenForOrders)
            {
                Debug.LogWarning("[ManualCustomerSpawner] 영업 시간이 아니라 손님을 생성하지 않습니다.");
                return;
            }

            if (!_bridgeReady)
            {
                Debug.LogWarning("[ManualCustomerSpawner] 본편 스포너 연결이 안 되어 손님을 생성할 수 없습니다.", this);
                return;
            }

            try
            {
                ServeModeReflection.Invoke(_autoSpawner, "TrySpawnCustomer");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ManualCustomerSpawner] 손님 생성 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
            }
        }

        /// <summary>
        /// 수거 데이터셋의 다음 장면을 만들기 위해 현재 손님을 본편의 날짜 전환 정리 절차로 제거한다.
        /// 좌석·주문·대기열과 오늘 생성 수를 함께 초기화하므로 다음 무작위 손님 배치가 깨끗하게 시작된다.
        /// </summary>
        public bool TryResetRecordingCustomers(out string error)
        {
            if (!_bridgeReady || _autoSpawner == null)
            {
                error = "본편 CustomerSpawner 연결이 준비되지 않았습니다.";
                return false;
            }

            try
            {
                ServeModeReflection.Invoke(_autoSpawner, "HandleDayStarted");
                ServeModeReflection.SetField(_autoSpawner, "_spawnTimer", float.PositiveInfinity);
                error = string.Empty;
                return true;
            }
            catch (System.Exception exception)
            {
                error = "손님·좌석 초기화 실패: " + exception.GetBaseException().Message;
                return false;
            }
        }
    }
}
