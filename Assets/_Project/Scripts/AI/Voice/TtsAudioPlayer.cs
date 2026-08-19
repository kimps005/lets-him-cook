using System.Collections.Generic;
using UI;
using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// TTS 오디오 재생기. 문장 단위 청크를 큐에 쌓아 순서대로 끊김 없이 재생한다.
    /// 볼륨은 설정창의 <see cref="AudioVolumes"/>(AI 음성 슬라이더 × 마스터, 음소거)를
    /// 매번 반영한다. 2D 재생(spatialBlend=0) — 프리팹 이식성을 위해 캐릭터 앵커에
    /// 의존하지 않는다 (팀 결정).
    /// </summary>
    public class TtsAudioPlayer : MonoBehaviour
    {
        private readonly Queue<AudioClip> _clipQueue = new Queue<AudioClip>();
        private AudioSource _source;
        private bool _currentClipIsStreamed; // 스트리밍 청크로 만든 임시 클립은 재생 후 파괴한다

        /// <summary>재생 중이거나 대기 클립이 남아 있으면 true.</summary>
        public bool IsSpeaking
        {
            get { return (_source != null && _source.isPlaying) || _clipQueue.Count > 0; }
        }

        /// <summary>
        /// 서버 TTS 스트림 청크가 지금 재생 중이면 true. 맞장구·필러(에셋 클립)와 구분되므로
        /// "진짜 응답이 나오기 시작했다"의 판정에 쓴다 (VoiceServeBridge 발차 연출).
        /// </summary>
        public bool IsStreamedClipPlaying
        {
            get { return _source != null && _source.isPlaying && _currentClipIsStreamed; }
        }

        private void Awake()
        {
            // 프리팹 YAML을 단순하게 유지하려고 AudioSource는 런타임에 보장한다
            _source = GetComponent<AudioSource>();
            if (_source == null)
            {
                _source = gameObject.AddComponent<AudioSource>();
            }
            _source.playOnAwake = false;
            _source.spatialBlend = 0f; // 2D 재생

            // 방어: 카메라 없는 샌드박스 씬에는 AudioListener(귀)가 없어 재생이
            // 들리지 않는다. 씬 어디에도 리스너가 없을 때만 이 오브젝트에 단다 —
            // 본편 씬(카메라에 리스너 존재)에서는 중복 부착하지 않는다.
            if (Object.FindFirstObjectByType<AudioListener>() == null)
            {
                gameObject.AddComponent<AudioListener>();
            }
        }

        /// <summary>TTS 청크(raw 샘플)를 재생 큐에 넣는다. TtsStreamClient.OnAudioChunk용.</summary>
        public void EnqueueSamples(float[] samples, int sampleRate)
        {
            if (samples == null || samples.Length == 0 || sampleRate <= 0)
            {
                return;
            }
            AudioClip clip = AudioClip.Create("TtsChunk", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            _clipQueue.Enqueue(clip);
        }

        /// <summary>사전 렌더링 클립(폴백 wav 등)을 재생 큐에 넣는다.</summary>
        public void EnqueueClip(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }
            _clipQueue.Enqueue(clip);
        }

        private void Update()
        {
            // 설정 변경 즉시 반영 (PlayerPrefs는 메모리 캐시라 매 프레임 읽어도 무해)
            _source.volume = AudioVolumes.Muted ? 0f : AudioVolumes.Voice * AudioVolumes.Master;

            if (_source.isPlaying || _clipQueue.Count == 0)
            {
                return;
            }

            // 직전 스트리밍 클립 정리 — 오브젝트 풀링 규칙(3-3)의 예외:
            // 클립 길이가 매번 달라 재사용 불가하므로 재생 완료 시점 파괴가 최선이다
            if (_currentClipIsStreamed && _source.clip != null)
            {
                Destroy(_source.clip);
            }

            AudioClip next = _clipQueue.Dequeue();
            // 에셋 클립(폴백 wav)은 파괴하면 안 되므로 이름으로 구분한다
            _currentClipIsStreamed = next.name == "TtsChunk";
            _source.clip = next;
            _source.Play();
        }
    }
}
