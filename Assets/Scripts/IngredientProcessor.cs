using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Scripts
{
    /// <summary>
    /// 재료 가공대 상호작용 (도마 썰기, 그릴 굽기, 튀김기, 히터 포장 등 공용).
    /// 가공 가능한 재료를 손에 들고 가공대 근처에서 상호작용 키(F)를 누르면 가공대 위에 올려놓는다.
    /// 동시에 여러 개(_capacity)를 올려 병렬로 가공할 수 있으며, 슬롯별 배치 지점(_slotAnchors)을 지정한다.
    /// - 기본(홀드) 모드: 키를 계속 꾹 누르고 있으면 일정 시간 후 가공 완료 (도마)
    /// - 자동 모드(_autoProcess): 올려놓기만 하면 연출과 함께 자동으로 진행되어 완료 (그릴/튀김기)
    /// - 재입력 모드(_processOnPress): 올린 뒤 빈손으로 F를 다시 누르면 가장 먼저 올린 것부터 즉시 완료 (히터 포장)
    /// 가공이 끝나면 원물이 결과 프리팹(썰린/구운 재료)으로 교체되고, 결과물은 다시 주울 수 있다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작해
    /// "되돌려놓은 완성품을 같은 F로 곧바로 도로 집는" 이중 처리를 방지한다.
    /// (ServingTray / BurgerAssembler와 동일 규약)
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class IngredientProcessor : MonoBehaviour
    {
        /// <summary>원물 이름 접두사와 가공 결과 프리팹의 매핑 한 쌍.</summary>
        [System.Serializable]
        public struct Recipe
        {
            [Tooltip("손에 든 아이템 이름이 이 접두사로 시작하면 가공할 수 있다 (예: cheese, onion)")]
            public string sourceNamePrefix;

            [Tooltip("가공 완료 시 가공대 위에 생성될 프리팹")]
            [FormerlySerializedAs("slicedPrefab")]
            public GameObject resultPrefab;

            [Tooltip("가공 1회당 산출 개수 (0 이하면 1개로 처리) — 여러 개면 가공대 위에 쌓여서 나온다")]
            public int resultCount;
        }

        /// <summary>가공 중인 재료 1건 — 실물, 진행 시간, 점유한 슬롯 번호를 함께 추적한다.</summary>
        private class ProcessingSlot
        {
            public PickupableItem item;
            public float timer;
            public int anchorIndex;
        }

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        [Tooltip("가공에 걸리는 시간(초) — 홀드 모드에서는 F를 누르고 있어야 하는 시간, 자동 모드에서는 올린 뒤 완료까지의 시간")]
        [FormerlySerializedAs("_cutHoldSeconds")]
        [SerializeField] private float _processHoldSeconds = 1.5f;

        [Tooltip("체크하면 F로 올려놓기만 해도 자동으로 가공이 진행된다 (그릴 등) — 끄면 F를 꾹 눌러야 한다 (도마 등)")]
        [SerializeField] private bool _autoProcess;

        [Tooltip("체크하면 자동/홀드 진행 없이, 올린 뒤 빈손으로 F를 다시 누를 때 가장 오래된 것부터 즉시 가공된다 (히터 포장 등)")]
        [SerializeField] private bool _processOnPress;

        [Header("배치 설정")]
        [Tooltip("동시에 올려 가공할 수 있는 최대 개수")]
        [SerializeField] private int _capacity = 1;

        [Tooltip("재료가 놓일 가공대 위 지점 (비워두면 가공대 자신의 위치 + 위로 0.05m)")]
        [SerializeField] private Transform _itemAnchor;

        [Tooltip("슬롯별 재료 배치 지점 — 한 지점에는 재료/완성품이 하나만 놓인다 (비워두면 기본 지점 사용)")]
        [SerializeField] private Transform[] _slotAnchors;

        [Tooltip("슬롯 앵커 없이 용량이 2 이상일 때, 기본 지점에서 가로로 가상 슬롯을 펼치는 간격(m) — 도마 등")]
        [SerializeField] private float _virtualSlotSpacing = 0.3f;

        [Tooltip("가공 결과물이 놓일 지점 (비워두면 재료 지점과 동일) — 히터처럼 투입/산출 위치를 나눌 때 사용")]
        [SerializeField] private Transform _resultAnchor;

        [Tooltip("결과물 배치 지점들 — 여러 개면 완료 순서대로 돌아가며 사용한다 (비워두면 단일 결과 지점 사용)")]
        [SerializeField] private Transform[] _resultAnchors;

        [Header("가공 레시피")]
        [FormerlySerializedAs("_cuttables")]
        [SerializeField] private Recipe[] _recipes;

        [Tooltip("결과물 이름 앞에 붙일 접두사 (예: Sliced_, Cooked_) — 원물 매핑과의 재매칭 방지")]
        [SerializeField] private string _resultNamePrefix = "Processed_";

        [Header("가공 중 연출")]
        [SerializeField] private float _shakeAngle = 8f;
        [SerializeField] private float _shakeSpeed = 40f;

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(TryPlaceFrom)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera; // 조준 슬롯 선택용 (튀김기 바스켓 3개 등)
        private Vector3 _virtualSlotAxis = Vector3.right; // 가상 슬롯을 펼 월드 축 — Start에서 긴 축으로 결정
        private readonly List<ProcessingSlot> _slots = new List<ProcessingSlot>(); // 올린 순서 유지 (FIFO)
        private PickupableItem[] _resultOccupants; // 결과 지점별 점유물 — 집어가기 전까지 그 자리를 막는다
        private PickupableItem[] _anchorResultOccupants; // 슬롯 앵커 위에 남은 완성품 — 치우기 전까지 그 슬롯에 새 재료를 못 올린다

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱

            // 가상 슬롯 축: 가공대 월드 바운드에서 수평으로 긴 쪽 —
            // 도마처럼 회전/비균등 스케일된 오브젝트도 항상 "가로"로 나란히 펴진다
            Renderer stationRenderer = GetComponentInChildren<Renderer>();
            if (stationRenderer != null && stationRenderer.bounds.size.z > stationRenderer.bounds.size.x)
            {
                _virtualSlotAxis = Vector3.forward;
            }

            _resultOccupants = new PickupableItem[_resultAnchors != null ? _resultAnchors.Length : 0];
            // 슬롯 앵커가 없으면 용량만큼 가상 슬롯을 쓴다 (도마처럼 앵커 없이 여러 개 올리는 가공대)
            _anchorResultOccupants = new PickupableItem[
                _slotAnchors != null && _slotAnchors.Length > 0 ? _slotAnchors.Length : Mathf.Max(1, _capacity)];

            // 방어적 검증: 레시피가 비어 있으면 가공대가 아무 일도 할 수 없으므로 경고 후 비활성화한다
            if (_recipes == null || _recipes.Length == 0)
            {
                Debug.LogWarning("[IngredientProcessor] 가공 레시피가 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (_itemPickup == null)
            {
                return;
            }

            // 자동 모드: 올려진 재료는 플레이어 위치/키 입력과 무관하게 계속 가공된다 (그릴에 올려두고 자리를 떠도 구워짐)
            if (_autoProcess)
            {
                AdvanceAllSlots();
            }

            // 플레이어가 가공대에서 멀어지면 가공 진행도를 리셋한다 (홀드 모드) / 상호작용도 불가
            Vector3 toPlayer = _itemPickup.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > _interactRange * _interactRange)
            {
                if (!_autoProcess)
                {
                    ResetProcessing();
                }
                return;
            }

            // F를 누른 순간: 손에 든 가공 가능한 재료를 가공대 위에 올린다 (AI와 같은 공용 함수 호출).
            // 재입력 모드에서는 올릴 것이 없을 때(빈손 등) 가장 오래된 재료를 즉시 가공한다.
            // 레시피 북이 펼쳐진 동안에는 F 투입/가공을 받지 않는다.
            // (위쪽 자동 가공은 플레이어 입력과 무관하므로 계속 진행된다)
            if (Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) && !Gameplay.RecipeBookUI.IsBookOpen)
            {
                // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 —
                // 줍기와 투입/되돌려놓기가 F 한 번에 동시 실행되는 이중 처리를 막는다
                if (_itemPickup.CurrentPickupCandidate != null)
                {
                    return;
                }

                bool placed = _playerActor != null && TryPlaceFrom(_playerActor, GetPlayerAimPoint()).Success;
                if (!placed && _processOnPress && _slots.Count > 0 && !IsAimingAtPickupable())
                {
                    FinishProcessing(_slots[0]);
                }
            }

            if (_autoProcess || _processOnPress)
            {
                return; // 자동/재입력 모드는 홀드 진행이 없다
            }

            // F를 꾹 누르는 동안: 가공 진행 (놓자마자 이어서 누르고 있으면 바로 가공 시작)
            if (_slots.Count > 0 && Input.GetKey(KeyBindings.ResolveInteract(_interactKey)) && !Gameplay.RecipeBookUI.IsBookOpen)
            {
                AdvanceAllSlots();
            }
            else
            {
                ResetProcessing();
            }
        }

        /// <summary>올려진 모든 재료의 가공 시간을 진행시키고, 완료된 것부터 결과물로 교체한다.</summary>
        private void AdvanceAllSlots()
        {
            // 완료 시 리스트에서 제거되므로 역순으로 순회한다
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                ProcessingSlot slot = _slots[i];
                slot.timer += Time.deltaTime;
                PlayProcessingShake(slot);

                if (slot.timer >= _processHoldSeconds)
                {
                    FinishProcessing(slot);
                }
            }
        }

        /// <summary>
        /// 재입력 모드에서 F가 "완성된 결과물 줍기"와 겹치지 않도록,
        /// 플레이어가 지금 줍기 가능한 아이템을 조준 중이면 가공 트리거를 양보한다.
        /// </summary>
        private bool IsAimingAtPickupable()
        {
            return _itemPickup.CurrentPickupCandidate != null;
        }

        /// <summary>
        /// 행위자(플레이어/AI)가 손에 든 재료를 가공대 위에 올린다 — F키와 AI 명령의 공용 진입점.
        /// 조준 지점(aimPoint)이 주어지면 그 지점에서 가장 가까운 빈 슬롯(튀김기 바스켓 등),
        /// 없으면(AI 경로) 첫 빈 슬롯에 올린다.
        /// 실패 사유: hand_empty(빈손) / station_full(용량 초과) / wrong_item(가공 불가 재료) /
        /// occupied(완성품 미수거로 빈 앵커 없음).
        /// </summary>
        public ActionResult TryPlaceFrom(Actor actor, Vector3? aimPoint = null)
        {
            if (!actor.IsHoldingItem)
            {
                return ActionResult.Fail(ActionResult.REASON_HAND_EMPTY);
            }

            // 이 가공대의 완성품을 든 채 가공대(또는 완성품을 빼낸 빈 자리)를 조준한 F:
            // 가공 투입이 아니라 "원래 있던 산출 자리(빈 곳)에 되돌려놓기"로 동작한다
            if (IsResultName(actor.HeldItem.name))
            {
                if (IsAimedForRestore(aimPoint))
                {
                    return TryRestoreResult(actor, actor.HeldItem, aimPoint);
                }

                // 되돌려놓기 실패 원인 추적용 진단 로그 — 재현 시 이 로그로 조준 대상/거리를 판별한다
                Debug.Log($"[IngredientProcessor] {name}: 되돌려놓기 조준 실패 — aimPoint={(aimPoint.HasValue ? aimPoint.Value.ToString("F2") : "없음")}, " +
                          $"held={actor.HeldItem.name}");
            }

            if (_slots.Count >= Mathf.Max(1, _capacity))
            {
                return ActionResult.Fail(ActionResult.REASON_STATION_FULL,
                    "동시 가공 한도 " + Mathf.Max(1, _capacity) + "개");
            }

            PickupableItem held = actor.HeldItem;
            Recipe recipe = FindRecipe(held.name);
            if (recipe.resultPrefab == null)
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM,
                    held.name + "은(는) 이 가공대에서 가공할 수 없음");
            }

            // 재료가 가공 중이거나 완성품이 아직 놓여 있는 앵커는 점유 상태 —
            // 빈 앵커가 하나도 없으면 완성품을 먼저 치워야 새 재료를 올릴 수 있다
            int freeAnchorIndex;
            if (!TryFindFreeAnchorIndex(aimPoint, out freeAnchorIndex))
            {
                return ActionResult.Fail(ActionResult.REASON_OCCUPIED, "완성품을 먼저 치워야 새 재료를 올릴 수 있음");
            }

            var slot = new ProcessingSlot
            {
                item = actor.TakeHeldItem(),
                timer = 0f,
                anchorIndex = freeAnchorIndex,
            };
            slot.item.transform.SetPositionAndRotation(GetSlotAnchorPosition(slot.anchorIndex), Quaternion.identity);
            AlignPlacedItemToSurface(slot);
            _slots.Add(slot);
            // 콜라이더는 줍기 시점에 꺼진 상태를 유지한다 — 에임 줍기 대상에서 제외되어
            // 가공용 F 홀드가 "다시 줍기"와 충돌하지 않는다.
            return ActionResult.Ok(held.name + " 투입 → " + _resultNamePrefix + recipe.resultPrefab.name, transform);
        }

        /// <summary>
        /// 재입력 모드(히터 포장) 전용: 가장 오래 올려져 있던 재료를 즉시 가공 완료한다.
        /// 실패 사유: nothing_to_process(올려진 재료 없음) / output_full(결과 선반 가득).
        /// </summary>
        public ActionResult TryProcessOldest()
        {
            if (!_processOnPress)
            {
                return ActionResult.Fail(ActionResult.REASON_WRONG_ITEM, "재입력(포장) 방식 가공대가 아님");
            }

            if (_slots.Count == 0)
            {
                return ActionResult.Fail(ActionResult.REASON_NOTHING_TO_PROCESS, "올려진 재료 없음");
            }

            return FinishProcessing(_slots[0])
                ? ActionResult.Ok("포장 완료", transform)
                : ActionResult.Fail(ActionResult.REASON_OUTPUT_FULL, "결과 선반이 가득 참 — 먼저 치워야 함");
        }

        /// <summary>
        /// 가공 중인 재료도, 아직 안 치운 완성품도 없는 빈 슬롯 앵커 번호를 찾는다.
        /// 조준 지점이 주어지면 빈 슬롯 중 수평으로 가장 가까운 곳, 없으면 첫 빈 슬롯.
        /// 모든 앵커가 점유 중이면 false — 완성품을 치우기 전까지 새 재료 배치가 막힌다.
        /// </summary>
        private bool TryFindFreeAnchorIndex(Vector3? aimPoint, out int freeIndex)
        {
            ReleaseTakenAnchorResults();
            freeIndex = -1;
            float bestSqrDistance = float.MaxValue;

            for (int index = 0; index < _anchorResultOccupants.Length; index++)
            {
                // 완성품이 아직 그 자리에 남아 있으면 점유 상태 (파괴된 점유물은 유니티 null 판정으로 자동 해제)
                if (_anchorResultOccupants[index] != null)
                {
                    continue;
                }

                bool occupied = false;
                foreach (ProcessingSlot slot in _slots)
                {
                    if (slot.anchorIndex == index)
                    {
                        occupied = true;
                        break;
                    }
                }
                if (occupied)
                {
                    continue;
                }

                if (!aimPoint.HasValue)
                {
                    freeIndex = index; // 조준 정보가 없으면(AI 경로) 첫 빈 슬롯
                    return true;
                }

                // 조준 지점에서 수평으로 가장 가까운 빈 슬롯을 고른다 (튀김기 바스켓 3개 등)
                Vector3 delta = GetSlotAnchorPosition(index) - aimPoint.Value;
                delta.y = 0f;
                float sqrDistance = delta.sqrMagnitude;
                if (sqrDistance < bestSqrDistance)
                {
                    bestSqrDistance = sqrDistance;
                    freeIndex = index;
                }
            }
            return freeIndex >= 0;
        }

        /// <summary>아이템 이름이 이 가공대가 만들어내는 완성품(묶음) 이름인지 판정한다.</summary>
        private bool IsResultName(string itemName)
        {
            foreach (Recipe recipe in _recipes)
            {
                if (recipe.resultPrefab != null &&
                    itemName.StartsWith(_resultNamePrefix + recipe.resultPrefab.name))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 되돌려놓기 F의 조준 판정.
        /// ① 이 가공대(자식 콜라이더 포함)를 직접 조준했으면 참 — 모든 가공대 공통 (기존 동작).
        /// ② 결과 선반(_resultAnchors)이 있는 가공대(감튀 히터)에 한해: 완성품을 빼낸 빈 자리를
        ///    조준하면 레이가 가공대가 아닌 주변 메시에 맞아 ①이 실패하므로,
        ///    "조준 지점이 결과 선반 자리에서 수평 0.35m 이내"면 참으로 보조 판정한다.
        /// 단, 서빙 트레이를 조준 중이면 트레이 적재 F에 양보하고, AI 경로(조준 없음)는 거짓이다.
        /// </summary>
        private bool IsAimedForRestore(Vector3? aimPoint)
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (hit.collider.transform.IsChildOf(transform))
            {
                return true; // 가공대 본체를 직접 조준 (기존 판정)
            }

            // 보조 판정은 결과 선반이 있는 가공대(히터)에만 — 도마/그릴/튀김기는 기존 동작 유지
            if (_resultAnchors == null || _resultAnchors.Length == 0 || !aimPoint.HasValue)
            {
                return false;
            }

            if (hit.collider.GetComponentInParent<ServingTray>() != null)
            {
                return false; // 트레이를 조준 중 — 트레이 적재가 우선
            }

            const float NEAR_RESULT_RADIUS_SQR = 0.35f * 0.35f;
            foreach (Transform resultAnchor in _resultAnchors)
            {
                if (resultAnchor == null)
                {
                    continue;
                }
                Vector3 delta = resultAnchor.position - aimPoint.Value;
                delta.y = 0f;
                if (delta.sqrMagnitude <= NEAR_RESULT_RADIUS_SQR)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 들고 온 완성품을 빈 산출 자리에 되돌려놓는다 — 결과 선반(배열/단일) 또는
        /// 슬롯 앵커(튀김 바스켓 등) 순으로 이 가공대의 산출 규약을 그대로 따른다.
        /// 실패 사유: output_full(결과 선반 가득) / occupied(빈 앵커 없음).
        /// </summary>
        private ActionResult TryRestoreResult(Actor actor, PickupableItem held, Vector3? aimPoint)
        {
            // ① 결과 지점 배열을 쓰는 가공대(히터 포장 선반 등): 빈 결과 지점에 되돌린다
            if (_resultAnchors != null && _resultAnchors.Length > 0)
            {
                ReleaseTakenResults();
                for (int i = 0; i < _resultAnchors.Length; i++)
                {
                    if (_resultAnchors[i] == null || _resultOccupants[i] != null)
                    {
                        continue;
                    }

                    PlaceResultBack(actor, _resultAnchors[i].position);
                    _resultOccupants[i] = held;
                    return ActionResult.Ok(held.name + " 되돌려놓음", transform);
                }
                return ActionResult.Fail(ActionResult.REASON_OUTPUT_FULL, "결과 선반이 가득 참");
            }

            // ② 단일 결과 지점 가공대: 그 지점 위에 되돌린다 (생성 규약과 동일하게 점유 추적 없음)
            if (_resultAnchor != null)
            {
                PlaceResultBack(actor, _resultAnchor.position);
                return ActionResult.Ok(held.name + " 되돌려놓음", transform);
            }

            // ③ 슬롯 앵커에 결과가 남는 가공대(튀김 바스켓 등): 빈 앵커에 되돌리고 점유 표시
            if (!TryFindFreeAnchorIndex(aimPoint, out int freeIndex))
            {
                return ActionResult.Fail(ActionResult.REASON_OCCUPIED, "빈 자리가 없음 — 먼저 치워야 함");
            }

            PlaceResultBack(actor, GetSlotAnchorPosition(freeIndex));
            _anchorResultOccupants[Mathf.Min(freeIndex, _anchorResultOccupants.Length - 1)] = held;
            return ActionResult.Ok(held.name + " 되돌려놓음", transform);
        }

        /// <summary>손에 든 완성품을 지정 지점 위에 내려놓는다 — 바운드 기준 정렬 + 콜라이더 복구.</summary>
        private void PlaceResultBack(Actor actor, Vector3 anchor)
        {
            PickupableItem item = actor.TakeHeldItem();
            item.transform.SetParent(null);
            item.transform.SetPositionAndRotation(anchor, Quaternion.identity);

            Renderer itemRenderer = item.GetComponentInChildren<Renderer>();
            if (itemRenderer != null)
            {
                Bounds bounds = itemRenderer.bounds;
                item.transform.position += new Vector3(
                    anchor.x - bounds.center.x,
                    anchor.y - bounds.min.y,
                    anchor.z - bounds.center.z);
            }

            // 줍기 시점에 꺼졌던 콜라이더를 되살려 다시 조준/줍기 대상이 되게 한다
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }
        }

        /// <summary>화면 중앙 레이가 맞힌 지점 — 조준 슬롯 선택용. 아무것도 안 맞으면 null.</summary>
        private Vector3? GetPlayerAimPoint()
        {
            if (_camera == null)
            {
                return null;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }
            return null;
        }

        /// <summary>
        /// 프리팹 피벗이 메시 중심/모서리에 있어도 재료가 가공대 표면에 딱 붙도록,
        /// 렌더러 바운드 기준으로 수평 중심과 바닥 높이를 앵커에 맞춘다 (가공 결과 조각과 동일한 정렬 방식).
        /// </summary>
        private void AlignPlacedItemToSurface(ProcessingSlot slot)
        {
            Renderer itemRenderer = slot.item.GetComponentInChildren<Renderer>();
            if (itemRenderer == null)
            {
                return;
            }

            Vector3 anchor = GetSlotAnchorPosition(slot.anchorIndex);
            Bounds bounds = itemRenderer.bounds;
            slot.item.transform.position += new Vector3(
                anchor.x - bounds.center.x,
                anchor.y - bounds.min.y,
                anchor.z - bounds.center.z);
        }

        /// <summary>
        /// 가공 완료: 원물을 파괴하고 결과 조각들을 "하나의 묶음"으로 가공대 위에 쌓아 생성한다.
        /// 묶음은 F 한 번에 통째로 들리며(UnitCount = 조각 수), 재료통에 넣으면 조각 수만큼 채워진다.
        /// 결과 선반이 가득 차 완료를 보류하면 false를 반환한다.
        /// </summary>
        private bool FinishProcessing(ProcessingSlot processingSlot)
        {
            // 결과 배치 지점 확보 — 결과 지점 배열을 쓰는 가공대(히터 포장 선반)는
            // 모든 자리가 차 있으면 완료를 보류한다 (원물은 가공대 위에 그대로 남는다)
            Vector3 resultAnchor;
            int resultSlotIndex;
            if (!TryGetResultAnchor(processingSlot.anchorIndex, out resultAnchor, out resultSlotIndex))
            {
                return false;
            }

            Recipe recipe = FindRecipe(processingSlot.item.name);
            Destroy(processingSlot.item.gameObject);
            _slots.Remove(processingSlot);

            int count = Mathf.Max(1, recipe.resultCount);

            // 묶음의 부모 오브젝트 — 이름이 재료통 허용 접두사와 매칭 규약의 기준이 된다
            GameObject bundle = new GameObject(_resultNamePrefix + recipe.resultPrefab.name);
            bundle.transform.position = resultAnchor;

            var unitVisuals = new System.Collections.Generic.List<GameObject>();
            float stackY = resultAnchor.y;

            for (int i = 0; i < count; i++)
            {
                GameObject piece = Instantiate(recipe.resultPrefab,
                    new Vector3(resultAnchor.x, stackY, resultAnchor.z), Quaternion.identity, bundle.transform);

                // 조준(에임 레이캐스트) 대상이 되도록 조각마다 콜라이더를 보장한다
                if (piece.GetComponentInChildren<Collider>() == null)
                {
                    foreach (MeshFilter meshFilter in piece.GetComponentsInChildren<MeshFilter>())
                    {
                        meshFilter.gameObject.AddComponent<MeshCollider>();
                    }
                }

                // 프리팹 피벗이 모서리에 있어도 조각의 바운드 중심이 가공대 앵커에 오도록 수평 정렬한다
                Renderer pieceRenderer = piece.GetComponentInChildren<Renderer>();
                if (pieceRenderer != null)
                {
                    Vector3 boundsOffset = pieceRenderer.bounds.center - piece.transform.position;
                    piece.transform.position -= new Vector3(boundsOffset.x, 0f, boundsOffset.z);
                    piece.transform.position += Vector3.up * (stackY + 0.002f - pieceRenderer.bounds.min.y);
                    stackY = pieceRenderer.bounds.max.y + 0.002f;
                }

                unitVisuals.Add(piece);
            }

            PickupableItem pickupable = bundle.AddComponent<PickupableItem>();
            pickupable.IsStackable = true;
            pickupable.SetAsBundle(unitVisuals);
            // 산출 지점(튀김 바스켓, 컵 앵커 등)은 가공 슬롯이지 보관 자리가 아니므로
            // F "원위치 되돌려놓기"를 차단한다 — 든 채로 가공대 근처에서 F를 누르면 완성품이
            // 가공 중인 재료 위로 되돌아가 겹치는 문제 방지 (재료통 배출물과 동일 규약)
            pickupable.OriginReturnEnabled = false;

            if (resultSlotIndex >= 0)
            {
                _resultOccupants[resultSlotIndex] = pickupable; // 집어갈 때까지 이 자리는 점유 상태
            }
            else if ((_resultAnchors == null || _resultAnchors.Length == 0) && _resultAnchor == null)
            {
                // 결과물이 가공하던 슬롯 자리(튀김 바스켓, 컵 앵커 등)에 그대로 남는 경우 —
                // 집어갈 때까지 그 슬롯을 점유해 새 재료가 겹쳐 올라가지 않게 한다
                int occupantIndex = Mathf.Min(processingSlot.anchorIndex, _anchorResultOccupants.Length - 1);
                _anchorResultOccupants[occupantIndex] = pickupable;
            }

            Debug.Log($"[IngredientProcessor] 가공 완료: {recipe.resultPrefab.name} x{count} (묶음)");
            return true;
        }

        /// <summary>가공하는 동안 재료를 좌우로 흔들어 진행 중임을 보여준다.</summary>
        private void PlayProcessingShake(ProcessingSlot slot)
        {
            float wobble = Mathf.Sin(Time.time * _shakeSpeed) * _shakeAngle;
            slot.item.transform.rotation = Quaternion.Euler(0f, wobble, 0f);
        }

        /// <summary>가공 진행도를 리셋하고, 가공대 위 재료가 있으면 자세를 바로잡는다.</summary>
        private void ResetProcessing()
        {
            foreach (ProcessingSlot slot in _slots)
            {
                slot.timer = 0f;
                slot.item.transform.rotation = Quaternion.identity;
            }
        }

        /// <summary>아이템 이름 접두사로 가공 레시피를 찾는다. 가공할 수 없으면 resultPrefab이 null인 기본값.</summary>
        private Recipe FindRecipe(string itemName)
        {
            foreach (Recipe recipe in _recipes)
            {
                if (!string.IsNullOrEmpty(recipe.sourceNamePrefix) &&
                    itemName.StartsWith(recipe.sourceNamePrefix))
                {
                    return recipe;
                }
            }
            return default;
        }

        /// <summary>
        /// 슬롯 번호에 해당하는 재료 배치 지점.
        /// 슬롯 앵커 배열이 없으면 기본 지점에서 좌우(transform.right)로 가상 슬롯을 펼친다 —
        /// 도마처럼 앵커 트랜스폼 없이 용량 2 이상을 쓰는 가공대 지원.
        /// </summary>
        private Vector3 GetSlotAnchorPosition(int anchorIndex)
        {
            if (_slotAnchors != null && _slotAnchors.Length > 0 &&
                anchorIndex < _slotAnchors.Length && _slotAnchors[anchorIndex] != null)
            {
                return _slotAnchors[anchorIndex].position;
            }

            int capacity = Mathf.Max(1, _capacity);
            if (capacity <= 1)
            {
                return GetAnchorPosition();
            }

            // 기본 지점을 중심으로 대칭 배치 (예: 3칸이면 -1, 0, +1 간격)
            float offset = (anchorIndex - (capacity - 1) * 0.5f) * _virtualSlotSpacing;
            return GetAnchorPosition() + _virtualSlotAxis * offset;
        }

        private Vector3 GetAnchorPosition()
        {
            return _itemAnchor != null ? _itemAnchor.position : transform.position + Vector3.up * 0.05f;
        }

        /// <summary>
        /// 결과물이 놓일 지점을 정한다.
        /// - 결과 지점 배열이 있으면(히터 앞 선반): 결과물이 남아 있지 않은 빈 자리를 찾고,
        ///   모든 자리가 차 있으면 false를 반환해 가공 완료 자체를 보류시킨다.
        /// - 배열이 없으면: 단일 결과 앵커 또는 "가공된 슬롯 자리"에 그대로 놓는다 (항상 성공 —
        ///   튀긴 감자가 자기 바스켓에, 구운 패티가 굽던 자리에 남는 동작).
        /// </summary>
        private bool TryGetResultAnchor(int slotAnchorIndex, out Vector3 position, out int resultSlotIndex)
        {
            resultSlotIndex = -1;

            if (_resultAnchors != null && _resultAnchors.Length > 0)
            {
                ReleaseTakenResults();
                for (int i = 0; i < _resultAnchors.Length; i++)
                {
                    // 파괴된 점유물은 유니티 null 판정으로 자동으로 빈 자리 취급된다
                    if (_resultAnchors[i] != null && _resultOccupants[i] == null)
                    {
                        resultSlotIndex = i;
                        position = _resultAnchors[i].position;
                        return true;
                    }
                }
                position = Vector3.zero;
                return false; // 결과 선반이 가득 참 — 추가 배치 불가
            }

            position = _resultAnchor != null ? _resultAnchor.position : GetSlotAnchorPosition(slotAnchorIndex);
            return true;
        }

        /// <summary>
        /// 플레이어가 집어간 결과물의 자리를 비워 다음 배치를 허용한다.
        /// 선반 위 결과물은 부모 없이 생성되므로, 부모가 생겼다면 손/트레이로 옮겨진 것이다.
        /// </summary>
        private void ReleaseTakenResults()
        {
            for (int i = 0; i < _resultOccupants.Length; i++)
            {
                if (_resultOccupants[i] != null && _resultAnchors[i] != null &&
                    HasOccupantLeft(_resultOccupants[i], _resultAnchors[i].position))
                {
                    _resultOccupants[i] = null;
                }
            }
        }

        /// <summary>
        /// 슬롯 앵커 위 완성품이 자리를 떠났으면 그 슬롯 점유를 해제한다.
        /// 파괴된 완성품은 유니티 null 판정으로 TryFindFreeAnchorIndex에서 자동으로 빈 자리 취급된다.
        /// </summary>
        private void ReleaseTakenAnchorResults()
        {
            for (int i = 0; i < _anchorResultOccupants.Length; i++)
            {
                if (_anchorResultOccupants[i] != null &&
                    HasOccupantLeft(_anchorResultOccupants[i], GetSlotAnchorPosition(i)))
                {
                    _anchorResultOccupants[i] = null;
                }
            }
        }

        /// <summary>
        /// 완성품이 원래 놓인 자리를 떠났는지 판정한다 — 아래 셋 중 하나면 자리가 비워진 것이다.
        /// ① 부모가 생김(플레이어 손/트레이로 이동) ② 비활성화됨(인벤토리 수납)
        /// ③ 앵커에서 0.5m 이상 떨어짐(다른 곳에 내려놓음)
        /// </summary>
        private static bool HasOccupantLeft(PickupableItem occupant, Vector3 anchorPosition)
        {
            if (occupant.transform.parent != null || !occupant.gameObject.activeInHierarchy)
            {
                return true;
            }
            return (occupant.transform.position - anchorPosition).sqrMagnitude > 0.25f;
        }
    }
}
