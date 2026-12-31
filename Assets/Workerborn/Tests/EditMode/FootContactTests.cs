using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class FootContactTests
    {
        [Test]
        public void SoftGroundRequiresKneeDepthAndReleasesAfterAShallowMargin()
        {
            Assert.That(SoftGround.Sinks(.39f, false, false), Is.False);
            Assert.That(SoftGround.Sinks(.40f, false, false), Is.True);
            Assert.That(SoftGround.Sinks(.38f, true, false), Is.True);
            Assert.That(SoftGround.Sinks(.36f, true, false), Is.False);
            Assert.That(SoftGround.Sinks(.8f, true, true), Is.False);
            Assert.That(SoftGround.Sinks(.8f, false, true), Is.False);
        }

        [Test]
        public void DeepStepsSettleOnBothFeetAndAdvanceWithTheRaisedKnee()
        {
            const float pace = SoftGround.MaxMeanSpeed;
            const float frame = 1f / 30f;
            Assert.That(SoftGround.PushOffPhase * SoftGround.StrideSeconds, Is.EqualTo(8f * frame).Within(.00001f));
            foreach (double plant in new[] { 0d, .5d })
            {
                float Speed(int at, int frames = 1) =>
                    SoftGround.StepSpeed(pace, plant + at / 48d, frame * frames);
                Assert.That(Speed(0, 8), Is.Zero.Within(.00001f), "Wait for the support leg to take the load.");
                Assert.That(Speed(8), Is.Positive);
                Assert.That(Speed(10), Is.GreaterThan(Speed(8)));
                Assert.That(Speed(14), Is.EqualTo(1.71f).Within(.001f));
                Assert.That(Speed(17), Is.EqualTo(Speed(14)).Within(.001f));
                Assert.That(Speed(21), Is.LessThan(Speed(17)));
                Assert.That(Speed(23), Is.LessThan(Speed(21)));
                Assert.That(Speed(0, 24) * frame * 24f, Is.EqualTo(.57f).Within(.0001f));
            }
        }

        [TestCase(SoftGround.MaxMeanSpeed, 30)]
        [TestCase(SoftGround.MaxMeanSpeed * .9f, 60)]
        [TestCase(.5f, 144)]
        public void DeepStepsCoverTheSameDistanceAcrossFramesAndLoopSeams(float pace, int fps)
        {
            double phase = .437;
            double total = 0;
            int resting = 0;
            float duration = SoftGround.StrideLength / pace;
            int frames = (int)System.Math.Ceiling(fps * duration);
            float dt = duration / frames;
            for (int i = 0; i < frames; ++i)
            {
                float speed = SoftGround.StepSpeed(pace, phase, dt);
                Assert.That(speed, Is.InRange(0f, 2.401f * pace));
                if (speed == 0f) resting++;
                total += speed * dt;
                phase = (phase + 1d / frames) % 1d;
            }
            // A frame crossing either end of a hold may include some motion.
            Assert.That(resting, Is.InRange(frames / 3 - 2, frames / 3));
            Assert.That(total, Is.EqualTo(SoftGround.StrideLength).Within(.0001));
            Assert.That(SoftGround.StepSpeed(pace, phase, 0f), Is.Zero);
            Assert.That(SoftGround.StepSpeed(0f, phase, dt), Is.Zero);
        }

        [Test]
        public void ACollapsingBodyStopsAtTheSnowWithoutRisingAgain()
        {
            const float depth = SnowCover.FullDepth;
            float last = float.MaxValue;
            foreach (float height in new[] { .92f, .71f, .55f, .37f, .22f, .22f })
            {
                float hips = depth + height - SnowCover.RestSink(depth, height, 1f);
                Assert.That(hips, Is.LessThanOrEqualTo(last + .0001f));
                Assert.That(hips, Is.GreaterThanOrEqualTo(depth + .2199f));
                last = hips;
            }
            Assert.That(SnowCover.RestSink(0f, .9f, 1f), Is.Zero);
        }

        [Test]
        public void SnowThinsOnSlopesAndCannotSettleOnCliffs()
        {
            Assert.That(SnowCover.Retention(.1f), Is.EqualTo(1f));
            Assert.That(SnowCover.Retention(.4f), Is.InRange(.1f, .9f));
            Assert.That(SnowCover.Retention(.6f), Is.LessThan(SnowCover.Retention(.4f)));
            Assert.That(SnowCover.Retention(1f), Is.Zero);
        }

        [Test]
        public void WeightTransfersAtTheMovingBootWithoutDeepeningItsFirstContact()
        {
            var ground = new GroundPressure();
            void Press(float x, float heel, float toe, float t) =>
                ground.Press(x, -.082f, x, .082f, heel, toe, 1, true, FootingSurface.Snow, t, 2);
            float Depth(float x, float z, float t) => ground.Compression(x, z, FootingSurface.Snow, t);
            Press(0, .12f, 0f, 1f);
            Press(.24f, 1f, 1f, 1.1f);
            Press(.24f, 0f, .3f, 1.2f);
            Assert.That(Depth(0, -.0625f, 1.2f), Is.EqualTo(.12f).Within(.01f));
            Assert.That(Depth(0, .0625f, 1.2f), Is.Zero);
            Assert.That(Depth(.24f, -.0625f, 1.2f), Is.EqualTo(1f));
            Assert.That(Depth(.24f, .0625f, 1.2f), Is.EqualTo(1f));
            Assert.That(Depth(.12f, 0, 1.2f), Is.Zero);
            Assert.That(Depth(.24f, -.0625f, 2.7f), Is.InRange(.45f,.55f));
            Assert.That(Depth(.24f, -.0625f, 3.2f), Is.Zero);
        }

        [Test]
        public void ThePressureMapFollowsWorldCoordinatesAndClearsThawedSnow()
        {
            var ground = new GroundPressure();
            var data = new byte[2 * GroundPressure.Size * GroundPressure.Size];
            ground.Press(-2, .918f, -2, 1.082f, 1, 0, 1, true, FootingSurface.Snow, 1, 3);
            ground.Write(data, -256, 0, 1, (_, _) => 1f);
            Assert.That(data[(60 * GroundPressure.Size + 128) * 2], Is.EqualTo(255));
            ground.Write(data, -288, 32, 1, (_, _) => 1f);
            Assert.That(data[(28 * GroundPressure.Size + 160) * 2], Is.EqualTo(255));
            Assert.That(data[(60 * GroundPressure.Size + 128) * 2], Is.Zero);
            ground.Write(data, -288, 32, 1, (_, _) => 0f);
            Assert.That(ground.Active, Is.False);
            Assert.That(data[(28 * GroundPressure.Size + 160) * 2], Is.Zero);
        }

        [Test]
        public void RotatedSolesLoadOnlyTheLowerPadAndRespectTheGroundMaterial()
        {
            var ground = new GroundPressure();
            var data = new byte[2 * GroundPressure.Size * GroundPressure.Size];
            void Step(FootingSurface kind, float load) =>
                ground.Press(-.082f, 0, .082f, 0, 0, load, 1, false, kind, 0, 2);
            Step(FootingSurface.Water, 1);
            Step(FootingSurface.Firm, 1);
            Step(FootingSurface.Snow, 0);
            Assert.That(ground.Active, Is.False);
            Step(FootingSurface.Mud, 1);
            ground.Write(data, -16, -16, .1f, (_, _) => 0f);
            int toe = (16 * GroundPressure.Size + 20) * 2;
            int heel = (16 * GroundPressure.Size + 12) * 2;
            Assert.That(data[heel], Is.Zero);
            Assert.That(data[toe], Is.EqualTo(255));
            // Check the decoded mud depth to half of one pressure-map step.
            Assert.That(data[toe + 1] * SnowCover.FullDepth / 255f,
                Is.EqualTo(.009f).Within(SnowCover.FullDepth / 510f));
            Assert.That(ground.Compression(.0625f, 0, FootingSurface.Snow, .1f), Is.Zero);
        }

        [TestCase(1, 1)]
        [TestCase(-1, -1)]
        [TestCase(-1, 1)]
        [TestCase(1, -1)]
        public void GrassKeepsItsDirectionAndRecoversWhenTheWindowScrolls(int sx, int sz)
        {
            var flow = new SurfaceFlow();
            flow.Centre(0, 0);
            flow.Disturb(0, 0, .8f * sx, -.5f * sz, 0);
            flow.Advance(SurfaceFlow.Step);
            int Offset() => (-flow.Z0 * SurfaceFlow.Size - flow.X0) * 4;
            int first = Offset();
            int bend = (flow.Pixels[first] - 128) * sx;
            Assert.That(bend, Is.GreaterThan(60));
            Assert.That((flow.Pixels[first + 1] - 128) * sz, Is.LessThan(0));
            flow.Centre(sx * 2, sz * 3);
            flow.Advance(SurfaceFlow.Step);
            Assert.That((flow.Pixels[Offset()] - 128) * sx, Is.InRange(1, bend - 1));
            Assert.That(flow.Pixels[first], Is.EqualTo(128));
            Assert.That(flow.Pixels[Offset() + 2], Is.EqualTo(128));
            for (int i = 0; i < 60; i++) flow.Advance(SurfaceFlow.Step);
            Assert.That(flow.Pixels[Offset()], Is.EqualTo(128));
            Assert.That(flow.Active, Is.False);
        }

        [Test]
        public void WaterDisturbancesPropagateDampAndDoNotWrapAfterTeleport()
        {
            var flow = new SurfaceFlow();
            flow.Centre(0, 0);
            flow.Disturb(0, 0, 0, 0, .8f);
            int centre = (-flow.Z0 * SurfaceFlow.Size - flow.X0) * 4;
            int far = centre + 4 * 4 + 2;
            flow.Advance(SurfaceFlow.Step);
            Assert.That(flow.Pixels[centre + 2], Is.LessThan(128));
            Assert.That(flow.Pixels[far], Is.EqualTo(128));
            for (int i = 0; i < 6; i++) flow.Advance(SurfaceFlow.Step);
            Assert.That(flow.Pixels[far], Is.Not.EqualTo(128));
            Assert.That(flow.Pixels[centre], Is.EqualTo(128));
            for (int i = 0; i < 95; i++) flow.Advance(SurfaceFlow.Step);
            Assert.That(flow.Pixels[far], Is.EqualTo(128));
            Assert.That(flow.Active, Is.False);
            flow.Disturb(0, 0, 0, 0, 1);
            flow.Centre(85, -50);
            flow.Advance(SurfaceFlow.Step);
            Assert.That(flow.Pixels[centre + 2], Is.EqualTo(128));
        }

        [Test]
        public void SurfaceCompressionFollowsActualSolePenetration()
        {
            float snow = FootContact.Depth(FootingSurface.Snow);
            float mud = FootContact.Depth(FootingSurface.Mud);
            Assert.That(FootContact.Compression(snow, snow + .01f), Is.Zero);
            Assert.That(FootContact.Compression(snow, .21f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(FootContact.Compression(mud, .0225f), Is.Zero);
            Assert.That(FootContact.Compression(mud, -.001f), Is.EqualTo(1f));
            Assert.That(FootContact.Compression(0f, .0001f), Is.Zero);
        }

        [TestCase(.2f, .25f)]
        [TestCase(.999f, .9995f)]
        [TestCase(0f, 0f)]
        public void FeetStayOnTheAuthoredSlopeAcrossTheLastMeltingCell(float left, float right)
        {
            const float metres = 100f, t = .4f;
            float soil = (left + (right - left) * t) * metres;
            // The right grid sample is outside the fire. Even when the point
            // itself is logically dry, its interpolated surface retains snow.
            for (int i = 42; i >= 0; i--)
            {
                float a = SnowCover.SurfaceHeight(left, metres, i * .01f);
                float b = SnowCover.SurfaceHeight(right, metres, SnowCover.FullDepth);
                float surface = (a + (b - a) * t) * metres;
                Assert.That(surface, Is.GreaterThanOrEqualTo(soil - .0001f));
                Assert.That(surface - SnowCover.BootSink(surface - soil), Is.EqualTo(soil).Within(.0001f));
            }
            Assert.That(SnowCover.SurfaceHeight(left, metres, 0f), Is.EqualTo(left));
        }

        [Test]
        public void PowderCompressesToSoilAndThawedGroundHasNoSink()
        {
            Assert.That(SnowCover.BootSink(.42f), Is.EqualTo(.42f).Within(.0001f));
            Assert.That(SnowCover.BootSink(.21f), Is.EqualTo(.21f).Within(.0001f));
            Assert.That(SnowCover.BootSink(0f), Is.Zero);
            Assert.That(SnowCover.BootSink(-.01f), Is.Zero);
            var tracks = new GroundPressure();
            tracks.SweepSnow(-.2f, 0, .2f, 0, .7f, 1f, 0f, 3f);
            float Compression(float x, float z) => tracks.Compression(x, z, FootingSurface.Snow, 0f);
            Assert.That(Compression(0, 0), Is.EqualTo(.7f).Within(.01f));
            Assert.That(Compression(0, .14f), Is.Zero);
            tracks.SweepSnow(.2f, 0, 2f, 0, .7f, 1f, 0f, 3f);
            Assert.That(Compression(1f, 0), Is.Zero, "Warping cannot dig a trench.");
            var data = new byte[2 * GroundPressure.Size * GroundPressure.Size];
            tracks.Write(data, 0, 0, .1f, (_, _) => .5f);
            Assert.That(data[1], Is.EqualTo(128));
            tracks.Write(data, 0, 0, .2f, (_, _) => 0);
            Assert.That(tracks.Active, Is.False);
        }

        [Test]
        public void TheArchIsOnTheInsideAndTheOuterEdgeBearsWeight()
        {
            Assert.That(FootContact.SoleDistance(.03f, -.016f), Is.GreaterThan(0));
            Assert.That(FootContact.SoleDistance(-.03f, -.016f), Is.LessThan(0));
            Assert.That(FootContact.SoleDistance(.02f, .098f), Is.LessThan(0));
            Assert.That(FootContact.SoleDistance(-.04f, .098f), Is.GreaterThan(0));
        }

        [Test]
        public void FeetLandIndependentlyAndRollingThroughTheToeDoesNotPrintTwice()
        {
            FootContact left = default, right = default;
            Assert.That(left.Land(0f, 0f, 0f), Is.False);
            Assert.That(left.Land(.08f, .07f, .1f), Is.False);
            Assert.That(left.Land(.01f, .03f, .2f), Is.False);
            Assert.That(left.Land(0f, .02f, .3f), Is.True);
            Assert.That(left.HeelFirst, Is.True);
            Assert.That(right.Land(.003f, 0f, .2f), Is.False);
            Assert.That(left.Land(.07f, -.003f, .4f), Is.False);
            Assert.That(left.Land(-.009f, -.005f, .6f), Is.False);
            Assert.That(right.Land(.06f, .08f, .7f), Is.False);
            Assert.That(right.Land(.045f, .003f, .9f), Is.False);
            Assert.That(right.Land(.022f, -.003f, 1f), Is.True);
            Assert.That(right.HeelFirst, Is.False);
            Assert.That(right.Fraction, Is.EqualTo(.5f).Within(.00001f));
            Assert.That(right.Land(.08f, .06f, 1.2f), Is.False);
            Assert.That(right.Land(-.01f, .027f, 1.4f), Is.True);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void FindsTheFirstPadCrossingBetweenFrames(int fps)
        {
            FootContact contact = default;
            int count = 0;
            // The heel makes contact at .237 s, then the toe at .245 s.
            // Both can be below ground in one frame. The foot is still advancing.
            for (int frame = 0; frame < fps; ++frame)
            {
                float t = (float)frame / fps;
                if (!contact.Land((.237f - t) * .15f, (.245f - t) * .65f, t))
                    continue;
                count++;
                Assert.That(contact.HeelFirst, Is.True);
                float hit = (frame - 1 + contact.Fraction) / fps;
                Assert.That(hit * 1.65f, Is.EqualTo(.237f * 1.65f).Within(.00001f));
            }
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void ShortStepsInSnowRearmWithoutPrintingDuringAPlantedFootShuffle()
        {
            FootContact contact = default;
            Assert.That(contact.Land(-.045f, -.04f, 0f), Is.False);
            Assert.That(contact.Land(.013f, .01f, .11f), Is.False);
            Assert.That(contact.Land(.0001f, .004f, .17f), Is.False);
            Assert.That(contact.Land(-.0001f, .003f, .18f), Is.True);
            Assert.That(contact.Land(.003f, .002f, .41f), Is.False);
            Assert.That(contact.Land(-.02f, -.002f, .5f), Is.False);
        }

        [TestCase(.5f, 1f)]
        [TestCase(1.13f, 1f)]
        [TestCase(1.13f, 1.28f)]
        public void TrailFadesWithinFiveFootfallsAtTheActualClipSpeed(float cycle, float rate)
        {
            float steps = FootContact.TrailSeconds(cycle, rate) * 2f * rate / cycle;
            Assert.That(steps, Is.InRange(4f, 5f));
        }

        [TestCase("Mud01", .009f)]
        [TestCase("Mud02", .009f)]
        [TestCase("snow", .42f)]
        [TestCase("Grass01", 0f)]
        [TestCase("stone", 0f)]
        public void OnlySoftGroundCompresses(string layer, float expected)
        {
            Assert.That(FootContact.Depth(FootContact.LayerSurface(layer)), Is.EqualTo(expected).Within(.000001f));
        }
    }
}
