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

            // 수동 Render()도 카메라별 onPreCull을 발화시키므로 관측 전용 배지 확대(B안)가 그대로 반영된다
            camera.targetTexture = _renderTexture;
            camera.Render();
            RenderTexture.active = _renderTexture;
            _readbackTexture.ReadPixels(new Rect(0f, 0f, _width, _height), 0, 0);

            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;

            return _readbackTexture.EncodeToJPG(quality);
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
