using UnityEngine;

namespace AI.Voice
{
    /// <summary>
    /// 폴백 대사 재생기 (prompts_dainyeyo.md 4단계 ADR-3).
    /// 서버 무응답·가드레일 차단 시 사전 렌더링 wav를 재생해 침묵을 메운다.
    /// 클립은 Supertonic F2로 미리 합성한 에셋(Assets/_Project/Audio/AiVoiceFallback)을
    /// 프리팹 인스펙터에서 배정한다.
    /// </summary>
    public class VoiceFallbackPlayer : MonoBehaviour
    {
        [Header("폴백 클립 (사전 렌더링 wav)")]
        [Tooltip("지연 은폐용 필러 대사 (예: 잠시만 기다려 주세요)")]
        [SerializeField] private AudioClip[] _fillerClips;
        [Tooltip("오류 안내 대사 — 비어 있으면 필러로 대체")]
        [SerializeField] private AudioClip[] _errorClips;
        [Tooltip("즉답 맞장구 — 발화 직후 재생해 응답 대기를 체감 0초로 만든다")]
        [SerializeField] private AudioClip[] _ackClips;

        private TtsAudioPlayer _player;
        private int _fillerCursor;
        private int _errorCursor;
        private int _ackCursor;

        private void Awake()
        {
            _player = GetComponent<TtsAudioPlayer>();
            if (_player == null)
            {
                Debug.LogError("[VoiceFallbackPlayer] 같은 오브젝트에 TtsAudioPlayer가 필요합니다.");
            }
        }

        /// <summary>지연 은폐용 필러 대사 재생.</summary>
        public void PlayFiller()
        {
            PlayNext(_fillerClips, ref _fillerCursor);
        }

        /// <summary>발화 직후 즉답 맞장구 재생 — 진짜 응답은 큐 뒤에 이어 붙는다.</summary>
        public void PlayAck()
        {
            PlayNext(_ackClips, ref _ackCursor);
        }

        /// <summary>오류 안내 대사 재생. 배정된 클립이 없으면 필러로 대체한다.</summary>
        public void PlayError()
        {
            if (_errorClips == null || _errorClips.Length == 0)
            {
                PlayFiller();
                return;
            }
            PlayNext(_errorClips, ref _errorCursor);
        }

        private void PlayNext(AudioClip[] clips, ref int cursor)
        {
            // 방어: 미배정 상태면 조용히 무시 (사운드는 필수 기능이 아니다)
            if (_player == null || clips == null || clips.Length == 0)
            {
                return;
            }
            // 라운드로빈 — 같은 대사 반복 재생을 피한다 (Random 불필요)
            AudioClip clip = clips[cursor % clips.Length];
            cursor++;
            _player.EnqueueClip(clip);
        }
    }
}
