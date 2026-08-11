namespace Scripts.ServeMode.Demo
{
    public readonly struct TrayCollectionRetryPolicy
    {
        public readonly float TotalTimeoutSeconds;
        public readonly float AttemptTimeoutSeconds;
        public readonly int MaxAttempts;

        public TrayCollectionRetryPolicy(float totalTimeoutSeconds, float attemptTimeoutSeconds)
        {
            if (totalTimeoutSeconds <= 0f)
            {
                throw new System.ArgumentOutOfRangeException(nameof(totalTimeoutSeconds));
            }
            if (attemptTimeoutSeconds <= 0f || attemptTimeoutSeconds > totalTimeoutSeconds)
            {
                throw new System.ArgumentOutOfRangeException(nameof(attemptTimeoutSeconds));
            }

            TotalTimeoutSeconds = totalTimeoutSeconds;
            AttemptTimeoutSeconds = attemptTimeoutSeconds;
            MaxAttempts = (int)System.Math.Ceiling(
                totalTimeoutSeconds / attemptTimeoutSeconds);
        }
    }
}
