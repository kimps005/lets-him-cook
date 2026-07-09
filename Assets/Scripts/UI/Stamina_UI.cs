using UnityEngine;
using UnityEngine.UIElements;

namespace Scripts.UI
{
    /// <summary>
    /// 화면 우측 하단의 스테미너 바를 갱신하는 스크립트.
    /// Player_Movement의 스테미너 비율을 매 프레임 읽어(폴링) 바의 채움 너비에 반영하고,
    /// 점프에 필요한 스테미너가 부족해지면 경고 스타일(빨간색)로 전환한다.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class Stamina_UI : MonoBehaviour
    {
        [Header("참조 (비워두면 자동 탐색)")]
        [SerializeField] private Player_Movement _playerMovement;

        /// <summary>스테미너 부족 경고용 USS 클래스 이름.</summary>
        private const string LOW_CLASS = "stamina-bar-fill--low";

        private VisualElement _barFill;

        private void Awake()
        {
            if (_playerMovement == null)
            {
                _playerMovement = FindFirstObjectByType<Player_Movement>();
            }
        }

        private void OnEnable()
        {
            _barFill = GetComponent<UIDocument>().rootVisualElement.Q<VisualElement>("stamina-bar-fill");
        }

        private void Update()
        {
            if (_playerMovement == null || _barFill == null)
            {
                return;
            }

            // 채움 바의 너비를 스테미너 비율(0~100%)로 갱신한다.
            _barFill.style.width = Length.Percent(_playerMovement.StaminaNormalized * 100f);

            if (_playerMovement.HasStaminaForJump)
            {
                _barFill.RemoveFromClassList(LOW_CLASS);
            }
            else
            {
                _barFill.AddToClassList(LOW_CLASS);
            }
        }
    }
}
