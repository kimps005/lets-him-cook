using AI.Teleop;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Project.Editor
{
    /// <summary>
    /// ServeMode 복사본에 1인칭 관측 카메라와 Unity 자동 라벨러를 연결한다.
    /// 원본 씬과 기존 3인칭 녹화 설정은 수정하지 않는다.
    /// </summary>
    public static class FirstPersonVlmVlaRecordingSceneBuilder
    {
        private const string SOURCE_SCENE_PATH = "Assets/Scene/ServeMode.unity";
        private const string TARGET_SCENE_DIRECTORY = "Assets/_Project/Scenes";
        private const string TARGET_SCENE_PATH =
            TARGET_SCENE_DIRECTORY + "/FirstPersonVlmVlaRecording.unity";

        private const string SOURCE_CONFIG_PATH =
            "Assets/_Project/ScriptableObjects/AI/Teleop/ServeModeTeleopConfig.asset";
        private const string TARGET_CONFIG_PATH =
            "Assets/_Project/ScriptableObjects/AI/Teleop/FirstPersonVlmVlaTeleopConfig.asset";

        [MenuItem("Tools/AI Teleop/1인칭 VLM-VLA 녹화 씬 생성")]
        public static void CreateFromMenu()
        {
            CreateOrUpdate();
        }

        /// <summary>Unity 배치 모드의 -executeMethod 진입점이다.</summary>
        public static void CreateForBatch()
        {
            CreateOrUpdate();
        }

        private static void CreateOrUpdate()
        {
            EnsureSourceAssetsExist();
            EnsureTargetDirectory();
            CopyIfMissing(SOURCE_CONFIG_PATH, TARGET_CONFIG_PATH, "전용 텔레옵 설정");
            CopyIfMissing(SOURCE_SCENE_PATH, TARGET_SCENE_PATH, "1인칭 녹화 씬");

            ServeModeTeleopConfig config =
                AssetDatabase.LoadAssetAtPath<ServeModeTeleopConfig>(TARGET_CONFIG_PATH);
            ConfigureTeleopAsset(config);

            Scene scene = EditorSceneManager.OpenScene(TARGET_SCENE_PATH, OpenSceneMode.Single);
            TeleopEpisodeRecorder recorder =
                Object.FindFirstObjectByType<TeleopEpisodeRecorder>(FindObjectsInactive.Include);
            if (recorder == null)
            {
                throw new MissingReferenceException(
                    $"{TARGET_SCENE_PATH}에서 TeleopEpisodeRecorder를 찾지 못했습니다.");
            }

            FirstPersonPipelineAutoLabeler labeler =
                recorder.GetComponent<FirstPersonPipelineAutoLabeler>();
            if (labeler == null)
            {
                labeler = Undo.AddComponent<FirstPersonPipelineAutoLabeler>(recorder.gameObject);
            }

            ConfigureRecorder(recorder, config, labeler);
            AssignConfigToSceneComponents(config);

            EditorUtility.SetDirty(config);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[AI Teleop] 1인칭 VLM-VLA 녹화 씬 준비 완료: {TARGET_SCENE_PATH}");
        }

        private static void EnsureSourceAssetsExist()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SOURCE_SCENE_PATH) == null)
            {
                throw new MissingReferenceException($"원본 ServeMode 씬이 없습니다: {SOURCE_SCENE_PATH}");
            }

            if (AssetDatabase.LoadAssetAtPath<ServeModeTeleopConfig>(SOURCE_CONFIG_PATH) == null)
            {
                throw new MissingReferenceException($"원본 텔레옵 설정이 없습니다: {SOURCE_CONFIG_PATH}");
            }
        }

        private static void EnsureTargetDirectory()
        {
            if (!AssetDatabase.IsValidFolder(TARGET_SCENE_DIRECTORY))
            {
                AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
            }
        }

        private static void CopyIfMissing(string sourcePath, string targetPath, string assetLabel)
        {
            if (AssetDatabase.LoadMainAssetAtPath(targetPath) != null)
            {
                return;
            }

            if (!AssetDatabase.CopyAsset(sourcePath, targetPath))
            {
                throw new UnityException($"{assetLabel} 복사에 실패했습니다: {sourcePath} -> {targetPath}");
            }
        }

        private static void ConfigureTeleopAsset(ServeModeTeleopConfig config)
        {
            if (config == null)
            {
                throw new MissingReferenceException($"복사한 설정을 읽지 못했습니다: {TARGET_CONFIG_PATH}");
            }

            var serializedConfig = new SerializedObject(config);
            serializedConfig.FindProperty("_observationCameraMode").enumValueIndex =
                (int)TeleopObservationCameraMode.FirstPerson;
            serializedConfig.FindProperty("_enableFirstPersonPipelineLabels").boolValue = true;
            serializedConfig.FindProperty("_datasetRootOverride").stringValue =
                "FirstPersonVlmVlaDataset";
            serializedConfig.FindProperty("_instructionTemplateVersion").stringValue =
                "first_person_vlm_vla_en_v1";
            serializedConfig.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureRecorder(
            TeleopEpisodeRecorder recorder,
            ServeModeTeleopConfig config,
            FirstPersonPipelineAutoLabeler labeler)
        {
            var serializedRecorder = new SerializedObject(recorder);
            serializedRecorder.FindProperty("_config").objectReferenceValue = config;
            serializedRecorder.FindProperty("_pipelineAutoLabeler").objectReferenceValue = labeler;
            serializedRecorder.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AssignConfigToSceneComponents(ServeModeTeleopConfig config)
        {
            TeleopTaskTracker[] trackers = Object.FindObjectsByType<TeleopTaskTracker>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < trackers.Length; index++)
            {
                AssignConfig(trackers[index], config);
            }

            TeleopReplayPlayer[] replayPlayers = Object.FindObjectsByType<TeleopReplayPlayer>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < replayPlayers.Length; index++)
            {
                AssignConfig(replayPlayers[index], config);
            }
        }

        private static void AssignConfig(Object component, ServeModeTeleopConfig config)
        {
            var serializedComponent = new SerializedObject(component);
            SerializedProperty configProperty = serializedComponent.FindProperty("_config");
            if (configProperty == null)
            {
                throw new MissingReferenceException(
                    $"{component.GetType().Name}에서 _config 필드를 찾지 못했습니다.");
            }

            configProperty.objectReferenceValue = config;
            serializedComponent.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
