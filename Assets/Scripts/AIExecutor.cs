using System.Collections;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// ⚠ 레거시 데모 전용 (ai_prd.md §4.5 격리 규칙): move_to가 엔진 내부 Transform 해석으로
    /// 이동하므로 VLA의 관측 순수성(카메라·언어·로컬 상태 외 차단)과 양립할 수 없다.
    /// - VLA 평가 씬과 출시 빌드에서는 이 컴포넌트(및 브리지)를 반드시 비활성화한다.
    /// - 서버 장애 시 이 경로로 대체(fallback)하는 것을 금지한다 — 안전 정지가 유일한 장애 거동.
    ///
    /// AI 직원의 명령 실행기 — 서버(VLM)에서 온 (action, objectId) 명령을 InteractionSystem의
    /// 공용 함수 호출로 번역한다. AI 경로에는 조준·시선 성공 조건이 없으며,
    /// 시선(FaceTarget)은 액션 성공이 확정된 뒤의 연출로만 재생되어 학습 데이터에 영향을 주지 않는다.
    /// move_to는 목적지 오브젝트 ID를 받아 직선 조향으로 이동한다 (손님 이동과 동일한 무(無)NavMesh 규약).
    /// </summary>
    [RequireComponent(typeof(AIActor))]
    [RequireComponent(typeof(AI_Movement))]
    public class AIExecutor : MonoBehaviour
    {
        [Header("이동 설정")]
        [Tooltip("목적지 도착 판정 반경(m) — 상호작용 반경(1.5m)보다 안쪽이어야 도착 즉시 상호작용이 성립한다")]
        [SerializeField] private float _arriveRadius = 1.2f;

        [Tooltip("이동 중 회전 속도 (도/초)")]
        [SerializeField] private float _turnSpeedDegPerSec = 360f;

        [Header("시선 연출 설정")]
        [Tooltip("액션 성공 후 대상을 바라보는 회전에 걸리는 시간(초)")]
        [SerializeField] private float _faceDuration = 0.2f;

        private AIActor _actor;
        private AI_Movement _movement;
        private Coroutine _moveRoutine;
        private Coroutine _faceRoutine;

        /// <summary>move_to로 이동 중인지 여부. 서버가 완료 폴링에 사용한다.</summary>
        public bool IsMoving => _moveRoutine != null;

        private void Awake()
        {
            _actor = GetComponent<AIActor>();
            _movement = GetComponent<AI_Movement>();
        }

        /// <summary>
        /// (action, objectId) 명령 하나를 실행하고 결과를 반환한다 — 서버 JSON 브리지의 단일 진입점.
        /// 예: Do("grill", "patty") / Do("pick_up", "bin_cheese_sliced") / Do("move_to", "grill")
        /// </summary>
        public ActionResult Do(string action, string objectId)
        {
            InteractionSystem interaction = InteractionSystem.Instance;
            if (interaction == null)
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "InteractionSystem이 씬에 없음");
            }

            ActionResult result;
            switch (action)
            {
                case "move_to":
                    return MoveTo(objectId);
                case "pick_up":
                    result = interaction.PickUp(objectId, _actor);
                    break;
                case "put_down":
                    result = interaction.PutDown(objectId, _actor);
                    break;
                case "cut":
                    result = interaction.Cut(objectId, _actor);
                    break;
                case "grill":
                    result = interaction.Grill(objectId, _actor);
                    break;
                case "fry":
                    result = interaction.Fry(objectId, _actor);
                    break;
                case "fill_drink":
                    result = interaction.FillDrink(objectId, _actor);
                    break;
                case "pack":
                    result = interaction.Pack(objectId, _actor);
                    break;
                case "assemble":
                    result = interaction.Assemble(objectId, _actor);
                    break;
                case "load_tray":
                    result = interaction.LoadTray(objectId, _actor);
                    break;
                case "serve":
                    result = interaction.Serve(_actor);
                    break;
                case "take_tray":
                    result = interaction.TakeTray(_actor);
                    break;
                case "place_tray":
                    result = interaction.PlaceTray(_actor);
                    break;
                case "return_tray":
                    result = interaction.ReturnTray(_actor);
                    break;
                default:
                    return ActionResult.Fail(ActionResult.REASON_UNKNOWN_ACTION, action);
            }

            // 성공 확정 후의 시선 연출 — 판정에는 관여하지 않으므로 학습 데이터에 노이즈가 없다
            if (result.Success && result.Target != null)
            {
                FaceTarget(result.Target, _faceDuration);
            }

            Debug.Log("[AIExecutor] " + action + "(" + objectId + ") → " + result);
            return result;
        }

        /// <summary>
        /// 목적지(오브젝트 ID)를 향해 직선 이동을 시작한다. 도착 반경에 들면 자동 정지한다.
        /// 즉시 반환하며(이동은 비동기), 진행 여부는 IsMoving으로 조회한다.
        /// </summary>
        public ActionResult MoveTo(string objectId)
        {
            InteractionSystem interaction = InteractionSystem.Instance;
            if (interaction == null || !interaction.TryResolveTarget(objectId, transform.position, out Transform target))
            {
                return ActionResult.Fail(ActionResult.REASON_NOT_FOUND, "이동 목적지 해석 실패: " + objectId);
            }

            StopMoving();
            _movement.DebugControlSuppressed = true; // 주행 중 디버그 키보드의 입력 덮어쓰기 차단
            _moveRoutine = StartCoroutine(MoveRoutine(target));
            return ActionResult.Ok("이동 시작: " + objectId, target);
        }

        /// <summary>진행 중인 move_to 이동을 중단하고 제자리에 선다.</summary>
        public void StopMoving()
        {
            if (_moveRoutine != null)
            {
                StopCoroutine(_moveRoutine);
                _moveRoutine = null;
            }
            _movement.DebugControlSuppressed = false;
            _movement.SetMoveInput(Vector2.zero);
        }

        /// <summary>대상을 향해 지정 시간 동안 부드럽게 몸통을 돌린다 (연출 전용 — 성공 조건 아님).</summary>
        public void FaceTarget(Transform target, float duration)
        {
            if (target == null)
            {
                return;
            }

            if (_faceRoutine != null)
            {
                StopCoroutine(_faceRoutine);
            }
            _faceRoutine = StartCoroutine(FaceRoutine(target, duration));
        }

        /// <summary>
        /// 목적지까지 매 프레임 회전+전진을 조향한다. 도착 반경(대상 콜라이더 바운드 기준)에 들면 정지.
        /// 카운터 등에 몸이 막혀 1초 이상 전진하지 못하면 그 자리에서 이동을 종료한다 —
        /// 조리대 위 아이템처럼 "몸이 설비에 닿는 곳"까지가 도달 가능한 최선이기 때문이다.
        /// </summary>
        private IEnumerator MoveRoutine(Transform target)
        {
            Vector3 lastPosition = transform.position;
            float stuckTimer = 0f;

            while (target != null)
            {
                // 도착 판정은 상호작용 거리와 같은 규칙(콜라이더 바운드 최근접점)을 쓴다
                float sqrDistance = InteractionSystem.HorizontalSqrDistanceToBounds(transform.position, target.gameObject);
                if (sqrDistance <= _arriveRadius * _arriveRadius)
                {
                    break; // 도착
                }

                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;

                // 목적지 방향으로 회전 속도 한도 내에서 몸통을 돌린다
                float angle = Vector3.SignedAngle(transform.forward, toTarget, Vector3.up);
                float maxTurn = _turnSpeedDegPerSec * Time.deltaTime;
                _movement.RotateBy(Mathf.Clamp(angle, -maxTurn, maxTurn));

                // 목적지를 대체로 향했을 때만 전속 전진 — 큰 각도에서는 감속해 원을 그리며 도는 것을 방지
                _movement.SetMoveInput(new Vector2(0f, Mathf.Abs(angle) < 45f ? 1f : 0.3f));

                // 막힘 감지: 설비에 몸이 눌려 전진이 없으면 1초 후 현 위치에서 종료한다
                if ((transform.position - lastPosition).sqrMagnitude < 0.0001f)
                {
                    stuckTimer += Time.deltaTime;
                    if (stuckTimer >= 1f)
                    {
                        Debug.Log("[AIExecutor] 이동 경로가 막혀 현 위치에서 정지 (남은 거리 " +
                                  Mathf.Sqrt(sqrDistance).ToString("F2") + "m)", this);
                        break;
                    }
                }
                else
                {
                    stuckTimer = 0f;
                    lastPosition = transform.position;
                }

                yield return null;
            }

            _movement.DebugControlSuppressed = false;
            _movement.SetMoveInput(Vector2.zero);
            _moveRoutine = null;
        }

        /// <summary>지정 시간에 걸쳐 대상 방향으로 yaw를 보간 회전한다.</summary>
        private IEnumerator FaceRoutine(Transform target, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration && target != null)
            {
                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude < 0.0001f)
                {
                    break;
                }

                float remainingAngle = Vector3.SignedAngle(transform.forward, toTarget, Vector3.up);
                float step = remainingAngle * (Time.deltaTime / Mathf.Max(duration - elapsed, Time.deltaTime));
                _movement.RotateBy(step);

                elapsed += Time.deltaTime;
                yield return null;
            }

            _faceRoutine = null;
        }
    }
}
