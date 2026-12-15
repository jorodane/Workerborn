using System;

namespace Workerborn
{
    internal enum FootingSurface { Firm, Mud, Snow }

    // Each foot has its own contact history. A planted sole rolls from
    // heel to toe without stamping a second time.
    internal struct FootContact
    {
        private bool lifted;
        private float lastTime, previousHeel, previousToe;
        internal float Fraction { get; private set; }
        internal bool HeelFirst { get; private set; }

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

        internal static float Depth(FootingSurface ground) => ground switch
        {
            FootingSurface.Snow => .045f,
            FootingSurface.Mud => .009f,
            _ => 0f
        };
    }
}
