using System;
using System.Numerics;

namespace Workerborn
{
    // Distances are in the neutral character's metres. X right, Y up, Z forward.
    // Degrees throughout. Grip is the fixed reference on the tool, not a wrist target.
    internal struct ToolPose
    {
        internal Vector3 Pelvis, Hips, Torso, Gaze, Grip, OffHand;
        internal Vector3 LeftFoot, RightFoot;
        internal Quaternion Rotation;
        internal float Heel, Bend, Support, LeadHeel, Pivot, LeftKnee, RightKnee;
        internal float FrontGrip, RearGrip;
        internal Vector3 Hand(bool right) => Grip + Vector3.Transform(
            Vector3.UnitZ * (right ? FrontGrip : RearGrip), Rotation);
        internal Vector3 Edge(Vector3 offset) => Grip + Vector3.Transform(offset, Rotation);
    }

    internal static class ToolMotion
    {
        private const float Rad = MathF.PI / 180f;
        private static readonly Vector3 Y = Vector3.UnitY, Z = Vector3.UnitZ;
        private static Quaternion Turn(float pitch, float yaw, float roll) =>
            Quaternion.CreateFromYawPitchRoll(yaw * Rad, pitch * Rad, roll * Rad);

        private static float Clamp(float x) => Math.Clamp(x, 0f, 1f);
        private static float Ease(float a, float b, float t)
        {
            float v = Clamp((t - a) / (b - a));
            return v * v * (3f - 2f * v);
        }

        // A step has two planted intervals. The load moves to the supporting
        // leg first, the free foot sets down before the tool accelerates.
        private static Vector3 Step(Vector3 start, Vector3 travel, float lift, float t,
            float leave, float plant, float recover, float settle)
        {
            float x = Ease(leave, plant, t) - Ease(recover, settle, t);
            return start + travel * x + Y * (lift * 4 * x * (1 - x));
        }

        // The hands change direction a little ahead of the head of the axe.
        // Only the edge stops abruptly, when it meets the wood.
        private static float Wind(float t, float start, float crest)
        {
            if (t < crest) return Ease(start, crest, t);
            float u = Clamp((t - crest) / (.5f - crest));
            return 1f - u * u * (1.68f - .68f * u);
        }

        internal static ToolPose Axe(float phase, float impact, bool split, Vector3 contact, Vector3 edge)
        {
            float t = phase < impact ? .5f * phase / impact : .5f + .5f * (phase - impact) / (1f - impact);
            return split ? Split(t, contact, edge) : Fell(t, contact, edge);
        }

        internal const float FellDistance = .68f;
        internal const float FellHeight = .84f;
        internal const float SplitDistance = .65f;

        private static ToolPose Fell(float t, Vector3 contact, Vector3 edge)
        {
            float load = Ease(0, .252f, t) - Ease(.252f, .465f, t);
            float step = Ease(.272f, .464f, t) - Ease(.595f, .962f, t);
            float coil = Ease(.017f, .30f, t) - Ease(.30f, .511f, t);
            float brace = Ease(.356f, .504f, t) - Ease(.59f, .943f, t);
            float absorb = Ease(.482f, .568f, t) - Ease(.568f, .774f, t);
            float open = Ease(.054f, .29f, t) - Ease(.34f, .492f, t);
            float sight = 1 - Ease(.052f, .229f, t) + Ease(.711f, 1, t);
            float extract = Ease(.545f, .718f, t) - Ease(.718f, .995f, t);
            float hands = Wind(t, .042f, .295f);
            float sweep = Wind(t, .067f, .319f);
            float arc = MathF.Sin(MathF.PI * hands);
            float lead = Ease(.32f, .414f, t) - Ease(.414f, .5f, t);

            // A tilted haft lets the hands finish above the cut, with both
            // elbows clear of the belt. The last part of the bit's arc is level.
            const float yaw = 42, pitch = 20;
            var end = contact - Vector3.Transform(edge, Turn(pitch, yaw, 90));
            var rotation = Turn(pitch - 37 * Ease(.34f, .94f, sweep) + 5 * extract, yaw + 127 * sweep + 12 * extract, 90 + 7 * sweep);
            float angle = MathF.Atan2(end.X, end.Z);
            angle += (111 * Rad - angle) * hands;
            float reach = MathF.Sqrt(end.X * end.X + end.Z * end.Z);
            float tuck = Ease(0, .136f, t) - Ease(.136f, .263f, t);
            float clear = Ease(.15f, .225f, t) - Ease(.225f, .31f, t);
            float radius = reach + (.463f - reach) * hands - .055f * arc + .041f * clear - .033f * tuck;
            float top = Ease(.33f, .91f, hands);
            float height = end.Y + (1.101f - end.Y) * top + .009f * arc;
            var grip = new Vector3(radius * MathF.Sin(angle), height, radius * MathF.Cos(angle) - .044f * sight);
            grip += new Vector3(.08f, .038f, -.054f) * extract;
            float low = Math.Clamp(FellHeight - contact.Y, -.08f, .18f);
            float extend = Math.Clamp(end.Z - .38f, -.07f, .105f) + .09f * (.1414f - edge.Y);
            float reset = Ease(.61f, .799f, t) - Ease(.799f, .996f, t);
            return new ToolPose
            {
                LeftFoot = Step(new(-.123f, 0, .011f), new(-.075f, 0, .169f), .085f, t, .158f, .358f, .739f, .937f),
                RightFoot = new(.162f, 0, -.139f),
                Pelvis = new(.122f * load - .05f * step + .029f * lead + .051f * reset,
                    .811f - .029f * load - .031f * absorb - .74f * low + .017f * arc - .018f * reset,
                    .007f - .097f * load + .003f * step + .013f * lead - .022f * absorb + extend * (1 - hands) - .054f * reset),
                Hips = new(8 + 4 * load, 9 + 40 * load - 26 * step + 9 * reset, -5 * load + 3 * step),
                Torso = new(6 - 8 * coil - 9 * brace + 7 * absorb + 24 * low, 3 + 80 * coil - 11 * brace - 4 * absorb + 10 * extract, -5 * coil + 3 * step),
                Gaze = new(23 - 7 * load + 5 * absorb, 4 + 15 * coil - 4 * step, -3 * coil + 2 * absorb),
                LeftKnee = -13 + 34 * load - 5 * step, RightKnee = 20 + 24 * load - 25 * step,
                Heel = 25 * step, Pivot = -22 * step,
                LeadHeel = 11 * (Ease(.088f, .226f, t) - Ease(.226f, .357f, t)) + 8 * (Ease(.69f, .83f, t) - Ease(.83f, .94f, t)),
                Grip = grip, Rotation = rotation,
                FrontGrip = .048f + .115f * open + .023f * sight + .012f * extract,
                RearGrip = -.053f + .014f * open
            };
        }

        private static ToolPose Split(float t, Vector3 contact, Vector3 edge)
        {
            float lift = Wind(t, .039f, .289f);
            float swing = Wind(t, .082f, .319f);
            float rise = Ease(.041f, .272f, t) - Ease(.272f, .458f, t);
            float sit = Ease(.344f, .504f, t) - Ease(.585f, .966f, t);
            float hinge = Ease(.385f, .524f, t) - Ease(.604f, .973f, t);
            float ready = 1 - Ease(.064f, .273f, t) + Ease(.602f, 1f, t);
            float open = Ease(.048f, .282f, t) - Ease(.342f, .488f, t);
            float rebound = Ease(.521f, .695f, t) - Ease(.695f, .969f, t);
            float absorb = Ease(.48f, .556f, t) - Ease(.556f, .692f, t);
            float low = Math.Clamp(.4f - contact.Y, -.18f, .20f);
            float angle = 11 + Math.Clamp((SplitDistance - contact.Z) * 88, -12, 14);
            var strike = Turn(angle, 0, 180);
            var end = contact - Vector3.Transform(edge, strike);
            var shorter = Vector3.Transform(new Vector3(0, .1414f, .3203f) - edge, strike);
            float extra = Math.Clamp(contact.Z - SplitDistance + shorter.Z - shorter.Y, -.063f, .164f);
            // Bring the handle over the crown, let the bit fall behind the head,
            // then drive the hands forward before casting the bit over the top.
            float arc = MathF.Sin(MathF.PI * lift);
            float gather = 1 - Ease(.245f, .316f, t);
            var grip = Vector3.Lerp(end, new Vector3(.065f + .11f * gather, 1.564f, .023f + .025f * gather), lift);
            grip += Z * ((.147f - .096f * gather) * arc + (.26f - end.Z) * ready)
                + Y * ((.939f - end.Y) * ready + .124f * rebound + (.161f - .217f * gather) * arc);
            float rock = Ease(.012f, .216f, t) - Ease(.216f, .423f, t);
            float back = Ease(.63f, .84f, t) - Ease(.84f, 1, t);
            return new ToolPose
            {
                LeftFoot = Step(new(-.135f, 0, -.036f), new(-.066f, 0, .161f), .066f, t, .155f, .349f, .744f, .94f),
                RightFoot = new(.143f, 0, -.109f),
                LeftKnee = -12 + 18 * rock - 16 * sit, RightKnee = 16 + 17 * sit + 12 * rise,
                LeadHeel = 9 * (Ease(.09f, .20f, t) - Ease(.20f, .33f, t)) + 7 * (Ease(.697f, .83f, t) - Ease(.83f, .94f, t)),
                Heel = 10 * (Ease(.286f, .423f, t) - Ease(.423f, .629f, t)),
                Pelvis = new(.091f * rock - .028f * sit + .064f * back,
                    .84f + .051f * rise - (.193f + low * .78f + .3f * extra) * sit - .024f * absorb,
                    .005f - .05f * rise - (.048f - .79f * extra) * sit - .04f * back),
                Hips = new(8 + 18 * sit, 4 + 10 * rock - 7 * sit + 6 * back, -3 * rock),
                Torso = new(9 - 21 * rise + (27 + low * 42) * hinge + 7 * absorb, 10 * rise - 16 * sit, -4 * rock),
                Gaze = new(23 - 14 * rise + 16 * hinge, 4 * rock - 3 * hinge, -4 * rise),
                Grip = grip, Rotation = Turn(angle - (angle + 191f) * swing - (angle + 11) * ready - 13 * rebound, -18 * swing, 180),
                FrontGrip = .046f + .113f * open + .036f * ready + .021f * rebound,
                RearGrip = -.053f + .017f * open
            };
        }

        // A clenched hand can roll around the haft. Choose that roll from
        // the elbow, then allow the handle to cross the palm diagonally.
        // P09 local +Y points to the knuckles and +Z runs toward the thumb.
        internal static Quaternion Grasp(Vector3 shoulder, Vector3 point, Vector3 axis, Vector3 pole,
            float upper, float lower, Vector3 socket)
        {
            var elbow = Elbow(shoulder, point, pole, upper, lower + socket.Y);
            var direction = Vector3.Normalize(point - elbow);
            var across = Vector3.Cross(direction, axis);
            if (across.LengthSquared() < .00001f) across = Vector3.Cross(-pole, axis);
            if (across.LengthSquared() < .00001f)
                across = Vector3.Cross(MathF.Abs(axis.Y) < .9f ? Y : Z, axis);
            var x = Vector3.Normalize(across);
            var y = Vector3.Cross(axis, x);
            var basis = Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, axis.X, axis.Y, axis.Z, 0, 0, 0, 0, 1));
            float roll = MathF.Atan2(socket.X, lower + socket.Y);
            float pitch = MathF.Asin(Math.Clamp(Vector3.Dot(direction, axis), -.628f, .628f));
            return basis * Quaternion.CreateFromAxisAngle(Z, roll) *
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
        }

        // When the knife or the line points along the forearm, projecting
        // the shaft onto the palm has no unique roll. Transport the thumb
        // from a forward guard, then cant the handle across the fingers.
        internal static Quaternion SingleGrip(Vector3 shoulder, Vector3 point, Vector3 shaft, Vector3 pole,
            float upper, float lower, Vector3 socket, Vector3 forward, Vector3 up)
        {
            var elbow = Elbow(shoulder, point, pole, upper, lower + socket.Y);
            var direction = Vector3.Normalize(point - elbow);
            var swing = new Quaternion(Vector3.Cross(forward, direction), 1 + Vector3.Dot(forward, direction));
            var thumb = swing.LengthSquared() > .00001f ? Vector3.Transform(up, Quaternion.Normalize(swing)) : up;
            var across = Vector3.Normalize(Vector3.Cross(direction, thumb));
            var aim = Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                across.X, across.Y, across.Z, 0, direction.X, direction.Y, direction.Z, 0, thumb.X, thumb.Y, thumb.Z, 0, 0, 0, 0, 1));
            float tilt = -16 * Rad * Vector3.Dot(direction, shaft);
            return aim * Quaternion.CreateFromAxisAngle(Z, MathF.Atan2(socket.X, lower + socket.Y))
                * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt);
        }

        internal static Vector3 Elbow(Vector3 shoulder, Vector3 palm, Vector3 pole, float upper, float lower)
        {
            var arm = palm - shoulder;
            float d = Math.Clamp(arm.Length(), MathF.Abs(upper - lower) + .0001f, upper + lower - .0001f);
            float along = (upper * upper - lower * lower + d * d) / (2 * d);
            var axis = arm.LengthSquared() > .000001f ? Vector3.Normalize(arm) : Z;
            var bend = pole - axis * Vector3.Dot(pole, axis);
            return shoulder + axis * along + bend * MathF.Sqrt(MathF.Max(0, upper * upper - along * along)
                / MathF.Max(.000001f, bend.LengthSquared()));
        }

        internal static Vector3 ArmPole(ToolPose p, bool right, bool split)
        {
            float sign = right ? 1 : -1;
            var torso = Turn(p.Torso.X, p.Torso.Y, p.Torso.Z);
            if (split)
                return Vector3.Transform(new Vector3(sign * 1.2f, -.72f, right ? 1.1f : .89f), torso);
            float wind = Ease(.038f, .152f, p.FrontGrip);
            float square = Ease(0, 29, p.Torso.Y) * (1 - Ease(42, 69, p.Torso.Y));
            if (!right && p.FrontGrip > 0)
                return Vector3.Transform(new Vector3(-.054f - .33f * wind - .165f * square, -1, .734f - .24f * wind), torso);
            return Vector3.Transform(new Vector3(sign * .77f, 0, -.55f), torso) - Y * .81f;
        }

        // The toe segment stays flat while the ankle turns around its joint.
        // Pivoting around the shoe's tip would lift the joint off the floor.
        internal static Vector3 Ankle(float height, Vector3 toeOffset, float roll, float pivot = 0) =>
            Y * height + toeOffset - Vector3.Transform(toeOffset, Turn(roll, pivot, 0));

        internal static ToolPose Thrust(float t, float impact)
        {
            float release = impact + .20f;
            float catchBody = Ease(impact * .79f, impact + .078f, t) - Ease(impact + .078f, .758f, t);
            float reset = Ease(release, .756f, t) - Ease(.756f, 1, t);
            float gather = Ease(.012f, impact * .34f, t) * (1 - Ease(impact * .50f, impact, t));
            float drive = Ease(impact * .42f, impact + .054f, t) * (1 - Ease(release + .05f, .96f, t));
            float turn = Ease(impact * .54f, impact + .014f, t) * (1 - Ease(impact + .06f, .79f, t));
            // The free hand clears the blade before the arm extends. Retract
            // into the guard while the weight is still over the front leg.
            float guard = Ease(impact * .21f, impact * .83f, t) * (1 - Ease(impact + .12f, .83f, t));
            float arm = Ease(impact * .62f, impact, t) * (1 - Ease(impact + .064f, release, t));
            float draw = Ease(impact + .064f, release, t) * (1 - Ease(release, .98f, t));
            return new ToolPose
            {
                LeftFoot = Step(new(-.116f, 0, .06f), new(-.035f, 0, .186f), .069f, t, impact * .24f, impact * .93f, .675f, .949f),
                RightFoot = new(.139f, 0, -.19f),
                LeftKnee = -14 + 9 * gather - 4 * drive, RightKnee = 20 + 20 * gather - 21 * drive,
                Pivot = -16 * drive, LeadHeel = 8 * gather + 6 * reset, Heel = 24 * drive,
                Pelvis = new(.08f * gather - .047f * drive + .042f * reset,
                    .848f - .042f * gather - .079f * drive, -.08f * gather + .125f * drive - .054f * reset),
                Hips = new(6 + 8 * drive, 17 + 18 * gather - 34 * drive, -4 * gather + 4 * drive),
                Torso = new(10 + 18 * turn - 4 * gather, 21 + 18 * gather - 54 * turn, -3 * turn),
                Gaze = new(6 + 5 * turn - 4 * catchBody, 6 * gather - 6 * catchBody, 4 * reset),
                Grip = new(.201f + .032f * gather - .189f * arm,
                    .93f - .03f * gather + .074f * arm - .067f * draw - .037f * catchBody,
                    .205f - .17f * gather + .486f * arm + .036f * draw - .02f * reset),
                Rotation = Turn(-11 + 14 * arm + 5 * gather, 8 - 8 * arm, 154 + 21 * arm),
                OffHand = new(-.175f - .074f * guard - .095f * catchBody,
                    1.14f + .034f * gather - .105f * turn - .135f * catchBody + .044f * reset,
                    .287f - .127f * guard - .176f * catchBody + .045f * reset)
            };
        }

        // Initiate the forward stroke at the hips. The hand accelerates past
        // the shoulder before braking, releasing the stored bend in the tip.
        internal const float Release = .45f;
        internal const float RodBase = .36f, RodEnd = 3.58f;
        internal static ToolPose Cast(float t, float retrieve, float waiting = 0f)
        {
            float back = Ease(.044f, .279f, t);
            float push = Ease(.30f, .536f, t);
            float check = Ease(.522f, .798f, t);
            float load = Ease(0, .237f, t) * (1 - Ease(.284f, .474f, t));
            float pull = back * (1 - Ease(.319f, .537f, t));
            float follow = Ease(.28f, .514f, t) * (1 - Ease(.67f, .96f, t));
            float pitch = 23 + 116 * back - 83 * push - 38 * check;
            float flex = -25 * Ease(.062f, .218f, t) * (1 - Ease(.218f, .333f, t))
                + 62 * Ease(.299f, .407f, t) * (1 - Ease(.407f, .541f, t))
                - 15 * Ease(.525f, .588f, t) * (1 - Ease(.588f, .676f, t))
                + 5 * Ease(.632f, .702f, t) * (1 - Ease(.702f, .787f, t));
            float up = back - Ease(.43f, .728f, t);
            float retrieveLift = MathF.Sin(retrieve * MathF.PI);
            // Keep the tip responsive to the line after release. Weight
            // settles onto the front foot, then moves back on retrieval.
            float line = MathF.Sin(2.63f * waiting) * Ease(0, .29f, waiting) * (1 - retrieve);
            float trail = Ease(.331f, .594f, t) - Ease(.594f, 1, t);
            float ready = Ease(.12f, .342f, t) * (1 - Ease(.25f, .93f, retrieve));
            return new ToolPose
            {
                LeftFoot = Vector3.Lerp(new(-.115f, 0, 0), new(-.153f, 0, .181f), ready) + Y * (.26f * ready * (1 - ready)),
                RightFoot = new(.13f, 0, -.132f),
                LeftKnee = -12 + 17 * load - 6 * follow, RightKnee = 21 + 16 * load - 18 * follow,
                Pivot = -14 * follow, LeadHeel = 7 * load + 5 * retrieveLift, Heel = follow * 17,
                Pelvis = new(.089f * load - .04f * follow + .045f * retrieveLift, .872f - .052f * load - .047f * follow + .005f * line,
                    -.08f * load + .087f * follow + .02f * (ready - trail)),
                Hips = new(3 + 9 * follow, 6 + 26 * load - 20 * follow, -4 * load + 3 * follow),
                Torso = new(8 - 23 * load + 13 * follow, 7 + 35 * load - 26 * follow, -6 * load),
                Gaze = new(6 - 15 * up - 9 * trail + line, 7 * load - 3 * follow, -3 * load),
                Grip = new(.074f + .164f * up - .033f * follow, 1.006f + .406f * up + .036f * follow + .102f * retrieveLift + .009f * line,
                    .263f - .431f * pull + .216f * follow),
                OffHand = new(-.138f - .118f * follow - .071f * load,
                    1.02f + .132f * load - .074f * trail, .21f + .085f * load - .127f * follow + .06f * trail),
                Support = Ease(.56f, .89f, t),
                Rotation = Turn(-pitch - 27 * retrieveLift + 1.3f * line, 7 * load, 180),
                Bend = (flex - 13 * retrieveLift) * Rad
            };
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
            if (wet < 0f) return ToolMotion.ReleaseTilt - 30f * (1f - MathF.Cos(MathF.PI * seconds / Duration)) * .5f;
            return (ToolMotion.ReleaseTilt - 30f) * MathF.Exp(-wet * 5.1f) * MathF.Cos(wet * 15f) + 3f * MathF.Sin(wet * 4.4f);
        }
    }
}
