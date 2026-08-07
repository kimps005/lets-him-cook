using FSMTest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class FSMTestEvaluationMenu
{
    public const string ScenePath = "Assets/FSMTest/Scenes/FSM_TEST.unity";

    private const string PendingMode = "FSMTest.PendingMode";
    private const string PendingCount = "FSMTest.PendingCount";

    static FSMTestEvaluationMenu()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeChanged;
    }

    [MenuItem("Tools/FSM TEST/FSM_TEST 씬 열기", priority = 0)]
    private static void OpenScene()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("[FSM_TEST] 플레이 모드를 먼저 종료하십시오.");
            return;
        }
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    [MenuItem("Tools/FSM TEST/서빙 1회 스모크", priority = 10)]
    private static void ServeOnce() => Request("serve", 1);

    [MenuItem("Tools/FSM TEST/서빙 10회 스모크", priority = 11)]
    private static void ServeTen() => Request("serve", 10);

    [MenuItem("Tools/FSM TEST/서빙+수거 1회 스모크", priority = 20)]
    private static void ServeCollectOnce() => Request("serve_collect", 1);

    [MenuItem("Tools/FSM TEST/서빙+수거 10회 스모크", priority = 21)]
    private static void ServeCollectTen() => Request("serve_collect", 10);

    [MenuItem("Tools/FSM TEST/진행 중 평가 중지", priority = 99)]
    private static void StopEvaluation()
    {
        Object.FindFirstObjectByType<FSMTestBootstrap>()?.StopEvaluation();
    }

    private static void Request(string mode, int count)
    {
        SessionState.SetString(PendingMode, mode);
        SessionState.SetInt(PendingCount, count);
        if (!EditorApplication.isPlaying)
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            EditorApplication.isPlaying = true;
        }
        else
        {
            StartPendingEvaluation();
        }
    }

    private static void HandlePlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            EditorApplication.delayCall += StartPendingEvaluation;
        }
    }

    private static void StartPendingEvaluation()
    {
        int count = SessionState.GetInt(PendingCount, 0);
        if (count <= 0)
        {
            return;
        }
        FSMTestBootstrap bootstrap = Object.FindFirstObjectByType<FSMTestBootstrap>();
        if (bootstrap == null || !bootstrap.IsReady)
        {
            EditorApplication.delayCall += StartPendingEvaluation;
            return;
        }
        string mode = SessionState.GetString(PendingMode, "serve");
        SessionState.EraseString(PendingMode);
        SessionState.EraseInt(PendingCount);
        if (mode == "serve_collect")
        {
            bootstrap.StartServeCollectEvaluation(count);
        }
        else
        {
            bootstrap.StartServeEvaluation(count);
        }
    }
}
