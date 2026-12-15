using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class HarvestWorker
    {
        internal const float SeatSpaceRadius = .36f;
        internal const float GroundSitRadius = .62f;
        internal const float GroundSleepRadius = 1.12f;

        internal bool IsCollapsed => animationDriver?.RestPose == WorkerRestPose.Collapse;
        internal void RiseFromCollapse()
        {
            var clip = village.Settings.RestAnimation(WorkerRestPose.Wake);
            animationDriver.SetRestPose(clip == null ? WorkerRestPose.None : WorkerRestPose.Wake, clip);
        }

        internal bool IsSleeping => animationDriver?.RestPose == WorkerRestPose.LieDown;
        internal bool IsWaking => animationDriver?.RestPose == WorkerRestPose.Wake;
        internal bool IsGroundSleeping => IsSleeping && animationDriver.CurrentBed == null;

        internal bool TryRestFootprint(out Vector3 point, out float radius)
        {
            point = StandingPosition;
            radius = GroundSitRadius;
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
                return true;
            }
            return Action == WorkerAction.Sitting || IsStandingUp;
        }

        // Check space only for the resting action. Walking agents still
        // have no character-vs-character collision or avoidance.
        internal bool SitOnGround()
        {
            if (Action != WorkerAction.Idle || IsStandingUp || !AcceptsInteractionCommands ||
                !CanPerformWorldActions || village?.RestSpaceInUse(this, StandingPosition, GroundSitRadius, includeStanding: false) == true)
                return false;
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
                for (int i = 0; i < 4; i++)
                {
                    Vector3 around = footing + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * radius * .8f;
                    if (Mathf.Abs(village.SurfacePosition(around.x, around.z).y - footing.y) > .28f)
                        return false;
                }
            }
            point = footing;
            return true;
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
