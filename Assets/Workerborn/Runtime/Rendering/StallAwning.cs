using UnityEngine;

namespace Workerborn
{
    // The canopy and its cross-braces form one mesh. Test their actual faces, so
    // looking through the open side of a stall never makes its roof disappear.
    internal sealed class StallAwning
    {
        internal readonly MeshRenderer Frame;
        internal VillageInteractable Attendant, Customer;
        private readonly Bounds bounds;
        private readonly Vector3[] points;
        private readonly int[] indices;

        internal StallAwning(MeshRenderer frame, Mesh mesh)
        {
            Frame = frame;
            bounds = mesh.bounds;
            points = mesh.vertices;
            indices = mesh.triangles;
        }

        internal bool Obstructs(Vector3 camera, Vector3 player)
        {
            if (Frame == null || (Frame.bounds.center - player).sqrMagnitude > 64f) return false;
            var local = Frame.transform.worldToLocalMatrix;
            var eye = local.MultiplyPoint3x4(camera);
            return Across(player) || Attendant != null && Across(Attendant.transform.position) ||
                Customer != null && Across(Customer.transform.position);

            bool Across(Vector3 feet) => Covered(feet + Vector3.up * 1.55f) || Covered(feet + Vector3.up * 1.28f);

            bool Covered(Vector3 target)
            {
                var end = local.MultiplyPoint3x4(target);
                var direction = end - eye;
                if (!bounds.Contains(eye) && (!bounds.IntersectRay(new Ray(eye, direction), out float hit) ||
                    hit * hit > direction.sqrMagnitude)) return false;
                return Blocks(eye, end);
            }
        }

        // Two-sided segment/triangle intersection in model space. Avoid adding
        // a physics collider which would intercept clicks or block navigation.
        private bool Blocks(Vector3 eye, Vector3 end)
        {
            Vector3 sight = end - eye;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = points[indices[i]];
                var ab = points[indices[i + 1]] - a;
                var ac = points[indices[i + 2]] - a;
                var h = Vector3.Cross(sight, ac);
                float determinant = Vector3.Dot(ab, h);
                if (Mathf.Abs(determinant) < 1e-8f) continue;
                var from = eye - a;
                float u = Vector3.Dot(from, h) / determinant;
                if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(from, ab);
                float v = Vector3.Dot(sight, q) / determinant;
                if (v < 0 || u + v > 1) continue;
                float t = Vector3.Dot(ac, q) / determinant;
                if (t > 0 && t < 1) return true;
            }
            return false;
        }
    }
}
