using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 청소 시스템의 오염 생성기 (기획서 §4 오염 생성 규칙).
    /// 일정 주기(40~50초 간격 랜덤)마다 주방 바닥의 지정 영역 안 랜덤 위치에
    /// 물 또는 소스 오염 프리팹을 하나 생성한다.
    /// </summary>
    public class ContaminationSpawner : MonoBehaviour
    {
        [Header("오염 프리팹 (물/소스 — 랜덤 선택)")]
        [SerializeField] private GameObject[] _spillPrefabs;

        [Header("생성 주기 (기획서: 40~50초 랜덤)")]
        [SerializeField] private float _minIntervalSeconds = 40f;
        [SerializeField] private float _maxIntervalSeconds = 50f;

        [Header("생성 영역 (주방 바닥, 월드 좌표 XZ 사각형)")]
        [SerializeField] private Vector3 _areaCenter;
        [SerializeField] private Vector2 _areaSize = new Vector2(10f, 3f);

        [Tooltip("바닥과의 z-fighting을 피하기 위한 표면 높이 오프셋")]
        [SerializeField] private float _surfaceOffsetY = 0.01f;

        [Header("토글")]
        [Tooltip("오염 생성을 켜고 끄는 키")]
        [SerializeField] private KeyCode _toggleKey = KeyCode.F10;

        private float _spawnTimer;
        private bool _spawningEnabled = false; // 기본 꺼짐 (기획 조정 중) — F10으로 다시 켠다

        private void Start()
        {
            // 방어적 검증: 프리팹이 없으면 생성 자체가 불가능하므로 시작 시 한 번만 검사한다
            if (_spillPrefabs == null || _spillPrefabs.Length == 0)
            {
                Debug.LogError("[ContaminationSpawner] 오염 프리팹이 비어 있습니다.", this);
                enabled = false;
                return;
            }

            _spawnTimer = NextInterval();
        }

        private void Update()
        {
            // F10으로 오염 생성을 켜고 끈다 (이미 생성된 오염은 그대로 남아 청소 대상 유지)
            if (Input.GetKeyDown(_toggleKey))
            {
                _spawningEnabled = !_spawningEnabled;
                Debug.Log($"[ContaminationSpawner] 오염 생성 {(_spawningEnabled ? "켜짐" : "꺼짐")} ({_toggleKey})");
            }

            if (!_spawningEnabled)
            {
                return;
            }

            _spawnTimer -= Time.deltaTime;
            if (_spawnTimer > 0f)
            {
                return;
            }

            _spawnTimer = NextInterval();
            SpawnSpill();
        }

        /// <summary>다음 생성까지의 대기 시간을 40~50초 범위에서 랜덤으로 뽑는다.</summary>
        private float NextInterval()
        {
            return Random.Range(_minIntervalSeconds, _maxIntervalSeconds);
        }

        /// <summary>영역 내 랜덤 위치에 오염 프리팹 하나를 생성한다.</summary>
        private void SpawnSpill()
        {
            GameObject prefab = _spillPrefabs[Random.Range(0, _spillPrefabs.Length)];
            if (prefab == null)
            {
                Debug.LogWarning("[ContaminationSpawner] 프리팹 배열에 빈 항목이 있습니다.", this);
                return;
            }

            Vector3 position = new Vector3(
                _areaCenter.x + Random.Range(-_areaSize.x, _areaSize.x) * 0.5f,
                _areaCenter.y + _surfaceOffsetY,
                _areaCenter.z + Random.Range(-_areaSize.y, _areaSize.y) * 0.5f);

            // 자국 모양이 단조롭지 않도록 Y축 랜덤 회전을 준다
            Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            GameObject spill = Instantiate(prefab, position, rotation, transform);
            spill.name = prefab.name;
            Debug.Log($"[ContaminationSpawner] 오염 생성: {spill.name} @ {position}");
        }

        // 씬 뷰에서 생성 영역을 확인할 수 있도록 기즈모를 그린다
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.8f);
            Gizmos.DrawWireCube(_areaCenter, new Vector3(_areaSize.x, 0.05f, _areaSize.y));
        }
    }
}
