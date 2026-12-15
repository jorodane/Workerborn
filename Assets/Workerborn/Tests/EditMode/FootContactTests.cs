using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class FootContactTests
    {
        [Test]
        public void FeetLandIndependentlyAndRollingThroughTheToeDoesNotPrintTwice()
        {
            FootContact left = default, right = default;
            Assert.That(left.Land(0f, 0f, 0f), Is.False);
            Assert.That(left.Land(.08f, .07f, .1f), Is.False);
            Assert.That(left.Land(.01f, .03f, .2f), Is.True);
            Assert.That(right.Land(.003f, 0f, .2f), Is.False);
            Assert.That(left.Land(.07f, .003f, .4f), Is.False);
            Assert.That(left.Land(.009f, .005f, .6f), Is.False);
            Assert.That(right.Land(.06f, .08f, .7f), Is.False);
            Assert.That(right.Land(.045f, .003f, .9f), Is.True);
            Assert.That(right.Land(.08f, .06f, 1.2f), Is.False);
            Assert.That(right.Land(-.01f, .027f, 1.4f), Is.True);
        }

        [TestCase(.5f, 1f)]
        [TestCase(1.13f, 1f)]
        [TestCase(1.13f, .43f)]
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
