using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scripts
{
    /// <summary>
    /// 설정창(SettingsManager)에서 바꾼 조작 키를 게임플레이 입력부에 공급하는 정적 헬퍼.
    /// 설정창은 PlayerPrefs("Key_액션")에 저장만 하므로, 입력을 읽는 쪽이 이 클래스를 거쳐야
    /// 리바인딩이 실제로 반영된다. 값은 최초 1회 파싱 후 캐싱하며(매 프레임 비용 O(1)),
    /// 설정 변경/초기화 시 SettingsManager가 Reload()를 호출해 갱신한다.
    /// ServeMode(AI 학습 씬)에서는 텔레옵 기록·재생이 기본 키 규약(F 등)에 묶여 있으므로
    /// 리바인딩을 적용하지 않고 항상 기본 키를 반환한다.
    /// </summary>
    public static class KeyBindings
    {
        /// <summary>
        /// 설정창(ESC) 등 전체 화면 UI가 열려 있는 동안 게임플레이 상호작용 입력을 전역 차단하는 플래그.
        /// 입력을 읽는 모든 스크립트가 Resolve*()를 거치므로, 여기 한 지점에서 KeyCode.None을
        /// 돌려주면 12곳의 상호작용 폴링을 일일이 고치지 않고도 일괄 차단된다.
        /// InGameSettingsController가 설정창 열림/닫힘에 맞춰 켜고 끈다.
        /// </summary>
        public static bool GameplayInputLocked;

        private static bool _loaded;
        private static KeyCode _forward;
        private static KeyCode _left;
        private static KeyCode _backward;
        private static KeyCode _right;
        private static KeyCode _grab;
        private static KeyCode _drop;

        // ServeMode 여부는 씬 로드마다 1회만 검사해 캐싱한다 (매 프레임 Find 금지 규칙)
        private static bool _sceneChecked;
        private static bool _isServeModeScene;

        static KeyBindings()
        {
            SceneManager.sceneLoaded += (_, __) => { _sceneChecked = false; };
        }

        public static KeyCode Forward { get { return Bound(ref _forward, KeyCode.W); } }
        public static KeyCode Left { get { return Bound(ref _left, KeyCode.A); } }
        public static KeyCode Backward { get { return Bound(ref _backward, KeyCode.S); } }
        public static KeyCode Right { get { return Bound(ref _right, KeyCode.D); } }
        public static KeyCode Grab { get { return Bound(ref _grab, KeyCode.F); } }
        public static KeyCode Drop { get { return Bound(ref _drop, KeyCode.Q); } }

        /// <summary>
        /// 상호작용 스크립트의 직렬화 키(_interactKey 등)를 리바인딩에 맞게 해석한다.
        /// 기본값 F인 키만 잡기(Grab) 바인딩을 따르고, 인스펙터에서 다른 키로 바꿔 둔
        /// 특수 케이스는 그대로 존중한다.
        /// </summary>
        public static KeyCode ResolveInteract(KeyCode serialized)
        {
            // 설정창이 열려 있는 동안에는 어떤 키도 상호작용으로 새지 않게 한다 (None은 항상 눌리지 않음)
            if (GameplayInputLocked)
            {
                return KeyCode.None;
            }
            return serialized == KeyCode.F ? Grab : serialized;
        }

        /// <summary>버리기 키(_dropKey)를 리바인딩에 맞게 해석한다 (기본값 Q만 대상).</summary>
        public static KeyCode ResolveDrop(KeyCode serialized)
        {
            if (GameplayInputLocked)
            {
                return KeyCode.None;
            }
            return serialized == KeyCode.Q ? Drop : serialized;
        }

        /// <summary>설정창이 키를 바꾸거나 초기화했을 때 캐시를 무효화한다.</summary>
        public static void Reload()
        {
            _loaded = false;
        }

        private static KeyCode Bound(ref KeyCode field, KeyCode fallback)
        {
            if (IsServeModeScene())
            {
                return fallback;
            }

            if (!_loaded)
            {
                _loaded = true;
                _forward = Load("Forward", KeyCode.W);
                _left = Load("Left", KeyCode.A);
                _backward = Load("Backward", KeyCode.S);
                _right = Load("Right", KeyCode.D);
                _grab = Load("Grab", KeyCode.F);
                _drop = Load("Drop", KeyCode.Q);
            }
            return field;
        }

        private static KeyCode Load(string action, KeyCode fallback)
        {
            string saved = PlayerPrefs.GetString("Key_" + action, fallback.ToString());
            KeyCode parsed;
            // 저장값이 손상됐거나 알 수 없는 이름이면 기본 키로 방어한다
            return Enum.TryParse(saved, out parsed) ? parsed : fallback;
        }

        private static bool IsServeModeScene()
        {
            if (!_sceneChecked)
            {
                _sceneChecked = true;
                _isServeModeScene = UnityEngine.Object.FindFirstObjectByType<ServeMode.ServeModeBootstrap>(
                    FindObjectsInactive.Include) != null;
            }
            return _isServeModeScene;
        }
    }
}
