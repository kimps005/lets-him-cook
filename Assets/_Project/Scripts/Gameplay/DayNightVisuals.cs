using System.Collections.Generic;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// TimeManager의 시각에 맞춰 하늘과 조명을 연출한다.
    /// - 태양: 디렉셔널 라이트를 시간에 따라 회전/감쇠 (프로시저럴 스카이박스의 태양 디스크가 자동 연동)
    /// - 달: 마감(밤)에 태양 반대편 하늘에 발광 구체로 표시
    /// - 조명: 어두워지면 매장 천장 조명과 거리 가로등("street lamp" 프랍 자동 탐색)을 켠다
    /// 낮→밤 전환은 블렌드 값을 초 단위로 보간해 부드럽게 진행된다.
    /// </summary>
    public class DayNightVisuals : MonoBehaviour
    {
        // 조명 연출용 일출/일몰 시각 — 영업일(08~18시) 동안 태양 고도가 자연스럽게 변하는 기준
        private const float SUNRISE_HOUR = 6f;
        private const float SUNSET_HOUR = 18f;

        [Header("태양 (디렉셔널 라이트)")]
        [Tooltip("비워두면 씬의 디렉셔널 라이트를 자동 탐색한다")]
        [SerializeField] private Light _sunLight;
        [SerializeField] private float _maxSunElevation = 60f;
        [SerializeField] private float _dayIntensity = 1.0f;
        [SerializeField] private Color _dayColor = new Color(1f, 0.96f, 0.88f);

        [Header("밤 (달빛)")]
        [SerializeField] private float _nightIntensity = 0.22f;
        [SerializeField] private Color _nightColor = new Color(0.55f, 0.65f, 0.9f);
        [SerializeField] private float _moonElevation = 50f;
        [SerializeField] private float _nightAmbient = 0.3f;

        [Tooltip("낮↔밤 전환에 걸리는 시간(초)")]
        [SerializeField] private float _transitionSeconds = 2.5f;

        [Tooltip("태양 고도가 이 값(도) 아래로 내려가면(해질녘) 매장/가로등을 미리 켠다")]
        [SerializeField] private float _lightsOnSunElevation = 15f;

        [Header("매장 조명 (어두워지면 점등)")]
        [Tooltip("매장 천장 포인트 라이트를 생성할 위치들")]
        [SerializeField] private Vector3[] _shopLightPositions;
        [SerializeField] private Color _shopLightColor = new Color(1f, 0.92f, 0.78f);
        [SerializeField] private float _shopLightIntensity = 1.3f;
        [SerializeField] private float _shopLightRange = 11f;

        [Header("가로등 (어두워지면 점등)")]
        [Tooltip("이 접두사로 시작하는 프랍의 꼭대기에 라이트를 붙인다")]
        [SerializeField] private string _streetLampNamePrefix = "street lamp";
        [SerializeField] private Color _lampColor = new Color(1f, 0.85f, 0.6f);
        [SerializeField] private float _lampIntensity = 1.2f;
        [SerializeField] private float _lampRange = 12f;

        private readonly List<Light> _nightLights = new List<Light>(); // 매장 조명 + 가로등 (어두우면 켠다)
        private Transform _moon;
        private float _initialSunYaw;
        private float _nightBlend;        // 0=낮, 1=밤
        private float _currentSunElevation; // 시간 기반 태양 고도(도) — 해질녘 조명 점등 판정용
        private bool _nightLightsOn;

        private void Start()
        {
            // 태양 라이트 자동 탐색 (디렉셔널 1개 전제)
            if (_sunLight == null)
            {
                foreach (Light sceneLight in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (sceneLight.type == LightType.Directional)
                    {
                        _sunLight = sceneLight;
                        break;
                    }
                }
            }

            if (_sunLight == null)
            {
                Debug.LogWarning("[DayNightVisuals] 디렉셔널 라이트가 없어 비활성화합니다.", this);
                enabled = false;
                return;
            }

            _initialSunYaw = _sunLight.transform.eulerAngles.y;
            CreateMoon();
            CreateShopLights();
            CreateStreetLampLights();
            SetNightLights(false);

            // 기상(새 아침) 시점에는 암전 중이므로 보간 없이 즉시 아침 하늘로 전환한다
            // — 집에서 나오는 순간 이미 해가 떠 있게 하기 위함
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted += SnapToMorning;
            }
        }

        private void OnDestroy()
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.DayStarted -= SnapToMorning;
            }
        }

        /// <summary>밤 블렌드를 즉시 해제한다 — 취침 암전 동안 호출되어 기상 직후 아침이 보인다.</summary>
        private void SnapToMorning()
        {
            _nightBlend = 0f;
        }

        private void Update()
        {
            if (TimeManager.Instance == null)
            {
                return;
            }

            // 마감(밤)으로/에서 부드럽게 전환
            float targetBlend = TimeManager.Instance.Phase == DayPhase.Closed ? 1f : 0f;
            _nightBlend = Mathf.MoveTowards(_nightBlend, targetBlend, Time.deltaTime / _transitionSeconds);

            ApplySun(TimeManager.Instance.CurrentHour);
            ApplyMoon();

            // 점등 조건: 밤이거나, 아직 낮이라도 해질녘(태양 고도가 기준 이하)이면 미리 켠다
            bool shouldBeOn = _nightBlend > 0.5f || _currentSunElevation < _lightsOnSunElevation;
            if (shouldBeOn != _nightLightsOn)
            {
                SetNightLights(shouldBeOn);
            }
        }

        /// <summary>시간 기반 태양 상태와 밤(달빛) 상태를 블렌드해 디렉셔널 라이트에 적용한다.</summary>
        private void ApplySun(float hour)
        {
            // 낮: 일출~일몰 사이를 사인 곡선으로 오르내리는 태양 고도
            float dayProgress = Mathf.Clamp01((hour - SUNRISE_HOUR) / (SUNSET_HOUR - SUNRISE_HOUR));
            float dayElevation = Mathf.Sin(dayProgress * Mathf.PI) * _maxSunElevation;
            _currentSunElevation = dayElevation; // 해질녘 조명 점등 판정에 사용
            Quaternion dayRotation = Quaternion.Euler(Mathf.Max(dayElevation, 4f), _initialSunYaw, 0f);

            // 일몰 부근에서는 색이 붉어지고 강도가 줄어드는 보정
            float duskFactor = Mathf.Clamp01(dayElevation / 20f); // 고도 20° 이하부터 노을
            Color dayColorNow = Color.Lerp(new Color(1f, 0.62f, 0.4f), _dayColor, duskFactor);
            float dayIntensityNow = Mathf.Lerp(0.45f, _dayIntensity, duskFactor);

            // 밤: 태양 반대편(달 방향)에서 내려오는 어두운 푸른 달빛
            Quaternion nightRotation = Quaternion.Euler(_moonElevation, _initialSunYaw + 180f, 0f);

            _sunLight.transform.rotation = Quaternion.Slerp(dayRotation, nightRotation, _nightBlend);
            _sunLight.intensity = Mathf.Lerp(dayIntensityNow, _nightIntensity, _nightBlend);
            _sunLight.color = Color.Lerp(dayColorNow, _nightColor, _nightBlend);

            float dayAmbient = Mathf.Lerp(0.8f, 1f, duskFactor); // 해질녘에는 주변광도 살짝 낮춰 실내 조명이 티가 나게
            RenderSettings.ambientIntensity = Mathf.Lerp(dayAmbient, _nightAmbient, _nightBlend);
        }

        /// <summary>달 구체를 라이트(달빛) 방향의 반대편 하늘에 배치한다. 밤에만 보인다.</summary>
        private void ApplyMoon()
        {
            if (_moon == null)
            {
                return;
            }

            bool visible = _nightBlend > 0.25f;
            if (_moon.gameObject.activeSelf != visible)
            {
                _moon.gameObject.SetActive(visible);
            }

            if (visible)
            {
                Quaternion moonRotation = Quaternion.Euler(_moonElevation, _initialSunYaw + 180f, 0f);
                Vector3 pivot = new Vector3(15f, 0f, 12f); // 매장 상공 기준
                _moon.position = pivot - moonRotation * Vector3.forward * 90f;
            }
        }

        /// <summary>발광 재질의 달 구체를 만든다 (콜라이더 제거 — 시각 전용).</summary>
        private void CreateMoon()
        {
            GameObject moonGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moonGo.name = "Moon";
            Destroy(moonGo.GetComponent<Collider>());
            moonGo.transform.localScale = Vector3.one * 7f;

            var moonMaterial = new Material(Shader.Find("Unlit/Color"));
            moonMaterial.color = new Color(0.95f, 0.95f, 0.85f);
            moonGo.GetComponent<Renderer>().material = moonMaterial;

            _moon = moonGo.transform;
            moonGo.SetActive(false);
        }

        /// <summary>지정 위치들에 매장 천장 포인트 라이트를 만든다.</summary>
        private void CreateShopLights()
        {
            if (_shopLightPositions == null)
            {
                return;
            }

            var parent = new GameObject("ShopLights").transform;
            parent.SetParent(transform, false);
            foreach (Vector3 position in _shopLightPositions)
            {
                _nightLights.Add(CreatePointLight(parent, position, _shopLightColor, _shopLightIntensity, _shopLightRange));
            }
        }

        /// <summary>이름 접두사로 가로등 프랍을 찾아 꼭대기에 포인트 라이트를 만든다.</summary>
        private void CreateStreetLampLights()
        {
            var visited = new HashSet<Transform>();
            foreach (Renderer lampRenderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!lampRenderer.gameObject.name.StartsWith(_streetLampNamePrefix))
                {
                    continue;
                }

                // 프리팹 래퍼/자식 중복을 루트 기준으로 걸러 램프 하나당 라이트 하나만 만든다
                Transform lampRoot = lampRenderer.transform;
                while (lampRoot.parent != null && lampRoot.parent.name.StartsWith(_streetLampNamePrefix))
                {
                    lampRoot = lampRoot.parent;
                }
                if (!visited.Add(lampRoot))
                {
                    continue;
                }

                Vector3 top = lampRenderer.bounds.center;
                top.y = lampRenderer.bounds.max.y - 0.3f;
                _nightLights.Add(CreatePointLight(lampRoot, top, _lampColor, _lampIntensity, _lampRange));
            }
            Debug.Log($"[DayNightVisuals] 가로등 라이트 {visited.Count}개 생성");
        }

        private static Light CreatePointLight(Transform parent, Vector3 worldPosition, Color color, float intensity, float range)
        {
            var lightGo = new GameObject("NightLight");
            lightGo.transform.SetParent(parent, true);
            lightGo.transform.position = worldPosition;

            Light pointLight = lightGo.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = color;
            pointLight.intensity = intensity;
            pointLight.range = range;
            pointLight.shadows = LightShadows.None; // 다수 포인트 라이트의 부하 억제
            return pointLight;
        }

        private void SetNightLights(bool on)
        {
            _nightLightsOn = on;
            foreach (Light nightLight in _nightLights)
            {
                if (nightLight != null)
                {
                    nightLight.enabled = on;
                }
            }
        }
    }
}
