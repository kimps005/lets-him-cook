using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 플레이어가 상호작용 키(F)로 주울 수 있는 아이템임을 표시하는 마커 컴포넌트.
    /// 손 뼈대에 부착될 때 적용할 로컬 위치/회전 오프셋을 아이템별로 보정할 수 있다.
    /// </summary>
    public class PickupableItem : MonoBehaviour
    {
        [Header("손에 쥐었을 때의 오프셋")]
        [SerializeField] private Vector3 _heldLocalPosition = Vector3.zero;
        [SerializeField] private Vector3 _heldLocalEulerAngles = Vector3.zero;

        /// <summary>손 뼈대 기준 로컬 위치 오프셋.</summary>
        public Vector3 HeldLocalPosition => _heldLocalPosition;

        /// <summary>"똑바로 세워 든 자세(월드 기준)"에 곱해질 회전 오프셋. 기본값이면 아이템이 수직으로 선다.</summary>
        public Quaternion HeldLocalRotation => Quaternion.Euler(_heldLocalEulerAngles);

        // 게임 시작 시점의 원위치(선반 자리 등) — "다시 정리하기"의 복귀 지점
        private Vector3 _originPosition;
        private Quaternion _originRotation;
        private Transform _originParent;

        /// <summary>
        /// 같은 종류끼리 쌓을 수 있는 아이템인지 여부.
        /// 가공대(IngredientProcessor)가 산출물에만 true로 설정한다 — 선반 원물은 쌓기 대상이 아니다.
        /// </summary>
        public bool IsStackable { get; set; }

        /// <summary>
        /// F키 "원위치 되돌려놓기"의 대상이 되는지 여부.
        /// 재료통(IngredientBin)에서 꺼낸 아이템은 생성 지점이 통 위라서 되돌려놓기가 의미가 없고
        /// "통에 다시 넣기"와 충돌하므로, 통이 false로 설정한다.
        /// </summary>
        public bool OriginReturnEnabled { get; set; } = true;

        /// <summary>
        /// true면 빈손일 때만 에임 줍기(F)의 대상이 된다.
        /// 서빙 트레이처럼 "아이템을 든 채 조준-F"가 별도 동작(적재)으로 쓰이는 오브젝트가 설정한다.
        /// </summary>
        public bool AimPickupRequiresEmptyHand { get; set; }

        /// <summary>이 아이템이 담고 있는 재료 낱개 수 (가공 산출 묶음이면 조각 수, 일반 아이템은 1).</summary>
        public int UnitCount { get; private set; } = 1;

        // 묶음일 때 낱개 조각의 시각 오브젝트 목록 (아래→위 순서). 단일 아이템이면 null.
        private System.Collections.Generic.List<GameObject> _unitVisuals;

        /// <summary>
        /// 이 아이템을 여러 조각의 묶음으로 설정한다. 가공대(IngredientProcessor)가 산출 시 호출한다.
        /// </summary>
        /// <param name="unitVisuals">낱개 조각 오브젝트 목록 (아래→위 순서)</param>
        public void SetAsBundle(System.Collections.Generic.List<GameObject> unitVisuals)
        {
            _unitVisuals = unitVisuals;
            UnitCount = unitVisuals.Count;
        }

        /// <summary>
        /// 루트 아래 모든 렌더러를 합산한 월드 바운드를 계산한다. 렌더러가 없으면 false.
        /// 베이컨(스트립 2개)처럼 여러 메시로 구성된 아이템도 "전체 중심" 기준으로 정렬되도록,
        /// 배치/적층 정렬은 첫 렌더러만 반환하는 GetComponentInChildren 대신 이 함수를 쓴다.
        /// </summary>
        public static bool TryGetCombinedBounds(Transform root, out Bounds bounds)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return true;
        }

        /// <summary>
        /// 낱개를 지정한 수만큼 소모한다(재료통에 넣을 때 사용). 묶음이면 위쪽 조각부터 시각적으로 제거된다.
        /// 남은 낱개 수를 반환한다 — 0이면 호출자가 이 아이템 자체를 정리해야 한다.
        /// </summary>
        public int ConsumeUnits(int count)
        {
            int consumed = Mathf.Min(count, UnitCount);
            UnitCount -= consumed;

            if (_unitVisuals != null)
            {
                for (int i = 0; i < consumed && _unitVisuals.Count > 0; i++)
                {
                    GameObject top = _unitVisuals[_unitVisuals.Count - 1];
                    _unitVisuals.RemoveAt(_unitVisuals.Count - 1);
                    Destroy(top);
                }
            }

            return UnitCount;
        }

        /// <summary>
        /// 묶음 맨 위에 낱개 조각 하나를 추가한다 (선반 입고 전용). 조각의 배치는 호출자가 맡는다.
        /// </summary>
        public void AddUnit(GameObject unitVisual)
        {
            if (_unitVisuals == null)
            {
                _unitVisuals = new System.Collections.Generic.List<GameObject>();
            }
            _unitVisuals.Add(unitVisual);
            UnitCount += 1;
        }

        /// <summary>
        /// 묶음에서 맨 위 낱개 하나를 파괴하지 않고 분리해 반환한다 (버거 조립이 한 장만 올릴 때 사용).
        /// 남은 낱개가 1개뿐이거나 묶음이 아니면 null — 호출자가 아이템 자체를 통째로 쓰면 된다.
        /// </summary>
        public GameObject DetachTopUnit()
        {
            if (_unitVisuals == null || UnitCount <= 1 || _unitVisuals.Count == 0)
            {
                return null;
            }

            GameObject top = _unitVisuals[_unitVisuals.Count - 1];
            _unitVisuals.RemoveAt(_unitVisuals.Count - 1);
            UnitCount -= 1;
            return top;
        }

        /// <summary>원위치(월드 좌표). 되돌려놓기 거리 판정에 사용한다.</summary>
        public Vector3 OriginPosition => _originPosition;

        private void Awake()
        {
            _originPosition = transform.position;
            _originRotation = transform.rotation;
            _originParent = transform.parent;
        }

        /// <summary>정리 시스템(창고 선반 칸 등)이 아이템의 원위치를 새 자리로 갱신할 때 호출한다.</summary>
        public void SetOrigin(Vector3 position, Quaternion rotation, Transform parent)
        {
            _originPosition = position;
            _originRotation = rotation;
            _originParent = parent;
        }

        /// <summary>아이템을 게임 시작 시점의 자리(부모/위치/회전)로 되돌려놓는다.</summary>
        public void ReturnToOrigin()
        {
            transform.SetParent(_originParent);
            transform.SetPositionAndRotation(_originPosition, _originRotation);
            gameObject.SetActive(true);
        }
    }
}
