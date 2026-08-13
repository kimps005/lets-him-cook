namespace AI.Teleop
{
    /// <summary>
    /// 자동 시연 행동 소스가 레코더에 현재 FSM 단계와 라벨 생성 근거를 제공하는 경계다.
    /// 모델 입력에 Unity 정답을 섞지 않고, 저장되는 학습 라벨에만 사용한다.
    /// </summary>
    public interface ITeleopEpisodeLabelSource
    {
        /// <summary>현재 10Hz 틱에 기록할 FSM 단계.</summary>
        string CurrentStage { get; }

        /// <summary>현재 틱의 VLM 판정값. 픽셀 계약 수집에서는 빈 문자열이다.</summary>
        string VlmResult { get; }

        /// <summary>라벨을 만든 주체를 식별하는 안정적인 문자열.</summary>
        string AnnotationSource { get; }

        /// <summary>행동을 기록하기 직전에 단계 전이 조건을 갱신한다.</summary>
        void Tick(double monotonicTimeSeconds);

        /// <summary>실제 게임 상호작용 결과를 관찰해 성공 또는 재시도를 판정한다.</summary>
        void ObserveInteraction(
            TeleopInteractionResult result,
            bool holdingServingTray);
    }
}
