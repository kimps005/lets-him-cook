namespace FSMTest
{
    /// <summary>FSM_TEST가 oracle과 실제 클라우드 VLM을 같은 계측 경로로 다루는 계약.</summary>
    public interface IFSMTestVlmVerifier
    {
        bool IsConfigured { get; }
        string ConfigurationError { get; }
        string ModelName { get; }
        int ConfirmedDecisions { get; }
        int RejectedDecisions { get; }
        int UnclearDecisions { get; }
        int RequestCount { get; }
        int FailureCount { get; }
        int InputTokens { get; }
        int OutputTokens { get; }
        int TotalTokens { get; }
        float AverageLatencyMs { get; }

        void ReloadConfiguration();
        void ResetMetrics();
    }
}
