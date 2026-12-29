using System;

namespace Workerborn
{
    // Curves for procedural poses only. Imported clips keep their own timing.
    internal static class MotionKeys
    {
        internal static float Ramp(float a, float b, float t)
        {
            if (b <= a) return t < a ? 0 : 1;
            float x = Math.Clamp((t - a) / (b - a), 0, 1);
            return x * x * (3 - 2 * x);
        }

        internal static float Beat(float t, float start, float arrive, float leave, float end) =>
            Ramp(start, arrive, t) * (1 - Ramp(leave, end, t));

        // Common, reversible clock. The carrier gets low before the passenger
        // loads a shoulder. The last push-off is later than the first knee lift.
        internal static float Seat(float t) => Ramp(.353f, .624f, t);
        internal static (float squat, float hold, float press, float settle) Lift(float t)
        {
            float lower = Ramp(0, .31f, t) - Ramp(.565f, .913f, t);
            float load = Beat(t, .32f, .548f, .553f, .736f);
            float hold = Ramp(.19f, .401f, t);
            float press = Ramp(.495f, .838f, t);
            float settle = Beat(t, .812f, .916f, .923f, 1);
            return (lower + .092f * load, hold, press, settle);
        }

        internal readonly struct Passenger
        {
            internal readonly float Approach, Turn, Shoulders, Dip, Push, Seat, Follow;

            internal Passenger(float t, bool limp)
            {
                Approach = limp ? 0 : Ramp(.038f, .328f, t);
                Turn = limp ? Ramp(.26f, .62f, t) : Ramp(.002f, .283f, t);
                Shoulders = limp ? Ramp(.258f, .545f, t) : Ramp(.112f, .313f, t);
                Dip = limp ? 0 : Ramp(.189f, .334f, t) - Ramp(.334f, .481f, t);
                Push = limp ? 0 : Ramp(.335f, .476f, t) - Ramp(.476f, .612f, t);
                Seat = MotionKeys.Seat(t);
                Follow = Ramp(.571f, .796f, t) - Ramp(.796f, .988f, t);
            }
        }

        internal static (float step, float toe, float fold) PassengerFoot(float t, bool left, bool limp)
        {
            if (limp) return (0, 0, Ramp(left ? .39f : .43f, left ? .677f : .721f, t));
            float step = left ? Ramp(.012f, .169f, t) : Ramp(.178f, .34f, t);
            float toe = left ? Ramp(.29f, .391f, t) : Ramp(.33f, .461f, t);
            float fold = left ? Ramp(.375f, .589f, t) : Ramp(.447f, .648f, t);
            return (step, toe, fold);
        }

        // The wrist travels only a few centimetres. A quick rotation of the
        // open palm does the work. Unload it edge-on during the return.
        internal static (float reach, float height, float pitch, float roll) Fan(float t)
        {
            float sweep = Ramp(0, .215f, t) - Ramp(.215f, .57f, t);
            float extend = Ramp(.256f, .624f, t) - Ramp(.624f, 1, t);
            float cock = Ramp(.016f, .284f, t) - Ramp(.284f, .637f, t);
            float snap = Ramp(.352f, .63f, t) - Ramp(.63f, 1, t);
            float feather = Ramp(.61f, .82f, t) - Ramp(.82f, 1, t);
            return (.85f - .024f * sweep + .046f * extend, -.251f + .051f * sweep - .046f * extend,
                18 - 42 * cock + 39 * snap, 12 + 35 * feather - 10 * snap);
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
