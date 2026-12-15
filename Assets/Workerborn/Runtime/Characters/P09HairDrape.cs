#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    // Both the rest mesh and the cloth solver use these P09 bind-space
    // volumes. Radii exclude the particle thickness added by Magica.
    internal static class P09HairDrape
    {
        internal const float ParticleRadius = .005f;

        internal readonly struct Volume
        {
            internal readonly HumanBodyBones Joint;
            internal readonly Vector3 Center;
            internal readonly float Radius;

            internal Volume(HumanBodyBones joint, float x, float y, float z, float radius)
            {
                Joint = joint;
                Center = new Vector3(x, y, z);
                Radius = radius;
            }

            internal float RadiusFor(CharacterBodyShape shape)
            {
                if (Joint == HumanBodyBones.Neck)
                    return Radius;
                float gain = shape.build * .001f;
                if (Joint == HumanBodyBones.Hips)
                    gain += shape.hips * .001f;
                if (Joint == HumanBodyBones.Spine)
                    gain += shape.waist * .0006f;
                if (Joint == HumanBodyBones.Chest && Center.z > 0f)
                    gain += shape.bust * .0025f;
                return Radius * (1f + gain);
            }
        }

        private static readonly Volume[] female = CreateVolumes(false);
        private static readonly Volume[] male = CreateVolumes(true);
        internal static Volume[] ForBody(bool isMale) => isMale ? male : female;

        // Measured against the outer surfaces of P09_Body. In particular,
        // the shoulder blades sit further back than the waist. The chest
        // needs separate front supports with a shallower profile on type 2.
        private static Volume[] CreateVolumes(bool isMale)
        {
            float back = isMale ? -.014f : 0f;
            float ribWidth = isMale ? .043f : .037f;
            float shoulderBlade = isMale ? -.026f : -.023f;
            float front = isMale ? .039f : .062f;
            float radius = isMale ? .043f : .052f;
            return new[]
            {
                new Volume(HumanBodyBones.Neck, 0f, 1.300f, -.036f, isMale ? .044f : .035f),
                new Volume(HumanBodyBones.UpperChest, -.058f, 1.238f, shoulderBlade, isMale ? .061f : .052f),
                new Volume(HumanBodyBones.UpperChest, .058f, 1.238f, shoulderBlade, isMale ? .061f : .052f),
                new Volume(HumanBodyBones.LeftShoulder, -.107f, 1.241f, -.027f, isMale ? .049f : .044f),
                new Volume(HumanBodyBones.RightShoulder, .107f, 1.241f, -.027f, isMale ? .049f : .044f),
                new Volume(HumanBodyBones.LeftUpperArm, -.160f, 1.242f, -.029f, isMale ? .042f : .036f),
                new Volume(HumanBodyBones.RightUpperArm, .160f, 1.242f, -.029f, isMale ? .042f : .036f),
                new Volume(HumanBodyBones.LeftUpperArm, -.208f, 1.242f, -.029f, isMale ? .038f : .035f),
                new Volume(HumanBodyBones.RightUpperArm, .208f, 1.242f, -.029f, isMale ? .038f : .035f),
                new Volume(HumanBodyBones.UpperChest, -.042f, 1.195f, .016f, .058f),
                new Volume(HumanBodyBones.UpperChest, .042f, 1.195f, .016f, .058f),
                new Volume(HumanBodyBones.UpperChest, 0f, 1.224f, isMale ? -.027f : -.015f, .073f),
                new Volume(HumanBodyBones.Chest, -ribWidth, 1.167f, back, isMale ? .076f : .073f),
                new Volume(HumanBodyBones.Chest, ribWidth, 1.167f, back, isMale ? .076f : .073f),
                new Volume(HumanBodyBones.Chest, -.055f, 1.161f, front, radius),
                new Volume(HumanBodyBones.Chest, .055f, 1.161f, front, radius),
                new Volume(HumanBodyBones.Spine, 0f, 1.087f, .014f + back * .5f, .067f - back * .5f),
                new Volume(HumanBodyBones.Spine, 0f, 1.007f, 0f, .076f),
                new Volume(HumanBodyBones.Hips, 0f, .925f, -.016f, .093f),
                new Volume(HumanBodyBones.Hips, -.081f, .929f, -.028f, .075f),
                new Volume(HumanBodyBones.Hips, .081f, .929f, -.028f, .075f)
            };
        }

        internal static Vector3 Fit(Vector3 p, bool isMale)
        {
            if (p.y >= 1.38f)
                return p;

            // Gently bend the trailing lengths inward. Leave relief between
            // locks and let the tips hang past the hollow of the lower back.
            float fall = Smooth(1.36f, 1.215f, p.y);
            bool rear = p.z < -.018f;
            if (rear)
            {
                float depth = (isMale ? .105f : .093f) - .016f * Smooth(1.22f, 1.10f, p.y)
                    + .046f * Smooth(1.055f, .93f, p.y);
                p.z += .65f * fall * Mathf.Max(0f, -p.z - depth);
            }
            else
            {
                float depth = (isMale ? .099f : .123f) - .036f * Smooth(1.18f, 1.275f, p.y);
                p.z -= .50f * fall * Mathf.Max(0f, p.z - depth);
            }

            // Use a continuous outward direction over the collar. A hard
            // front/back split can send two ends of one edge to opposite
            // sides of the shoulder when a lock crosses the seam.
            float collar = Smooth(1.110f, 1.200f, p.y);
            float shoulder = collar * Smooth(.063f, .125f, Mathf.Abs(p.x));
            var outward = new Vector3(p.x * (.85f - .78f * collar),
                Mathf.Clamp(p.y - 1.21f, 0f, .046f) + shoulder * .023f,
                p.z + .029f * collar).normalized;
            float offset = 0f;
            foreach (var volume in ForBody(isMale))
            {
                float r = volume.Radius + ParticleRadius + .002f;
                Vector3 d = p - volume.Center;
                float along = Vector3.Dot(d, outward);
                float chord = r * r - d.sqrMagnitude + along * along;
                // Continue the sphere along its tangent near grazing rays
                // so the shoulder and chest do not cut ridges in a lock.
                const float edge = .027f;
                float extent = chord < edge * edge ? (chord + edge * edge) / (2f * edge) : Mathf.Sqrt(chord);
                offset = Mathf.Max(offset, extent - along);
            }
            return p + outward * offset;
        }

        private static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
    }
}
#endif
