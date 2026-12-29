using System;
using System.Numerics;

namespace Workerborn
{
    // These are properties of the rod, line and float. The casting hand is animated by the FBX.
    internal static class FishingTackle
    {
        private const float Rad = MathF.PI / 180f;
        private static float Clamp(float x) => Math.Clamp(x, 0f, 1f);
        private static float Ease(float a, float b, float t)
        {
            float v = Clamp((t - a) / (b - a));
            return v * v * (3f - 2f * v);
        }

        // FishingThrow01 has already completed the forward stroke by frame 18 of 39.
        // Pay out line as the wrist accelerates through the overhead arc.
        internal const float Release = 14f / 39f;
        internal const float RodBase = .36f, RodEnd = 3.58f;
        internal static float Flex(float t, float retrieve)
        {
            float flex = -25 * Ease(.024f, .154f, t) * (1 - Ease(.154f, .259f, t))
                + 62 * Ease(.235f, .331f, t) * (1 - Ease(.331f, .426f, t))
                - 15 * Ease(.418f, .469f, t) * (1 - Ease(.469f, .532f, t))
                + 5 * Ease(.51f, .574f, t) * (1 - Ease(.574f, .654f, t));
            return (flex - 13 * MathF.Sin(retrieve * MathF.PI)) * Rad;
        }

        // Integrate the rotating tangent along the shaft. Curvature grows
        // towards the tip. The same map drives the mesh and every eyelet.
        internal static Vector3 RodPoint(Vector3 point, float bend)
        {
            if (point.Y <= RodBase || bend == 0) return point;
            float s = point.Y - RodBase;
            float u = s / (RodEnd - RodBase);
            float a = bend * u * u, a2 = a * a;
            // Integrated sine/cosine series, less than 0.02 mm error at 63 degrees.
            float dx = -s * a * (1f/3f - a2 * (1f/42f - a2 * (1f/1320f - a2/75600f)));
            float dy = s * (1f - a2 * (.1f - a2 * (1f/216f - a2 * (1f/9360f - a2/685440f))));
            return new Vector3(dx + point.X * MathF.Cos(a), RodBase + dy + point.X * MathF.Sin(a), point.Z);
        }
        // Swing out in front during the back cast. Through the reversal the
        // float keeps moving back, then sweeps up behind the accelerating tip.
        internal const float ReleaseTilt = 86f;
        internal const float KnotHeight = .127f;
        private const float TailAngle = 2.09f;
        private static float Pendulum(float t) =>
            -.91f * Ease(.012f, .182f, t) * (1 - Ease(.182f, .314f, t))
            + TailAngle * Ease(.25f, Release, t);
        internal static float LeaderTilt(float phase) => (ReleaseTilt / TailAngle) * Pendulum(phase);

        internal static Vector3 Leader(float phase)
        {
            float theta = Pendulum(phase);
            // Pass outside the blank as it swings overhead. Measure the
            // free line to the knot, keeping its length as the float tilts.
            float side = .46f * Ease(.06f, .212f, phase) * (1 - Ease(.242f, .365f, phase));
            float tilt = LeaderTilt(phase) * Rad;
            var line = new Vector3(MathF.Sin(side), -MathF.Cos(theta) * MathF.Cos(side),
                -MathF.Sin(theta) * MathF.Cos(side));
            return .25f * line - KnotHeight * new Vector3(0, MathF.Cos(tilt), MathF.Sin(tilt));
        }
    }

    internal readonly struct FloatFlight
    {
        private const float Gravity = 9.81f;
        // Quadratic resistance from the trailing line. Preserve horizontal
        // launch speed through release instead of braking to the mean speed.
        private const float Drag = 9.1f;
        private readonly Vector3 start, finish, horizontal;
        private readonly float lift;
        internal readonly float Duration;
        internal FloatFlight(Vector3 origin, Vector3 surface)
        {
            start = origin;
            finish = surface + .012f * Vector3.UnitY;
            Vector3 delta = finish - start;
            delta.Y = 0;
            lift = .6f + MathF.Min(1.6f, delta.Length() * .21f);
            Duration = (lift + MathF.Sqrt(lift * lift + 2f * Gravity * MathF.Max(0, start.Y - finish.Y))) / Gravity;
            horizontal = delta / MathF.Log(1 + Drag * Duration);
        }

        // A rapid lucky-chain step can end before a normal cast lands.
        // Fit the flight and first rebound into that step's presentation time.
        internal float PlaybackRate(float available) => available > 0f ?
            MathF.Max(1f, (Duration + .24f) / available) : 1f;

        internal Vector3 Position(float seconds)
        {
            float t = MathF.Max(seconds, 0f);
            if (t < Duration)
            {
                float y = lift * t - .5f * Gravity * t * t;
                // The rare uphill cast must still end on the selected surface.
                y += MathF.Max(0, finish.Y - start.Y) * (t / Duration);
                return start + horizontal * MathF.Log(1 + Drag * t) + Vector3.UnitY * y;
            }
            float wet = t - Duration;
            float dip = -.122f * MathF.Sin(wet * 18) * MathF.Exp(-wet * 5.8f);
            float ripple = .008f * MathF.Sin(wet * 4.4f) * (1f - MathF.Exp(-wet * 4));
            float drift = MathF.Sin(wet * 12) * MathF.Exp(-wet * 7f) * .016f;
            return finish + horizontal * drift + Vector3.UnitY * (dip + ripple);
        }

        internal float Tilt(float seconds)
        {
            float wet = seconds - Duration;
            if (wet < 0f) return FishingTackle.ReleaseTilt - 30f * (1f - MathF.Cos(MathF.PI * seconds / Duration)) * .5f;
            return (FishingTackle.ReleaseTilt - 30f) * MathF.Exp(-wet * 5.1f) * MathF.Cos(wet * 15f) + 3f * MathF.Sin(wet * 4.4f);
        }
    }
}
