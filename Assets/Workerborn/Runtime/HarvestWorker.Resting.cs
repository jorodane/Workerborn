using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        internal const float SeatSpaceRadius = NpcRestPolicy.SeatSpaceRadius;
        internal const float GroundSitRadius = .62f;
        internal const float GroundSleepRadius = 1.12f;
        // Crossed feet extend about 30 cm in front of the ground-sit origin.
        // Keep the larger personal space for ordinary rest.
        internal const float GroundWorkRadius = .31f;
        private float groundSitSpace = GroundSitRadius;

        internal bool IsCollapsed => animationDriver?.RestPose == WorkerRestPose.Collapse;
        internal void RiseFromCollapse()
        {
            var clip = village.Settings.RestAnimation(WorkerRestPose.Wake);
            animationDriver.SetRestPose(clip == null ? WorkerRestPose.None : WorkerRestPose.Wake, clip);
        }

        internal bool IsSleeping => animationDriver?.RestPose == WorkerRestPose.LieDown;
        internal bool IsWaking => animationDriver?.RestPose == WorkerRestPose.Wake;
        internal bool IsGroundSleeping => IsSleeping && animationDriver.CurrentBed == null;

        internal bool TryRestFootprint(out Vector3 point, out float radius, Vector3? neighbor = null)
        {
            point = StandingPosition;
            radius = groundSitSpace;
            if (OccupiedSeat != null)
            {
                point = OccupiedSeat.Position;
                radius = SeatSpaceRadius;
                return true;
            }
            if (IsReplica && TryGetComponent<RemoteVillagePlayer>(out var peer) && peer.PresentedSeat is Vector3 presented)
            {
                point = presented;
                radius = SeatSpaceRadius;
                return true;
            }
            if (IsResting)
            {
                if (animationDriver.CurrentBed is { } bed)
                    point = bed.Pose.position;
                radius = GroundSleepRadius;
                if (neighbor.HasValue && (IsCollapsed || IsGroundSleeping) &&
                    animationDriver.TryLyingFootprint(neighbor.Value, out var nearest, out float width))
                {
                    point = nearest;
                    radius = width;
                }
                return true;
            }
            return Action == WorkerAction.Sitting || IsStandingUp;
        }

        // Check space only for the resting action. Walking agents still
        // have no character-vs-character collision or avoidance.
        internal bool CanSitOnGroundAt(Vector3 point) =>
            CanActOnGround && TryRestFooting(point, GroundSitRadius, out var spot) &&
            Vector3.ProjectOnPlane(spot - point, Vector3.up).sqrMagnitude <= .01f &&
            !village.RestSpaceInUse(this, spot, GroundSitRadius, includeStanding: false);

        internal void CommandSitOnGround(Vector3 point)
        {
            if (!CanSitOnGroundAt(point)) return;
            ApproachGround(point, () =>
            {
                if (!CanSitOnGroundAt(point) || !SitOnGround())
                    Message?.Invoke("여기에는 앉을 자리가 없다.");
            });
        }

        internal bool SitOnGround(bool closeWork = false)
        {
            float radius = closeWork ? GroundWorkRadius : GroundSitRadius;
            if (Action != WorkerAction.Idle || IsStandingUp || !AcceptsInteractionCommands ||
                !CanPerformWorldActions || village?.RestSpaceInUse(this, StandingPosition, radius, includeStanding: false) == true)
                return false;
            groundSitSpace = radius;
            Action = WorkerAction.Sitting;
            animationDriver?.SetAction((int)WorkerMotion.GroundSit);
            return true;
        }

        internal bool TryRestFooting(Vector3 desired, float radius, out Vector3 point)
        {
            point = default;
            if (!TryGetReachablePoint(desired, 0f, out var footing) ||
                Vector2.Distance(new Vector2(desired.x, desired.z), new Vector2(footing.x, footing.z)) > .45f)
                return false;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (radius > SeatSpaceRadius && NavMesh.FindClosestEdge(footing, out var edge, filter) && edge.distance < radius * .7f)
                return false;
            // Ground sleep uses the authored floor animation. Do not put a
            // lying character across a cliff, wall or uneven floor.
            if (radius >= GroundSleepRadius && village != null)
            {
                // The NavMesh is baked on bare soil. Measure the slope entirely
                // on the current surface, including the centre of the bed.
                float center = village.SurfacePosition(footing.x, footing.z).y;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 around = footing + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * radius * .8f;
                    if (Mathf.Abs(village.SurfacePosition(around.x, around.z).y - center) > .28f)
                        return false;
                }
            }
            point = footing;
            return true;
        }

        // Find space for the actor around a fixed interaction point. Only the
        // approach moves when a seat is taken, never the target itself.
        internal bool TryRestBeside(Vector3 center, Vector3 offset, float radius, out Vector3 spot, bool includeStanding = true)
        {
            for (int i = 0; i < 12; ++i)
            {
                float angle = (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * 30;
                var desired = center + Quaternion.Euler(0, angle, 0) * offset;
                desired = village.SurfacePosition(desired.x, desired.z);
                if (!SharesMap(desired) || !TryRestFooting(desired, radius, out spot)) continue;
                if (InReach(spot, .28f)) spot = StandingPosition;
                if ((spot - center).sqrMagnitude < (radius + .2f) * (radius + .2f) ||
                    village.RestSpaceInUse(this, spot, radius, includeStanding)) continue;
                return true;
            }
            spot = default;
            return false;
        }

        internal bool BeginGroundSleep(Quaternion facing)
        {
            var clip = village?.Settings.RestAnimation(WorkerRestPose.LieDown);
            if (clip == null || animationDriver == null || Action != WorkerAction.Idle || IsStandingUp ||
                village.RestSpaceInUse(this, StandingPosition, GroundSleepRadius, includeStanding: false))
                return false;
            Cancel();
            ClearStandUp();
            transform.rotation = facing;
            animationDriver.SetBedRest(null, WorkerRestPose.LieDown, clip);
            return true;
        }

        internal bool WakeFromSleep()
        {
            if (!IsSleeping)
                return false;
            // Start at the matching part of the get-up clip if interrupted
            // before the lay-down animation reached its final position.
            var clip = village.Settings.RestAnimation(WorkerRestPose.Wake);
            if (clip != null)
                animationDriver.SetBedRest(animationDriver.CurrentBed, WorkerRestPose.Wake, clip, 1f - animationDriver.RestProgress);
            else
                StandUpFromBed();
            return true;
        }
    }
}
