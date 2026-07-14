using System.Collections;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 내 집(노란 집) 현관 상호작용 스크립트.
    /// 플레이어가 현관 근처에서 상호작용 키(F)를 누르면 화면이 검게 페이드아웃되고,
    /// 지정 시간 동안 암전을 유지한 뒤(집에 들어갔다 나온 연출) 페이드인하면서
    /// 플레이어를 현관 앞 출구 지점의 위치/시선으로 배치한다.
    /// </summary>
    public class Home_Entrance : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private Transform _player;
        [SerializeField] private CanvasGroup _fadeCanvasGroup;
        [SerializeField] private Transform _exitPoint;

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactDistance = 3f;

        [Header("연출 설정")]
        [SerializeField] private float _fadeDuration = 0.4f;
        [SerializeField] private float _blackScreenDuration = 2f;

        private CharacterController _controller;
        private Player_Movement _movement;
        private bool _isTransitioning;

        private void Start()
        {
            if (_player != null)
            {
                _controller = _player.GetComponent<CharacterController>();
                _movement = _player.GetComponent<Player_Movement>();
            }
        }

        private void Update()
        {
            // 연출 중이거나 필수 참조가 없으면 입력을 받지 않는다.
            if (_isTransitioning || _player == null || _fadeCanvasGroup == null || _exitPoint == null)
            {
                return;
            }

            if (!Input.GetKeyDown(_interactKey))
            {
                return;
            }

            // 현관 지점(자기 자신)과 플레이어 사이 거리로 상호작용 가능 여부를 판정한다.
            if (Vector3.Distance(_player.position, transform.position) > _interactDistance)
            {
                return;
            }

            // 마감(18:00) 전이거나 미처리 주문이 남아 있으면 집에 들어갈 수 없다 — 취침 가능할 때만 입장.
            if (Gameplay.TimeManager.Instance != null && !Gameplay.TimeManager.Instance.CanSleep)
            {
                Debug.Log("[Home_Entrance] 마감 전에는 집에 들어갈 수 없습니다");
                return;
            }

            StartCoroutine(EnterHomeRoutine());
        }

        /// <summary>
        /// 집 출입 연출 전체 시퀀스: 페이드아웃 → 암전 중 플레이어 재배치 → 암전 유지 → 페이드인.
        /// </summary>
        private IEnumerator EnterHomeRoutine()
        {
            _isTransitioning = true;

            // 암전 중 플레이어가 움직이지 못하도록 이동 스크립트를 잠시 끈다.
            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return Fade(0f, 1f);

            // 화면이 완전히 검은 동안 플레이어를 출구 지점으로 옮기고, 집에서 나온 방향(출구의 정면)을 보게 한다.
            // CharacterController는 내부에 위치를 캐싱하므로, 껐다 켜야 텔레포트가 정상 반영된다.
            if (_controller != null)
            {
                _controller.enabled = false;
            }

            _player.SetPositionAndRotation(
                _exitPoint.position,
                Quaternion.Euler(0f, _exitPoint.eulerAngles.y, 0f));

            if (_controller != null)
            {
                _controller.enabled = true;
            }

            // 취침 처리 — 암전 동안 다음날 아침(08:00)으로 넘어간다.
            // (입장 자체가 CanSleep일 때만 허용되므로, 여기 도달했다면 항상 취침이다)
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.SleepToNextDay();
            }

            yield return new WaitForSeconds(_blackScreenDuration);
            yield return Fade(1f, 0f);

            if (_movement != null)
            {
                _movement.enabled = true;
            }

            _isTransitioning = false;
        }

        /// <summary>
        /// 페이드 오버레이의 알파 값을 from에서 to까지 _fadeDuration에 걸쳐 보간한다.
        /// </summary>
        private IEnumerator Fade(float from, float to)
        {
            float elapsed = 0f;

            while (elapsed < _fadeDuration)
            {
                elapsed += Time.deltaTime;
                _fadeCanvasGroup.alpha = Mathf.Lerp(from, to, elapsed / _fadeDuration);
                yield return null;
            }

            _fadeCanvasGroup.alpha = to;
        }
    }
}
