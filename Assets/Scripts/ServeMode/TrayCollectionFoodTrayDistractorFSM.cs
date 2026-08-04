using AI.Teleop;
using Data;
using Gameplay;
using System.Collections.Generic;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 트레이 수거 녹화 장면에 "손님 앞 음식이 담긴 트레이" 배경 사례를 추가한다.
    /// 기존 ServeModeBootstrap과 녹화 씬은 수정하지 않고 자동으로 붙으며, 준비되는
    /// 장면을 음식 트레이 있음/없음으로 번갈아 구성한다. 음식 트레이는 식사 중 상태라
    /// 빈 트레이 수거 oracle 후보에 포함되지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrayCollectionFoodTrayDistractorFSM : MonoBehaviour
    {
        [Header("장면 다양성")]
        [Min(1)]
        [SerializeField] private int _maxFoodTrayCustomers = 2;
        [Min(90f)]
        [SerializeField] private float _minimumEatingSeconds = 180f;
        [Min(90f)]
        [SerializeField] private float _maximumEatingSeconds = 240f;

        private ServeModeBootstrap _bootstrap;
        private ServingCounterManager _counter;
        private ServeModeRoleBindings _roleBindings;
        private TeleopEpisodeRecorder _recorder;
        private bool _handledCurrentReadyCycle;
        private bool _nextScenarioIncludesFoodTray = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallForCollectRecordingScene()
        {
            TeleopEpisodeRecorder recorder =
                Object.FindFirstObjectByType<TeleopEpisodeRecorder>();
            ServeModeBootstrap bootstrap =
                Object.FindFirstObjectByType<ServeModeBootstrap>();
            if (recorder == null || bootstrap == null ||
                !recorder.AutomateCollectOnlyLoop ||
                bootstrap.GetComponent<TrayCollectionFoodTrayDistractorFSM>() != null)
            {
                return;
            }

            bootstrap.gameObject.AddComponent<TrayCollectionFoodTrayDistractorFSM>();
        }

        private void Awake()
        {
            ResolveReferences();
        }

        private void Update()
        {
            if (!ResolveReferences() || !_recorder.AutomateCollectOnlyLoop)
            {
                return;
            }

            bool scenarioReady;
            try
            {
                scenarioReady = ServeModeReflection.GetField<bool>(
                    _bootstrap,
                    "_collectScenarioReady");
            }
            catch (System.Exception exception)
            {
                Debug.LogError(
                    "[TrayCollectionFoodTrayDistractorFSM] 수거 장면 준비 상태를 읽지 " +
                    "못했습니다: " + exception.GetBaseException().Message,
                    this);
                enabled = false;
                return;
            }

            if (!scenarioReady)
            {
                _handledCurrentReadyCycle = false;
                return;
            }
            if (_handledCurrentReadyCycle)
            {
                return;
            }

            _handledCurrentReadyCycle = true;
            if (!TrySuspendBackgroundOrderDispatcher(out string dispatcherError))
            {
                Debug.LogWarning(
                    "[TrayCollectionFoodTrayDistractorFSM] 배경 주문 자동 배식을 " +
                    "중단하지 못해 음식 트레이 장면을 건너뜁니다: " + dispatcherError,
                    this);
                return;
            }

            bool includeFoodTray = _nextScenarioIncludesFoodTray;
            _nextScenarioIncludesFoodTray = !_nextScenarioIncludesFoodTray;
            if (!includeFoodTray)
            {
                Debug.Log(
                    "[TrayCollectionFoodTrayDistractorFSM] 이번 장면: 음식 트레이 없는 " +
                    "배경 손님 구성",
                    this);
                return;
            }

            AddFoodTrayCustomers();
        }

        private bool TrySuspendBackgroundOrderDispatcher(out string error)
        {
            try
            {
                Coroutine dispatcher = ServeModeReflection.GetField<Coroutine>(
                    _counter,
                    "_dispatcher");
                if (dispatcher != null)
                {
                    _counter.StopCoroutine(dispatcher);
                }

                Queue<Order> pendingOrders =
                    ServeModeReflection.GetField<Queue<Order>>(
                        _counter,
                        "_pendingServeOrders");
                pendingOrders.Clear();
                ServeModeReflection.SetField(_counter, "_dispatcher", null);
                error = string.Empty;
                return true;
            }
            catch (System.Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        private bool ResolveReferences()
        {
            if (_bootstrap == null)
            {
                _bootstrap = GetComponent<ServeModeBootstrap>();
            }
            if (_counter == null)
            {
                _counter = GetComponent<ServingCounterManager>();
            }
            if (_roleBindings == null)
            {
                _roleBindings = Object.FindFirstObjectByType<ServeModeRoleBindings>();
            }
            if (_recorder == null)
            {
                _recorder = GetComponent<TeleopEpisodeRecorder>();
            }
            return _bootstrap != null && _counter != null &&
                _roleBindings != null && _recorder != null;
        }

        private void AddFoodTrayCustomers()
        {
            var candidates = new List<Customer>();
            foreach (Customer customer in
                     Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (customer != null &&
                    customer.State == CustomerState.WaitingForFood &&
                    customer.CurrentOrder != null &&
                    !customer.name.StartsWith("TrayCollectionPlacementProxy_"))
                {
                    candidates.Add(customer);
                }
            }

            if (candidates.Count == 0)
            {
                Debug.LogWarning(
                    "[TrayCollectionFoodTrayDistractorFSM] 음식 트레이를 놓을 배경 " +
                    "손님이 없습니다.",
                    this);
                return;
            }

            Shuffle(candidates);
            int maximum = Mathf.Min(
                Mathf.Max(1, _maxFoodTrayCustomers),
                candidates.Count);
            int requested = UnityEngine.Random.Range(1, maximum + 1);
            int created = 0;
            for (int index = 0; index < requested; index++)
            {
                if (!TryCreateFoodTrayForCustomer(candidates[index], out string error))
                {
                    Debug.LogWarning(
                        $"[TrayCollectionFoodTrayDistractorFSM] 음식 트레이 " +
                        $"{index + 1}/{requested} 배치 실패: {error}",
                        this);
                    continue;
                }
                created++;
            }

            Debug.Log(
                $"[TrayCollectionFoodTrayDistractorFSM] 이번 장면: 배경 손님 " +
                $"{created}명 앞에 음식 트레이 배치 (요청 {requested}개)",
                this);
        }

        private bool TryCreateFoodTrayForCustomer(
            Customer customer,
            out string error)
        {
            error = string.Empty;
            if (customer == null || customer.CurrentOrder == null)
            {
                error = "손님 또는 주문 정보가 없습니다.";
                return false;
            }

            AI_Movement movement = _roleBindings.TeleopWorkerRig;
            AIActor actor = _roleBindings.TeleopWorkerActor;
            TrayStation station = Object.FindFirstObjectByType<TrayStation>();
            if (movement == null || actor == null || station == null)
            {
                error = "TeleopWorkerRig, AIActor 또는 TrayStation이 없습니다.";
                return false;
            }
            if (movement.IsHoldingItem)
            {
                error = "AI 직원의 손이 비어 있지 않습니다.";
                return false;
            }

            ActionResult takeResult = station.TakeTrayFrom(actor);
            if (!takeResult.Success)
            {
                error = "트레이 스택에서 배경용 트레이를 꺼내지 못했습니다: " +
                    takeResult.FailReason;
                return false;
            }

            PickupableItem trayItem = movement.TakeHeldItem();
            ServingTray tray = trayItem != null
                ? trayItem.GetComponent<ServingTray>()
                : null;
            if (tray == null)
            {
                error = "TrayStation이 반환한 물체가 ServingTray가 아닙니다.";
                return false;
            }

            try
            {
                var menus = new List<MenuItemData>(customer.CurrentOrder.Items);
                ServeModeReflection.Invoke(_counter, "LoadFoods", tray, menus);
                PickupableItem[] loadedItems =
                    ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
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
                    Destroy(food);
                }

                if (foodModels.Count == 0)
                {
                    _counter.RecycleServedTrayToStack(tray);
                    error = "주문 메뉴의 음식 모형을 트레이에 만들지 못했습니다.";
                    return false;
                }

                foreach (Collider trayCollider in
                         tray.GetComponentsInChildren<Collider>())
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
                        Mathf.Max(90f, _minimumEatingSeconds),
                        Mathf.Max(_minimumEatingSeconds, _maximumEatingSeconds)));
                ServeModeReflection.SetAutoProperty(
                    customer,
                    "State",
                    CustomerState.Eating);
                return true;
            }
            catch (System.Exception exception)
            {
                _counter.RecycleServedTrayToStack(tray);
                error = "본편 음식 트레이 구성 실패: " +
                    exception.GetBaseException().Message;
                return false;
            }
        }

        private static void Shuffle(List<Customer> values)
        {
            for (int index = values.Count - 1; index > 0; index--)
            {
                int swapIndex = UnityEngine.Random.Range(0, index + 1);
                (values[index], values[swapIndex]) =
                    (values[swapIndex], values[index]);
            }
        }
    }
}
