using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private Vector3? groundRestClaim;
        private float groundRestRadius;
        private Quaternion groundRestFacing;

        private bool IsWatchfulBreak => state == RoutineState.Scheduled && questState == null &&
            activeSchedule?.Activity == NpcActivity.Resting && npc.Definition.Personality.StandDuringBreaks &&
            character.CharacterState.StaminaFill >= .6f;

        internal bool TryGetGroundRestClaim(out Vector3 point, out float radius)
        {
            point = groundRestClaim.GetValueOrDefault();
            radius = groundRestRadius;
            return groundRestClaim.HasValue && character != null && character.isActiveAndEnabled;
        }

        private void ClearGroundRestClaim()
        {
            groundRestClaim = null;
            groundRestRadius = 0f;
        }

        private Vector3? NearbyRestFacility()
        {
            if (scheduledFacility == null)
                return null;
            float best = float.PositiveInfinity;
            Vector3? anchor = null;
            foreach (var facility in FindObjectsByType<VillageFacility>(FindObjectsSortMode.None))
            {
                Vector3 point = facility.StandingPoint.position;
                if (!MatchesFacility(facility, scheduledFacility) || !character.SharesMap(point) ||
                    !game.CanVisitArea(character, point))
                    continue;
                float distance = (point - character.StandingPosition).sqrMagnitude;
                if (distance >= best)
                    continue;
                best = distance;
                anchor = point;
            }
            return anchor;
        }

        private bool HasRestFacility()
        {
            if (scheduledFacility == null)
                return false;
            foreach (var facility in FindObjectsByType<VillageFacility>(FindObjectsSortMode.None))
                if (MatchesFacility(facility, scheduledFacility) && game.CanVisitArea(character, facility.StandingPoint.position))
                    return true;
            return false;
        }

        private bool SettleGroundRest(bool sleep, bool sit, Vector3? preferred = null, float minimumComfort = -1f)
        {
            if (character.IsResting || character.IsStandingUp)
                return true;
            if (character.Action == WorkerAction.Sitting)
                return true;
            float radius = sleep ? HarvestWorker.GroundSleepRadius : sit ? HarvestWorker.GroundSitRadius : HarvestWorker.SeatSpaceRadius;
            if (groundRestClaim is Vector3 claim &&
                (Mathf.Abs(radius - groundRestRadius) > .01f ||
                 game.RestSpaceInUse(character, claim, radius, includeStanding: false) ||
                 minimumComfort >= 0f && game.ExpectedComfortAt(character, claim) < minimumComfort))
            {
                if (character.Action == WorkerAction.Moving)
                    character.Cancel();
                ClearGroundRestClaim();
            }
            if (character.Action == WorkerAction.Moving)
                return groundRestClaim.HasValue;
            if (character.Action != WorkerAction.Idle)
                return false;
            if (!groundRestClaim.HasValue)
            {
                if (!FindGroundRest(preferred ?? character.StandingPosition, radius, minimumComfort, sleep, preferred.HasValue, out var point))
                    return false;
                groundRestClaim = point;
                groundRestRadius = radius;
                groundRestFacing = Quaternion.Euler(0f, RestHeading(), 0f);
            }
            Vector3 destination = groundRestClaim.Value;
            if (!character.InReach(destination, .18f))
            {
                character.CommandMove(destination, walk: true);
                if (character.Action == WorkerAction.Moving)
                    return true;
                ClearGroundRestClaim();
                return false;
            }

            bool settled;
            if (sleep)
                settled = character.BeginGroundSleep(groundRestFacing);
            else if (sit)
                settled = character.SitOnGround();
            else
            {
                character.SetDutyDirection(groundRestFacing * Vector3.forward);
                settled = true;
            }
            if (!settled)
            {
                ClearGroundRestClaim();
                return false;
            }
            waitingActivity = sleep ? NpcActivity.Sleeping : NpcActivity.Resting;
            return true;
        }

        private bool FindGroundRest(Vector3 anchor, float radius, float minimumComfort, bool sleep, bool preferAnchor, out Vector3 point)
        {
            float best = float.PositiveInfinity;
            Vector3 chosen = default;
            float heading = RestHeading();
            if (!preferAnchor || Vector3.Distance(character.StandingPosition, anchor) < 5f)
                Consider(character.StandingPosition);
            Consider(anchor);
            // A small, deterministic fan around the current/desired rest
            // area. Each candidate is a real reachable point with its own
            // vacant footprint, not a common fixed spawn or an offset in air.
            for (int ring = 1; ring <= 3; ring++)
                for (int sector = 0; sector < 8; sector++)
                {
                    Vector3 delta = Quaternion.Euler(0f, heading + sector * 45f + ring * 17f, 0f) *
                        Vector3.forward * (ring * 1.65f);
                    Vector3 candidate = anchor + delta;
                    Consider(game.SurfacePosition(candidate.x, candidate.z));
                }
            point = chosen;
            return !float.IsPositiveInfinity(best);

            void Consider(Vector3 candidate)
            {
                if (!character.SharesMap(candidate) || !character.TryRestFooting(candidate, radius, out var footing) ||
                    game.RestSpaceInUse(character, footing, radius))
                    return;
                float comfort = game.ExpectedComfortAt(character, footing);
                if (comfort < minimumComfort)
                    return;
                float cost = Vector3.Distance(character.StandingPosition, footing) +
                    Vector3.Distance(anchor, footing) * (preferAnchor ? 1.3f : .4f) +
                    npc.Definition.Personality.RestDistanceCost(game.NearestRestNeighbor(character, footing)) -
                    (sleep ? comfort * 1.6f : 0f);
                if (cost >= best)
                    return;
                chosen = footing;
                best = cost;
            }
        }

        private float RestHeading()
        {
            // Stable per character, including cloned definitions in other
            // worlds; different sleepers need not all face the same way.
            uint hash = 2166136261u;
            foreach (char ch in character.CharacterId ?? npc.Definition.Id ?? string.Empty)
                hash = unchecked((hash ^ ch) * 16777619u);
            return hash % 360u;
        }
    }
}
