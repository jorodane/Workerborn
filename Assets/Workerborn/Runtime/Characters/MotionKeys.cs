using System;

namespace Workerborn
{
    // Normalized playback is independent of action time. Networking, item
    // transfers and contact events always use the unmodified action clock.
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

        // Two interior keys, continuous velocity through each. Limiting the
        // tangents to the slower adjoining segment prevents time reversal.
        private static float Timing(float t, float a, float poseA, float b, float poseB)
        {
            float first = poseA / a, middle = (poseB - poseA) / (b - a), last = (1 - poseB) / (1 - b);
            float enter = Math.Min(first, middle), exit = Math.Min(middle, last);
            if (t < a) return Segment(t, 0, 0, first, a, poseA, enter);
            if (t < b) return Segment(t, a, poseA, enter, b, poseB, exit);
            return Segment(t, b, poseB, exit, 1, 1, last);
        }

        private static float Segment(float t, float a, float p, float u, float b, float q, float v)
        {
            if (b <= a) return t < a ? 0 : 1;
            float x = Math.Clamp((t - a) / (b - a), 0, 1);
            return p + (q - p) * x * x * (3 - 2 * x) + (b - a) * x * (1 - x) * (u * (1 - x) - v * x);
        }

        internal static float Gesture(WorkerGesture gesture, float t) => gesture switch
        {
            WorkerGesture.Jump => Timing(t, .34f, .395f, .63f, .58f),
            WorkerGesture.GatherSuccess => Timing(t, .24f, .16f, .47f, .65f),
            WorkerGesture.GatherFailure => Timing(t, .39f, .25f, .62f, .71f),
            WorkerGesture.TimberToss => Timing(t, .29f, .19f, .49f, .61f),
            WorkerGesture.Eat => Timing(t, .32f, .42f, .71f, .62f),
            _ => t
        };

        internal static float Conversation(ConversationGesture gesture, float t) => gesture switch
        {
            ConversationGesture.Wave => Timing(t, .22f, .30f, .75f, .70f),
            ConversationGesture.Nod => Timing(t, .19f, .12f, .40f, .53f),
            ConversationGesture.Talk => Timing(t, .35f, .29f, .54f, .62f),
            ConversationGesture.Point => Beat(t, .065f, .26f, .81f, 1),
            _ => t
        };

        internal static float Rest(WorkerRestPose pose, float t) => pose switch
        {
            WorkerRestPose.Collapse => Timing(t, .31f, .17f, .59f, .77f),
            WorkerRestPose.LieDown => Timing(t, .38f, .33f, .71f, .8f),
            WorkerRestPose.Wake => 1 - Rest(WorkerRestPose.LieDown, 1 - t),
            _ => t
        };

        // Rabbit, reindeer and bear have ten-frame attacks. Their furthest
        // forward reach is frame three. Spend the extra time on frame one.
        internal const float AnimalImpact = .30f;
        internal static float Windup(float t) =>
            AnimalImpact * Timing(t, .36f, .29f, .63f, .36f);
        internal static float Rush(float t) => Timing(t, .18f, .086f, .85f, .92f);

        internal static float Turn(float t) => Timing(t, .21f, .11f, .76f, .88f);
        internal static float Sit(float t) => Timing(t, .27f, .17f, .69f, .81f);
        internal static float Gather(float t) => Timing(t, .36f, .44f, .64f, .56f);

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
