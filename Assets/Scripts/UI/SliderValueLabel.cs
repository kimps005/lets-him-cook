using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// 슬라이더의 현재 값을 옆 텍스트로 표시한다 (기본: 백분율 "70%").
    /// 슬라이더의 onValueChanged 를 스스로 구독하므로 다른 스크립트 수정 없이
    /// 라벨 오브젝트에 붙이고 슬라이더만 연결하면 동작한다.
    /// </summary>
    [RequireComponent(typeof(TMPro.TextMeshProUGUI))]
    public class SliderValueLabel : MonoBehaviour
    {
        [Tooltip("값을 읽어올 슬라이더")]
        [SerializeField] private Slider _slider;

        [Tooltip("true 면 0~1 값을 백분율(70%)로, false 면 소수 한 자리(2.8)로 표시")]
        [SerializeField] private bool _asPercent = true;

        private TMPro.TextMeshProUGUI _label;

        private void Awake()
        {
            _label = GetComponent<TMPro.TextMeshProUGUI>();
        }

        private void OnEnable()
        {
            if (_slider == null)
            {
                return;
            }
            _slider.onValueChanged.AddListener(Refresh);
            Refresh(_slider.value);
        }

        private void OnDisable()
        {
            if (_slider != null)
            {
                _slider.onValueChanged.RemoveListener(Refresh);
            }
        }

        private void Refresh(float value)
        {
            _label.text = _asPercent ? Mathf.RoundToInt(value * 100f) + "%" : value.ToString("F1");
        }
    }
}
