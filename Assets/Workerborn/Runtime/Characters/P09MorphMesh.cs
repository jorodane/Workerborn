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
                // Fit once in the bind pose before morphs and Magica take
                // their reference surface. The vendor meshes stay unchanged.
                source = renderer.name switch
                {
                    "Male_Armor_012_Chest_Cloak" or "Fem_Armor_012_Chest_Cloak" or
                        "Female_Armor_012_Chest_Cloak" => FitSurface(source, frame, TravelCloak, "travel cloak"),
                    _ => P09ModestyMesh.ExtendRearCoverage(renderer, frame)
                };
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

        // The three original tails fan out sharply in the bind pose.
        // Bring the outer leaves beside the centre one, then let them
        // fall past the hips. Keep the pin row and all three hems intact.
        // Tools/author_item_dyes.py applies this same cut to the drop.
        internal static Vector3 TravelCloak(Vector3 p)
        {
            static float Ease(float a, float b, float v) =>
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, v));
            float x = Mathf.Abs(p.x);
            float fall = Ease(1.10f, .70f, p.y);
            float outer = Ease(.067f, .155f, x);
            float inset = .074f * Ease(1.175f, .91f, p.y) - .083f * Ease(.80f, .45f, p.y);
            float curl = .035f * Ease(.19f, .32f, x) * Ease(.76f, .38f, p.y);
            float fold = .012f * Mathf.Sin(43f * x) * outer * fall;
            p.x = p.x * (1f - .16f * fall) - Mathf.Sign(p.x) * .042f * outer * fall;
            p.z += inset - curl + fold;
            return p;
        }

        internal static Mesh FitSurface(Mesh source, Matrix4x4 frame, Func<Vector3, Vector3> map, string label)
        {
            var vertices = source.vertices;
            var normals = source.normals;
            var tangents = source.tangents;
            Matrix4x4 inverse = frame.inverse;
            bool changed = false;
            const float epsilon = .00015f;
            Vector3 ex = Vector3.right * epsilon;
            Vector3 ey = Vector3.up * epsilon;
            Vector3 ez = Vector3.forward * epsilon;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 point = frame.MultiplyPoint3x4(vertices[i]);
                var adjusted = map(point);
                if ((adjusted - point).sqrMagnitude < 1e-14f)
                    continue;

                vertices[i] = inverse.MultiplyPoint3x4(adjusted);
                changed = true;
                // Transform the authored normals and tangents with the same
                // continuous field. Recalculating normals would introduce
                // split edges at the original material/UV seams.
                Vector3 dx = (map(point + ex) - map(point - ex)) / (2f * epsilon);
                Vector3 dy = (map(point + ey) - map(point - ey)) / (2f * epsilon);
                Vector3 dz = (map(point + ez) - map(point - ez)) / (2f * epsilon);
                Vector3 jx = Derivative(Vector3.right), jy = Derivative(Vector3.up), jz = Derivative(Vector3.forward);
                if (normals.Length == vertices.Length)
                {
                    Vector3 normal = normals[i];
                    normals[i] = (Vector3.Cross(jy, jz) * normal.x + Vector3.Cross(jz, jx) * normal.y +
                        Vector3.Cross(jx, jy) * normal.z).normalized;
                }
                if (tangents.Length == vertices.Length)
                {
                    Vector4 tangent = tangents[i];
                    Vector3 direction = (jx * tangent.x + jy * tangent.y + jz * tangent.z).normalized;
                    tangents[i] = new Vector4(direction.x, direction.y, direction.z, tangent.w);
                }

                Vector3 Derivative(Vector3 axis)
                {
                    Vector3 v = frame.MultiplyVector(axis);
                    return inverse.MultiplyVector(dx * v.x + dy * v.y + dz * v.z);
                }
            }
            if (!changed)
                return source;

            // A clone keeps every original index, UV island, weight,
            // bindpose and blend shape. Nothing is changed in the vendor FBX.
            var mesh = UnityEngine.Object.Instantiate(source);
            mesh.name = source.name + " (Workerborn fitted " + label + ")";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.vertices = vertices;
            if (normals.Length == vertices.Length)
                mesh.normals = normals;
            if (tangents.Length == vertices.Length)
                mesh.tangents = tangents;
            mesh.bounds = source.bounds;
            return mesh;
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
