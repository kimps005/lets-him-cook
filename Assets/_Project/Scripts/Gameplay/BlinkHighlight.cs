using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 대상 오브젝트의 원래 색과 강조색을 왕복시켜 깜빡이게 하는 공용 컴포넌트.
    /// 공유 머티리얼과 셰이더 키워드는 건드리지 않고 MaterialPropertyBlock만 사용한다.
    /// 따라서 지원하지 않는 에미션 셰이더 변형이 마젠타로 깨지는 문제 없이 원래 렌더링을 유지한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class BlinkHighlight : MonoBehaviour
    {
        private static readonly int BASE_COLOR_ID = Shader.PropertyToID("_BaseColor");
        private static readonly int COLOR_ID = Shader.PropertyToID("_Color");

        private const float PULSE_SPEED = 2.4f;
        private const float MIN_BLEND = 0.1f;
        private const float MAX_BLEND = 0.75f;

        private Color _color = new Color(1f, 0.85f, 0.25f);

        /// <summary>렌더러의 한 머티리얼 슬롯과 복원에 필요한 원래 PropertyBlock.</summary>
        private sealed class SlotState
        {
            public Renderer Renderer;
            public int MaterialIndex;
            public int ColorPropertyId;
            public Color BaseColor;
            public MaterialPropertyBlock OriginalBlock;
            public MaterialPropertyBlock WorkingBlock;
        }

        private SlotState[] _slots;

        /// <summary>대상에 깜빡임을 건다. 이미 있으면 색만 바꾸고 같은 컴포넌트를 재사용한다.</summary>
        public static BlinkHighlight Apply(GameObject target, Color color)
        {
            if (target == null)
            {
                return null;
            }

            BlinkHighlight blink = target.GetComponent<BlinkHighlight>();
            if (blink == null)
            {
                blink = target.AddComponent<BlinkHighlight>();
            }
            blink._color = color;
            return blink;
        }

        /// <summary>대상의 깜빡임을 제거하고 기존 PropertyBlock을 복원한다.</summary>
        public static void Remove(GameObject target)
        {
            if (target == null)
            {
                return;
            }

            BlinkHighlight blink = target.GetComponent<BlinkHighlight>();
            if (blink != null)
            {
                Destroy(blink); // 복원은 OnDestroy가 한 경로에서 담당한다
            }
        }

        private void Awake()
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            var slots = new List<SlotState>();

            foreach (Renderer renderer in renderers)
            {
                // 설비/창고를 강조할 때 내부 재료·트레이까지 전부 물들이지 않는다.
                // 구조물만 깜빡이면 창고는 303개 렌더러 대신 선반 6개만 갱신해 프레임 비용도 줄어든다.
                if (renderer.GetComponentInParent<Scripts.PickupableItem>() != null ||
                    renderer.GetComponent<TextMesh>() != null)
                {
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    Material material = materials[materialIndex];
                    if (material == null)
                    {
                        continue;
                    }

                    int propertyId = material.HasProperty(BASE_COLOR_ID)
                        ? BASE_COLOR_ID
                        : material.HasProperty(COLOR_ID) ? COLOR_ID : 0;
                    if (propertyId == 0)
                    {
                        continue;
                    }

                    var originalBlock = new MaterialPropertyBlock();
                    var workingBlock = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(originalBlock, materialIndex);
                    renderer.GetPropertyBlock(workingBlock, materialIndex);

                    slots.Add(new SlotState
                    {
                        Renderer = renderer,
                        MaterialIndex = materialIndex,
                        ColorPropertyId = propertyId,
                        BaseColor = material.GetColor(propertyId),
                        OriginalBlock = originalBlock,
                        WorkingBlock = workingBlock,
                    });
                }
            }

            _slots = slots.ToArray();
        }

        private void Update()
        {
            // Destroy 예약과 프레임 갱신이 겹치거나 초기화 전 상태라면 갱신할 슬롯이 없다.
            if (_slots == null)
            {
                return;
            }

            float t = Mathf.PingPong(Time.time * PULSE_SPEED, 1f);
            float blend = Mathf.Lerp(MIN_BLEND, MAX_BLEND, t);

            foreach (SlotState slot in _slots)
            {
                if (slot.Renderer == null)
                {
                    continue;
                }

                Color highlighted = Color.Lerp(slot.BaseColor, _color, blend);
                highlighted.a = slot.BaseColor.a;
                slot.WorkingBlock.SetColor(slot.ColorPropertyId, highlighted);
                slot.Renderer.SetPropertyBlock(slot.WorkingBlock, slot.MaterialIndex);
            }
        }

        private void OnDestroy()
        {
            if (_slots == null)
            {
                return;
            }

            foreach (SlotState slot in _slots)
            {
                if (slot.Renderer != null)
                {
                    slot.Renderer.SetPropertyBlock(slot.OriginalBlock, slot.MaterialIndex);
                }
            }
            _slots = null;
        }
    }
}
