using System.Collections;
using System.IO;
using Gameplay;
using UnityEngine;

namespace Scripts.ServeMode
{
    /// <summary>
    /// AI 학습용 데이터셋 수집기 — 플레이어가 직접 플레이하는 동안 뒤에서 자동으로
    /// 일정 간격마다 화면을 PNG로 저장한다.
    /// - 메인 카메라를 복제한 "캡처 전용 카메라"가 RenderTexture에 그리므로,
    ///   Screen Space - Overlay UI(운영자 버튼·인벤토리 등)는 캡처에 찍히지 않고
    ///   플레이어 화면에는 UI가 그대로 보인다 (UI를 끌 필요 없음).
    /// - 월드 스페이스 요소(트레이/손님 번호표, 모니터)는 씬 안의 사물이므로 그대로 찍힌다.
    /// 시작/종료는 Canvas_Operator의 수집 버튼이 호출한다.
    /// </summary>
    public class DatasetCapture : MonoBehaviour
    {
        [Header("캡처 설정")]
        [Tooltip("저장 해상도 가로 — 데이터셋 전체에서 규격이 일정해야 한다")]
        [SerializeField] private int _width = 1280;

        [Tooltip("저장 해상도 세로")]
        [SerializeField] private int _height = 720;

        [Tooltip("캡처 간격(초) — 0.2면 초당 5장. ReadPixels가 비싸므로 매 프레임 캡처는 금지")]
        [SerializeField] private float _interval = 0.2f;

        [Tooltip("저장 폴더 이름 — 프로젝트 폴더 바깥(persistentDataPath) 하위에 생성된다")]
        [SerializeField] private string _outputFolderName = "ServeModeDataset";

        /// <summary>수집 진행 중 여부 — 운영자 UI 표시용.</summary>
        public bool IsCapturing { get; private set; }

        // 메인 카메라를 복제한 캡처 전용 카메라 (평소 비활성)
        // 'Camera'만 쓰면 프로젝트의 Scripts.Camera 네임스페이스와 충돌하므로 풀네임 사용 (프로젝트 규약)
        private UnityEngine.Camera _captureCamera;
        private RenderTexture _renderTexture;
        private Texture2D _readbackTexture;
        private Coroutine _captureLoop;
        private string _sessionDirectory;
        private int _frameIndex;

        /// <summary>수집을 시작한다 — '수집 시작' 버튼이 호출. 세션마다 새 폴더를 만든다.</summary>
        public void BeginCapture()
        {
            if (IsCapturing)
            {
                return;
            }

            // 캡처 전용 카메라·버퍼는 첫 시작 시 1회만 생성해 재사용한다 (오브젝트 풀링과 같은 취지)
            if (_captureCamera == null && !TryCreateCaptureResources())
            {
                return;
            }

            // 세션 폴더: ServeModeDataset/session_001, session_002, ... 순번으로 생성
            _sessionDirectory = CreateSessionDirectory();
            _frameIndex = 0;
            IsCapturing = true;
            _captureLoop = StartCoroutine(CaptureLoop());
            Debug.Log($"[DatasetCapture] 수집 시작 → {_sessionDirectory}");
        }

        /// <summary>수집을 종료한다 — '수집 종료' 버튼이 호출.</summary>
        public void EndCapture()
        {
            if (!IsCapturing)
            {
                return;
            }

            IsCapturing = false;
            if (_captureLoop != null)
            {
                StopCoroutine(_captureLoop);
                _captureLoop = null;
            }
            Debug.Log($"[DatasetCapture] 수집 종료 — 총 {_frameIndex}장 저장");
        }

        private void OnDestroy()
        {
            if (_renderTexture != null)
            {
                _renderTexture.Release();
            }
        }

        /// <summary>일정 간격으로 프레임을 저장하는 루프. 렌더링이 끝난 프레임 끝에서 읽는다.</summary>
        private IEnumerator CaptureLoop()
        {
            var waitInterval = new WaitForSeconds(_interval);
            var waitFrameEnd = new WaitForEndOfFrame();

            while (IsCapturing)
            {
                yield return waitInterval;
                yield return waitFrameEnd;
                SaveFrame();
            }
        }

        /// <summary>캡처 카메라로 1프레임을 찍어 PNG + 상태 로그(JSON)로 저장한다.</summary>
        private void SaveFrame()
        {
            // 메인 카메라 시점을 그대로 복사 — 플레이어가 보는 것과 동일한 시점 보장
            UnityEngine.Camera main = UnityEngine.Camera.main;
            if (main == null)
            {
                return;
            }
            _captureCamera.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
            _captureCamera.fieldOfView = main.fieldOfView;

            // 화면 대신 RenderTexture로 렌더 → CPU로 읽기 → PNG 저장
            _captureCamera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _renderTexture;
            _readbackTexture.ReadPixels(new Rect(0, 0, _width, _height), 0, 0);
            _readbackTexture.Apply();
            RenderTexture.active = previous;

            string baseName = $"frame_{_frameIndex:D6}";
            File.WriteAllBytes(Path.Combine(_sessionDirectory, baseName + ".png"), _readbackTexture.EncodeToPNG());
            File.WriteAllText(Path.Combine(_sessionDirectory, baseName + ".json"), BuildStateLogJson());
            _frameIndex++;
        }

        /// <summary>
        /// 프레임과 동기화된 상태 로그(정답 라벨)를 만든다.
        /// TODO(통합 단계): 학습 방식이 정해지면 배선대 트레이 번호, 손님 위치/번호,
        ///                  플레이어 입력 등 필요한 항목을 채운다. 지금은 틀만 기록.
        /// </summary>
        private string BuildStateLogJson()
        {
            string timeText = TimeManager.Instance != null
                ? $"{TimeManager.Instance.Day}일차 {TimeManager.Instance.GetClockText()}"
                : "";
            return "{\"frame\":" + _frameIndex + ",\"gameTime\":\"" + timeText + "\"}";
        }

        /// <summary>캡처 전용 카메라와 텍스처 버퍼를 생성한다. 실패 시 false.</summary>
        private bool TryCreateCaptureResources()
        {
            UnityEngine.Camera main = UnityEngine.Camera.main;
            if (main == null)
            {
                Debug.LogWarning("[DatasetCapture] MainCamera 태그의 카메라를 찾지 못했습니다.", this);
                return false;
            }

            // 메인 카메라 설정을 복사한 자식 카메라 — 평소 비활성이라 화면 렌더링에 영향 없음
            var go = new GameObject("Camera_DatasetCapture");
            go.transform.SetParent(transform, false);
            _captureCamera = go.AddComponent<UnityEngine.Camera>();
            _captureCamera.CopyFrom(main);
            _captureCamera.enabled = false;   // Render()를 수동 호출할 때만 그린다

            _renderTexture = new RenderTexture(_width, _height, 24);
            _captureCamera.targetTexture = _renderTexture;
            _readbackTexture = new Texture2D(_width, _height, TextureFormat.RGB24, false);
            return true;
        }

        /// <summary>persistentDataPath 하위에 이번 세션의 저장 폴더를 만든다.</summary>
        private string CreateSessionDirectory()
        {
            string root = Path.Combine(Application.persistentDataPath, _outputFolderName);
            int sessionNumber = 1;
            string path;
            do
            {
                path = Path.Combine(root, $"session_{sessionNumber:D3}");
                sessionNumber++;
            } while (Directory.Exists(path));

            Directory.CreateDirectory(path);
            return path;
        }
    }
}
