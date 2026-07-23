using System;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 렌더링 FPS와 분리된 고정 주기 제어 틱을 계산한다.
    /// 호출자는 틱 사이에 forward/strafe만 ZOH로 유지하고 yaw/pitch와 interact는 틱 경계에서 한 번만 적용한다.
    /// </summary>
    public sealed class TeleopFixedRateClock
    {
        public const int DEFAULT_CONTROL_HZ = 10;
        public const int DEFAULT_MAX_TICKS_PER_ADVANCE = 4;

        private const double TIME_EPSILON_SECONDS = 1e-9d;

        private readonly double _tickIntervalSeconds;
        private readonly int _maxTicksPerAdvance;

        private bool _isInitialized;
        private long _nextTickIndex;
        private double _nextTickTimestampSeconds;
        private double _lastObservedTimestampSeconds;

        /// <summary>
        /// 고정 주기 제어 시계를 생성한다.
        /// </summary>
        /// <param name="controlHz">초당 제어 틱 수. 기본값은 10Hz다.</param>
        /// <param name="maxTicksPerAdvance">
        /// 한 렌더 프레임에서 방출할 최대 따라잡기 틱 수. 초과분은 반환값의 droppedTickCount에 반드시 드러난다.
        /// </param>
        public TeleopFixedRateClock(
            double controlHz = DEFAULT_CONTROL_HZ,
            int maxTicksPerAdvance = DEFAULT_MAX_TICKS_PER_ADVANCE)
        {
            if (!IsFinite(controlHz) || controlHz <= 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(controlHz), "제어 주파수는 0보다 큰 유한수여야 합니다.");
            }

            if (maxTicksPerAdvance <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxTicksPerAdvance),
                    "프레임당 최대 틱 수는 1 이상이어야 합니다.");
            }

            ControlHz = controlHz;
            _tickIntervalSeconds = 1d / controlHz;
            _maxTicksPerAdvance = maxTicksPerAdvance;
        }

        /// <summary>
        /// 설정된 제어 주파수다.
        /// </summary>
        public double ControlHz { get; }

        /// <summary>
        /// 명목 제어 틱 간격이다.
        /// </summary>
        public double TickIntervalSeconds => _tickIntervalSeconds;

        /// <summary>
        /// 시계 초기화 여부다.
        /// </summary>
        public bool IsInitialized => _isInitialized;

        /// <summary>
        /// 에피소드의 첫 틱을 지정한 시각과 인덱스에서 다시 시작한다.
        /// 첫 Advance 호출이 같은 시각이면 첫 틱이 즉시 한 번 방출된다.
        /// </summary>
        public void Reset(double startTimestampSeconds, long firstTickIndex = 0L)
        {
            EnsureFiniteTimestamp(startTimestampSeconds, nameof(startTimestampSeconds));

            if (firstTickIndex < 0L)
            {
                throw new ArgumentOutOfRangeException(nameof(firstTickIndex), "첫 틱 인덱스는 0 이상이어야 합니다.");
            }

            _isInitialized = true;
            _nextTickIndex = firstTickIndex;
            _nextTickTimestampSeconds = startTimestampSeconds;
            _lastObservedTimestampSeconds = startTimestampSeconds;
        }

        /// <summary>
        /// 현재 단조 증가 시각까지 도래한 고정 주기 틱을 계산한다.
        /// </summary>
        /// <remarks>
        /// 처리 한도를 넘긴 틱은 조용히 버리지 않고 droppedTickCount로 반환한다.
        /// 반환된 방출 틱은 오래된 순서부터 정렬된다.
        /// </remarks>
        public TeleopClockAdvance Advance(double currentTimestampSeconds)
        {
            EnsureFiniteTimestamp(currentTimestampSeconds, nameof(currentTimestampSeconds));

            if (!_isInitialized)
            {
                Reset(currentTimestampSeconds);
            }

            if (currentTimestampSeconds + TIME_EPSILON_SECONDS < _lastObservedTimestampSeconds)
            {
                throw new InvalidOperationException("고정 주기 시계에는 단조 증가 시각만 입력할 수 있습니다.");
            }

            if (currentTimestampSeconds > _lastObservedTimestampSeconds)
            {
                _lastObservedTimestampSeconds = currentTimestampSeconds;
            }

            if (currentTimestampSeconds + TIME_EPSILON_SECONDS < _nextTickTimestampSeconds)
            {
                return TeleopClockAdvance.Empty(
                    _nextTickIndex,
                    _nextTickTimestampSeconds,
                    _tickIntervalSeconds);
            }

            double elapsedFromNextTick = currentTimestampSeconds - _nextTickTimestampSeconds;
            double dueTickEstimate = Math.Floor(
                (elapsedFromNextTick + TIME_EPSILON_SECONDS) / _tickIntervalSeconds) + 1d;

            if (dueTickEstimate > long.MaxValue)
            {
                throw new InvalidOperationException("경과 시간이 너무 커서 제어 틱 수를 표현할 수 없습니다.");
            }

            long dueTickCount = (long)dueTickEstimate;
            int emittedTickCount = (int)Math.Min(dueTickCount, _maxTicksPerAdvance);
            long droppedTickCount = dueTickCount - emittedTickCount;

            var result = new TeleopClockAdvance(
                _nextTickIndex,
                _nextTickTimestampSeconds,
                emittedTickCount,
                droppedTickCount,
                _tickIntervalSeconds);

            _nextTickIndex = checked(_nextTickIndex + dueTickCount);
            _nextTickTimestampSeconds += dueTickCount * _tickIntervalSeconds;
            return result;
        }

        private static void EnsureFiniteTimestamp(double value, string parameterName)
        {
            if (!IsFinite(value))
            {
                throw new ArgumentException("시각은 유한수여야 합니다.", parameterName);
            }
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    /// <summary>
    /// 한 번의 렌더 프레임 갱신에서 방출되거나 누락된 논리 제어 틱 범위다.
    /// </summary>
    public readonly struct TeleopClockAdvance
    {
        internal TeleopClockAdvance(
            long firstTickIndex,
            double firstTickTimestampSeconds,
            int emittedTickCount,
            long droppedTickCount,
            double tickIntervalSeconds)
        {
            FirstTickIndex = firstTickIndex;
            FirstTickTimestampSeconds = firstTickTimestampSeconds;
            EmittedTickCount = emittedTickCount;
            DroppedTickCount = droppedTickCount;
            TickIntervalSeconds = tickIntervalSeconds;
        }

        public long FirstTickIndex { get; }

        public double FirstTickTimestampSeconds { get; }

        public int EmittedTickCount { get; }

        public long DroppedTickCount { get; }

        public double TickIntervalSeconds { get; }

        public bool HasEmittedTicks => EmittedTickCount > 0;

        public bool HasDroppedTicks => DroppedTickCount > 0L;

        /// <summary>
        /// 방출 목록 안의 오프셋을 논리 틱 인덱스로 변환한다.
        /// </summary>
        public long GetTickIndex(int emittedOffset)
        {
            ValidateOffset(emittedOffset);
            return FirstTickIndex + emittedOffset;
        }

        /// <summary>
        /// 방출 목록 안의 오프셋을 논리 틱 시각으로 변환한다.
        /// </summary>
        public double GetTickTimestampSeconds(int emittedOffset)
        {
            ValidateOffset(emittedOffset);
            return FirstTickTimestampSeconds + (emittedOffset * TickIntervalSeconds);
        }

        internal static TeleopClockAdvance Empty(
            long nextTickIndex,
            double nextTickTimestampSeconds,
            double tickIntervalSeconds)
        {
            return new TeleopClockAdvance(
                nextTickIndex,
                nextTickTimestampSeconds,
                0,
                0L,
                tickIntervalSeconds);
        }

        private void ValidateOffset(int emittedOffset)
        {
            if (emittedOffset < 0 || emittedOffset >= EmittedTickCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(emittedOffset),
                    "방출된 틱 범위 안의 오프셋이어야 합니다.");
            }
        }
    }
}
