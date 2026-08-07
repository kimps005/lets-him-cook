using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AITest.EditorTools
{
    /// <summary>
    /// 트리거 파일 하나로 AI 평가를 외부에서 시작한다 — 에디터 메뉴를 사람이 누르지 못하는
    /// 상황(CLI 세션, 자동화 스크립트)에서 <c>Tools > AI Model Test</c>와 같은 경로를 태우기 위한 도구다.
    ///
    /// <para>동작: 프로젝트 루트의 <c>Temp/AITestTrigger.json</c>을 1초 간격으로 관찰하다가 파일이
    /// 생기면 내용을 읽어 평가를 시작한다. 파일은 <b>읽는 즉시 지운다</b> — 도메인 리로드(플레이 모드
    /// 진입)가 일어나면 이 클래스가 다시 로드되므로, 남겨두면 평가가 무한히 재시작된다.</para>
    ///
    /// <para>트리거 파일 형식 (모든 필드 선택, 없으면 기본값):</para>
    /// <code>{"task":"collect_only","rolloutCount":50,"requiredSuccesses":50,"maxBatches":1,"oracleHint":true}</code>
    ///
    /// <para><b>Temp/에 두는 이유</b>: <c>.gitignore</c> 대상이라 트리거 파일이 실수로 커밋되지 않는다.
    /// <c>Assets/</c> 아래에 두면 Unity가 에셋으로 임포트하며 <c>.meta</c>까지 만들어 잡음이 된다.</para>
    ///
    /// <para>이 스크립트는 <b>파일이 있을 때만</b> 동작한다. 평소에는 1초마다 <c>File.Exists</c> 한 번을
    /// 호출할 뿐이라 에디터 동작에 영향을 주지 않는다.</para>
    /// </summary>
    [InitializeOnLoad]
    public static class AITestExternalTrigger
    {
        /// <summary>관찰 대상 트리거 파일(프로젝트 루트 기준).</summary>
        private const string TRIGGER_RELATIVE_PATH = "Temp/AITestTrigger.json";

        /// <summary>폴링 주기(초). 매 프레임 디스크를 두드리지 않기 위한 하한이다.</summary>
        private const double POLL_INTERVAL_SECONDS = 1.0;

        private static double _nextPollTime;

        [Serializable]
        private class TriggerRequest
        {
            public int rolloutCount = 10;
            public int requiredSuccesses = 8;
            public int maxBatches = 1;
            public bool oracleHint = true;
            public string task = "serve_collect";

            /// <summary>
            /// true면 평가를 시작하지 않고 플레이 모드만 종료한다.
            ///
            /// 필요한 이유: Unity는 플레이 모드에서 스크립트를 재컴파일하지 않는다. 평가가 끝나도
            /// 플레이 모드는 유지되므로, 외부에서 코드를 고쳐도 반영되지 않은 채 다음 평가가
            /// 옛 코드로 돌아버린다. 정지 수단이 없으면 사람이 에디터를 직접 눌러야 한다.
            /// </summary>
            public bool exitPlayMode;
        }

        static AITestExternalTrigger()
        {
            // 도메인 리로드마다 정적 생성자가 다시 돌므로 중복 구독을 먼저 끊는다
            // (AITestEvaluationMenu가 playModeStateChanged에 쓰는 관례와 동일).
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static string TriggerPath =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", TRIGGER_RELATIVE_PATH));

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPollTime)
            {
                return;
            }
            _nextPollTime = EditorApplication.timeSinceStartup + POLL_INTERVAL_SECONDS;

            string path = TriggerPath;
            if (!File.Exists(path))
            {
                return;
            }

            // 이미 평가가 도는 중이면 트리거를 무시하고 파일만 치운다 — 중복 시작은 배치 집계를 깨뜨린다.
            AITestBootstrap running = UnityEngine.Object.FindFirstObjectByType<AITestBootstrap>();
            if (EditorApplication.isPlaying && running != null && running.IsRunning)
            {
                SafeDelete(path);
                Debug.LogWarning("[AITestTrigger] 평가가 이미 진행 중이라 트리거를 무시했습니다.");
                return;
            }

            // 에셋 새로고침을 먼저 건다. Unity는 보통 **창이 포커스를 받을 때** 파일 변경을 인지하므로,
            // 외부(CLI)에서 스크립트를 고치고 트리거만 넣으면 옛 코드로 평가가 돌아버린다.
            // 트리거가 들어왔다는 것은 외부가 뭔가를 바꿨다는 뜻이니 여기서 항상 갱신한다.
            if (!EditorApplication.isPlaying)
            {
                AssetDatabase.Refresh();
            }

            TriggerRequest request = ReadRequest(path);

            // 재시작 루프를 막기 위해 **평가를 시작하기 전에** 지운다.
            // RequestEvaluation이 플레이 모드를 켜면 도메인 리로드가 일어나 이 클래스가 다시 로드된다.
            SafeDelete(path);

            if (request == null)
            {
                return;
            }

            if (request.exitPlayMode)
            {
                if (EditorApplication.isPlaying)
                {
                    Debug.Log("[AITestTrigger] 외부 요청으로 플레이 모드를 종료합니다(스크립트 재컴파일 허용).");
                    EditorApplication.isPlaying = false;
                }
                return;
            }

            Debug.Log(
                $"[AITestTrigger] 외부 트리거 수신 — {request.rolloutCount}회 / " +
                $"목표 {request.requiredSuccesses}회 성공 / 묶음 상한 {request.maxBatches} / " +
                $"작업 {request.task} / oracle 힌트 {(request.oracleHint ? "켬" : "끔")}");

            if (request.task == "collect_only")
            {
                AITestEvaluationMenu.RequestCollectionEvaluation(
                    request.rolloutCount,
                    request.requiredSuccesses,
                    request.maxBatches,
                    request.oracleHint);
            }
            else
            {
                AITestEvaluationMenu.RequestEvaluation(
                    request.rolloutCount,
                    request.requiredSuccesses,
                    request.maxBatches,
                    request.oracleHint);
            }
        }

        /// <summary>트리거 파일을 읽어 요청으로 만든다. 비어 있으면 기본값, 깨졌으면 null.</summary>
        private static TriggerRequest ReadRequest(string path)
        {
            try
            {
                string json = File.ReadAllText(path).Trim();
                if (json.Length == 0)
                {
                    return new TriggerRequest();
                }

                TriggerRequest parsed = JsonUtility.FromJson<TriggerRequest>(json);
                if (parsed == null || parsed.rolloutCount <= 0)
                {
                    Debug.LogError($"[AITestTrigger] 트리거 내용을 해석할 수 없습니다: {json}");
                    return null;
                }
                return parsed;
            }
            catch (Exception exception)
            {
                // 파일이 아직 쓰이는 중일 수 있다 — 다음 폴링에서 다시 시도하지 않고 실패로 끝낸다.
                // (트리거는 이미 지워지므로, 실패하면 호출자가 다시 만들어야 한다.)
                Debug.LogError($"[AITestTrigger] 트리거 파일 읽기 실패: {exception.Message}");
                return null;
            }
        }

        private static void SafeDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[AITestTrigger] 트리거 파일 삭제 실패: {exception.Message}");
            }
        }
    }
}
