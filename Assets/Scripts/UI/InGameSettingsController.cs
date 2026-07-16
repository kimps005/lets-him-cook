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
        private bool _wasActive = false;

        [Header("메인메뉴 씬 이름")]
        [SerializeField] private string _mainMenuSceneName = "MainMenu";

        // 저장 버튼: 프리팹에는 비활성으로 숨겨져 있고 인게임에서만 켠다
        private TMPro.TextMeshProUGUI _saveButtonLabel;
        private Coroutine _saveFeedbackRoutine;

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

                // 저장하기/나가기 버튼: 프리팹 기본값은 비활성(메인메뉴 노출 방지)이므로
                // 인게임 씬에서만 여기서 활성화하고 로직을 배선한다.
                Transform saveTr = settingsPopup.transform.Find("Popup/Button_Save");
                if (saveTr != null)
                {
                    saveTr.gameObject.SetActive(true);
                    _saveButtonLabel = saveTr.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);

                    Button saveBtn = saveTr.GetComponent<Button>();
                    if (saveBtn != null)
                    {
                        saveBtn.onClick.AddListener(OnClickSave);
                    }
                }

                Transform exitTr = settingsPopup.transform.Find("Popup/Button_Exit");
                if (exitTr != null)
                {
                    exitTr.gameObject.SetActive(true);

                    Button exitBtn = exitTr.GetComponent<Button>();
                    if (exitBtn != null)
                    {
                        exitBtn.onClick.AddListener(ExitToMainMenu);
                    }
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

        /// <summary>
        /// 저장하기 버튼 클릭 — 현재 판의 슬롯(새 게임이면 첫 빈 슬롯 자동 배정)에 바로 저장하고,
        /// 결과를 버튼 라벨로 잠시 알려준다.
        /// </summary>
        private void OnClickSave()
        {
            bool saved = SaveManager.SaveCurrentGame();

            if (_saveButtonLabel != null)
            {
                string message = saved
                    ? $"슬롯 {SaveManager.CurrentSlot + 1} 저장 완료!"
                    : "빈 슬롯 없음";

                if (_saveFeedbackRoutine != null)
                {
                    StopCoroutine(_saveFeedbackRoutine);
                }
                _saveFeedbackRoutine = StartCoroutine(ShowSaveFeedback(message));
            }
        }

        /// <summary>버튼 라벨을 잠시 결과 문구로 바꿨다가 원래대로 되돌린다.</summary>
        private System.Collections.IEnumerator ShowSaveFeedback(string message)
        {
            _saveButtonLabel.text = message;
            yield return new WaitForSecondsRealtime(1.5f);
            _saveButtonLabel.text = "저장하기";
        }

        /// <summary>메인메뉴로 나가기 버튼 클릭 — 저장 없이 바로 메인메뉴 씬으로 돌아간다.</summary>
        private void ExitToMainMenu()
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene(_mainMenuSceneName);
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
