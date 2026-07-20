using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 길거리 행인 생성기. 시작 시 지정 수만큼 캐릭터를 인도 라인 위 무작위 위치에 생성해
    /// 좌/우 방향으로 걷게 한다 (손님과 무관한 배경 NPC — 상호작용 없음).
    /// 걷기/순환 동작은 런타임에 부착하는 Pedestrian이 담당한다 (CustomerSpawner의 런타임 DI 패턴).
    /// </summary>
    public class PedestrianSpawner : MonoBehaviour
    {
        [Header("행인 구성")]
        [Tooltip("행인 외형으로 사용할 캐릭터 프리팹 목록 (랜덤 선택)")]
        [SerializeField] private GameObject[] _characterPrefabs;

        [Tooltip("생성할 행인 수")]
        [SerializeField] private int _pedestrianCount = 3;

        [Header("보행 경로")]
        [Tooltip("도로 왼쪽 끝 X (VehiclePatrol과 동일 범위)")]
        [SerializeField] private float _minX = -60f;

        [Tooltip("도로 오른쪽 끝 X")]
        [SerializeField] private float _maxX = 82f;

        [Tooltip("행인이 걷는 인도 z 라인들 (가게 앞 길가 z=-3 기준, 무작위 배정)")]
        [SerializeField] private float[] _laneZs = { -3f, -4.3f, -14f };

        [Tooltip("보행 속도 범위 (m/s, x=최소 y=최대)")]
        [SerializeField] private Vector2 _speedRange = new Vector2(1.2f, 2.4f);

        private void Start()
        {
            // 방어적 검증: 프리팹/라인이 없으면 생성 자체가 불가능하므로 시작 시 한 번만 검사한다
            if (_characterPrefabs == null || _characterPrefabs.Length == 0 ||
                _laneZs == null || _laneZs.Length == 0)
            {
                Debug.LogError("[PedestrianSpawner] 캐릭터 프리팹/인도 라인이 비어 있습니다.", this);
                enabled = false;
                return;
            }

            for (int i = 0; i < _pedestrianCount; i++)
            {
                SpawnPedestrian();
            }
        }

        private void SpawnPedestrian()
        {
            GameObject prefab = _characterPrefabs[Random.Range(0, _characterPrefabs.Length)];
            float x = Random.Range(_minX, _maxX);
            float lane = _laneZs[Random.Range(0, _laneZs.Length)];

            GameObject instance = Instantiate(prefab, new Vector3(x, 0f, lane), Quaternion.identity, transform);
            instance.name = $"Pedestrian_{prefab.name}";

            // 외부 아트 에셋 프리팹 원본을 수정하지 않기 위해(팀 룰 4-2) Pedestrian을 런타임에 부착한다
            Pedestrian pedestrian = instance.AddComponent<Pedestrian>();
            pedestrian.Initialize(_minX, _maxX,
                Random.Range(_speedRange.x, _speedRange.y),
                Random.value < 0.5f ? 1 : -1);
        }
    }
}
