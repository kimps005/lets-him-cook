using UnityEngine;
using UnityEngine.Rendering;

namespace Scripts
{
    /// <summary>
    /// 1인칭 시점에서 플레이어 자신의 몸이 화면에 보이지 않도록
    /// 캐릭터 스킨 렌더러를 그림자 전용(ShadowsOnly)으로 전환하는 스크립트.
    /// 3인칭(B키)이나 감정표현 관찰 시점으로 전환되면 원래대로 복원한다.
    /// CameraRig(실행 순서 0)가 시점 상태를 확정한 뒤에 판정해야 하므로 실행 순서를 늦춘다.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public class Player_BodyVisibility : MonoBehaviour
    {
        [Header("참조 (비워두면 자동 탐색)")]
        [SerializeField] private Scripts.Camera.CameraRig _cameraRig;

        private SkinnedMeshRenderer[] _bodyRenderers;
        private bool _isHidden;

        private void Awake()
        {
            // 비활성 스킨 포함 전부 캐싱한다. (캐릭터 스킨 교체에 대비)
            _bodyRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }

        private void Start()
        {
            if (_cameraRig == null && UnityEngine.Camera.main != null)
            {
                _cameraRig = UnityEngine.Camera.main.GetComponent<Scripts.Camera.CameraRig>();
            }

            // 시작 시점 상태를 즉시 반영한다. (기본 시점이 1인칭이므로 첫 프레임부터 몸을 숨긴다)
            if (_cameraRig != null)
            {
                ApplyVisibility(_cameraRig.IsFirstPersonActive);
            }
        }

        private void LateUpdate()
        {
            if (_cameraRig == null)
            {
                return;
            }

            bool shouldHide = _cameraRig.IsFirstPersonActive;
            if (shouldHide != _isHidden)
            {
                ApplyVisibility(shouldHide);
            }
        }

        /// <summary>
        /// 몸 렌더러들의 그림자 모드를 일괄 전환한다.
        /// ShadowsOnly는 메시를 화면에 그리지 않으면서 그림자는 유지하므로 자연스럽다.
        /// </summary>
        private void ApplyVisibility(bool hide)
        {
            _isHidden = hide;

            foreach (SkinnedMeshRenderer bodyRenderer in _bodyRenderers)
            {
                if (bodyRenderer != null)
                {
                    bodyRenderer.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
            }
        }
    }
}
