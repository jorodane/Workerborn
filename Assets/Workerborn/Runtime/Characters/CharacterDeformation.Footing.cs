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
            internal Transform Knee;
            internal Vector3 PreviousCenter, SnowEntry;
            internal bool InSnow;
            internal bool Sampled;
            internal FootContact Contact;
            internal float Length;
            internal bool Left;
        }

        private Sole leftSole, rightSole;
        private HarvestWorker footingWorker;
        private WorkerMotion footingMotion;
        private Vector3 previousFootingOrigin;
        private bool hasFootingOrigin;
        private float trailSeconds, snowLoad;

        private void SettleInSnow()
        {
            if (snowLoad <= 0f || hips == null || hips.parent == null || footingWorker == null) return;
            var worker = footingWorker.Carrier != null ? footingWorker.Carrier : footingWorker;
            if (worker.Village == null || !worker.Village.HasSnowCover) return;
            float sink = worker.Village.BootSinkAt(worker.StandingPosition) * snowLoad;
            if (worker == footingWorker && worker.IsResting)
                sink = SnowCover.RestSink(sink, hips.position.y - worker.StandingPosition.y, HeightFactor);
            // RestorePose removes this translation before the next graph
            // evaluation. Never feed the bobbing foot back into the support.
            Change(hips, hips.parent.InverseTransformVector(Vector3.down * sink), Vector3.one);
        }

        private void MoveFoot(bool left, Vector3 adjustment)
        {
            var foot = left ? leftFoot : rightFoot;
            if (foot == null || adjustment.sqrMagnitude < .0000001f) return;
            var thigh = HumanBone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            var knee = HumanBone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            Reach(thigh, knee, foot, foot.position + adjustment, foot.rotation, 1f, ReachMode.RescueLeg);
        }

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
                        Knee = HumanBone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg),
                        Length = bounds.size.z, Left = left
                    };
                }
            }
        }

        private void SampleSoles()
        {
            if (!keepFeetGrounded || footingWorker == null || footingWorker.RidingPerson ||
                !footingWorker.HasGroundedTravel || footingWorker.Village == null ||
                footingMotion is not (WorkerMotion.Walk or WorkerMotion.Run) && !footingWorker.Village.HasSnowCover ||
                !footingWorker.Village.NearSurfaces(footingWorker.StandingPosition) ||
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
            if (!village.TrySoleContact(heel, out var rear) || !village.TrySoleContact(toe, out var front))
            {
                sole.Contact = default;
                sole.Sampled = false;
                return;
            }
            Vector3 center = (heel + toe) * .5f;
            bool landed = sole.Contact.Land(rear.Clearance, front.Clearance, Time.time);
            bool snow = rear.Surface == FootingSurface.Snow && front.Surface == FootingSurface.Snow;
            if (trailSeconds <= 0 && !snow)
            {
                sole.Sampled = sole.InSnow = false;
                return;
            }
            float life = Mathf.Max(trailSeconds, snow ? 3f : 0f);
            float scale = HeightFactor * sole.Length / .20f;
            // Follow the part of the shin actually crossing the powder. An
            // angled leg and a lifted heel rarely share the same XZ footprint.
            var ankle = sole.Left ? leftFoot : rightFoot;
            var knee = sole.Knee;
            float top = (rear.Top + front.Top) * .5f;
            bool buried = snow && knee != null && top > ankle.position.y;
            if (buried)
            {
                Vector3 entry = Vector3.Lerp(ankle.position, knee.position,
                    Mathf.InverseLerp(ankle.position.y, knee.position.y, top));
                var from = hasFootingOrigin && sole.Sampled && sole.InSnow ? sole.SnowEntry : entry;
                float pressure = Mathf.Clamp01((top - ankle.position.y) / SnowCover.FullDepth);
                village.PushSnow(from, entry, pressure, scale, life);
                sole.SnowEntry = entry;
            }
            sole.InSnow = buried;
            // A crossing is an impulse, never the anchor for the rest of the
            // stride. Each loaded pad writes at its current skinned position.
            float above = Mathf.Min(rear.Clearance, front.Clearance);
            if (above < .24f)
            {
                Vector3 travel = hasFootingOrigin && sole.Sampled ? center - sole.PreviousCenter : Vector3.zero;
                travel.y = 0;
                float brush = 1f - Mathf.Clamp01(above / .24f);
                village.BrushSurface(rear, front, travel * (brush * 5f), landed, sole.Contact.HeelFirst,
                    scale, sole.Left, life);
            }
            sole.Sampled = true;
            sole.PreviousCenter = center;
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
