using System;

namespace Workerborn
{
    internal static class SpeechBubbleLayout
    {
        // Intersect the direction to the speaker with the rectangle in which
        // the bubble centre can move, after reserving room for replies.
        internal static (float X, float Y) AtEdge(float x, float y, float left, float right, float bottom, float top)
        {
            float halfWidth = (right - left) * .5f;
            float halfHeight = (top - bottom) * .5f;
            float centerX = left + halfWidth;
            float centerY = bottom + halfHeight;
            if (halfWidth <= 0f || halfHeight <= 0f)
                return (x < 0f ? left : right, y < 0f ? bottom : top);

            float scale = Math.Max(Math.Abs(x) / halfWidth, Math.Abs(y) / halfHeight);
            if (scale == 0f) return (centerX, bottom); // Directly behind the camera.
            return (centerX + x / scale, centerY + y / scale);
        }
    }
}
