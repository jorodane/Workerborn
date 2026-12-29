using System;
using System.Numerics;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class ToolMotionTests
    {
        private static readonly Vector3 Edge = new(.001f, .1414f, .3203f);
        private static readonly Vector3 Bark = new(.0893f, ToolMotion.FellHeight, ToolMotion.FellDistance + .02223f);
        private static readonly Vector3 Log = new(0, .4f, ToolMotion.SplitDistance);

        private static ToolPose Fell(float t) => ToolMotion.Axe(t, .5f, false, Bark, Edge);
        private static ToolPose Split(float t) => ToolMotion.Axe(t, .52f, true, Log, Edge);

        [TestCase(false)]
        [TestCase(true)]
        public void RightHandGuidesAndSlidesToTheLeftHandWithoutCrossing(bool split)
        {
            var pose = split ? (Func<float, ToolPose>)Split : Fell;
            float hit = split ? .52f : .5f;
            float Gap(float t) => Vector3.Distance(pose(t).Hand(true), pose(t).Hand(false));
            Assert.That(Gap(.31f), Is.GreaterThan(.19f));
            Assert.That(Gap(hit), Is.InRange(.095f, .115f));
            Assert.That(pose(.31f).FrontGrip - pose(hit).FrontGrip, Is.GreaterThan(.1f));
            Assert.That(pose(.31f).RearGrip - pose(hit).RearGrip, Is.GreaterThan(.01f));
            for (int i = 0; i <= 100; i++)
            {
                var p = pose(.01f * i);
                Assert.That(p.FrontGrip, Is.InRange(.04f, .18f));
                Assert.That(p.RearGrip, Is.InRange(-.06f, -.03f));
                Assert.That(p.FrontGrip - p.RearGrip, Is.GreaterThan(.09f));
                Assert.That(p.LeftFoot.Y, Is.GreaterThanOrEqualTo(0));
                Assert.That(p.RightFoot, Is.EqualTo(pose(0).RightFoot));
            }
            Assert.That(Vector3.Distance(pose(0).Grip, pose(1).Grip), Is.LessThan(.0001f));
            Assert.That(Vector3.Distance(pose(hit).Edge(Edge), split ? Log : Bark), Is.LessThan(.0001f));
        }

        [Test]
        public void FellingPushesTheFrontHandAndPullsTheButtAcrossTheHip()
        {
            var wind = Fell(.28f);
            var side = Fell(.4f);
            var entry = Fell(.46f);
            var cut = Fell(.5f);
            // The left hand follows the turning chest. Measure the reach
            // across the body in that frame, not relative to the tree.
            var angles = wind.Torso * (MathF.PI / 180);
            var chest = Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z);
            var left = Vector3.Transform(wind.Hand(false) - wind.Pelvis, Quaternion.Inverse(chest));
            Assert.That(left.X, Is.LessThan(.11f));
            Assert.That(wind.Edge(Edge).Z, Is.LessThan(-.40f));
            Assert.That(side.Hand(true).X, Is.GreaterThan(.4f));
            Assert.That(cut.Hand(true).Z - wind.Hand(true).Z, Is.GreaterThan(.6f));
            Assert.That(cut.Hand(false).X - wind.Hand(false).X, Is.LessThan(-.22f));
            Assert.That(cut.Hand(false).X - entry.Hand(false).X, Is.LessThan(-.10f));
            Assert.That(cut.Hand(true).Z, Is.GreaterThan(entry.Hand(true).Z));
            Assert.That(Fell(.55f).Pelvis.Y, Is.LessThan(cut.Pelvis.Y));
        }

        [TestCase(.1414f, .3203f)]
        [TestCase(.1003f, .2892f)]
        public void BladeCrossesTheSideOfTheTreeAtCutHeight(float depth, float length)
        {
            var edge = new Vector3(0, depth, length);
            Vector3 Bit(float t) => ToolMotion.Axe(t, .5f, false, Bark, edge).Edge(edge);
            Assert.That(Bit(0).Y, Is.EqualTo(Bit(.5f).Y).Within(.001f));
            Assert.That(Bit(0).Y, Is.GreaterThan(.8f));
            Assert.That(Bit(.5f).Z - Bit(0).Z, Is.InRange(.025f, .06f));
            float reversal = Vector3.Distance(Bit(.30f), Bit(.32f));
            Assert.That(reversal, Is.InRange(.005f, .042f));
            Assert.That(Vector3.Distance(Bit(.44f), Bit(.46f)), Is.GreaterThan(reversal * 4));
            var previous = Bit(.44f);
            Assert.That(previous.X - Bark.X, Is.GreaterThan(.41f));
            for (int i = 45; i <= 50; i++)
            {
                var next = Bit(i * .01f);
                if (i >= 46) Assert.That(next.Y, Is.EqualTo(Bark.Y).Within(.017f));
                Assert.That(next.X, Is.LessThan(previous.X - .04f));
                previous = next;
            }
            Assert.That(Vector3.Distance(previous, Bark), Is.LessThan(.0001f));
        }

        [Test]
        public void SplitGathersSpeedAndTheTorsoFollowsTheBit()
        {
            Vector3 Bit(float t) => Split(t).Edge(Edge);
            Assert.That(Split(.46f).Hand(true).Z - Split(.32f).Hand(true).Z, Is.GreaterThan(.37f));
            Assert.That(Split(.52f).Pelvis.Z, Is.LessThan(Split(0).Pelvis.Z - .04f));
            Assert.That(Split(.52f).Pelvis.Y, Is.LessThan(Split(.32f).Pelvis.Y - .24f));
            Assert.That(Bit(.26f).Y, Is.GreaterThan(1.69f));
            Assert.That(Bit(.32f).Z, Is.LessThan(-.23f));
            Assert.That(Bit(.32f).Y, Is.LessThan(Bit(.26f).Y - .065f));
            Assert.That(Bit(.32f).Y, Is.GreaterThan(1.58f));
            Assert.That(Bit(.48f).Z, Is.GreaterThan(Bit(.52f).Z + .04f));
            Assert.That(Bit(.50f).Y - Bit(.52f).Y, Is.GreaterThan(.29f));
            float apexSpeed = Vector3.Distance(Bit(.32f), Bit(.34f));
            float impactSpeed = Vector3.Distance(Bit(.50f), Bit(.52f));
            Assert.That(impactSpeed, Is.GreaterThan(6f * apexSpeed));
            Assert.That(Split(.56f).Torso.X, Is.GreaterThan(Split(.52f).Torso.X));
            Assert.That(Bit(.56f).Y, Is.GreaterThan(Bit(.52f).Y));
        }

        [TestCase(.2f, .6f)]
        [TestCase(.28f, .68f)]
        [TestCase(.4f, .74f)]
        public void SplitAdaptsToTheShorterBitWithoutSlidingTheFeet(float height, float distance)
        {
            var target = new Vector3(0, height, distance);
            var shortBit = new Vector3(0, .1003f, .2892f);
            ToolPose At(float t) => ToolMotion.Axe(t, .52f, true, target, shortBit);
            var standard = ToolMotion.Axe(.52f, .52f, true, target, Edge);
            var cut = At(.52f);
            Assert.That(Vector3.Distance(cut.Edge(shortBit), target), Is.LessThan(.0001f));
            Assert.That(cut.LeftFoot, Is.EqualTo(At(.43f).LeftFoot));
            Assert.That(cut.RightFoot, Is.EqualTo(At(0).RightFoot));
            if (distance >= ToolMotion.SplitDistance)
                Assert.That(cut.Pelvis.Z, Is.GreaterThan(standard.Pelvis.Z + .03f));
            Assert.That(Vector3.Distance(At(0).Pelvis, At(1).Pelvis), Is.LessThan(.0001f));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void BothHandsStayInReachWithoutTwistingThroughTheHaft(bool split, bool shortBit)
        {
            var edge = shortBit ? new Vector3(0, .1003f, .2892f) : Edge;
            float hit = split ? .52f : .5f;
            foreach (bool right in new[] { false, true })
            {
                var previous = Quaternion.Identity;
                for (int i = 0; i <= 100; i++)
                {
                    var pose = ToolMotion.Axe(i * .01f, hit, split, split ? Log : Bark, edge);
                    var q = CheckWrist(pose, right, split, false, shortBit ? .044f : .04f, i == (split ? 52 : 50));
                    if (i > 0) Assert.That(MathF.Abs(Quaternion.Dot(q, previous)), Is.GreaterThan(.98f));
                    previous = q;
                }
            }
        }

        [Test]
        public void KnifeAndRodClearTheForearmThroughTheReversal()
        {
            for (int i = 0; i <= 100; i++)
            {
                CheckWrist(ToolMotion.Cast(i * .01f, 0), true, false, true, .0435f, false);
                CheckWrist(ToolMotion.Thrust(i * .01f, .36f), true, false, true, .036f, i == 36);
            }
        }

        // Neutral P09 dimensions. Measure the wrist after subtracting the
        // rotated palm offset. Testing just the handle misses a broken wrist.
        private static Quaternion CheckWrist(ToolPose pose, bool right, bool split, bool single, float width, bool contact)
        {
            const float upper = .2016f, lower = .207f;
            float sign = right ? 1 : -1;
            Quaternion Turn(Vector3 degrees)
            {
                var a = degrees * (MathF.PI / 180);
                return Quaternion.CreateFromYawPitchRoll(a.Y, a.X, a.Z);
            }
            var shoulder = pose.Pelvis + Vector3.Transform(new Vector3(0, .0757f, 0), Turn(pose.Hips))
                + Vector3.Transform(new Vector3(sign * .1073f, .226f, -.0293f), Turn(pose.Torso));
            var pole = ToolMotion.ArmPole(pose, right, split);
            var axis = Vector3.Transform(Vector3.UnitZ, pose.Rotation);
            var palm = new Vector3(sign * width, .0571f, .002f);
            var point = pose.Hand(right);
            var q = single
                ? ToolMotion.SingleGrip(shoulder, point, axis, pole, upper, lower, palm, Vector3.UnitZ, Vector3.UnitY)
                : ToolMotion.Grasp(shoulder, point, axis, pole, upper, lower, palm);
            var wrist = point - Vector3.Transform(palm, q);
            float span = Vector3.Distance(wrist, shoulder);
            Assert.That(span, Is.LessThan(upper + lower));
            if (contact) Assert.That(span / (upper + lower), Is.GreaterThan(split ? .81f : .89f));
            var elbow = ToolMotion.Elbow(shoulder, wrist, pole, upper, lower);
            if (!single && !split)
            {
                // The wrist may be reachable through the ribcage. Test the
                // whole forearm segment in the rotating chest frame.
                var spine = pose.Pelvis + Vector3.Transform(new Vector3(0, .0757f, 0), Turn(pose.Hips));
                var inv = Quaternion.Inverse(Turn(pose.Torso));
                var start = Vector3.Transform(elbow - spine, inv);
                var line = Vector3.Transform(wrist - elbow, inv);
                start.Y = line.Y = 0;
                var nearest = start + line * Math.Clamp(-Vector3.Dot(start, line) / MathF.Max(.00001f, line.LengthSquared()), 0, 1);
                Assert.That(nearest.Length(), Is.GreaterThan(.11f));
            }
            var alignment = Vector3.Dot(Vector3.Normalize(wrist - elbow), Vector3.Transform(Vector3.UnitY, q));
            Assert.That(alignment, Is.GreaterThan(MathF.Cos(38 * MathF.PI / 180)));
            return q;
        }

        [Test]
        public void HipsLeadTheFellingSwingAndTheRearFootPivotsAroundItsPad()
        {
            var load = Fell(.28f);
            var push = Fell(.32f);
            var hit = Fell(.5f);
            Assert.That(load.Hips.Y - push.Hips.Y, Is.GreaterThan(4));
            Assert.That(load.Torso.Y - push.Torso.Y, Is.InRange(.2f, 2.0f));
            Assert.That(load.Pelvis.X - hit.Pelvis.X, Is.GreaterThan(.14f));
            Assert.That(load.RightKnee - hit.RightKnee, Is.GreaterThan(36));
            Assert.That(load.LeadHeel, Is.GreaterThan(6));
            Assert.That(hit.Heel, Is.GreaterThan(20));
            Assert.That(hit.Pivot, Is.LessThan(-18));
            Assert.That(hit.Torso.X, Is.InRange(-6f, 2f));
            Assert.That(hit.Pelvis.Z, Is.LessThanOrEqualTo(Fell(.46f).Pelvis.Z));
            var toe = new Vector3(0, -.0689f, .0738f);
            for (int i = 0; i <= 100; i++)
            {
                var p = Fell(i * .01f);
                var ankle = ToolMotion.Ankle(.092f, toe, p.Heel, p.Pivot);
                var shoe = Quaternion.CreateFromYawPitchRoll(p.Pivot * MathF.PI / 180, p.Heel * MathF.PI / 180, 0);
                var joint = ankle + Vector3.Transform(toe, shoe);
                Assert.That(Vector3.Distance(joint, toe + Vector3.UnitY * .092f), Is.LessThan(.0001f));
            }
        }

        [Test]
        public void FreeFootClearsTheFloorAndLandsBeforeTheToolArrives()
        {
            void Check(Func<float, ToolPose> pose, float swing, float contact, bool loop)
            {
                var start = pose(0);
                var mid = pose(swing);
                var hit = pose(contact);
                Assert.That(mid.LeftFoot.Y, Is.GreaterThan(.055f));
                Assert.That(mid.Pelvis.X, Is.GreaterThan(.045f));
                Assert.That(hit.LeftFoot.Z - start.LeftFoot.Z, Is.GreaterThan(.15f));
                Assert.That(hit.LeftFoot.Y, Is.Zero);
                Assert.That(hit.LeftFoot, Is.EqualTo(pose(contact - .02f).LeftFoot));
                Assert.That(hit.LeftFoot, Is.EqualTo(pose(contact + .045f).LeftFoot));
                if (loop) Assert.That(pose(1).LeftFoot, Is.EqualTo(start.LeftFoot));
                for (int i = 1; i <= 100; i++)
                {
                    var a = pose((i - 1) * .01f);
                    var b = pose(i * .01f);
                    if (a.LeftFoot.Y == 0 && b.LeftFoot.Y == 0) Assert.That(b.LeftFoot, Is.EqualTo(a.LeftFoot));
                    Assert.That(b.RightFoot, Is.EqualTo(start.RightFoot));
                }
            }
            Check(Fell, .255f, .5f, true);
            Check(Split, .255f, .52f, true);
            Check(t => ToolMotion.Thrust(t, .36f), .21f, .36f, true);
            Check(t => ToolMotion.Cast(t, 0), .23f, ToolMotion.Release, false);
            Assert.That(ToolMotion.Cast(1, 1).LeftFoot, Is.EqualTo(ToolMotion.Cast(0, 0).LeftFoot));
        }

        [Test]
        public void ContactArrestsTheBitWhileTheRestOfTheBodyAbsorbsTheLoad()
        {
            var contact = Fell(.5f);
            var settle = Fell(.54f);
            Assert.That(Vector3.Distance(contact.Edge(Edge), settle.Edge(Edge)), Is.LessThan(.0001f));
            Assert.That(contact.Pelvis.Y - settle.Pelvis.Y, Is.GreaterThan(.014f));
            Assert.That(contact.Torso.Y - settle.Torso.Y, Is.GreaterThan(2));
            Assert.That(contact.Hand(true).Z - contact.Pelvis.Z, Is.GreaterThan(.39f));
            Assert.That(Vector3.Distance(Fell(.30f).Hand(true), Fell(.32f).Hand(true)), Is.GreaterThan(.014f));
            Assert.That(Vector3.Distance(Fell(.30f).Hand(false), Fell(.32f).Hand(false)), Is.GreaterThan(.014f));
            Assert.That(Vector3.Distance(ToolMotion.Thrust(.36f,.36f).OffHand, ToolMotion.Thrust(.44f,.36f).OffHand), Is.GreaterThan(.06f));
            Assert.That(Vector3.Distance(ToolMotion.Cast(1, 0).Grip, ToolMotion.Cast(1, 0, .61f).Grip), Is.GreaterThan(.006f));
        }

        [Test]
        public void ShouldersTakeWeightBeforeThePassengerUnloadsEachFoot()
        {
            var brace = new MotionKeys.Passenger(.33f, false);
            var transfer = new MotionKeys.Passenger(.47f, false);
            Assert.That(brace.Shoulders, Is.EqualTo(1));
            Assert.That(brace.Seat, Is.Zero);
            Assert.That(brace.Dip, Is.GreaterThan(.98f));
            Assert.That(transfer.Push, Is.GreaterThan(.97f));
            Assert.That(transfer.Seat, Is.InRange(.3f, .5f));
            Assert.That(MotionKeys.PassengerFoot(.15f, true, false).step, Is.GreaterThan(.7f));
            Assert.That(MotionKeys.PassengerFoot(.15f, false, false).step, Is.Zero);
            Assert.That(MotionKeys.PassengerFoot(.442f, true, false).fold, Is.GreaterThan(.2f));
            Assert.That(MotionKeys.PassengerFoot(.442f, false, false).fold, Is.Zero);
            Assert.That(MotionKeys.PassengerFoot(.47f, false, false).toe, Is.EqualTo(1));
            for (int i = 0; i <= 100; i++)
            {
                float t = i * .01f;
                var first = MotionKeys.PassengerFoot(t, true, false);
                var second = MotionKeys.PassengerFoot(t, false, false);
                if (second.step > 0) Assert.That(first.step, Is.EqualTo(1), "Both feet are airborne during approach");
                var limp = new MotionKeys.Passenger(t, true);
                Assert.That(limp.Push + limp.Dip + limp.Approach, Is.Zero);
                Assert.That(MotionKeys.PassengerFoot(t, true, true).toe, Is.Zero);
            }
        }

        [Test]
        public void EmphasisKeepsClockOrderAndTheSamePoseWhenReversing()
        {
            void Check(Func<float, float> sample)
            {
                Assert.That(sample(0), Is.EqualTo(0).Within(.0001f));
                Assert.That(sample(1), Is.EqualTo(1).Within(.0001f));
                for (int i = 1; i <= 100; i++)
                    Assert.That(sample(i * .01f), Is.GreaterThan(sample((i - 1) * .01f)));
            }
            foreach (WorkerGesture gesture in Enum.GetValues(typeof(WorkerGesture))) Check(t => MotionKeys.Gesture(gesture, t));
            foreach (WorkerRestPose rest in Enum.GetValues(typeof(WorkerRestPose))) Check(t => MotionKeys.Rest(rest, t));
            foreach (ConversationGesture gesture in Enum.GetValues(typeof(ConversationGesture)))
                if (gesture != ConversationGesture.Point) Check(t => MotionKeys.Conversation(gesture, t));
            Check(MotionKeys.Sit);
            Check(MotionKeys.Gather);
            Check(MotionKeys.Turn);
            Check(MotionKeys.Rush);
            Check(t => MotionKeys.Windup(t) / MotionKeys.AnimalImpact);
            Assert.That(MotionKeys.Windup(.5f), Is.InRange(.08f, .12f));
            Assert.That(MotionKeys.Windup(1f), Is.EqualTo(.3f).Within(.0001f));
            for (int i = 0; i <= 100; i++)
            {
                float t = i * .01f;
                Assert.That(MotionKeys.Rest(WorkerRestPose.LieDown, t),
                    Is.EqualTo(1 - MotionKeys.Rest(WorkerRestPose.Wake, 1 - t)).Within(.0001f));
            }
        }

        [Test]
        public void LiftSupportsTheThighBeforeTheLegsDriveUp()
        {
            Assert.That(MotionKeys.Lift(.28f).squat, Is.GreaterThan(.94f));
            Assert.That(MotionKeys.Seat(.28f), Is.Zero);
            Assert.That(MotionKeys.Lift(.36f).hold, Is.GreaterThan(.89f));
            Assert.That(MotionKeys.Seat(.36f), Is.LessThan(.12f));
            Assert.That(MotionKeys.Seat(.61f), Is.GreaterThan(.98f));
            Assert.That(MotionKeys.Lift(.61f).squat, Is.GreaterThan(.99f));
            Assert.That(MotionKeys.Lift(.95f).squat, Is.Zero);
            Assert.That(MotionKeys.Lift(0).hold, Is.Zero);
        }

        [Test]
        public void FanningWaitsAtTheEmberBetweenTapsAndReleasesWhenFinished()
        {
            var stroke = new FanStroke { Ready = true };
            stroke.Advance(.09f);
            Assert.That(stroke.Weight, Is.InRange(.4f, .6f));
            stroke.Advance(.22f);
            for (int i = 0; i < 2; i++)
            {
                stroke.Tap();
                stroke.Advance(FanStroke.Seconds * .5f);
                Assert.That(stroke.Phase, Is.EqualTo(.5f).Within(.001f));
                stroke.Advance(1.1f);
                Assert.That(stroke.Weight, Is.EqualTo(1));
                Assert.That(stroke.Phase, Is.Zero);
            }
            stroke.Ready = false;
            stroke.Advance(.08f);
            Assert.That(stroke.Weight, Is.InRange(.4f, .6f));
            stroke.Advance(.12f);
            Assert.That(stroke.Weight, Is.Zero);
        }

        [Test]
        public void ASecondTapFinishesTheFirstStrokeBeforeStartingAnother()
        {
            var stroke = new FanStroke();
            stroke.Tap();
            stroke.Advance(FanStroke.Seconds * .27f);
            var high = MotionKeys.Fan(stroke.Phase);
            for (int i = 0; i < 8; i++) stroke.Tap();
            stroke.Advance(FanStroke.Seconds * .37f);
            var low = MotionKeys.Fan(stroke.Phase);
            Assert.That(low.pitch - high.pitch, Is.GreaterThan(70));
            Assert.That(MotionKeys.Fan(.82f).roll, Is.GreaterThan(low.roll + 30));
            Assert.That(high.height - low.height, Is.InRange(.05f, .1f));
            Assert.That(low.reach - high.reach, Is.InRange(.04f, .08f));
            stroke.Advance(FanStroke.Seconds * .57f);
            Assert.That(stroke.Phase, Is.EqualTo(.21f).Within(.001f));
            Assert.That(stroke.Weight, Is.EqualTo(1));
            stroke.Advance(FanStroke.Seconds * 1.5f);
            Assert.That(stroke.Weight, Is.Zero);
            Assert.That(stroke.Phase, Is.Zero);
        }

        [Test]
        public void ThrustRollsTheRearHeelWithoutLiftingThePads()
        {
            var idle = ToolMotion.Thrust(0, .36f);
            var reach = ToolMotion.Thrust(.36f, .36f);
            for (int i = 0; i <= 100; i++)
            {
                var p = ToolMotion.Thrust(.01f * i, .36f);
                if (i >= 34 && i <= 67) Assert.That(p.LeftFoot, Is.EqualTo(reach.LeftFoot));
                Assert.That(p.RightFoot, Is.EqualTo(idle.RightFoot));
                var toe = new Vector3(0, -.0689f, .0738f);
                var ankle = ToolMotion.Ankle(.092f, toe, p.Heel);
                var heelTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Heel * MathF.PI / 180f);
                var joint = ankle + Vector3.Transform(toe, heelTurn);
                Assert.That(Vector3.Distance(joint, toe + Vector3.UnitY * .092f), Is.LessThan(.0001f));
            }
            Assert.That(reach.Heel, Is.GreaterThan(18f));
            Assert.That(reach.Grip.Z - idle.Grip.Z, Is.GreaterThan(.4f));
            Assert.That(ToolMotion.Thrust(.42f, .36f).Pelvis.Z, Is.GreaterThan(reach.Pelvis.Z));
            Assert.That(ToolMotion.Thrust(1, .36f).Heel, Is.Zero);
        }

        [Test]
        public void KnifeRetractsBeforeTheLegsStraighten()
        {
            ToolPose At(float t) => ToolMotion.Thrust(t, .36f);
            var chamber = At(.14f);
            var hit = At(.36f);
            var guard = At(.56f);
            Assert.That(chamber.Grip.Z, Is.LessThan(.075f));
            Assert.That(chamber.OffHand.Y - chamber.Grip.Y, Is.GreaterThan(.2f));
            Assert.That(At(.28f).OffHand.Z, Is.LessThan(At(0).OffHand.Z - .1f));
            Assert.That(hit.Grip.Z - chamber.Grip.Z, Is.GreaterThan(.55f));
            Assert.That(hit.Grip.Z - guard.Grip.Z, Is.GreaterThan(.33f));
            Assert.That(guard.Pelvis.Y, Is.LessThanOrEqualTo(hit.Pelvis.Y));
            Assert.That(guard.Heel, Is.GreaterThan(20));
            Assert.That(At(1).Grip, Is.EqualTo(At(0).Grip));
        }

        private static Vector3 Tip(float t)
        {
            var p = ToolMotion.Cast(t, 0);
            var end = ToolMotion.RodPoint(new Vector3(.032f, ToolMotion.RodEnd, 0), p.Bend);
            return p.Edge(new Vector3(0, end.X, end.Y - .035f) * .42f);
        }

        [Test]
        public void BlankReboundsWithoutStretchingAndReleasesWhileMovingUpAndForward()
        {
            const float r = ToolMotion.Release;
            float peak = ToolMotion.Cast(.407f, 0).Bend;
            Assert.That(peak, Is.GreaterThan(1f));
            Assert.That(ToolMotion.Cast(.31f, 0).Grip.Z, Is.LessThan(-.12f));
            Assert.That(ToolMotion.Cast(r, 0).Support, Is.Zero);
            Assert.That(ToolMotion.Cast(.9f, 0).Support, Is.EqualTo(1));
            Assert.That(ToolMotion.Cast(r, 0).Bend, Is.LessThan(peak));
            Assert.That(ToolMotion.Cast(.60f, 0).Bend, Is.LessThan(0));
            Assert.That(ToolMotion.Cast(.71f, 0).Bend, Is.GreaterThan(0));
            Assert.That(ToolMotion.Cast(.9f, 0).Bend, Is.Zero);
            Assert.That(Tip(r).Y, Is.GreaterThan(2.6f));
            Assert.That(Tip(r+.01f).Y, Is.GreaterThan(Tip(r).Y));
            Assert.That(Tip(r+.01f).Z, Is.GreaterThan(Tip(r).Z + .12f));
            Assert.That(ToolMotion.Cast(.6f, 0).Grip.Z, Is.GreaterThan(ToolMotion.Cast(r, 0).Grip.Z));
            float length = 0;
            Vector3 last = Vector3.Zero;
            for (int i = 1; i <= 128; i++)
            {
                var next = ToolMotion.RodPoint(Vector3.UnitY * (ToolMotion.RodEnd * i / 128f), peak);
                length += Vector3.Distance(last, next);
                last = next;
            }
            Assert.That(length, Is.EqualTo(ToolMotion.RodEnd).Within(.001f));
        }

        [Test]
        public void FloatTrailsTheReversingTipAndKeepsAConstantLineToItsKnot()
        {
            const float r = ToolMotion.Release;
            Vector3 Float(float t) => Tip(t) + ToolMotion.Leader(t);
            for (int i = 0; i <= 90; i++)
            {
                float t = i * r / 90f;
                float tilt = ToolMotion.LeaderTilt(t) * MathF.PI / 180f;
                var axis = new Vector3(0, MathF.Cos(tilt), MathF.Sin(tilt));
                var line = ToolMotion.Leader(t) + axis * ToolMotion.KnotHeight;
                Assert.That(line.Length(), Is.EqualTo(.25f).Within(.0001f));
            }
            Assert.That(ToolMotion.Leader(.22f).X, Is.GreaterThan(.09f));
            Assert.That(Tip(.34f).Z, Is.GreaterThan(Tip(.32f).Z));
            Assert.That(Float(.34f).Z, Is.LessThan(Float(.32f).Z));
            Assert.That(Float(.36f).Y, Is.GreaterThan(Float(.32f).Y + .12f));
            var flight = new FloatFlight(Float(r), Vector3.UnitZ * 4.75f);
            var approach = Float(r) - Float(r - .01f);
            var departure = flight.Position(.01f) - Float(r);
            Assert.That(Vector3.Dot(Vector3.Normalize(approach), Vector3.Normalize(departure)), Is.GreaterThan(.98f));
            Assert.That(departure.Length() / approach.Length(), Is.InRange(.85f, 1.15f));
        }

        [TestCase(1.5f)]
        [TestCase(4.75f)]
        public void BobberDipsReboundsAndSettlesAtTheClickedPoint(float distance)
        {
            const float r = ToolMotion.Release;
            var start = Tip(r) + ToolMotion.Leader(r);
            var target = Vector3.UnitZ * distance;
            var f = new FloatFlight(start, target);
            Assert.That(f.Position(0), Is.EqualTo(start));
            Assert.That(f.Tilt(0), Is.EqualTo(ToolMotion.LeaderTilt(r)).Within(.001f));
            Assert.That(f.Position(.1f).Y, Is.GreaterThan(start.Y));
            Assert.That(f.Position(.1f).Z, Is.GreaterThan(start.Z + (target.Z - start.Z) * .16f));
            float hit = f.Duration;
            Assert.That(f.PlaybackRate(3f), Is.EqualTo(1));
            Assert.That(f.PlaybackRate(.12f) * .12f, Is.GreaterThan(hit + .2f));
            Assert.That(Vector3.Distance(f.Position(hit - .0001f), f.Position(hit)), Is.LessThan(.002f));
            Assert.That(f.Position(hit + .07f).Y, Is.LessThan(-.04f));
            Assert.That(f.Position(hit + .23f).Y, Is.GreaterThan(.025f));
            Assert.That(MathF.Abs(f.Tilt(hit + .8f)), Is.LessThan(5));
            Assert.That(Vector3.Distance(f.Position(hit + 1f), target), Is.LessThan(.025f));
        }
    }
}
