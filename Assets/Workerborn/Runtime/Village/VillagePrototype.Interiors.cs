using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        [Header("Building interiors")]
        [SerializeField, Tooltip("Origin of the isolated interior maps. Place it beyond view of the village and clouds.")]
        private Transform interiorsRoot;

        // Leave enough space for each room and its camera view.
        private const float InteriorSpacing = 240f;
        private const int InteriorsPerRow = 12;
        private readonly Dictionary<string, VillageInteriorMap> interiors = new Dictionary<string, VillageInteriorMap>();
        private readonly Dictionary<VillagePlot, int> plotInteriorSlots = new Dictionary<VillagePlot, int>();
        public VillageInteriorMap CurrentInterior { get; private set; }

        internal (MonoBehaviour Source, string Name, string Description) CurrentArea
        {
            get
            {
                if (CurrentInterior != null)
                    return (CurrentInterior, CurrentInterior.MapName, CurrentInterior.MapDescription);
                if (InRebirthZone && rebirthZone != null)
                    return (rebirthZone, rebirthZone.MapName, rebirthZone.MapDescription);
                if (mapRegion != null && worker != null && State?.SettlementArea(PlayerPoint) is { } place)
                    return (mapRegion, place.Name, place.Description);
                return mapRegion != null ? (mapRegion, mapRegion.MapName, mapRegion.MapDescription) :
                    (this, VillageMapRegion.DefaultMapName, VillageMapRegion.DefaultMapDescription);
            }
        }

        private void BindBuildingDoors()
        {
            var doors = mapRoot.GetComponentsInChildren<VillageBuildingDoor>(true);
            Array.Sort(doors, (a, b) => string.CompareOrdinal(a.BuildingId, b.BuildingId));
            int slot = 0;
            foreach (var door in doors)
                if (door.InteriorPrefab != null)
                    AddInterior(door, door.BuildingId, slot++);
            var plots = new List<VillagePlot>(buildPlots.Values);
            plots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            foreach (var plot in plots)
                plotInteriorSlots.Add(plot, slot++);
        }

        internal VillageInteriorMap AddPlotInterior(VillagePlot plot, VillageBuildingDoor door)
        {
            if (door == null || !plotInteriorSlots.TryGetValue(plot, out int slot))
                return null;
            return AddInterior(door, $"plot/{plot.Id}/{door.BuildingId}", slot);
        }

        private VillageInteriorMap AddInterior(VillageBuildingDoor door, string id, int slot)
        {
            var prefab = door.InteriorPrefab;
            if (prefab == null || !prefab.IsConfigured || door.Approach == null || interiorsRoot == null ||
                string.IsNullOrWhiteSpace(door.BuildingId) || interiors.ContainsKey(id))
            {
                Debug.LogError("Set a unique building ID, approach point, interior prefab and interior origin.", door);
                return null;
            }

            var offset = new Vector3(slot % InteriorsPerRow, 0f, slot / InteriorsPerRow * 2) * InteriorSpacing;
            var room = Instantiate(prefab, interiorsRoot.position + offset, Quaternion.identity, interiorsRoot);
            room.Bind(this, door, id);
            ScopeFacilityStocks(room.gameObject, "room/" + id);
            interiors.Add(id, room);
            door.Bind(this, room);
            if (room.GuestRoomPrefab is { IsConfigured: true, Bed: not null } guestPrefab)
            {
                var guest = Instantiate(guestPrefab, room.transform.position + Vector3.forward * InteriorSpacing,
                    Quaternion.identity, interiorsRoot);
                guest.Bind(this, room.GuestRoomDoor != null ? room.GuestRoomDoor : door, id + "/guest", room);
                ScopeFacilityStocks(guest.gameObject, "room/" + id + "/guest");
                room.GuestRoom = guest;
                room.GuestRoomDoor?.Bind(this, guest);
                interiors.Add(guest.Id, guest);
            }
            return room;
        }

        internal bool RemovePlotInterior(VillageInteriorMap room)
        {
            if (room == null)
                return true;
            if (CurrentInterior == room || CurrentInterior?.Lobby == room)
            {
                if (!TryWarpToMap(room.Entrance.Approach.position) && !TryWarpToMap(spawnPoint.position))
                    return false;
                RefreshAfterTravel();
            }
            room.Entrance.Unbind();
            if (room.GuestRoom != null)
            {
                RememberFacilityStocks(room.GuestRoom.gameObject);
                interiors.Remove(room.GuestRoom.Id);
                room.GuestRoom.gameObject.SetActive(false);
                Destroy(room.GuestRoom.gameObject);
            }
            RememberFacilityStocks(room.gameObject);
            interiors.Remove(room.Id);
            room.gameObject.SetActive(false);
            Destroy(room.gameObject);
            return true;
        }

        internal bool UseBuildingDoor(VillageBuildingDoor door) => UseBuildingDoor(worker, door);

        internal bool UseBuildingDoor(HarvestWorker traveler, VillageBuildingDoor door)
        {
            if (traveler.CarriedLogs > 0)
            {
                TimberNotice(traveler, "통나무를 내려놓은 뒤 건물에 들어갈 수 있다.");
                return false;
            }
            if (door == null || !door.CanInteract || !door.IsOpen || !traveler.AcceptsInteractionCommands || !traveler.CanRequestInteraction(door) ||
                traveler.CharacterState.AwaitingIncarnation || !traveler.SharesMap(door.transform.position) ||
                !traveler.InReach(door.Approach.position, 1f) || !CanUseDoorDestination(traveler, door))
                return false;

            var room = door.Interior;
            bool exiting = door.IsExit;
            Vector3 origin = traveler.StandingPosition;
            if (InteriorAt(origin.x, origin.z) != (exiting ? room : room.Lobby))
                return false;
            var arrival = DoorArrival(door, out var destination);
            return traveler.IsLocallyControlled
                ? TravelToInterior(arrival, destination, traveler.DialogueToKeepAt(door))
                : ArriveAtInterior(traveler, arrival, destination);
        }

        internal bool CanEnterGuestRoom(VillageInteractable keeper) => keeper != null &&
            keeper.Role == VillageRole.Innkeeper && CurrentInterior?.GuestRoom != null &&
            CurrentInterior.Contains(keeper.transform.position.x, keeper.transform.position.z);

        internal void EnterGuestRoom(VillageInteractable keeper)
        {
            if (!CanEnterGuestRoom(keeper) || !hud.IsSpeakingWith(keeper) || AwaitingWorldCommand || State.AwaitingIncarnation)
                return;
            var room = CurrentInterior.GuestRoom;
            TravelToInterior(room.Arrival, room);
        }

        private bool TravelToInterior(Transform arrival, VillageInteriorMap destination, ConversationInteraction keepDialogue = null)
        {
            return TryWorldTransition(() =>
            {
                if (!ArriveAtInterior(worker, arrival, destination))
                {
                    hud.ShowToast("반대편에 설 수 있는 곳이 없다.");
                    return;
                }
                RefreshAfterTravel(keepDialogue);
                SaveGame(false);
            });
        }

        private bool ArriveAtInterior(HarvestWorker traveler, Transform arrival, VillageInteriorMap destination)
        {
            if (arrival == null || !TryWarpCharacter(traveler, arrival.position, destination))
                return false;
            traveler.transform.rotation = arrival.rotation;
            return true;
        }

        private VillageInteriorMap GuestRoomForRecovery(HarvestWorker sleeper)
        {
            var current = InteriorAt(sleeper.StandingPosition.x, sleeper.StandingPosition.z);
            if (HasAvailableBed(current))
                return current;
            if (HasAvailableBed(current?.GuestRoom))
                return current.GuestRoom;
            VillageInteriorMap nearest = null;
            float distance = float.PositiveInfinity;
            foreach (var room in interiors.Values)
            {
                var destination = HasAvailableBed(room.GuestRoom) ? room.GuestRoom : HasAvailableBed(room) ? room : null;
                if (destination == null)
                    continue;
                float fromRecoveryPoint = (room.Entrance.Approach.position - restPoint.position).sqrMagnitude;
                if (fromRecoveryPoint < distance)
                {
                    nearest = destination;
                    distance = fromRecoveryPoint;
                }
            }
            return nearest;

            bool HasAvailableBed(VillageInteriorMap room)
            {
                if (room == null)
                    return false;
                foreach (var bed in room.Beds)
                    if (CanUseBed(sleeper, bed))
                        return true;
                return false;
            }
        }

        private VillageInteriorMap InteriorAt(float x, float z)
        {
            if (CurrentInterior != null && CurrentInterior.Contains(x, z))
                return CurrentInterior;
            foreach (var room in interiors.Values)
                if (room.Contains(x, z))
                    return room;
            return null;
        }

        internal bool SharesMap(Vector3 position)
        {
            if (CurrentInterior != null)
                return CurrentInterior.Contains(position.x, position.z);
            bool clouds = rebirthZone?.Contains(position.x, position.z) == true;
            return InRebirthZone ? clouds : !clouds && InteriorAt(position.x, position.z) == null;
        }

        internal bool SharesMap(Vector3 first, Vector3 second)
        {
            if (rebirthZone != null && rebirthZone.Contains(first.x, first.z) != rebirthZone.Contains(second.x, second.z))
                return false;
            return InteriorAt(first.x, first.z) == InteriorAt(second.x, second.z);
        }

        internal bool TryMeasureRoute(HarvestWorker traveler, Vector3 destination, float offset,
            out VillageBuildingDoor firstDoor, out float distance, bool requireSight = true)
        {
            firstDoor = null;
            distance = 0f;
            if (!CanVisitArea(traveler, destination))
                return false;
            Vector3 point = traveler.StandingPosition;
            // A guest room can reach another guest room through their two lobbies and the village.
            for (int crossings = 0; !SharesMap(point, destination); crossings++)
            {
                var door = DoorToward(point, destination);
                if (crossings == 4 || door == null || !door.CanInteract || !CanUseDoorDestination(traveler, door))
                    return false;
                Vector3 approach = door.Approach.position;
                if (!traveler.TryMeasurePathFrom(point, SurfacePosition(approach.x, approach.z), 0f,
                    requireSight: false, out float leg))
                    return false;
                var arrival = DoorArrival(door, out var room);
                if (arrival == null || !TrySampleArrival(arrival.position, room, toClouds: false, out point))
                    return false;
                firstDoor ??= door;
                distance += leg;
            }
            if (!traveler.TryMeasurePathFrom(point, destination, offset, requireSight, out float lastLeg))
                return false;
            distance += lastLeg;
            return true;
        }

        internal bool CanVisitArea(HarvestWorker traveler, Vector3 position) =>
            CanEnterInterior(traveler, InteriorAt(position.x, position.z));

        internal bool CanUseDoorDestination(HarvestWorker traveler, VillageBuildingDoor door) =>
            door != null && door.Interior is { } room && CanEnterInterior(traveler, door.IsExit ? room.Lobby : room);

        private static bool CanEnterInterior(HarvestWorker traveler, VillageInteriorMap room) =>
            room == null || traveler.IsLocallyControlled || traveler.HasPlayerOwner ||
            room.AllowsNpc(traveler.GetComponent<VillageInteractable>()?.Definition);

        internal VillageBuildingDoor DoorToward(Vector3 origin, Vector3 destination, bool requireOpen = true)
        {
            var from = InteriorAt(origin.x, origin.z);
            var to = InteriorAt(destination.x, destination.z);
            var door = from != null
                ? to != null && to.Lobby == from ? to.Entrance : from.Exit
                : to?.Lobby?.Entrance ?? to?.Entrance;
            return door != null && (!requireOpen || door.IsOpen) && door.Approach != null ? door : null;
        }

        private static Transform DoorArrival(VillageBuildingDoor door, out VillageInteriorMap destination)
        {
            var room = door.Interior;
            destination = door.IsExit ? room.Lobby : room;
            if (!door.IsExit)
                return room.Arrival;
            return destination != null ? destination.GuestRoomDoor?.Approach ?? destination.Arrival : room.Entrance.Approach;
        }

        private bool TryWarpToMap(Vector3 destination, VillageInteriorMap room = null, bool toClouds = false) =>
            TryWarpCharacter(worker, destination, room, toClouds);

        private bool TryWarpCharacter(HarvestWorker character, Vector3 destination, VillageInteriorMap room = null, bool toClouds = false)
        {
            if (!CanEnterInterior(character, room) || !TrySampleArrival(destination, room, toClouds, out var point) || !character.WarpTo(point))
                return false;
            if (character == worker)
            {
                if (CurrentInterior != room || InRebirthZone != toClouds)
                {
                    effects?.Clear();
                    targeting?.InvalidatePicking();
                }
                CurrentInterior = room;
                InRebirthZone = toClouds;
                lighting?.SetAreaBackground(room != null, toClouds);
                lighting?.SetDate(State.Day, State.Minute);
            }
            return true;
        }

        private bool TrySampleArrival(Vector3 destination, VillageInteriorMap room, bool toClouds, out Vector3 point)
        {
            point = default;
            Vector3 surface = SurfacePosition(destination.x, destination.z);
            if (!NavMesh.SamplePosition(surface, out var landing, 2f, NavMesh.AllAreas))
                return false;
            point = landing.position;
            return toClouds == (rebirthZone?.Contains(point.x, point.z) == true) && InteriorAt(point.x, point.z) == room;
        }

        private bool TryRestoreInterior(InteriorPositionSave save, out VillageInteriorMap room, out Vector3 position)
        {
            room = null;
            position = default;
            if (string.IsNullOrEmpty(save.id) || !interiors.TryGetValue(save.id, out var candidate))
                return false;
            Vector3 point = candidate.RestorePosition(save);
            if (!candidate.Contains(point.x, point.z))
            {
                if (candidate.Lobby == null || !float.IsFinite(point.x) || !float.IsFinite(point.z))
                    return false;
                point = candidate.Arrival.position;
            }
            room = candidate;
            position = point;
            return true;
        }

        private Vector3 ExteriorPosition(VillageInteriorMap room) =>
            (room?.Lobby ?? room)?.Entrance?.Approach.position ?? spawnPoint.position;
    }
}
