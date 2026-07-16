using UnityEngine;

namespace UI
{
    /// <summary>
    /// 메인메뉴 로고가 숨쉬듯 부드럽게 커졌다 작아졌다 하는 펄스 효과.
    /// 사인파 기반이라 애니메이션 클립/외부 트윈 라이브러리 없이 동작한다.
    /// </summary>
    public class LogoPulse : MonoBehaviour
    {
        [Header("펄스 설정")]
        [Tooltip("기준 크기 대비 최대 확대 비율 (0.04 = ±4%)")]
        [SerializeField] private float _amplitude = 0.04f;

        [Tooltip("커졌다 작아지는 한 사이클에 걸리는 시간(초)")]
        [SerializeField] private float _period = 2.5f;

        private Vector3 _baseScale;

        private void Awake()
        {
            // 씬에 저장된 원래 크기를 기준점으로 삼는다
            _baseScale = transform.localScale;
        }

        private void Update()
        {
            // 사인파(-1~1)를 1±amplitude 범위의 배율로 변환해 적용
            float scale = 1f + _amplitude * Mathf.Sin(Time.time * (2f * Mathf.PI / _period));
            transform.localScale = _baseScale * scale;
        }

        private void OnDisable()
        {
            // 비활성화 시 원래 크기로 복원 (에디터에서 어긋난 크기가 저장되는 것 방지)
            transform.localScale = _baseScale;
        }
    }
}
