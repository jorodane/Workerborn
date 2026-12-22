using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private IEnumerable<HarvestWorker> RestParticipants()
        {
            if (worker != null && worker.isActiveAndEnabled)
                yield return worker;
            foreach (var resident in villageCharacters.Values)
                if (resident != null && resident != worker && resident.isActiveAndEnabled)
                    yield return resident;
            foreach (var peer in peers.Values)
                if (peer != null && peer.isActiveAndEnabled && peer.Character != null && peer.Character.isActiveAndEnabled)
                    yield return peer.Character;
        }

        private bool RestSpacesOverlap(Vector3 first, float firstRadius, Vector3 second, float secondRadius)
        {
            if (!SharesMap(first, second) || Mathf.Abs(first.y - second.y) > 1.25f)
                return false;
            float x = first.x - second.x, z = first.z - second.z;
            return NpcRestPolicy.FootprintsOverlap(x * x + z * z, firstRadius, secondRadius);
        }

        // One availability query for direct clicks, keyboard seating and
        // NPC plans. The caller's own claim never blocks its arrival.
        internal bool SeatInUse(Vector3 position, HarvestWorker requesting = null)
        {
            foreach (var resident in RestParticipants())
            {
                if (resident == requesting)
                    continue;
                if (resident.TryRestFootprint(out var rest, out float space, position) &&
                    RestSpacesOverlap(position, HarvestWorker.SeatSpaceRadius, rest, space))
                    return true;
                if (resident.ReservedSeat is { } pending &&
                    RestSpacesOverlap(position, HarvestWorker.SeatSpaceRadius, pending.Position, HarvestWorker.SeatSpaceRadius))
                    return true;
                if (!resident.TryGetComponent<NpcRoutine>(out var routine) || !routine.isActiveAndEnabled)
                    continue;
                if (routine.TryGetReservedSeat(out var seat) &&
                    RestSpacesOverlap(position, HarvestWorker.SeatSpaceRadius, seat, HarvestWorker.SeatSpaceRadius) ||
                    routine.TryGetGroundRestClaim(out var reserved, out float radius) &&
                    RestSpacesOverlap(position, HarvestWorker.SeatSpaceRadius, reserved, radius))
                    return true;
            }
            return false;
        }

        internal bool RestSpaceInUse(HarvestWorker requesting, Vector3 point, float radius, bool includeStanding = true,
            HarvestWorker movingAside = null)
        {
            foreach (var resident in RestParticipants())
            {
                if (resident == requesting || resident == movingAside)
                    continue;
                if (resident.TryRestFootprint(out var rest, out float space, point))
                {
                    if (RestSpacesOverlap(point, radius, rest, space))
                        return true;
                }
                else if (includeStanding && RestSpacesOverlap(point, radius, resident.StandingPosition, HarvestWorker.SeatSpaceRadius))
                    return true;
                if (resident.ReservedSeat is { } pending &&
                    RestSpacesOverlap(point, radius, pending.Position, HarvestWorker.SeatSpaceRadius))
                    return true;
                if (!resident.TryGetComponent<NpcRoutine>(out var routine) || !routine.isActiveAndEnabled)
                    continue;
                if (routine.TryGetReservedSeat(out var seat) &&
                    RestSpacesOverlap(point, radius, seat, HarvestWorker.SeatSpaceRadius) ||
                    routine.TryGetGroundRestClaim(out var claim, out float claimedRadius) &&
                    RestSpacesOverlap(point, radius, claim, claimedRadius))
                    return true;
            }
            return false;
        }

        internal float NearestRestNeighbor(HarvestWorker requesting, Vector3 point)
        {
            float nearest = 6f;
            foreach (var resident in RestParticipants())
            {
                if (resident == requesting || !SharesMap(point, resident.StandingPosition))
                    continue;
                Vector3 other = resident.StandingPosition;
                float x = point.x - other.x, z = point.z - other.z;
                nearest = Mathf.Min(nearest, Mathf.Sqrt(x * x + z * z));
            }
            return nearest;
        }
    }
}
