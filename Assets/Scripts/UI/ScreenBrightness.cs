using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// 전역 화면 밝기 오버레이 (설정: 50%~150%).
    /// - 100% 미만: 검은 반투명 레이어로 어둡게
    /// - 100% 초과: 가산 블렌딩 흰 레이어로 밝게
    /// 게임 부팅 시 스스로 생성되어 씬 전환을 넘어 유지되므로 씬 배치가 필요 없다.
    /// </summary>
    public class ScreenBrightness : MonoBehaviour
    {
        public const string PREF_KEY = "Brightness";

        // 밝기 1.0 에서 벗어난 정도(최대 0.5)를 오버레이 알파로 바꿀 때의 강도
        private const float OVERLAY_STRENGTH = 0.9f;

        private static ScreenBrightness _instance;

        private Image _darkOverlay;   // 어둡게 (일반 알파 블렌딩)
        private Image _brightOverlay; // 밝게 (가산 블렌딩)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null)
            {
                return;
            }

            var go = new GameObject("ScreenBrightness");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ScreenBrightness>();
            _instance.BuildOverlay();
            Apply(PlayerPrefs.GetFloat(PREF_KEY, 1f));
        }

        /// <summary>밝기(0.5~1.5)를 오버레이에 반영한다. 설정 슬라이더가 호출한다.</summary>
        public static void Apply(float brightness)
        {
            if (_instance == null)
            {
                return;
            }

            float darken = Mathf.Clamp(1f - brightness, 0f, 0.5f) * OVERLAY_STRENGTH;
            float brighten = Mathf.Clamp(brightness - 1f, 0f, 0.5f) * OVERLAY_STRENGTH;
            _instance._darkOverlay.color = new Color(0f, 0f, 0f, darken);
            _instance._brightOverlay.color = new Color(1f, 1f, 1f, brighten);
        }

        /// <summary>화면 전체를 덮는 오버레이 캔버스를 코드로 조립한다.</summary>
        private void BuildOverlay()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000; // 일반 UI 위, ScreenFader(32767) 아래

            _darkOverlay = CreateOverlayImage("Dark", null);
            var additive = Resources.Load<Material>("UI/BrightnessAdditive");
            if (additive == null)
            {
                Debug.LogWarning("[ScreenBrightness] 가산 머티리얼을 찾지 못해 밝게 만들기는 비활성화됩니다.");
            }
            _brightOverlay = CreateOverlayImage("Bright", additive);
        }

        private Image CreateOverlayImage(string name, Material material)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.GetComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = false; // 클릭을 막지 않는 순수 시각 레이어
            if (material != null)
            {
                img.material = material;
            }
            return img;
        }
    }
}
