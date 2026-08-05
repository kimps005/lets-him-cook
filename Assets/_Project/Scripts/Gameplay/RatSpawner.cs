using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 쥐 스포너 (Maps 전용, 씬에 1개) — 2일차부터 영업 중에만 주방 구역(KitchenZone) 안
    /// 빈 바닥에서 쥐를 낸다. AI 학습 씬(ServeMode/AI_Maps)에는 배치하지 않는다.
    /// </summary>
    public class RatSpawner : MonoBehaviour
    {
        [Tooltip("쥐가 나오기 시작하는 일차")]
        [SerializeField] private int _minDay = 2;

        [Tooltip("스폰 간격 무작위 범위(초)")]
        [SerializeField] private float _minIntervalSeconds = 35f;
        [SerializeField] private float _maxIntervalSeconds = 60f;

        [Tooltip("동시에 존재할 수 있는 쥐의 최대 수")]
        [SerializeField] private int _maxConcurrent = 2;

        [Tooltip("하루에 나올 수 있는 쥐의 최대 수")]
        [SerializeField] private int _maxPerDay = 4;

        [Tooltip("쥐가 도주하는 뒷문 앞 좌표 (주방 뒷벽 SI_Env_Wall_Door_Small_01의 문짝 중심 기준)")]
        [SerializeField] private Vector3 _exitPoint = new Vector3(3f, 0f, 24.55f);

        [Tooltip("뒷문 앞 경유지 — 그릴·조리대 뒤편을 대각선으로 가로지르지 않도록 여기를 먼저 지난다")]
        [SerializeField] private Vector3 _exitApproachPoint = new Vector3(3f, 0f, 22.5f);

        [Tooltip("도둑질 대상 선반의 x 상한 — 창고(서쪽) 선반만 노리게 한다 (동쪽 음료·디저트 선반은 경로 없음)")]
        [SerializeField] private float _shelfTargetMaxX = 8.5f;

        private BoxCollider _kitchenBounds;
        private Scripts.IngredientBin[] _bins;
        private float _timer;
        private int _spawnedToday; // 오늘 스폰된 쥐 수 — 매일 아침 0으로 리셋

        private void Start()
        {
            // 주방 경계는 KitchenZone(씬 1개 규약)의 BoxCollider를 그대로 쓴다
            Scripts.KitchenZone zone = FindFirstObjectByType<Scripts.KitchenZone>();
            _kitchenBounds = zone != null ? zone.GetComponent<BoxCollider>() : null;
            _bins = FindObjectsByType<Scripts.IngredientBin>(FindObjectsSortMode.None);
            _timer = Random.Range(_minIntervalSeconds, _maxIntervalSeconds);

            if (_kitchenBounds == null)
            {
                Debug.LogWarning("[RatSpawner] KitchenZone이 없어 스포너를 끕니다.", this);
                enabled = false;
                return;
            }

            // 하루 상한 카운터 리셋 — 날이 바뀌는 시점 구독
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += ResetDailyCount;
            }
        }

        private void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= ResetDailyCount;
            }
        }

        private void ResetDailyCount()
        {
            _spawnedToday = 0;
        }

        private void Update()
        {
            // 해금 일차 이전·영업 시간 외에는 카운트다운 자체를 멈춘다 (시간 시스템이 없으면 스폰 안 함)
            if (TimeManager.Instance == null ||
                TimeManager.Instance.Day < _minDay ||
                TimeManager.Instance.Phase != DayPhase.Open)
            {
                return;
            }

            if (Rat.Active.Count >= _maxConcurrent || _spawnedToday >= _maxPerDay)
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }
            _timer = Random.Range(_minIntervalSeconds, _maxIntervalSeconds);
            TrySpawn();
        }

        private void TrySpawn()
        {
            Bounds bounds = _kitchenBounds.bounds;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                var candidate = new Vector3(
                    Random.Range(bounds.min.x, bounds.max.x),
                    0f,
                    Random.Range(bounds.min.z, bounds.max.z));

                // 카운터·가구와 겹치는 지점은 제외 — 쥐 몸통 부피만큼(높이 0.15~0.45, 반경 0.25)
                // 캡슐로 검사한다. 한 점 구 검사로는 상판 아래 틈 등에서 겹침 스폰이 새어 나왔다.
                // KitchenZone 자신이 트리거 콜라이더라 반드시 트리거는 무시해야 한다 (안 그러면 전 지점 불합격)
                // 캡슐 아래 끝(0.3 - 반경 0.2 = 0.1)이 바닥 콜라이더에 닿지 않게 띄운다
                if (Physics.CheckCapsule(candidate + Vector3.up * 0.3f, candidate + Vector3.up * 0.5f, 0.2f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                PickTarget(out Scripts.IngredientBin bin, out Scripts.ShelfSlot slot);
                Rat.Spawn(candidate, bin, slot, _exitPoint, _exitApproachPoint);
                _spawnedToday++;
                return;
            }
        }

        /// <summary>
        /// 재고가 있는 재료통·창고 선반 칸을 통틀어 하나를 무작위로 고른다.
        /// 전부 비었으면 둘 다 null(그냥 지나가는 쥐).
        /// </summary>
        private void PickTarget(out Scripts.IngredientBin bin, out Scripts.ShelfSlot slot)
        {
            bin = null;
            slot = null;

            var stockedBins = new System.Collections.Generic.List<Scripts.IngredientBin>();
            foreach (Scripts.IngredientBin candidate in _bins)
            {
                if (candidate != null && candidate.Count > 0)
                {
                    stockedBins.Add(candidate);
                }
            }

            var stockedSlots = new System.Collections.Generic.List<Scripts.ShelfSlot>();
            foreach (Scripts.ShelfSlot candidate in Scripts.ShelfSlot.All)
            {
                // 창고(서쪽) 선반만 대상 — 동쪽 음료·디저트 선반은 주방에서 갈 수 있는
                // 통로가 없어 목표로 잡으면 끼임→포기(빈손 도주)만 반복한다
                if (candidate != null && candidate.Count > 0 && candidate.transform.position.x < _shelfTargetMaxX)
                {
                    stockedSlots.Add(candidate);
                }
            }

            int total = stockedBins.Count + stockedSlots.Count;
            if (total == 0)
            {
                return;
            }

            int pick = Random.Range(0, total);
            if (pick < stockedBins.Count)
            {
                bin = stockedBins[pick];
            }
            else
            {
                slot = stockedSlots[pick - stockedBins.Count];
            }
        }
    }
}
