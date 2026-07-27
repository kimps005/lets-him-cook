using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// "지금 관측(녹화·추론) 목적으로 렌더링되는 카메라"의 단일 진실 공급원.
    ///
    /// 배지 확대(vla_spec §1.1.4)는 이 카메라가 렌더링할 때만 적용된다. 평상시 게임 화면은 불변이고,
    /// 녹화·추론 중에만 배지가 판독 가능한 크기로 그려진다.
    ///
    /// 이 역할을 별도 클래스로 분리한 이유: 이전에는 <c>AICameraRig</c>의 정적 프로퍼티가 겸했는데,
    /// 실제 녹화 카메라(ServeMode의 Main Camera)와 무관한 클래스라 ServeMode에서 등록이 한 번도
    /// 일어나지 않았고 배지 확대가 조용히 미작동했다 (vla_spec §1.1.1).
    ///
    /// 배치 주의: <c>AI.Teleop.Core</c>는 <c>noEngineReferences</c> 순수 어셈블리라 UnityEngine 타입을
    /// 담을 수 없으므로 Assembly-CSharp 쪽인 이 폴더에 둔다.
    /// </summary>
    public static class ObservationCameraRegistry
    {
        /// <summary>현재 관측 목적으로 등록된 카메라. 없으면 null.</summary>
        public static Camera Current { get; private set; }

        /// <summary>
        /// 관측 목적 사용을 시작한다. 녹화 에피소드 시작·추론 시작 시 호출한다.
        /// 이미 다른 카메라가 등록돼 있으면 경고를 남기고 덮어쓴다 — 동시 사용은 규격상 상정하지 않는다.
        /// </summary>
        public static void Register(Camera camera)
        {
            if (camera == null)
            {
                Debug.LogWarning("[ObservationCameraRegistry] null 카메라는 등록할 수 없습니다.");
                return;
            }

            if (Current != null && Current != camera)
            {
                Debug.LogWarning(
                    $"[ObservationCameraRegistry] 이미 '{Current.name}'이 등록된 상태에서 " +
                    $"'{camera.name}'으로 교체합니다. 녹화와 추론이 동시에 도는지 확인이 필요합니다.");
            }

            Current = camera;
        }

        /// <summary>
        /// 관측 목적 사용을 끝낸다. 등록된 카메라와 같을 때만 해제하므로,
        /// 뒤늦게 도착한 해제 호출이 다른 소유자의 등록을 지우지 않는다.
        /// </summary>
        public static void Release(Camera camera)
        {
            if (camera != null && Current == camera)
            {
                Current = null;
            }
        }

        /// <summary>지정한 카메라가 지금 관측 대상인지 여부.</summary>
        public static bool IsObservation(Camera camera)
        {
            return camera != null && Current == camera;
        }
    }
}
