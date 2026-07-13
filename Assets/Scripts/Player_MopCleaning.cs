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

        private Player_ItemPickup _itemPickup;
        private UnityEngine.Camera _camera;
        private Gameplay.Contamination _target;
        private Vector3 _targetOriginalScale;
        private float _cleanTimer;

        private void Awake()
        {
            _itemPickup = GetComponent<Player_ItemPickup>();
        }

        private void Start()
        {
            _camera = UnityEngine.Camera.main; // 매 프레임 탐색 금지 규칙에 따라 1회 캐싱
        }

        private void Update()
        {
            // 대걸레를 들고 있지 않으면 청소 불가 — 진행 중이던 오염은 원상 복구한다
            if (!IsHoldingMop())
            {
                ResetProgress();
                return;
            }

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

            if (!Input.GetKey(_cleanKey))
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

            // 시선을 위로 올릴수록 대걸레를 들어올린다 (봉 상단이 시야에 들어오는 연출).
            // 카메라 x오일러(0~90=아래, 270~360=위)를 부호 있는 피치로 변환해 사용한다.
            float lift = 0f;
            if (_camera != null)
            {
                float pitch = _camera.transform.eulerAngles.x;
                float signedPitch = pitch > 180f ? pitch - 360f : pitch;
                lift = Mathf.Clamp01(-signedPitch / 40f) * _lookUpLift;
            }

            held.transform.rotation = bodyYaw * Quaternion.Euler(_leanAngle, 0f, _rollAngle);
            held.transform.position = transform.position + bodyYaw * _gripOffset + Vector3.up * lift;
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
