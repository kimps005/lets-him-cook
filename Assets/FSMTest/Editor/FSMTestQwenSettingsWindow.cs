using FSMTest;
using System;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public sealed class FSMTestQwenSettingsWindow : EditorWindow
{
    private const string ApiKeyPref = "FSMTest.Qwen.ApiKey";
    private const string BaseUrlPref = "FSMTest.Qwen.BaseUrl";
    private const string ModelPref = "FSMTest.Qwen.Model";

    private string _apiKey = string.Empty;
    private string _baseUrl = FSMTestQwenVlmVerifier.DefaultBaseUrl;
    private string _model = FSMTestQwenVlmVerifier.DefaultModel;

    static FSMTestQwenSettingsWindow()
    {
        // EditorPrefs cannot be read while Unity is constructing an EditorWindow.
        // Delay the restore until the editor update loop is active.
        EditorApplication.delayCall += ApplySavedSettingsToProcess;
    }

    [MenuItem("Tools/FSM TEST/Qwen3-VL 연결 설정", priority = 2)]
    private static void Open()
    {
        FSMTestQwenSettingsWindow window = GetWindow<FSMTestQwenSettingsWindow>(
            true,
            "Qwen3-VL 연결 설정",
            true);
        window.minSize = new Vector2(620f, 260f);
        window.Show();
    }

    private void OnEnable()
    {
        _apiKey = EditorPrefs.GetString(
            ApiKeyPref,
            Environment.GetEnvironmentVariable(
                FSMTestQwenVlmVerifier.ApiKeyEnvironmentVariable) ?? string.Empty);
        _baseUrl = EditorPrefs.GetString(
            BaseUrlPref,
            FSMTestQwenVlmVerifier.DefaultBaseUrl);
        _model = EditorPrefs.GetString(
            ModelPref,
            FSMTestQwenVlmVerifier.DefaultModel);
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(10f);
        EditorGUILayout.LabelField("Alibaba Cloud Model Studio", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "API 키는 프로젝트/씬 파일에 저장하지 않고 이 PC의 Unity EditorPrefs에만 저장합니다. " +
            "Singapore 외 리전을 쓰면 Workspace 전용 Base URL로 바꾸세요.",
            MessageType.Info);

        _apiKey = EditorGUILayout.PasswordField("DASHSCOPE API Key", _apiKey);
        _baseUrl = EditorGUILayout.TextField("OpenAI Base URL", _baseUrl);
        _model = EditorGUILayout.TextField("Model", _model);

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField(
            "예: https://{WorkspaceId}.ap-southeast-1.maas.aliyuncs.com/compatible-mode/v1",
            EditorStyles.miniLabel);
        EditorGUILayout.LabelField(
            "기본 모델: qwen3-vl-flash (non-thinking + JSON mode)",
            EditorStyles.miniLabel);

        EditorGUILayout.Space(12f);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("저장하고 현재 Unity에 적용", GUILayout.Height(30f)))
            {
                SaveAndApply();
            }
            if (GUILayout.Button("로컬 설정 삭제", GUILayout.Height(30f)))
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
                "Qwen3-VL 연결 설정",
                "API Key, Base URL, Model을 모두 입력하세요.",
                "확인");
            return;
        }

        EditorPrefs.SetString(ApiKeyPref, _apiKey);
        EditorPrefs.SetString(BaseUrlPref, _baseUrl);
        EditorPrefs.SetString(ModelPref, _model);
        ApplyToProcess(_apiKey, _baseUrl, _model);
        Debug.Log("[FSM_TEST] Qwen3-VL 로컬 설정을 현재 Unity 프로세스에 적용했습니다.");
        EditorUtility.DisplayDialog(
            "Qwen3-VL 연결 설정",
            "저장 및 적용했습니다. API 키는 프로젝트 파일에 기록되지 않습니다.",
            "확인");
    }

    private void ClearSettings()
    {
        if (!EditorUtility.DisplayDialog(
                "Qwen3-VL 로컬 설정 삭제",
                "이 PC의 Unity EditorPrefs에 저장된 FSM_TEST Qwen 설정을 삭제할까요?",
                "삭제",
                "취소"))
        {
            return;
        }
        EditorPrefs.DeleteKey(ApiKeyPref);
        EditorPrefs.DeleteKey(BaseUrlPref);
        EditorPrefs.DeleteKey(ModelPref);
        ApplyToProcess(null, null, null);
        _apiKey = string.Empty;
        _baseUrl = FSMTestQwenVlmVerifier.DefaultBaseUrl;
        _model = FSMTestQwenVlmVerifier.DefaultModel;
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
            EditorPrefs.GetString(BaseUrlPref, FSMTestQwenVlmVerifier.DefaultBaseUrl),
            EditorPrefs.GetString(ModelPref, FSMTestQwenVlmVerifier.DefaultModel));
    }

    private static void ApplyToProcess(string apiKey, string baseUrl, string model)
    {
        Environment.SetEnvironmentVariable(
            FSMTestQwenVlmVerifier.ApiKeyEnvironmentVariable,
            apiKey,
            EnvironmentVariableTarget.Process);
        Environment.SetEnvironmentVariable(
            FSMTestQwenVlmVerifier.BaseUrlEnvironmentVariable,
            baseUrl,
            EnvironmentVariableTarget.Process);
        Environment.SetEnvironmentVariable(
            FSMTestQwenVlmVerifier.ModelEnvironmentVariable,
            model,
            EnvironmentVariableTarget.Process);
    }
}
