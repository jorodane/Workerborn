using NUnit.Framework;
using UnityEngine;

namespace Workerborn.Tests
{
    public sealed class ScreenMovementTests
    {
        private static readonly Bounds Floor = new Bounds(new Vector3(0, -.3f, 0), new Vector3(10, .6f, 8));

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(180f)]
        [TestCase(270f)]
        public void APointOnTheCameraSideUsesTheActualFloorRegardlessOfOrbit(float yaw)
        {
            Vector3 direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 destination = direction * 2f;
            Vector3 eye = direction * 6f + Vector3.up * 1.3f;
            var ray = new Ray(eye, destination - eye);
            Assert.That(GroundClickProjection.TryFlatPoint(ray, Floor, Vector3.zero, false, 200f,
                out var point, out float distance), Is.True);
            Assert.That(Vector3.Distance(point, destination), Is.LessThan(.001f));
            Assert.That(distance, Is.EqualTo(Vector3.Distance(eye, destination)).Within(.001f));
        }

        [Test]
        public void AnOffFloorCloudClickKeepsItsDirectionAndClipsToTheEdge()
        {
            var start = new Vector3(0, 0, -1);
            var destination = new Vector3(2, 0, -10);
            var eye = new Vector3(3, 2, -7);
            var ray = new Ray(eye, destination - eye);
            Assert.That(GroundClickProjection.TryFlatPoint(ray, Floor, start, false, 200f, out _, out _), Is.False);
            Assert.That(GroundClickProjection.TryFlatPoint(ray, Floor, start, true, 200f,
                out var point, out _), Is.True);
            Assert.That(point.z, Is.EqualTo(Floor.min.z).Within(.001f));
            Assert.That(point.x, Is.EqualTo(2f / 3f).Within(.001f));
            Assert.That(point.y, Is.EqualTo(Floor.max.y));
            Assert.That(Vector3.Dot((point - start).normalized, (destination - start).normalized), Is.GreaterThan(.999f));
        }

        [Test]
        public void AHorizontalOrUpwardClickDoesNotBecomeAGroundDestination()
        {
            Vector3 eye = Vector3.up * 2f;
            Assert.That(GroundClickProjection.TryFlatPoint(new Ray(eye, Vector3.forward), Floor, Vector3.zero,
                true, 200f, out _, out _), Is.False);
            Assert.That(GroundClickProjection.TryFlatPoint(new Ray(eye, Vector3.one), Floor, Vector3.zero,
                true, 200f, out _, out _), Is.False);
        }

        [TestCase(1920, 1080)]
        [TestCase(1080, 1920)]
        [TestCase(3440, 1440)]
        [TestCase(1024, 1024)]
        public void ScreenIrisRadiusReachesEveryCornerWithoutAnAspectDistortion(int width, int height)
        {
            float corner = new Vector2(width * .5f, height * .5f).magnitude;
            Assert.That(AppearanceIris.RadiusPixels(0f, width, height), Is.Zero);
            Assert.That(AppearanceIris.RadiusPixels(.5f, width, height), Is.EqualTo((corner + 2f) * .5f).Within(.001f));
            Assert.That(AppearanceIris.RadiusPixels(1f, width, height), Is.GreaterThan(corner + 1.5f));
            var material = Resources.Load<Material>("AppearanceIris");
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("Hidden/Workerborn/AppearanceIris"));
        }
    }
}
