using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 씬의 모든 월드 글자(TextMesh)를 깊이 판정하는 셰이더로 교체해,
    /// 라벨이 벽/사람/선반 뒤에 있으면 가려지게 한다.
    /// 내장 폰트 셰이더(GUI/Text Shader)는 ZTest Always라 항상 앞에 그려지는 문제가 있었다.
    /// 실행 순서 300: 라벨을 코드로 만드는 스테이션들(IngredientBin 등, 200)의 Start 이후에 돈다.
    /// 동적 폰트 아틀라스가 재생성되면 교체한 머티리얼의 텍스처를 다시 연결한다.
    /// </summary>
    [DefaultExecutionOrder(300)]
    public class WorldTextOcclusion : MonoBehaviour
    {
        private Shader _occludedShader;

        // 교체한 (텍스트, 머티리얼) 쌍 — 폰트 아틀라스 재생성 시 텍스처 재연결에 사용
        private readonly List<(TextMesh text, Material material)> _converted = new List<(TextMesh, Material)>();

        private void Start()
        {
            _occludedShader = Shader.Find("Custom/WorldTextOccluded");
            if (_occludedShader == null)
            {
                Debug.LogWarning("[WorldTextOcclusion] Custom/WorldTextOccluded 셰이더를 찾지 못해 비활성화합니다.", this);
                enabled = false;
                return;
            }

            foreach (TextMesh textMesh in FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Convert(textMesh);
            }

            Font.textureRebuilt += OnFontTextureRebuilt;
        }

        private void OnDestroy()
        {
            Font.textureRebuilt -= OnFontTextureRebuilt;
        }

        /// <summary>글자 렌더러의 머티리얼을 폰트 텍스처를 유지한 채 깊이 판정 셰이더 사본으로 바꾼다.</summary>
        private void Convert(TextMesh textMesh)
        {
            MeshRenderer meshRenderer = textMesh.GetComponent<MeshRenderer>();
            if (meshRenderer == null || meshRenderer.sharedMaterial == null ||
                meshRenderer.sharedMaterial.shader == _occludedShader)
            {
                return;
            }

            // 폰트 원본 머티리얼(내장 에셋일 수 있음)은 건드리지 않고 사본을 만들어 할당한다
            var occludedMaterial = new Material(_occludedShader)
            {
                mainTexture = meshRenderer.sharedMaterial.mainTexture,
            };
            meshRenderer.material = occludedMaterial;
            _converted.Add((textMesh, occludedMaterial));
        }

        /// <summary>동적 폰트 아틀라스가 재생성되면 사본 머티리얼의 텍스처가 낡으므로 다시 연결한다.</summary>
        private void OnFontTextureRebuilt(Font rebuiltFont)
        {
            foreach ((TextMesh text, Material material) in _converted)
            {
                if (text != null && material != null && text.font == rebuiltFont)
                {
                    material.mainTexture = rebuiltFont.material.mainTexture;
                }
            }
        }
    }
}
