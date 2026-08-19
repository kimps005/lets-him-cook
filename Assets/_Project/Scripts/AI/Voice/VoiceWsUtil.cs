using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AI.Voice
{
    /// <summary>
    /// STT/TTS WebSocket 클라이언트가 공유하는 변환·수신 헬퍼 (DRY).
    /// UnityEngine에 의존하지 않는 순수 유틸이라 스레드 풀에서 안전하게 호출할 수 있다.
    /// </summary>
    internal static class VoiceWsUtil
    {
        /// <summary>float [-1,1] 샘플을 리틀엔디언 PCM16 바이트로 변환한다.</summary>
        internal static byte[] FloatToPcm16(float[] samples)
        {
            // 방어: null·빈 배열은 빈 바이트로 (호출부가 길이로 판단)
            if (samples == null || samples.Length == 0)
            {
                return Array.Empty<byte>();
            }

            byte[] bytes = new byte[samples.Length * 2];
            for (int i = 0; i < samples.Length; i++)
            {
                // 클리핑 후 16비트 정수로 스케일 — 오버플로 방지
                float clamped = samples[i] < -1f ? -1f : (samples[i] > 1f ? 1f : samples[i]);
                short value = (short)(clamped * short.MaxValue);
                bytes[i * 2] = (byte)(value & 0xFF);
                bytes[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
            }
            return bytes;
        }

        /// <summary>리틀엔디언 PCM16 바이트를 float [-1,1] 샘플로 변환한다.</summary>
        internal static float[] Pcm16ToFloat(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 2)
            {
                return Array.Empty<float>();
            }

            float[] samples = new float[bytes.Length / 2];
            for (int i = 0; i < samples.Length; i++)
            {
                short value = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));
                samples[i] = value / (float)short.MaxValue;
            }
            return samples;
        }

        /// <summary>
        /// 텍스트 메시지 1건을 EndOfMessage까지 모아 문자열로 반환한다.
        /// 서버가 보내는 base64 페이로드는 수백 KB일 수 있어 조각 수신을 반드시 이어붙인다.
        /// 소켓이 닫히면 null을 반환한다.
        /// </summary>
        internal static async Task<string> ReceiveTextAsync(ClientWebSocket socket, CancellationToken token)
        {
            byte[] buffer = new byte[64 * 1024];
            using (MemoryStream stream = new MemoryStream())
            {
                while (true)
                {
                    WebSocketReceiveResult result =
                        await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return null;
                    }
                    stream.Write(buffer, 0, result.Count);
                    if (result.EndOfMessage)
                    {
                        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
                    }
                }
            }
        }
    }
}
