namespace AI.Teleop.Core
{
    /// <summary>
    /// 10Hz 틱마다 행동 하나를 제공하는 공통 입력 경계다.
    /// 사람 입력, AI 추론, 리플레이 구현체가 이 인터페이스를 공유해 적용 경로의 분기를 막는다.
    /// </summary>
    public interface ITeleopActionSource
    {
        /// <summary>
        /// 주어진 제어 틱에 적용할 행동을 읽는다.
        /// </summary>
        /// <param name="tickIndex">에피소드 시작을 0으로 하는 단조 증가 틱 인덱스.</param>
        /// <param name="tickTimestampSeconds">단조 증가 시계 기준의 논리 틱 시각.</param>
        /// <param name="action">읽기에 성공했을 때 적용할 5채널 행동.</param>
        /// <returns>행동이 준비되었으면 true, 아직 준비되지 않았으면 false.</returns>
        bool TryGetAction(long tickIndex, double tickTimestampSeconds, out TeleopAction action);
    }
}

