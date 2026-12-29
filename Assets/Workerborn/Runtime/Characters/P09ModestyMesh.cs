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

            return P09MorphMesh.FitSurface(source, frame, FitPoint, "waistband");
        }
    }
}
