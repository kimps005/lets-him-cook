using UnityEngine;

namespace UI
{
    /// <summary>
    /// 저장된 볼륨 설정을 어디서든 읽을 수 있는 정적 헬퍼.
    /// AudioMixer 도입 전까지 각 오디오 재생 코드가 이 값을 곱해서 사용한다.
    /// (예: AI 음성 재생 시 audioSource.volume = AudioVolumes.Voice)
    /// </summary>
    public static class AudioVolumes
    {
        public static float Master { get { return PlayerPrefs.GetFloat("MasterVolume", 1f); } }
        public static float Bgm { get { return PlayerPrefs.GetFloat("BgmVolume", 0.8f); } }
        public static float Sfx { get { return PlayerPrefs.GetFloat("SfxVolume", 0.8f); } }
        public static float Voice { get { return PlayerPrefs.GetFloat("VoiceVolume", 0.8f); } }
        public static bool Muted { get { return PlayerPrefs.GetInt("Muted", 0) == 1; } }
    }
}
