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

        // LiftCarrierLimp and LiftPassengerLimp share one reversible clock.
        // The feet face out of the carry before either arm takes any load.
        internal const float RescueSpacing = .38f;
        internal const float Seated = .79f;
        internal static float RescueYaw(float phase) => -18f * (1f - Ramp(.06f, .29f, phase));

        internal static float GroundPoseBlend(float phase) => Ramp(.018f, .204f, phase);

        // Let the first boot clear the resting legs before raising the torso.
        internal static float RescueSnowLoad(float phase) =>
            1f - Ramp(.08f, .246f, phase) + Ramp(.735f, .94f, phase);

        // Match the two footfalls in the P09 take. Keep both feet planted
        // at the patient until the thighs have been gathered.
        internal readonly struct RescueStance
        {
            internal readonly float Shift, Split, Seat, SharedStep;

            internal RescueStance(float phase)
            {
                float left = Ramp(.008f, .112f, phase) - Ramp(.734f, .835f, phase);
                float right = Ramp(.085f, .196f, phase) - Ramp(.840f, .941f, phase);
                Shift = (left + right) * .5f;
                Split = (left - right) * .5f;
                Seat = new Passenger(phase, true).Seat;
                SharedStep = Math.Max(0f, Shift + Seat - 1f);
            }

            // Only the torso rises to meet a patient lying on the powder.
            // The remaining vertical reach belongs to the legs.
            internal float LegReach(float here, float there, float load) =>
                (here + (there - here) * Shift) * (1f - load);
        }

        // Both wrists stay supported through the shoulder roll. Change
        // hands in sequence, reversing the same contacts on set-down.
        internal static float ForearmGrip(float phase, bool left) =>
            Ramp(.22f, .25f, phase) - (left ? Ramp(.494f, .530f, phase) : Ramp(.534f, .570f, phase));

        internal static float ShoulderContact(float phase, bool limp) =>
            limp ? Ramp(.445f, .490f, phase) : Ramp(.55f, .70f, phase);

        internal static float ThighContact(float phase, bool limp, bool left) =>
            limp ? (left ? Ramp(.713f, .748f, phase) : Ramp(.755f, Seated, phase)) : Ramp(.65f, .80f, phase);

        // Leave time to lower the shoulders and head after the pelvis lands.
        internal static float RescueDuration(float phase, bool lowering) =>
            lowering ? 2.8f + 1.15f * (Ramp(.21f, .278f, phase) - Ramp(.42f, .50f, phase)) : 3f;

        internal readonly struct Passenger
        {
            internal readonly float Approach, Turn, Seat;

            internal Passenger(float phase, bool limp)
            {
                Approach = limp ? 0 : Ramp(.038f, .328f, phase);
                Turn = limp ? GroundPoseBlend(phase) : Ramp(.002f, .283f, phase);
                Seat = limp ? Ramp(.49f, Seated, phase) : Ramp(.353f, .624f, phase);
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
