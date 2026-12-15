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

        // Intersect the neutral zoom shot's view ray with the character's
        // vertical axis. Dragging can then orbit that fixed point at any zoom.
        internal static (float Height, float Radius) AppearanceOrbit(float distance, float bodyHeight, float headHeight,
            float bodyPitch, float facePitch)
        {
            const float radians = MathF.PI / 180f;
            float t = HeadBlend(distance);
            float bodyArm = Math.Max(distance, AppearanceDistance) * (1f - t);
            float faceArm = FaceDistance * t;
            float angle = (bodyPitch + (facePitch - bodyPitch) * t) * radians;
            float depth = bodyArm * MathF.Cos(bodyPitch * radians) + faceArm * MathF.Cos(facePitch * radians);
            float height = bodyHeight + (headHeight - bodyHeight) * t +
                bodyArm * MathF.Sin(bodyPitch * radians) + faceArm * MathF.Sin(facePitch * radians);
            float radius = depth / MathF.Cos(angle);
            return (height - radius * MathF.Sin(angle), radius);
        }

        public static float Apply(float distance, float scroll, float minimum, float maximum, float sensitivity = 0.18f)
        {
            // Input System backends report either 1 or 120 units per wheel notch.
            float notches = Math.Abs(scroll) >= 10f ? scroll / 120f : scroll;
            return Math.Max(minimum, Math.Min(maximum, distance * (float)Math.Exp(-notches * sensitivity)));
        }
    }
}
