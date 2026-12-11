using System;
using UnityEngine;

namespace Workerborn
{
    // Raise the existing rear waistband as one continuous fitted surface.
    // Reassigning whole skin triangles to the fabric produced a square,
    // jagged patch and broke the original garment's texture island.
    internal static class P09ModestyMesh
    {
        internal static float RearRise(Vector3 point)
        {
            float rear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.012f, .102f, -point.z));
            const float peak = .928f;
            float band = point.y <= peak
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.855f, peak, point.y))
                : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(peak, 1.015f, point.y));
            // The front, side seams, legs and modular waist join are fixed.
            return .042f * rear * band;
        }

        internal static Vector3 FitPoint(Vector3 point)
        {
            float rise = RearRise(point);
            // Taper toward the waist as the original edge rises. This is a
            // continuous fitted adjustment, not an added or floating mesh.
            float taper = 1f - 1.7f * rise;
            return new Vector3(point.x * taper, point.y + rise, point.z * taper);
        }

        internal static Mesh ExtendRearCoverage(SkinnedMeshRenderer renderer, Matrix4x4 frame)
        {
            var source = renderer.sharedMesh;
            if (source == null || renderer.name != "Female_Body_Leg" || !source.isReadable ||
                Mathf.Abs(frame.determinant) < .000001f)
                return source;
            bool hasSkin = false, hasFabric = false;
            foreach (var material in renderer.sharedMaterials)
                if (material != null)
                {
                    hasSkin |= material.name.StartsWith("P09_Female_Skin", StringComparison.Ordinal);
                    hasFabric |= material.name.StartsWith("P09_Female_UnderWear", StringComparison.Ordinal);
                }
            if (!hasSkin || !hasFabric)
                return source;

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
                if (RearRise(point) <= 0f)
                    continue;

                vertices[i] = inverse.MultiplyPoint3x4(FitPoint(point));
                changed = true;
                // Transform the authored normals and tangents with the same
                // continuous field. Recalculating normals would introduce
                // split edges at the original material/UV seams.
                Vector3 dx = (FitPoint(point + ex) - FitPoint(point - ex)) / (2f * epsilon);
                Vector3 dy = (FitPoint(point + ey) - FitPoint(point - ey)) / (2f * epsilon);
                Vector3 dz = (FitPoint(point + ez) - FitPoint(point - ez)) / (2f * epsilon);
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
            mesh.name = source.name + " (Workerborn fitted waistband)";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.vertices = vertices;
            if (normals.Length == vertices.Length)
                mesh.normals = normals;
            if (tangents.Length == vertices.Length)
                mesh.tangents = tangents;
            mesh.bounds = source.bounds;
            return mesh;
        }
    }
}
