using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// oracle 시각 힌트의 **판정 기하 단일 출처** — 평가 러너(TeleopEvalRunner)와
    /// 데모 디렉터(DemoServeDirector)가 같은 힌트 의미를 공유하기 위해 추출했다.
    ///
    /// 판정 연산은 레코더(`TeleopEpisodeRecorder.TryEvaluateVisibleDirection`)의 재현이다:
    /// 조준점 → 뷰포트 경계 → 가림 레이캐스트 → 좌/중/우 임계값 0.4/0.6.
    /// 이 재현이 어긋나면 학습 때의 힌트 의미와 다른 것을 지시문에 넣게 되어 힌트 공급 자체가 무효가 된다.
    ///
    /// 문자열 규약(템플릿·어휘)은 vla_server/train_xvla.py(HINT_TEMPLATE/HINT_VOCABULARY)와
    /// **한 글자도 다르면 안 된다** — 학습이 합성한 지시문과 동일 문자열이어야 분포 안이다.
    /// </summary>
    public static class ServeModeOracleHint
    {
        /// <summary>지시문 템플릿 — train_xvla.py의 HINT_TEMPLATE("{task} VISUAL_HINT={hint}")과 동일 의미.</summary>
        public const string TEMPLATE = "serve customer {0} VISUAL_HINT={1}";

        public const string UNAVAILABLE = "unavailable";
        public const string NOT_VISIBLE = "not_visible";

        /// <summary>
        /// 손님 힌트 조준 높이(루트 기준) — 레코더 실측(12편 1,144스텝 전수 평가)으로 2.0m 선정.
        /// 근거 상세는 `TeleopEpisodeRecorder.CUSTOMER_HINT_AIM_HEIGHT` 주석 참조.
        /// </summary>
        public const float CUSTOMER_AIM_HEIGHT = 2.0f;

        /// <summary>
        /// 조준 대상이 카메라 화면의 어느 구역에 보이는지 판정한다.
        /// 반환: "left" / "center" / "right" / "not_visible".
        /// </summary>
        /// <param name="camera">관측 카메라 — 레코더의 판정 기하와 동일한 카메라여야 한다.</param>
        /// <param name="target">조준 대상 루트 Transform.</param>
        /// <param name="aimHeightOffset">루트 기준 조준 높이 오프셋(m). 손님이면 CUSTOMER_AIM_HEIGHT.</param>
        // Camera를 풀네임으로 쓰는 이유: 프로젝트에 Scripts.Camera 네임스페이스가 있어 단축명이 그쪽으로 해석된다.
        public static string ComputeVisibleDirection(UnityEngine.Camera camera, Transform target, float aimHeightOffset)
        {
            if (camera == null || target == null)
            {
                return NOT_VISIBLE;
            }

            Vector3 targetPosition = target.position + Vector3.up * aimHeightOffset;

            // ① 뷰포트 경계 — 화면 밖(뒤쪽 포함)이면 보이지 않는 것이다.
            Vector3 viewport = camera.WorldToViewportPoint(targetPosition);
            if (viewport.z <= 0f ||
                viewport.x < 0f || viewport.x > 1f ||
                viewport.y < 0f || viewport.y > 1f)
            {
                return NOT_VISIBLE;
            }

            // ② 가림 판정 — 카메라→조준점 레이가 대상(자신·자식·부모) 아닌 것에 먼저 막히면 가려진 것이다.
            Vector3 origin = camera.transform.position;
            Vector3 ray = targetPosition - origin;
            if (Physics.Raycast(
                    origin,
                    ray.normalized,
                    out RaycastHit hit,
                    ray.magnitude,
                    ~0,
                    QueryTriggerInteraction.Ignore) &&
                hit.transform != target &&
                !hit.transform.IsChildOf(target) &&
                !target.IsChildOf(hit.transform))
            {
                return NOT_VISIBLE;
            }

            // ③ 좌/중/우 — 뷰포트 x 임계값 0.4/0.6 (레코더와 동일).
            return viewport.x < 0.4f
                ? "left"
                : viewport.x > 0.6f ? "right" : "center";
        }
    }
}
