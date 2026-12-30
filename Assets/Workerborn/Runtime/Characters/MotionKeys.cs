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

        // Frames in the paired P09 takes, including the contacts on the way down.
        internal const float RescueFrames = 144f;
        internal const float RescueSpacing = .38f;
        internal const float EntrySide = -.56f;
        internal const float Seated = 121f / RescueFrames;
        internal const float LeftFootDown = 128f / RescueFrames;
        internal const float BothFeetDown = 139f / RescueFrames;
        internal static float Sling(float start, float end, float phase) =>
            Ramp(start / RescueFrames, end / RescueFrames, phase);

        // Only the two-person transfer owns the carrier. After both
        // footfalls, release every channel back to the base Animator clip.
        internal static float CarryBlendStart(bool limp) => limp ? BothFeetDown : .82f;
        internal static float CarrierClipWeight(float phase, bool limp)
        {
            float enter = limp ? Sling(0, 8, phase) : Ramp(0, .105f, phase);
            return enter * (1f - Ramp(CarryBlendStart(limp), 1f, phase));
        }

        // +X is the supine patient's right. Face across from their left until
        // the far wrist is supported, then pivot the entire stance under it.
        internal static float RescueYaw(float phase) => 103f * (1f - Sling(56, 79, phase));
        internal static float GroundPoseBlend(float phase) => Sling(3, 25, phase);
        // Keep the pair at mat height while the passenger's loose heel
        // slides. Both thighs must be supported before the standing load.
        internal static float RescueSnowLoad(float phase) =>
            1f - Sling(12, 29, phase) + Ramp(Seated, 135f / RescueFrames, phase);

        // The outside boot crosses above the patient's leg before planting.
        // Pulling it down to the soil here would twist the kneeling hip.
        internal static float OutsideBootLoad(float phase) =>
            1f - Sling(54, 63, phase) + Sling(71, 80, phase);

        internal readonly struct RescueStance
        {
            internal readonly float Shift, Split, Seat, SharedStep;

            internal RescueStance(float phase)
            {
                // Keep the wide stance through the forward lean. The left
                // boot lands under the load before the right pivot moves.
                float left = Sling(1, 12, phase) - Ramp(119f / RescueFrames, LeftFootDown, phase);
                float right = Sling(8, 25, phase) - Ramp(129f / RescueFrames, BothFeetDown, phase);
                Shift = (left + right) * .5f;
                Split = (left - right) * .5f;
                Seat = new Passenger(phase, true).Seat;
                SharedStep = Math.Max(0f, Shift + Seat - 1f);
            }

            internal float LegReach(float here, float there, float load) =>
                (here + (there - here) * Shift) * (1f - load);
        }

        // The right elbow carries the first load. Let the free arm swing
        // past the shoulder before the helper cups the left wrist.
        internal static float ForearmGrip(float phase, bool left) => left
            ? Sling(83, 88, phase) - Sling(99, 104, phase)
            : Sling(30, 34, phase) - Sling(82, 87, phase);

        // Measured forward of the receiving shoulder in P09 metres. Body
        // proportions can delay the crossing even at the same clip time.
        internal static float IncomingWrist(float forward) => Ramp(.04f, .13f, forward);

        internal static float ShoulderContact(float phase, bool limp, bool left) =>
            limp ? (left ? Sling(92, 98, phase) : Sling(74, 79, phase)) : Ramp(.55f, .70f, phase);

        internal static float ThighContact(float phase, bool limp, bool left) =>
            limp ? (left ? Sling(116, 121, phase) : Sling(101, 106, phase)) : Ramp(.65f, .80f, phase);

        // Ease the head back onto the mat on descent. Avoid a second
        // time warp on pickup: all the spacing is already in the keys.
        internal static float RescueDuration(float phase, bool lowering) =>
            lowering ? 4.3f + .85f * (Sling(36, 45, phase) - Sling(63, 74, phase)) : RescueFrames / 30f;

        internal readonly struct Passenger
        {
            internal readonly float Approach, Turn, Seat;

            internal Passenger(float phase, bool limp)
            {
                Approach = limp ? 0 : Ramp(.038f, .328f, phase);
                Turn = limp ? GroundPoseBlend(phase) : Ramp(.002f, .283f, phase);
                Seat = limp ? Sling(90, 121, phase) : Ramp(.353f, .624f, phase);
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
