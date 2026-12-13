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
            var weights = new BoneWeight[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                // Both P09 body types share the same bind skull. The imported
                // roots were fitted to a lower, narrower crown. Taper the
                // correction out before the hanging ends reach the shoulders.
                Vector3 vertex = vertices[i];
                float crown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.34f, 1.49f, vertex.y));
                vertex.x *= 1f + .20f * crown;
                vertex.z += (.004f + (vertex.z + .018f) * .36f) * crown;
                vertex.y += .036f * crown;
                // Keep the inner strands just clear of the back and sides
                // of the skull without moving the bangs or changing the ends.
                if (vertex.y > 1.40f && vertex.z < .037f)
                {
                    var center = new Vector3(0f, 1.465f, -.014f);
                    Vector3 offset = vertex - center;
                    float skull = new Vector3(offset.x / .090f, offset.y / .092f, offset.z / .097f).magnitude;
                    float strength = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.40f, 1.46f, vertex.y));
                    vertex += offset * Mathf.Clamp(1f / Mathf.Max(skull, .62f) - 1f, 0f, .45f) * strength;
                }
                vertices[i] = vertex;
                // The crown follows the animated Head. Long ends gradually
                // share the upper body's motion around the shoulders.
                float headWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.27f, 1.37f, vertices[i].y));
                weights[i] = headWeight >= .5f
                    ? new BoneWeight { boneIndex0 = 0, weight0 = headWeight, boneIndex1 = 1, weight1 = 1f - headWeight }
                    : new BoneWeight { boneIndex0 = 1, weight0 = 1f - headWeight, boneIndex1 = 0, weight1 = headWeight };
            }

            var mesh = Instantiate(source);
            mesh.name = source.name + " (P09 skin)";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.vertices = vertices;
            mesh.bindposes = new[] { headRest.inverse, chestRest.inverse };
            mesh.boneWeights = weights;
            mesh.RecalculateBounds();
            rigged[key] = mesh;
            return mesh;
        }
#endif
    }
}
