using UnityEngine;
using UnityEngine.Rendering;

namespace Scripts.ServeMode
{
    /// <summary>
    /// AI 직원의 몸을 <b>관측 카메라(모델의 눈)에서만</b> 숨긴다 — 사람의 화면에는 그대로 보인다.
    ///
    /// 필요한 이유: 학습 데이터는 1인칭 관측이라 자기 몸이 프레임에 없다(그림자만 있다 —
    /// `Player_BodyVisibility`의 ShadowsOnly 규약). 평가·출시에서 몸을 그냥 켜면 관측 하단에
    /// 학습에 없던 몸통이 들어가 분포가 어긋나고, 그냥 끄면 관전자·플레이어에게 유령이 된다.
    /// 그래서 관측 카메라가 렌더링하는 <b>찰나에만</b> ShadowsOnly로 바꿨다가 즉시 복원한다.
    ///
    /// 동작 원리: 빌트인 렌더 파이프라인의 <see cref="UnityEngine.Camera.onPreCull"/> /
    /// <see cref="UnityEngine.Camera.onPostRender"/> 정적 콜백은 수동 <c>camera.Render()</c>
    /// (관측 캡처 경로 — `ObservationFrameCapture`)에도 동기적으로 발화하므로, 정확히 그
    /// 렌더 한 번에만 마스크가 걸린다. 다른 카메라(메인·씬 뷰)의 렌더에는 관여하지 않는다.
    ///
    /// 본편의 1인칭 자기 몸 숨김(`Player_BodyVisibility`)과 같은 원리이며 대상만 AI 직원이다.
    /// 출시 구성에서 AI 직원을 상주시킬 때 이 컴포넌트를 재사용한다(오늘은 평가 조립에서만 부착).
    /// </summary>
    [DisallowMultipleComponent]
    public class ServeModeObservationBodyMask : MonoBehaviour
    {
        private UnityEngine.Camera _observationCamera;
        private Renderer[] _bodyRenderers;
        private ShadowCastingMode[] _restoreModes;
        private bool _masked;

        /// <summary>마스크 대상을 연결한다. 렌더러들의 현재 그림자 모드를 복원값으로 기억한다.</summary>
        /// <param name="observationCamera">모델 관측을 렌더링하는 카메라 — 이 카메라에서만 몸을 숨긴다.</param>
        /// <param name="bodyRenderers">숨길 몸 렌더러들 (AI 직원 스킨).</param>
        public void Initialize(UnityEngine.Camera observationCamera, Renderer[] bodyRenderers)
        {
            // 재초기화 전에 이전 대상의 마스크가 걸려 있으면 되돌린다 (조립 메뉴 반복 실행 대비)
            RestoreNow();

            _observationCamera = observationCamera;
            _bodyRenderers = bodyRenderers;
            _restoreModes = null;

            if (_bodyRenderers != null)
            {
                _restoreModes = new ShadowCastingMode[_bodyRenderers.Length];
                for (int i = 0; i < _bodyRenderers.Length; i++)
                {
                    if (_bodyRenderers[i] != null)
                    {
                        _restoreModes[i] = _bodyRenderers[i].shadowCastingMode;
                    }
                }
            }
        }

        private void OnEnable()
        {
            UnityEngine.Camera.onPreCull += HandlePreCull;
            UnityEngine.Camera.onPostRender += HandlePostRender;
        }

        private void OnDisable()
        {
            UnityEngine.Camera.onPreCull -= HandlePreCull;
            UnityEngine.Camera.onPostRender -= HandlePostRender;
            // 비활성화 시점에 마스크가 걸린 채로 남지 않게 한다 (관측 렌더 도중 파괴 등 예외 경로)
            RestoreNow();
        }

        private void HandlePreCull(UnityEngine.Camera renderingCamera)
        {
            if (renderingCamera != _observationCamera || _bodyRenderers == null)
            {
                return;
            }

            _masked = true;
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                {
                    // ShadowsOnly(Off가 아니라)인 이유: 학습 관측에도 자기 그림자는 있었다(§5.4.3).
                    _bodyRenderers[i].shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
            }
        }

        private void HandlePostRender(UnityEngine.Camera renderingCamera)
        {
            if (renderingCamera != _observationCamera)
            {
                return;
            }
            RestoreNow();
        }

        /// <summary>마스크가 걸려 있으면 기억해둔 그림자 모드로 즉시 되돌린다 (멱등).</summary>
        private void RestoreNow()
        {
            if (!_masked || _bodyRenderers == null || _restoreModes == null)
            {
                _masked = false;
                return;
            }

            _masked = false;
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                {
                    _bodyRenderers[i].shadowCastingMode = _restoreModes[i];
                }
            }
        }
    }
}
