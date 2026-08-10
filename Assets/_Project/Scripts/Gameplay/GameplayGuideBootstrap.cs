using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gameplay
{
    /// <summary>
    /// 플레이어 안내 계열(튜토리얼·상호작용 키 표시)을 본편 씬에만 런타임으로 설치하는 부트스트랩.
    ///
    /// 씬 파일(.unity)을 고치지 않고 붙이는 이유가 두 가지다:
    /// ① 씬 YAML은 병합이 사실상 불가능해 팀 작업에서 충돌 비용이 크다(팀 규칙 6-5).
    /// ② 데이터 수집·평가용 씬(ServeMode / AI_Maps)에는 절대 들어가면 안 된다 —
    ///    관측 카메라가 찍는 화면에 안내 UI가 섞이면 학습/평가 프레임이 오염된다(vla_spec §1.1).
    /// 그래서 본편 씬 이름으로만 게이팅한다.
    /// </summary>
    public static class GameplayGuideBootstrap
    {
        /// <summary>안내 UI를 설치할 유일한 씬 — 본편 가게 맵.</summary>
        private const string GAMEPLAY_SCENE_NAME = "Maps";

        private const string HOST_OBJECT_NAME = "GameplayGuide";

        // 도메인 리로드를 꺼둔 에디터에서는 정적 상태가 살아남아 구독이 중복될 수 있어 플래그로 막는다
        private static bool _installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!_installed)
            {
                _installed = true;
                SceneManager.sceneLoaded += HandleSceneLoaded;
            }

            // 처음 실행된 씬은 위 이벤트를 놓치므로 여기서 직접 검사한다
            TryCreateHost(SceneManager.GetActiveScene());
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryCreateHost(scene);
        }

        /// <summary>본편 씬이면 안내 컴포넌트를 얹은 호스트 오브젝트를 만든다. (중복 생성 방어 포함)</summary>
        private static void TryCreateHost(Scene scene)
        {
            if (scene.name != GAMEPLAY_SCENE_NAME || Object.FindFirstObjectByType<TutorialManager>() != null)
            {
                return;
            }

            var host = new GameObject(HOST_OBJECT_NAME);
            host.AddComponent<InteractionPromptUI>();
            host.AddComponent<TutorialManager>();
        }
    }
}
