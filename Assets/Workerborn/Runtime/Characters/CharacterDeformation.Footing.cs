#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    public sealed partial class CharacterDeformation
    {
        private struct Sole
        {
            internal Transform Foot, Toes;
            internal Vector3 HeelOffset, ToeOffset;
            internal Vector3 Heel => Foot.TransformPoint(HeelOffset);
            internal Vector3 Toe => Toes.TransformPoint(ToeOffset);
        }

        private Sole leftSole, rightSole;
        private HarvestWorker footingWorker;
        private CharacterActor footingActor;
        private WorkerMotion footingMotion;
        private FootSupport support;
        private Vector3 previousFootingOrigin;
        private bool hasFootingOrigin;
        private float strideDistance;
        private bool? nextLeft;

        private void BindSoles()
        {
            leftSole = BindSole(leftFoot, HumanBone(HumanBodyBones.LeftToes));
            rightSole = BindSole(rightFoot, HumanBone(HumanBodyBones.RightToes));
        }

        private Sole BindSole(Transform foot, Transform toes)
        {
            if (library == null || foot == null || !library.TryRestBone(foot.name, out var ankle))
                return default;
            if (toes == null || !library.TryRestBone(toes.name, out var toe))
            {
                toes = foot;
                toe = ankle;
            }

            // The bare P09 feet share these sole heights and lengths in
            // their measured bind pose. Retain separate heel and toe
            // samples so a sloping ground plane and a rolling foot agree.
            Vector3 ankleOrigin = ankle.MultiplyPoint3x4(Vector3.zero);
            return new Sole
            {
                Foot = foot,
                Toes = toes,
                HeelOffset = ankle.inverse.MultiplyPoint3x4(new Vector3(ankleOrigin.x, .015f, ankleOrigin.z - .019f)),
                ToeOffset = toe.inverse.MultiplyPoint3x4(new Vector3(ankleOrigin.x, .015f, ankleOrigin.z + .117f))
            };
        }

        private void ApplyFooting(float elapsed)
        {
            var village = footingWorker != null ? footingWorker.Village : null;
            bool onStudioFloor = village == null && footingActor != null && footingActor.RenderLayer == 9;
            if (!keepFeetGrounded || animator == null || footingMotion == WorkerMotion.Work ||
                footingWorker != null && !footingWorker.HasGroundedTravel)
            {
                ResetFooting();
                return;
            }

            Vector3 origin = village != null ? footingWorker.StandingPosition :
                onStudioFloor ? footingActor.transform.position : transform.position;
            float ground = origin.y;
            if (!onStudioFloor && (village == null || !village.TryTerrainFooting(origin, out ground) ||
                Mathf.Abs(origin.y - ground) > .65f))
            {
                ResetFooting();
                return;
            }

            Vector3 moved = origin - previousFootingOrigin;
            moved.y = 0f;
            bool continuous = hasFootingOrigin && moved.sqrMagnitude < 1.8f;
            bool running = footingMotion == WorkerMotion.Run;
            bool traveling = running || footingMotion == WorkerMotion.Walk;
            bool measured = leftSole.Foot != null && rightSole.Foot != null;
            float left = measured ? Mathf.Min(leftSole.Heel.y, leftSole.Toe.y) - origin.y : 0f;
            float right = measured ? Mathf.Min(rightSole.Heel.y, rightSole.Toe.y) - origin.y : 0f;

            // Terrain follows the root immediately, independently of the gait.
            // A lifted foot must never drag the entire skeleton down with it.
            float lift = support.Advance(-Mathf.Min(left, right), traveling, continuous, elapsed);
            float offset = ground - origin.y + lift;
            if (Mathf.Abs(offset) > .8f)
            {
                ResetFooting();
                return;
            }
            Vector3 adjustment = Vector3.up * offset;
            var parent = animator.transform.parent;
            Change(animator.transform, parent != null ? parent.InverseTransformVector(adjustment) : adjustment, Vector3.one);
            previousFootingOrigin = origin;
            hasFootingOrigin = true;

            if (!continuous || !traveling || village == null || !village.HasSnowCover)
            {
                strideDistance = 0f;
                nextLeft = null;
                return;
            }
            float distance = moved.magnitude;
            strideDistance += distance;
            float stride = (running ? .57f : .36f) * HeightFactor;
            if (strideDistance < stride || distance <= 0f)
                return;

            // A frame may miss sole contact entirely. Project that step onto
            // the path instead of waiting indefinitely for the same foot.
            Vector3 forward = moved / distance;
            Vector3 across = Vector3.Cross(Vector3.up, forward);
            while (strideDistance >= stride)
            {
                strideDistance -= stride;
                bool stampLeft = nextLeft ?? left <= right;
                float side = (stampLeft ? -.075f : .075f) * HeightFactor;
                Vector3 center = origin - forward * strideDistance + across * side;
                if (measured && strideDistance < stride * .5f && (stampLeft ? left : right) + lift < .055f)
                {
                    Sole foot = stampLeft ? leftSole : rightSole;
                    Vector3 planted = (foot.Heel + foot.Toe) * .5f;
                    if (Mathf.Abs(Vector3.Dot(planted - center, forward)) < stride * .4f)
                        center = planted;
                }
                village.LeaveSnowFootprint(center, forward, HeightFactor);
                nextLeft = !stampLeft;
            }
        }

        internal struct FootSupport
        {
            private float soleLift, stanceLift, lowestContactLift, stanceTime;

            internal float Advance(float sample, bool traveling, bool continuous, float elapsed)
            {
                if (!continuous || !traveling)
                {
                    stanceTime = 0f;
                    lowestContactLift = float.NegativeInfinity;
                    if (!continuous)
                        soleLift = traveling ? Mathf.Clamp(sample, -.035f, .035f) : sample;
                    else
                        soleLift = Mathf.Lerp(soleLift, sample, 1f - Mathf.Exp(-elapsed * 6f));
                    stanceLift = soleLift;
                }
                if (traveling)
                {
                    // Calibrate from the lowest contact over a stride, never
                    // from an individual airborne pose or from the previous offset.
                    lowestContactLift = Mathf.Max(lowestContactLift, sample);
                    stanceTime += elapsed;
                    if (stanceTime >= .55f)
                    {
                        stanceLift = lowestContactLift;
                        stanceTime = 0f;
                        lowestContactLift = float.NegativeInfinity;
                    }
                    soleLift = Mathf.MoveTowards(soleLift, stanceLift, .055f * elapsed);
                }
                return soleLift;
            }
        }

        private void ResetFooting()
        {
            hasFootingOrigin = false;
            strideDistance = 0f;
            nextLeft = null;
        }
    }
}
#endif
