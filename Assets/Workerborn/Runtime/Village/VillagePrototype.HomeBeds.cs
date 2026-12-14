using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private void RegisterHomeBedRules(VillageRules rules)
        {
            foreach (var door in mapRoot.GetComponentsInChildren<VillageBuildingDoor>(true))
                RegisterRoom(door.InteriorPrefab, door.BuildingId, null, null);
            foreach (var plot in buildPlots.Values)
                foreach (var facility in settings.PlotFacilities)
                {
                    if (facility == null || facility.Prefab == null || !plot.Footprint.Contains(facility.Footprint))
                        continue;
                    var door = facility.Prefab.GetComponentInChildren<VillageBuildingDoor>(true);
                    if (door != null)
                        RegisterRoom(door.InteriorPrefab, $"plot/{plot.Id}/{door.BuildingId}", plot.Id, facility.Id);
                }

            void RegisterRoom(VillageInteriorMap room, string roomId, string plotId, string facilityId)
            {
                if (room == null || string.IsNullOrWhiteSpace(roomId))
                    return;
                foreach (var bed in room.Beds)
                {
                    if (string.IsNullOrWhiteSpace(bed.HomeSlot))
                        continue;
                    string id = VillageBed.ScopedHomeId(roomId, bed.HomeSlot);
                    string resident = string.IsNullOrWhiteSpace(bed.DefaultResidentOwner) ? null :
                        ConversationSnapshot.NpcPrefix + rules.ResidentId(bed.DefaultResidentOwner);
                    if (!rules.HomeBeds.TryAdd(id, new HomeBedRule(id, roomId, plotId, facilityId, resident, bed.AssignAutomatically)))
                        Debug.LogError($"More than one bed uses the home slot '{id}'.", bed);
                }
                if (room.GuestRoomPrefab != null)
                    RegisterRoom(room.GuestRoomPrefab, roomId + "/guest", plotId, facilityId);
            }
        }

        internal string BedOwnerId(HarvestWorker person) => person.HasPlayerOwner ? person.PlayerId :
            ConversationSnapshot.NpcPrefix + person.CharacterId;

        internal string BedOwnerName(HomeBedClaim claim)
        {
            if (claim.ownerId == LegendPlayerId)
                return LegendPlayerName;
            var owner = ResolveConversationActor(claim.ownerId);
            return owner != null && owner.TryGetComponent<VillageInteractable>(out var subject)
                ? subject.DisplayName : claim.ownerName;
        }

        internal VillageBed HomeBedFor(HarvestWorker person)
        {
            var home = State.HomeBedFor(BedOwnerId(person));
            if (home == null || !interiors.TryGetValue(home.RoomId, out var room) || !CanEnterInterior(person, room))
                return null;
            foreach (var bed in room.Beds)
                if (bed != null && bed.CanInteract && bed.HomeId == home.Id)
                    return bed;
            return null;
        }

        internal bool CanUseBed(HarvestWorker person, VillageBed bed)
        {
            return bed != null && bed.CanInteract && CanEnterInterior(person, bed.Room) &&
                (bed.HomeId == null || State.HomeBedOccupant(bed.HomeId).ownerId == BedOwnerId(person)) &&
                !BedInUse(bed, person);
        }

        internal bool CanClaimHomeBed(VillageBed bed) =>
            bed != null && bed.CanInteract && bed.HomeId != null &&
            State.CanClaimHomeBed(BedOwnerId(worker), bed.HomeId);

        internal void ClaimHomeBed(VillageBed bed)
        {
            if (CanClaimHomeBed(bed) && worker.SharesMap(bed.Approach.position) &&
                worker.InReach(bed.Approach.position, .8f) && !BedInUse(bed, worker))
                PerformWorld(CampaignAction.ClaimHomeBed, bed.HomeId);
        }

        private void AssignLocalHomeBed()
        {
            if (!IsOnline && !State.AwaitingIncarnation)
                State.AssignAutomaticHomeBed(BedOwnerId(worker), LegendPlayerName);
        }

        internal bool TryShelteredRest(HarvestWorker person, VillageFacilityType facility, out Vector3 point, out VillageBuildingDoor door)
        {
            point = default;
            door = null;
            if (facility == null)
                return false;
            float bestDistance = float.PositiveInfinity;
            foreach (var room in interiors.Values)
            {
                if (room.GetComponent<VillageFacility>()?.FacilityType != facility ||
                    !TryMeasureRoute(person, room.ResidentSpawnPoint.position, 0f, out var entrance, out float distance) ||
                    distance >= bestDistance)
                    continue;
                bestDistance = distance;
                point = room.ResidentSpawnPoint.position;
                door = entrance;
            }
            return !float.IsPositiveInfinity(bestDistance);
        }
    }
}
