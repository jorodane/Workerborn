using System;

namespace Workerborn
{
    internal enum FootingSurface { Firm, Mud, Snow }

    // Each foot has its own contact history. A planted sole rolls from
    // heel to toe without stamping a second time.
    internal struct FootContact
    {
        private bool lifted;
        private float lastTime;

        internal bool Land(float heel, float toe, float time)
        {
            float clearance = Math.Min(heel, toe);
            if (clearance > .042f)
                lifted = true;
            if (!lifted || clearance > .012f)
                return false;
            lifted = false;
            if (lastTime > 0f && time - lastTime < .16f)
                return false;
            lastTime = time;
            return true;
        }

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
