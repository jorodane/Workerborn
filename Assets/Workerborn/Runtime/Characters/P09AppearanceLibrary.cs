using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Authored references to the installed P09 pack. No material asset or
    // vendor FBX is edited. All shapes use the same neutral anatomical frame
    // (metres, Y up, +Z forward) across the six faces and modular outfits.
    public sealed class P09AppearanceLibrary : ScriptableObject
    {
        [Serializable]
        internal sealed class RestBone
        {
            public string name;
            public Vector3 position, x, y, z;
            internal Matrix4x4 Matrix => new Matrix4x4(
                new Vector4(x.x, x.y, x.z, 0), new Vector4(y.x, y.y, y.z, 0),
                new Vector4(z.x, z.y, z.z, 0), new Vector4(position.x, position.y, position.z, 1));
        }

        [Serializable]
        internal sealed class MorphRegion
        {
            public Vector3 center, radius, translation, stretch;
            public bool mirrored;

            internal Vector3 Delta(Vector3 point)
            {
                if (mirrored)
                {
                    // Evaluate the two sides in the same reflected frame.
                    // Both halves contribute near the midline, with compact,
                    // smooth support rather than a hard left/right seam.
                    Vector3 other = point; other.x = -other.x;
                    Vector3 reflected = DeltaOne(other); reflected.x = -reflected.x;
                    return DeltaOne(point) + reflected;
                }
                return DeltaOne(point);
            }

            private Vector3 DeltaOne(Vector3 point)
            {
                Vector3 offset = point - center;
                var distance = new Vector3(offset.x / radius.x, offset.y / radius.y, offset.z / radius.z);
                float squared = distance.sqrMagnitude;
                if (squared >= 1f)
                    return Vector3.zero;
                float t = Mathf.Clamp01((Mathf.Sqrt(squared) - .25f) / .75f);
                float weight = 1f - t * t * (3f - 2f * t);
                return (translation + Vector3.Scale(stretch, offset)) * weight;
            }
        }

        [Serializable]
        internal sealed class MorphChannel
        {
            public AppearanceControl control;
            public bool face;
            public MorphRegion[] regions;
            internal Vector3 Delta(Vector3 point)
            {
                Vector3 sum = Vector3.zero;
                foreach (var region in regions)
                    sum += region.Delta(point);
                return sum;
            }
        }

        [Serializable]
        internal sealed class ExpressionWeight
        {
            public string renderer, shape;
            public float weight;
        }

        [Serializable]
        internal sealed class ExpressionPreset
        {
            public string label;
            public ExpressionWeight[] weights;
        }

        [SerializeField] private RestBone[] restBones;
        [SerializeField] private MorphChannel[] morphs;
        [SerializeField] private ExpressionPreset[] expressions;

        private Dictionary<string, Matrix4x4> boneMatrices;
        private static P09AppearanceLibrary instance;
        internal static P09AppearanceLibrary Shared => instance != null ? instance :
            (instance = Resources.Load<P09AppearanceLibrary>("P09AppearanceLibrary"));
        internal IReadOnlyList<MorphChannel> Morphs => morphs ?? Array.Empty<MorphChannel>();

        private void IndexBones()
        {
            if (boneMatrices != null)
                return;
            boneMatrices = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
            foreach (var bone in restBones ?? Array.Empty<RestBone>())
                if (bone != null && !string.IsNullOrEmpty(bone.name))
                    boneMatrices[bone.name] = bone.Matrix;
        }

        internal bool TryRestBone(string name, out Matrix4x4 matrix)
        {
            IndexBones();
            return boneMatrices.TryGetValue(name, out matrix);
        }

        internal bool TryMeshFrame(SkinnedMeshRenderer renderer, bool face, out Matrix4x4 frame)
        {
            frame = Matrix4x4.identity;
            var mesh = renderer.sharedMesh;
            if (mesh == null)
                return false;
            var bones = renderer.bones;
            var bind = mesh.bindposes;
            // Use the same stable central bones on each modular piece. A
            // bindpose maps a neutral vertex into bone-local coordinates;
            // the authored rest matrix then maps it into the source rig.
            string[] preferred = face
                ? new[] { "Head", "Neck", "UpperChest", "Hips", "root" }
                : new[] { "Hips", "Spine", "Chest", "UpperChest", "Head", "root" };
            foreach (string name in preferred)
                for (int i = 0; i < bones.Length && i < bind.Length; i++)
                    if (bones[i] != null && bones[i].name == name && TryRestBone(name, out var bone))
                    {
                        frame = bone * bind[i];
                        return true;
                    }
            for (int i = 0; i < bones.Length && i < bind.Length; i++)
                if (bones[i] != null && TryRestBone(bones[i].name, out var bone))
                {
                    frame = bone * bind[i];
                    return true;
                }
            return false;
        }

        internal Material ColorMaterial(Material original, string renderer, CharacterLook look)
        {
            if (original == null)
                return original;
            string name = original.name;
            if (look.eyeColor > 0 && name.StartsWith("P09_Eye", StringComparison.Ordinal))
                return P09ColorChoice.Select("Eye", look.eyeColor, false, original);
            if (look.skinColor > 0 &&
                (name.StartsWith("P09_Female_Skin", StringComparison.Ordinal) || name.StartsWith("P09_Male_Skin", StringComparison.Ordinal)))
                return P09ColorChoice.Select("Skin", look.skinColor,
                    name.StartsWith("P09_Male", StringComparison.Ordinal), original);
            if (look.hairColor > 0 && renderer.StartsWith("Hair_", StringComparison.Ordinal) &&
                name.StartsWith("P09_Hair", StringComparison.Ordinal))
                return P09ColorChoice.Select("Hair", look.hairColor, renderer == "Hair_10", original);
            return original;
        }

        internal ExpressionPreset Expression(int index) =>
            expressions != null && index >= 0 && index < expressions.Length ? expressions[index] : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => instance = null;
    }
}
