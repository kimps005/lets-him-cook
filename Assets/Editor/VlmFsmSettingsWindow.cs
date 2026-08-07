using Scripts.VLA;
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Editor
{
    /// <summary>프로젝트 파일에 비밀값을 남기지 않는 로컬 VLM 연결 설정.</summary>
    [InitializeOnLoad]
    public sealed class VlmFsmSettingsWindow : EditorWindow
    {
        private const string ApiKeyPref = "ServeMode.VLM.ApiKey";
        private const string BaseUrlPref = "ServeMode.VLM.BaseUrl";
        private const string ModelPref = "ServeMode.VLM.Model";

        private string _apiKey = string.Empty;
        private string _baseUrl = QwenVlmFsmClient.DefaultBaseUrl;
        private string _model = QwenVlmFsmClient.DefaultModel;

        static VlmFsmSettingsWindow()
        {
            EditorApplication.delayCall += ApplySavedSettingsToProcess;
        }

        [MenuItem("Tools/VLM/FSM 연결 설정", priority = 0)]
        private static void Open()
        {
            VlmFsmSettingsWindow window = GetWindow<VlmFsmSettingsWindow>(
                true,
                "VLM FSM 연결 설정",
                true);
            window.minSize = new Vector2(640f, 285f);
            window.Show();
        }

        private void OnEnable()
        {
            _apiKey = EditorPrefs.GetString(
                ApiKeyPref,
                Environment.GetEnvironmentVariable(
                    QwenVlmFsmClient.ApiKeyEnvironmentVariable) ?? string.Empty);
            _baseUrl = EditorPrefs.GetString(
                BaseUrlPref,
                QwenVlmFsmClient.DefaultBaseUrl);
            _model = EditorPrefs.GetString(
                ModelPref,
                QwenVlmFsmClient.DefaultModel);
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Qwen3-VL / OpenAI 호환 API", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "API 키는 씬·프로젝트·Git에 저장하지 않고 이 PC의 Unity EditorPrefs에만 저장합니다. " +
                "저장 즉시 현재 Unity 프로세스와 실행 중인 VLM 클라이언트에 적용됩니다.",
                MessageType.Info);

            _apiKey = EditorGUILayout.PasswordField("API Key", _apiKey);
            _baseUrl = EditorGUILayout.TextField("OpenAI Base URL", _baseUrl);
            _model = EditorGUILayout.TextField("Vision Model", _model);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(
                "기본: DashScope International / qwen3-vl-flash",
                EditorStyles.miniLabel);
            EditorGUILayout.LabelField(
                "Base URL 끝에 /chat/completions가 없어도 자동으로 붙습니다.",
                EditorStyles.miniLabel);

            EditorGUILayout.Space(12f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("저장하고 즉시 적용", GUILayout.Height(32f)))
                {
                    SaveAndApply();
                }
                if (GUILayout.Button("로컬 설정 삭제", GUILayout.Height(32f)))
                {
                    ClearSettings();
                }
            }
        }

        private void SaveAndApply()
        {
            _apiKey = (_apiKey ?? string.Empty).Trim();
            _baseUrl = (_baseUrl ?? string.Empty).Trim();
            _model = (_model ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(_apiKey) ||
                string.IsNullOrWhiteSpace(_baseUrl) ||
                string.IsNullOrWhiteSpace(_model))
            {
                EditorUtility.DisplayDialog(
                    "VLM FSM 연결 설정",
                    "API Key, Base URL, Vision Model을 모두 입력하세요.",
                    "확인");
                return;
            }

            if (!Uri.TryCreate(_baseUrl, UriKind.Absolute, out Uri uri) ||
                uri.Scheme != Uri.UriSchemeHttps)
            {
                EditorUtility.DisplayDialog(
                    "VLM FSM 연결 설정",
                    "Base URL은 유효한 HTTPS 주소여야 합니다.",
                    "확인");
                return;
            }

            EditorPrefs.SetString(ApiKeyPref, _apiKey);
            EditorPrefs.SetString(BaseUrlPref, _baseUrl);
            EditorPrefs.SetString(ModelPref, _model);
            ApplyToProcess(_apiKey, _baseUrl, _model);
            ReloadActiveClients();

            Debug.Log($"[VLM 설정] {_model} 연결 설정을 현재 Unity에 적용했습니다.");
            EditorUtility.DisplayDialog(
                "VLM FSM 연결 설정",
                "저장 및 적용했습니다. 이제 Tools > VLA 평가 > FSM 스모크 또는 " +
                "Tools > 데모 서빙 > 시작을 실행하면 서빙과 빈 트레이 수거에 실제 VLM 판정을 사용합니다.",
                "확인");
        }

        private void ClearSettings()
        {
            if (!EditorUtility.DisplayDialog(
                    "VLM 로컬 설정 삭제",
                    "이 PC의 Unity EditorPrefs에 저장된 API 키와 VLM 설정을 삭제할까요?",
                    "삭제",
                    "취소"))
            {
                return;
            }

            EditorPrefs.DeleteKey(ApiKeyPref);
            EditorPrefs.DeleteKey(BaseUrlPref);
            EditorPrefs.DeleteKey(ModelPref);
            ApplyToProcess(null, null, null);
            ReloadActiveClients();
            _apiKey = string.Empty;
            _baseUrl = QwenVlmFsmClient.DefaultBaseUrl;
            _model = QwenVlmFsmClient.DefaultModel;
        }

        private static void ApplySavedSettingsToProcess()
        {
            string apiKey = EditorPrefs.GetString(ApiKeyPref, string.Empty);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return;
            }
            ApplyToProcess(
                apiKey,
                EditorPrefs.GetString(BaseUrlPref, QwenVlmFsmClient.DefaultBaseUrl),
                EditorPrefs.GetString(ModelPref, QwenVlmFsmClient.DefaultModel));
        }

        private static void ApplyToProcess(string apiKey, string baseUrl, string model)
        {
            Environment.SetEnvironmentVariable(
                QwenVlmFsmClient.ApiKeyEnvironmentVariable,
                apiKey,
                EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(
                QwenVlmFsmClient.BaseUrlEnvironmentVariable,
                baseUrl,
                EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(
                QwenVlmFsmClient.ModelEnvironmentVariable,
                model,
                EnvironmentVariableTarget.Process);
        }

        private static void ReloadActiveClients()
        {
            foreach (QwenVlmFsmClient client in
                     UnityEngine.Object.FindObjectsByType<QwenVlmFsmClient>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                client.RetryConfiguration();
            }
        }
    }

    /// <summary>
    /// 현재 게임 카메라의 실제 프레임을 Qwen에 보내 서빙·빈 트레이·반납대 세 응답의
    /// HTTP 연결과 JSON 계약을 한 번에 확인한다. API 키나 원문 응답은 로그에 남기지 않는다.
    /// </summary>
    internal static class VlmFsmLiveSmokeTest
    {
        private const string HarnessName = "TeleopEvalHarness";
        private const int ServeTrials = 5;
        private const int CollectionTrials = 5;
        private const int TotalRequests = ServeTrials + CollectionTrials * 2;

        private static QwenVlmFsmClient _client;
        private static int _step;
        private static bool _running;

        [MenuItem("Tools/VLM/현재 화면 API 스모크 테스트", priority = 10)]
        private static void Run()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[VLM Live Smoke] 플레이 모드에서 실행하십시오.");
                return;
            }
            if (_running)
            {
                Debug.LogWarning("[VLM Live Smoke] 이미 테스트 중입니다.");
                return;
            }

            MethodInfo assemble = typeof(TeleopEvalLauncher).GetMethod(
                "Assemble",
                BindingFlags.NonPublic | BindingFlags.Static);
            object[] args = { true, null, null };
            if (assemble == null || !(bool)assemble.Invoke(null, args))
            {
                Debug.LogError("[VLM Live Smoke] VLM 관측 배관 조립에 실패했습니다.");
                return;
            }

            GameObject harness = GameObject.Find(HarnessName);
            _client = harness != null
                ? harness.GetComponent<QwenVlmFsmClient>()
                : null;
            if (_client == null)
            {
                Debug.LogError("[VLM Live Smoke] QwenVlmFsmClient를 찾지 못했습니다.");
                return;
            }

            _client.RetryConfiguration();
            if (!_client.IsConfigured)
            {
                Debug.LogError("[VLM Live Smoke] " + _client.ConfigurationError);
                return;
            }

            _client.ResetSession(true);
            _step = 0;
            _running = true;
            Debug.Log(
                $"[VLM Live Smoke] 실제 화면 반복 테스트 시작 — " +
                $"serve={ServeTrials}회, collect={CollectionTrials}회(트레이+반납대), " +
                $"model={_client.ModelName}");
            RequestNext();
        }

        private static void RequestNext()
        {
            if (!_running || !EditorApplication.isPlaying || _client == null)
            {
                Finish(false, "플레이 모드 또는 클라이언트가 종료됨");
                return;
            }

            bool started;
            if (_step < ServeTrials)
            {
                int trial = _step + 1;
                started = _client.TryRequestServeDecision(
                    1,
                    VlmServePhase.Search,
                    result => OnCompleted($"serve[{trial}/{ServeTrials}]", result));
            }
            else
            {
                int collectionOffset = _step - ServeTrials;
                int trial = collectionOffset / 2 + 1;
                bool checkingEmptyTray = collectionOffset % 2 == 0;
                VlmCollectionTarget target = checkingEmptyTray
                    ? VlmCollectionTarget.EmptyServingTray
                    : VlmCollectionTarget.TrayReturnStation;
                string label = checkingEmptyTray
                    ? $"collect[{trial}/{CollectionTrials}].empty_tray"
                    : $"collect[{trial}/{CollectionTrials}].tray_station";
                started = _client.TryRequestCollectionDecision(
                    target,
                    result => OnCompleted(label, result));
            }

            if (!started)
            {
                Finish(false, _client.ConfigurationError);
            }
        }

        private static void OnCompleted(string label, VlmFsmDecisionResult result)
        {
            if (!_running)
            {
                return;
            }
            if (result == null || !result.Success)
            {
                Finish(false, result != null ? result.Error : label + " 응답 없음");
                return;
            }

            Debug.Log(
                $"[VLM Live Smoke] {label} PASS — decision={result.Decision}, " +
                $"stage={result.ProposedStage}, confidence={result.Confidence:F2}, " +
                $"latency={result.LatencyMs:F0}ms");
            _step++;
            if (_step >= TotalRequests)
            {
                Finish(
                    true,
                    $"서빙 {ServeTrials}회·수거 {CollectionTrials}회 VLM 응답 계약 통과");
                return;
            }
            EditorApplication.delayCall += RequestNext;
        }

        private static void Finish(bool success, string detail)
        {
            if (!_running && success)
            {
                return;
            }

            _running = false;
            string prefix = success ? "PASS" : "FAIL";
            int requests = _client != null ? _client.RequestCount : 0;
            int failures = _client != null ? _client.FailureCount : 0;
            int tokens = _client != null ? _client.TotalTokens : 0;
            float latency = _client != null ? _client.AverageLatencyMs : 0f;
            string message =
                $"[VLM Live Smoke] {prefix} — {detail}, requests={requests}, " +
                $"failures={failures}, tokens={tokens}, avgLatency={latency:F0}ms";
            if (success)
            {
                Debug.Log(message);
            }
            else
            {
                Debug.LogError(message);
            }
            _client = null;
        }
    }
}
