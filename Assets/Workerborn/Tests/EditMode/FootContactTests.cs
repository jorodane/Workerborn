using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class FootContactTests
    {
        [Test]
        public void SurfaceCompressionFollowsActualSolePenetration()
        {
            Assert.That(FootContact.Compression(FootingSurface.Snow, .06f), Is.Zero);
            Assert.That(FootContact.Compression(FootingSurface.Snow, .0225f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(FootContact.Compression(FootingSurface.Mud, .0225f), Is.Zero);
            Assert.That(FootContact.Compression(FootingSurface.Mud, -.001f), Is.EqualTo(1f));
            Assert.That(FootContact.Compression(FootingSurface.Firm, .0001f), Is.Zero);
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
        [TestCase("snow", .045f)]
        [TestCase("Grass01", 0f)]
        [TestCase("stone", 0f)]
        public void OnlySoftGroundCompresses(string layer, float expected)
        {
            Assert.That(FootContact.Depth(FootContact.LayerSurface(layer)), Is.EqualTo(expected));
        }
    }
}
