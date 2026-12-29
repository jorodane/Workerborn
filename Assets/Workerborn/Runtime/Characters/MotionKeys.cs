using System;

namespace Workerborn
{
    // Placement and input timing shared by local and remote actors.
    internal static class MotionKeys
    {
        // One-based for the network. Zero keeps the original single-clip fallback.
        internal static int NextPunch(int count, int previous, Random random)
        {
            if (count <= 1) return count;
            bool skip = previous > 0 && previous <= count;
            int pick = 1 + random.Next(skip ? count - 1 : count);
            return skip && pick >= previous ? pick + 1 : pick;
        }

        internal static float Ramp(float a, float b, float t)
        {
            if (b <= a) return t < a ? 0 : 1;
            float x = Math.Clamp((t - a) / (b - a), 0, 1);
            return x * x * (3 - 2 * x);
        }

        // World-space approach and turning only. Limb motion belongs to the two clips.
        internal readonly struct Passenger
        {
            internal readonly float Approach, Turn, Seat;

            internal Passenger(float phase, bool limp)
            {
                Approach = limp ? 0 : Ramp(.038f, .328f, phase);
                Turn = limp ? Ramp(.26f, .62f, phase) : Ramp(.002f, .283f, phase);
                Seat = Ramp(.353f, .624f, phase);
            }
        }
    }

    internal struct FanStroke
    {
        internal const float Seconds = .33f;
        private int strokes;
        internal bool Ready { get; set; }
        internal float Phase { get; private set; }
        internal float Weight { get; private set; }

        // A burst can queue one more stroke. Never reset an active stroke.
        internal void Tap() => strokes = Math.Min(strokes + 1, 2);

        internal void Advance(float dt)
        {
            float time = Math.Max(0, dt);
            if (strokes > 0)
            {
                float active = Math.Min(time, (strokes - Phase) * Seconds);
                Weight = Math.Min(1, Weight + active / .082f);
                time -= active;
                float next = Phase + active / Seconds;
                int completed = Math.Min(strokes, (int)(next + .000001f));
                strokes -= completed;
                Phase = strokes > 0 ? Math.Max(0, next - completed) : 0;
            }
            // While the ember is live the hand waits above it. A slower
            // player should not have to lift the whole arm on every tap.
            Weight = Ready ? Math.Min(1, Weight + time / .18f) : Math.Max(0, Weight - time / .165f);
        }
    }
}
