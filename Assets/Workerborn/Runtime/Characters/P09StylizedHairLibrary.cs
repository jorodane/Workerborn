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
        private readonly Dictionary<(int Style, bool Male, string Head, string Chest), Mesh> rigged =
            new Dictionary<(int, bool, string, string), Mesh>();

        internal Mesh RiggedMesh(int hair, bool male, Transform head, Transform chest)
        {
            int style = hair - CharacterLook.NativeHairCount - 1;
            if (style < 0 || style >= Count || styles[style] == null)
                return null;
            var key = (style, male, head.name, chest.name);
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
            bool curls = P09CurlGuides.Needed(source);
            float end = source.bounds.min.y;
            var weights = new BoneWeight[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                float fall = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.14f, 1.38f, p.y));
                if (gradient[i].x > 0f)
                    vertices[i] = p = P09HairDrape.Fit(p, male);

                // UV1.x follows a column of the same lock through every bend.
                // Keep the vendor islands in UV2 for the fallback material.
                float across = gradient[i].x;
                float down = across == 0f ? .49f : gradient[i].y;
                atlas[i] = new Vector2(Mathf.Lerp(.57f, .98f, across), Mathf.Lerp(.98f, .035f, down));

                // Add a broad highlight without flipping the radial direction
                // abruptly at a tangent. Preserve the fitted strand normals.
                Vector3 radial = new Vector3(p.x, Mathf.Max(-.04f, p.y - 1.459f), p.z + .012f).normalized;
                float alignment = Vector3.Dot(normals[i], radial);
                normals[i] = (normals[i] + radial * (alignment * Mathf.Lerp(.34f, .12f, fall))).normalized;

                if (curls)
                {
                    weights[i] = gradient[i].x == 0f ? new BoneWeight { weight0 = 1f } : P09CurlGuides.Weight(p, end);
                    continue;
                }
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
            mesh.bindposes = curls ? P09CurlGuides.BindPoses(headRest, end, male) : new[] { headRest.inverse, chestRest.inverse };
            mesh.boneWeights = weights;
            rigged[key] = mesh;
            return mesh;
        }
#endif
    }
}
