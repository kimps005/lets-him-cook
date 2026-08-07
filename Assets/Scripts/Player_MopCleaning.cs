using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 대걸레 청소 상호작용 (기획서 §4: 플레이어가 직접 대걸레로 오염 제거).
    /// 대걸레를 손에 든 채 오염(Contamination) 근처에서 F를 꾹 누르면
    /// 오염이 점점 줄어들다가 제거된다. 도마 썰기(F 홀드)와 동일한 조작 규약이다.
    /// 실행 순서 160: 손 든 아이템을 세우는 Player_ItemPickup(150)의 LateUpdate 뒤에
    /// 대걸레 전용 파지 자세(몸 기준 고정, 헤드가 바닥에 닿는 기울임)로 덮어쓴다.
    /// </summary>
    [DefaultExecutionOrder(160)]
    [RequireComponent(typeof(Player_ItemPickup))]
    public class Player_MopCleaning : MonoBehaviour
    {
        [Header("청소 설정")]
        [SerializeField] private KeyCode _cleanKey = KeyCode.F;
        [SerializeField] private float _cleanRange = 1.5f;

        [Tooltip("F를 꾹 누르고 있어야 하는 시간(초)")]
        [SerializeField] private float _cleanHoldSeconds = 1f;

        [Tooltip("이 접두사로 시작하는 아이템을 들고 있어야 청소할 수 있다")]
        [SerializeField] private string _mopNamePrefix = "Mop";

        [Header("파지 자세 (몸 기준 고정)")]
        [Tooltip("그립(피벗) 지점의 몸 기준 오프셋 — x: 오른쪽, y: 높이, z: 앞")]
        [SerializeField] private Vector3 _gripOffset = new Vector3(0.35f, 1.05f, 0.45f);

        [Tooltip("봉을 앞으로 기울이는 각도(도) — 헤드가 전방 바닥에 닿는 자세")]
        [SerializeField] private float _leanAngle = 20f;

        [Tooltip("봉 상단을 화면 중앙 쪽으로 기울이는 롤 각도(도) — 위를 볼 때 봉이 시야에 들어오게 한다")]
        [SerializeField] private float _rollAngle = 12f;

        [Tooltip("시선을 위로 올릴 때 대걸레를 들어올리는 최대 높이(m) — 봉이 시야에 들어오는 연출")]
        [SerializeField] private float _lookUpLift = 0.85f;

        [Header("스윙(타격) 설정 — 쥐·먹튀 손님 퇴치")]
        [Tooltip("스윙 타격이 닿는 수평 거리(m)")]
        [SerializeField] private float _whackRange = 3.4f; // 기존 2.4의 1.4배 — 먹튀범 추격이 덜 빡빡하게

        [Tooltip("몸 정면 기준 타격 판정 부채꼴 각도(도)")]
        [SerializeField] private float _whackArcDegrees = 120f;

        [Tooltip("스윙 한 번의 동작 시간(초) — 이 시간 동안 재입력은 무시된다")]
        [SerializeField] private float _swingSeconds = 0.45f;

        [Tooltip("스윙 때 손이 잡는 지점이 대걸레 피벗에서 위로 떨어진 거리(m) — 봉 끝을 쥐어야 손 아래 토막이 반대로 튀지 않는다")]
        [SerializeField] private float _swingGripLocalHeight = 0.9f;

        private Player_ItemPickup _itemPickup;
        private UnityEngine.Camera _camera;
        private Camera.CameraRig _cameraRig; // 1인칭/3인칭 판별용 — 3인칭에서는 파지 기준점을 손 뼈대로 바꾼다
        private Gameplay.Contamination _target;
        private Vector3 _targetOriginalScale;
        private float _cleanTimer;
        private float _swingTimer;   // 남은 스윙 시간 — 0 초과면 스윙 중
        private bool _swingHitDone;  // 이번 스윙의 타격 판정을 이미 했는지

        private void Awake()
        {
            _itemPickup = GetComponent<Player_ItemPickup>();
        }

        private void Start()
        {
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
            _cameraRig = FindFirstObjectByType<Camera.CameraRig>(); // 없는 씬(ServeMode 등)에서는 1인칭 파지로 동작
        }

        private void Update()
        {
            // 대걸레를 들고 있지 않으면 청소/스윙 불가 — 진행 중이던 오염은 원상 복구한다
            if (!IsHoldingMop())
            {
                ResetProgress();
                _swingTimer = 0f;
                return;
            }

            // 좌클릭 스윙은 청소(F 홀드)와 독립 동작 — 오염이 없어도 쥐/먹튀 손님을 때릴 수 있다
            UpdateSwing();

            Gameplay.Contamination nearest = FindNearestContamination();
            if (nearest == null)
            {
                ResetProgress();
                return;
            }

            // 청소 대상이 바뀌면 진행도를 리셋한다 (이전 대상 크기 복구 포함)
            if (nearest != _target)
            {
                ResetProgress();
                _target = nearest;
                _targetOriginalScale = nearest.transform.localScale;
            }

            if (!Input.GetKey(KeyBindings.ResolveInteract(_cleanKey)))
            {
                // 키를 뗐으면 진행도만 리셋하고 대상 추적은 유지한다
                _cleanTimer = 0f;
                _target.transform.localScale = _targetOriginalScale;
                return;
            }

            // F 홀드 진행: 닦이는 연출로 오염을 점점 축소한다
            _cleanTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(_cleanTimer / _cleanHoldSeconds);
            _target.transform.localScale = _targetOriginalScale * (1f - progress * 0.8f);

            if (_cleanTimer >= _cleanHoldSeconds)
            {
                FinishCleaning(_target);
            }
        }

        // 손 뼈대는 시선 각도에 따라 움직여서 아래를 보면 대걸레가 화면 밖으로 빠진다.
        // 대걸레만은 몸(루트) 기준 고정 자세로 매 프레임 덮어써서,
        // 아래를 보면 헤드(바닥), 위를 보면 봉만 보이도록 한다.
        private void LateUpdate()
        {
            if (!IsHoldingMop())
            {
                return;
            }

            PickupableItem held = _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex);
            Quaternion bodyYaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            // 3인칭에서는 몸 기준 고정 오프셋이 "허공에 뜬 대걸레"로 보인다 — 캐릭터 전신이
            // 화면에 나오므로 파지 기준점을 실제 오른손 뼈대 위치로 바꿔 손에 쥔 것처럼 보이게 한다.
            // (1인칭 화면 연출용 오프셋/들어올림은 1인칭에서만 적용)
            bool firstPerson = _cameraRig == null || _cameraRig.IsFirstPersonActive;
            Transform handBone = _itemPickup.HandBone;
            bool useHandAnchor = !firstPerson && handBone != null;

            // 시선을 위로 올릴수록 대걸레를 들어올린다 (봉 상단이 시야에 들어오는 연출).
            // 카메라 x오일러(0~90=아래, 270~360=위)를 부호 있는 피치로 변환해 사용한다.
            float lift = 0f;
            if (_camera != null && !useHandAnchor)
            {
                float pitch = _camera.transform.eulerAngles.x;
                float signedPitch = pitch > 180f ? pitch - 360f : pitch;
                lift = Mathf.Clamp01(-signedPitch / 40f) * _lookUpLift;
            }

            // 스윙(내려찍기): 헤드를 어깨 뒤로 들어올렸다가 정면 바닥으로 내려찍는다.
            // 평소 파지가 헤드 위(피치 200°)라 들어올림→타격이 끊김 없이 이어진다.
            // 피치 하한 55°는 헤드가 바닥(y≈0.16)을 때리되 파고들지 않는 값.
            if (_swingTimer > 0f)
            {
                float progress = 1f - _swingTimer / _swingSeconds;   // 0→1
                float pitch;
                if (progress < 0.3f)
                {
                    float t = progress / 0.3f;
                    pitch = Mathf.Lerp(200f, 250f, 1f - (1f - t) * (1f - t)); // 들어올림 (감속)
                }
                else if (progress < 0.6f)
                {
                    float t = (progress - 0.3f) / 0.3f;
                    pitch = Mathf.Lerp(250f, 60f, t * t);                     // 내려찍기 (가속)
                }
                else
                {
                    float t = (progress - 0.6f) / 0.4f;
                    pitch = Mathf.Lerp(60f, 200f, t * t * (3f - 2f * t));     // 복귀 (스무스)
                }

                Quaternion swingRotation = bodyYaw * Quaternion.Euler(pitch, 0f, _rollAngle);
                Vector3 handPosition = useHandAnchor
                    ? handBone.position
                    : transform.position + bodyYaw * _gripOffset;
                held.transform.rotation = swingRotation;
                // 손(그립) 위치 고정 — 피벗을 그립 기준으로 역산해 봉이 손 안에서 도는 것처럼 보이게 한다
                held.transform.position = handPosition - swingRotation * (Vector3.up * _swingGripLocalHeight);
                return;
            }

            // 평소 파지: 봉을 뒤집어 헤드가 위로 오게 든다 (+180° — 모델은 헤드가 로컬 -Y).
            Quaternion holdRotation = bodyYaw * Quaternion.Euler(_leanAngle + 180f, 0f, _rollAngle);
            held.transform.rotation = holdRotation;
            if (useHandAnchor)
            {
                // 3인칭: 봉의 그립 지점(피벗에서 위로 _swingGripLocalHeight)이 손 뼈대에 오도록 역산 — 손에 쥔 모습
                held.transform.position = handBone.position - holdRotation * (Vector3.up * _swingGripLocalHeight);
            }
            else
            {
                held.transform.position = transform.position + bodyYaw * _gripOffset + Vector3.up * lift;
            }
        }

        /// <summary>좌클릭 스윙 입력·진행 처리. 스윙 중간(헤드가 정면을 지나는 시점)에 1회 타격 판정한다.</summary>
        private void UpdateSwing()
        {
            // UI가 떠 있는 동안에는 새 스윙을 받지 않는다 — 설정(ESC)·주문표·가구 상점은 커서를
            // 해제하므로 lockState로, 레시피 북은 커서를 잠근 채 열리므로 IsBookOpen으로 판정한다.
            // (메뉴 클릭이 스윙으로 새던 버그 방지)
            if (Input.GetMouseButtonDown(0) && _swingTimer <= 0f
                && Cursor.lockState == CursorLockMode.Locked
                && !Gameplay.RecipeBookUI.IsBookOpen)
            {
                _swingTimer = _swingSeconds;
                _swingHitDone = false;
                Gameplay.GameSfx.PlayMopSwing(); // 휙 — 재생기 없는 씬(ServeMode)에서는 무음
            }

            if (_swingTimer <= 0f)
            {
                return;
            }

            _swingTimer -= Time.deltaTime;

            // 타격 판정은 내려찍기가 바닥에 닿는 순간(진행 60%)에 1회
            if (!_swingHitDone && _swingTimer <= _swingSeconds * 0.4f)
            {
                _swingHitDone = true;
                DoWhack();
            }
        }

        /// <summary>전방 부채꼴 안의 쥐/먹튀 손님을 타격한다. 등록 목록만 훑으므로 프레임당 Find가 없다.</summary>
        private void DoWhack()
        {
            // 역순 순회 — 타격 반응(OnMopWhacked)이 목록에서 자신을 제거해도 안전하다
            for (int i = Gameplay.Rat.Active.Count - 1; i >= 0; i--)
            {
                Gameplay.Rat rat = Gameplay.Rat.Active[i];
                if (rat != null && IsInWhackArc(rat.transform.position))
                {
                    rat.OnMopWhacked();
                }
            }

            for (int i = Gameplay.Customer.Active.Count - 1; i >= 0; i--)
            {
                Gameplay.Customer customer = Gameplay.Customer.Active[i];
                if (customer != null && customer.IsDineDashing && IsInWhackArc(customer.transform.position))
                {
                    customer.OnMopWhacked();
                }
            }
        }

        /// <summary>타격 부채꼴(수평 거리 + 정면 각도) 판정.</summary>
        private bool IsInWhackArc(Vector3 targetPosition)
        {
            Vector3 delta = targetPosition - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude > _whackRange * _whackRange)
            {
                return false;
            }
            return Vector3.Angle(transform.forward, delta) <= _whackArcDegrees * 0.5f;
        }

        /// <summary>손에 든 아이템이 대걸레인지 판정한다.</summary>
        private bool IsHoldingMop()
        {
            if (_itemPickup == null || !_itemPickup.IsHoldingItem)
            {
                return false;
            }

            PickupableItem held = _itemPickup.GetItemInSlot(_itemPickup.HeldSlotIndex);
            return held != null && held.name.StartsWith(_mopNamePrefix);
        }

        /// <summary>청소 범위 내 최근접 오염을 찾는다. 오염 수가 적으므로 선형 탐색 O(n)으로 충분하다.</summary>
        private Gameplay.Contamination FindNearestContamination()
        {
            Gameplay.Contamination nearest = null;
            float nearestSqrDistance = _cleanRange * _cleanRange;

            for (int i = 0; i < Gameplay.Contamination.Active.Count; i++)
            {
                Gameplay.Contamination candidate = Gameplay.Contamination.Active[i];
                if (candidate == null)
                {
                    continue;
                }

                Vector3 delta = candidate.transform.position - transform.position;
                delta.y = 0f; // 바닥 오염이므로 수평 거리로만 판정한다
                if (delta.sqrMagnitude <= nearestSqrDistance)
                {
                    nearestSqrDistance = delta.sqrMagnitude;
                    nearest = candidate;
                }
            }

            return nearest;
        }

        /// <summary>청소 완료: 오염을 제거하고 진행 상태를 초기화한다.</summary>
        private void FinishCleaning(Gameplay.Contamination target)
        {
            Debug.Log($"[Player_MopCleaning] 오염 제거: {target.name}");
            Destroy(target.gameObject);
            _target = null;
            _cleanTimer = 0f;
        }

        /// <summary>진행도를 리셋하고, 축소 중이던 오염이 있으면 원래 크기로 복구한다.</summary>
        private void ResetProgress()
        {
            if (_target != null)
            {
                _target.transform.localScale = _targetOriginalScale;
            }
            _target = null;
            _cleanTimer = 0f;
        }
    }
}
