using System.Collections;
using System.Collections.Generic;
using AI.Teleop;
using Data;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 1인칭 서빙 녹화 씬에 실제 식사 중인 배경 손님을 유지한다.
    /// 첫 에피소드 전에는 배선대 대기 트레이를 비목표 손님에게 전달하고,
    /// 녹화 중 실제로 서빙된 손님은 본편 식사 FSM을 그대로 끝까지 실행시킨다.
    /// 식사가 끝난 빈 트레이만 스택으로 되돌려 장시간 녹화의 트레이/좌석 고갈을 막는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ServeModeEatingCustomerManager : MonoBehaviour
    {
        private const float PREPARATION_POLL_SECONDS = 0.25f;
        private const float INITIAL_PREPARATION_TIMEOUT_SECONDS = 45f;

        [Header("초기 배경 손님")]
        [Min(1)]
        [SerializeField] private int _minimumInitialEatingCustomers = 1;

        [Min(1)]
        [SerializeField] private int _maximumInitialEatingCustomers = 2;

        [Tooltip("첫 녹화 준비 중 만든 배경 손님이 식사 상태를 유지하는 최소 시간(초)")]
        [Min(15f)]
        [SerializeField] private float _minimumInitialEatingSeconds = 90f;

        [Tooltip("첫 녹화 준비 중 만든 배경 손님이 식사 상태를 유지하는 최대 시간(초)")]
        [Min(15f)]
        [SerializeField] private float _maximumInitialEatingSeconds = 150f;

        [Header("자동 순환")]
        [Tooltip("식사가 끝난 빈 트레이를 화면에 잠깐 남긴 뒤 회수하는 시간(초)")]
        [Min(0f)]
        [SerializeField] private float _emptyTrayRecycleDelaySeconds = 2f;

        private sealed class TrackedMeal
        {
            public Customer customer;
            public ServingTray tray;
            public Transform parentAtDelivery;
            public float finishedAt = -1f;
        }

        private ServingCounterManager _counter;
        private TeleopEpisodeRecorder _recorder;
        private TrayStation _station;
        private readonly List<TrackedMeal> _trackedMeals = new List<TrackedMeal>();

        private void Awake()
        {
            _counter = GetComponent<ServingCounterManager>();
            _recorder = GetComponent<TeleopEpisodeRecorder>();
            _station = Object.FindFirstObjectByType<TrayStation>();
        }

        private void Update()
        {
            if (!IsAutomatedServeRecording())
            {
                return;
            }

            RecycleFinishedMeals();
        }

        /// <summary>
        /// 첫 에피소드가 시작되기 전에 현재 목표(ServingMat)는 보존하고,
        /// 배치 자리의 후속 주문 트레이 1~2개를 실제 배경 손님에게 전달한다.
        /// </summary>
        public IEnumerator PrepareInitialEatingCustomers()
        {
            if (!IsAutomatedServeRecording())
            {
                yield break;
            }

            int minimum = Mathf.Max(1, _minimumInitialEatingCustomers);
            int maximum = Mathf.Max(minimum, _maximumInitialEatingCustomers);
            int requested = UnityEngine.Random.Range(minimum, maximum + 1);
            int created = 0;
            float deadline = Time.realtimeSinceStartup + INITIAL_PREPARATION_TIMEOUT_SECONDS;

            while (created < requested && Time.realtimeSinceStartup < deadline)
            {
                // 첫 번째 배식 대상은 항상 ServingMat에 남겨 녹화 목표를 바꾸지 않는다.
                string error = string.Empty;
                if (_counter != null &&
                    _counter.TryGetCurrentTrayOrderNumber(out _, out _) &&
                    TryPromotePlacedTrayToEatingCustomer(out error))
                {
                    created++;
                    yield return null;
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(error))
                {
                    Debug.LogWarning(
                        "[ServeModeEatingCustomerManager] 배경 식사 손님 준비 실패: " + error,
                        this);
                    break;
                }

                yield return new WaitForSeconds(PREPARATION_POLL_SECONDS);
            }

            if (created == 0)
            {
                Debug.LogWarning(
                    "[ServeModeEatingCustomerManager] 제한 시간 안에 배경 식사 손님을 " +
                    "준비하지 못했습니다. 서빙 목표는 그대로 유지합니다.",
                    this);
                yield break;
            }

            Debug.Log(
                $"[ServeModeEatingCustomerManager] 첫 서빙 녹화 환경 준비 완료 — " +
                $"음식 먹는 배경 손님 {created}명",
                this);
        }

        /// <summary>
        /// 방금 성공적으로 서빙한 손님과 트레이를 자연 식사/퇴장/회수 순환에 등록한다.
        /// Customer의 기본 식사 시간과 상태 전이는 수정하지 않는다.
        /// </summary>
        public void RegisterCompletedServe(Customer customer, ServingTray tray)
        {
            RegisterMeal(customer, tray);
        }

        private bool IsAutomatedServeRecording()
        {
            if (_recorder == null)
            {
                _recorder = GetComponent<TeleopEpisodeRecorder>();
            }

            return _recorder != null && _recorder.AutomateServeOnlyLoop;
        }

        private bool TryPromotePlacedTrayToEatingCustomer(out string error)
        {
            error = string.Empty;
            if (_counter == null)
            {
                _counter = GetComponent<ServingCounterManager>();
            }
            if (_station == null)
            {
                _station = Object.FindFirstObjectByType<TrayStation>();
            }

            if (_counter == null || _station == null)
            {
                error = "ServingCounterManager 또는 TrayStation이 없습니다.";
                return false;
            }

            PickupableItem[] placedTrays;
            try
            {
                placedTrays = ServeModeReflection.GetField<PickupableItem[]>(
                    _counter,
                    "_placedTrays");
            }
            catch (System.Exception exception)
            {
                error = "배선대 트레이 목록을 읽지 못했습니다: " +
                    exception.GetBaseException().Message;
                return false;
            }

            if (placedTrays == null || placedTrays.Length == 0)
            {
                error = "배선대 배치 자리가 구성되지 않았습니다.";
                return false;
            }

            int startIndex = UnityEngine.Random.Range(0, placedTrays.Length);
            for (int offset = 0; offset < placedTrays.Length; offset++)
            {
                int index = (startIndex + offset) % placedTrays.Length;
                PickupableItem trayItem = placedTrays[index];
                ServingTray tray = trayItem != null
                    ? trayItem.GetComponent<ServingTray>()
                    : null;
                TrayOrderTag tag = trayItem != null
                    ? trayItem.GetComponent<TrayOrderTag>()
                    : null;
                if (tray == null || tag == null || tag.Number <= 0)
                {
                    continue;
                }

                Customer customer = FindWaitingCustomer(tag.Number);
                if (customer == null)
                {
                    continue;
                }

                if (TryDeliverPreparedTray(
                        customer,
                        tray,
                        placedTrays,
                        index,
                        out error))
                {
                    return true;
                }

                return false;
            }

            // 아직 후속 주문 트레이가 완성되지 않은 정상 준비 상태다.
            return false;
        }

        private static Customer FindWaitingCustomer(int orderNumber)
        {
            foreach (Customer customer in
                     Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer != null &&
                    customer.State == CustomerState.WaitingForFood &&
                    customer.CurrentOrder != null &&
                    customer.CurrentOrder.Number == orderNumber)
                {
                    return customer;
                }
            }

            return null;
        }

        private bool TryDeliverPreparedTray(
            Customer customer,
            ServingTray tray,
            PickupableItem[] placedTrays,
            int placedIndex,
            out string error)
        {
            error = string.Empty;
            PickupableItem[] loadedItems = null;
            try
            {
                loadedItems = ServeModeReflection.GetField<PickupableItem[]>(
                    tray,
                    "_loadedItems");
                if (loadedItems == null)
                {
                    error = "트레이 적재 상태가 준비되지 않았습니다.";
                    return false;
                }

                var foodModels = new List<GameObject>();
                for (int index = 0; index < loadedItems.Length; index++)
                {
                    PickupableItem food = loadedItems[index];
                    if (food == null)
                    {
                        continue;
                    }

                    loadedItems[index] = null;
                    foodModels.Add(food.gameObject);
                    // 본편 ServingTray.TryServeFrom과 동일하게 줍기 컴포넌트만 제거하고
                    // 음식 모델 GameObject는 Customer.FinishMeal까지 남겨둔다.
                    Destroy(food);
                }

                if (foodModels.Count == 0)
                {
                    error = "완성 트레이에 음식 모델이 없습니다.";
                    return false;
                }

                placedTrays[placedIndex] = null;
                foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
                {
                    trayCollider.enabled = false;
                }

                ServeModeReflection.Invoke(tray, "PlaceTrayOnTable", customer);
                customer.CurrentOrder.Complete();
                customer.ReceiveMeal(tray.gameObject, foodModels);
                ServeModeReflection.SetField(
                    customer,
                    "_stateTimer",
                    UnityEngine.Random.Range(
                        Mathf.Max(15f, _minimumInitialEatingSeconds),
                        Mathf.Max(_minimumInitialEatingSeconds, _maximumInitialEatingSeconds)));
                ServeModeReflection.SetAutoProperty(
                    customer,
                    "State",
                    CustomerState.Eating);
                RegisterMeal(customer, tray);
                return true;
            }
            catch (System.Exception exception)
            {
                if (placedIndex >= 0 && placedIndex < placedTrays.Length &&
                    placedTrays[placedIndex] != null)
                {
                    placedTrays[placedIndex] = null;
                }

                if (tray != null)
                {
                    _counter.RecycleServedTrayToStack(tray);
                }

                error = "본편 식사 상태 구성 실패: " +
                    exception.GetBaseException().Message;
                return false;
            }
        }

        private void RegisterMeal(Customer customer, ServingTray tray)
        {
            if (customer == null || tray == null)
            {
                return;
            }

            for (int index = 0; index < _trackedMeals.Count; index++)
            {
                if (_trackedMeals[index].tray == tray)
                {
                    return;
                }
            }

            _trackedMeals.Add(new TrackedMeal
            {
                customer = customer,
                tray = tray,
                parentAtDelivery = tray.transform.parent,
            });
        }

        private void RecycleFinishedMeals()
        {
            for (int index = _trackedMeals.Count - 1; index >= 0; index--)
            {
                TrackedMeal meal = _trackedMeals[index];
                if (meal.tray == null)
                {
                    _trackedMeals.RemoveAt(index);
                    continue;
                }

                // 플레이어/다른 시스템이 먼저 치웠으면 소유권을 넘기고 자동 회수하지 않는다.
                if (meal.tray.transform.parent != meal.parentAtDelivery)
                {
                    _trackedMeals.RemoveAt(index);
                    continue;
                }

                bool mealInProgress = meal.customer != null &&
                    (meal.customer.State == CustomerState.Eating ||
                     (meal.customer.State == CustomerState.WaitingForFood &&
                      meal.customer.CurrentOrder != null &&
                      meal.customer.CurrentOrder.State == OrderState.Completed));
                if (mealInProgress)
                {
                    meal.finishedAt = -1f;
                    continue;
                }

                if (meal.finishedAt < 0f)
                {
                    meal.finishedAt = Time.time;
                    continue;
                }

                if (Time.time - meal.finishedAt < _emptyTrayRecycleDelaySeconds)
                {
                    continue;
                }

                if (_counter != null && _counter.RecycleServedTrayToStack(meal.tray))
                {
                    _trackedMeals.RemoveAt(index);
                }
            }
        }
    }
}
