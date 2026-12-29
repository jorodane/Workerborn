using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal static class SpeechBubbleLayout
    {
        internal static (float Progress, float Scale) ChoicePop(float elapsed, int index)
        {
            float progress = Math.Clamp((elapsed - index * .065f) / .24f, 0f, 1f);
            float u = progress - 1f;
            return (progress, Math.Max(0f, 1f + u * u * (2.45f * u + 1.45f)));
        }

        internal readonly struct Area
        {
            internal readonly float Left, Right, Bottom, Top;
            internal Area(float left, float right, float bottom, float top)
            {
                Left = left;
                Right = right;
                Bottom = bottom;
                Top = top;
            }
        }

        // Project the bottom centre of the skill into the free space above
        // the speaker. Near the top edge, try either side before moving down.
        internal static (float X, float Y) PlaceSkill(float x, float y, float width, float height,
            Area screen, List<Area> speech)
        {
            const float gap = 8f;
            float half = width * .5f;
            float left = screen.Left + half, right = Math.Max(left, screen.Right - half);
            float top = Math.Max(screen.Bottom, screen.Top - height);
            x = Math.Max(left, Math.Min(x, right));
            y = Math.Max(screen.Bottom, Math.Min(y, top));
            float above = Sweep(x, true);
            if (above <= top) return (x, above);
            float bestX = x, bestY = Sweep(x, false);
            float distance = float.PositiveInfinity;
            foreach (var area in speech)
            {
                TrySide(area.Left - half - gap);
                TrySide(area.Right + half + gap);
            }
            return (bestX, Math.Max(screen.Bottom, bestY));

            void TrySide(float side)
            {
                if (side < left || side > right || Math.Abs(side - x) >= distance) return;
                float level = Sweep(side, true);
                if (level > top)
                {
                    if (bestY >= screen.Bottom) return;
                    level = Sweep(side, false);
                    if (level < screen.Bottom) return;
                }
                distance = Math.Abs(side - x);
                bestX = side;
                bestY = level;
            }

            float Sweep(float column, bool up)
            {
                float level = y;
                // A second bubble can cover the landing spot of the first.
                for (int i = 0; i < speech.Count; i++)
                {
                    float before = level;
                    foreach (var area in speech)
                        if (column > area.Left - half - gap && column < area.Right + half + gap &&
                            level > area.Bottom - height - gap && level < area.Top + gap)
                            level = up ? area.Top + gap : area.Bottom - height - gap;
                    if (level == before) break;
                }
                return level;
            }
        }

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
