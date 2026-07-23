using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// 서빙 모드 전용 플레이어 조작 단순화 — 데이터 수집에 불필요한 동작을 끈다:
    /// 댄스(G)·대쉬(Shift 달리기)·점프(Space)를 비활성화하고 스태미너 UI를 숨긴다.
    /// 기존 코드 무수정 원칙: 본편 Player_Movement의 직렬화 필드만 리플렉션으로 바꾼다
    /// (필드는 매 프레임 다시 읽히므로 시작 시 1회 주입으로 충분하다).
    /// </summary>
    public class ServeModePlayerTweaks : MonoBehaviour
    {
        private void Start()
        {
            Player_Movement movement = Object.FindFirstObjectByType<Player_Movement>();
            if (movement == null)
            {
                Debug.LogWarning("[ServeModePlayerTweaks] Player_Movement를 찾지 못해 조작 조정을 건너뜁니다.", this);
            }
            else
            {
                try
                {
                    // 댄스 제거: 키를 None으로 — Input.GetKeyDown(KeyCode.None)은 항상 false
                    ServeModeReflection.SetField(movement, "_danceKey", KeyCode.None);

                    // 달리기(대쉬) 제거: 대쉬 발동 조건(Input.GetKey(_dashKey))이 성립하지 않게 된다
                    ServeModeReflection.SetField(movement, "_dashKey", KeyCode.None);

                    // 점프 제거: 점프 높이 0 → 수직 속도 sqrt(0)=0이라 뛰어오르지 않는다.
                    // 점프 시도가 스태미너를 깎지 않도록 비용도 0으로 맞춘다 (게이지 항상 가득 유지)
                    ServeModeReflection.SetField(movement, "_jumpHeight", 0f);
                    ServeModeReflection.SetField(movement, "_jumpStaminaCost", 0f);

                    Debug.Log("[ServeModePlayerTweaks] 댄스/달리기/점프 비활성화 완료");
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"[ServeModePlayerTweaks] 조작 조정 실패 (본편 코드 구조 변경 가능성): {e.Message}", this);
                }
            }

            // 스태미너를 쓸 일이 없어졌으므로 게이지 UI도 숨긴다 (본편 오브젝트는 파괴하지 않고 비활성화만)
            Scripts.UI.Stamina_UI staminaUi = Object.FindFirstObjectByType<Scripts.UI.Stamina_UI>();
            if (staminaUi != null)
            {
                staminaUi.gameObject.SetActive(false);
            }
        }
    }
}
