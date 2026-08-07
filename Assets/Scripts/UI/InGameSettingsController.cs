using UnityEngine;
using UnityEngine.UI;
using Gameplay;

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
        private Scripts.UI.Crosshair_UI _crosshair;
        private bool _wasActive = false;

        [Header("메인메뉴 씬 이름")]
        [SerializeField] private string _mainMenuSceneName = "MainMenu";

        // 나가기 확인 창: 저장이 하루 단위(취침 시 자동)라서 미저장 진행 경고를 띄운다
        private GameObject _exitConfirmPanel;

        private void Start()
        {
            _playerMovement = FindFirstObjectByType<Scripts.Player_Movement>();
            _crosshair = FindFirstObjectByType<Scripts.UI.Crosshair_UI>();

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

                // 메인메뉴로 나가기 버튼: 프리팹 기본값은 비활성(메인메뉴 노출 방지)이므로
                // 인게임 씬에서만 여기서 활성화한다. 저장이 하루 단위(취침 시 자동)라서
                // 바로 나가지 않고 미저장 진행 경고 확인 창을 먼저 띄운다.
                Transform exitTr = settingsPopup.transform.Find("Popup/Button_Exit");
                if (exitTr != null)
                {
                    exitTr.gameObject.SetActive(true);

                    Button exitBtn = exitTr.GetComponent<Button>();
                    if (exitBtn != null)
                    {
                        exitBtn.onClick.AddListener(OpenExitConfirm);
                    }
                }

                Transform confirmTr = settingsPopup.transform.Find("Panel_ExitConfirm");
                if (confirmTr != null)
                {
                    _exitConfirmPanel = confirmTr.gameObject;

                    Button yesBtn = confirmTr.Find("Box/Button_Yes")?.GetComponent<Button>();
                    if (yesBtn != null)
                    {
                        yesBtn.onClick.AddListener(ExitToMainMenu);
                    }

                    Button noBtn = confirmTr.Find("Box/Button_No")?.GetComponent<Button>();
                    if (noBtn != null)
                    {
                        noBtn.onClick.AddListener(CloseExitConfirm);
                    }

                    _exitConfirmPanel.SetActive(false);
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

        /// <summary>나가기 버튼 클릭 — 미저장 진행 경고 확인 창을 연다.</summary>
        private void OpenExitConfirm()
        {
            if (_exitConfirmPanel != null)
            {
                _exitConfirmPanel.SetActive(true);
            }
            else
            {
                // 확인 창이 없는 예외 상황 폴백: 바로 나간다
                ExitToMainMenu();
            }
        }

        private void CloseExitConfirm()
        {
            if (_exitConfirmPanel != null)
            {
                _exitConfirmPanel.SetActive(false);
            }
        }

        /// <summary>나가기 확정 — 페이드와 함께 메인메뉴 씬으로 돌아간다. (오늘 진행은 저장되지 않음)</summary>
        private void ExitToMainMenu()
        {
            ScreenFader.FadeToScene(_mainMenuSceneName);
        }

        // 씬 전환(메인메뉴로 나가기 등)으로 파괴될 때 전역 입력 잠금이 남지 않도록 반드시 해제한다
        private void OnDestroy()
        {
            Scripts.KeyBindings.GameplayInputLocked = false;
        }

        /// <summary>열려 있는 동안 커서를 풀고 이동/시점 스크립트를 잠근다.</summary>
        private void SetPlayerControlLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = locked;

            // 설정창이 열려 있는 동안 F/Q 등 상호작용 키가 게임플레이로 새지 않게 전역 차단한다
            // (리바인딩 중 F를 누르면 키 등록과 동시에 상호작용까지 발동하던 버그 방지)
            Scripts.KeyBindings.GameplayInputLocked = locked;

            // 설정창이 열려 있는 동안 화면 중앙 십자 에임을 숨긴다 (마우스 커서와 겹쳐 혼란을 주는 문제)
            if (_crosshair != null)
            {
                _crosshair.SetVisible(!locked);
            }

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
