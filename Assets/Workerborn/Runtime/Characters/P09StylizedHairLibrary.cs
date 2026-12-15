using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed class P09StylizedHairLibrary : ScriptableObject
    {
        [SerializeField] private Mesh[] styles;
        [SerializeField] private Material material;
        [SerializeField] private Texture2D previews;

        private static P09StylizedHairLibrary shared;
        internal static P09StylizedHairLibrary Shared => shared != null ? shared :
            (shared = Resources.Load<P09StylizedHairLibrary>("P09StylizedHairLibrary"));
        internal Material Material => material;
        internal Texture2D Previews => previews;
        internal int Count => styles?.Length ?? 0;

#if !UNITY_SERVER
        private readonly Dictionary<(int Style, string Head, string Chest), Mesh> rigged =
            new Dictionary<(int, string, string), Mesh>();

        internal Mesh RiggedMesh(int hair, Transform head, Transform chest)
        {
            int style = hair - CharacterLook.NativeHairCount - 1;
            if (style < 0 || style >= Count || styles[style] == null)
                return null;
            var key = (style, head.name, chest.name);
            if (rigged.TryGetValue(key, out var cached) && cached != null)
                return cached;
            var rig = P09AppearanceLibrary.Shared;
            if (rig == null || !rig.TryRestBone(head.name, out var headRest) || !rig.TryRestBone(chest.name, out var chestRest))
                return null;

            var source = styles[style];
            var vertices = source.vertices;
            var normals = source.normals;
            var strands = source.uv;
            var gradient = source.uv2;
            var atlas = new Vector2[vertices.Length];
            var weights = new BoneWeight[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                float fall = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.14f, 1.38f, p.y));
                if (fall > 0f && gradient[i].x > 0f)
                {
                    // Keep the fitted cap intact. Tuck the swept-back ends
                    // toward the spine, leaving room for the shoulders and
                    // chest where the locks actually pass in front.
                    float depth = Mathf.Abs(p.z);
                    float center = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .19f, Mathf.Abs(p.x)));
                    float side = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.018f, .075f, depth));
                    float clearance = p.z < 0f ? .135f : .162f;
                    float fit = .68f * Mathf.Max(0f, clearance - depth) * center * side;
                    if (p.z < 0f)
                        fit -= .55f * Mathf.Max(0f, depth - .145f);
                    p.z += Mathf.Sign(p.z) * fall * fit;
                    vertices[i] = p;
                }

                // Project the continuous root-to-tip field into the long
                // hair strip on the right of the P09 atlas. Preserve each
                // lock's fine UV variation and store the source UVs in UV3.
                float across = Mathf.Lerp(gradient[i].x, strands[i].x, .16f);
                float down = gradient[i].x == 0f ? .49f : gradient[i].y;
                atlas[i] = new Vector2(Mathf.Lerp(.57f, .98f, across), Mathf.Lerp(.98f, .035f, down));

                // Share the broad highlight across neighbouring ridges
                // while retaining the original strand detail and winding.
                Vector3 radial = new Vector3(p.x, Mathf.Max(-.04f, p.y - 1.459f), p.z + .012f).normalized;
                if (Vector3.Dot(normals[i], radial) < 0f)
                    radial = -radial;
                normals[i] = Vector3.Lerp(normals[i], radial, Mathf.Lerp(.56f, .32f, fall)).normalized;

                float headWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.16f, 1.39f, p.y));
                weights[i] = headWeight >= .5f
                    ? new BoneWeight { boneIndex0 = 0, weight0 = headWeight, boneIndex1 = 1, weight1 = 1f - headWeight }
                    : new BoneWeight { boneIndex0 = 1, weight0 = 1f - headWeight, boneIndex1 = 0, weight1 = headWeight };
            }

            var mesh = Instantiate(source);
            mesh.name = source.name + " (P09 skin)";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = atlas;
            mesh.uv3 = strands;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.bindposes = new[] { headRest.inverse, chestRest.inverse };
            mesh.boneWeights = weights;
            rigged[key] = mesh;
            return mesh;
        }
#endif
    }
}
