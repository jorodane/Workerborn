using System;
using System.Numerics;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class ToolMotionTests
    {
        [Test]
        public void EveryPunchExceptTheLastCanFollowIt()
        {
            var random = new Random(8791);
            for (int previous = 0; previous <= 4; previous++)
            {
                var seen = new bool[5];
                for (int i = 0; i < 300; i++)
                {
                    int next = MotionKeys.NextPunch(4, previous, random);
                    Assert.That(next, Is.InRange(1, 4));
                    seen[next] = true;
                }
                for (int id = 1; id <= 4; id++)
                    Assert.That(seen[id], Is.EqualTo(id != previous), $"Previous {previous}, candidate {id}");
            }

            Assert.That(MotionKeys.NextPunch(0, 0, random), Is.Zero);
            Assert.That(MotionKeys.NextPunch(1, 1, random), Is.EqualTo(1));
            Assert.That(MotionKeys.NextPunch(2, 1, random), Is.EqualTo(2));
            Assert.That(MotionKeys.NextPunch(2, 2, random), Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BothGripsAreLoadedBeforeTheCarrierClipFadesCompletelyOut(bool limp)
        {
            float start = MotionKeys.CarryBlendStart(limp);
            Assert.That(MotionKeys.CarrierClipWeight(0f, limp), Is.Zero);
            Assert.That(MotionKeys.CarrierClipWeight(start, limp), Is.EqualTo(1f));
            Assert.That(MotionKeys.CarrierClipWeight(1f, limp), Is.Zero);
            foreach (bool left in new[] { true, false })
            {
                Assert.That(MotionKeys.ForearmGrip(start, left), Is.Zero);
                Assert.That(MotionKeys.ShoulderContact(start, limp, left), Is.EqualTo(1f));
                Assert.That(MotionKeys.ThighContact(start, limp, left), Is.EqualTo(1f));
            }
        }

        [Test]
        public void SideEntryLoadsTheRightShoulderBeforeTheLeftAndReleasesInReverse()
        {
            float At(int frame) => frame / MotionKeys.RescueFrames;
            Assert.That(MotionKeys.RescueDuration(0f, false), Is.EqualTo(4.8f));
            Assert.That(MotionKeys.RescueYaw(At(56)), Is.EqualTo(103f));
            Assert.That(MotionKeys.RescueYaw(At(68)), Is.InRange(35f, 65f));
            Assert.That(MotionKeys.RescueYaw(At(79)), Is.Zero);
            Assert.That(MotionKeys.ForearmGrip(At(30), false), Is.Zero);
            Assert.That(MotionKeys.ForearmGrip(At(32), false), Is.InRange(.01f, .99f));
            Assert.That(MotionKeys.ForearmGrip(At(34), false), Is.EqualTo(1f));
            Assert.That(MotionKeys.ForearmGrip(At(62), true), Is.Zero);
            Assert.That(MotionKeys.ShoulderContact(At(83), true, false), Is.EqualTo(1f));
            Assert.That(MotionKeys.ShoulderContact(At(83), true, true), Is.Zero);
            Assert.That(MotionKeys.ForearmGrip(At(83), true), Is.Zero);
            Assert.That(MotionKeys.ForearmGrip(At(85), true), Is.InRange(.01f, .99f));
            Assert.That(MotionKeys.ForearmGrip(At(88), true), Is.EqualTo(1f));
            Assert.That(MotionKeys.ShoulderContact(At(92), true, true), Is.Zero);
            Assert.That(MotionKeys.ShoulderContact(At(98), true, true), Is.EqualTo(1f));
            Assert.That(MotionKeys.ForearmGrip(At(104), true), Is.Zero);
            Assert.That(MotionKeys.ThighContact(At(101), true, false), Is.Zero);
            Assert.That(MotionKeys.ThighContact(At(106), true, false), Is.EqualTo(1f));
            Assert.That(MotionKeys.ThighContact(At(116), true, true), Is.Zero);
            Assert.That(MotionKeys.ThighContact(At(121), true, true), Is.EqualTo(1f));
            Assert.That(MotionKeys.RescueDuration(At(50), true), Is.GreaterThan(MotionKeys.RescueDuration(.8f, true)));
            foreach (bool left in new[] { true, false })
            {
                Assert.That(MotionKeys.ForearmGrip(0f, left), Is.Zero);
                Assert.That(MotionKeys.ForearmGrip(1f, left), Is.Zero);
                for (int i = 0; i <= 1000; ++i)
                {
                    float phase = i / 1000f;
                    float elbow = MotionKeys.ShoulderContact(phase, true, left);
                    if (phase >= At(left ? 88 : 34))
                        Assert.That(Math.Max(MotionKeys.ForearmGrip(phase, left), elbow), Is.EqualTo(1f),
                            $"Lost support at {phase} (left={left})");
                    if (phase < .55f) Assert.That(MotionKeys.ShoulderContact(phase, false, left), Is.Zero);
                    foreach (bool limp in new[] { true, false })
                    {
                        float hand = MotionKeys.ThighContact(phase, limp, left);
                        Assert.That(MotionKeys.ShoulderContact(phase, limp, left), Is.GreaterThanOrEqualTo(hand));
                        if (phase >= MotionKeys.Seated) Assert.That(hand, Is.EqualTo(1f));
                    }
                }
            }
        }

        [Test]
        public void LeftWristMustSwingPastTheShoulderBeforeItCanBeCaught()
        {
            Assert.That(MotionKeys.IncomingWrist(-.16f), Is.Zero);
            Assert.That(MotionKeys.IncomingWrist(0f), Is.Zero);
            Assert.That(MotionKeys.IncomingWrist(.08f), Is.InRange(.01f, .99f));
            Assert.That(MotionKeys.IncomingWrist(.16f), Is.EqualTo(1f));
        }

        [TestCase(0f, .42f)]
        [TestCase(.42f, 0f)]
        [TestCase(.42f, .42f)]
        public void RescuePivotStaysOnSoilWhileTheOutsideBootClearsTheMat(float here, float there)
        {
            float At(int frame) => MotionKeys.OutsideBootLoad(frame / MotionKeys.RescueFrames);
            Assert.That(At(54), Is.EqualTo(1f));
            Assert.That(At(60), Is.InRange(.01f, .99f));
            Assert.That(At(63), Is.Zero);
            Assert.That(At(71), Is.Zero);
            Assert.That(At(78), Is.InRange(.01f, .99f));
            Assert.That(At(80), Is.EqualTo(1f));
            Assert.That(MotionKeys.RescueSnowLoad(MotionKeys.Seated), Is.Zero);
            Assert.That(MotionKeys.RescueSnowLoad(128f / MotionKeys.RescueFrames), Is.InRange(.01f, .99f));
            Assert.That(MotionKeys.RescueSnowLoad(135f / MotionKeys.RescueFrames), Is.EqualTo(1f));
            for (int i = 0; i <= 1000; ++i)
            {
                float t = i / 1000f;
                var stance = new MotionKeys.RescueStance(t);
                float load = MotionKeys.RescueSnowLoad(t);
                if (t <= .08f) Assert.That(load, Is.EqualTo(1f));
                float rise = (there - here) * (1f - load);
                float pelvis = here - here * load + rise * stance.Shift;
                Assert.That(pelvis - stance.LegReach(here, there, load), Is.EqualTo(0f).Within(.00001f));
                // The return steps and the standing load have distinct timing.
                if (t >= 29f / MotionKeys.RescueFrames && t <= MotionKeys.Seated)
                    Assert.That(load, Is.Zero);
                if (t >= 29f / MotionKeys.RescueFrames && t <= 119f / MotionKeys.RescueFrames)
                    Assert.That(pelvis, Is.EqualTo(there).Within(.00001f));
            }
        }

        [TestCase(.27f)]
        [TestCase(.68f)]
        [TestCase(.97f)]
        [TestCase(CarryLanding.MaxDistance)]
        public void RescueStepsShareTheSameOffsetUntilTheLastFootfall(float distance)
        {
            float approach = MotionKeys.RescueSpacing - distance;
            for (int i = 0; i <= 1000; ++i)
            {
                float t = i / 1000f;
                var stance = new MotionKeys.RescueStance(t);
                if (t <= 8f / MotionKeys.RescueFrames) Assert.That(stance.Shift - stance.Split, Is.Zero);
                if (t >= .20f && t <= 119f / MotionKeys.RescueFrames)
                {
                    Assert.That(stance.Shift, Is.EqualTo(1f));
                    Assert.That(stance.Split, Is.Zero);
                }
                if (t >= .20f && t <= 129f / MotionKeys.RescueFrames)
                    Assert.That(stance.Shift - stance.Split, Is.EqualTo(1f).Within(.00001f));
                if (t >= 128f / MotionKeys.RescueFrames)
                    Assert.That(stance.Shift + stance.Split, Is.Zero);
                if (t >= 139f / MotionKeys.RescueFrames) Assert.That(stance.Shift, Is.Zero);
                // The FBX cancels its 38 cm root spacing as gameplay roots merge.
                float passenger = (MotionKeys.RescueSpacing - distance) * (1f - stance.Seat)
                    + approach * stance.SharedStep;
                float helper = approach * stance.Shift;
                if (t >= .20f) Assert.That(passenger, Is.EqualTo(helper).Within(.00001f));
                if (t <= 90f / MotionKeys.RescueFrames) Assert.That(passenger, Is.EqualTo(approach).Within(.00001f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PickupAndLowerUseTheSameRootPathWithoutMovingTheRestingPassenger(bool limp)
        {
            float lastSeat = 0;
            for (int i = 0; i <= 100; i++)
            {
                var p = new MotionKeys.Passenger(i * .01f, limp);
                var reverse = new MotionKeys.Passenger(1f - (100 - i) * .01f, limp);
                Assert.That(p.Seat, Is.GreaterThanOrEqualTo(lastSeat));
                Assert.That(reverse.Seat, Is.EqualTo(p.Seat).Within(.00001f));
                if (limp) Assert.That(p.Approach, Is.Zero);
                else if (p.Seat > 0) Assert.That(p.Approach, Is.EqualTo(1));
                if (i <= (limp ? 62 : 35)) Assert.That(p.Seat, Is.Zero);
                if (i >= (limp ? 85 : 63)) Assert.That(p.Seat, Is.EqualTo(1));
                lastSeat = p.Seat;
            }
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
            Assert.That(stroke.Phase, Is.EqualTo(.27f).Within(.001f));
            for (int i = 0; i < 8; i++) stroke.Tap();
            stroke.Advance(FanStroke.Seconds * .37f);
            Assert.That(stroke.Phase, Is.EqualTo(.64f).Within(.001f));
            stroke.Advance(FanStroke.Seconds * .57f);
            Assert.That(stroke.Phase, Is.EqualTo(.21f).Within(.001f));
            Assert.That(stroke.Weight, Is.EqualTo(1));
            stroke.Advance(FanStroke.Seconds * 1.5f);
            Assert.That(stroke.Weight, Is.Zero);
            Assert.That(stroke.Phase, Is.Zero);
        }

        [Test]
        public void BlankReboundsWithoutStretchingWhileTheLineIsReleased()
        {
            float peak = FishingTackle.Flex(.331f, 0);
            Assert.That(peak, Is.GreaterThan(1f));
            Assert.That(FishingTackle.Flex(FishingTackle.Release, 0), Is.LessThan(peak));
            Assert.That(FishingTackle.Flex(.469f, 0), Is.LessThan(0));
            Assert.That(FishingTackle.Flex(.574f, 0), Is.GreaterThan(0));
            Assert.That(FishingTackle.Flex(.9f, 0), Is.Zero);
            float length = 0;
            Vector3 last = Vector3.Zero;
            for (int i = 1; i <= 128; i++)
            {
                var next = FishingTackle.RodPoint(Vector3.UnitY * (FishingTackle.RodEnd * i / 128f), peak);
                length += Vector3.Distance(last, next);
                last = next;
            }
            Assert.That(length, Is.EqualTo(FishingTackle.RodEnd).Within(.001f));
        }

        [Test]
        public void FloatTrailsTheReversingTipAndKeepsAConstantLineToItsKnot()
        {
            const float r = FishingTackle.Release;
            for (int i = 0; i <= 90; i++)
            {
                float t = i * r / 90f;
                float tilt = FishingTackle.LeaderTilt(t) * MathF.PI / 180f;
                var axis = new Vector3(0, MathF.Cos(tilt), MathF.Sin(tilt));
                var line = FishingTackle.Leader(t) + axis * FishingTackle.KnotHeight;
                Assert.That(line.Length(), Is.EqualTo(.25f).Within(.0001f));
            }
            Assert.That(FishingTackle.Leader(.22f).X, Is.GreaterThan(.09f));
        }

        [TestCase(1.5f)]
        [TestCase(4.75f)]
        public void BobberDipsReboundsAndSettlesAtTheClickedPoint(float distance)
        {
            const float r = FishingTackle.Release;
            var start = new Vector3(.13f, 2.41f, .53f) + FishingTackle.Leader(r);
            var target = Vector3.UnitZ * distance;
            var f = new FloatFlight(start, target);
            Assert.That(f.Position(0), Is.EqualTo(start));
            Assert.That(f.Tilt(0), Is.EqualTo(FishingTackle.LeaderTilt(r)).Within(.001f));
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
