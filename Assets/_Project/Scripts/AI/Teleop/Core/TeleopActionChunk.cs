using System;

namespace AI.Teleop.Core
{
    /// <summary>
    /// 추론 서버가 보낸 평탄화 행동 청크를 schema v3(5채널) 계약으로 검증하고 해석한다.
    /// Unity JsonUtility가 중첩 배열을 파싱하지 못해 청크가 1차원 배열로 오가므로,
    /// "5개씩 끊어 읽는다"는 규칙을 이 한곳에 모아 추론 클라이언트와 테스트가 같은 코드를 공유한다.
    ///
    /// 채널 순서는 <see cref="TeleopAction"/>과 동일하게 고정이다:
    /// a0 forward, a1 strafe, a2 yaw, a3 pitch, a4 interact.
    /// </summary>
    public static class TeleopActionChunk
    {
        /// <summary>
        /// 청크가 5채널 계약을 만족하는지 전수 검사한다. 하나라도 어긋나면 청크 전체를 폐기해야 한다.
        /// 부분 수용을 허용하면 a3(pitch)과 a4(interact)가 밀려 해석될 수 있어 안전한 실패를 택한다.
        /// </summary>
        /// <param name="actionsFlat">chunkLength × 5 크기의 평탄화 행동 배열.</param>
        /// <param name="chunkLength">청크에 담긴 제어 스텝 수.</param>
        /// <param name="actionDim">서버가 신고한 스텝당 채널 수. 반드시 5여야 한다.</param>
        /// <param name="error">거부 사유. 통과 시 빈 문자열.</param>
        public static bool TryValidate(
            float[] actionsFlat,
            int chunkLength,
            int actionDim,
            out string error)
        {
            // ① 차원 계약 — 스텝당 채널 수가 5가 아니면 인덱스 의미가 통째로 어긋난다.
            //    구형 4D 서버가 붙었을 때 pitch/interact 혼동을 막는 1차 방어선이다.
            if (actionDim != TeleopAction.ACTION_DIM)
            {
                error = $"행동 채널 수는 {TeleopAction.ACTION_DIM}이어야 합니다. 실제 값: {actionDim}";
                return false;
            }

            if (actionsFlat == null)
            {
                error = "행동 배열이 비어 있습니다.";
                return false;
            }

            if (chunkLength <= 0)
            {
                error = $"청크 길이는 1 이상이어야 합니다. 실제 값: {chunkLength}";
                return false;
            }

            // ② 길이 계약 — 평탄화 배열은 정확히 chunkLength × 5여야 한다.
            //    5의 배수가 아니거나 신고 길이와 어긋나면 마지막 스텝이 잘려 잘못 해석된다.
            int expectedLength = chunkLength * TeleopAction.ACTION_DIM;
            if (actionsFlat.Length != expectedLength)
            {
                error =
                    $"평탄화 행동 길이가 청크 길이 × {TeleopAction.ACTION_DIM}과 다릅니다. " +
                    $"기대: {expectedLength}, 실제: {actionsFlat.Length}";
                return false;
            }

            // ③ 수치 계약 — NaN/Infinity는 CharacterController와 카메라 회전을 오염시키므로
            //    한 값이라도 발견되면 청크 전체를 폐기한다.
            for (int index = 0; index < actionsFlat.Length; index++)
            {
                if (!TeleopAction.IsFinite(actionsFlat[index]))
                {
                    error = $"행동 배열 {index}번 원소가 유한수가 아닙니다.";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 검증을 통과한 청크에서 stepIndex번째 5채널 행동을 읽는다.
        /// 연속 채널은 [-1, 1]로 클램프되고 interact는 0.5 기준으로 이진화된다(<see cref="TeleopAction"/> 계약).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">스텝 인덱스가 청크 범위를 벗어날 때 발생한다.</exception>
        public static TeleopAction At(float[] actionsFlat, int chunkLength, int stepIndex)
        {
            if (actionsFlat == null)
            {
                throw new ArgumentNullException(nameof(actionsFlat));
            }

            if (stepIndex < 0 || stepIndex >= chunkLength)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stepIndex),
                    stepIndex,
                    $"스텝 인덱스는 [0, {chunkLength}) 범위여야 합니다.");
            }

            int offset = stepIndex * TeleopAction.ACTION_DIM;
            if (offset + TeleopAction.ACTION_DIM > actionsFlat.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stepIndex),
                    stepIndex,
                    "평탄화 배열이 해당 스텝을 담기에 짧습니다. TryValidate를 먼저 통과시켜야 합니다.");
            }

            return new TeleopAction(
                actionsFlat[offset + TeleopAction.FORWARD_INDEX],
                actionsFlat[offset + TeleopAction.STRAFE_INDEX],
                actionsFlat[offset + TeleopAction.YAW_INDEX],
                actionsFlat[offset + TeleopAction.PITCH_INDEX],
                actionsFlat[offset + TeleopAction.INTERACT_INDEX]);
        }
    }
}
