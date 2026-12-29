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

        [Test]
        public void RescuerSupportsTheBackBeforePivotingAndTransfersTheWeightToBothHands()
        {
            Assert.That(MotionKeys.BackSupport(0f), Is.Zero);
            Assert.That(MotionKeys.BackSupport(.27f), Is.EqualTo(1f));
            Assert.That(MotionKeys.RescueYaw(.42f), Is.EqualTo(-160f));
            Assert.That(MotionKeys.RescueYaw(.56f), Is.InRange(-105f, -65f));
            Assert.That(MotionKeys.RescueYaw(.72f), Is.Zero);
            Assert.That(MotionKeys.BackSupport(.55f), Is.Zero);
            Assert.That(MotionKeys.ShoulderContact(.74f, true), Is.GreaterThan(0f));
            Assert.That(MotionKeys.ThighContact(.74f, true), Is.Zero);
            foreach (bool limp in new[] { false, true })
            {
                for (int i = 0; i <= 100; i++)
                {
                    float phase = i * .01f;
                    var shoulders = MotionKeys.ShoulderContact(phase, limp);
                    var hands = MotionKeys.ThighContact(phase, limp);
                    Assert.That(shoulders, Is.GreaterThanOrEqualTo(hands));
                    if (i < 55) Assert.That(shoulders, Is.Zero);
                    if (i >= 85) Assert.That(hands, Is.EqualTo(1f));
                }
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
                if (i <= (limp ? 44 : 35)) Assert.That(p.Seat, Is.Zero);
                if (i >= (limp ? 74 : 63)) Assert.That(p.Seat, Is.EqualTo(1));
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
