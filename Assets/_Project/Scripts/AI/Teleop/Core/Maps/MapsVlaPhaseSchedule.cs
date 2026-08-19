using System;

namespace AI.Teleop.Core.Maps
{
    /// <summary>
    /// MAPS 음성 서빙에서 사용하는 X-VLA 단계별 타임아웃·청크 계약이다.
    /// 평가 씬의 시간축을 그대로 재사용해, 음성 통합 경로가 별도의 타이머 정책을
    /// 조용히 만들어 내지 않도록 한다.
    /// </summary>
    public static class MapsVlaPhaseSchedule
    {
        /// <summary>모델이 트레이 또는 고객을 처리할 수 있는 한 단계의 총 시간(초)이다.</summary>
        public const float PHASE_TIMEOUT_SECONDS = 30f;

        /// <summary>현재 MAPS 업무 단계다.</summary>
        public enum Phase
        {
            Pickup = 0,
            Serving = 1,
        }

        private static readonly float[] PICKUP_CHUNK_SECONDS = { 10f, 10f, 10f };
        private static readonly float[] SERVING_CHUNK_SECONDS = { 10f, 5f, 5f, 5f, 5f };

        /// <summary>단계별 청크 개수를 반환한다.</summary>
        public static int GetChunkCount(Phase phase)
        {
            return GetChunkDurations(phase).Length;
        }

        /// <summary>지정한 청크의 길이를 반환한다.</summary>
        public static float GetChunkDuration(Phase phase, int chunkIndex)
        {
            float[] durations = GetChunkDurations(phase);
            if (chunkIndex < 0 || chunkIndex >= durations.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(chunkIndex));
            }

            return durations[chunkIndex];
        }

        /// <summary>
        /// 단계 시작 후 경과 시간에 해당하는 0-based 청크 번호를 반환한다.
        /// 단계 시작 전, 30초 이상 경과, NaN, 음수 시간은 -1이다.
        /// </summary>
        public static int GetChunkIndex(Phase phase, float elapsedSeconds)
        {
            if (float.IsNaN(elapsedSeconds) || elapsedSeconds < 0f)
            {
                return -1;
            }

            float[] durations = GetChunkDurations(phase);
            float accumulated = 0f;
            for (int index = 0; index < durations.Length; index++)
            {
                accumulated += durations[index];
                if (elapsedSeconds < accumulated)
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>첫 청크 뒤 새 청크가 시작될 때 목표 재정렬을 요청할지 판정한다.</summary>
        public static bool ShouldAlignTarget(int phaseChunkIndex, int lastAlignedChunkIndex)
        {
            return phaseChunkIndex > 0 && phaseChunkIndex > lastAlignedChunkIndex;
        }

        private static float[] GetChunkDurations(Phase phase)
        {
            switch (phase)
            {
                case Phase.Pickup:
                    return PICKUP_CHUNK_SECONDS;
                case Phase.Serving:
                    return SERVING_CHUNK_SECONDS;
                default:
                    throw new ArgumentOutOfRangeException(nameof(phase));
            }
        }
    }
}
