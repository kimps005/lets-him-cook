using System.Collections.Generic;
using UnityEngine;

namespace Scripts
{
    /// <summary>
    /// 지금 F키로 집게 될 아이템(줍기 후보)을 발광(에미션) 펄스로 강조하는 스크립트.
    /// Player_ItemPickup이 매 프레임 갱신하는 줍기 후보를 구독해, 후보가 바뀌면
    /// 이전 아이템의 재질을 원상 복구하고 새 후보에 발광 재질 인스턴스를 적용한다.
    /// </summary>
    [RequireComponent(typeof(Player_ItemPickup))]
    public class Player_PickupHighlighter : MonoBehaviour
    {
        [Header("강조 발광 설정")]
        [SerializeField] private Color _glowColor = new Color(1f, 0.85f, 0.2f); // 노란빛
        [SerializeField] private float _glowMinIntensity = 0.15f;
        [SerializeField] private float _glowMaxIntensity = 0.6f;
        [SerializeField] private float _pulseSpeed = 3f;

        private static readonly int EMISSION_COLOR_ID = Shader.PropertyToID("_EmissionColor");

        private Player_ItemPickup _itemPickup;
        private PickupableItem _highlighted;
        private Renderer[] _highlightedRenderers;
        private Material[][] _originalSharedMaterials;
        private readonly List<Material> _instancedMaterials = new List<Material>();

        private void Awake()
        {
            _itemPickup = GetComponent<Player_ItemPickup>();
        }

        // Player_ItemPickup의 Update에서 갱신된 후보를 같은 프레임에 반영하기 위해 LateUpdate 사용
        private void LateUpdate()
        {
            PickupableItem candidate = _itemPickup.CurrentPickupCandidate;
            if (candidate != _highlighted)
            {
                ClearHighlight();
                ApplyHighlight(candidate);
            }

            UpdatePulse();
        }

        private void OnDisable()
        {
            ClearHighlight();
        }

        /// <summary>
        /// 후보 아이템의 모든 렌더러에 재질 인스턴스를 만들어 에미션을 켠다.
        /// 원본 공유 재질 배열은 복원을 위해 캐싱한다.
        /// </summary>
        private void ApplyHighlight(PickupableItem item)
        {
            if (item == null)
            {
                return;
            }

            _highlighted = item;
            _highlightedRenderers = item.GetComponentsInChildren<Renderer>();
            _originalSharedMaterials = new Material[_highlightedRenderers.Length][];

            for (int i = 0; i < _highlightedRenderers.Length; i++)
            {
                _originalSharedMaterials[i] = _highlightedRenderers[i].sharedMaterials;

                // .materials 접근 시 렌더러 전용 인스턴스가 생성되어 다른 아이템의 공유 재질에 영향을 주지 않는다
                foreach (Material instanced in _highlightedRenderers[i].materials)
                {
                    instanced.EnableKeyword("_EMISSION");
                    _instancedMaterials.Add(instanced);
                }
            }
        }

        /// <summary>발광 세기를 사인 펄스로 오르내려 "빛나는" 느낌을 준다.</summary>
        private void UpdatePulse()
        {
            if (_highlighted == null)
            {
                return;
            }

            float t = Mathf.PingPong(Time.time * _pulseSpeed, 1f);
            Color emission = _glowColor * Mathf.Lerp(_glowMinIntensity, _glowMaxIntensity, t);

            foreach (Material instanced in _instancedMaterials)
            {
                if (instanced != null)
                {
                    instanced.SetColor(EMISSION_COLOR_ID, emission);
                }
            }
        }

        /// <summary>강조 중인 아이템의 재질을 원본 공유 재질로 되돌리고 인스턴스를 파기한다.</summary>
        private void ClearHighlight()
        {
            if (_highlightedRenderers != null)
            {
                for (int i = 0; i < _highlightedRenderers.Length; i++)
                {
                    // 아이템이 파괴되었을 수 있으므로 렌더러 생존 여부를 확인한다
                    if (_highlightedRenderers[i] != null && _originalSharedMaterials[i] != null)
                    {
                        _highlightedRenderers[i].sharedMaterials = _originalSharedMaterials[i];
                    }
                }
            }

            // 재질 인스턴스는 GC 대상이 아니므로 명시적으로 파기해 메모리 누수를 막는다
            foreach (Material instanced in _instancedMaterials)
            {
                if (instanced != null)
                {
                    Destroy(instanced);
                }
            }

            _instancedMaterials.Clear();
            _highlighted = null;
            _highlightedRenderers = null;
            _originalSharedMaterials = null;
        }
    }
}
