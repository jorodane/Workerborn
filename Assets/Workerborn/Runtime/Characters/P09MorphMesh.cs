using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // The imported meshes are readable and already contain expression
    // BlendShapes. Extend a shared clone once per source mesh, not once per
    // actor, and keep the original asset and all its skinning intact.
    internal sealed class P09MorphMesh
    {
        private static readonly Dictionary<Mesh, P09MorphMesh> cache = new Dictionary<Mesh, P09MorphMesh>();
        private readonly Dictionary<AppearanceControl, (int Positive, int Negative)> channels =
            new Dictionary<AppearanceControl, (int, int)>();
        internal Mesh Mesh { get; private set; }

        internal static bool IsFace(string name) =>
            name.StartsWith("Female_Face_", StringComparison.Ordinal) ||
            name.StartsWith("Male_Face_", StringComparison.Ordinal) ||
            name.StartsWith("Male_FacialHair_", StringComparison.Ordinal);

        internal static bool IsBody(string name) =>
            name.StartsWith("Tailored_", StringComparison.Ordinal) ||
            name.StartsWith("Female_Body_", StringComparison.Ordinal) ||
            name.StartsWith("Male_Body_", StringComparison.Ordinal) ||
            name.StartsWith("Fem_Armor_", StringComparison.Ordinal) ||
            name.StartsWith("Female_Armor_", StringComparison.Ordinal) ||
            name.StartsWith("Male_Armor_", StringComparison.Ordinal);

        internal static string ShapeName(AppearanceControl channel, bool positive) =>
            "WB.Shape." + channel + (positive ? ".Positive" : ".Negative");

        internal static P09MorphMesh For(SkinnedMeshRenderer renderer, P09AppearanceLibrary library, bool face)
        {
            var source = renderer.sharedMesh;
            if (source == null || library == null)
                return null;
            if (cache.TryGetValue(source, out var ready))
                return ready;
            // Cache the empty result as well. Boots and some armour pieces
            // lie outside every volume field and need no duplicate mesh.
            var result = new P09MorphMesh { Mesh = source };
            cache[source] = result;
            if (!source.isReadable || !library.TryMeshFrame(renderer, face, out var frame) ||
                Mathf.Abs(frame.determinant) < .000001f)
            {
                Debug.LogWarning("Workerborn: cannot map the neutral shape of " + source.name, renderer);
                return result;
            }

            var original = source;
            if (!face)
            {
                source = P09ModestyMesh.ExtendRearCoverage(renderer, frame);
                result.Mesh = source;
            }
            var vertices = source.vertices;
            var normals = source.normals;
            var tangents = source.tangents;
            var points = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                points[i] = frame.MultiplyPoint3x4(vertices[i]);
            Matrix4x4 inverse = frame.inverse;
            foreach (var channel in library.Morphs)
            {
                if (channel.face != face)
                    continue;
                var deltas = new Vector3[vertices.Length];
                bool affected = false;
                for (int i = 0; i < points.Length; i++)
                {
                    deltas[i] = channel.Delta(points[i]);
                    affected |= deltas[i].sqrMagnitude > .0000000001f;
                }
                if (!affected)
                    continue;
                if (result.Mesh == original)
                {
                    result.Mesh = Object.Instantiate(source);
                    result.Mesh.name = source.name + " (Workerborn shapes)";
                    result.Mesh.hideFlags = HideFlags.DontSave;
                }
                // Distinct positive/negative frames make zero canonical and
                // never require extrapolating a negative renderer weight.
                int positive = result.Mesh.blendShapeCount;
                AddFrame(result.Mesh, channel, true, points, deltas, normals, tangents, frame, inverse);
                int negative = result.Mesh.blendShapeCount;
                AddFrame(result.Mesh, channel, false, points, deltas, normals, tangents, frame, inverse);
                result.channels.Add(channel.control, (positive, negative));
            }
            if (result.Mesh != original)
                cache[result.Mesh] = result;
            return result;
        }

        private static void AddFrame(Mesh mesh, P09AppearanceLibrary.MorphChannel channel, bool positive,
            Vector3[] points, Vector3[] deltas, Vector3[] normals, Vector4[] tangents,
            Matrix4x4 frame, Matrix4x4 inverse)
        {
            float sign = positive ? 1f : -1f;
            int count = points.Length;
            var positions = new Vector3[count];
            var normalDeltas = new Vector3[count];
            var tangentDeltas = new Vector3[count];
            const float eps = .00015f; // 0.15 mm in the canonical rig
            Vector3 ex = Vector3.right * eps, ey = Vector3.up * eps, ez = Vector3.forward * eps;
            Vector3 cx = frame.MultiplyVector(Vector3.right);
            Vector3 cy = frame.MultiplyVector(Vector3.up);
            Vector3 cz = frame.MultiplyVector(Vector3.forward);
            for (int i = 0; i < count; i++)
            {
                var delta = deltas[i];
                if (delta.sqrMagnitude < .000000000001f)
                    continue;
                positions[i] = inverse.MultiplyVector(delta * sign);
                // Use the smooth displacement field's local Jacobian for
                // normals/tangents. This preserves authored UV seams and
                // smooth skin normals instead of welding/recalculating them.
                Vector3 p = points[i];
                var dx = (channel.Delta(p + ex) - channel.Delta(p - ex)) * (sign / (2f * eps));
                var dy = (channel.Delta(p + ey) - channel.Delta(p - ey)) * (sign / (2f * eps));
                var dz = (channel.Delta(p + ez) - channel.Delta(p - ez)) * (sign / (2f * eps));
                Vector3 Derivative(Vector3 axis) => inverse.MultiplyVector(dx * axis.x + dy * axis.y + dz * axis.z);
                Vector3 jx = Vector3.right + Derivative(cx);
                Vector3 jy = Vector3.up + Derivative(cy);
                Vector3 jz = Vector3.forward + Derivative(cz);
                if (normals.Length == count)
                {
                    Vector3 n = normals[i];
                    Vector3 changed = Vector3.Cross(jy, jz) * n.x + Vector3.Cross(jz, jx) * n.y + Vector3.Cross(jx, jy) * n.z;
                    if (changed.sqrMagnitude > .000001f)
                        normalDeltas[i] = changed.normalized - n;
                }
                if (tangents.Length == count)
                {
                    Vector3 t = new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                    Vector3 changed = jx * t.x + jy * t.y + jz * t.z;
                    if (changed.sqrMagnitude > .000001f)
                        tangentDeltas[i] = changed.normalized - t;
                }
            }
            mesh.AddBlendShapeFrame(ShapeName(channel.control, positive), 100f, positions, normalDeltas, tangentDeltas);
        }

        internal void Set(SkinnedMeshRenderer renderer, AppearanceControl channel, float signedWeight)
        {
            if (!channels.TryGetValue(channel, out var pair))
                return;
            signedWeight = Mathf.Clamp(signedWeight, -1f, 1f);
            renderer.SetBlendShapeWeight(pair.Positive, Mathf.Max(0f, signedWeight) * 100f);
            renderer.SetBlendShapeWeight(pair.Negative, Mathf.Max(0f, -signedWeight) * 100f);
        }

        internal bool Has(AppearanceControl channel) => channels.ContainsKey(channel);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            var doomed = new HashSet<Mesh>();
            foreach (var entry in cache)
                if (entry.Value.Mesh != null && entry.Value.Mesh != entry.Key)
                    doomed.Add(entry.Value.Mesh);
            cache.Clear();
            foreach (var mesh in doomed)
                if ((mesh.hideFlags & HideFlags.DontSave) != 0)
                {
                    if (Application.isPlaying) Object.Destroy(mesh);
                    else Object.DestroyImmediate(mesh);
                }
        }
    }
}
