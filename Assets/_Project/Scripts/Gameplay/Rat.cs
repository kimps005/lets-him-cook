using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 재료 도둑 쥐 (Maps 전용) — 주방 바닥에서 나타나 재료통 또는 창고 선반의 재료를 훔쳐
    /// 주방 뒷문으로 빠져나간다. 선반은 벽을 타듯 기어올라 실물 재료를 등에 이고 내려온다.
    /// 도주는 일부러 느리게(총 10초) 잡아 대걸레로 잡을 시간을 주며, 2대 맞으면
    /// 점점 투명해지며 사라지고 등에 진 재료가 그 자리 바닥에 떨어진다.
    /// 이동은 CharacterController로 가구에 막히고 벽을 따라 미끄러진다 (무 NavMesh 규약).
    /// </summary>
    public class Rat : MonoBehaviour
    {
        private enum RatState { RunningToTarget, StealingFromBin, Climbing, Grabbing, Descending, Fleeing, Dying }

        /// <summary>씬의 활성 쥐 목록 — 대걸레 타격 판정(Player_MopCleaning)이 프레임당 Find 없이 조회한다.</summary>
        public static readonly List<Rat> Active = new List<Rat>();

        private const float RUN_SPEED = 3.2f;          // 목표 지점까지 달려가는 속도 (손님 2.0보다 빠름)
        private const float CLIMB_SPEED = 1.6f;        // 선반 등반/하강 속도
        private const float FLEE_SECONDS = 10f;        // 훔친 뒤 뒷문까지 걸리는 시간 — 대걸레로 잡을 기회
        private const float TURN_SPEED_DEGREES = 900f; // 작은 동물의 급회전
        private const float STEAL_DISTANCE = 0.8f;     // 통(카운터) 밑 도착 판정 수평 거리
        private const float EXIT_DISTANCE = 0.35f;     // 뒷문 도착(소멸) 판정 거리
        private const float STEAL_SECONDS = 1.5f;      // 통에서 훔치는 동작 시간
        private const float GRAB_SECONDS = 0.6f;       // 선반 위에서 재료를 집는 시간
        private const float FADE_SECONDS = 1.2f;       // 맞았을 때 투명해지며 사라지는 시간
        private const int HITS_TO_KILL = 2;            // 퇴치에 필요한 대걸레 타격 수
        private const float STUCK_GIVE_UP_SECONDS = 2.5f; // 가구에 막혀 제자리면 포기/틈새 통과하는 시간

        private Scripts.IngredientBin _targetBin;   // 재료통 도둑질 대상 (둘 중 하나만 설정)
        private Scripts.ShelfSlot _targetSlot;      // 창고 선반 도둑질 대상
        private Vector3 _exitPoint;                 // 뒷문 바로 앞 — 도주 최종 목적지
        private Vector3 _exitApproachPoint;         // 문 앞 경유지 — 조리대 뒤편 대각선 관통 방지
        private RatState _state;
        private float _stateTimer;
        private float _fleeSpeed;                   // 도주 경로 총 길이 / FLEE_SECONDS 로 산출 (도주 시간 고정)
        private readonly List<Vector3> _fleePath = new List<Vector3>(); // 빈 통로를 따라가는 도주 경유지 사슬
        private int _fleeIndex;
        private float _detourTimer;                 // 끼었을 때 옆걸음 우회 남은 시간
        private Vector3 _detourDirection;
        private int _stuckStrikes;                  // 우회로도 못 푼 횟수 — 누적되면 틈새 통과 폴백
        private int _hitCount;
        private float _stuckTimer;
        private Vector3 _lastPosition;
        private Vector3 _climbBasePoint;            // 선반 앞 바닥 지점 (등반 시작/복귀점)
        private Vector3 _climbTopPoint;             // 훔칠 칸 높이의 등반 목표점
        private Scripts.PickupableItem _carriedItem; // 등에 진 실물 재료
        private CharacterController _controller;
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly List<Color> _baseColors = new List<Color>();

        private void OnEnable()
        {
            Active.Add(this);
        }

        // 등에 진 재료는 자세(등반·하강 기울임)와 무관하게 항상 머리 위 월드 기준으로 얹는다 —
        // 하강 때 몸이 뒤집히며 재료가 발바닥 쪽으로 돌아가던 문제 방지
        private void LateUpdate()
        {
            if (_carriedItem != null)
            {
                _carriedItem.transform.position = transform.position + Vector3.up * 0.32f;
                _carriedItem.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        private void OnDestroy()
        {
            // renderer.material 접근으로 만들어진 인스턴스 머티리얼은 자동 회수되지 않는다 (누수 차단)
            foreach (Material ownedMaterial in _ownedMaterials)
            {
                if (ownedMaterial != null)
                {
                    Destroy(ownedMaterial);
                }
            }
        }

        /// <summary>스포너 전용 생성 진입점 — 재료통 또는 선반 칸 중 하나를 목표로 받는다 (없으면 그냥 지나가는 쥐).</summary>
        public static Rat Spawn(Vector3 position, Scripts.IngredientBin targetBin, Scripts.ShelfSlot targetSlot, Vector3 exitPoint, Vector3 exitApproachPoint)
        {
            var ratObject = new GameObject("Rat");
            ratObject.transform.position = position;
            Rat rat = ratObject.AddComponent<Rat>();
            rat._targetBin = targetBin;
            rat._targetSlot = targetSlot;
            rat._exitPoint = exitPoint;
            rat._exitApproachPoint = exitApproachPoint;
            rat.BuildBody();

            // 가구에 막히고 벽을 따라 미끄러지는 이동 — 등반 중에는 잠시 끈다
            rat._controller = ratObject.AddComponent<CharacterController>();
            rat._controller.radius = 0.13f;
            rat._controller.height = 0.3f;
            rat._controller.center = new Vector3(0f, 0.17f, 0f);

            if (targetSlot != null)
            {
                // 선반 칸(라벨)의 정면 방향으로 등반 기준점을 계산한다.
                // 라벨의 forward는 선반 안쪽을 향하므로 반대 방향이 실내 쪽이다.
                Vector3 outward = -targetSlot.transform.forward;
                outward.y = 0f;
                outward.Normalize();
                Vector3 slotPosition = targetSlot.transform.position;
                rat._climbBasePoint = new Vector3(slotPosition.x, 0f, slotPosition.z) + outward * 0.45f;
                rat._climbTopPoint = slotPosition + outward * 0.3f + Vector3.down * 0.05f;
            }

            GameSfx.PlayRatAppear();
            string targetName = targetBin != null ? targetBin.DisplayName
                : targetSlot != null ? "선반 " + targetSlot.IngredientName
                : "(훔칠 게 없어 그냥 지나감)";
            Debug.Log($"[Rat] 등장 — 목표: {targetName}");
            return rat;
        }

        private void Update()
        {
            switch (_state)
            {
                case RatState.RunningToTarget:
                    UpdateRunningToTarget();
                    break;
                case RatState.StealingFromBin:
                    UpdateStealingFromBin();
                    break;
                case RatState.Climbing:
                    UpdateClimbing();
                    break;
                case RatState.Grabbing:
                    UpdateGrabbing();
                    break;
                case RatState.Descending:
                    UpdateDescending();
                    break;
                case RatState.Fleeing:
                    UpdateFleeing();
                    break;
                // Dying은 FadeOutAndDie 코루틴이 처리한다
            }
        }

        private void UpdateRunningToTarget()
        {
            if (_targetBin != null)
            {
                if (MoveTowards(_targetBin.transform.position, RUN_SPEED, STEAL_DISTANCE))
                {
                    _state = RatState.StealingFromBin;
                    _stateTimer = STEAL_SECONDS;
                }
            }
            else if (_targetSlot != null)
            {
                if (MoveTowards(_climbBasePoint, RUN_SPEED, 0.25f))
                {
                    _controller.enabled = false; // 선반 콜라이더에 밀리지 않도록 등반 동안 끈다
                    _state = RatState.Climbing;
                }
            }
            else
            {
                BeginFleeing();
                return;
            }

            // 가구 사이에 끼어 전진하지 못하면 도둑질을 포기하고 도주로 전환한다
            if (IsStuck())
            {
                Debug.Log("[Rat] 길이 막혀 도둑질 포기 — 도주");
                BeginFleeing();
            }
        }

        private void UpdateStealingFromBin()
        {
            _stateTimer -= Time.deltaTime;

            // 훔치는 동안 제자리에서 두리번거리는 연출
            transform.Rotate(0f, Mathf.Sin(Time.time * 10f) * 120f * Time.deltaTime, 0f);

            if (_stateTimer > 0f)
            {
                return;
            }

            if (_targetBin != null && _targetBin.StealOne())
            {
                // 훔친 재고를 실물로 만들어 등에 인다 — 맞으면 이 실물이 바닥에 떨어진다
                CarryItem(_targetBin.CreateLootItem(transform.position));
                Debug.Log($"[Rat] {_targetBin.DisplayName} 1개 도난! 뒷문으로 도주 ({FLEE_SECONDS}초)");
            }
            BeginFleeing();
        }

        private void UpdateClimbing()
        {
            // 오르기 자세: 벽(선반)을 마주보고 코가 위를 향한다
            SetClimbPose(noseDown: false);

            transform.position = Vector3.MoveTowards(transform.position, _climbTopPoint, CLIMB_SPEED * Time.deltaTime);
            if (Vector3.Distance(transform.position, _climbTopPoint) < 0.05f)
            {
                _state = RatState.Grabbing;
                _stateTimer = GRAB_SECONDS;
            }
        }

        /// <summary>
        /// 등반 자세 — 배는 벽(선반)에 붙이고 등이 바깥을 보게 몸을 세운다.
        /// 오르기는 코가 위, 내려오기는 코가 아래(머리부터)를 향한다.
        /// </summary>
        private void SetClimbPose(bool noseDown)
        {
            Vector3 outward = _climbBasePoint - _climbTopPoint;
            outward.y = 0f;
            if (outward.sqrMagnitude < 0.0001f)
            {
                return;
            }
            outward.Normalize();
            // up 벡터(= 쥐의 등 방향)를 바깥쪽으로 지정 — 등이 항상 실내 쪽에서 보인다
            transform.rotation = noseDown
                ? Quaternion.LookRotation(Vector3.down, outward)
                : Quaternion.LookRotation(Vector3.up, outward);
        }

        private void UpdateGrabbing()
        {
            _stateTimer -= Time.deltaTime;
            if (_stateTimer > 0f)
            {
                return;
            }

            Scripts.PickupableItem stolen = _targetSlot != null ? _targetSlot.TakeTopForTheft() : null;
            if (stolen != null)
            {
                CarryItem(stolen);
                Debug.Log($"[Rat] 선반 {_targetSlot.IngredientName} 1개 도난! 뒷문으로 도주 ({FLEE_SECONDS}초)");
            }
            _state = RatState.Descending;
        }

        private void UpdateDescending()
        {
            // 내려오기 자세: 머리부터 아래를 보며 내려온다 (뒷걸음질 방지)
            SetClimbPose(noseDown: true);

            transform.position = Vector3.MoveTowards(transform.position, _climbBasePoint, CLIMB_SPEED * Time.deltaTime);
            if (Vector3.Distance(transform.position, _climbBasePoint) < 0.06f)
            {
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f); // 자세 복귀
                _controller.enabled = true;
                BeginFleeing();
            }
        }

        /// <summary>
        /// 도주 시작 — 주방의 빈 통로(z≈22.3 라인)와 조리 카운터 양옆 틈을 따라가는
        /// 경유지 사슬을 짜서 가구를 정면으로 만나지 않게 한다 (Maps 지형 상수 기반).
        /// 경로 총 길이 기준으로 FLEE_SECONDS가 걸리도록 속도를 역산한다.
        /// </summary>
        private void BeginFleeing()
        {
            const float LANE_Z = 22.3f;        // 조리 카운터(뒷벽)와 재료통 카운터 사이 빈 통로
            const float COUNTER_MIN_X = 9f;    // 재료통 카운터(SI_Prop_ButcherCounter_02)가 차지하는 x 구간
            const float COUNTER_MAX_X = 16f;

            _fleePath.Clear();
            Vector3 position = transform.position;

            if (position.z > 23f)
            {
                // 뒷벽 조리대 뒤편(음료/디저트 선반 쪽)이라면 우선 통로로 내려온다
                _fleePath.Add(new Vector3(Mathf.Clamp(position.x, 5f, 22.5f), 0f, LANE_Z));
            }
            else if (position.z < 21f)
            {
                // 통로 남쪽(재료통 주변)이라면 카운터 양옆 틈으로 돌아 통로에 올라간다
                float gapX = position.x < COUNTER_MIN_X || position.x > COUNTER_MAX_X
                    ? Mathf.Clamp(position.x, 4.9f, 21f)                       // 이미 틈 라인이면 그대로 북진
                    : (position.x < 12.5f ? COUNTER_MIN_X - 1f : COUNTER_MAX_X + 1f); // 가까운 쪽 틈으로
                _fleePath.Add(new Vector3(gapX, 0f, position.z));
                _fleePath.Add(new Vector3(gapX, 0f, LANE_Z));
            }

            _fleePath.Add(_exitApproachPoint);
            _fleePath.Add(_exitPoint);
            _fleeIndex = 0;

            float totalDistance = 0f;
            Vector3 previous = position;
            foreach (Vector3 waypoint in _fleePath)
            {
                Vector3 leg = waypoint - previous;
                leg.y = 0f;
                totalDistance += leg.magnitude;
                previous = waypoint;
            }
            _fleeSpeed = Mathf.Max(0.6f, totalDistance / FLEE_SECONDS); // 문 바로 옆에서 훔쳐도 너무 굼뜨지 않게 하한

            _stuckTimer = 0f;
            _stuckStrikes = 0;
            _state = RatState.Fleeing;
        }

        private void UpdateFleeing()
        {
            // 끼임 우회 중 — 잠깐 옆걸음으로 빠져나온 뒤 경로에 복귀한다
            if (_detourTimer > 0f)
            {
                _detourTimer -= Time.deltaTime;
                MoveInDirection(_detourDirection, Mathf.Max(_fleeSpeed, 1.2f));
                return;
            }

            bool isLastLeg = _fleeIndex >= _fleePath.Count - 1;
            Vector3 destination = _fleePath[Mathf.Min(_fleeIndex, _fleePath.Count - 1)];
            float arriveDistance = isLastLeg ? EXIT_DISTANCE : 0.3f;
            if (MoveTowards(destination, _fleeSpeed, arriveDistance))
            {
                if (!isLastLeg)
                {
                    _fleeIndex++;
                    return;
                }

                if (_carriedItem != null)
                {
                    Debug.Log("[Rat] 재료를 들고 뒷문으로 도망갔다...");
                }
                Destroy(gameObject); // 등에 진 재료는 자식이라 함께 사라진다
                return;
            }

            // 가구에 끼면 우선 좌/우 옆걸음으로 우회를 시도하고,
            // 세 번을 우회해도 못 빠져나올 때만 마지막 수단으로 틈새 통과(충돌 해제)를 쓴다
            if (IsStuck())
            {
                _stuckStrikes++;
                if (_stuckStrikes >= 3 && _controller.enabled)
                {
                    Debug.Log("[Rat] 우회 실패 — 벽틈으로 비집고 도주 (최후 폴백)");
                    _controller.enabled = false;
                    return;
                }

                Vector3 toDestination = destination - transform.position;
                toDestination.y = 0f;
                float side = Random.value < 0.5f ? 90f : -90f;
                _detourDirection = Quaternion.Euler(0f, side, 0f) * toDestination.normalized;
                _detourTimer = 0.6f;
            }
        }

        /// <summary>지정 방향으로 잠깐 이동한다 (끼임 우회용) — 충돌 규칙은 MoveTowards와 동일.</summary>
        private void MoveInDirection(Vector3 direction, float speed)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(direction), TURN_SPEED_DEGREES * Time.deltaTime);
            Vector3 step = direction.normalized * (speed * Time.deltaTime);
            if (_controller != null && _controller.enabled)
            {
                _controller.Move(step + Vector3.down * (2f * Time.deltaTime));
            }
            else
            {
                transform.position += step;
            }
        }

        /// <summary>
        /// 대걸레 타격 반응 — HITS_TO_KILL대를 채워야 퇴치된다. 맞을 때마다 찍찍 소리가
        /// (이전 재생을 끊고) 새로 시작되고 몸이 잠깐 붉게 번쩍인다.
        /// 퇴치되면 등에 진 재료를 그 자리에 떨구고 점점 투명해지며 사라진다.
        /// </summary>
        public void OnMopWhacked()
        {
            if (_state == RatState.Dying)
            {
                return;
            }

            GameSfx.PlayRatDeath(); // 맞을 때마다 재생 — 이전 찍찍이는 끊긴다

            _hitCount++;
            if (_hitCount < HITS_TO_KILL)
            {
                StartCoroutine(FlashHitColor());
                Debug.Log($"[Rat] 타격 {_hitCount}/{HITS_TO_KILL}");
                return;
            }

            _state = RatState.Dying;
            DropCarriedItem();
            Active.Remove(this); // 사라지는 동안 중복 타격 대상에서 제외
            StartCoroutine(FadeOutAndDie());
        }

        /// <summary>훔친 실물 재료를 등에 인다 — 콜라이더/줍기 판정을 꺼서 운반 중 간섭을 막는다.</summary>
        private void CarryItem(Scripts.PickupableItem item)
        {
            if (item == null)
            {
                return;
            }
            _carriedItem = item;
            foreach (Collider itemCollider in item.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = false;
            }
            item.enabled = false; // 운반 중에는 F 줍기 대상에서 제외
            item.transform.SetParent(transform, false);
            item.transform.localPosition = new Vector3(0f, 0.3f, -0.02f);
            item.transform.localRotation = Quaternion.identity;
        }

        /// <summary>등에 진 재료를 그 자리 바닥에 떨군다 — 플레이어가 주워 되돌릴 수 있는 상태로 복원.</summary>
        private void DropCarriedItem()
        {
            if (_carriedItem == null)
            {
                Debug.Log("[Rat] 대걸레에 맞고 퇴치됨");
                return;
            }

            _carriedItem.transform.SetParent(null, true);
            _carriedItem.transform.position = new Vector3(transform.position.x, 0.1f, transform.position.z);
            _carriedItem.transform.rotation = Quaternion.identity;
            foreach (Collider itemCollider in _carriedItem.GetComponentsInChildren<Collider>())
            {
                itemCollider.enabled = true;
            }
            _carriedItem.enabled = true;
            Debug.Log($"[Rat] 대걸레에 맞고 {_carriedItem.name}을(를) 떨어뜨림");
            _carriedItem = null;
        }

        /// <summary>
        /// 수평 직선 조향 이동. 도착하면 true. CharacterController가 켜져 있으면 그 경로로
        /// 이동해 가구에 막히고 벽을 따라 미끄러진다 (끄여 있으면 직접 이동 — 등반/틈새 통과).
        /// </summary>
        private bool MoveTowards(Vector3 destination, float speed, float arriveDistance)
        {
            Vector3 delta = destination - transform.position;
            delta.y = 0f;
            if (delta.magnitude <= arriveDistance)
            {
                return true;
            }

            Quaternion look = Quaternion.LookRotation(delta);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, TURN_SPEED_DEGREES * Time.deltaTime);

            Vector3 step = delta.normalized * (speed * Time.deltaTime);
            if (_controller != null && _controller.enabled)
            {
                _controller.Move(step + Vector3.down * (2f * Time.deltaTime)); // 하향분은 접지 유지용
            }
            else
            {
                transform.position += step;
            }
            return false;
        }

        /// <summary>제자리에 갇혔는지 감시 — STUCK_GIVE_UP_SECONDS 동안 거의 못 움직이면 true.</summary>
        private bool IsStuck()
        {
            float moved = (transform.position - _lastPosition).magnitude;
            _lastPosition = transform.position;
            if (moved < 0.005f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer >= STUCK_GIVE_UP_SECONDS)
                {
                    _stuckTimer = 0f;
                    return true;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
            return false;
        }

        /// <summary>검거 전 타격 피드백 — 몸 전체를 잠깐 붉게 물들였다가 원색으로 되돌린다.</summary>
        private IEnumerator FlashHitColor()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    _ownedMaterials[i].color = Color.Lerp(_baseColors[i], new Color(1f, 0.25f, 0.2f), 0.7f);
                }
            }

            yield return new WaitForSeconds(0.2f);

            // 그 사이 퇴치됐으면 페이드 코루틴이 색을 관리하므로 손대지 않는다
            if (_state == RatState.Dying)
            {
                yield break;
            }

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    _ownedMaterials[i].color = _baseColors[i];
                }
            }
        }

        /// <summary>
        /// 점점 투명해지며 소멸한다. 몸이 쓰던 Standard 머티리얼을 그 자리에서 Fade 모드로
        /// 전환한다 — 다른 셰이더로 갈아끼우면 조명 반응이 달라져 색이 변한다(파랗게 뜨던 문제).
        /// </summary>
        private IEnumerator FadeOutAndDie()
        {
            var fadeMaterials = new List<Material>();
            for (int i = 0; i < _renderers.Count; i++)
            {
                if (_renderers[i] == null)
                {
                    continue;
                }
                Material fadeMaterial = _renderers[i].material; // 조립 때 만든 인스턴스 그대로
                MakeStandardMaterialFade(fadeMaterial);
                fadeMaterial.color = _baseColors[i]; // 타격 번쩍임(붉은색) 도중 죽었어도 원색으로 페이드
                fadeMaterials.Add(fadeMaterial);
            }

            float elapsed = 0f;
            while (elapsed < FADE_SECONDS)
            {
                elapsed += Time.deltaTime;
                float alpha = 1f - Mathf.Clamp01(elapsed / FADE_SECONDS);
                foreach (Material fadeMaterial in fadeMaterials)
                {
                    Color color = fadeMaterial.color;
                    color.a = alpha;
                    fadeMaterial.color = color;
                }
                yield return null;
            }

            Destroy(gameObject);
        }

        /// <summary>프리미티브 조합으로 쥐 형태를 만든다 (전용 모델 없이 동작).</summary>
        private void BuildBody()
        {
            var bodyColor = new Color(0.42f, 0.4f, 0.45f);   // 회색 몸통
            var earColor = new Color(0.75f, 0.55f, 0.6f);    // 분홍 귀
            var pupilColor = new Color(0.05f, 0.05f, 0.05f); // 검은 눈동자
            AddPart(PrimitiveType.Sphere, new Vector3(0f, 0.11f, 0f), new Vector3(0.26f, 0.16f, 0.4f), bodyColor);        // 몸통 (둥근 실루엣)
            AddPart(PrimitiveType.Sphere, new Vector3(0f, 0.16f, 0.2f), new Vector3(0.16f, 0.13f, 0.18f), bodyColor);     // 머리
            AddPart(PrimitiveType.Sphere, new Vector3(-0.05f, 0.24f, 0.18f), new Vector3(0.07f, 0.07f, 0.03f), earColor); // 왼귀
            AddPart(PrimitiveType.Sphere, new Vector3(0.05f, 0.24f, 0.18f), new Vector3(0.07f, 0.07f, 0.03f), earColor);  // 오른귀
            // 눈 — 회색 몸에서 또렷이 보이도록 흰자 + 검은 눈동자 2겹 (만화식)
            AddPart(PrimitiveType.Sphere, new Vector3(-0.045f, 0.19f, 0.27f), new Vector3(0.055f, 0.055f, 0.03f), Color.white);
            AddPart(PrimitiveType.Sphere, new Vector3(0.045f, 0.19f, 0.27f), new Vector3(0.055f, 0.055f, 0.03f), Color.white);
            AddPart(PrimitiveType.Sphere, new Vector3(-0.045f, 0.19f, 0.285f), new Vector3(0.028f, 0.028f, 0.02f), pupilColor);
            AddPart(PrimitiveType.Sphere, new Vector3(0.045f, 0.19f, 0.285f), new Vector3(0.028f, 0.028f, 0.02f), pupilColor);
            AddPart(PrimitiveType.Capsule, new Vector3(0f, 0.09f, -0.28f), new Vector3(0.03f, 0.12f, 0.03f), bodyColor, new Vector3(80f, 0f, 0f)); // 꼬리
        }

        private GameObject AddPart(PrimitiveType type, Vector3 localPosition, Vector3 localScale, Color color, Vector3 localEuler = default)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>()); // 몸통 물리는 CharacterController가 전담 — 파트 콜라이더 불필요
            part.transform.SetParent(transform, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.transform.localEulerAngles = localEuler;

            Renderer partRenderer = part.GetComponent<Renderer>();
            Material material = partRenderer.material; // 인스턴스 머티리얼 — OnDestroy에서 파기한다
            material.color = color;
            // 무광 처리 — 기본 광택(0.5)이 하늘 반사로 푸르게 번들거리던 문제 방지 (페이드 중 더 도드라짐)
            material.SetFloat("_Glossiness", 0f);
            material.SetFloat("_Metallic", 0f);
            _ownedMaterials.Add(material);
            _renderers.Add(partRenderer);
            _baseColors.Add(color);
            return part;
        }

        /// <summary>
        /// Standard 셰이더 머티리얼을 Fade(알파 블렌드) 모드로 전환한다.
        /// 인스펙터의 Rendering Mode 드롭다운이 하는 일을 코드로 재현한 것 — 색·조명 반응은 그대로다.
        /// </summary>
        private static void MakeStandardMaterialFade(Material material)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
