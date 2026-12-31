using System;

namespace Workerborn
{
    internal enum FootingSurface { Firm, Mud, Snow, Water }

    // Any surface can supply a penetration depth in metres. Hysteresis
    // keeps the gait stable across triangles along a partly thawed edge.
    internal static class SoftGround
    {
        // Native HighStep take (Tools/author_high_step.py). Allow the full
        // weight transfer to take time instead of speeding up the swing.
        private const int StepFrames = 24;
        private const int BraceFrames = 8;
        private const int RampFrames = 6;
        internal const float StrideSeconds = 2 * StepFrames / 30f;
        internal const float StrideLength = 1.14f;
        internal const float MaxMeanSpeed = StrideLength / StrideSeconds;
        internal const double PushOffPhase = (double)BraceFrames / (2 * StepFrames);
        internal static bool Sinks(float depth, bool wasSinking, bool immune) =>
            !immune && depth >= (wasSinking ? .37f : .40f);

        // Eight frames at rest, six accelerating, four at full push and
        // six braking. Integrate the smooth ramps from the nearer end.
        private static double Travel(double steps)
        {
            double whole = Math.Floor(steps);
            double frame = (steps - whole) * StepFrames - BraceFrames;
            if (frame <= 0d) return whole;

            const int moving = StepFrames - BraceFrames;
            double edge = Math.Min(frame, moving - frame);
            double u = edge / RampFrames;
            double distance = edge < RampFrames ? edge * u * u * (1d - .5d * u) : edge - RampFrames * .5d;
            double progress = distance / (moving - RampFrames);
            return whole + (frame <= moving * .5d ? progress : 1d - progress);
        }

        // Integrate across the whole frame, including a landing or loop seam.
        // The clip advances at the mean pace, independent of this frame's speed.
        internal static float StepSpeed(float meanSpeed, double stridePhase, float seconds)
        {
            if (meanSpeed <= 0f || seconds <= 0f) return 0f;
            double start = stridePhase * 2d;
            double span = 2d * meanSpeed * seconds / StrideLength;
            return (float)((Travel(start + span) - Travel(start)) * meanSpeed / span);
        }
    }

    // One landing impulse per foot, even as the load rolls from heel to toe.
    internal struct FootContact
    {
        private bool lifted;
        private float lastTime, previousHeel, previousToe;
        internal float Fraction { get; private set; }
        internal bool HeelFirst { get; private set; }

        internal static float Compression(float depth, float aboveBase)
        {
            if (depth == 0f) return aboveBase <= 0f ? 1f : 0f;
            return Math.Clamp(1f - aboveBase / depth, 0f, 1f);
        }

        internal bool Land(float heel, float toe, float time)
        {
            // Hysteresis only re-arms a lifted foot. A print requires an
            // actual downward crossing of the surface, even in soft snow.
            float heelHit = Crossing(previousHeel, heel);
            float toeHit = Crossing(previousToe, toe);
            previousHeel = heel;
            previousToe = toe;
            if (Math.Min(heel, toe) > .008f)
                lifted = true;
            if (!lifted || heelHit > 1f && toeHit > 1f)
                return false;
            lifted = false;
            if (lastTime > 0f && time - lastTime < .16f)
                return false;
            lastTime = time;
            HeelFirst = heelHit <= toeHit;
            Fraction = Math.Min(heelHit, toeHit);
            return true;
        }

        private static float Crossing(float previous, float current) =>
            previous > 0f && current <= 0f ? previous / (previous - current) : float.PositiveInfinity;

        // One animation cycle has two landings. The clip rate affects
        // fading only, never the side, position or timing of a contact.
        internal static float TrailSeconds(float cycle, float rate) =>
            Math.Clamp(cycle * .5f / Math.Max(.1f, rate), .15f, 1.8f) * 4.6f;

        internal static FootingSurface LayerSurface(string layer)
        {
            if (layer == null)
                return FootingSurface.Firm;
            if (layer.Contains("snow", StringComparison.OrdinalIgnoreCase))
                return FootingSurface.Snow;
            return layer.Contains("mud", StringComparison.OrdinalIgnoreCase) ||
                layer.Contains("soil", StringComparison.OrdinalIgnoreCase) ? FootingSurface.Mud : FootingSurface.Firm;
        }

        // Metres in sole space. The big toe points inward and the outer
        // edge carries the load across the instep.
        internal static float SoleDistance(float inward, float forward)
        {
            float Oval(float x, float z, float width, float length)
            {
                float dx = (inward - x) / width, dz = (forward - z) / length;
                return (MathF.Sqrt(dx * dx + dz * dz) - 1) * width;
            }
            return Math.Min(Math.Min(Oval(-.002f, -.061f, .034f, .042f), Oval(-.018f, -.008f, .022f, .063f)),
                Math.Min(Oval(.001f, .042f, .046f, .059f), Oval(.021f, .078f, .022f, .028f)));
        }

        internal static float Depth(FootingSurface ground) => ground switch
        {
            FootingSurface.Snow => SnowCover.BootSink(SnowCover.FullDepth),
            FootingSurface.Mud => .009f,
            _ => 0f
        };
    }
}
