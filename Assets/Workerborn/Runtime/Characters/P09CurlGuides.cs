#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    // The curl meshes have hundreds of disconnected tubes with coincident
    // tips. Keep their render topology out of Magica's mesh reduction jobs.
    // A small ring of bone chains carries adjacent locks together instead.
    internal sealed class P09CurlGuides
    {
        internal const int Sectors = 8;
        private const int Rows = 5;
        private const int Count = Sectors * Rows;
        private readonly Transform anchor, follow;
        internal readonly Transform[] Roots = new Transform[Sectors];

        // The resampled tubes emitted by build_stylized_hair.py all exceed
        // the normal 12,500-face budget. Guard future dense imports as well.
        internal static bool Needed(Mesh mesh) => mesh.GetIndexCount(0) > 3 * 20000;

        private static float Crown(float end) => Mathf.Max(1.345f, end + .076f);

        internal static BoneWeight Weight(Vector3 p, float end)
        {
            float crown = Crown(end);
            float sector = Mathf.Repeat(Mathf.Atan2(p.x, p.z + .012f) * (Sectors / (2f * Mathf.PI)), Sectors);
            int slice = Mathf.FloorToInt(sector);
            float across = sector - slice;
            int a = 1 + (slice % Sectors) * Rows, b = 1 + ((slice + 1) % Sectors) * Rows;
            if (across > .5f)
            {
                (a, b) = (b, a);
                across = 1f - across;
            }
            if (p.y >= crown)
            {
                float head = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(crown, crown + .075f, p.y));
                return Ordered(0, head, a, (1f - head) * (1f - across), b, (1f - head) * across, 0, 0f);
            }

            float depth = Mathf.InverseLerp(crown, end, p.y) * (Rows - 1);
            int row = Mathf.Min(Rows - 2, Mathf.FloorToInt(depth));
            float down = depth - row;
            return Ordered(a + row, (1f - down) * (1f - across), a + row + 1, down * (1f - across),
                b + row, (1f - down) * across, b + row + 1, down * across);
        }

        private static BoneWeight Ordered(int a, float w, int b, float x, int c, float y, int d, float z)
        {
            // Unity also uses this order when only two influences are enabled.
            if (w < x) { (a, b) = (b, a); (w, x) = (x, w); }
            if (y < z) { (c, d) = (d, c); (y, z) = (z, y); }
            if (w < y) { (a, c) = (c, a); (w, y) = (y, w); }
            if (x < z) { (b, d) = (d, b); (x, z) = (z, x); }
            if (x < y) { (b, c) = (c, b); (x, y) = (y, x); }
            return new BoneWeight { boneIndex0 = a, weight0 = w, boneIndex1 = b, weight1 = x,
                boneIndex2 = c, weight2 = y, boneIndex3 = d, weight3 = z };
        }

        internal static Matrix4x4[] BindPoses(Matrix4x4 head, float end, bool male)
        {
            var poses = new Matrix4x4[Count + 1];
            poses[0] = head.inverse;
            for (int i = 0; i < Sectors; i++)
            {
                float angle = i * 2f * Mathf.PI / Sectors;
                for (int j = 0; j < Rows; j++)
                {
                    float y = Mathf.Lerp(Crown(end), end, j / (Rows - 1f));
                    var point = new Vector3(Mathf.Sin(angle) * .125f, y, Mathf.Cos(angle) * .128f - .012f);
                    poses[1 + i * Rows + j] = Matrix4x4.Translate(-P09HairDrape.Fit(point, male));
                }
            }
            return poses;
        }

        internal P09CurlGuides(SkinnedMeshRenderer skin, Transform head, Transform chest)
        {
            var poses = skin.sharedMesh.bindposes;
            var bones = new Transform[poses.Length];
            bones[0] = head;
            follow = skin.sharedMesh.bounds.min.y > 1.29f ? head : chest;
            P09AppearanceLibrary.Shared.TryRestBone(follow.name, out var rest);
            anchor = new GameObject("Curl support").transform;
            anchor.SetParent(skin.transform, false);
            FollowPose();
            for (int i = 0; i < Sectors; i++)
            {
                var parent = anchor;
                var previous = rest;
                for (int j = 0; j < Rows; j++)
                {
                    int k = 1 + i * Rows + j;
                    var current = poses[k].inverse;
                    var local = previous.inverse * current;
                    var bone = new GameObject($"Curl {i}.{j}").transform;
                    bone.SetParent(parent, false);
                    bone.SetLocalPositionAndRotation(local.MultiplyPoint3x4(Vector3.zero), local.rotation);
                    if (j == 0)
                        Roots[i] = bone;
                    parent = bones[k] = bone;
                    previous = current;
                }
            }
            skin.bones = bones;
        }

        internal void FollowPose()
        {
            if (anchor == null || follow == null)
                return;
            anchor.SetPositionAndRotation(follow.position, follow.rotation);
            anchor.localScale = Vector3.one * (follow.lossyScale.y / Mathf.Max(.001f, anchor.parent.lossyScale.y));
        }
    }
}
#endif
