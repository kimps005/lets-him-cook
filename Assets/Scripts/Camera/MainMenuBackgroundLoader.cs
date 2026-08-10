using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scripts.Camera
{
    /// <summary>
    /// 메인메뉴 씬이 시작될 때 배경용 맵 씬을 Additive로 로드한다.
    /// 배경 씬에는 카메라가 없으므로, 메인메뉴의 Main Camera가 그대로 배경을 비춘다.
    /// 로드 직후 배경의 월드 글자(재료통·선반 라벨 등 TextMesh)를 모두 숨긴다 —
    /// 배경 씬에는 깊이 판정 셰이더를 입히는 WorldTextOcclusion이 없어 라벨이 벽을 뚫고
    /// 그려지므로, 시작 화면에 재료 이름이 잔뜩 떠 보이는 문제가 있었다.
    /// </summary>
    public class MainMenuBackgroundLoader : MonoBehaviour
    {
        [Tooltip("Additive로 불러올 배경 씬 이름 (Build Settings에 등록되어 있어야 한다)")]
        [SerializeField] private string _backgroundSceneName = "MainMenuBackground";

        private void Start()
        {
            if (SceneManager.GetSceneByName(_backgroundSceneName).isLoaded)
            {
                return;
            }

            StartCoroutine(LoadBackgroundRoutine());
        }

        private IEnumerator LoadBackgroundRoutine()
        {
            yield return SceneManager.LoadSceneAsync(_backgroundSceneName, LoadSceneMode.Additive);

            // 라벨 중 일부(재료통 이름표)는 스테이션 스크립트의 Start에서 뒤늦게 생성되므로,
            // 씬 활성화 직후 두 프레임에 걸쳐 지운다 — 생성 순서에 의존하지 않기 위한 방어 처리다.
            for (int frame = 0; frame < 2; frame++)
            {
                yield return null;
                HideWorldText();
            }
        }

        /// <summary>씬에 있는 모든 월드 글자(TextMesh)의 렌더러를 끈다. (배경은 보고만 있는 화면이라 정보 표시가 불필요)</summary>
        private static void HideWorldText()
        {
            foreach (TextMesh worldText in FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                MeshRenderer textRenderer = worldText.GetComponent<MeshRenderer>();
                if (textRenderer != null)
                {
                    textRenderer.enabled = false;
                }
            }
        }
    }
}
