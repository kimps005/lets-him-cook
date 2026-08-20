using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Scripts;
using Scripts.ServeMode;
using Scripts.VLA;
using AI;
using AI.Maps;
using AI.Voice;

/// <summary>
/// Maps 씬 플레이 시작 시 자동으로 음성 리그를 부착한다.
/// - AiVoiceRig 프리팹 인스턴스화
/// - AI 직원 초기 배치 (배선대 앞)
/// 씬 수정 없음 (팀 규칙 6-5, RuntimeInitializeOnLoad).
/// VoiceServeBridge는 InteractionSystem과 자동 연동 (Maps 모드 감지).
/// </summary>
public class MapsVoiceServeBootstrap : MonoBehaviour
{
    [UnityEditor.MenuItem("Tools/Maps/음성 시스템 강제 부착 (테스트)")]
    private static void ForceBootstrap()
    {
        if (!UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Contains("Maps"))
        {
            UnityEngine.Debug.LogError("[MapsVoiceServeBootstrap] Maps 씬이 아닙니다!");
            return;
        }
        var bootstrapGo = new GameObject("MapsVoiceServeBootstrap");
        var bootstrap = bootstrapGo.AddComponent<MapsVoiceServeBootstrap>();
        bootstrap.StartCoroutine(bootstrap.BootstrapSequence());
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        // Maps 씬에서만 실행
        if (SceneManager.GetActiveScene().name != "Maps")
        {
            return;
        }

        var bootstrapGo = new GameObject("MapsVoiceServeBootstrap");
        var bootstrap = bootstrapGo.AddComponent<MapsVoiceServeBootstrap>();
        bootstrap.StartCoroutine(bootstrap.BootstrapSequence());
    }

    private IEnumerator BootstrapSequence()
    {
        // 1. AI 직원 초기 배치
        var aiMovement = Object.FindFirstObjectByType<AI_Movement>();
        var mat = Object.FindFirstObjectByType<ServingMat>();

        Debug.Log($"[MapsVoiceServeBootstrap] AI_Movement: {(aiMovement != null ? aiMovement.name : "NOT FOUND")}, ServingMat: {(mat != null ? mat.name : "NOT FOUND")}");

        if (aiMovement != null && mat != null)
        {
            var navAgent = aiMovement.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (navAgent != null)
            {
                var targetPos = mat.transform.position + mat.transform.forward * 1.5f;
                navAgent.Warp(targetPos);
                Debug.Log($"[MapsVoiceServeBootstrap] AI 배치 완료 — {aiMovement.name}을(를) {targetPos}에 배치");
            }
            else
            {
                Debug.LogError("[MapsVoiceServeBootstrap] AI_Movement에 NavMeshAgent 컴포넌트 없음!");
            }
        }
        else
        {
            Debug.LogError($"[MapsVoiceServeBootstrap] 필수 오브젝트 부족: AI={aiMovement}, Mat={mat}");
        }

        // 2. 음성 리그 중복 확인
        if (Object.FindFirstObjectByType<AiVoiceRig>() != null)
        {
            Debug.Log("[MapsVoiceServeBootstrap] AiVoiceRig가 이미 있습니다");
            Destroy(gameObject);
            yield break;
        }

        // 3. 음성 리그 부착
        yield return null;
        TryLoadVoiceRig(aiMovement, mat);

        Debug.Log("[MapsVoiceServeBootstrap] 준비 완료 — V키로 음성 명령 가능");
        Destroy(gameObject);
    }

    private void TryLoadVoiceRig(AI_Movement aiMovement, ServingMat mat)
    {
        // Resources 폴더에서 로드
        var prefab = Resources.Load<GameObject>("Prefabs/AI/AiVoiceRig");
        if (prefab != null)
        {
            GameObject instance = Instantiate(prefab);
            instance.name = "AiVoiceRig (Maps)";

            // 음성 프리팹은 STT/TTS 전용으로 유지하고, MAPS에서만 VLA/FSM/NavMesh
            // 컴포넌트를 런타임 조립한다. 이 방식으로 VoiceSandbox의 음성 검증 구성을
            // 바꾸지 않으면서 Maps 씬에 현재 ServeMode 평가 코어를 이식한다.
            AiVoiceRig voiceRig = instance.GetComponent<AiVoiceRig>();
            VlaInferenceClient client = GetOrAdd<VlaInferenceClient>(instance);
            VlaInferenceFSMInstructionBridge fsmBridge =
                GetOrAdd<VlaInferenceFSMInstructionBridge>(instance);
            TeleopEvalHallNavMeshAssist navMeshAssist =
                GetOrAdd<TeleopEvalHallNavMeshAssist>(instance);
            QwenVoiceTaskPlanner taskPlanner =
                GetOrAdd<QwenVoiceTaskPlanner>(instance);
            QwenVlmFsmClient visualVlm =
                GetOrAdd<QwenVlmFsmClient>(instance);
            // Maps는 플레이 화면이라 디버그 오버레이(판정/단계/카운터 회색 박스)가 방해된다 —
            // ServeMode 데모용 인스펙터 토글은 그대로 두고 Maps 인스턴스에서만 꺼둔다(사용자 요청, 2026-08-20).
            SetPrivateField(visualVlm, "_showOverlay", false);
            TeleopEvalVlmFsmDriver vlmFsmDriver =
                GetOrAdd<TeleopEvalVlmFsmDriver>(instance);
            vlmFsmDriver.Configure(
                fsmBridge,
                client,
                visualVlm,
                aiMovement != null ? aiMovement.AimCamera : null,
                navMeshAssist);
            MapsVlaServeCoordinator coordinator =
                GetOrAdd<MapsVlaServeCoordinator>(instance);
            voiceRig.AttachTaskPlanner(taskPlanner);
            coordinator.Configure(
                aiMovement,
                mat,
                voiceRig,
                client,
                fsmBridge,
                navMeshAssist,
                vlmFsmDriver);

            Debug.Log(
                "[MapsVoiceServeBootstrap] STT + text VLM planner + X-VLA-FSM + " +
                "visual VLM + 홀 NavMesh 보조기 부착 완료");
            return;
        }

        Debug.LogError("[MapsVoiceServeBootstrap] AiVoiceRig 프리팹을 찾을 수 없습니다. " +
                       "Assets/Resources/Prefabs/AI/ 폴더에 있는지 확인하세요.");
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    /// <summary>다른 팀원 소유 컴포넌트의 private 필드를 무수정으로 조정하기 위한 리플렉션 헬퍼.</summary>
    private static void SetPrivateField(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        field?.SetValue(target, value);
    }
}
