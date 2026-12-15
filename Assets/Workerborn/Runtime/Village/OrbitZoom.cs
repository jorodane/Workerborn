using System;

namespace Workerborn
{
    public static class OrbitZoom
    {
        public const float AppearanceDistance = 3.4f;
        public const float FaceDistance = .89f;

        // Use the same track for a wheel notch and a tab shortcut. Its pivot
        // reaches the head slightly ahead of the camera so the crown stays
        // below the tab strip throughout the approach.
        public static float HeadBlend(float distance)
        {
            float t = Math.Clamp((AppearanceDistance - distance) / (AppearanceDistance - FaceDistance), 0f, 1f);
            return t * (2f - t);
        }

        public static float Apply(float distance, float scroll, float minimum, float maximum, float sensitivity = 0.18f)
        {
            // Input System backends report either 1 or 120 units per wheel notch.
            float notches = Math.Abs(scroll) >= 10f ? scroll / 120f : scroll;
            return Math.Max(minimum, Math.Min(maximum, distance * (float)Math.Exp(-notches * sensitivity)));
        }
    }
}
