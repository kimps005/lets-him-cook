using System.Collections.Generic;
using UnityEngine;

namespace Scripts.UI
{
    /// <summary>
    /// 아이템의 3D 모습을 임시 카메라로 촬영해 인벤토리 아이콘(Texture2D)을 만들어 주는 정적 유틸리티.
    /// 아이템별로 최초 1회만 렌더링하고 이후에는 캐시를 반환하므로, 매 프레임 호출해도 비용은 O(1) 조회다.
    /// (Built-in 렌더 파이프라인의 Camera.Render() 수동 호출을 전제로 한다.)
    /// </summary>
    public static class ItemIconGenerator
    {
        /// <summary>아이콘 텍스처의 한 변 픽셀 크기.</summary>
        private const int ICON_SIZE = 128;

        /// <summary>씬 오브젝트와 겹치지 않도록 촬영 스튜디오를 배치할 위치.</summary>
        private static readonly Vector3 STUDIO_POSITION = new Vector3(0f, -1000f, 0f);

        private static readonly Dictionary<GameObject, Texture2D> _iconCache =
            new Dictionary<GameObject, Texture2D>();

        /// <summary>
        /// 아이템의 아이콘을 반환한다. 캐시에 없으면 즉석에서 촬영해 캐싱한다. 실패 시 null.
        /// </summary>
        public static Texture2D GetIcon(PickupableItem item)
        {
            return item == null ? null : GetIcon(item.gameObject);
        }

        /// <summary>
        /// 임의의 게임 오브젝트(프리팹 에셋 포함)의 아이콘을 반환한다.
        /// 캐시에 없으면 즉석에서 촬영해 캐싱한다. 실패 시 null.
        /// </summary>
        public static Texture2D GetIcon(GameObject source)
        {
            return GetIcon(source, new Vector3(1f, 1f, -1f)); // 기본 쿼터뷰
        }

        /// <summary>
        /// 촬영 방향(피사체 → 카메라)을 지정하는 오버로드 — 펫 상점 카드처럼 정면 뷰가 필요할 때 쓴다.
        /// 캐시는 오브젝트당 1장이므로, 같은 오브젝트를 서로 다른 방향으로 요청하지 않는 것이 전제다.
        /// </summary>
        public static Texture2D GetIcon(GameObject source, Vector3 viewDirection)
        {
            if (source == null)
            {
                return null;
            }

            Texture2D cachedIcon;
            if (_iconCache.TryGetValue(source, out cachedIcon))
            {
                return cachedIcon;
            }

            Texture2D icon = RenderIcon(source, viewDirection);
            _iconCache[source] = icon;
            return icon;
        }

        /// <summary>
        /// 대상의 복제본을 화면 밖 스튜디오 위치에 잠시 생성하고,
        /// 투명 배경의 직교 카메라로 쿼터뷰 촬영한 뒤 Texture2D로 변환한다.
        /// </summary>
        private static Texture2D RenderIcon(GameObject source, Vector3 viewDirection)
        {
            // 원본은 손에 들려 있거나 비활성 상태일 수 있으므로, 복제본을 만들어 촬영한다.
            GameObject copy = Object.Instantiate(source, STUDIO_POSITION, Quaternion.identity);
            copy.SetActive(true);
            // 부모(손 뼈대 등)의 스케일 영향을 배제하고 원본의 월드 크기를 유지한다.
            copy.transform.localScale = source.transform.lossyScale;

            // 월드 스페이스 UI(트레이 주문 번호 배지 등)는 아이템의 3D 모습이 아니므로 촬영에서 제외한다.
            // 같은 프레임에 바로 렌더링하므로 지연 파괴(Destroy)가 아닌 즉시 파괴를 쓴다.
            foreach (Canvas canvas in copy.GetComponentsInChildren<Canvas>(true))
            {
                Object.DestroyImmediate(canvas.gameObject);
            }

            Renderer[] renderers = copy.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Object.Destroy(copy);
                return null;
            }

            // 모든 렌더러를 감싸는 월드 바운즈를 계산해 카메라 프레이밍 기준으로 삼는다.
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer itemRenderer in renderers)
            {
                bounds.Encapsulate(itemRenderer.bounds);
            }

            GameObject cameraObject = new GameObject("ItemIconCamera");
            // 프로젝트의 Scripts.Camera 네임스페이스와 이름이 겹치므로 UnityEngine.Camera로 완전 수식한다.
            UnityEngine.Camera iconCamera = cameraObject.AddComponent<UnityEngine.Camera>();
            iconCamera.enabled = false;
            iconCamera.clearFlags = CameraClearFlags.SolidColor;
            iconCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            iconCamera.orthographic = true;

            // 지정 방향(기본 쿼터뷰)에서 아이템 중심을 바라보도록 배치한다.
            float radius = bounds.extents.magnitude;
            viewDirection = viewDirection.normalized;
            iconCamera.transform.position = bounds.center + viewDirection * (radius * 3f + 1f);
            iconCamera.transform.rotation = Quaternion.LookRotation(bounds.center - iconCamera.transform.position);
            iconCamera.nearClipPlane = 0.01f;
            iconCamera.farClipPlane = radius * 10f + 10f;

            // 외접 구 기준(extents.magnitude)은 납작한 아이템이 작게 찍히므로,
            // 바운즈의 8개 코너를 카메라 공간에 투영해 실제로 보이는 크기에 꼭 맞게 프레이밍한다.
            iconCamera.orthographicSize = CalculateTightOrthoSize(bounds, iconCamera.transform);

            RenderTexture renderTexture = RenderTexture.GetTemporary(
                ICON_SIZE, ICON_SIZE, 16, RenderTextureFormat.ARGB32);
            iconCamera.targetTexture = renderTexture;

            // 씬의 시간대(저녁의 어두운 태양광/주변광)와 무관하게 아이콘 색이 항상 같도록,
            // 촬영하는 동안만 씬 라이트를 전부 끄고 고정 스튜디오 조명·주변광으로 교체한다.
            // Render()는 동기 호출이라 이 교체는 게임 화면에 전혀 보이지 않는다.
            List<Light> disabledLights = new List<Light>();
            foreach (Light sceneLight in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (sceneLight.enabled)
                {
                    sceneLight.enabled = false;
                    disabledLights.Add(sceneLight);
                }
            }

            GameObject lightObject = new GameObject("ItemIconLight");
            Light studioLight = lightObject.AddComponent<Light>();
            studioLight.type = LightType.Directional;
            studioLight.color = Color.white;
            studioLight.intensity = 1f;
            studioLight.shadows = LightShadows.None;
            // 조명은 카메라 쪽에서 비춘다(헤드라이트) — 촬영 방향이 어느 쪽이든 보이는 면이
            // 그늘지지 않는다. 입체감을 위해 약간 위·옆으로 튼다.
            lightObject.transform.rotation =
                Quaternion.LookRotation(-viewDirection) * Quaternion.Euler(20f, -15f, 0f);

            // 주변광은 세기뿐 아니라 "색"도 시간대(낮/저녁)에 따라 달라진다 — 세기만 고정하면
            // 같은 아이템이라도 집은 시점에 따라 아이콘 색조가 달라지므로, 촬영 동안은
            // 모드를 Flat 고정색으로 교체해 언제 찍어도 같은 색이 나오게 한다.
            float previousAmbientIntensity = RenderSettings.ambientIntensity;
            UnityEngine.Rendering.AmbientMode previousAmbientMode = RenderSettings.ambientMode;
            Color previousAmbientLight = RenderSettings.ambientLight;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.55f);

            iconCamera.Render();

            // 촬영 직후 조명 상태를 원상복구한다 — 지연 파괴(Destroy)를 쓰면 이 프레임의
            // 본 화면 렌더링에 스튜디오 조명이 새어 들어가므로 즉시 파괴한다.
            RenderSettings.ambientIntensity = previousAmbientIntensity;
            RenderSettings.ambientMode = previousAmbientMode;
            RenderSettings.ambientLight = previousAmbientLight;
            foreach (Light disabledLight in disabledLights)
            {
                if (disabledLight != null)
                {
                    disabledLight.enabled = true;
                }
            }
            Object.DestroyImmediate(lightObject);

            // RenderTexture의 픽셀을 CPU 측 Texture2D로 복사한다(ReadPixels는 활성 RT 기준으로 동작).
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = renderTexture;
            Texture2D icon = new Texture2D(ICON_SIZE, ICON_SIZE, TextureFormat.RGBA32, false);
            icon.ReadPixels(new Rect(0f, 0f, ICON_SIZE, ICON_SIZE), 0, 0);
            icon.Apply();
            RenderTexture.active = previousActive;

            // 촬영에 사용한 임시 자원을 모두 정리한다.
            // Destroy는 프레임 끝까지 지연되므로, 같은 프레임에 다음 아이템을 촬영할 때
            // 이전 복제본이 함께 찍히지 않도록 먼저 즉시 비활성화한다.
            copy.SetActive(false);
            iconCamera.targetTexture = null;
            RenderTexture.ReleaseTemporary(renderTexture);
            Object.Destroy(cameraObject);
            Object.Destroy(copy);

            return icon;
        }

        /// <summary>
        /// 바운즈의 8개 코너를 카메라 공간으로 변환해, 아이콘(1:1 화면)에 아이템이
        /// 꼭 맞게 담기는 직교 카메라 사이즈(세로 절반 크기)를 계산한다. 여백 5%를 더한다.
        /// </summary>
        private static float CalculateTightOrthoSize(Bounds bounds, Transform cameraTransform)
        {
            Vector3 extents = bounds.extents;
            float maxHalfExtent = 0f;

            for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
            {
                // 비트 플래그로 8개 코너(±x, ±y, ±z 조합)를 순회한다.
                Vector3 cornerOffset = new Vector3(
                    (cornerIndex & 1) == 0 ? -extents.x : extents.x,
                    (cornerIndex & 2) == 0 ? -extents.y : extents.y,
                    (cornerIndex & 4) == 0 ? -extents.z : extents.z);

                Vector3 cameraSpaceOffset = cameraTransform.InverseTransformVector(cornerOffset);
                maxHalfExtent = Mathf.Max(
                    maxHalfExtent, Mathf.Abs(cameraSpaceOffset.x), Mathf.Abs(cameraSpaceOffset.y));
            }

            return maxHalfExtent * 1.05f;
        }
    }
}
