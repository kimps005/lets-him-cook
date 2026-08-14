using System;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 트레이 픽업 단계에서 VLA의 이동 행동을 안전한 전진 복도로 제한한다.
    /// 트레이 접근에 필요한 전진과 interact는 유지하고, 시야를 잃게 만드는 횡이동·회전·pitch는 차단한다.
    /// </summary>
    public static class VlaPickupMotionConstraint
    {
        /// <summary>
        /// 트레이까지의 수평거리에 따라 VLA 행동을 제한한다.
        /// </summary>
        /// <param name="action">VLA가 출력한 원본 5채널 행동.</param>
        /// <param name="horizontalDistanceMeters">현재 위치에서 트레이까지의 수평거리.</param>
        /// <param name="stopDistanceMeters">이 거리 이내에서 전진을 멈추는 임계값.</param>
        /// <returns>픽업 안전 복도로 투영된 행동.</returns>
        public static TeleopAction Apply(
            TeleopAction action,
            float horizontalDistanceMeters,
            float stopDistanceMeters)
        {
            bool outsideStopDistance = horizontalDistanceMeters > stopDistanceMeters;
            float forward = outsideStopDistance
                ? Math.Max(0f, action.forward)
                : 0f;

            // 트레이 중심을 잃지 않도록 연속 시점·횡이동 채널은 0으로 고정한다.
            // interact는 VLA의 원본 결정을 그대로 전달해 자동 픽업으로 변질되지 않게 한다.
            return new TeleopAction(
                forward,
                strafe: 0f,
                yaw: 0f,
                pitch: 0f,
                interact: action.interact);
        }
    }
}
