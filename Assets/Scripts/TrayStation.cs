using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 트레이 모음(스택)과 옆 배치 구역을 관리하는 스테이션.
    /// - 빼기: 빈손으로 스택을 조준해 F → 맨 위 트레이부터 차례대로 손에 들린다.
    /// - 반납: 트레이를 든 채 스택을 조준해 F → 스택 맨 위에 다시 쌓인다.
    /// - 배치: 트레이를 든 채 배치 구역(카운터 빈 공간)을 조준해 F → 왼쪽부터 빈 자리에 놓인다 (최대 자리 수만큼).
    /// 스택 안의 트레이는 콜라이더를 꺼서 개별 조준(중간 빼기)을 막고, 스테이션 박스가 조준을 대신 받는다.
    /// 배치된 트레이는 일반 줍기 규약(빈손 F)으로 다시 들 수 있으며, 집어가면 자리가 자동으로 빈다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작한다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class TrayStation : MonoBehaviour
    {
        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        [Header("스택 설정")]
        [Tooltip("스택 맨 아래 트레이가 놓일 기준점")]
        [SerializeField] private Transform _stackPoint;

        [Tooltip("스택 층간 높이 간격")]
        [SerializeField] private float _stackStep = 0.055f;

        [Tooltip("스택 조준용 콜라이더 (스테이션 자신의 박스)")]
        [SerializeField] private Collider _stackCollider;

        [Header("배치 구역 설정")]
        [Tooltip("배치 구역 조준용 콜라이더 (카운터 위 얇은 투명 박스)")]
        [SerializeField] private Collider _placementCollider;

        [Tooltip("트레이가 놓일 자리들 (왼쪽부터 채워진다) — 개수가 곧 최대 배치 수")]
        [SerializeField] private Transform[] _placementSpots;

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(TakeTrayFrom 등)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera;

        // 스택에 쌓인 트레이 (아래→위 순서, 맨 뒤가 맨 위)
        private readonly List<PickupableItem> _stackedTrays = new List<PickupableItem>();

        // 배치 자리에 놓인 트레이 (자리 인덱스와 1:1 대응, 빈 자리는 null)
        private PickupableItem[] _placedTrays;

        private void Awake()
        {
            _placedTrays = new PickupableItem[_placementSpots != null ? _placementSpots.Length : 0];

            // 자식으로 배치된 서빙 트레이들을 수집해 스택으로 초기화한다 (아래 y부터 순서대로)
            var trays = new List<PickupableItem>();
            foreach (ServingTray servingTray in GetComponentsInChildren<ServingTray>())
            {
                // 번호표 태그가 없으면 런타임에 부착한다 — 씬의 트레이 11개를 개별 수정하지 않기 위함
                if (servingTray.GetComponent<TrayOrderTag>() == null)
                {
                    servingTray.gameObject.AddComponent<TrayOrderTag>();
                }
                trays.Add(servingTray.GetComponent<PickupableItem>());
            }
            trays.Sort((a, b) => a.transform.position.y.CompareTo(b.transform.position.y));

            foreach (PickupableItem tray in trays)
            {
                // 원위치 되돌려놓기(F)는 스테이션의 스택 관리와 겹치므로 끈다 — 반납은 스택 조준-F로만 한다
                tray.OriginReturnEnabled = false;
                _stackedTrays.Add(tray);
            }
            RestackAll();
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱

            // 방어적 검증: 필수 참조가 없으면 스테이션이 동작할 수 없으므로 경고 후 비활성화한다
            if (_stackPoint == null || _stackCollider == null || _placementCollider == null ||
                _placementSpots == null || _placementSpots.Length == 0)
            {
                Debug.LogWarning("[TrayStation] 필수 참조(스택 지점/콜라이더/배치 자리)가 비어 있어 비활성화합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            ReleaseTakenTrays();

            // 레시피 북이 펼쳐진 동안에는 F 상호작용을 받지 않는다
            if (_itemPickup == null || !Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면(배치된 트레이 줍기 등) 관여하지 않는다.
            // 줍기로 콜라이더가 꺼진 트레이를 레이가 통과해 배치 구역에 닿으면, 방금 든 트레이가
            // 곧바로 도로 배치되는 이중 처리가 일어나기 때문이다. (ServingTray의 서빙 가드와 동일 규약)
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return;
            }

            // 스택과 배치 구역이 좌우로 길게 떨어져 있으므로, 거리 판정은 조준 지점 기준으로 한다
            Collider aimed = FindAimedCollider(out Vector3 aimPoint);
            if (aimed == null || !IsPlayerInRange(aimPoint))
            {
                return;
            }

            // 로직 본문은 AI와 같은 공용 함수를 호출한다 — F는 조준으로 동작을 고른 뒤 위임만 한다
            bool holdingTray = TryGetHeldTray(_playerActor, out PickupableItem _);

            if (aimed == _stackCollider)
            {
                if (holdingTray)
                {
                    ReturnTrayFrom(_playerActor); // 트레이 반납: 스택 맨 위에 쌓기
                }
                else if (!_playerActor.IsHoldingItem)
                {
                    TakeTrayFrom(_playerActor);   // 트레이 빼기: 맨 위부터 차례대로
                }
                return;
            }

            if (holdingTray && IsPlacementZoneAim(aimed, aimPoint))
            {
                PlaceTrayFrom(_playerActor, aimPoint); // 트레이 배치: 조준 지점에서 가장 가까운 빈 자리에
            }
        }

        /// <summary>배치된 트레이를 플레이어가 집어갔으면(부모가 스테이션에서 벗어남) 자리를 비운다.</summary>
        private void ReleaseTakenTrays()
        {
            for (int i = 0; i < _placedTrays.Length; i++)
            {
                if (_placedTrays[i] != null && _placedTrays[i].transform.parent != transform)
                {
                    // 자리를 떠난 트레이는 번호 편집을 닫는다 (번호 자체는 유지 — 들고 다녀도 배정 상태)
                    TrayOrderTag tag = _placedTrays[i].GetComponent<TrayOrderTag>();
                    if (tag != null)
                    {
                        tag.OnRemovedFromSpot();
                    }
                    _placedTrays[i] = null;
                }
            }
        }

        /// <summary>화면 중앙 레이가 맞힌 콜라이더와 그 지점을 반환한다. 스택/배치 구역 판별용.</summary>
        private Collider FindAimedCollider(out Vector3 aimPoint)
        {
            aimPoint = Vector3.zero;
            if (_camera == null)
            {
                return null;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            aimPoint = hit.point;
            return hit.collider;
        }

        /// <summary>행위자가 지금 서빙 트레이를 손에 들고 있으면 반환한다.</summary>
        private static bool TryGetHeldTray(Actor actor, out PickupableItem heldTray)
        {
            heldTray = null;
            PickupableItem held = actor.HeldItem;
            if (held == null || held.GetComponent<ServingTray>() == null)
            {
                return false;
            }

            heldTray = held;
            return true;
        }

        /// <summary>
        /// 스택 맨 위 트레이를 꺼내 행위자 손에 들려준다 — F키/AI 공용 진입점.
        /// 실패 사유: stack_empty / hands_full(손·인벤토리 가득).
        /// </summary>
        public ActionResult TakeTrayFrom(Actor actor)
        {
            if (_stackedTrays.Count == 0)
            {
                return ActionResult.Fail(ActionResult.REASON_STACK_EMPTY, "트레이 모음이 비어 있음");
            }

            PickupableItem top = _stackedTrays[_stackedTrays.Count - 1];
            if (!actor.TryReceiveItem(top))
            {
                return ActionResult.Fail(ActionResult.REASON_HANDS_FULL); // 스택에 그대로 둔다
            }

            _stackedTrays.RemoveAt(_stackedTrays.Count - 1);
            Debug.Log($"[TrayStation] 트레이 꺼내기 (남은 스택 {_stackedTrays.Count})");
            return ActionResult.Ok("트레이 꺼냄 (남은 스택 " + _stackedTrays.Count + ")", transform);
        }

        /// <summary>
        /// 손에 든 트레이를 스택 맨 위에 반납한다 — F키/AI 공용 진입점.
        /// 실패 사유: not_a_tray(트레이를 들고 있지 않음).
        /// </summary>
        public ActionResult ReturnTrayFrom(Actor actor)
        {
            if (!TryGetHeldTray(actor, out PickupableItem heldTray))
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_A_TRAY);
            }

            actor.TakeHeldItem();
            heldTray.transform.SetParent(transform, true);
            heldTray.GetComponent<ServingTray>().TakenFromServingMat = false; // 반납된 트레이는 서빙 대상에서 해제

            // 스택 반납 = 번호표 초기화 — 잠금을 풀고 번호를 비워 다음 주문에 재사용할 수 있게 한다
            TrayOrderTag returnedTag = heldTray.GetComponent<TrayOrderTag>();
            if (returnedTag != null)
            {
                returnedTag.ResetTag();
            }

            _stackedTrays.Add(heldTray);
            SetTrayColliders(heldTray, false); // 스택 안에서는 개별 조준 차단 (스테이션 박스가 조준을 받는다)
            RestackTray(_stackedTrays.Count - 1);
            Debug.Log($"[TrayStation] 트레이 반납 (스택 {_stackedTrays.Count})");
            return ActionResult.Ok("트레이 반납 (스택 " + _stackedTrays.Count + ")", transform);
        }

        /// <summary>
        /// 손에 든 트레이를 배치 구역의 빈 자리에 놓는다 — F키/AI 공용 진입점.
        /// 조준 지점(aimPoint)이 주어지면 그 지점에서 가장 가까운 빈 자리, 없으면(AI 경로) 왼쪽부터 첫 빈 자리.
        /// 실패 사유: not_a_tray / spots_full(자리 3개 모두 사용 중).
        /// </summary>
        public ActionResult PlaceTrayFrom(Actor actor, Vector3? aimPoint = null)
        {
            if (!TryGetHeldTray(actor, out PickupableItem heldTray))
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_A_TRAY);
            }

            int spotIndex = aimPoint.HasValue
                ? FindNearestEmptySpot(aimPoint.Value)
                : System.Array.IndexOf(_placedTrays, null);
            if (spotIndex < 0)
            {
                return ActionResult.Fail(ActionResult.REASON_SPOTS_FULL,
                    "배치 자리 " + _placedTrays.Length + "곳 모두 사용 중");
            }

            actor.TakeHeldItem();
            heldTray.transform.SetParent(transform, true);
            heldTray.transform.rotation = Quaternion.identity;
            heldTray.transform.position = _placementSpots[spotIndex].position;
            heldTray.GetComponent<ServingTray>().TakenFromServingMat = false; // 일반 자리에 놓인 트레이는 서빙 대상 아님
            SetTrayColliders(heldTray, true); // 배치된 트레이는 다시 조준(적재/줍기) 대상이 된다
            _placedTrays[spotIndex] = heldTray;

            // 배치 자리에 놓이는 순간 번호표 활성화 — 번호가 비어 있으면 진행 중 주문에서 자동 배정되고,
            // 플레이어가 놓은 경우 곧바로 숫자 입력칸이 열린다 (AI 배치는 입력 대기 없이 자동 배정만)
            TrayOrderTag placedTag = heldTray.GetComponent<TrayOrderTag>();
            if (placedTag != null)
            {
                placedTag.OnPlacedOnSpot(actor == _playerActor);
            }
            Debug.Log($"[TrayStation] 트레이 배치 (자리 {spotIndex + 1}/{_placedTrays.Length})");
            return ActionResult.Ok("트레이 배치 (자리 " + (spotIndex + 1) + "/" + _placedTrays.Length + ")", transform);
        }

        /// <summary>
        /// 조준이 배치 구역을 향한 것으로 인정되는지 판정한다.
        /// 배치 콜라이더는 카운터 상판과 거의 겹치는 얇은 박스라, 레이가 카운터 상판이나
        /// 이미 놓인 트레이에 먼저 맞으면 배치가 조용히 무시되는 문제가 있었다 —
        /// 맞힌 콜라이더와 무관하게 조준 지점이 구역의 수평 범위 안이면 배치로 인정한다.
        /// </summary>
        private bool IsPlacementZoneAim(Collider aimed, Vector3 aimPoint)
        {
            if (aimed == _placementCollider)
            {
                return true;
            }

            Bounds area = _placementCollider.bounds;
            return aimPoint.x >= area.min.x && aimPoint.x <= area.max.x
                && aimPoint.z >= area.min.z && aimPoint.z <= area.max.z
                && Mathf.Abs(aimPoint.y - area.center.y) <= 0.4f; // 놓인 트레이 테두리 높이까지 허용
        }

        /// <summary>조준 지점에서 수평 거리가 가장 가까운 빈 배치 자리 인덱스를 반환한다. 빈 자리가 없으면 -1.</summary>
        private int FindNearestEmptySpot(Vector3 aimPoint)
        {
            int nearestIndex = -1;
            float nearestSqrDistance = float.MaxValue;
            for (int i = 0; i < _placementSpots.Length; i++)
            {
                if (_placedTrays[i] != null)
                {
                    continue; // 이미 트레이가 놓인 자리는 후보에서 제외
                }

                Vector3 delta = _placementSpots[i].position - aimPoint;
                delta.y = 0f; // 배치 자리와 조준 지점(콜라이더 표면)의 높이 차는 무시한다
                float sqrDistance = delta.sqrMagnitude;
                if (sqrDistance < nearestSqrDistance)
                {
                    nearestSqrDistance = sqrDistance;
                    nearestIndex = i;
                }
            }
            return nearestIndex;
        }

        /// <summary>스택의 모든 트레이를 층 순서대로 정렬하고 콜라이더를 꺼서 개별 조준을 막는다.</summary>
        private void RestackAll()
        {
            for (int i = 0; i < _stackedTrays.Count; i++)
            {
                SetTrayColliders(_stackedTrays[i], false);
                RestackTray(i);
            }
        }

        /// <summary>지정한 층의 트레이를 스택 기준점 위 제 위치에 놓는다.</summary>
        private void RestackTray(int layerIndex)
        {
            PickupableItem tray = _stackedTrays[layerIndex];
            tray.transform.rotation = Quaternion.identity;
            tray.transform.position = _stackPoint.position + Vector3.up * (_stackStep * layerIndex);
        }

        /// <summary>트레이(와 그 위 음식)의 콜라이더를 일괄 켜거나 끈다.</summary>
        private void SetTrayColliders(PickupableItem tray, bool enabledState)
        {
            foreach (Collider trayCollider in tray.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = enabledState;
            }
        }

        /// <summary>플레이어가 지정 지점의 상호작용 범위(수평) 안에 있는지 판정한다.</summary>
        private bool IsPlayerInRange(Vector3 point)
        {
            Vector3 delta = _itemPickup.transform.position - point;
            delta.y = 0f;
            return delta.sqrMagnitude <= _interactRange * _interactRange;
        }
    }
}
