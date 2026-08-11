namespace Scripts.ServeMode.Demo
{
    public readonly struct TrayCollectionSmokeResult
    {
        public readonly int ordinal;
        public readonly bool success;
        public readonly string detail;

        public TrayCollectionSmokeResult(int ordinal, bool success, string detail)
        {
            this.ordinal = ordinal;
            this.success = success;
            this.detail = detail;
        }
    }

    public sealed class TrayCollectionSmokeSession
    {
        private readonly int _targetCount;

        public int CompletedCount { get; private set; }
        public int SuccessCount { get; private set; }
        public int FailureCount => CompletedCount - SuccessCount;
        public bool IsComplete => CompletedCount >= _targetCount;

        public TrayCollectionSmokeSession(int targetCount)
        {
            if (targetCount <= 0)
            {
                throw new System.ArgumentOutOfRangeException(nameof(targetCount));
            }

            _targetCount = targetCount;
        }

        public TrayCollectionSmokeResult Record(string detail)
        {
            if (IsComplete)
            {
                throw new System.InvalidOperationException(
                    "트레이 수거 스모크 목표 회차가 이미 완료되었습니다.");
            }

            string normalized = string.IsNullOrWhiteSpace(detail)
                ? "unknown"
                : detail.Trim();
            bool success = normalized == "success";
            CompletedCount++;
            if (success)
            {
                SuccessCount++;
            }

            return new TrayCollectionSmokeResult(
                CompletedCount,
                success,
                normalized);
        }
    }
}
