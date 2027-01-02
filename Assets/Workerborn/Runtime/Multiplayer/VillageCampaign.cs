using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Workerborn.EditModeTests")]
[assembly: InternalsVisibleTo("Workerborn.PlayModeTests")]

namespace Workerborn
{
    internal enum WorkerRestPose { None, Collapse, LieDown, Wake }
    public enum SessionKind { SteamFriends = 1, Dedicated = 2 }
    internal enum WorkerMotion { Idle, Run, Work, Walk, GroundSit, SeatSit }
    internal enum WorkerGesture { None, Jump, GatherSuccess, GatherFailure, TimberToss, Eat }

    public enum CampaignAction
    {
        AcceptFoundation, DeliverTimber, SelectFarmSite, DonateGold, DonateItems,
        Rebirth, VoteForEra, AnnounceEra, ParticipateInEra, CancelAnnouncement,
        RecordLegend, ProveLegend, SetCharacterLimit, BuildFacility, Incarnate, DepartIncarnation, CancelIncarnationDeparture,
        AcceptCampWork, ObserveCampShortage, MakeWish, ReceiveEraGoal, ContributeEraGoal, ProposeEraGoal, ClaimHomeBed, LearnIgnition, BeginIgnition, CompleteIgnition, FuelFire, SetCookingPot, ServeSupper, WakeAtHearth, Cook, TransferContents, ReclaimFire, DeferSupper, HelpCamp, CommissionWorks, ReportCampFire
    }

    [Serializable]
    public sealed class SessionAvatar
    {
        public string id;
        public string name;
        public string mapId;
        public int era;
        public string mountId, parkedMountId;
        public string carrierId, carryOffer;
        [NonSerialized] internal DateTime offerEnds;
        public string foodItem;
        public CharacterLook look;
        public EquipmentEntrySave[] equipment = Array.Empty<EquipmentEntrySave>();
        public CharacterGaze gaze;
        public CharacterEmote emote;
        public float x, y, z, yaw, jumpOffset, gestureProgress;
        public float timberProgress;
        // Presentation only. A pose never starts a harvest or awards a yield.
        public WorkshopPose workshop;
        public string workTarget;
        public float workPhase;
        public bool hasCast;
        public float castX, castY, castZ;
        public float standingTurnAngle, standingTurnProgress;
        public float overeating;
        public bool hasSeat;
        public float seatX, seatY, seatZ, seatLift;
        public int motion, gesture;
        public int timberSwing;
        public int punchVariant;
        public int luckyStep;
        public string luckyTarget;
        public float luckyPhase, luckySeconds;
        public int restPose;
        public float restProgress;

    }

    [Serializable]
    public sealed class CampaignProfile
    {
        public string identity;
        public string id;
        public string name;
        public string portableId;
        public long createdUtc, lastConnectedUtc, lastDisconnectedUtc;
        public bool banned;
        public bool canManage;
        public VillageSave character;
        // Retain the original records on disk without putting missing definitions
        // in the live loadout or trusting a client to submit unknown items.
        public EquipmentEntrySave[] unavailableEquipment = Array.Empty<EquipmentEntrySave>();
        public int enteredEra;
        public bool optedIn;
        internal long NextHarvestPickupAt { get; set; }
        internal bool FirstWorldArrival { get; set; }

        internal void ClearEraItems()
        {
            character.ClearEraItems();
            unavailableEquipment = Array.Empty<EquipmentEntrySave>();
            if (character.characters != null)
                foreach (var npc in character.characters) npc?.ClearEraItems();
        }

        internal void ResolveStoredEquipment()
        {
            var worn = character.equipment;
            if (worn == null || !Array.Exists(worn, e => e != null && !ItemCatalog.Contains(e.itemId))) return;
            var slots = new HashSet<EquipmentSlot>();
            var available = new List<EquipmentEntrySave>();
            var unavailable = new List<EquipmentEntrySave>(unavailableEquipment ?? Array.Empty<EquipmentEntrySave>());
            foreach (var entry in worn)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.itemId) || !VillageState.ValidEquipmentSlot(entry.slot) ||
                    !slots.Add(entry.slot) || character.awaitingIncarnation)
                    throw new ArgumentException($"Invalid equipped item '{entry?.itemId}' in slot {entry?.slot}.");
                if (ItemCatalog.Contains(entry.itemId)) available.Add(entry);
                else unavailable.Add(entry);
            }
            character.equipment = available.ToArray();
            unavailableEquipment = unavailable.ToArray();
        }

        internal CampaignProfile ForStorage()
        {
            if (!character.EditingAppearance)
                return this;
            var copy = (CampaignProfile)MemberwiseClone();
            copy.character = character.ForStorage();
            return copy;
        }
    }

    [Serializable]
    public sealed class CampaignRecord
    {
        internal const int CurrentSchema = 1;
        internal const long MaxBytes = 128L * 1024 * 1024;
        public int schema;
        public string worldId;
        public bool firstArrivalRecorded;
        public string firstArrivalCharacter;
        public VillageWorldRecord world;
        public CampaignProfile[] profiles = Array.Empty<CampaignProfile>();
        public GroundDropSave[] groundDrops = Array.Empty<GroundDropSave>();
        public WoodlandSave woodland;
        public HarvestSiteSave[] harvestSites;
        public MountSave[] mounts;
        public double deadline;

        internal static bool HasCurrentHeader(int schema, string worldId, VillageWorldRecord world) =>
            schema == CurrentSchema && Guid.TryParseExact(worldId, "N", out _) && world != null &&
            world.clockVersion == VillageCalendar.ClockVersion && world.era >= 1;
    }

    [Serializable]
    public sealed class CampaignStatus
    {
        public int connected;
        public int votes;
        public bool voted;
        public bool optedIn;
        public bool canAnnounce;
        public double deadline;
        public int characterLimit;
        public int createdCharacters;
        public int requirementCharacters;
    }

    internal sealed partial class VillageCampaign
    {
        private readonly VillageRules rules;
        private readonly IReadOnlyDictionary<string, string> sites;
        private readonly Dictionary<string, CampaignProfile> profiles = new Dictionary<string, CampaignProfile>();
        private readonly HashSet<string> connected = new HashSet<string>();
        private readonly HashSet<string> votes = new HashSet<string>();
        private readonly Dictionary<string, SessionAvatar> avatars = new Dictionary<string, SessionAvatar>();
        private bool firstArrivalRecorded;
        private string firstArrivalCharacter;
        // Evaluate authored conditions against validated, connected characters.
        // A checkpoint cannot request a pause directly.
        internal WorldClockPauses ClockPauses { get; } = new();
        private readonly Dictionary<string, VillageState> clockParticipants = new();
        private double deadline;
        private readonly float spawnX, spawnZ;
        private Func<float, float, bool> isCloudPosition;
        private SessionAvatar cloudSpawn;
        public string WorldId { get; }
        public VillageWorldRecord World { get; private set; }
        public int CharacterLimit => World.characterLimit == 0 ? WorldCapacity.MaxCharacters : World.characterLimit;
        public int CreatedCharacters => profiles.Count;
        public bool HasFreeCharacterSlot => CreatedCharacters < CharacterLimit;
        public IEnumerable<CampaignProfile> Profiles => profiles.Values;

        internal void ConfigureCloudArea(Func<float, float, bool> contains, SessionAvatar spawn)
        {
            isCloudPosition = contains;
            cloudSpawn = spawn;
        }

        public VillageCampaign(VillageRules rules, IReadOnlyDictionary<string, string> sites,
            float spawnX, float spawnZ, CampaignRecord saved = null, int initialCharacterLimit = 0)
        {
            if (initialCharacterLimit != 0 && !WorldCapacity.IsValid(initialCharacterLimit))
                throw new ArgumentOutOfRangeException(nameof(initialCharacterLimit));
            this.rules = rules;
            ClockPauses.PauseWhile(AnyParticipantRequestsPause);
            this.sites = sites;
            this.spawnX = spawnX;
            this.spawnZ = spawnZ;
            if (saved != null && !CampaignRecord.HasCurrentHeader(saved.schema, saved.worldId, saved.world))
                throw new ArgumentException("Unsupported campaign save format.");
            if (saved != null) GoldMigration.Upgrade(saved);
            WorldId = saved?.worldId ?? Guid.NewGuid().ToString("N");
            firstArrivalRecorded = saved?.firstArrivalRecorded == true || saved?.profiles is { Length: > 0 };
            firstArrivalCharacter = saved?.firstArrivalCharacter;
            World = saved?.world ?? new VillageState(rules).ExportWorld();
            RestoreHarvestSites(saved);
            deadline = saved?.deadline ?? 0;
            storedWoodland = saved?.woodland;
            savedMounts = saved?.mounts;
            if (saved == null)
            {
                World.characterLimit = initialCharacterLimit;
                World.requirementCharacters = Math.Max(1, initialCharacterLimit);
            }
            else
            {
                if (saved.profiles == null || saved.profiles.Length > CharacterLimit ||
                    double.IsNaN(deadline) || double.IsInfinity(deadline) || deadline < 0)
                    throw new ArgumentException("Invalid campaign save.");
                if (!string.IsNullOrEmpty(rules.MapId) && World.mapId != rules.MapId)
                    throw new ArgumentException("The world belongs to a different map.");
                var sample = new VillageState(rules).Export();
                sample.lifeStartedAt = World.Clock;
                sample.nutritionAt = World.Clock;
                sample.thermalAt = World.Clock;
                ApplyWorld(sample);
                World = VillageState.Restore(sample, rules).ExportWorld();
                foreach (var profile in saved.profiles)
                {
                    if (profile == null || string.IsNullOrEmpty(profile.identity) || string.IsNullOrEmpty(profile.id) ||
                        profile.character == null || profile.character.schema != VillageState.CurrentSaveSchema ||
                        profile.character.clockVersion != VillageCalendar.ClockVersion || profile.character.mapId != World.mapId ||
                        profiles.ContainsKey(profile.identity))
                        throw new ArgumentException("Invalid campaign profile.");
                    if (profile.character.era < World.era)
                    {
                        profile.character.ClearAbandonedResources();
                        profile.ClearEraItems();
                    }
                    // No editor is connected when a saved campaign opens.
                    profile.character.DiscardAppearanceEdit();
                    profile.ResolveStoredEquipment();
                    AlignSavedNutrition(profile.character);
                    ApplyWorld(profile.character);
                    if (VillageState.Restore(profile.character, rules).CampClearingFound)
                        World.campClearingFound = true;
                    profiles.Add(profile.identity, profile);
                }
                RestoreGroundDrops(saved.groundDrops);
                ReleasePost(null);
            }
        }

        public bool Connect(string identity, string name, out CampaignProfile profile, CharacterLook look = default, string portableId = null)
        {
            profile = null;
            if (connected.Count >= WorldCapacity.MaxConnections || connected.Contains(identity) || IsBanned(identity, portableId))
                return false;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!profiles.TryGetValue(identity, out profile))
            {
                if (!HasFreeCharacterSlot)
                    return false;
                var state = VillageState.CreatePlayer(rules, look);
                state.BeginInWorld(World);
                // The first snapshot is already on the road. A later arrival
                // joins the actual world stage without starting another walk.
                if (!firstArrivalRecorded)
                    state.BeginFirstWalk();
                profile = new CampaignProfile
                {
                    identity = identity,
                    id = Guid.NewGuid().ToString("N"),
                    name = name,
                    createdUtc = now,
                    character = state.Export(),
                    enteredEra = World.era,
                    FirstWorldArrival = !firstArrivalRecorded
                };
                SpawnAtStart(profile);
                profiles.Add(identity, profile);
                if (profile.FirstWorldArrival)
                    firstArrivalCharacter = profile.id;
                firstArrivalRecorded = true;
            }
            else
                profile.FirstWorldArrival = profile.id == firstArrivalCharacter && rules.FirstWalkId != null &&
                    profile.character.questWalks?.Any(walk => walk.questId == rules.FirstWalkId) == true;
            if (profile.enteredEra != World.era)
                SpawnAtStart(profile);
            profile.character.DiscardAppearanceEdit();
            profile.name = name;
            profile.lastConnectedUtc = now;
            if (string.IsNullOrEmpty(profile.portableId))
                profile.portableId = portableId;
            ApplyWorld(profile.character);
            bool assignHome = rules.HomeBeds.Count > 0 && !profile.character.awaitingIncarnation;
            if (assignHome || rules.ClockPauseConditions.Count != 0 || rules.WorldProgress.Length != 0)
            {
                var resident = VillageState.Restore(profile.character, rules);
                if (resident.ApplyWorldEntryRewards())
                    SaveCharacter(profile, resident, teleport: false);
                if (assignHome && resident.AssignAutomaticHomeBed(profile.id, profile.name))
                {
                    World.homeBedClaims = resident.ExportWorld().homeBedClaims;
                    ApplyWorld(profile.character);
                }
                if (rules.ClockPauseConditions.Count != 0)
                    clockParticipants[identity] = resident;
            }
            connected.Add(identity);
            var avatar = new SessionAvatar { id = profile.id, name = name, look = look.Validated() };
            SetAvatarStart(profile.character, avatar);
            avatars.Add(identity, avatar);
            return true;
        }

        public void StoreSolo(string identity, VillageWorldRecord world, VillageSave save)
        {
            var profile = profiles[identity];
            if (world.era != World.era || save.life != profile.character.life)
            {
                ClearAbandonedWorldResources(changingEra: world.era != World.era);
                save.ClearAbandonedResources();
            }
            World = world;
            // Solo crops live in the solo world save, not an online lease.
            harvestSites.Clear();
            storedWoodland = save.woodland ?? storedWoodland;
            savedMounts = save.mounts ?? savedMounts;
            profile.enteredEra = world.era;
            if (!save.awaitingIncarnation)
            {
                foreach (var drop in SharedGroundDrops.Where(drop => drop.IsVisibleTo(profile.id)).ToArray())
                    groundDrops.Remove(drop.id);
                LoadSoloGroundDrops(save);
            }
            profile.character = save;
            if (clockParticipants.ContainsKey(identity))
                clockParticipants[identity] = VillageState.Restore(save, rules);
            RecordArrival(profile);
        }

        // The initial authority save precedes scene binding. Only a checkpoint
        // from the bound client consumes the pending first presentation.
        private void RecordArrival(CampaignProfile profile)
        {
            if (profile.id == firstArrivalCharacter)
                firstArrivalCharacter = null;
        }

        private bool AnyParticipantRequestsPause()
        {
            foreach (var state in clockParticipants.Values)
                if (state.RequestsClockPause)
                    return true;
            return false;
        }

        // Keep both the next action's source record and the live quest
        // conditions on the same shared stage when another player advances it.
        private void SyncConnectedWorld()
        {
            foreach (var identity in connected)
            {
                ApplyWorld(profiles[identity].character);
                if (clockParticipants.TryGetValue(identity, out var participant))
                    participant.ApplyWorld(World);
            }
        }

        private void ReleasePost(string player)
        {
            if (World.campProjects?.settlement?.market == null) return;
            var town = World.campProjects.settlement.Copy();
            bool left = town.market.Release(player);
            if (!town.supply.Release(player) && !left) return;
            var next = World.campProjects.Next();
            next.settlement = town;
            World.campProjects = next;
        }

        public void Disconnect(string identity)
        {
            ignitionAttempts.Remove(identity);
            clockParticipants.Remove(identity);
            harvestSites.Release(identity);
            if (avatars.TryGetValue(identity, out var avatar))
            {
                ClearCarry(avatar);
                EndConversationsFor(avatar.id);
            }
            if (connected.Remove(identity) && profiles.TryGetValue(identity, out var profile))
            {
                profile.character.DiscardAppearanceEdit();
                DropCarriedTimber(profile);
                ReleaseMount(profile.id);
                ReleasePost(profile.id);
                profile.lastDisconnectedUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
            votes.Remove(identity);
            avatars.Remove(identity);
        }

        public bool HasIdentity(string identity) => profiles.ContainsKey(identity);
        public bool MatchesPortableCharacter(string identity, string portableId) =>
            profiles.TryGetValue(identity, out var profile) && (string.IsNullOrEmpty(profile.portableId) ||
                string.Equals(profile.portableId, portableId, StringComparison.OrdinalIgnoreCase));
        public bool HasPortableCharacter(string portableId) =>
            !string.IsNullOrEmpty(portableId) && profiles.Values.Any(profile =>
                string.Equals(profile.portableId, portableId, StringComparison.OrdinalIgnoreCase));
        public bool IsConnected(string identity) => connected.Contains(identity);
        public bool IsOperator(string identity) => identity != null && connected.Contains(identity) &&
            profiles.TryGetValue(identity, out var profile) && profile.canManage && !profile.banned;
        public int ConnectedCount => connected.Count;
        public bool IsBanned(string identity, string portableId) =>
            profiles.TryGetValue(identity, out var profile) && profile.banned ||
            !string.IsNullOrEmpty(portableId) && profiles.Values.Any(other =>
                other.banned && string.Equals(other.portableId, portableId, StringComparison.OrdinalIgnoreCase));
        public CampaignProfile Profile(string identity) => profiles[identity];
        public SessionAvatar[] Avatars() => avatars
            .Where(pair => !profiles[pair.Key].character.HasDepartedForIncarnation)
            .Select(pair =>
            {
                var character = profiles[pair.Key].character;
                RefreshPassenger(pair.Value);
                // Cosmetic inventory presentation is sourced from the
                // authoritative character, never from a client movement pose.
                pair.Value.equipment = character.awaitingIncarnation
                    ? Array.Empty<EquipmentEntrySave>()
                    : (character.equipment ?? Array.Empty<EquipmentEntrySave>());
                return pair.Value;
            }).ToArray();
        public bool CanAdvance => rules.Story != null
            ? StoryReadyForEra()
            : World.foundationStage == (int)FarmFoundationStage.ReadyToRebirth || World.expansionReady;

        public bool TrySetBan(string id, bool banned, Func<bool> save, out string identity)
        {
            identity = null;
            var profile = FindCharacter(id);
            if (profile == null)
                return false;
            bool wasBanned = profile.banned;
            long previousDisconnect = profile.lastDisconnectedUtc;
            profile.banned = banned;
            if (banned && IsConnected(profile.identity))
                profile.lastDisconnectedUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!save())
            {
                profile.banned = wasBanned;
                profile.lastDisconnectedUtc = previousDisconnect;
                return false;
            }
            identity = profile.identity;
            if (banned)
                Disconnect(identity);
            return true;
        }

        public bool TryDeleteCharacter(string id, Func<bool> save, out string identity)
        {
            identity = null;
            var profile = FindCharacter(id);
            if (profile == null)
                return false;
            profiles.Remove(profile.identity);
            if (!save())
            {
                profiles.Add(profile.identity, profile);
                return false;
            }
            identity = profile.identity;
            Disconnect(identity);
            return true;
        }

        internal void DiscardUnstoredCharacter(CampaignProfile profile)
        {
            if (TryDeleteCharacter(profile.id, () => true, out _) && profile.FirstWorldArrival && profiles.Count == 0)
            {
                firstArrivalRecorded = false;
                firstArrivalCharacter = null;
            }
        }

        public bool TrySetOperator(CampaignProfile profile, bool enabled, Func<bool> save)
        {
            bool previous = profile.canManage;
            if (previous == enabled)
                return true;
            profile.canManage = enabled;
            if (save())
                return true;
            profile.canManage = previous;
            return false;
        }

        public CampaignProfile FindCharacter(string id) =>
            profiles.Values.FirstOrDefault(profile => string.Equals(profile.id, id, StringComparison.OrdinalIgnoreCase));

        public bool TrySetCharacterLimit(int limit, out string message)
        {
            if (!WorldCapacity.IsValid(limit))
            {
                message = $"캐릭터 정원은 1명부터 {WorldCapacity.MaxCharacters}명까지 설정할 수 있습니다.";
                return false;
            }
            if (limit < CreatedCharacters)
            {
                message = $"이미 생성된 캐릭터 {CreatedCharacters}명보다 정원을 줄일 수 없습니다.";
                return false;
            }

            // Slots open immediately. Raising the requirements waits for the next era.
            World.characterLimit = limit;
            World.requirementCharacters = Math.Min(World.requirementCharacters, limit);
            SyncConnectedWorld();
            message = $"월드 캐릭터 정원을 {limit}명으로 설정했습니다.";
            return true;
        }

        public CampaignStatus Status(string identity, bool canAnnounce) => new CampaignStatus
        {
            connected = connected.Count,
            votes = votes.Count,
            voted = votes.Contains(identity),
            optedIn = profiles[identity].optedIn,
            canAnnounce = canAnnounce,
            deadline = deadline,
            characterLimit = CharacterLimit,
            createdCharacters = CreatedCharacters,
            requirementCharacters = World.requirementCharacters
        };

        public bool Checkpoint(string identity, VillageSave save) => TryCheckpoint(identity, save, out _);

        private bool TryCheckpoint(string identity, VillageSave save, out VillageState state)
        {
            state = null;
            var profile = profiles[identity];
            if (save == null || save.goldUnit != GoldMigration.Unit || save.schema != VillageState.CurrentSaveSchema || save.clockVersion != VillageCalendar.ClockVersion ||
                save.era != World.era || save.life != profile.character.life ||
                (!string.IsNullOrEmpty(rules.MapId) && save.mapId != rules.MapId) ||
                save.awaitingIncarnation != profile.character.awaitingIncarnation ||
                double.IsNaN(save.lifeStartedAt) || Math.Abs(save.lifeStartedAt - profile.character.lifeStartedAt) > .001 ||
                !FiniteCoordinate(save.playerX) || !FiniteCoordinate(save.playerZ) || isCloudPosition?.Invoke(save.playerX, save.playerZ) == true)
                return false;
            // Only the initial profile can carry a first-entry walk.
            if (rules.FirstWalkId != null && save.questWalks?.Any(w => w.questId == rules.FirstWalkId) == true &&
                profile.character.questWalks?.Any(w => w.questId == rules.FirstWalkId) != true)
                return false;
            save.lifeStartedAt = profile.character.lifeStartedAt;
            save.hasLifeLook = profile.character.hasLifeLook;
            save.lifeLook = profile.character.lifeLook;
            save.appearanceChange = profile.character.appearanceChange;
            save.incarnationDeparture = profile.character.incarnationDeparture;
            // A delayed position/inventory checkpoint must not erase a conversation
            // the server just recorded or copy someone else's book into this one.
            save.neighbours = profile.character.neighbours;
            ApplyWorld(save);
            try
            {
                state = VillageState.Restore(save, rules);
                if (state.CampClearingFound && !World.campClearingFound)
                {
                    World.campClearingFound = save.campClearingFound = true;
                    World.journal = save.journal = state.CaptureJournal();
                    SyncConnectedWorld();
                }
                profile.character = save;
                if (clockParticipants.ContainsKey(identity))
                    clockParticipants[identity] = state;
                RecordArrival(profile);
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        public void Move(string identity, SessionAvatar pose)
        {
            if (pose == null || !FiniteCoordinate(pose.x) || !FiniteCoordinate(pose.y) ||
                !FiniteCoordinate(pose.z) || !FiniteCoordinate(pose.yaw) || pose.motion < 0 || pose.motion > (int)WorkerMotion.SeatSit)
                return;
            if (!string.IsNullOrEmpty(rules.MapId) && (pose.mapId != rules.MapId || pose.era != World.era))
                return;
            var character = profiles[identity].character;
            // Keep-look departures cannot move. Appearance editors remain
            // absent from Avatars(), but retain movement on the cloud map.
            if (character.incarnationDeparture == IncarnationDeparture.KeepAppearance)
                return;
            if (isCloudPosition != null && isCloudPosition(pose.x, pose.z) != character.awaitingIncarnation)
                return;
            var target = avatars[identity];
            if (!string.IsNullOrEmpty(target.carrierId)) return;
            target.x = pose.x;
            target.y = pose.y;
            target.z = pose.z;
            target.yaw = pose.yaw;
            target.motion = pose.motion;
            target.gaze = character.health > 0 ? pose.gaze.Validated() : default;
            float dx = pose.seatX - pose.x, dy = pose.seatY - pose.y, dz = pose.seatZ - pose.z;
            bool holdsSeat = pose.motion == (int)WorkerMotion.SeatSit || pose.motion == (int)WorkerMotion.Idle && target.hasSeat;
            target.hasSeat = holdsSeat && pose.hasSeat &&
                FiniteCoordinate(pose.seatX) && FiniteCoordinate(pose.seatY) && FiniteCoordinate(pose.seatZ) &&
                dx * dx + dz * dz <= 1f && Math.Abs(dy) <= 1.25f;
            target.seatX = target.hasSeat ? pose.seatX : pose.x;
            target.seatY = target.hasSeat ? pose.seatY : pose.y;
            target.seatZ = target.hasSeat ? pose.seatZ : pose.z;
            target.seatLift = target.hasSeat && float.IsFinite(pose.seatLift) ? Math.Clamp(pose.seatLift, -.12f, .65f) : 0f;
            target.jumpOffset = float.IsNaN(pose.jumpOffset) ? 0f : Math.Max(0f, Math.Min(.6f, pose.jumpOffset));
            target.gesture = pose.gesture >= (int)WorkerGesture.None && pose.gesture <= (int)WorkerGesture.Eat
                ? pose.gesture : (int)WorkerGesture.None;
            target.foodItem = null;
            if (target.gesture == (int)WorkerGesture.Eat)
            {
                var motion = (WorkerMotion)pose.motion;
                if (!character.awaitingIncarnation && character.health > 0 &&
                    motion is WorkerMotion.Idle or WorkerMotion.GroundSit or WorkerMotion.SeatSit &&
                    ItemCatalog.Contains(pose.foodItem) && (ItemCatalog.Get(pose.foodItem).IsFood ||
                        ItemCatalog.Get(pose.foodItem) is { CapacityMl: > 0, Cookware: false }))
                    target.foodItem = pose.foodItem;
                else
                    target.gesture = (int)WorkerGesture.None;
            }
            target.gestureProgress = target.gesture == (int)WorkerGesture.None || !float.IsFinite(pose.gestureProgress)
                ? 0f : Math.Clamp(pose.gestureProgress, 0f, 1f);
            target.timberSwing = pose.motion == (int)WorkerMotion.Work && pose.timberSwing is >= 0 and <= (int)TimberSwing.Strike
                ? pose.timberSwing : 0;
            target.punchVariant = target.timberSwing == (int)TimberSwing.Strike ? Math.Max(0, pose.punchVariant) : 0;
            target.timberProgress = float.IsFinite(pose.timberProgress) ? Math.Clamp(pose.timberProgress, 0f, 1f) : 0f;
            target.luckyStep = Math.Max(0, pose.luckyStep);
            target.luckyTarget = target.motion == (int)WorkerMotion.Work && !string.IsNullOrEmpty(pose.luckyTarget) &&
                pose.luckyTarget.Length <= 512 ? pose.luckyTarget : null;
            target.luckyPhase = float.IsFinite(pose.luckyPhase) ? Math.Clamp(pose.luckyPhase, 0f, 1f) : 0f;
            target.luckySeconds = float.IsFinite(pose.luckySeconds) ? Math.Clamp(pose.luckySeconds, .08f, .4f) : .15f;
            target.workshop = character.health > 0 && !character.awaitingIncarnation &&
                pose.workshop?.Near(World.campProjects?.settlement, rules.CampJoinPoint ?? (155f,-216f),
                    new FirePoint(pose.x,pose.z)) == true ? pose.workshop : null;
            target.workTarget = target.motion == (int)WorkerMotion.Work && target.luckyTarget == null &&
                pose.workTarget is { Length: > 0 and <= 512 } ? pose.workTarget : null;
            target.workPhase = target.workTarget != null && float.IsFinite(pose.workPhase) ? Math.Clamp(pose.workPhase, 0f, 1f) : 0f;
            target.hasCast = pose.hasCast && target.timberSwing == 0 && (target.workTarget != null || target.luckyTarget != null)
                && FiniteCoordinate(pose.castX) && FiniteCoordinate(pose.castY) && FiniteCoordinate(pose.castZ);
            target.castX = target.hasCast ? pose.castX : 0;
            target.castY = target.hasCast ? pose.castY : 0;
            target.castZ = target.hasCast ? pose.castZ : 0;
            target.overeating = !character.awaitingIncarnation && float.IsFinite(pose.overeating)
                ? Math.Clamp(pose.overeating, 0f, 1f) : 0f;
            target.restPose = !character.awaitingIncarnation && pose.restPose is >= 0 and <= (int)WorkerRestPose.Wake
                ? pose.restPose : 0;
            target.restProgress = float.IsFinite(pose.restProgress) ? Math.Clamp(pose.restProgress, 0f, 1f) : 0f;
            MoveMount(target.id, pose);
            bool turning = character.health > 0 && target.motion == (int)WorkerMotion.Idle && !target.hasSeat &&
                target.gesture == (int)WorkerGesture.None && target.restPose == (int)WorkerRestPose.None && RiddenMount(target.id) == null &&
                float.IsFinite(pose.standingTurnAngle) && float.IsFinite(pose.standingTurnProgress);
            target.standingTurnAngle = turning ? Math.Clamp(pose.standingTurnAngle, -90f, 90f) : 0f;
            target.standingTurnProgress = target.standingTurnAngle != 0f ? Math.Clamp(pose.standingTurnProgress, 0f, 1f) : 0f;
            target.emote = pose.emote.id > 0 && character.health > 0 && target.motion != (int)WorkerMotion.Work &&
                target.gesture == (int)WorkerGesture.None && target.restPose == (int)WorkerRestPose.None &&
                RiddenMount(target.id) == null ? pose.emote.Validated() : default;
        }

        private static bool FiniteCoordinate(float value) => !float.IsNaN(value) && Math.Abs(value) <= 10000f;

        public bool Perform(string identity, CampaignAction action, string argument, int value, bool operatorRights, out string message, CharacterLook? incarnationLook = null, IgnitionCommand ignition = null, KitchenCommand kitchen = null, VesselCommand vessel = null)
        {
            message = null;
            var profile = profiles[identity];
            if (action == CampaignAction.VoteForEra || action == CampaignAction.AnnounceEra ||
                action == CampaignAction.ParticipateInEra || action == CampaignAction.CancelAnnouncement)
            {
                if (!CanAdvance)
                {
                    message = "시대 퀘스트를 완료해야 합니다.";
                    return false;
                }
                if (action == CampaignAction.VoteForEra)
                {
                    if (value != 0) votes.Add(identity);
                    else votes.Remove(identity);
                }
                else if (action == CampaignAction.ParticipateInEra && deadline > 0)
                    profile.optedIn = value != 0;
                else if (operatorRights)
                    return Announce(action, value, out message);
                else
                {
                    message = action == CampaignAction.ParticipateInEra
                        ? "예고된 시대 전환이 없습니다."
                        : "시대 전환 예고는 호스트가 관리합니다.";
                    return false;
                }
                return true;
            }

            ApplyWorld(profile.character);
            var state = VillageState.Restore(profile.character, rules);
            state.MarketPosition = MarketPosition;
            if (state.AwaitingIncarnation && action is not (CampaignAction.Incarnate or CampaignAction.DepartIncarnation or CampaignAction.CancelIncarnationDeparture or CampaignAction.ReceiveEraGoal))
            {
                message = "운명의 인도자에게서 환생을 마쳐야 한다.";
                return false;
            }
            if (action == CampaignAction.Incarnate && !state.HasDepartedForIncarnation)
            {
                message = "먼저 새 생으로 떠나야 한다.";
                return false;
            }
            bool success = action switch
            {
                CampaignAction.AcceptFoundation => state.TryAcceptFoundation(),
                CampaignAction.DeliverTimber => state.TryDeliverTimber(),
                CampaignAction.SelectFarmSite => argument != null && sites.TryGetValue(argument, out string site) && state.TryChooseFarmSite(argument, site),
                CampaignAction.DonateGold => state.TryDonateGold(),
                CampaignAction.DonateItems => state.TryDonatePotatoes(),
                CampaignAction.Rebirth => state.TryRebirth(),
                CampaignAction.DepartIncarnation => state.TryDepartIncarnation((IncarnationDeparture)value),
                CampaignAction.CancelIncarnationDeparture => state.TryCancelIncarnationDeparture(),
                CampaignAction.Incarnate => incarnationLook.HasValue
                    ? state.TryIncarnate(incarnationLook.Value) : state.TryIncarnate(value),
                CampaignAction.RecordLegend => state.TryRecordLegend(profile.id, profile.name),
                CampaignAction.ProveLegend => state.TryProveLegend(profile.id),
                CampaignAction.BuildFacility => state.TryInstallFacility(argument, value),
                CampaignAction.AcceptCampWork => state.TryAcceptCampWork(argument),
                CampaignAction.LearnIgnition => state.TryLearnIgnition(argument),
                CampaignAction.FuelFire => ignition != null && string.IsNullOrEmpty(profile.character.interior.id) &&
                    state.TryFeedFire(ignition.target, FireActor(profile), value),
                CampaignAction.TransferContents => vessel != null &&
                    (vessel.target != 0 || string.IsNullOrEmpty(profile.character.interior.id)) && state.TryTransfer(vessel, FireActor(profile)),
                CampaignAction.Cook => string.IsNullOrEmpty(profile.character.interior.id) && state.TryCook(kitchen, FireActor(profile)),
                CampaignAction.HelpCamp => string.IsNullOrEmpty(profile.character.interior.id) &&
                    state.TryCampAction(argument, value, FireActor(profile), profile.id, profile.name, operatorRights),
                CampaignAction.SetCookingPot => state.TrySetCookingPot(),
                CampaignAction.ReclaimFire => state.TryReclaimFire(argument),
                CampaignAction.DeferSupper => DeferSupper(state, identity, argument),
                CampaignAction.ReportCampFire => state.TryReportCampFire(argument),
                CampaignAction.ServeSupper => state.TryServeSupper(argument),
                CampaignAction.WakeAtHearth => string.IsNullOrEmpty(profile.character.interior.id) && state.TryWakeAtHearth(FireActor(profile)),
                CampaignAction.BeginIgnition => StartFanning(profile, state, ignition),
                CampaignAction.CompleteIgnition => FinishFanning(profile, state, ignition),
                CampaignAction.ObserveCampShortage => state.TryObserveCampShortage(CountHungryRefugees(state, profile.character.characters)),
                CampaignAction.MakeWish => state.TryMakeWish(argument),
                CampaignAction.ReceiveEraGoal => state.TryReceiveEraGoal(),
                CampaignAction.ContributeEraGoal => state.TryContributeEraGoal(argument),
                CampaignAction.CommissionWorks => state.TryCommissionWorks(argument),
                CampaignAction.ProposeEraGoal => state.TryProposeEraGoal(argument),
                CampaignAction.ClaimHomeBed => argument != null && rules.HomeBeds.TryGetValue(argument, out var bed) &&
                    profile.character.interior.id == bed.RoomId && state.TryClaimHomeBed(profile.id, profile.name, argument),
                _ => false
            };
            message = state.LastMessage;
            if (!success)
                return false;
            if (action is CampaignAction.Rebirth or CampaignAction.MakeWish)
                DropCarriedTimber(profile);
            if (action == CampaignAction.DepartIncarnation)
                EndConversationsFor(profile.id);
            if (action is CampaignAction.BuildFacility or CampaignAction.Incarnate)
                state.AssignAutomaticHomeBed(profile.id, profile.name);
            World = state.ExportWorld();
            SaveCharacter(profile, state, action is CampaignAction.Rebirth or CampaignAction.Incarnate or CampaignAction.MakeWish);
            SyncConnectedWorld();
            return true;
        }

        public bool Announce(CampaignAction action, int days, out string message)
        {
            message = null;
            if (action == CampaignAction.CancelAnnouncement)
            {
                deadline = 0;
                foreach (var p in profiles.Values)
                    p.optedIn = false;
                message = "시대 전환 예고를 철회했습니다.";
                return true;
            }
            if (action != CampaignAction.AnnounceEra || !CanAdvance || days < 1 || days > 365)
            {
                message = "시대 퀘스트를 완료한 뒤 게임 내 시간으로 최소 하루 전에 예고해야 합니다.";
                return false;
            }
            deadline = World.Clock + days * 1440d;
            message = $"게임 내 시간으로 {days}일 뒤에 시대가 전환됩니다.";
            return true;
        }

        public bool WillAdvance(float seconds) => !ClockPauses.IsPaused && CanAdvance &&
            (connected.Count > 0 && connected.SetEquals(votes) || deadline > 0 && World.Clock + seconds * rules.MinutesPerSecond >= deadline);

        private bool DeferSupper(VillageState state, string identity, string leader)
        {
            if (state.Supper != CampSupper.Cooking) return false;
            var sites = HarvestSites().Where(h => h.id.StartsWith("camp-mushrooms-", StringComparison.Ordinal)).ToArray();
            var otherItems = connected.Where(key => key != identity).SelectMany(key => profiles[key].character.inventory)
                .Where(e => !e.listed).Select(e => (e.itemId, e.condition.contents))
                .Concat(SharedGroundDrops.Select(d => (d.itemId, d.condition.contents))).ToArray();
            state.CampMushroomsExhausted = sites.Length > 0 && sites.All(h => h.remaining == 0) &&
                !otherItems.Any(e => e.itemId == rules.Story.supperIngredient);
            int soup = otherItems.Where(e => e.contents.id == rules.Story.supperDish).Sum(e => e.contents.ml);
            return state.TryDeferSupper(leader, soup);
        }

        private FirePoint? MarketPosition(string id)
        {
            foreach (var identity in connected)
                if (profiles.TryGetValue(identity, out var person) && person.id == id &&
                    !person.character.awaitingIncarnation && string.IsNullOrEmpty(person.character.interior.id))
                    return FireActor(person);
            return null;
        }

        private float kitchenElapsed;

        public bool Tick(float seconds)
        {
            if (float.IsFinite(seconds) && seconds > 0 && (kitchenElapsed += seconds) >= .2f)
            {
                var heated = VillageState.AdvanceKitchens(World.fires, rules.Kitchen, World.Clock, kitchenElapsed,
                    World.supper == CampSupper.Cooking ? rules.Story?.supperDish : null);
                bool thawed = VillageState.AdvanceSnow(ref heated, ref World.campProjects, rules, World.day, World.minute, kitchenElapsed);
                kitchenElapsed = 0;
                if (thawed || !ReferenceEquals(heated, World.fires))
                {
                    World.fires = heated;
                    SyncConnectedWorld();
                }
            }
            if (ClockPauses.IsPaused)
                return false;
            int day = World.day;
            World.AddMinutes(seconds * rules.MinutesPerSecond);
            if (World.campProjects?.settlement is { } town && town.era == World.era && town.ShiftDue(World.Clock))
            {
                var next = World.campProjects.Next();
                next.settlement = town.Copy();
                next.settlement.WorkUntil(World.Clock, rules.Calendar, MarketPosition, rules.CampJoinPoint);
                World.campProjects = next;
                SyncConnectedWorld();
            }
            if (World.fires is { Length: > 0 } sources)
                foreach (var fire in sources)
                    if (!fire.cooking && fire.expiresAt <= World.Clock)
                    {
                        World.fires = Array.FindAll(sources, f => f.cooking || f.expiresAt > World.Clock);
                        SyncConnectedWorld();
                        break;
                    }
            if (day != World.day)
                timber?.StartDay(World.day);
            bool unanimous = connected.Count > 0 && connected.SetEquals(votes);
            if (!CanAdvance || !unanimous && (deadline <= 0 || World.Clock < deadline))
                return false;

            var sample = new VillageState(rules);
            sample.BeginInWorld(World);
            if (!sample.TryAdvanceEra(reincarnate: false))
                return false;
            World = sample.ExportWorld();
            World.campProjects?.settlement?.market?.SetCrew(connected.Count);
            timber?.StartDay(World.day);
            ClearAbandonedWorldResources(changingEra: true);
            foreach (var profile in profiles.Values)
            {
                ApplyWorld(profile.character);
                if (connected.Contains(profile.identity))
                {
                    var state = VillageState.Restore(profile.character, rules);
                    DropCarriedTimber(profile);
                    if (unanimous || profile.optedIn)
                        state.RebirthPersonalLife();
                    SaveCharacter(profile, state, teleport: true);
                    avatars[profile.identity].motion = 0;
                }
                profile.optedIn = false;
            }
            votes.Clear();
            deadline = 0;
            return true;
        }

        private void SaveCharacter(CampaignProfile profile, VillageState state, bool teleport)
        {
            var previous = profile.character;
            if (clockParticipants.ContainsKey(profile.identity))
                clockParticipants[profile.identity] = state;
            profile.character = state.Export();
            profile.character.CopyPoseAndAction(previous, teleport);
            profile.character.characters = previous.characters;
            profile.character.facilityStocks = previous.facilityStocks;
            profile.character.woodland = previous.woodland;
            profile.character.mounts = previous.mounts;
            profile.character.cropStates = previous.cropStates;
            profile.character.animalStates = previous.animalStates;
            profile.character.collectedPickupIds = previous.collectedPickupIds;
            profile.character.drops = previous.drops;
            if (teleport)
            {
                ReleaseMount(profile.id);
                SpawnAtStart(profile);
                if (avatars.TryGetValue(profile.identity, out var avatar))
                    SetAvatarStart(profile.character, avatar);
            }
        }

        private void SetAvatarStart(VillageSave character, SessionAvatar avatar)
        {
            var origin = character.awaitingIncarnation ? cloudSpawn : null;
            avatar.mapId = rules.MapId;
            avatar.era = World.era;
            avatar.x = origin?.x ?? character.playerX;
            avatar.y = origin?.y ?? 0f;
            avatar.z = origin?.z ?? character.playerZ;
            avatar.yaw = origin?.yaw ?? 0f;
            avatar.motion = (int)WorkerMotion.Idle;
            avatar.hasSeat = false;
            avatar.seatLift = 0f;
            avatar.jumpOffset = 0f;
            avatar.gesture = (int)WorkerGesture.None;
            avatar.gestureProgress = 0f;
            avatar.foodItem = null;
            avatar.timberSwing = 0;
            avatar.punchVariant = 0;
            avatar.workTarget = null;
            avatar.workshop = null;
            avatar.hasCast = false;
            avatar.workPhase = avatar.castX = avatar.castY = avatar.castZ = 0f;
            avatar.luckyTarget = null;
            avatar.timberProgress = 0f;
            avatar.standingTurnAngle = avatar.standingTurnProgress = 0f;
            avatar.overeating = 0f;
            avatar.gaze = default;
            avatar.restPose = 0;
            avatar.restProgress = 0f;
            if (character.hasLifeLook)
                avatar.look = character.lifeLook.Validated();
        }

        private void SpawnAtStart(CampaignProfile profile)
        {
            EndConversationsFor(profile.id);
            profile.enteredEra = World.era;
            var spawn = World.campClearingFound && rules.CampJoinPoint is { } clearing ? clearing : (X: spawnX, Z: spawnZ);
            profile.character.ArriveAtSpawn(rules, spawn.X, spawn.Z);
        }

        // A profile captured after the shared clock was sampled can carry a
        // later digestion tick. Check its own recorded time before ApplyWorld
        // replaces that clock. Live checkpoints still use the server's time.
        private void AlignSavedNutrition(VillageSave save)
        {
            if (save.day < 1 || save.day > 1000000 || !float.IsFinite(save.minute) ||
                save.minute < 0 || save.minute >= VillageCalendar.MinutesPerDay)
                return;
            double capturedAt = VillageCalendar.Clock(save.day, save.minute);
            if (save.nutritionAt > World.Clock && save.nutritionAt <= capturedAt + VillageCalendar.SaveClockTolerance)
                save.nutritionAt = World.Clock;
        }

        private void ApplyWorld(VillageSave save)
        {
            if (string.IsNullOrEmpty(save.mapId))
                save.mapId = World.mapId;
            save.era = World.era;
            save.clockVersion = VillageCalendar.ClockVersion;
            save.fires = World.fires;
            save.supper = World.supper;
            save.campProjects = World.campProjects;
            save.journal = World.journal;
            save.campStage = World.campStage;
            save.campClearingFound = World.campClearingFound;
            save.campEstablishedAt = World.campEstablishedAt;
            save.eraProject = World.eraProject;
            save.day = World.day;
            save.minute = World.minute;
            save.lifeDay = save.awaitingIncarnation ? 1 : Math.Max(1, World.day - VillageCalendar.DayAt(save.lifeStartedAt) + 1);
            save.farmLevel = World.farmLevel;
            save.foundationStage = World.foundationStage;
            save.timberDelivered = World.timberDelivered;
            save.farmSiteId = World.farmSiteId;
            save.plotPlacements = World.plotPlacements;
            save.donatedGold = World.donatedGold;
            save.donatedPotatoes = World.donatedItems;
            save.farmUpgradePending = World.expansionReady;
            save.characterLimit = World.characterLimit;
            save.requirementCharacters = World.requirementCharacters;
            save.homeBedClaims = World.homeBedClaims;
            save.legend = World.legend;
            if (save.jobs != null)
                foreach (var record in save.jobs)
                    if (record != null && record.status == JobStatus.Active)
                    {
                        var job = rules.FindJob(record.id);
                        if (job == null || !job.TryScheduleDay(World.day, World.minute, out int activeDay) || record.day != activeDay)
                            record.status = JobStatus.Failed;
                    }
        }

        public CampaignRecord Export()
        {
            foreach (var profile in profiles.Values)
            {
                AlignSavedNutrition(profile.character);
                ApplyWorld(profile.character);
            }
            return new CampaignRecord
            {
                schema = CampaignRecord.CurrentSchema, worldId = WorldId, firstArrivalRecorded = firstArrivalRecorded,
                firstArrivalCharacter = firstArrivalCharacter,
                world = World, deadline = deadline,
                profiles = profiles.Values.Select(profile => profile.ForStorage()).ToArray(),
                groundDrops = SharedGroundDrops.ToArray(), woodland = CaptureWoodlandForSave(), mounts = CaptureParkedMounts(),
                harvestSites = SaveHarvestSites()
            };
        }
    }
}
