using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scripts.Camera
{
    /// <summary>
    /// 메인메뉴 씬이 시작될 때 배경용 맵 씬을 Additive로 로드한다.
    /// 배경 씬에는 카메라가 없으므로, 메인메뉴의 Main Camera가 그대로 배경을 비춘다.
    /// </summary>
    public class MainMenuBackgroundLoader : MonoBehaviour
    {
        [Tooltip("Additive로 불러올 배경 씬 이름 (Build Settings에 등록되어 있어야 한다)")]
        [SerializeField] private string _backgroundSceneName = "MainMenuBackground";

        private void Start()
        {
            if (!SceneManager.GetSceneByName(_backgroundSceneName).isLoaded)
            {
                SceneManager.LoadSceneAsync(_backgroundSceneName, LoadSceneMode.Additive);
            }
        }
    }
}
