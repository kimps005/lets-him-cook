using UnityEngine;

namespace Scripts.Camera
{
    /// <summary>
    /// 메인메뉴 배경으로 쓰이는 카메라를 제자리에서 Y축 기준으로 아주 천천히 자전시킨다.
    /// UI 캔버스가 Screen Space - Camera 모드로 이 카메라에 물려있기 때문에,
    /// 카메라가 회전해도 UI는 화면에 고정된 채 뒤쪽 배경만 도는 것처럼 보인다.
    /// </summary>
    public class MainMenuBackgroundRotator : MonoBehaviour
    {
        [Header("회전 속도")]
        [Tooltip("초당 회전 각도(도). 값이 작을수록 천천히 돈다.")]
        [SerializeField] private float _degreesPerSecond = 3f;

        private void Update()
        {
            transform.Rotate(Vector3.up, _degreesPerSecond * Time.deltaTime, Space.World);
        }
    }
}
