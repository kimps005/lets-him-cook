using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UI
{
    /// <summary>
    /// 씬 전환용 페이드 연출: 검게 어두워졌다가 → 씬 로드 → 다시 밝아진다.
    /// FadeToScene() 호출 시 스스로 오버레이 캔버스를 만들어 DontDestroyOnLoad 로
    /// 씬 전환을 넘어 살아남고, 페이드 인이 끝나면 스스로 파괴된다.
    /// → 어느 씬에도 미리 배치할 필요가 없어 씬 파일을 건드리지 않는다.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        private const float FADE_SECONDS = 0.6f; // 어두워지는/밝아지는 각각의 시간

        private static bool _isFading = false;

        private CanvasGroup _canvasGroup;

        /// <summary>검게 페이드 아웃 → 씬 로드 → 페이드 인. 연출 중 중복 호출은 무시된다.</summary>
        public static void FadeToScene(string sceneName)
        {
            if (_isFading)
            {
                return;
            }
            _isFading = true;

            var go = new GameObject("ScreenFader");
            DontDestroyOnLoad(go);
            var fader = go.AddComponent<ScreenFader>();
            fader.BuildOverlay();
            fader.StartCoroutine(fader.Run(sceneName));
        }

        /// <summary>화면 전체를 덮는 검은 오버레이 캔버스를 코드로 조립한다.</summary>
        private void BuildOverlay()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue; // 모든 UI 위에 렌더

            _canvasGroup = gameObject.AddComponent<CanvasGroup>();
            _canvasGroup.alpha = 0f;
            _canvasGroup.blocksRaycasts = true; // 연출 중 클릭 차단

            var imageGo = new GameObject("Black", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            imageGo.transform.SetParent(transform, false);
            var rt = imageGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            imageGo.GetComponent<UnityEngine.UI.Image>().color = Color.black;
        }

        private IEnumerator Run(string sceneName)
        {
            // 1) 페이드 아웃 (0 → 1)
            yield return Fade(0f, 1f);

            // 2) 씬 로드 (완전히 어두운 상태에서 수행)
            var loadOp = SceneManager.LoadSceneAsync(sceneName);
            while (!loadOp.isDone)
            {
                yield return null;
            }

            // 3) 페이드 인 (1 → 0) 후 자기 정리
            yield return Fade(1f, 0f);
            _isFading = false;
            Destroy(gameObject);
        }

        private IEnumerator Fade(float from, float to)
        {
            float elapsed = 0f;
            while (elapsed < FADE_SECONDS)
            {
                elapsed += Time.unscaledDeltaTime; // 타임스케일 영향 없이 진행
                _canvasGroup.alpha = Mathf.Lerp(from, to, elapsed / FADE_SECONDS);
                yield return null;
            }
            _canvasGroup.alpha = to;
        }
    }
}
