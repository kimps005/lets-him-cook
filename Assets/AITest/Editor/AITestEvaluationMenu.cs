using AITest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class AITestEvaluationMenu
{
    public const string TEST_SCENE_PATH = "Assets/AITest/Scenes/AIModelTest.unity";

    private const string PENDING_COUNT = "AITest.PendingCount";
    private const string PENDING_REQUIRED = "AITest.PendingRequired";
    private const string PENDING_MAX_BATCHES = "AITest.PendingMaxBatches";
    private const string PENDING_ORACLE_HINT = "AITest.PendingOracleHint";
    private const string PENDING_TASK = "AITest.PendingTask";

    static AITestEvaluationMenu()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeChanged;
    }

    [MenuItem("Tools/AI Model Test/1회 서빙+수거 스모크")]
    private static void StartSmoke()
    {
        RequestEvaluation(1, 1, 1, false);
    }

    [MenuItem("Tools/AI Model Test/30회 평가 (20회 성공까지)")]
    private static void StartThirtyUntilPass()
    {
        RequestEvaluation(30, 20, 0, false);
    }

    [MenuItem("Tools/AI Model Test/10회 평가 (8회 성공까지)")]
    private static void StartTenUntilPass()
    {
        // maxBatches=0: 한 묶음이 8/10 미만이면 겹치지 않는 다음 시드 10개로 자동 반복.
        RequestEvaluation(10, 8, 0, false);
    }

    [MenuItem("Tools/AI Model Test/10회 방향 힌트 진단 (1묶음)")]
    private static void StartTenWithOracleHint()
    {
        RequestEvaluation(10, 8, 1, true);
    }

    [MenuItem("Tools/AI Model Test/1회 독립 수거 스모크")]
    private static void StartCollectionSmoke()
    {
        RequestCollectionEvaluation(1, 1, 1, false);
    }

    [MenuItem("Tools/AI Model Test/50회 독립 수거 (힌트 없음)")]
    private static void StartCollectionFiftyWithoutHint()
    {
        RequestCollectionEvaluation(50, 50, 1, false);
    }

    [MenuItem("Tools/AI Model Test/50회 독립 수거 (oracle 힌트)")]
    private static void StartCollectionFiftyWithHint()
    {
        RequestCollectionEvaluation(50, 50, 1, true);
    }

    [MenuItem("Tools/AI Model Test/진행 중 평가 중지")]
    private static void StopEvaluation()
    {
        Object.FindFirstObjectByType<AITestBootstrap>()?.StopEvaluation();
    }

    /// <summary>
    /// 평가를 예약하고 플레이 모드에 진입한다. 메뉴와 외부 트리거(AITestExternalTrigger)가
    /// 같은 경로를 쓰도록 internal로 노출한다 — 트리거가 이 로직을 복제하면 두 경로가 갈라진다.
    /// </summary>
    internal static void RequestEvaluation(
        int count,
        int required,
        int maxBatches,
        bool oracleHint)
    {
        SessionState.SetInt(PENDING_COUNT, count);
        SessionState.SetInt(PENDING_REQUIRED, required);
        SessionState.SetInt(PENDING_MAX_BATCHES, maxBatches);
        SessionState.SetBool(PENDING_ORACLE_HINT, oracleHint);
        SessionState.SetString(PENDING_TASK, "serve_collect");

        EnterTestSceneAndStart();
    }

    /// <summary>외부 트리거와 메뉴가 공유하는 독립 수거 평가 예약 진입점.</summary>
    internal static void RequestCollectionEvaluation(
        int count,
        int required,
        int maxBatches,
        bool oracleHint)
    {
        SessionState.SetInt(PENDING_COUNT, count);
        SessionState.SetInt(PENDING_REQUIRED, required);
        SessionState.SetInt(PENDING_MAX_BATCHES, maxBatches);
        SessionState.SetBool(PENDING_ORACLE_HINT, oracleHint);
        SessionState.SetString(PENDING_TASK, "collect_only");

        EnterTestSceneAndStart();
    }

    private static void EnterTestSceneAndStart()
    {
        if (EditorApplication.isPlaying)
        {
            StartPendingEvaluation();
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != TEST_SCENE_PATH)
        {
            EditorSceneManager.OpenScene(TEST_SCENE_PATH, OpenSceneMode.Single);
        }
        EditorApplication.isPlaying = true;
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
        int count = SessionState.GetInt(PENDING_COUNT, 0);
        if (count <= 0)
        {
            return;
        }

        AITestBootstrap bootstrap = Object.FindFirstObjectByType<AITestBootstrap>();
        if (bootstrap == null)
        {
            Debug.LogError("[AITestMenu] AIModelTest 씬에서 AITestBootstrap을 찾지 못했습니다.");
            return;
        }

        int required = SessionState.GetInt(PENDING_REQUIRED, Mathf.Min(20, count));
        int maxBatches = SessionState.GetInt(PENDING_MAX_BATCHES, 1);
        bool oracleHint = SessionState.GetBool(PENDING_ORACLE_HINT, false);
        string task = SessionState.GetString(PENDING_TASK, "serve_collect");
        SessionState.EraseInt(PENDING_COUNT);
        SessionState.EraseInt(PENDING_REQUIRED);
        SessionState.EraseInt(PENDING_MAX_BATCHES);
        SessionState.EraseBool(PENDING_ORACLE_HINT);
        SessionState.EraseString(PENDING_TASK);

        if (task == "collect_only")
        {
            bootstrap.StartCollectionEvaluation(count, required, maxBatches, oracleHint);
        }
        else
        {
            bootstrap.StartEvaluation(count, required, maxBatches, oracleHint);
        }
    }
}
