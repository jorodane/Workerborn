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
        private float footingAdjustment;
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
            bool onStudioFloor = footingActor != null && footingActor.RenderLayer == 9;
            if (!keepFeetGrounded || animator == null || footingMotion == WorkerMotion.Work ||
                footingWorker != null && !footingWorker.HasGroundedTravel ||
                leftSole.Foot == null || rightSole.Foot == null)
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

            Vector3 lh = leftSole.Heel, lt = leftSole.Toe;
            Vector3 rh = rightSole.Heel, rt = rightSole.Toe;
            float left = Mathf.Min(Clearance(lh), Clearance(lt));
            float right = Mathf.Min(Clearance(rh), Clearance(rt));
            float gap = Mathf.Min(left, right);
            bool running = footingMotion == WorkerMotion.Run;
            bool walking = footingMotion == WorkerMotion.Walk;
            float air = running ? .039f : walking ? .015f : 0f;
            // Bring the lower sole to the surface while keeping the small
            // flight phase of the run. Only the presented rig is translated.
            float target = -gap + Mathf.Clamp(gap - (origin.y - ground), 0f, air);
            if (Mathf.Abs(target) > .8f)
            {
                ResetFooting();
                return;
            }

            Vector3 moved = origin - previousFootingOrigin;
            moved.y = 0f;
            bool continuous = hasFootingOrigin && moved.sqrMagnitude < 1.8f;
            footingAdjustment = continuous
                ? Mathf.Lerp(footingAdjustment, target, 1f - Mathf.Exp(-elapsed * 20f)) : target;
            var adjustment = Vector3.up * footingAdjustment;
            var parent = animator.transform.parent;
            Change(animator.transform, parent != null ? parent.InverseTransformVector(adjustment) : adjustment, Vector3.one);
            previousFootingOrigin = origin;
            hasFootingOrigin = true;

            if (!(continuous && (walking || running) && village != null && village.HasSnowCover))
            {
                strideDistance = 0f;
                nextLeft = null;
                return;
            }
            strideDistance += moved.magnitude;
            float stride = (running ? .57f : .36f) * HeightFactor;
            if (strideDistance < stride || moved.sqrMagnitude < .000004f)
                return;

            bool stampLeft = nextLeft ?? left <= right;
            if ((stampLeft ? left : right) + footingAdjustment > .09f)
                return;
            Vector3 heel = stampLeft ? lh : rh;
            Vector3 toe = stampLeft ? lt : rt;
            village.LeaveSnowFootprint((heel + toe) * .5f + adjustment, toe - heel, HeightFactor);
            strideDistance = Mathf.Max(0f, strideDistance - stride);
            nextLeft = !stampLeft;

            float Clearance(Vector3 point) =>
                point.y - (village != null && village.TryTerrainFooting(point, out float surface) ? surface : ground);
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
