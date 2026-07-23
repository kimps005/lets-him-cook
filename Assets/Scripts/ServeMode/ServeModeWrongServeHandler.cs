using System.Collections;
using System.Collections.Generic;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 기존 게임플레이가 실제 오서빙을 확정한 순간의 관찰 근거다.
    /// Unity 객체는 런타임 연결용이며 recorder는 안정 문자열과 번호만 DTO로 복사해야 한다.
    /// </summary>
    public sealed class ServeModeWrongServeEvidence
    {
        public ServeModeWrongServeEvidence(
            string reason,
            Customer customer,
            ServingTray tray,
            Actor server,
            int expectedOrderNumber,
            int trayOrderNumber)
        {
            Reason = reason ?? string.Empty;
            Customer = customer;
            Tray = tray;
            Server = server;
            ExpectedOrderNumber = expectedOrderNumber;
            TrayOrderNumber = trayOrderNumber;
            CustomerName = customer != null ? customer.name : string.Empty;
            TrayName = tray != null ? tray.name : string.Empty;
        }

        /// <summary>정규화된 오서빙 원인이다.</summary>
        public string Reason { get; }

        /// <summary>오서빙을 받은 손님 런타임 참조다.</summary>
        public Customer Customer { get; }

        /// <summary>실제로 전달된 트레이 런타임 참조다.</summary>
        public ServingTray Tray { get; }

        /// <summary>트레이를 전달한 행위자다. 번호 불일치 사후 감지에서는 null일 수 있다.</summary>
        public Actor Server { get; }

        /// <summary>손님의 실제 주문 번호다.</summary>
        public int ExpectedOrderNumber { get; }

        /// <summary>트레이 번호표 값이며 번호표가 없으면 NUMBER_NONE이다.</summary>
        public int TrayOrderNumber { get; }

        /// <summary>이벤트 시점에 복사한 손님 이름이다.</summary>
        public string CustomerName { get; }

        /// <summary>이벤트 시점에 복사한 트레이 이름이다.</summary>
        public string TrayName { get; }
    }

    /// <summary>
    /// 서빙 모드 오배식 전달 처리 — 본편은 주문과 다른 트레이를 내밀면 손님이 거절하고
    /// (트레이가 손에 남음) 인내심만 깎이지만, 서빙 모드에서는 손님이 일단 받아서
    /// 잠깐 먹은 뒤 화내며 곧바로 퇴장한다. 결제는 없고 빈 트레이만 테이블에 남는다.
    ///
    /// 구현: 본편 ServingTray.TryServeFrom이 오답 판정 시 켜는 화남 리액션(IsGrumbling)의
    /// 상승 에지를 폴링으로 감지하고, 그 순간 근처에서 음식 실린 트레이를 든 행위자를 찾아
    /// 강제 전달한다. 기존 코드 무수정 원칙 — 배치/퇴장은 본편 private 메서드
    /// (PlaceTrayOnTable/BecomeAngry/BeginLeaving)를 리플렉션으로 호출해 본편 규약을 재사용한다.
    /// 사람 서빙(F키)과 AI 서빙(InteractionSystem.Serve) 모두 같은 판정을 지나므로 양쪽에 적용된다.
    ///
    /// 번호 기준 판정 추가: 본편 서빙 판정은 음식 구성만 비교하고 번호표를 보지 않아,
    /// 같은 메뉴를 주문한 두 손님에게 번호가 다른 트레이를 줘도 정상 결제된다.
    /// 서빙 모드에서는 "번호가 곧 주문의 정체"이므로, 전달된 트레이의 번호표가 손님의
    /// 주문 번호와 다르면 — 구성이 맞아 본편 서빙이 성공했더라도 — 오배식으로 취급한다
    /// (식사 시작 에지를 감지해 결제 경로를 차단하고 화내며 퇴장시킨다).
    /// </summary>
    public class ServeModeWrongServeHandler : MonoBehaviour
    {
        public const string REASON_WRONG_FOOD = "wrong_food";
        public const string REASON_TRAY_NUMBER_MISMATCH = "tray_number_mismatch";

        [Tooltip("잘못된 메뉴를 받은 손님이 먹는 시간(초) — 이후 화내며 즉시 퇴장")]
        [SerializeField] private float _wrongMealEatSeconds = 3f;

        [Tooltip("화난 손님 주변에서 트레이 든 행위자를 찾는 반경(m) — 본편 서빙 반경(2.5m)보다 약간 여유")]
        [SerializeField] private float _actorSearchRadius = 3f;

        // 매 프레임 전수 탐색을 피하기 위한 폴링 주기 — 화남 리액션 유지 시간(2초)보다 충분히 짧다
        private const float POLL_INTERVAL = 0.1f;

        // 직전 폴에서 화남 상태였던 손님들 — 상승 에지(새로 화남) 검출용
        private HashSet<Customer> _grumblingPrev = new HashSet<Customer>();
        private HashSet<Customer> _grumblingNow = new HashSet<Customer>();

        // 직전 폴에서 식사(Eating) 상태였던 손님들 — 식사 시작 에지(번호 검사 시점) 검출용
        private HashSet<Customer> _eatingPrev = new HashSet<Customer>();
        private HashSet<Customer> _eatingNow = new HashSet<Customer>();

        // 이미 오배식 처리(퇴장 예약)된 손님들 — 두 판정 경로의 중복 처리 방지
        private readonly HashSet<Customer> _handled = new HashSet<Customer>();

        // 식사 중인 손님 → 받은 트레이. 손님이 떠나는 순간 트레이 잔여 음식을 전부 정리해
        // "떠난 자리에는 무조건 빈 트레이만 남는다"를 모든 경로(정상/오배식/마감 퇴장)에 보장한다.
        // (트레이 참조는 식사 시작 때 잡아둔다 — 퇴장 처리(FinishMeal)가 손님의 참조를 지우기 때문)
        private readonly Dictionary<Customer, GameObject> _eatingTrays = new Dictionary<Customer, GameObject>();
        private readonly List<Customer> _finishedEaters = new List<Customer>(); // 순회 중 제거용 임시 목록

        /// <summary>
        /// 트레이 전달과 Eating 상태 봉인까지 끝나 실제 오서빙이 확정됐을 때 발생한다.
        /// </summary>
        public event System.Action<ServeModeWrongServeEvidence> WrongServeConfirmed;

        private IEnumerator Start()
        {
            var wait = new WaitForSeconds(POLL_INTERVAL);
            while (true)
            {
                PollGrumbles();
                yield return wait;
            }
        }

        /// <summary>
        /// 손님 상태를 폴링해 두 가지 에지를 처리한다:
        /// ① 새로 화남(IsGrumbling) = 구성 불일치로 거절당한 직후 → 강제 전달
        /// ② 새로 식사 시작(Eating) = 본편 서빙 성공 직후 → 트레이 번호표 검사
        /// </summary>
        private void PollGrumbles()
        {
            _grumblingNow.Clear();
            _eatingNow.Clear();
            foreach (Customer customer in UnityEngine.Object.FindObjectsByType<Customer>(
                         FindObjectsSortMode.None))
            {
                if (customer.IsGrumbling)
                {
                    _grumblingNow.Add(customer);
                    if (!_grumblingPrev.Contains(customer))
                    {
                        TryForceDeliver(customer);
                    }
                }

                if (customer.State == CustomerState.Eating)
                {
                    _eatingNow.Add(customer);
                    if (!_eatingPrev.Contains(customer))
                    {
                        RegisterEatingTray(customer);
                        CheckServedTrayNumber(customer);
                    }
                }
            }

            // 집합들을 맞바꿔 재사용한다 (매 폴 새 컬렉션 할당 방지)
            (_grumblingPrev, _grumblingNow) = (_grumblingNow, _grumblingPrev);
            (_eatingPrev, _eatingNow) = (_eatingNow, _eatingPrev);

            CleanTraysOfFinishedEaters();

            // 파괴된(퇴장 완료) 손님 참조 정리 — 처리 목록이 무한히 자라지 않게 한다
            _handled.RemoveWhere(customer => customer == null);
        }

        /// <summary>식사를 시작한 손님과 받은 트레이의 짝을 기록한다 (퇴장 시 잔여물 정리용).</summary>
        private void RegisterEatingTray(Customer customer)
        {
            if (_eatingTrays.ContainsKey(customer))
            {
                return;
            }
            try
            {
                GameObject tray = ServeModeReflection.GetField<GameObject>(customer, "_deliveredTray");
                if (tray != null)
                {
                    _eatingTrays.Add(customer, tray);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServeModeWrongServeHandler] 식사 트레이 추적 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
            }
        }

        /// <summary>
        /// 식사가 끝나(상태가 Eating에서 벗어나거나 손님이 사라짐) 떠나는 손님의 트레이에서
        /// 잔여 음식을 전부 정리한다 — 주문 외 초과 품목(예: 세트 트레이를 단품 손님에게 서빙)도
        /// "다 먹은 것"으로 처리되어, 어떤 경로로 떠나든 테이블에는 항상 빈 트레이만 남는다.
        /// </summary>
        private void CleanTraysOfFinishedEaters()
        {
            _finishedEaters.Clear();
            foreach (KeyValuePair<Customer, GameObject> pair in _eatingTrays)
            {
                if (pair.Key == null || pair.Key.State != CustomerState.Eating)
                {
                    CleanLeftoverFoods(pair.Value);
                    _finishedEaters.Add(pair.Key);
                }
            }
            foreach (Customer finished in _finishedEaters)
            {
                _eatingTrays.Remove(finished);
            }
        }

        /// <summary>
        /// 방금 식사를 시작한 손님의 트레이 번호표를 검사한다 — 번호가 주문 번호와 다르면
        /// (음식 구성이 맞아 본편 서빙이 성공했더라도) 오배식으로 취급한다:
        /// 본편 결제 경로(UpdateEating 타이머 만료)를 봉인하고 잠깐 먹은 뒤 화내며 퇴장시킨다.
        /// </summary>
        private void CheckServedTrayNumber(Customer customer)
        {
            if (_handled.Contains(customer) || customer.CurrentOrder == null)
            {
                return; // 이미 오배식(구성 불일치) 경로로 처리된 손님이거나 검사 불가
            }

            try
            {
                GameObject deliveredTray = ServeModeReflection.GetField<GameObject>(customer, "_deliveredTray");
                TrayOrderTag tag = deliveredTray != null ? deliveredTray.GetComponent<TrayOrderTag>() : null;
                if (tag == null || tag.Number == customer.CurrentOrder.Number)
                {
                    return; // 번호 일치(정상 서빙) 또는 번호표 없음 — 본편 흐름(식사 후 결제)에 맡긴다
                }

                _handled.Add(customer);
                ServeModeReflection.SetField(customer, "_stateTimer", float.MaxValue); // 결제·자연 퇴장 차단
                StartCoroutine(FinishWrongMeal(customer));
                RaiseWrongServeConfirmed(
                    REASON_TRAY_NUMBER_MISMATCH,
                    customer,
                    deliveredTray.GetComponent<ServingTray>(),
                    null,
                    customer.CurrentOrder.Number,
                    tag.Number);
                Debug.Log($"[ServeModeWrongServeHandler] 번호 불일치 서빙: 트레이 No.{tag.Number} → " +
                          $"주문 #{customer.CurrentOrder.Number} ({customer.name}) — 오배식 취급, 화내며 퇴장 예정");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServeModeWrongServeHandler] 번호 검사 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
            }
        }

        /// <summary>화남 신호의 원인인 '음식 실린 트레이를 든 최근접 행위자'를 찾아 트레이를 강제 전달한다.</summary>
        private void TryForceDeliver(Customer customer)
        {
            Actor server = null;
            ServingTray heldTray = null;
            float bestSqrDistance = _actorSearchRadius * _actorSearchRadius;

            foreach (Actor actor in UnityEngine.Object.FindObjectsByType<Actor>(
                         FindObjectsSortMode.None))
            {
                if (!actor.IsHoldingItem)
                {
                    continue;
                }
                ServingTray tray = actor.HeldItem.GetComponent<ServingTray>();
                if (tray == null || !HasAnyLoadedItem(tray))
                {
                    continue; // 빈 트레이는 본편도 화냄 처리를 하지 않는다 — 전달 대상 아님
                }

                Vector3 delta = customer.transform.position - actor.transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude <= bestSqrDistance)
                {
                    bestSqrDistance = delta.sqrMagnitude;
                    server = actor;
                    heldTray = tray;
                }
            }

            if (server == null)
            {
                return; // 트레이 없이 화만 난 상황(이론상) — 본편 기본 반응(인내심 차감)에 맡긴다
            }

            try
            {
                DeliverWrongTray(server, heldTray, customer);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServeModeWrongServeHandler] 오배식 전달 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
            }
        }

        /// <summary>
        /// 본편 TryServeFrom의 성공 경로와 같은 절차로 트레이를 손님 앞 테이블에 놓되,
        /// 주문 완료(Complete) 대신 '먹고 화내며 퇴장' 시나리오로 이어간다.
        /// </summary>
        private void DeliverWrongTray(Actor server, ServingTray tray, Customer customer)
        {
            // 트레이를 손에서 내려 테이블에 배치 — 콜라이더는 본편 규약대로 배치 전에 끈다
            // (식사 중 회수 방지 + 상판 감지 레이캐스트가 트레이에 막히지 않게)
            server.TakeHeldItem();
            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = false;
            }
            ServeModeReflection.Invoke(tray, "PlaceTrayOnTable", customer);

            // 실린 음식들은 장식 모형이 된다 — 본편 서빙과 동일하게 PickupableItem만 제거
            var loadedItems = ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
            var foods = new List<GameObject>(loadedItems.Length);
            for (int i = 0; i < loadedItems.Length; i++)
            {
                if (loadedItems[i] == null)
                {
                    continue;
                }
                foods.Add(loadedItems[i].gameObject);
                Destroy(loadedItems[i]);
                loadedItems[i] = null;
            }

            // 트레이/음식 정리 책임을 손님에게 넘긴다 — 퇴장 시 FinishMeal이 음식 모형을 지우고
            // 트레이 콜라이더를 되살려 '빈 트레이만 테이블에 남는' 상태를 만든다
            customer.ReceiveMeal(tray.gameObject, foods);

            // 식사 상태로 전환하되 타이머를 크게 잡아, 본편 UpdateEating이 스스로
            // 결제·퇴장하지 못하게 막는다 — 마무리는 아래 코루틴이 담당한다
            _handled.Add(customer); // 식사 시작 에지의 번호 검사가 중복 개입하지 않도록 선등록
            ServeModeReflection.SetAutoProperty(customer, "State", CustomerState.Eating);
            ServeModeReflection.SetField(customer, "_stateTimer", float.MaxValue);
            StartCoroutine(FinishWrongMeal(customer));

            TrayOrderTag deliveredTag = tray.GetComponent<TrayOrderTag>();
            RaiseWrongServeConfirmed(
                REASON_WRONG_FOOD,
                customer,
                tray,
                server,
                customer.CurrentOrder != null ? customer.CurrentOrder.Number : -1,
                deliveredTag != null ? deliveredTag.Number : TrayOrderTag.NUMBER_NONE);
            Debug.Log($"[ServeModeWrongServeHandler] 오배식 전달: {foods.Count}품목 → {customer.name} — {_wrongMealEatSeconds}초 식사 후 화내며 퇴장 예정");
        }

        /// <summary>오서빙 확정 근거를 한 번의 구조화 이벤트로 발행한다.</summary>
        private void RaiseWrongServeConfirmed(
            string reason,
            Customer customer,
            ServingTray tray,
            Actor server,
            int expectedOrderNumber,
            int trayOrderNumber)
        {
            WrongServeConfirmed?.Invoke(new ServeModeWrongServeEvidence(
                reason,
                customer,
                tray,
                server,
                expectedOrderNumber,
                trayOrderNumber));
        }

        /// <summary>잠깐 먹은 뒤: 주문 취소(결제 없음) → 화남 연출 → 즉시 퇴장.
        /// (트레이 잔여 음식은 식사 종료 공통 규칙 CleanTraysOfFinishedEaters가 정리한다)</summary>
        private IEnumerator FinishWrongMeal(Customer customer)
        {
            yield return new WaitForSeconds(_wrongMealEatSeconds);

            // 그 사이 다른 경로(영업 마감 ForceLeave 등)로 이미 정리됐으면 관여하지 않는다
            if (customer == null || customer.State != CustomerState.Eating)
            {
                yield break;
            }

            customer.CurrentOrder?.Cancel();
            ServeModeReflection.Invoke(customer, "BecomeAngry");
            ServeModeReflection.Invoke(customer, "BeginLeaving");
            Debug.Log($"[ServeModeWrongServeHandler] {customer.name}: 잘못된 메뉴를 먹고 화내며 퇴장 (빈 트레이 남김)");
        }

        /// <summary>
        /// 퇴장한 손님의 트레이에 남은 음식을 정리한다 — "빈 트레이만 남기고 퇴장" 규약 유지.
        /// 본편 서빙 판정은 주문 품목이 트레이에 다 있으면 '초과 품목'이 있어도 통과시키므로
        /// (예: 세트 트레이를 버거 단품 손님에게 서빙 → 버거만 먹고 감튀·콜라가 남음),
        /// 먹어서 정리된 품목(FinishMeal) 외의 잔여 적재물을 여기서 지운다.
        /// 잔여 음식이 실린 채 트레이가 스택에 반납되면 다음 배식의 슬롯 배정이 밀리는 2차 문제도 예방.
        /// </summary>
        private static void CleanLeftoverFoods(GameObject tray)
        {
            ServingTray servingTray = tray != null ? tray.GetComponent<ServingTray>() : null;
            if (servingTray == null)
            {
                return;
            }

            try
            {
                var loadedItems = ServeModeReflection.GetField<PickupableItem[]>(servingTray, "_loadedItems");
                int cleaned = 0;
                for (int i = 0; i < loadedItems.Length; i++)
                {
                    if (loadedItems[i] == null)
                    {
                        continue;
                    }
                    Destroy(loadedItems[i].gameObject);
                    loadedItems[i] = null;
                    cleaned++;
                }
                if (cleaned > 0)
                {
                    Debug.Log($"[ServeModeWrongServeHandler] 잔여 음식 {cleaned}개 정리 — {servingTray.name} (주문 외 초과 적재분)");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[ServeModeWrongServeHandler] 잔여 음식 정리 실패 (본편 코드 구조 변경 가능성): {e.Message}");
            }
        }

        /// <summary>트레이에 음식이 하나라도 실려 있는지 — 본편 HasAnyLoadedItem과 같은 판정.</summary>
        private static bool HasAnyLoadedItem(ServingTray tray)
        {
            var loadedItems = ServeModeReflection.GetField<PickupableItem[]>(tray, "_loadedItems");
            for (int i = 0; i < loadedItems.Length; i++)
            {
                if (loadedItems[i] != null)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
