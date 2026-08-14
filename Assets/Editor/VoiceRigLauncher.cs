using System.Reflection;
using AI.Voice;
using Scripts.ServeMode.Demo;
using UnityEditor;
using UnityEngine;

namespace Editor
{
    /// <summary>
    /// 음성 리그(AiVoiceRig 프리팹)를 ServeMode 씬에 **플레이 중 런타임 부착**한다 —
    /// 씬 파일을 수정하지 않는 <see cref="DemoServeLauncher"/>의 관례를 그대로 따른다
    /// (팀 규칙 6-5의 씬 동시 작업 충돌을 원천 회피).
    ///
    /// 데모 배관(DemoServeDirector)이 아직 없으면 AssembleDirector를 재사용해 기본 모드로
    /// 조립까지 하되, StartDemo(F9 무한 감시 루프)는 켜지 않는다 — 서빙 사이클의 발차
    /// 주도권은 음성 브리지(<see cref="VoiceServeBridge"/> → RunOneCycle)에 있다.
    /// V2 스모크 등 다른 조립 모드로 테스트하려면 해당 메뉴로 먼저 조립한 뒤 이 메뉴를
    /// 실행하면 기존 디렉터를 그대로 재사용한다.
    /// </summary>
    public static class VoiceRigLauncher
    {
        private const string MENU = "Tools/데모 서빙/음성 리그 부착 (배관 없으면 조립)";
        private const string PREFAB_PATH = "Assets/_Project/Prefabs/AI/AiVoiceRig.prefab";

        [MenuItem(MENU, priority = 20)]
        private static void AttachVoiceRig()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[VoiceRigLauncher] 플레이 모드에서 실행하십시오.");
                return;
            }

            // ① 데모 배관 확보 — 이미 조립돼 있으면 그대로 재사용, 없으면 기본 모드 조립
            DemoServeDirector director = Object.FindFirstObjectByType<DemoServeDirector>();
            if (director == null)
            {
                director = AssembleWithoutStart();
                if (director == null)
                {
                    return; // 실패 사유는 AssembleDirector가 이미 콘솔에 남겼다
                }
            }
            if (director.IsDemoRunning)
            {
                Debug.LogWarning("[VoiceRigLauncher] F9 데모 루프가 돌고 있습니다 — " +
                                 "음성 발차와 겹치므로 '정지' 후 사용을 권합니다.");
            }

            // ② 초기 배치 — 조립 직후 리그는 주방 구석(NavMesh 베이크 볼륨 밖)에 서 있어
            // 경로 탐색이 실패한다 (2026-08-14 실측: "배선대 접근 실패"). 메시 크기는 유지하고
            // 대기 위치만 메시 안(배선대 앞, 배치 시작 규약과 동일 지점)으로 **부착 시 1회** 정렬한다.
            // 이후 음성 명령은 EnsureReady(alignRigToStart:false)라 현 위치에서 걸어간다.
            if (!director.EnsureReady())
            {
                return; // 실패 사유는 EnsureReady가 이미 콘솔에 남겼다
            }
            Debug.Log("[VoiceRigLauncher] 초기 배치 완료 — 직원이 배선대 앞에서 대기합니다.");

            // ③ 음성 리그 부착 — 중복 부착 방지
            if (Object.FindFirstObjectByType<AiVoiceRig>() != null)
            {
                Debug.Log("[VoiceRigLauncher] AiVoiceRig가 이미 씬에 있습니다 — 부착 생략.");
                return;
            }
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            if (prefab == null)
            {
                Debug.LogError($"[VoiceRigLauncher] 프리팹을 찾지 못했습니다: {PREFAB_PATH}");
                return;
            }
            Object.Instantiate(prefab).name = "AiVoiceRig (Voice)";
            Debug.Log("[VoiceRigLauncher] 음성 리그 부착 완료 — V키를 누르고 명령하십시오.");
        }

        /// <summary>
        /// DemoServeLauncher.AssembleDirector 재사용 — private이므로 리플렉션으로 호출한다
        /// (DemoServeLauncher가 TeleopEvalLauncher.Assemble을 부르는 관례와 동일).
        /// 리플렉션은 시그니처 변경을 컴파일러가 못 잡으므로 인자 개수를 사전 검증한다.
        /// </summary>
        private static DemoServeDirector AssembleWithoutStart()
        {
            MethodInfo assemble = typeof(DemoServeLauncher).GetMethod(
                "AssembleDirector", BindingFlags.NonPublic | BindingFlags.Static);
            if (assemble == null || assemble.GetParameters().Length != 3)
            {
                Debug.LogError("[VoiceRigLauncher] DemoServeLauncher.AssembleDirector를 찾지 못했거나 " +
                               "시그니처가 바뀌었습니다(기대: v2Oracle, v2Vlm, out runner) — 호출 규약을 맞추십시오.");
                return null;
            }
            object[] args = { false, false, null };
            return (DemoServeDirector)assemble.Invoke(null, args);
        }
    }
}
