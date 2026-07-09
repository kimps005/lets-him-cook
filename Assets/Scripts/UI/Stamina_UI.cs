using UnityEngine;
using UnityEngine.UI;

namespace Scripts.UI
{
    /// <summary>
    /// 화면 우측 하단의 스테미너 슬라이더(uGUI)를 갱신하는 스크립트.
    /// Player_Movement의 스테미너 비율을 매 프레임 읽어(폴링) Slider.value에 반영하고,
    /// 점프에 필요한 스테미너가 부족해지면 Fill 이미지를 경고색(빨간색)으로 전환한다.
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public class Stamina_UI : MonoBehaviour
    {
        [Header("참조 (비워두면 자동 탐색)")]
        [SerializeField] private Player_Movement _playerMovement;

        [Header("경고 색상")]
        [SerializeField] private Color _lowStaminaColor = new Color(0.86f, 0.27f, 0.24f);

        private Slider _slider;
        private Image _fillImage;
        private Color _normalFillColor;

        private void Awake()
        {
            if (_playerMovement == null)
            {
                _playerMovement = FindFirstObjectByType<Player_Movement>();
            }

            _slider = GetComponent<Slider>();

            // 표시 전용 UI이므로 사용자 입력(드래그/클릭)을 차단한다.
            _slider.interactable = false;

            // 경고색 전환을 위해 Fill 이미지와 원래 색상을 캐싱한다.
            if (_slider.fillRect != null)
            {
                _fillImage = _slider.fillRect.GetComponent<Image>();
                if (_fillImage != null)
                {
                    _normalFillColor = _fillImage.color;
                }
            }
        }

        private void Update()
        {
            if (_playerMovement == null || _slider == null)
            {
                return;
            }

            // 슬라이더 값을 스테미너 비율(0~1)로 갱신한다.
            _slider.value = _playerMovement.StaminaNormalized;

            if (_fillImage != null)
            {
                _fillImage.color = _playerMovement.HasStaminaForJump ? _normalFillColor : _lowStaminaColor;
            }
        }
    }
}
