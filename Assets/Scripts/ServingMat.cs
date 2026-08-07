using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 서빙 깔개 — AI 직원 서빙의 출발점(핸드오프 지점).
    /// - 적재: 트레이를 든 채 깔개를 조준해 F를 누르면 깔개 위에 놓인다 (동시에 1개).
    /// - 회수: 빈손 F의 일반 줍기 규약으로 다시 집는다.
    /// 깔개에서 집어간 트레이는 TakenFromServingMat이 표시되어 AI 서빙(InteractionSystem.Serve)의
    /// 허용 대상이 된다 — 다른 곳에서 집은 트레이로는 AI가 서빙할 수 없다.
    /// 실행 순서 200: Player_ItemPickup(150)이 같은 프레임의 F를 먼저 처리한 뒤 동작한다. (스테이션 공통 규약)
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(Collider))]
    public class ServingMat : MonoBehaviour
    {
        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactRange = 2f;
        [SerializeField] private float _aimRayDistance = 8f;

        private Player_ItemPickup _itemPickup;
        private Actor _playerActor; // F키 입력부가 공용 함수(PlaceTrayFrom)에 넘기는 플레이어 행위자
        private UnityEngine.Camera _camera;
        private Collider _aimCollider;
        private Transform _trayAnchor; // 스케일 상쇄용 앵커 — 트레이는 깔개가 아닌 이 앵커에 붙는다

        /// <summary>지금 깔개 위에 놓여 있는 트레이. 없으면 null. AI 행동 로직이 조회한다.</summary>
        public ServingTray CurrentTray { get; private set; }

        private void Awake()
        {
            _aimCollider = GetComponent<Collider>();

            // 깔개는 비균등 스케일(납작한 판)이라 트레이를 직접 자식으로 붙이면 찌그러져 보인다 —
            // 깔개 스케일의 역수를 로컬 스케일로 갖는 앵커를 만들어, 앵커의 월드 스케일이
            // (1,1,1)이 되게 한 뒤 트레이를 여기에 붙여 원래 비율을 유지한다.
            _trayAnchor = new GameObject("TrayAnchor").transform;
            _trayAnchor.SetParent(transform, false);
            Vector3 lossy = transform.lossyScale;
            _trayAnchor.localScale = new Vector3(
                lossy.x != 0f ? 1f / lossy.x : 1f,
                lossy.y != 0f ? 1f / lossy.y : 1f,
                lossy.z != 0f ? 1f / lossy.z : 1f);
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _playerActor = PlayerActor.GetOrAttach(_itemPickup);
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
        }

        private void Update()
        {
            ReleaseTakenTray();

            // 레시피 북이 펼쳐진 동안에는 F 상호작용을 받지 않는다
            if (_itemPickup == null || !Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Gameplay.RecipeBookUI.IsBookOpen)
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 (스테이션 공통 가드)
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return;
            }

            if (_playerActor.IsHoldingItem && IsPlayerInRange() && IsAimedAt())
            {
                PlaceTrayFrom(_playerActor);
            }
        }

        /// <summary>
        /// 깔개 위 트레이를 누군가 집어갔으면(부모가 깔개에서 벗어남) "깔개에서 집어온 트레이"로
        /// 표시한다 — 이 표시가 AI 서빙 허용의 근거가 된다.
        /// </summary>
        private void ReleaseTakenTray()
        {
            if (CurrentTray != null && CurrentTray.transform.parent != _trayAnchor)
            {
                CurrentTray.TakenFromServingMat = true;
                CurrentTray = null;

                // 트레이가 배선대를 떠나면 모니터 번호 표시를 지운다 (AI가 이미 확인한 것으로 간주)
                if (MonitorOrderDisplay.Instance != null)
                {
                    MonitorOrderDisplay.Instance.Clear();
                }
            }
        }

        /// <summary>
        /// 행위자가 손에 든 트레이를 깔개 위에 놓는다 — F키/AI 공용 진입점.
        /// 실패 사유: not_a_tray(트레이를 들고 있지 않음) / occupied(이미 트레이가 있음).
        /// </summary>
        public ActionResult PlaceTrayFrom(Actor actor)
        {
            PickupableItem held = actor.HeldItem;
            ServingTray heldTray = held != null ? held.GetComponent<ServingTray>() : null;
            if (heldTray == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_A_TRAY);
            }

            if (CurrentTray != null)
            {
                return ActionResult.Fail(ActionResult.REASON_OCCUPIED, "깔개 위 트레이를 먼저 치워야 함");
            }

            actor.TakeHeldItem();
            held.transform.SetParent(_trayAnchor, true);
            held.transform.rotation = transform.rotation;
            held.transform.position = new Vector3(
                _aimCollider.bounds.center.x, _aimCollider.bounds.max.y, _aimCollider.bounds.center.z);

            // 줍기 시점에 꺼졌던 콜라이더를 되살려 빈손 줍기(깔개에서 회수) 조준 대상이 되게 한다
            foreach (Collider trayCollider in held.GetComponentsInChildren<Collider>())
            {
                trayCollider.enabled = true;
            }

            heldTray.TakenFromServingMat = false; // 아직 깔개 위 — 집어가는 순간 표시된다
            CurrentTray = heldTray;

            // 배선대에 오르는 순간: 번호를 잠그고(수정 불가) 트레이 라벨 대신 모니터 스크린에 번호를 띄운다
            TrayOrderTag tag = heldTray.GetComponent<TrayOrderTag>();
            if (tag != null)
            {
                tag.LockOnServingMat();
                if (MonitorOrderDisplay.Instance != null)
                {
                    MonitorOrderDisplay.Instance.Show(tag.Number);
                }
            }

            Debug.Log($"[ServingMat] 트레이 적재: {held.name}");
            return ActionResult.Ok("서빙 깔개에 트레이 적재", transform);
        }

        /// <summary>화면 중앙 레이가 이 깔개(또는 그 위 트레이)에 닿는지 판정한다.</summary>
        private bool IsAimedAt()
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, _aimRayDistance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.IsChildOf(transform);
        }

        /// <summary>플레이어가 깔개의 상호작용 범위(수평) 안에 있는지 판정한다.</summary>
        private bool IsPlayerInRange()
        {
            Vector3 delta = _itemPickup.transform.position - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= _interactRange * _interactRange;
        }
    }
}
