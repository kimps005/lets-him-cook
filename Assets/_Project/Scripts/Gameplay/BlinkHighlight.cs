using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 대상 오브젝트를 에미션(자체 발광) 펄스로 깜빡이게 하는 공용 강조 컴포넌트.
    /// "지금 여기를 보라"는 신호가 필요한 곳이 여럿(마감 후 키오스크, 튜토리얼 대상 설비)이라
    /// 한 곳에 모아 재사용한다 — Player_PickupHighlighter의 재질 인스턴스 규약과 동일하다.
    ///
    /// 규약: 공유 머티리얼을 절대 건드리지 않는다. Renderer.materials 접근으로 렌더러 전용
    /// 인스턴스를 만들어 에미션을 켜고, 제거될 때 원본 공유 머티리얼로 되돌린 뒤 인스턴스를 파기한다
    /// (머티리얼 인스턴스는 GC 대상이 아니라 명시적 Destroy가 없으면 누수된다).
    /// </summary>
    [DisallowMultipleComponent]
    public class BlinkHighlight : MonoBehaviour
    {
        private static readonly int EMISSION_COLOR_ID = Shader.PropertyToID("_EmissionColor");

        private const float PULSE_SPEED = 2.4f;   // 초당 밝기 왕복 횟수에 비례
        private const float MIN_INTENSITY = 0f;   // 완전히 꺼졌다 켜져야 "깜빡"으로 읽힌다
        private const float MAX_INTENSITY = 1.1f;

        private Color _color = new Color(1f, 0.85f, 0.25f);

        private Renderer[] _renderers;
        private Material[][] _originalSharedMaterials;
        private readonly List<Material> _instancedMaterials = new List<Material>();

        /// <summary>
        /// 대상에 깜빡임을 건다. 이미 걸려 있으면 색만 갱신하고 중복 생성하지 않는다.
        /// 렌더러가 하나도 없는 대상은 강조할 수 없으므로 null을 반환한다.
        /// </summary>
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

        /// <summary>대상의 깜빡임을 걷어내고 원래 재질로 되돌린다. 걸려 있지 않으면 아무 일도 하지 않는다.</summary>
        public static void Remove(GameObject target)
        {
            if (target == null)
            {
                return;
            }

            BlinkHighlight blink = target.GetComponent<BlinkHighlight>();
            if (blink != null)
            {
                Destroy(blink); // 복원은 OnDestroy가 맡는다
            }
        }

        private void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _originalSharedMaterials = new Material[_renderers.Length][];

            for (int i = 0; i < _renderers.Length; i++)
            {
                _originalSharedMaterials[i] = _renderers[i].sharedMaterials;

                foreach (Material instanced in _renderers[i].materials)
                {
                    instanced.EnableKeyword("_EMISSION"); // 머티리얼에 에미션이 꺼져 있어도 강제로 켠다
                    _instancedMaterials.Add(instanced);
                }
            }
        }

        private void Update()
        {
            // 삼각파 펄스 — 사인보다 켜짐/꺼짐 구간이 뚜렷해 "깜빡임"으로 잘 읽힌다
            float t = Mathf.PingPong(Time.time * PULSE_SPEED, 1f);
            Color emission = _color * Mathf.Lerp(MIN_INTENSITY, MAX_INTENSITY, t);

            foreach (Material instanced in _instancedMaterials)
            {
                if (instanced != null)
                {
                    instanced.SetColor(EMISSION_COLOR_ID, emission);
                }
            }
        }

        private void OnDestroy()
        {
            if (_renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    // 대상이 먼저 파괴됐을 수 있으므로 생존 여부를 확인한다
                    if (_renderers[i] != null && _originalSharedMaterials[i] != null)
                    {
                        _renderers[i].sharedMaterials = _originalSharedMaterials[i];
                    }
                }
            }

            foreach (Material instanced in _instancedMaterials)
            {
                if (instanced != null)
                {
                    Destroy(instanced);
                }
            }
            _instancedMaterials.Clear();
        }
    }
}
