using System;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// Push-to-Talk 마이크 녹음기 (ai_prd.md §4.9 첫 구간).
    /// 키를 누르는 동안 기본 마이크로 16kHz mono 녹음하고, 떼는 순간
    /// <see cref="OnClipCaptured"/>로 float 샘플을 넘긴다. 씬 오브젝트 참조 없음.
    /// </summary>
    public class MicCaptureSource : MonoBehaviour
    {
        [Header("Push-to-Talk")]
        [SerializeField] private KeyCode _pushToTalkKey = KeyCode.V;

        [Header("녹음 규격 (§4.9: 16kHz mono)")]
        [SerializeField] private int _sampleRate = 16000;
        [SerializeField] private int _maxRecordSeconds = 15;

        /// <summary>녹음 종료 시 (샘플, 샘플레이트) 전달. 메인 스레드에서 호출된다.</summary>
        public event Action<float[], int> OnClipCaptured;

        public bool IsRecording { get; private set; }

        private AudioClip _recordingClip;

        private void Update()
        {
            // 마이크 장치가 하나도 없으면 조용히 무시 (에디터·서버 빌드 방어)
            if (Microphone.devices.Length == 0)
            {
                return;
            }

            if (Input.GetKeyDown(_pushToTalkKey) && !IsRecording)
            {
                BeginRecording();
            }

            if (IsRecording)
            {
                bool released = Input.GetKeyUp(_pushToTalkKey);
                bool overrun = Microphone.GetPosition(null) >= _sampleRate * _maxRecordSeconds - 1;
                if (released || overrun)
                {
                    EndRecording();
                }
            }
        }

        private void OnDisable()
        {
            // 비활성화 중 녹음이 걸려 있으면 장치를 반납한다 (캡처 이벤트는 발화하지 않음)
            if (IsRecording)
            {
                Microphone.End(null);
                IsRecording = false;
            }
        }

        private void BeginRecording()
        {
            // loop=false: 최대 길이 도달 시 위치가 멈추므로 overrun 검사로 마감된다
            _recordingClip = Microphone.Start(null, false, _maxRecordSeconds, _sampleRate);
            if (_recordingClip == null)
            {
                Debug.LogWarning("[MicCaptureSource] 마이크 시작 실패 — 장치 점유 여부를 확인하세요.");
                return;
            }
            IsRecording = true;
        }

        private void EndRecording()
        {
            int recordedSamples = Microphone.GetPosition(null);
            Microphone.End(null);
            IsRecording = false;

            // 방어: 키를 스치듯 눌러 유효 샘플이 없으면 폐기
            if (_recordingClip == null || recordedSamples <= 0)
            {
                return;
            }

            float[] samples = new float[recordedSamples];
            _recordingClip.GetData(samples, 0);
            Destroy(_recordingClip);
            _recordingClip = null;

            OnClipCaptured?.Invoke(samples, _sampleRate);
        }
    }
}
