using UnityEngine;

namespace Scripts.VLA
{
    /// <summary>
    /// 관측 카메라 프레임을 지정 해상도 JPG로 캡처하는 공용 헬퍼 —
    /// 텔레옵 레코더(FR-1)와 추론 클라이언트(FR-5)가 동일 캡처 경로를 공유해
    /// 학습·추론 관측을 픽셀 단위로 일치시킨다 (vla_spec.md §1.1).
    /// RT·텍스처 버퍼는 재사용한다 (틱마다 생성 금지 — 성능 규칙).
    /// </summary>
    public class ObservationFrameCapture : System.IDisposable
    {
        private readonly int _width;
        private readonly int _height;
        private RenderTexture _renderTexture;
        private Texture2D _readbackTexture;

        public ObservationFrameCapture(int width, int height)
        {
            _width = width;
            _height = height;
        }

        /// <summary>카메라를 지정 해상도로 렌더링해 JPG 바이트를 반환한다.</summary>
        public byte[] CaptureJpg(UnityEngine.Camera camera, int quality)
        {
            if (_renderTexture == null)
            {
                _renderTexture = new RenderTexture(_width, _height, 24);
                _readbackTexture = new Texture2D(_width, _height, TextureFormat.RGB24, false);
            }

            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;

            // 관측 규격을 **캡처 직전에 직접 적용**한다 (2026-08-07).
            //
            // 종전에는 "수동 Render()도 카메라별 onPreCull을 발화시키므로 배지 확대가 반영된다"는
            // 전제였으나, 실측 프레임에서 그렇지 않았다: 저장된 관측 이미지의 손님 배지가
            // ① 게이지 링이 보이고(관측 모드는 스케일 0으로 감춰야 함) ② 크기가 ×1이며
            // ③ 빌보드가 카메라를 향하지 않아 비스듬했다. 그 결과 VLM은 "배지가 안 보인다"고
            // 판정했고(확정률 26%→0.6%), VLA에게도 학습 때(네모 배지)와 다른 그림이 들어갔다.
            //
            // 원인이 콜백 미발화든 카메라 게이트든 다른 카메라의 사후 원복이든, **직전에 명시적으로
            // 세팅하면 셋 다 무력화된다.** 렌더 순서에 의존하지 않는 것이 이 수정의 핵심이다.
            // 본편 코드는 수정하지 않고 private 메서드를 리플렉션으로 호출한다(프로젝트 관례).
            ApplyObservationBadgeSpec(camera);

            camera.targetTexture = _renderTexture;
            camera.Render();
            RenderTexture.active = _renderTexture;
            _readbackTexture.ReadPixels(new Rect(0f, 0f, _width, _height), 0, 0);

            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;

            // 사람 화면용 원복 (2026-08-11) — 캡처가 끝났으니 배지를 일반 규격(게이지 링·×1·
            // 메인 카메라 빌보드)으로 되돌린다.
            //
            // 이것이 없으면 위에서 강제한 관측 규격(네모·×2)이 그 프레임의 메인 렌더에 그대로
            // 찍혀, 플레이 화면의 배지가 캡처 주기(VLA 10Hz)마다 **깜빡인다**(촬영 시 관찰).
            // 메인 카메라의 onPreCull이 되돌려줄 것이라 기대할 수 없다 — 콜백 발화가 신뢰
            // 불가하다는 것이 애초에 위 강제 적용을 넣은 이유였다(2026-08-07). 같은 원리로
            // 원복도 콜백에 기대지 않고 여기서 확정적으로 한다.
            //
            // 픽셀 리드백(ReadPixels)이 이미 끝난 뒤라 AI 입력에는 아무 영향이 없다.
            RestorePlayerBadgeSpec();

            return _readbackTexture.EncodeToJPG(quality);
        }

        /// <summary>
        /// 배지를 메인 카메라 기준 일반 규격으로 되돌린다. `OrientToCamera`는 카메라의 관측
        /// 등록 여부에 따라 규격을 고르므로, 관측 미등록인 메인 카메라를 넘기면 일반 규격이
        /// 적용된다 — 별도의 원복 API 없이 같은 메서드를 재사용한다.
        /// </summary>
        private static void RestorePlayerBadgeSpec()
        {
            // MainCamera 태그에만 기대지 않는다 — 서빙 모드는 카메라를 스왑하므로 태그된
            // 메인 카메라가 없을 수 있고, 그러면 원복이 통째로 무동작이 되어 깜빡임이 남는다.
            // 폴백: 활성화된 Game 카메라 중 관측 카메라가 아닌 첫 번째 = 사람이 보는 화면.
            UnityEngine.Camera target = UnityEngine.Camera.main;
            if (target == null ||
                AI.Teleop.ObservationCameraRegistry.IsObservation(target))
            {
                target = null;
                UnityEngine.Camera[] all = UnityEngine.Camera.allCameras;   // 활성 카메라만 온다
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].cameraType == CameraType.Game &&
                        !AI.Teleop.ObservationCameraRegistry.IsObservation(all[i]))
                    {
                        target = all[i];
                        break;
                    }
                }
            }

            if (target == null)
            {
                return;   // 사람용 카메라가 아예 없으면(헤드리스 등) 되돌릴 화면도 없다
            }
            ApplyObservationBadgeSpec(target);
        }

        /// <summary>
        /// 씬의 모든 손님 번호표를 이 카메라 기준 관측 규격(배지·숫자 확대, 게이지 링 숨김,
        /// 빌보드 정면 회전)으로 맞춘다. `CustomerStatusUI.OrientToCamera`가 하는 일과 동일하며,
        /// onPreCull 발화에 기대지 않고 캡처 직전에 확정적으로 호출하는 것이 차이다.
        ///
        /// 리플렉션 캐시: 타입·메서드는 1회만 찾는다. 손님은 사이클마다 생성·소멸하므로
        /// 인스턴스 목록은 캐시하지 않는다(파괴된 참조를 붙들면 MissingReference로 죽는다).
        /// 손님 수가 3명 수준이라 캡처당 탐색 비용은 무시할 만하다.
        /// </summary>
        private static void ApplyObservationBadgeSpec(UnityEngine.Camera camera)
        {
            if (!TryResolveOrientMethod(out System.Type uiType, out System.Reflection.MethodInfo orient))
            {
                return;   // 타입을 못 찾으면 종전 동작(onPreCull에 의존)으로 둔다
            }

            _orientArgs1[0] = camera;   // 반드시 첫 호출 전에 채운다
            Object[] uis = Object.FindObjectsByType(uiType, FindObjectsSortMode.None);
            for (int i = 0; i < uis.Length; i++)
            {
                try
                {
                    orient.Invoke(uis[i], _orientArgs1);
                }
                catch (System.Exception exception)
                {
                    // 한 손님의 UI가 파괴 중이어도 캡처 자체는 계속되어야 한다.
                    Debug.LogWarning("[ObservationFrameCapture] 배지 관측 규격 적용 실패: " + exception.Message);
                }
            }
        }

        private static System.Type _cachedUiType;
        private static System.Reflection.MethodInfo _cachedOrientMethod;
        private static bool _orientLookupDone;
        private static readonly object[] _orientArgs1 = new object[1];

        private static bool TryResolveOrientMethod(
            out System.Type uiType,
            out System.Reflection.MethodInfo orient)
        {
            if (!_orientLookupDone)
            {
                _orientLookupDone = true;
                _cachedUiType = System.Type.GetType("Gameplay.CustomerStatusUI, Assembly-CSharp");
                if (_cachedUiType != null)
                {
                    _cachedOrientMethod = _cachedUiType.GetMethod(
                        "OrientToCamera",
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.NonPublic);
                }
                if (_cachedOrientMethod == null)
                {
                    Debug.LogWarning(
                        "[ObservationFrameCapture] CustomerStatusUI.OrientToCamera를 찾지 못했습니다 — " +
                        "관측 배지 규격을 강제할 수 없습니다(시그니처가 바뀌었는지 확인).");
                }
            }

            uiType = _cachedUiType;
            orient = _cachedOrientMethod;
            return uiType != null && orient != null;
        }

        public void Dispose()
        {
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Object.Destroy(_renderTexture);
                _renderTexture = null;
            }
            if (_readbackTexture != null)
            {
                Object.Destroy(_readbackTexture);
                _readbackTexture = null;
            }
        }
    }
}
