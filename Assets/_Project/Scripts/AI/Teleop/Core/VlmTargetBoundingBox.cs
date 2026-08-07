using System;

namespace AI.Teleop.Core
{
    /// <summary>
    /// VLM이 반환한 화면 좌표 박스를 검증하고 중앙 여부를 계산한다.
    /// 월드 좌표나 Unity 오브젝트 참조를 사용하지 않는다.
    /// </summary>
    public static class VlmTargetBoundingBox
    {
        public static bool TryGetNormalizedCenter(
            float[] boundingBox,
            out float centerX,
            out float centerY)
        {
            centerX = 0f;
            centerY = 0f;
            if (boundingBox == null || boundingBox.Length != 4)
            {
                return false;
            }

            float x1 = boundingBox[0];
            float y1 = boundingBox[1];
            float x2 = boundingBox[2];
            float y2 = boundingBox[3];
            if (!IsFinite(x1) || !IsFinite(y1) ||
                !IsFinite(x2) || !IsFinite(y2))
            {
                return false;
            }

            // 기본 계약은 0..1이다. Qwen 계열이 간혹 네이티브 0..1000
            // 좌표를 반환하므로 그 형식도 같은 화면 좌표로 안전하게 정규화한다.
            float maximum = Math.Max(Math.Max(x1, y1), Math.Max(x2, y2));
            if (maximum > 1f)
            {
                if (maximum > 1000f)
                {
                    return false;
                }
                x1 /= 1000f;
                y1 /= 1000f;
                x2 /= 1000f;
                y2 /= 1000f;
            }

            if (x1 < 0f || y1 < 0f || x2 > 1f || y2 > 1f ||
                x2 <= x1 || y2 <= y1)
            {
                return false;
            }

            centerX = (x1 + x2) * 0.5f;
            centerY = (y1 + y2) * 0.5f;
            return true;
        }

        public static bool IsCentered(
            float[] boundingBox,
            float horizontalHalfExtent,
            float verticalHalfExtent,
            out float centerX,
            out float centerY)
        {
            if (!TryGetNormalizedCenter(boundingBox, out centerX, out centerY))
            {
                return false;
            }

            float halfWidth = Clamp(horizontalHalfExtent, 0f, 0.5f);
            float halfHeight = Clamp(verticalHalfExtent, 0f, 0.5f);
            return Math.Abs(centerX - 0.5f) <= halfWidth &&
                Math.Abs(centerY - 0.5f) <= halfHeight;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}
