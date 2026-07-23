using System.Collections;
using System.Collections.Generic;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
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
    /// </summary>
    public class ServeModeWrongServeHandler : MonoBehaviour
    {
        [Tooltip("잘못된 메뉴를 받은 손님이 먹는 시간(초) — 이후 화내며 즉시 퇴장")]
        [SerializeField] private float _wrongMealEatSeconds = 3f;

        [Tooltip("화난 손님 주변에서 트레이 든 행위자를 찾는 반경(m) — 본편 서빙 반경(2.5m)보다 약간 여유")]
        [SerializeField] private float _actorSearchRadius = 3f;

        // 매 프레임 전수 탐색을 피하기 위한 폴링 주기 — 화남 리액션 유지 시간(2초)보다 충분히 짧다
        private const float POLL_INTERVAL = 0.1f;

        // 직전 폴에서 화남 상태였던 손님들 — 상승 에지(새로 화남) 검출용
        private HashSet<Customer> _grumblingPrev = new HashSet<Customer>();
        private HashSet<Customer> _grumblingNow = new HashSet<Customer>();

        private IEnumerator Start()
        {
            var wait = new WaitForSeconds(POLL_INTERVAL);
            while (true)
            {
                PollGrumbles();
                yield return wait;
            }
        }

        /// <summary>이번 폴에서 새로 화남이 켜진(=방금 오배식을 당한) 손님을 찾아 강제 전달을 시도한다.</summary>
        private void PollGrumbles()
        {
            _grumblingNow.Clear();
            foreach (Customer customer in Object.FindObjectsByType<Customer>(FindObjectsSortMode.None))
            {
                if (!customer.IsGrumbling)
                {
                    continue;
                }
                _grumblingNow.Add(customer);

                if (!_grumblingPrev.Contains(customer))
                {
                    TryForceDeliver(customer);
                }
            }

            // 두 집합을 맞바꿔 재사용한다 (매 폴 새 컬렉션 할당 방지)
            (_grumblingPrev, _grumblingNow) = (_grumblingNow, _grumblingPrev);
        }

        /// <summary>화남 신호의 원인인 '음식 실린 트레이를 든 최근접 행위자'를 찾아 트레이를 강제 전달한다.</summary>
        private void TryForceDeliver(Customer customer)
        {
            Actor server = null;
            ServingTray heldTray = null;
            float bestSqrDistance = _actorSearchRadius * _actorSearchRadius;

            foreach (Actor actor in Object.FindObjectsByType<Actor>(FindObjectsSortMode.None))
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
            ServeModeReflection.SetAutoProperty(customer, "State", CustomerState.Eating);
            ServeModeReflection.SetField(customer, "_stateTimer", float.MaxValue);
            StartCoroutine(FinishWrongMeal(customer));

            Debug.Log($"[ServeModeWrongServeHandler] 오배식 전달: {foods.Count}품목 → {customer.name} — {_wrongMealEatSeconds}초 식사 후 화내며 퇴장 예정");
        }

        /// <summary>잠깐 먹은 뒤: 주문 취소(결제 없음) → 화남 연출 → 즉시 퇴장.</summary>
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
