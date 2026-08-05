using System.Collections;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// 게임 공용 효과음 재생기 (Maps 전용, 씬에 1개).
    /// 클립 앞부분만 쓰는 트리밍은 파일을 자르지 않고 재생을 지정 시간에 끊는 방식이라 원본이 보존된다.
    /// 씬 어디서든 정적 메서드로 호출하며, 인스턴스가 없는 씬(ServeMode 등)에서는 조용히 무시된다.
    /// </summary>
    public class GameSfx : MonoBehaviour
    {
        private static GameSfx _instance;

        [Tooltip("손님 결제(돈 들어옴) 효과음 — 전체 재생")]
        [SerializeField] private AudioClip _paymentClip;

        [Tooltip("쥐 등장 효과음")]
        [SerializeField] private AudioClip _ratAppearClip;

        [Tooltip("쥐 등장음을 앞에서부터 몇 초만 재생할지")]
        [SerializeField] private float _ratAppearSeconds = 4f;

        [Tooltip("쥐 사망(대걸레 명중) 효과음 — 전체 재생")]
        [SerializeField] private AudioClip _ratDeathClip;

        [Tooltip("대걸레 스윙(휙) 효과음")]
        [SerializeField] private AudioClip _mopSwingClip;

        [Tooltip("스윙음을 앞에서부터 몇 초만 재생할지")]
        [SerializeField] private float _mopSwingSeconds = 0.5f;

        private AudioSource _oneShotSource; // 끝까지 재생하는 소리 (결제음)
        private AudioSource _trimmedSource; // 앞부분만 재생하고 끊는 소리 전용 (쥐 등장음)
        private AudioSource _swingSource;   // 스윙음 전용 — 연타해도 쥐 등장음을 끊지 않는다
        private AudioSource _ratHitSource;  // 쥐 타격 찍찍 전용 — 새로 맞으면 이전 재생을 끊고 처음부터
        private AudioSource _hurtSource;    // 먹튀범 타격 비명 전용 — 새로 맞으면 이전 재생을 끊는다
        private Coroutine _trimStopRoutine;
        private Coroutine _swingStopRoutine;

        // 먹튀범 타격 비명 — 씬 재배선 없이 쓰도록 Resources에서 로드한다 (맞을 때마다 랜덤 선택)
        private AudioClip[] _dineDashHurtClips;

        private void Awake()
        {
            _instance = this;
            _oneShotSource = gameObject.AddComponent<AudioSource>();
            _oneShotSource.playOnAwake = false;
            _oneShotSource.spatialBlend = 0f; // 주방에서 등지고 있어도 들리도록 2D 재생
            _trimmedSource = gameObject.AddComponent<AudioSource>();
            _trimmedSource.playOnAwake = false;
            _trimmedSource.spatialBlend = 0f;
            _swingSource = gameObject.AddComponent<AudioSource>();
            _swingSource.playOnAwake = false;
            _swingSource.spatialBlend = 0f;
            _ratHitSource = gameObject.AddComponent<AudioSource>();
            _ratHitSource.playOnAwake = false;
            _ratHitSource.spatialBlend = 0f;
            _hurtSource = gameObject.AddComponent<AudioSource>();
            _hurtSource.playOnAwake = false;
            _hurtSource.spatialBlend = 0f;

            _dineDashHurtClips = new[]
            {
                Resources.Load<AudioClip>("Audio/DineDashHurtA"),
                Resources.Load<AudioClip>("Audio/DineDashHurtB"),
            };
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>손님 결제음. 재생기가 없는 씬에서는 아무 일도 하지 않는다.</summary>
        public static void PlayPayment()
        {
            if (_instance != null && _instance._paymentClip != null)
            {
                _instance._oneShotSource.PlayOneShot(_instance._paymentClip);
            }
        }

        /// <summary>대걸레 스윙음(휙) — 클립 앞부분만 재생. 연타 시 이전 스윙음을 끊고 새로 시작한다.</summary>
        public static void PlayMopSwing()
        {
            if (_instance == null || _instance._mopSwingClip == null)
            {
                return;
            }
            if (_instance._swingStopRoutine != null)
            {
                _instance.StopCoroutine(_instance._swingStopRoutine);
            }
            _instance._swingSource.Stop();
            _instance._swingSource.clip = _instance._mopSwingClip;
            _instance._swingSource.time = 0f;
            _instance._swingSource.Play();
            _instance._swingStopRoutine = _instance.StartCoroutine(_instance.StopSwingAfter(_instance._mopSwingSeconds));
        }

        private IEnumerator StopSwingAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            _swingSource.Stop();
            _swingStopRoutine = null;
        }

        /// <summary>
        /// 쥐 타격 찍찍 소리. 새로 맞을 때마다 이전 재생을 끊고 처음부터 다시 시작한다.
        /// 등장음이 아직 나오는 중이면 그쪽도 끊는다 (타격음이 우선).
        /// </summary>
        public static void PlayRatDeath()
        {
            if (_instance == null || _instance._ratDeathClip == null)
            {
                return;
            }
            _instance._trimmedSource.Stop();
            _instance._ratHitSource.Stop();
            _instance._ratHitSource.clip = _instance._ratDeathClip;
            _instance._ratHitSource.time = 0f;
            _instance._ratHitSource.Play();
        }

        /// <summary>
        /// 먹튀범 타격 비명 — 맞을 때마다 두 클립 중 하나를 랜덤으로 재생한다.
        /// 연타로 새로 맞으면 이전 비명을 끊고 처음부터 다시 낸다 (쥐 타격과 같은 규약).
        /// </summary>
        public static void PlayDineDashHurt()
        {
            if (_instance == null || _instance._dineDashHurtClips == null)
            {
                return;
            }

            AudioClip clip = _instance._dineDashHurtClips[Random.Range(0, _instance._dineDashHurtClips.Length)];
            if (clip == null)
            {
                return;
            }

            _instance._hurtSource.Stop();
            _instance._hurtSource.clip = clip;
            _instance._hurtSource.time = 0f;
            _instance._hurtSource.Play();
        }

        /// <summary>쥐 등장음 — 클립 앞부분만 재생한다.</summary>
        public static void PlayRatAppear()
        {
            if (_instance != null && _instance._ratAppearClip != null)
            {
                _instance.PlayTrimmed(_instance._ratAppearClip, _instance._ratAppearSeconds);
            }
        }

        /// <summary>클립을 처음부터 재생하고 지정 시간에 끊는다 (전용 소스라 다른 소리와 충돌하지 않는다).</summary>
        private void PlayTrimmed(AudioClip clip, float seconds)
        {
            if (_trimStopRoutine != null)
            {
                StopCoroutine(_trimStopRoutine);
            }
            _trimmedSource.Stop();
            _trimmedSource.clip = clip;
            _trimmedSource.time = 0f;
            _trimmedSource.Play();
            _trimStopRoutine = StartCoroutine(StopTrimmedAfter(seconds));
        }

        private IEnumerator StopTrimmedAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            _trimmedSource.Stop();
            _trimStopRoutine = null;
        }
    }
}
