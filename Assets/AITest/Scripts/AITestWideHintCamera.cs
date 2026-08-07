using UnityEngine;

namespace AITest
{
    /// <summary>
    /// oracle 힌트(ai_prd §4.8) 가시성 판정 **전용** 광각 카메라.
    ///
    /// <para><b>왜 만드는가</b> — 지금까지 힌트는 모델의 1인칭 관측 카메라(수직 FOV 60°)를 기준으로
    /// 판정했다. 그 화각 밖은 전부 <c>not_visible</c>이 되므로, 목표가 옆·뒤에 있는 동안 힌트는
    /// "모르겠다"만 반복한다. 2026-08-01 힌트 진단 10회가 서빙 0/10으로 끝난 직접 원인이며
    /// (RESULTS_20260801.md), 녹화분 실측에서도 <c>not_visible</c>이 37.7%다.</para>
    ///
    /// <para><b>무엇을 바꾸는가</b> — 같은 위치·같은 방향에 <b>화각만 넓힌</b> 카메라를 하나 두고
    /// 힌트 판정에만 쓴다. 목표가 옆에 있으면 <c>not_visible</c> 대신 <c>left</c>/<c>right</c>가
    /// 나오므로, 힌트가 비로소 정보를 담는다.</para>
    ///
    /// <para><b>왜 위치를 옮기지 않는가</b> — <c>AITestTeleopEvalRunner.ComputeOracleHint</c>는
    /// 카메라 위치에서 목표로 가림 레이캐스트를 쏜다. 카메라를 뒤로 빼면 그 광선이 직원 자신의
    /// 몸에 먼저 맞아 오히려 전부 <c>not_visible</c>이 된다. 원점을 1인칭 카메라에 붙여두면
    /// 이미 실측 검증된 판정 기하(vla_spec §4.1 — 조준점 2.0m, 근거리 95%)를 그대로 유지한 채
    /// 화각만 바꿀 수 있다.</para>
    ///
    /// <para><b>모델 관측은 불변</b> — 이 카메라는 한 픽셀도 렌더링하지 않는다(<c>enabled=false</c>).
    /// <c>ObservationCameraRegistry</c>에도 등록하지 않으므로 배지 확대에도 관여하지 않는다.
    /// 모델이 보는 이미지는 1인칭 512×288 그대로이고 학습 데이터 규격도 건드리지 않는다.</para>
    ///
    /// <para><b>알려진 위험(OOD)</b> — 학습 데이터에는 "힌트가 <c>right</c>인데 관측 화면에는
    /// 목표가 없다"는 조합이 존재하지 않는다(녹화 당시 힌트도 60° 기준이었으므로 힌트가 있으면
    /// 항상 보였다). 넓은 힌트는 모델에게 분포 밖 입력이며, 이를 "그쪽으로 돌아라"로 해석해줄지는
    /// 실측으로만 알 수 있다. 이 카메라는 그 실측을 위한 진단 도구다.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AITestWideHintCamera : MonoBehaviour
    {
        /// <summary>기본 수직 화각(도). 16:9에서 수평 약 129°가 되어 1인칭 60°(수평 90°)보다 넓다.</summary>
        public const float DEFAULT_VERTICAL_FOV_DEGREES = 100f;

        /// <summary>관측 캡처 종횡비(512×288). 화면 해상도에 흔들리지 않도록 명시 고정한다 —
        /// <c>aspect</c>를 지정하지 않으면 Unity가 현재 게임 뷰 비율을 쓰므로 판정이 창 크기에 의존한다.</summary>
        private const float OBSERVATION_ASPECT = 512f / 288f;

        [Tooltip("힌트 판정용 수직 화각(도). 1인칭 관측은 60°이며, 넓힐수록 not_visible이 줄어든다.")]
        [SerializeField] private float _verticalFieldOfViewDegrees = DEFAULT_VERTICAL_FOV_DEGREES;

        [SerializeField] private UnityEngine.Camera _camera;

        /// <summary>힌트 판정에 넘길 카메라. 렌더링에는 쓰지 않는다.</summary>
        public UnityEngine.Camera Camera => _camera;

        public float VerticalFieldOfViewDegrees => _verticalFieldOfViewDegrees;

        /// <summary>보고용 수평 화각(도). 수직 화각과 종횡비에서 유도한다.</summary>
        public float HorizontalFieldOfViewDegrees =>
            2f * Mathf.Atan(Mathf.Tan(_verticalFieldOfViewDegrees * 0.5f * Mathf.Deg2Rad) * OBSERVATION_ASPECT)
            * Mathf.Rad2Deg;

        /// <summary>
        /// 1인칭 관측 카메라와 같은 위치·방향에 힌트 전용 카메라를 만든다.
        /// 자식으로 붙이므로 이후 리그의 yaw·pitch를 자동으로 따라간다.
        /// </summary>
        /// <param name="observationCamera">기준이 될 1인칭 관측 카메라.</param>
        /// <param name="verticalFieldOfViewDegrees">수직 화각(도). 0 이하면 기본값을 쓴다.</param>
        /// <returns>생성된 컴포넌트. 입력이 null이면 null.</returns>
        public static AITestWideHintCamera CreateUnder(
            UnityEngine.Camera observationCamera,
            float verticalFieldOfViewDegrees = DEFAULT_VERTICAL_FOV_DEGREES)
        {
            // 방어적 검증 — 배선 실패를 조용히 넘기면 힌트가 unavailable로 떨어져 진단이 무효가 된다.
            if (observationCamera == null)
            {
                Debug.LogError("[AITest] 힌트 카메라의 기준이 될 관측 카메라가 없습니다.");
                return null;
            }

            var host = new GameObject("AITestWideHintCamera");
            host.transform.SetParent(observationCamera.transform, worldPositionStays: false);
            host.transform.localPosition = Vector3.zero;
            host.transform.localRotation = Quaternion.identity;
            host.transform.localScale = Vector3.one;

            var component = host.AddComponent<AITestWideHintCamera>();
            component._verticalFieldOfViewDegrees = verticalFieldOfViewDegrees > 0f
                ? verticalFieldOfViewDegrees
                : DEFAULT_VERTICAL_FOV_DEGREES;
            component.Build(observationCamera);
            return component;
        }

        private void Build(UnityEngine.Camera observationCamera)
        {
            _camera = gameObject.AddComponent<UnityEngine.Camera>();

            // 클리핑 평면은 기준 카메라와 맞춘다 — WorldToViewportPoint의 z 판정이 여기에 걸린다.
            _camera.nearClipPlane = observationCamera.nearClipPlane;
            _camera.farClipPlane = observationCamera.farClipPlane;

            _camera.fieldOfView = _verticalFieldOfViewDegrees;
            _camera.aspect = OBSERVATION_ASPECT; // 수동 지정 — 게임 뷰 크기에 판정이 흔들리지 않게 한다

            // 렌더링 차단: 컴포넌트를 끄면 Unity가 이 카메라를 렌더 루프에서 제외한다.
            // WorldToViewportPoint는 투영·월드 행렬만 쓰므로 비활성 상태에서도 정상 동작한다.
            _camera.enabled = false;
            _camera.cullingMask = 0;
            _camera.depth = -100f;

            Debug.Log(
                $"[AITest] 광각 힌트 카메라 생성 — 수직 {_verticalFieldOfViewDegrees:F0}° / " +
                $"수평 {HorizontalFieldOfViewDegrees:F0}° (1인칭 관측은 수직 {observationCamera.fieldOfView:F0}°). " +
                "렌더링하지 않으며 모델 관측 이미지는 불변입니다.");
        }
    }
}
