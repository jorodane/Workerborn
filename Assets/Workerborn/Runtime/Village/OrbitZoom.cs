using System;

namespace Workerborn
{
    public static class OrbitZoom
    {
        public const float AppearanceDistance = 3.4f;
        public const float FaceDistance = .89f;

        // Only the travel time is eased. Both endpoint poses use this same fraction.
        public static float HeadBlend(float distance) =>
            Math.Clamp((AppearanceDistance - distance) / (AppearanceDistance - FaceDistance), 0f, 1f);

        public static float Apply(float distance, float scroll, float minimum, float maximum, float sensitivity = 0.18f)
        {
            // Input System backends report either 1 or 120 units per wheel notch.
            float notches = Math.Abs(scroll) >= 10f ? scroll / 120f : scroll;
            return Math.Max(minimum, Math.Min(maximum, distance * (float)Math.Exp(-notches * sensitivity)));
        }
    }
}
