using System.Collections.Generic;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 캐릭터 교체 — 플레이어와 AI 직원(코너의 AI rig)의 겉모습을 맞바꾼다.
    /// 실전 배치가 "AI 직원이 서빙"이므로, 데이터를 수집하는 플레이어의 몸은 AI 직원 모습이어야
    /// 그림자·3인칭 화면이 실전과 같아진다. 플레이어가 쓰던 요리사 스킨은 AI rig가 입어
    /// 주방 요리사 NPC(ServeModeCookNpc)의 몸이 된다.
    ///
    /// 구조 사실 (조사로 확인):
    /// - 두 rig는 동일한 공유 스켈레톤(Hips_jnt/...)을 갖는 복제 관계다.
    /// - AI rig의 겉모습은 CH_Waitress(별도 팩) — 플레이어 rig에는 이 스킨이 없다.
    /// - AI rig 안에는 SC_Character_* 스킨 세트가 비활성으로 전부 들어 있다.
    /// 따라서: AI 쪽은 같은 이름 스킨을 켜기만 하면 되고, 플레이어 쪽은 CH_Waitress 오브젝트를
    /// 이식한 뒤 SkinnedMeshRenderer의 뼈 참조를 플레이어 스켈레톤으로(이름 매칭) 재바인딩한다.
    /// </summary>
    public class ServeModeCharacterSwap : MonoBehaviour
    {
        [Header("명시적 역할 바인딩")]
        [SerializeField] private AI_Movement _configuredCookRig;
        [SerializeField] private AI_Movement _configuredTeleopWorkerRig;

        /// <summary>스킨 교체에서 요리사 외형을 받을 명시적 CookRig다.</summary>
        public AI_Movement ConfiguredCookRig => _configuredCookRig;

        /// <summary>스킨을 빼앗지 않고 보존해야 하는 명시적 TeleopWorkerRig다.</summary>
        public AI_Movement ConfiguredTeleopWorkerRig => _configuredTeleopWorkerRig;

        /// <summary>
        /// 스킨 교체에 참여하는 두 AI 역할을 명시적으로 연결한다.
        /// CookRig만 기존 플레이어의 요리사 스킨을 받고, TeleopWorkerRig는 변경하지 않는다.
        /// </summary>
        public void ConfigureRoles(AI_Movement cookRig, AI_Movement teleopWorkerRig)
        {
            _configuredCookRig = cookRig;
            _configuredTeleopWorkerRig = teleopWorkerRig;
        }

        private void Start()
        {
            var player = Object.FindFirstObjectByType<Player_Movement>();
            if (!TryResolveRoleRigs(out AI_Movement cookRig, out AI_Movement teleopWorkerRig) ||
                player == null)
            {
                Debug.LogWarning(
                    "[ServeModeCharacterSwap] 플레이어 또는 고유한 역할 rig를 확인하지 못해 교체를 건너뜁니다.",
                    this);
                return;
            }

            GameObject playerSkin = FindActiveSkinRoot(player.transform);
            GameObject aiSkin = FindActiveSkinRoot(cookRig.transform);
            if (playerSkin == null || aiSkin == null)
            {
                Debug.LogWarning($"[ServeModeCharacterSwap] 활성 스킨을 찾지 못했습니다 " +
                                 $"(플레이어: {playerSkin != null}, CookRig: {aiSkin != null}).", this);
                return;
            }

            // 요리사 NPC 쪽: AI rig 안의 동일 이름 스킨(플레이어가 입던 것)을 찾는다 — 없으면 중단
            GameObject aiCookSkin = FindSkinByName(cookRig.transform, playerSkin.name);
            if (aiCookSkin == null)
            {
                Debug.LogWarning(
                    $"[ServeModeCharacterSwap] CookRig에서 {playerSkin.name} 스킨을 찾지 못해 교체를 건너뜁니다.",
                    this);
                return;
            }

            // 1) 플레이어: AI의 스킨(CH_Waitress)을 이식 + 뼈 재바인딩 (맵은 이식 '전'의 플레이어 rig 기준으로 생성)
            TransplantSkin(aiSkin, playerSkin, player.transform);

            // 2) 겉모습 토글: 플레이어 기존 스킨 끄기, AI rig에 요리사 스킨 켜기
            playerSkin.SetActive(false);
            aiCookSkin.SetActive(true);

            // 3) 1인칭 몸 숨김 갱신: Player_BodyVisibility는 Awake에서 렌더러를 캐싱하므로
            //    이식된 새 렌더러를 반영하려면 컴포넌트를 새로 붙여 캐시를 다시 만들게 한다 (코드 무수정)
            var visibility = player.GetComponentInChildren<Player_BodyVisibility>();
            if (visibility != null)
            {
                GameObject host = visibility.gameObject;
                Destroy(visibility);
                host.AddComponent<Player_BodyVisibility>();
            }

            Debug.Log(
                $"[ServeModeCharacterSwap] 교체 완료 — 플레이어: {aiSkin.name}(CookRig에서 이식), " +
                $"요리사 NPC: {aiCookSkin.name}, TeleopWorkerRig 보존: {teleopWorkerRig.name}");
        }

        /// <summary>
        /// 명시 역할을 우선 사용한다. 기존 AI가 정확히 하나인 씬만 같은 rig를 local legacy 폴백으로
        /// 허용하고, AI가 둘 이상이면 임의의 첫 객체를 선택하지 않는다.
        /// </summary>
        private bool TryResolveRoleRigs(
            out AI_Movement cookRig,
            out AI_Movement teleopWorkerRig)
        {
            cookRig = _configuredCookRig;
            teleopWorkerRig = _configuredTeleopWorkerRig;

            if (cookRig != null || teleopWorkerRig != null)
            {
                if (cookRig == null || teleopWorkerRig == null)
                {
                    Debug.LogError(
                        "[ServeModeCharacterSwap] CookRig와 TeleopWorkerRig를 모두 명시해야 합니다.",
                        this);
                    return false;
                }

                if (cookRig == teleopWorkerRig)
                {
                    Debug.LogWarning(
                        "[ServeModeCharacterSwap] 단일 AI legacy 스킨 교체를 사용합니다. 녹화 역할 검증은 이를 허용하지 않습니다.",
                        this);
                }
                return true;
            }

            AI_Movement[] rigs = Object.FindObjectsByType<AI_Movement>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (rigs.Length != 1)
            {
                if (rigs.Length > 1)
                {
                    Debug.LogError(
                        "[ServeModeCharacterSwap] AI가 둘 이상이므로 ConfigureRoles로 역할을 명시해야 합니다.",
                        this);
                }
                return false;
            }

            cookRig = rigs[0];
            teleopWorkerRig = rigs[0];
            Debug.LogWarning(
                "[ServeModeCharacterSwap] 명시 역할이 없어 단일 AI legacy 스킨 교체를 사용합니다.",
                this);
            return true;
        }

        /// <summary>
        /// 스킨 오브젝트를 다른 rig로 옮기고, 스킨 메시의 뼈 참조를 새 rig의 동일 이름 뼈로 재바인딩한다.
        /// 두 rig의 스켈레톤이 동일 구조(복제)일 때만 안전하다.
        /// </summary>
        private static void TransplantSkin(GameObject skinObject, GameObject referenceSkin, Transform newRig)
        {
            // 새 rig의 모든 트랜스폼을 이름으로 색인한다 (이식 전에 만들어야 스킨 자신이 섞이지 않는다)
            var boneMap = new Dictionary<string, Transform>();
            foreach (Transform bone in newRig.GetComponentsInChildren<Transform>(true))
            {
                if (!boneMap.ContainsKey(bone.name))
                {
                    boneMap[bone.name] = bone;
                }
            }

            // 기존 스킨과 같은 부모·로컬 자세로 옮긴다 (rig 내 스킨 배치 규약 유지)
            Transform reference = referenceSkin.transform;
            skinObject.transform.SetParent(reference.parent, false);
            skinObject.transform.localPosition = reference.localPosition;
            skinObject.transform.localRotation = reference.localRotation;
            skinObject.transform.localScale = reference.localScale;

            // 뼈 재바인딩: 옛 rig의 뼈 → 새 rig의 같은 이름 뼈
            foreach (SkinnedMeshRenderer renderer in skinObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Transform[] bones = renderer.bones;
                var rebound = new Transform[bones.Length];
                int missing = 0;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] != null && boneMap.TryGetValue(bones[i].name, out Transform newBone))
                    {
                        rebound[i] = newBone;
                    }
                    else
                    {
                        rebound[i] = bones[i];
                        missing++;
                    }
                }
                renderer.bones = rebound;

                if (renderer.rootBone != null && boneMap.TryGetValue(renderer.rootBone.name, out Transform newRoot))
                {
                    renderer.rootBone = newRoot;
                }
                if (missing > 0)
                {
                    Debug.LogWarning($"[ServeModeCharacterSwap] {renderer.name}: 뼈 {missing}개를 새 rig에서 찾지 못했습니다 (이름 불일치).");
                }
            }

            skinObject.SetActive(true);
        }

        /// <summary>rig 아래에서 켜져 있는 스킨 메시의 최상위 컨테이너(rig 루트 직계 자식)를 찾는다.</summary>
        private static GameObject FindActiveSkinRoot(Transform rig)
        {
            foreach (SkinnedMeshRenderer renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                // 렌더러에서 rig 루트 직계 자식까지 거슬러 올라간다 — 그 오브젝트가 스킨 컨테이너다
                Transform current = renderer.transform;
                while (current.parent != null && current.parent != rig)
                {
                    current = current.parent;
                }
                if (current.parent == rig)
                {
                    return current.gameObject;
                }
            }
            return null;
        }

        /// <summary>rig 아래에서 (비활성 포함) 이름이 일치하는 스킨 오브젝트를 찾는다.</summary>
        private static GameObject FindSkinByName(Transform rig, string skinName)
        {
            foreach (SkinnedMeshRenderer renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Transform current = renderer.transform;
                while (current.parent != null && current.parent != rig)
                {
                    current = current.parent;
                }
                if (current.parent == rig && current.gameObject.name == skinName)
                {
                    return current.gameObject;
                }
            }
            return null;
        }
    }
}
