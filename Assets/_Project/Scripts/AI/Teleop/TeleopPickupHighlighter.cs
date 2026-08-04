using System.Collections.Generic;
using Scripts;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>
    /// TeleopWorkerRig의 조준 픽업 후보에 본게임 Player_PickupHighlighter와 같은
    /// 노란 emission pulse를 적용한다. 원본 Player 오브젝트와 본게임 씬은 수정하지 않는다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class TeleopPickupHighlighter : MonoBehaviour
    {
        private static readonly int EMISSION_COLOR_ID =
            Shader.PropertyToID("_EmissionColor");

        private readonly Color _glowColor = new Color(1f, 0.85f, 0.2f);
        private const float GLOW_MIN_INTENSITY = 0.15f;
        private const float GLOW_MAX_INTENSITY = 0.6f;
        private const float PULSE_SPEED = 3f;

        private readonly List<Material> _instancedMaterials =
            new List<Material>();
        private AI_Movement _movement;
        private PickupableItem _highlighted;
        private Renderer[] _highlightedRenderers;
        private Material[][] _originalSharedMaterials;

        public void Begin(AI_Movement movement)
        {
            ClearHighlight();
            _movement = movement;
            enabled = true;
        }

        public void End()
        {
            ClearHighlight();
            _movement = null;
            enabled = false;
        }

        private void LateUpdate()
        {
            if (_movement == null)
            {
                ClearHighlight();
                return;
            }

            _movement.RefreshFirstPersonPickupCandidate();
            PickupableItem candidate =
                _movement.CurrentFirstPersonPickupCandidate;
            if (candidate != _highlighted)
            {
                ClearHighlight();
                ApplyHighlight(candidate);
            }

            UpdatePulse();
        }

        private void ApplyHighlight(PickupableItem item)
        {
            if (item == null)
            {
                return;
            }

            _highlighted = item;
            _highlightedRenderers = item.GetComponentsInChildren<Renderer>();
            _originalSharedMaterials =
                new Material[_highlightedRenderers.Length][];

            for (int index = 0; index < _highlightedRenderers.Length; index++)
            {
                _originalSharedMaterials[index] =
                    _highlightedRenderers[index].sharedMaterials;
                foreach (Material material in
                         _highlightedRenderers[index].materials)
                {
                    material.EnableKeyword("_EMISSION");
                    _instancedMaterials.Add(material);
                }
            }
        }

        private void UpdatePulse()
        {
            if (_highlighted == null)
            {
                return;
            }

            float pulse = Mathf.PingPong(Time.time * PULSE_SPEED, 1f);
            Color emission = _glowColor * Mathf.Lerp(
                GLOW_MIN_INTENSITY,
                GLOW_MAX_INTENSITY,
                pulse);
            foreach (Material material in _instancedMaterials)
            {
                if (material != null)
                {
                    material.SetColor(EMISSION_COLOR_ID, emission);
                }
            }
        }

        private void ClearHighlight()
        {
            if (_highlightedRenderers != null)
            {
                for (int index = 0;
                     index < _highlightedRenderers.Length;
                     index++)
                {
                    if (_highlightedRenderers[index] != null &&
                        _originalSharedMaterials[index] != null)
                    {
                        _highlightedRenderers[index].sharedMaterials =
                            _originalSharedMaterials[index];
                    }
                }
            }

            foreach (Material material in _instancedMaterials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }

            _instancedMaterials.Clear();
            _highlighted = null;
            _highlightedRenderers = null;
            _originalSharedMaterials = null;
        }

        private void OnDisable()
        {
            ClearHighlight();
        }

        private void OnDestroy()
        {
            ClearHighlight();
        }
    }
}
