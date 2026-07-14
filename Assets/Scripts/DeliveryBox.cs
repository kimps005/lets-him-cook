using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 아침에 가게 앞에 배달되는 택배 상자.
    /// 조준-F로 개봉하면 신청했던 재료가 각 재료통에 자동 입고되고 상자는 사라진다.
    /// (SupplyKiosk가 상자 생성 시 Initialize로 내용물을 주입한다)
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class DeliveryBox : MonoBehaviour
    {
        private const KeyCode INTERACT_KEY = KeyCode.F;
        private const float INTERACT_RANGE = 2.5f;
        private const float AIM_RAY_DISTANCE = 8f;

        private Dictionary<IngredientBin, int> _contents;
        private Player_ItemPickup _itemPickup;
        private UnityEngine.Camera _camera;

        /// <summary>상자에 담긴 재료 내역을 주입한다 (생성 직후 1회).</summary>
        public void Initialize(Dictionary<IngredientBin, int> contents)
        {
            _contents = contents;
        }

        private void Start()
        {
            _itemPickup = FindFirstObjectByType<Player_ItemPickup>();
            _camera = UnityEngine.Camera.main;
        }

        private void Update()
        {
            if (_itemPickup == null || _contents == null || !Input.GetKeyDown(INTERACT_KEY))
            {
                return;
            }

            // 같은 프레임의 F가 이미 "조준한 아이템 줍기"로 소비됐다면 관여하지 않는다 (스테이션 공통 가드)
            if (_itemPickup.CurrentPickupCandidate != null)
            {
                return;
            }

            if (IsPlayerInRange() && IsAimedAt())
            {
                OpenBox();
            }
        }

        /// <summary>개봉: 내용물을 재료통에 입고하고 상자를 정리한다. 통이 가득 차 못 들어간 초과분은 버려진다.</summary>
        private void OpenBox()
        {
            var summary = new StringBuilder();
            foreach (KeyValuePair<IngredientBin, int> entry in _contents)
            {
                if (entry.Key == null)
                {
                    continue; // 방어: 배달 대기 중 재료통이 파괴된 예외 상황
                }

                int added = entry.Key.AddStock(entry.Value);
                summary.Append($"{entry.Key.DisplayName} +{added}  ");
            }

            Debug.Log($"[DeliveryBox] 택배 개봉 — 입고: {summary}");
            Destroy(gameObject);
        }

        /// <summary>화면 중앙 레이가 이 상자에 닿는지 판정한다.</summary>
        private bool IsAimedAt()
        {
            if (_camera == null)
            {
                return false;
            }

            Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, AIM_RAY_DISTANCE, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.IsChildOf(transform);
        }

        /// <summary>플레이어가 상호작용 범위(수평) 안에 있는지 판정한다.</summary>
        private bool IsPlayerInRange()
        {
            Vector3 delta = _itemPickup.transform.position - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= INTERACT_RANGE * INTERACT_RANGE;
        }
    }
}
