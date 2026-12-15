#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    public sealed partial class CharacterDeformation
    {
        // Sample the same skin weights as the visible boot (or bare foot).
        // Retargeted humanoid foot axes need not match the mesh's bind pose.
        private readonly struct SkinPoint
        {
            private readonly Transform a, b, c, d;
            private readonly Vector3 pa, pb, pc, pd;
            private readonly BoneWeight weight;

            internal SkinPoint(Transform[] bones, Matrix4x4[] bind, Vector3 vertex, BoneWeight w)
            {
                weight = w;
                a = bones[w.boneIndex0]; pa = bind[w.boneIndex0].MultiplyPoint3x4(vertex);
                b = bones[w.boneIndex1]; pb = bind[w.boneIndex1].MultiplyPoint3x4(vertex);
                c = bones[w.boneIndex2]; pc = bind[w.boneIndex2].MultiplyPoint3x4(vertex);
                d = bones[w.boneIndex3]; pd = bind[w.boneIndex3].MultiplyPoint3x4(vertex);
            }

            internal Vector3 Position
            {
                get
                {
                    Vector3 p = a.TransformPoint(pa) * weight.weight0;
                    if (weight.weight1 > 0) p += b.TransformPoint(pb) * weight.weight1;
                    if (weight.weight2 > 0) p += c.TransformPoint(pc) * weight.weight2;
                    if (weight.weight3 > 0) p += d.TransformPoint(pd) * weight.weight3;
                    return p;
                }
            }
        }

        private sealed class Sole
        {
            internal SkinPoint RearA, RearB, FrontA, FrontB;
            internal Vector3 PreviousHeel, PreviousToe;
            internal FootContact Contact;
            internal float Length;
            internal bool Left;
        }

        private Sole leftSole, rightSole;
        private HarvestWorker footingWorker;
        private WorkerMotion footingMotion;
        private Vector3 previousFootingOrigin;
        private bool hasFootingOrigin;
        private float trailSeconds;

        private void BindSoles()
        {
            ResetFooting();
            leftSole = rightSole = null;
            if (library == null || leftFoot == null || rightFoot == null) return;
            foreach (var part in visible)
            {
                var renderer = part.Renderer;
                if (renderer == null || !renderer.name.EndsWith("_Leg", System.StringComparison.Ordinal) ||
                    renderer.sharedMesh is not { isReadable: true } mesh || !library.TryMeshFrame(renderer, false, out var frame))
                    continue;
                var vertices = mesh.vertices;
                var weights = mesh.boneWeights;
                if (weights.Length != vertices.Length) continue;
                var bind = mesh.bindposes;
                var joints = renderer.bones;
                // A mirrored module or a crossed step must never exchange the feet.
                // Use the dominant skin joint, including the toes, to partition the mesh.
                var side = new int[joints.Length];
                for (int i = 0; i < joints.Length; i++)
                    if (joints[i] != null)
                        side[i] = joints[i].IsChildOf(leftFoot) ? -1 : joints[i].IsChildOf(rightFoot) ? 1 : 0;
                var rest = new Vector3[vertices.Length];
                for (int i = 0; i < rest.Length; i++) rest[i] = frame.MultiplyPoint3x4(vertices[i]);
                leftSole = Measure(true);
                rightSole = Measure(false);
                if (leftSole != null && rightSole != null) break;

                Sole Measure(bool left)
                {
                    var bounds = new Bounds();
                    float floor = float.PositiveInfinity;
                    bool OnFoot(int i) => side[weights[i].boneIndex0] == (left ? -1 : 1);
                    for (int i = 0; i < rest.Length; i++)
                        if (OnFoot(i)) floor = Mathf.Min(floor, rest[i].y);
                    if (floor > .07f) return null;
                    bool started = false;
                    for (int i = 0; i < rest.Length; i++)
                    {
                        var p = rest[i];
                        if (!OnFoot(i) || p.y >= floor + .016f) continue;
                        if (!started) bounds = new Bounds(p, Vector3.zero);
                        bounds.Encapsulate(p);
                        started = true;
                    }
                    if (!started || bounds.size.z < .08f) return null;
                    SkinPoint Nearest(float x, float z)
                    {
                        Vector3 target = new(Mathf.Lerp(bounds.min.x, bounds.max.x, x), floor,
                            Mathf.Lerp(bounds.min.z, bounds.max.z, z));
                        float best = float.PositiveInfinity;
                        int index = 0;
                        for (int i = 0; i < rest.Length; i++)
                        {
                            if (!OnFoot(i)) continue;
                            Vector3 delta = rest[i] - target;
                            delta.y *= 4f;
                            if (delta.sqrMagnitude >= best) continue;
                            best = delta.sqrMagnitude;
                            index = i;
                        }
                        return new SkinPoint(joints, bind, vertices[index], weights[index]);
                    }
                    return new Sole
                    {
                        RearA = Nearest(.28f, .09f), RearB = Nearest(.72f, .09f),
                        FrontA = Nearest(.28f, .91f), FrontB = Nearest(.72f, .91f),
                        Length = bounds.size.z, Left = left
                    };
                }
            }
        }

        private void SampleSoles()
        {
            if (!keepFeetGrounded || footingMotion is not (WorkerMotion.Walk or WorkerMotion.Run) ||
                footingWorker == null || !footingWorker.HasGroundedTravel || footingWorker.Village == null ||
                leftSole == null || rightSole == null)
            {
                ResetFooting();
                return;
            }
            Vector3 origin = footingWorker.StandingPosition;
            if ((origin - previousFootingOrigin).sqrMagnitude > 1.8f) ResetFooting();
            previousFootingOrigin = origin;
            Track(leftSole);
            Track(rightSole);
            hasFootingOrigin = true;
        }

        internal bool TrySampleSole(bool left, out Vector3 heel, out Vector3 toe)
        {
            var sole = left ? leftSole : rightSole;
            heel = toe = default;
            if (sole == null) return false;
            heel = (sole.RearA.Position + sole.RearB.Position) * .5f;
            toe = (sole.FrontA.Position + sole.FrontB.Position) * .5f;
            return true;
        }

        private void Track(Sole sole)
        {
            var village = footingWorker.Village;
            if (!TrySampleSole(sole.Left, out var heel, out var toe)) return;
            if (!village.TrySoleContact(heel, out float rear, out var heelLoad) ||
                !village.TrySoleContact(toe, out float front, out var toeLoad))
            {
                sole.Contact = default;
                return;
            }
            if (sole.Contact.Land(heel.y - rear, toe.y - front, Time.time) && hasFootingOrigin)
            {
                Vector3 a = Vector3.Lerp(sole.PreviousHeel, heel, sole.Contact.Fraction);
                Vector3 b = Vector3.Lerp(sole.PreviousToe, toe, sole.Contact.Fraction);
                var center = (a + b) * .5f;
                village.LeaveFootprint(center, b - a, HeightFactor * sole.Length / .20f, sole.Left,
                    village.FootingAt(center), GetInstanceID(), trailSeconds);
            }
            if (sole.Contact.Planted)
                village.PressFootprint(GetInstanceID(), sole.Left, heelLoad, toeLoad);
            sole.PreviousHeel = heel;
            sole.PreviousToe = toe;
        }

        private void ResetFooting()
        {
            if (!hasFootingOrigin) return;
            hasFootingOrigin = false;
            if (leftSole != null) leftSole.Contact = default;
            if (rightSole != null) rightSole.Contact = default;
        }
    }
}
#endif
