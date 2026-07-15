using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// 인게임(Maps 씬 등)에서 ESC 키를 감지하여 설정창 팝업을 열고 닫는 컨트롤러.
    /// 열려 있는 동안 커서를 풀고 플레이어 이동/시점 조작을 잠근다.
    /// </summary>
    public class InGameSettingsController : MonoBehaviour
    {
        [Header("설정 팝업")]
        [SerializeField] public GameObject settingsPopup;

        private Scripts.Player_Movement _playerMovement;
        private MonoBehaviour _cameraRig;
        private bool _wasActive = false;

        private void Start()
        {
            _playerMovement = FindFirstObjectByType<Scripts.Player_Movement>();
            
            // CameraRig 컴포넌트 자동 캐싱
            var rig = FindFirstObjectByType<Scripts.Camera.CameraRig>();
            if (rig != null)
            {
                _cameraRig = rig;
            }

            if (settingsPopup != null)
            {
                // 프리팹 닫기 버튼에 닫기 이벤트(SetActive(false)) 수동 등록 (MainMenuUI가 없는 씬을 위함)
                Button closeBtn = settingsPopup.transform.Find("Popup/Button_Close")?.GetComponent<Button>();
                if (closeBtn == null) closeBtn = settingsPopup.transform.Find("Button_Close")?.GetComponent<Button>();

                if (closeBtn != null)
                {
                    closeBtn.onClick.AddListener(CloseSettings);
                }

                // 시작 시 설정창 비활성화
                settingsPopup.SetActive(false);
            }
        }

        private void Update()
        {
            if (settingsPopup == null) return;

            bool isActive = settingsPopup.activeSelf;

            // ESC 키 감지 (리바인딩 중일 때는 SettingsManager가 ESC를 먼저 소비하도록 감지하지 않음)
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                var settingsManager = settingsPopup.GetComponent<SettingsManager>();
                bool isRebindingActive = settingsManager != null && settingsManager.IsRebinding;
                
                if (isRebindingActive) return;
                
                // 설정창이 닫혀 있을 때만 ESC로 새로 켬
                if (!isActive)
                {
                    OpenSettings();
                    return;
                }
            }

            // 설정창 상태 변화 감지 (X 버튼이나 SettingsManager 내부 ESC 이벤트에 의해 꺼진 경우 포함)
            if (_wasActive && !isActive)
            {
                OnSettingsClosed();
            }

            _wasActive = isActive;
        }

        public void OpenSettings()
        {
            if (settingsPopup == null) return;

            settingsPopup.SetActive(true);
            
            var sm = settingsPopup.GetComponent<SettingsManager>();
            if (sm != null)
            {
                sm.ShowTab(0);
            }

            SetPlayerControlLocked(true);
        }

        public void CloseSettings()
        {
            if (settingsPopup == null) return;

            settingsPopup.SetActive(false);
        }

        private void OnSettingsClosed()
        {
            SetPlayerControlLocked(false);
        }

        /// <summary>열려 있는 동안 커서를 풀고 이동/시점 스크립트를 잠근다.</summary>
        private void SetPlayerControlLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = locked;
            
            if (_playerMovement != null)
            {
                _playerMovement.enabled = !locked;
            }
            if (_cameraRig != null)
            {
                _cameraRig.enabled = !locked;
            }
        }
    }
}
