using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // Extend only the rear waistband of the equipment-only base outfit.
    // The surface, skeleton and weight fields are untouched; selected
    // triangles are assigned to the existing fabric material with fabric UVs.
    // This is a cached presentation mesh, not an edit to the imported FBX.
    internal static class P09ModestyMesh
    {
        private static bool RearWaist(Vector3 centre)
        {
            float rear = Mathf.Clamp01((-centre.z - .022f) / .06f);
            return centre.y >= .86f && centre.z < -.022f &&
                centre.y <= .931f + .054f * rear;
        }

        internal static Mesh ExtendRearCoverage(SkinnedMeshRenderer renderer, Matrix4x4 frame)
        {
            var source = renderer.sharedMesh;
            if (source == null || renderer.name != "Female_Body_Leg" || !source.isReadable)
                return source;
            var materials = renderer.sharedMaterials;
            int skin = -1, fabric = -1;
            for (int i = 0; i < materials.Length && i < source.subMeshCount; i++)
            {
                if (materials[i] == null)
                    continue;
                if (materials[i].name.StartsWith("P09_Female_Skin", StringComparison.Ordinal))
                    skin = i;
                else if (materials[i].name.StartsWith("P09_Female_UnderWear", StringComparison.Ordinal))
                    fabric = i;
            }
            if (skin < 0 || fabric < 0 || source.GetTopology(skin) != MeshTopology.Triangles ||
                source.GetTopology(fabric) != MeshTopology.Triangles)
                return source;
            var positions = source.vertices;
            var neutral = Array.ConvertAll(positions, v => frame.MultiplyPoint3x4(v));
            var fabricIndices = source.GetIndices(fabric);
            var fabricPoints = new HashSet<int>();
            foreach (int vertex in fabricIndices)
                if (neutral[vertex].z < -.02f && neutral[vertex].y > .885f)
                    fabricPoints.Add(vertex);
            if (fabricPoints.Count == 0)
                return source;

            var remap = new Dictionary<int, int>();
            var originals = new List<int>();
            for (int i = 0; i < positions.Length; i++)
                originals.Add(i);
            int Duplicate(int vertex)
            {
                if (remap.TryGetValue(vertex, out int copy))
                    return copy;
                copy = originals.Count;
                remap.Add(vertex, copy);
                originals.Add(vertex);
                return copy;
            }

            var retained = new List<int>();
            var covered = new List<int>(fabricIndices);
            int[] skinIndices = source.GetIndices(skin);
            for (int i = 0; i < skinIndices.Length; i += 3)
            {
                int a = skinIndices[i], b = skinIndices[i + 1], c = skinIndices[i + 2];
                var centre = (neutral[a] + neutral[b] + neutral[c]) / 3f;
                if (RearWaist(centre))
                {
                    covered.Add(Duplicate(a));
                    covered.Add(Duplicate(b));
                    covered.Add(Duplicate(c));
                }
                else
                {
                    retained.Add(a);
                    retained.Add(b);
                    retained.Add(c);
                }
            }
            if (remap.Count == 0)
                return source;

            T[] Extend<T>(T[] values)
            {
                if (values.Length != positions.Length)
                    return Array.Empty<T>();
                var result = new T[originals.Count];
                for (int i = 0; i < result.Length; i++)
                    result[i] = values[originals[i]];
                return result;
            }

            var mesh = new Mesh
            {
                name = source.name + " (Workerborn fabric coverage)",
                hideFlags = HideFlags.DontSave,
                indexFormat = originals.Count > 65535 ? IndexFormat.UInt32 : source.indexFormat,
                vertices = Extend(positions),
                normals = Extend(source.normals),
                tangents = Extend(source.tangents),
                colors = Extend(source.colors),
                bindposes = source.bindposes,
                boneWeights = Extend(source.boneWeights),
                subMeshCount = source.subMeshCount
            };
            for (int channel = 0; channel < 8; channel++)
            {
                var input = new List<Vector4>();
                source.GetUVs(channel, input);
                if (input.Count != positions.Length)
                    continue;
                var output = new List<Vector4>(originals.Count);
                foreach (int vertex in originals)
                    output.Add(input[vertex]);
                if (channel == 0)
                    foreach (var entry in remap)
                    {
                        // Stretch the existing fabric band over the new
                        // covered area, keeping its atlas island and seams.
                        Vector3 p = neutral[entry.Key];
                        p.y = Mathf.Lerp(.89f, .930f, Mathf.InverseLerp(.86f, .985f, p.y));
                        float best = float.PositiveInfinity;
                        int sample = -1;
                        foreach (int candidate in fabricPoints)
                        {
                            Vector3 d = neutral[candidate] - p;
                            float distance = d.x * d.x + d.z * d.z + 2f * d.y * d.y;
                            if (distance < best)
                            {
                                sample = candidate;
                                best = distance;
                            }
                        }
                        output[entry.Value] = input[sample];
                    }
                mesh.SetUVs(channel, output);
            }
            for (int i = 0; i < source.subMeshCount; i++)
                mesh.SetIndices(i == skin ? retained.ToArray() : i == fabric ? covered.ToArray() : source.GetIndices(i),
                    source.GetTopology(i), i, false);
            var delta = new Vector3[positions.Length];
            var normal = new Vector3[positions.Length];
            var tangent = new Vector3[positions.Length];
            for (int shape = 0; shape < source.blendShapeCount; shape++)
                for (int f = 0; f < source.GetBlendShapeFrameCount(shape); f++)
                {
                    source.GetBlendShapeFrameVertices(shape, f, delta, normal, tangent);
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(shape), source.GetBlendShapeFrameWeight(shape, f),
                        Extend(delta), Extend(normal), Extend(tangent));
                }
            mesh.bounds = source.bounds;
            return mesh;
        }
    }
}
