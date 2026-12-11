using System;
using System.Collections.Generic;

namespace Workerborn
{
    public enum JobStatus
    {
        None,
        Active,
        Completed,
        Failed
    }

    public enum WorkOutcome { Failure, Success, Lucky, GreatLucky }

    [Serializable]
    public sealed class CropStateSave
    {
        public string id;
        public int remaining;
    }

    [Serializable]
    public sealed class AnimalStateSave
    {
        public string id;
        public int health;
        public bool lootTaken;
        public string lootOwnerCharacterId;
    }

    [Serializable]
    public struct InteriorPositionSave
    {
        public string id;
        public float localX;
        public float localZ;
    }

    [Serializable]
    public sealed class GroundDropSave
    {
        internal const long ReservationMilliseconds = 60_000;
        internal const long AutoPickupPeriodMilliseconds = 1_000;
        internal const float PickupDistance = 2f;
        internal const int MaximumGatheredDrops = 48;
        internal static long UtcNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public string id;
        public int quantity = 1;
        public string itemId;
        public EquipmentCondition condition;
        // Older saves used this field to mark the NPC's uncollected harvests.
        public string harvestedBy;
        public string ownerId;
        public long reservedUntilUtc;
        public bool combined;
        public float x;
        public float z;
        public InteriorPositionSave interior;
        public bool hasDropOrigin;
        public float originX, originY, originZ;
        public bool harvestYield, crownYield;
        public int flightMilliseconds;

        internal bool CanCollect(string playerId, long now) =>
            string.IsNullOrEmpty(ownerId) || now >= reservedUntilUtc || ownerId == playerId;

        internal bool CanAutoCollect(string playerId, long now) => harvestYield &&
            now >= reservedUntilUtc - ReservationMilliseconds + flightMilliseconds &&
            IsVisibleTo(playerId) && CanCollect(playerId, now);

        internal bool CanAcquireFromCrown(string playerId, long now) => crownYield && ownerId == playerId && now < reservedUntilUtc;

        internal bool IsVisibleTo(string playerId) => interior.id?.EndsWith("/guest", StringComparison.Ordinal) != true || ownerId == playerId;

        internal string RoomId => string.IsNullOrEmpty(interior.id) ? null : interior.id;
        internal float MapX => RoomId == null ? x : interior.localX;
        internal float MapZ => RoomId == null ? z : interior.localZ;
        internal GroundDropSave Copy() => (GroundDropSave)MemberwiseClone();

        internal void ReserveFor(string playerId, long now)
        {
            ownerId = playerId;
            reservedUntilUtc = now + ReservationMilliseconds;
        }
    }

    [Serializable]
    public sealed class CursorItemSave
    {
        public string itemId;
        public int quantity;
        public EquipmentCondition condition;
        public bool splitFromInventory;
    }

    [Serializable]
    public class CharacterSave
    {
        public string mapId;
        public string characterId;
        public int schema = 1;
        public int clockVersion;
        public int day = 1;
        public int lifeDay = 1;
        public int life = 1;
        public int era = 1;
        public CampPhase campStage;
        public SoulJourney journey;
        public double campEstablishedAt = -1d;
        public EraProjectSave eraProject;
        public string acceptedEraGoal;
        public float thermalComfort = 1f;
        public double thermalAt = -1d;
        public double lifeStartedAt;
        public int health = 100;
        public int attributePoints;
        public int strength;
        public int dexterity;
        public int knowledge;
        public int grit, digestion;
        public int timberDelivered;
        public int characterLimit;
        public int requirementCharacters = 1;
        public HomeBedClaim[] homeBedClaims = Array.Empty<HomeBedClaim>();
        public int lifetimeTimber;
        public WoodcuttingLegend legend;
        public float minute = 480f;
        public int energy = 100;
        public double staminaFraction;
        public double staminaRecoveryDelay;
        public double nourishment = VillageState.FedNourishment;
        public double nutritionAt = -1d;
        public double lastMealAt = -1d;
        public double fullness;
        public int gold;
        public int level = 1;
        public long experience;
        public long totalLevel = 1;
        public int ap;
        public int skillRank;
        public SkillRankSave[] skillRanks = Array.Empty<SkillRankSave>();
        public int career;
        public int lifetimeHarvests;
        public bool introAccepted;
        public bool introClaimed;
        public int hiddenQuestProgress;
        public QuestWalkSave[] questWalks = Array.Empty<QuestWalkSave>();
        public int donatedGold;
        public int donatedPotatoes;
        public bool farmUpgradePending;
        public int farmLevel = 1;
        public int lastJobDay = -1;
        public int jobStatus;
        public int jobRequirement;
        public int jobReward;
        public int jobExperience;
        public string jobRewardItemId;
        public int jobRewardItemCount;
        public string selectedJobId;
        public PartTimeJobSave[] jobs;
        public int foundationStage;
        public string farmSiteId;
        public PlotPlacement[] plotPlacements = Array.Empty<PlotPlacement>();
        public int lastGuideLife;
        public bool bagExpanded;
        public int inventoryColumns = VillageState.LegacyInventoryColumns;
        public int inventoryRows = VillageState.BaseInventoryRows;
        public InventoryEntrySave[] inventory = Array.Empty<InventoryEntrySave>();
        public InventoryEntrySave[] personalShop = Array.Empty<InventoryEntrySave>();
        public string[] itemShortcuts = Array.Empty<string>();
        public int[] skillShortcuts = Array.Empty<int>();
        public CursorItemSave pendingPurchase; // Retains the original save field for items without a source cell.
        public HarvestAcquisitionSave[] pendingHarvests = Array.Empty<HarvestAcquisitionSave>();
        public float playerX;
        public float playerZ = -4.4f;
        public float yaw;
        public bool sitting;
        public bool npcMealsIssued;
        public bool npcShoppingGoldIssued;
        public bool npcStartingGoodsIssued;
        public int npcLastPaidDay;
        public string harvestTargetId;
        public float harvestProgress;
        public int harvestLuckyActions;
        public bool casting;
        public float castX;
        public float castY;
        public float castZ;
        public InteriorPositionSave interior;
        public bool awaitingIncarnation;
        public bool hasLifeLook;
        public CharacterLook lifeLook;
        public LifeAppearanceChange appearanceChange;
        public IncarnationDeparture incarnationDeparture;
        // Schema-26 import only. Never filled by a current character export.
        public LegacyLifeAppearanceSpan[] appearanceHistory;
        internal bool HasDepartedForIncarnation => awaitingIncarnation && incarnationDeparture != IncarnationDeparture.None;
        internal bool EditingAppearance => awaitingIncarnation && incarnationDeparture == IncarnationDeparture.EditAppearance;
        public EquipmentEntrySave[] equipment = Array.Empty<EquipmentEntrySave>();
        public EquipmentEntrySave[] otherEquipment = Array.Empty<EquipmentEntrySave>();
        public int equipmentSet, blockedEquipment, otherBlockedEquipment;
        // The previous schema stored only the other set's hand slots.
        public EquipmentEntrySave[] otherHandEquipment = Array.Empty<EquipmentEntrySave>();
        public int handSet;

        // An unconfirmed appearance edit belongs to the live connection.
        // Ending that connection has the same effect as Cancel in the editor.
        internal void DiscardAppearanceEdit()
        {
            if (EditingAppearance)
                incarnationDeparture = IncarnationDeparture.None;
        }

        internal void CopyPoseAndAction(CharacterSave source, bool teleport = false)
        {
            characterId = source.characterId;
            playerX = source.playerX;
            playerZ = source.playerZ;
            if (teleport)
                return;
            mapId = source.mapId ?? mapId;
            interior = source.interior;
            yaw = source.yaw;
            sitting = source.sitting;
            harvestTargetId = source.harvestTargetId;
            harvestProgress = source.harvestProgress;
            harvestLuckyActions = source.harvestLuckyActions;
            casting = source.casting;
            castX = source.castX;
            castY = source.castY;
            castZ = source.castZ;
        }

        internal void ArriveAtSpawn(VillageRules rules, float x, float z)
        {
            mapId = rules.MapId;
            playerX = x;
            playerZ = z;
            interior = default;
            yaw = 0f;
            sitting = false;
            harvestTargetId = null;
            harvestProgress = 0f;
            harvestLuckyActions = 0;
            casting = false;
            castX = castZ = 0f;
        }
    }

    [Serializable]
    public sealed class VillageSave : CharacterSave
    {
        // Live snapshots still carry the departure so peers can hide the
        // editor's avatar. Disk saves must never reopen that editor.
        internal VillageSave ForStorage()
        {
            if (!EditingAppearance)
                return this;
            var copy = (VillageSave)MemberwiseClone();
            copy.DiscardAppearanceEdit();
            return copy;
        }

        public WoodlandSave woodland;
        public MountSave[] mounts = Array.Empty<MountSave>();
        public int[] cropRemaining = Array.Empty<int>();
        public CropStateSave[] cropStates = Array.Empty<CropStateSave>();
        public AnimalStateSave[] animalStates = Array.Empty<AnimalStateSave>();
        public string[] collectedPickupIds = Array.Empty<string>();
        public GroundDropSave[] drops = Array.Empty<GroundDropSave>();
        public CharacterSave[] characters = Array.Empty<CharacterSave>();
        public FacilityStockSave[] facilityStocks = Array.Empty<FacilityStockSave>();

        internal void ClearAbandonedResources()
        {
            facilityStocks = Array.Empty<FacilityStockSave>();
            // Keep authored pickups (and their collected IDs); loose inventory/yield
            // records cannot survive the years between lives/eras.
            drops = drops == null ? Array.Empty<GroundDropSave>() : Array.FindAll(drops, drop =>
                drop != null && !string.IsNullOrEmpty(drop.id) && string.IsNullOrEmpty(drop.ownerId) &&
                string.IsNullOrEmpty(drop.harvestedBy) && !drop.harvestYield && !drop.hasDropOrigin);
            pendingHarvests = Array.Empty<HarvestAcquisitionSave>();
            if (characters != null)
                foreach (var character in characters)
                    if (character != null)
                        character.pendingHarvests = Array.Empty<HarvestAcquisitionSave>();
        }


    }

    // Unity-independent rules, shared by the playable village and its NUnit tests.
    public sealed partial class VillageState
    {
        internal const int ItemShortcutCount = 10;
        private const int ShortcutCount = ItemShortcutCount * 2;
        private readonly string[] itemShortcuts = new string[ShortcutCount];
        private readonly int[] skillShortcuts = new int[ShortcutCount];
        internal const int InventoryColumns = 10;
        internal const int PreviousInventoryColumns = 6;
        internal const int LegacyInventoryColumns = 8;
        internal const int BaseInventoryRows = 4;
        private const int BagInventoryRows = 6;
        private const int LegacyMaxInventoryRows = 16;
        private const int SixColumnInventorySchema = 7;
        public const int MaxEnergy = 100;
        public const int JobStart = 8 * 60;
        public const int JobEnd = 18 * 60;
        public const int RequiredDonationGold = 100;
        public const int RequiredDonationPotatoes = 20;
        public const float MinutesPerSecond = 3f;
        public int Day { get; private set; } = 1;
        public int LifeDay { get; private set; } = 1;
        public int Life { get; private set; } = 1;
        public float Minute { get; private set; } = 480f;
        public int Gold => Inventory.Count(ItemIds.Gold);
        public int Level { get; private set; } = 1;
        public long Experience { get; private set; }
        public long TotalLevel { get; private set; } = 1;
        public int AP { get; private set; }
        public int Career { get; private set; }
        public int LifetimeHarvests { get; private set; }
        public bool IntroAccepted { get; private set; }
        public bool IntroClaimed { get; private set; }
        public bool CanClaimIntroQuest => Rules.HasIntroQuest && IntroAccepted && !IntroClaimed && Career >= Rules.IntroRequiredJobs;
        public int DonatedGold { get; private set; }
        public int DonatedPotatoes { get; private set; }
        public bool FarmUpgradePending { get; private set; }
        public int FarmLevel { get; private set; } = 1;
        public bool BagExpanded => equipment.ContainsKey(EquipmentSlot.Bag);
        public bool LastRestWasCollapse { get; private set; }
        public GridInventory Inventory { get; private set; } = new GridInventory(InventoryColumns, BaseInventoryRows);
        internal InventoryEntry CursorItem { get; private set; }
        private bool cursorItemWasSplit;

        private readonly Dictionary<EquipmentSlot, string> equipment = new Dictionary<EquipmentSlot, string>();
        private readonly EquipmentLoadout wornEquipment = new EquipmentLoadout();
        public IReadOnlyDictionary<EquipmentSlot, string> Equipment => equipment;
        public EquipmentCondition EquippedCondition(EquipmentSlot slot) =>
            wornEquipment.Items.TryGetValue(slot, out var item) ? item.Condition : default;
        public VillageRules Rules { get; }
        public int Version { get; private set; }
        public int NoticeSerial { get; private set; }
        internal event Action<string, int, int> ItemSold;
        internal event Action<string, int, int> ItemPurchased;
        internal event Action EquipmentChanged;
        public string LastMessage { get; private set; } = "";
        internal string LastNotice { get; private set; }
        public int NextLevelExperience => 20 + Level * 10;
        public bool HasHoe => HasTool(ItemIds.Hoe);
        public int HarvestEnergyCost => WorkEnergyCost(ItemIds.Potato, Rules.HarvestEnergy);
        public bool HasTool(string itemId) => string.IsNullOrEmpty(itemId) ||
            equipment.TryGetValue(EquipmentSlot.MainHand, out var equipped) &&
                (equipped == itemId || itemId == ItemIds.Axe && equipped == ItemIds.LegendAxe) &&
                EquippedCondition(EquipmentSlot.MainHand).durability > 0;

        public VillageState(VillageRules rules = null)
        {
            Rules = rules ?? new VillageRules();
            Day = Math.Max(1, Rules.InitialDay);
            RefreshSkillStats();
            RestoreStamina(StaminaLimit);
            Health = HealthLimit;
            Minute = Rules.InitialMinute;
            lifeStartedAt = WorldMinute;
            nutritionAt = WorldMinute;
            InitializeStory();
            ResetNeedState();
            if (Rules.Foundation == null)
                FoundationStage = FarmFoundationStage.Built;
        }

        public bool TryEquip(int entryId)
        {
            if (HasCommittedWorkBudget)
                return Result(false, "작업 정산 뒤에 장비를 교체해 주세요.");
            var item = CarriedItem(entryId);
            if (item == null || item.IsListed || item.Spec.EquipmentSlot == EquipmentSlot.None)
                return Result(false, "장착할 수 없는 아이템입니다.");
            var copy = Inventory.Copy();
            if (entryId != 0 && !copy.TryRemoveAt(entryId, 1))
                return false;
            var slot = item.Spec.EquipmentSlot;
            if (wornEquipment.Items.TryGetValue(slot, out var previous) && !copy.TryAdd(previous.ItemId, 1, previous.Condition))
                return Result(false, "기존 장비를 넣을 공간이 없습니다.");
            if (slot == EquipmentSlot.Bag)
                SetBagCapacity(copy, true);
            Inventory.ReplaceWith(copy);
            SetEquippedItem(slot, item.Spec, item.Condition);
            if (entryId == 0)
                RemoveCursorQuantity(1);
            Result(true, item.Spec.Name + " 장착");
            EquipmentChanged?.Invoke();
            return true;
        }

        public bool TryUnequip(EquipmentSlot slot)
        {
            if (HasCommittedWorkBudget)
                return Result(false, "작업 정산 뒤에 장비를 해제해 주세요.");
            if (!wornEquipment.Items.TryGetValue(slot, out var item))
                return false;
            var copy = Inventory.Copy();
            if (slot == EquipmentSlot.Bag && !SetBagCapacity(copy, false) ||
                !copy.TryAdd(item.ItemId, 1, item.Condition))
                return Result(false, "장비를 해제할 소지품 공간이 부족합니다.");
            Inventory.ReplaceWith(copy);
            wornEquipment.Items.Remove(slot);
            equipment.Remove(slot);
            Result(true, ItemCatalog.Get(item.ItemId).Name + " 해제");
            EquipmentChanged?.Invoke();
            return true;
        }

        // Same item-instance operation for a player, a resident, or a future
        // dyeing facility. Dyeing does not unequip or reset the item's wear.
        public bool TryDyeItem(int entryId, string region, string method, string color)
        {
            var item = Inventory.Find(entryId);
            if (item == null || item.IsListed || item.Quantity != 1 ||
                !item.Condition.TryWithDye(item.Spec, region, method, color, out var condition))
                return false;
            Inventory.SetCondition(item, condition);
            Version++;
            return true;
        }

        public bool TryDyeEquipment(EquipmentSlot slot, string region, string method, string color)
        {
            if (!wornEquipment.Items.TryGetValue(slot, out var item) ||
                !item.Condition.TryWithDye(ItemCatalog.Get(item.ItemId), region, method, color, out var condition))
                return false;
            wornEquipment.Items[slot] = (item.ItemId, condition);
            Version++;
            return true;
        }

        private void SetEquippedItem(EquipmentSlot slot, ItemSpec item, EquipmentCondition condition = default)
        {
            wornEquipment.Items[slot] = (item.Id, condition.ForItem(item));
            equipment[slot] = item.Id;
        }

        private void RestoreEquipment(CharacterSave save)
        {
            bool legacySets = save.schema >= EquipmentSetsSaveSchema && save.schema < SingleEquipmentSaveSchema;
            if (save.schema >= 2)
                wornEquipment.RestoreItems(save.equipment, legacySets ? save.blockedEquipment : 0);
            if (legacySets || save.schema == LoadoutSaveSchema)
            {
                if ((uint)(legacySets ? save.equipmentSet : save.handSet) >= 2)
                    throw new ArgumentException("Invalid equipment set.");
                var alternate = new EquipmentLoadout();
                if (legacySets)
                    alternate.RestoreItems(save.otherEquipment, save.otherBlockedEquipment);
                else
                    alternate.RestoreItems(save.otherHandEquipment, 0, handsOnly: true);

                // Keep the old effective outfit and put all other equipment back into the inventory.
                foreach (var (slot, item) in alternate.Items)
                {
                    if (!wornEquipment.IsBlocked(slot) && wornEquipment.Items.TryAdd(slot, item))
                        continue;
                    while (!Inventory.TryAdd(item.ItemId, 1, item.Condition))
                    {
                        if (Inventory.Rows == GridInventory.MaxRows)
                            throw new ArgumentException("Legacy equipment exceeds inventory capacity.");
                        Inventory.ExpandRows(Inventory.Rows + 1);
                    }
                }
                wornEquipment.Blocked = 0;
            }
            foreach (var item in wornEquipment.Items)
                equipment.Add(item.Key, item.Value.ItemId);
        }

        private static bool SetBagCapacity(GridInventory inventory, bool wearingBag)
        {
            if (!wearingBag)
                return inventory.Rows <= BaseInventoryRows || inventory.TryShrinkRows(BaseInventoryRows);
            if (inventory.Rows < BagInventoryRows)
                inventory.ExpandRows(BagInventoryRows);
            return true;
        }

        private bool OwnsEquippedItem(string id, EquipmentSlot slot) =>
            equipment.TryGetValue(slot, out var equipped) && equipped == id;

        private const int EquipmentSlotMask = (1 << ((int)EquipmentSlot.Outerwear + 1)) - 2;
        private static bool ValidEquipmentSlot(EquipmentSlot slot) => slot is > EquipmentSlot.None and <= EquipmentSlot.Outerwear;

        private sealed class EquipmentLoadout
        {
            internal readonly Dictionary<EquipmentSlot, (string ItemId, EquipmentCondition Condition)> Items =
                new Dictionary<EquipmentSlot, (string, EquipmentCondition)>();
            internal int Blocked;
            internal bool IsBlocked(EquipmentSlot slot) => ValidEquipmentSlot(slot) && (Blocked & (1 << (int)slot)) != 0;

            internal EquipmentEntrySave[] ExportItems()
            {
                var saved = new EquipmentEntrySave[Items.Count];
                int i = 0;
                foreach (var entry in Items)
                    saved[i++] = new EquipmentEntrySave { slot = entry.Key, itemId = entry.Value.ItemId, condition = entry.Value.Condition };
                return saved;
            }

            internal void RestoreItems(EquipmentEntrySave[] saved, int blocked, bool handsOnly = false)
            {
                if ((blocked & ~EquipmentSlotMask) != 0)
                    throw new ArgumentException("Invalid blocked equipment slots.");
                Blocked = blocked;
                foreach (var entry in saved ?? Array.Empty<EquipmentEntrySave>())
                {
                    if (entry == null || !ValidEquipmentSlot(entry.slot) || IsBlocked(entry.slot) ||
                        handsOnly && entry.slot is not (EquipmentSlot.MainHand or EquipmentSlot.OffHand) ||
                        !ItemCatalog.Contains(entry.itemId))
                        throw new ArgumentException("Invalid equipped item.");
                    var item = ItemCatalog.Get(entry.itemId);
                    if (item.EquipmentSlot != entry.slot || !Items.TryAdd(entry.slot, (entry.itemId, entry.condition.ForItem(item))))
                        throw new ArgumentException("Invalid equipped item.");
                }
            }
        }

        private bool Result(bool success, string message, bool announce = true)
        {
            LastMessage = message;
            if (announce)
            {
                LastNotice = message;
                NoticeSerial++;
            }
            Version++;
            return success;
        }

        internal bool WillAdvanceDay(float seconds, bool paused)
        {
            if (paused)
                return false;
            return VillageCalendar.DayAt(WorldMinute + Math.Max(0d, seconds * (double)Rules.MinutesPerSecond)) > Day;
        }

        public bool AdvanceTime(float seconds, bool paused = false)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            if (paused)
                return false;
            MoveClockTo(WorldMinute + seconds * (double)Rules.MinutesPerSecond, announceJobEnd: true);
            if (!NeedsRest)
                return false;
            RestUntilWake(Rules.CollapseEnergy, collapsed: true);
            return Result(true, "의식을 잃고 숙소에서 깨어났습니다.");
        }

        public int TakeHit(int damage)
        {
            int applied = Math.Min(Health, Math.Max(0, damage));
            if (applied > 0)
            {
                Health -= applied;
                Version++;
            }
            return applied;
        }

        public void AcceptIntroQuest()
        {
            if (!Rules.HasIntroQuest || !FarmAvailable || IntroAccepted)
                return;
            IntroAccepted = true;
            Result(true, "퀘스트 수락: " + Rules.IntroTitle);
        }

        public bool TryClaimIntroQuest()
        {
            if (IntroClaimed)
                return Result(false, "이 퀘스트의 보상은 이미 받았어요.");
            if (!CanClaimIntroQuest)
                return Result(false, "아직 퀘스트 목표를 완료하지 못했습니다.");
            if (Rules.IntroGold > 0 && !Inventory.TryAdd(ItemIds.Gold, Rules.IntroGold))
                return Result(false, "보상을 받을 소지품 공간이 부족합니다.");
            IntroClaimed = true;
            AP += Rules.IntroAP;
            AddExperience(Rules.IntroExperience);
            bool learned = LearnSkill(SkillId.Harvesting);
            return Result(true, "퀘스트 완료: " + Rules.IntroTitle + (learned ? " · 수확 스킬을 배웠어요." : ""));
        }

        public bool TryHarvest(int baseYield, bool lucky, out int drops)
            => TryGather(ItemIds.Potato, baseYield, Rules.HarvestEnergy, lucky ? WorkOutcome.Lucky : WorkOutcome.Success, out drops);

        public bool TryGather(string itemId, int baseYield, int baseEnergy, WorkOutcome outcome, out int drops) =>
            TryGather(SkillProgression.ForItem(itemId), itemId, baseYield, baseEnergy, outcome, out drops);

        public bool TryGather(SkillId skill, string itemId, int baseYield, int baseEnergy, WorkOutcome outcome, out int drops) =>
            TryGather(skill, itemId, baseYield, baseEnergy, outcome, null, out drops, out _);

        internal bool TryGather(SkillId skill, string itemId, int baseYield, int baseEnergy, WorkOutcome outcome,
            Func<int, bool> receive, out int drops, out int experience) =>
            ResolveGather(skill, itemId, baseYield, WorkEnergyCost(skill, itemId, baseEnergy), outcome, receive, out drops, out experience);

        internal bool CompleteGather(SkillId skill, string itemId, int baseYield, WorkOutcome outcome,
            Func<int, bool> receive, out int experience) =>
            ResolveGather(skill, itemId, baseYield, 0, outcome, receive, out _, out experience);

        private bool ResolveGather(SkillId skill, string itemId, int baseYield, int cost, WorkOutcome outcome,
            Func<int, bool> receive, out int drops, out int experience)
        {
            drops = 0;
            experience = 0;
            if (baseYield < 1 || baseYield > 100 || !ItemCatalog.Contains(itemId) || !SkillProgression.IsDefined(skill))
                return Result(false, "채집 결과 설정을 확인해 주세요.");
            if (Stamina < cost)
                return Result(false, "스태미나가 부족해요.");
            if (outcome == WorkOutcome.Failure)
            {
                SpendWorkStamina(cost);
                return Result(false, "채집에 실패했어요.");
            }
            // A single completed attempt can never synthesize another
            // resource charge. Lucky work is planned against real targets.
            int quantity = ScaledYield(skill, baseYield);
            if (receive != null && !receive(quantity))
                return false;
            drops = quantity;
            SpendWorkStamina(cost);
            LifetimeHarvests = (int)Math.Min(int.MaxValue, (long)LifetimeHarvests + 1);
            if (itemId == ItemIds.Timber)
                LifetimeTimber = (int)Math.Min(int.MaxValue, (long)LifetimeTimber + drops);
            experience = AddExperience((int)Math.Min(int.MaxValue, (long)Rules.HarvestExperience + Knowledge / 5));
            return Result(true, $"채집 완료! {ItemCatalog.Get(itemId).Name} {drops:N0}개");
        }

        private int AddExperience(int amount)
        {
            int earned = (int)Math.Min(long.MaxValue - Experience, ScaledExperience(amount));
            if (earned <= 0 || AwaitingIncarnation)
                return 0;
            int previousLevel = Level, previousStamina = StaminaLimit, previousHealth = HealthLimit;
            Experience += earned;
            while (Level < LevelLimit && Experience >= NextLevelExperience)
            {
                Experience -= NextLevelExperience;
                Level++;
                if (TotalLevel < long.MaxValue)
                    TotalLevel++;
                if (Rules.APPerLevel > 0)
                    AP += Math.Min(int.MaxValue - AP, Rules.APPerLevel);
                AttributePoints++;
            }

            if (previousLevel != Level)
            {
                RefreshSkillStats();
                SetStamina(Stamina + StaminaLimit - previousStamina);
                Health = Math.Min(HealthLimit, Health + HealthLimit - previousHealth);
            }
            return earned;
        }

        public bool TryBuy(string itemId) => TryBuy(itemId, 1);
        public int MaximumBuyQuantity(string itemId)
        {
            if (!IsPurchasable(itemId) || AlreadyOwnsUniquePurchase(itemId))
                return 0;
            var spec = ItemCatalog.Get(itemId);
            int limit = PurchaseLimit(spec);
            return spec.Price > 0 ? Math.Min(limit, Gold / spec.Price) : limit;
        }

        private bool IsPurchasable(string itemId) => ItemCatalog.Contains(itemId) && itemId != ItemIds.Gold &&
            itemId != ItemIds.LegendAxe && !TryGetDocumentPage(itemId, out _);

        private bool AlreadyOwnsUniquePurchase(string itemId) => itemId switch
        {
            ItemIds.Hoe => OwnsEquippedItem(itemId, EquipmentSlot.MainHand) || Inventory.Count(ItemIds.Hoe) > 0 || CursorItem?.ItemId == itemId,
            ItemIds.Bag => OwnsEquippedItem(itemId, EquipmentSlot.Bag) || Inventory.Count(ItemIds.Bag) > 0 || CursorItem?.ItemId == itemId,
            _ => false
        };

        internal static int PurchaseLimit(ItemSpec spec) => spec.EquipmentSlot == EquipmentSlot.None && spec.MaxStack > 1 ? 999 : 1;

        public bool TryBuy(string itemId, int quantity) => TryBuy(itemId, quantity, placeOnCursor: false);

        internal bool TryBuyForPlacement(string itemId, int quantity) => TryBuy(itemId, quantity, placeOnCursor: true);

        private bool TryBuy(string itemId, int quantity, bool placeOnCursor)
        {
            if (placeOnCursor && (CursorItem != null || AwaitingIncarnation))
                return Result(false, "손에 든 물건을 먼저 놓아 주세요.");
            if (quantity < 1 || quantity > 999)
                return Result(false, "구입할 수 없는 수량입니다.");
            if (!IsPurchasable(itemId))
                return Result(false, "판매하지 않는 물건입니다.");
            var spec = ItemCatalog.Get(itemId);
            if (quantity > PurchaseLimit(spec))
                return Result(false, "이 물건은 한 개씩 구입할 수 있어요.");
            if (itemId == ItemIds.Hoe && AlreadyOwnsUniquePurchase(itemId))
                return Result(false, "이미 같은 도구를 가지고 있습니다.");
            if (itemId == ItemIds.Bag && AlreadyOwnsUniquePurchase(itemId))
                return Result(false, "이미 여행 가방을 가지고 있어요.");
            if ((long)Gold < (long)spec.Price * quantity)
                return Result(false, "골드가 부족해요.");
            int cost = spec.Price * quantity;
            if (placeOnCursor)
            {
                if (cost > 0 && !Inventory.TryRemove(ItemIds.Gold, cost))
                    return Result(false, "골드가 부족해요.");
                CursorItem = new InventoryEntry { ItemId = itemId, Quantity = quantity, Condition = default(EquipmentCondition).ForItem(spec) };
                cursorItemWasSplit = false;
                return ConfirmItemPurchase(itemId, quantity, cost);
            }
            if (itemId == ItemIds.Bag)
            {
                if (spec.Price > 0 && !Inventory.TryRemove(ItemIds.Gold, spec.Price))
                    return Result(false, "골드가 부족해요.");
                SetEquippedItem(EquipmentSlot.Bag, spec);
                SetBagCapacity(Inventory, true);
                ConfirmItemPurchase(itemId, quantity, cost, equipped: true);
                EquipmentChanged?.Invoke();
                return true;
            }
            if (!Inventory.TryExchange(ItemIds.Gold, cost, itemId, quantity))
                return Result(false, "골드나 소지품 공간이 부족합니다.");
            return ConfirmItemPurchase(itemId, quantity, cost);
        }

        private bool ConfirmItemPurchase(string itemId, int quantity, int gold, bool equipped = false)
        {
            string item = ItemCatalog.Get(itemId).Name;
            Result(true, equipped ? $"{item} 구입 및 장착. {gold}G를 지불했어요." :
                $"{item} {quantity}개 구입! {gold}G를 지불했어요.", announce: false);
            ItemPurchased?.Invoke(itemId, quantity, gold);
            return true;
        }

        // A purchased or split stack on the cursor has no source cell and uses entry ID zero.
        internal InventoryEntry CarriedItem(int entryId) => entryId == 0 ? CursorItem : Inventory.Find(entryId);

        internal bool TryPlaceCursorItem(int x, int y)
        {
            if (CursorItem == null)
                return false;
            int placed = Inventory.PlaceCursorItem(CursorItem, x, y);
            return placed > 0 && RemoveCursorQuantity(placed);
        }

        internal bool TryStowCursorItem() => CursorItem != null &&
            Inventory.TryAdd(CursorItem.ItemId, CursorItem.Quantity, CursorItem.Condition) && RemoveCursorQuantity(CursorItem.Quantity);

        internal bool TryRemoveCarriedItem(int entryId, int quantity) => entryId == 0
            ? RemoveCursorQuantity(quantity) : Inventory.TryRemoveAt(entryId, quantity);

        private bool RemoveCursorQuantity(int amount)
        {
            if (CursorItem == null || amount < 1 || amount > CursorItem.Quantity)
                return false;
            CursorItem.Quantity -= amount;
            if (CursorItem.Quantity == 0)
            {
                CursorItem = null;
                cursorItemWasSplit = false;
            }
            Version++;
            return true;
        }

        public bool TrySellItems(string itemId, int quantity)
        {
            if (quantity < 1 || quantity > 999 || !CanSell(itemId))
                return Result(false, "판매할 수 없는 물건입니다.");
            long total = (long)ItemCatalog.Get(itemId).Price * quantity;
            if (total > int.MaxValue || !Inventory.TryExchange(itemId, quantity, ItemIds.Gold, (int)total))
                return Result(false, "판매 수량이나 소지품 공간이 부족합니다.");
            return ConfirmItemSale(itemId, quantity, (int)total);
        }

        internal bool CanSell(string itemId) => ItemCatalog.Contains(itemId) && itemId != ItemIds.Gold &&
            itemId != ItemIds.Bag && !TryGetDocumentPage(itemId, out _);

        public int MaximumSellQuantity(int entryId)
        {
            var entry = CarriedItem(entryId);
            if (entry == null || entry.IsListed || !CanSell(entry.ItemId))
                return 0;
            return entry.Spec.Price > 0 ? Math.Min(entry.Quantity, int.MaxValue / entry.Spec.Price) : entry.Quantity;
        }

        public bool TrySellStack(int entryId, int quantity)
        {
            if (quantity < 1 || quantity > MaximumSellQuantity(entryId))
                return Result(false, "판매할 수 없는 수량입니다.");
            var entry = CarriedItem(entryId);
            var spec = entry.Spec;
            int total = spec.Price * quantity;
            bool received = entryId == 0
                ? total == 0 || Inventory.TryAdd(ItemIds.Gold, total)
                : Inventory.TryExchangeAt(entryId, quantity, ItemIds.Gold, total);
            if (!received)
                return Result(false, "골드를 받을 소지품 공간이 부족합니다.");
            if (entryId == 0)
                RemoveCursorQuantity(quantity);
            return ConfirmItemSale(spec.Id, quantity, total);
        }

        private bool ConfirmItemSale(string itemId, int quantity, int gold)
        {
            Result(true, $"{ItemCatalog.Get(itemId).Name} {quantity:N0}개 판매 · {gold:N0} Gold", announce: false);
            ItemSold?.Invoke(itemId, quantity, gold);
            return true;
        }

        internal int MaximumCursorSplitQuantity(int entryId) => !AwaitingIncarnation && CursorItem == null &&
            Inventory.Find(entryId) is { IsListed: false } entry ? entry.Quantity - 1 : 0;

        public bool TrySplitStack(int entryId, int quantity)
        {
            if (quantity < 1 || quantity > MaximumCursorSplitQuantity(entryId))
                return Result(false, "손에 든 물건과 나눌 수량을 확인해 주세요.");
            var item = Inventory.Find(entryId);
            if (!Inventory.TryRemoveAt(entryId, quantity))
                return false;
            CursorItem = new InventoryEntry { ItemId = item.ItemId, Quantity = quantity, Condition = item.Condition };
            cursorItemWasSplit = true;
            return Result(true, $"{quantity:N0}개를 나눴어요.");
        }

        internal string ItemShortcutAt(int index) => (uint)index < ShortcutCount ? itemShortcuts[index] : null;

        internal SkillId? SkillShortcutAt(int index) => (uint)index < ShortcutCount && skillShortcuts[index] > 0
            ? (SkillId)(skillShortcuts[index] - 1) : null;

        internal bool IsEquipped(ItemSpec item) => equipment.TryGetValue(item.EquipmentSlot, out string id) && id == item.Id;

        internal InventoryEntry FindShortcutEntry(int index)
        {
            string itemId = ItemShortcutAt(index);
            if (itemId != null)
                foreach (var entry in Inventory.Entries)
                    if (entry.ItemId == itemId && !entry.IsListed)
                        return entry;
            return null;
        }

        internal bool TryAssignItemShortcut(int index, int entryId)
        {
            if (AwaitingIncarnation || (uint)index >= ShortcutCount)
                return false;
            var entry = CarriedItem(entryId);
            if (entry == null || entry.IsListed || !CanAssignItemShortcut(entry.Spec))
                return Result(false, "장비나 사용할 수 있는 소모품을 등록해 주세요.");
            itemShortcuts[index] = entry.ItemId;
            skillShortcuts[index] = 0;
            return Result(true, $"{ShortcutKey(index)} 단축키에 {entry.Spec.Name} 등록");
        }

        internal bool TryAssignSkillShortcut(int index, SkillId skill)
        {
            if (AwaitingIncarnation || (uint)index >= ShortcutCount || !IsSkillLearned(skill) || !SkillProgression.CanActivate(skill))
                return false;
            skillShortcuts[index] = (int)skill + 1;
            itemShortcuts[index] = null;
            return Result(true, $"{ShortcutKey(index)} 단축키에 {Rules.Skill(skill).Name} 등록");
        }

        internal bool TryClearItemShortcut(int index)
        {
            if (AwaitingIncarnation || ItemShortcutAt(index) == null && !SkillShortcutAt(index).HasValue)
                return false;
            itemShortcuts[index] = null;
            skillShortcuts[index] = 0;
            return Result(true, $"{ShortcutKey(index)} 단축키 등록을 해제했어요.");
        }

        internal static string ShortcutKey(int index) => (index < ItemShortcutCount ? "" : "Shift+") + ((index + 1) % ItemShortcutCount);

        private static bool CanAssignItemShortcut(ItemSpec item) => item.EquipmentSlot != EquipmentSlot.None ||
            item.HealthRestore > 0 || item.IsFood || item.TaughtSkill.HasValue;

        public bool TryDrinkPotion(int entryId)
        {
            if (AwaitingIncarnation || NeedsRest)
                return Result(false, "지금은 생명력 포션을 사용할 수 없어요.");
            var item = Inventory.Find(entryId);
            if (item == null || item.Spec.HealthRestore <= 0)
                return Result(false, "사용할 생명력 포션이 없어요.");
            int restored = Math.Min(HealthLimit - Health, item.Spec.HealthRestore);
            if (restored <= 0)
                return Result(false, "생명력이 이미 가득해요.");
            if (!Inventory.TryRemoveAt(entryId, 1))
                return Result(false, "사용할 생명력 포션이 없어요.");
            Health += restored;
            return Result(true, $"생명력을 {restored:N0} 회복했어요.");
        }

        public bool TrySellPotatoes(int amount)
        {
            int reward = amount >= 1 && amount <= 10000 ? amount * ItemCatalog.Get(ItemIds.Potato).Price : 0;
            if (reward <= 0 || !Inventory.TryExchange(ItemIds.Potato, amount, ItemIds.Gold, reward))
                return Result(false, "물품이나 소지품 공간이 부족합니다.");
            return ConfirmItemSale(ItemIds.Potato, amount, reward);
        }

        public bool TryDonateGold()
        {
            if (!ExpansionQuestActive)
                return Result(false, "지금은 농장 확장을 위한 기부를 받지 않아요.");
            if (CanConfirmExpansion)
                return ConfirmExpansion();
            int amount = Math.Min(Rules.DonationGoldStep, ExpansionGoldRequired - DonatedGold);
            if (amount <= 0)
                return Result(false, "필요한 자금은 모두 모였어요.");
            if (Gold < amount)
                return Result(false, $"기부하려면 {amount}G가 필요해요.");
            int reward = DonatedGold + amount >= ExpansionGoldRequired && DonatedPotatoes >= ExpansionItemsRequired ? Rules.ExpansionRewardGold : 0;
            if (!Inventory.TryExchange(ItemIds.Gold, amount, ItemIds.Gold, reward))
                return Result(false, "기부 보상을 받을 소지품 공간이 부족합니다.");
            DonatedGold += amount;
            CheckDonation();
            return Result(true, FarmUpgradePending ? "농장 확장 준비 완료! 시대 전환을 진행할 수 있어요." : $"마을에 {amount}G를 기부했어요. ({DonatedGold}/{ExpansionGoldRequired}G)");
        }

        public bool TryDonatePotatoes()
        {
            if (!ExpansionQuestActive)
                return Result(false, "지금은 농장 확장을 위한 기부를 받지 않아요.");
            if (CanConfirmExpansion)
                return ConfirmExpansion();
            int amount = Math.Min(Rules.DonationItemStep, ExpansionItemsRequired - DonatedPotatoes);
            if (amount <= 0)
                return Result(false, "필요한 물품은 모두 모였습니다.");
            if (Inventory.AvailableCount(Rules.DonationItemId) < amount)
                return Result(false, "기부 물품이 부족합니다.");
            int reward = DonatedGold >= ExpansionGoldRequired && DonatedPotatoes + amount >= ExpansionItemsRequired ? Rules.ExpansionRewardGold : 0;
            if (!Inventory.TryExchange(Rules.DonationItemId, amount, ItemIds.Gold, reward))
                return Result(false, "기부 보상을 받을 소지품 공간이 부족합니다.");
            DonatedPotatoes += amount;
            CheckDonation();
            return Result(true, FarmUpgradePending ? "농장 확장 준비 완료! 시대 전환을 진행할 수 있어요." : $"마을에 {ItemCatalog.Get(Rules.DonationItemId).Name} {amount}개를 기부했어요. ({DonatedPotatoes}/{ExpansionItemsRequired}개)");
        }

        private bool ConfirmExpansion()
        {
            if (Rules.ExpansionRewardGold > 0 && !Inventory.TryAdd(ItemIds.Gold, Rules.ExpansionRewardGold))
                return Result(false, "기부 보상을 받을 소지품 공간이 부족합니다.");
            CheckDonation();
            return Result(true, "농장 확장 준비 완료! 시대 전환을 진행할 수 있어요.");
        }

        private void CheckDonation()
        {
            FarmUpgradePending = DonatedGold >= ExpansionGoldRequired && DonatedPotatoes >= ExpansionItemsRequired;
            if (FarmUpgradePending)
            {
                AP += Rules.ExpansionRewardAP;
                AddExperience(Rules.ExpansionRewardExperience);
            }
        }

        public bool TrySleep(bool paidRoom) => TrySleep(paidRoom, false);

        internal bool TrySleep(bool paidRoom, bool sharedClock)
        {
            if (AwaitingIncarnation)
                return false;
            if (paidRoom && Gold < Rules.RoomPrice)
                return Result(false, "숙박비가 부족합니다.");
            if (paidRoom && Rules.RoomPrice > 0)
                Inventory.TryRemove(ItemIds.Gold, Rules.RoomPrice);
            int restoredEnergy = paidRoom ? StaminaLimit : Rules.FreeRestEnergy;
            if (sharedClock)
            {
                RestoreStamina(restoredEnergy);
                Health = HealthLimit;
                return Result(true, $"숙소에서 쉬었습니다. 에너지 {Energy} 회복.");
            }
            RestUntilWake(restoredEnergy, collapsed: false);
            return Result(true, $"{Date.Title} {Rules.WakeMinute / 60:00}:{Rules.WakeMinute % 60:00}. 에너지 {Energy} 회복.");
        }

        private void MoveClockTo(double clock, bool announceJobEnd = false)
        {
            int previousDay = Day;
            VillageCalendar.FromClock(clock, out int day, out float minute);
            Day = day;
            Minute = minute;
            SyncNutrition();
            UpdateLifeDay();
            if (Job == JobStatus.Active && !ActiveJobWindow)
            {
                ExpireJob();
                if (announceJobEnd)
                    Result(false, "아르바이트 시간이 종료되었습니다.");
                else
                    Version++;
            }
            if (Day != previousDay)
                Version++;
        }

        private void UpdateLifeDay() => LifeDay = AwaitingIncarnation ? 1 :
            Math.Max(1, Day - VillageCalendar.DayAt(lifeStartedAt) + 1);

        private void RestUntilWake(int energy, bool collapsed)
        {
            MoveClockTo(VillageCalendar.NextOccurrence(WorldMinute, Day, Rules.WakeMinute));
            RestoreStamina(energy);
            Health = HealthLimit;
            LastRestWasCollapse = collapsed;
            Version++;
        }

        public bool TryWaitForWork()
        {
            if (CurrentJobRule == null)
                return Result(false, "등록된 아르바이트가 없어요.");
            int start = CurrentJobRule.Start;
            double opening = VillageCalendar.ScheduleStart(Day, start, CurrentJobRule.End);
            if (opening <= WorldMinute)
                return Result(false, "이미 접수 시간이 지났습니다.");
            MoveClockTo(opening);
            return Result(true, $"{start / 60:00}:{start % 60:00}까지 기다렸습니다.");
        }

        public VillageSave Export() => Export<VillageSave>();

        internal T Export<T>() where T : CharacterSave, new()
        {
            return new T
            {
                schema = CurrentSaveSchema,
                clockVersion = VillageCalendar.ClockVersion,
                mapId = Rules.MapId,
                awaitingIncarnation = AwaitingIncarnation,
                hasLifeLook = LifeLook.HasValue,
                lifeLook = LifeLook.GetValueOrDefault(),
                appearanceChange = AppearanceChange,
                incarnationDeparture = Departure,
                equipment = wornEquipment.ExportItems(),
                day = Day,
                lifeDay = LifeDay,
                life = Life,
                era = Era,
                campStage = CampStage, journey = Journey,
                campEstablishedAt = CampEstablishedAt, eraProject = eraProject, acceptedEraGoal = acceptedEraGoal,
                thermalComfort = thermalComfort, thermalAt = thermalAt,
                lifeStartedAt = lifeStartedAt,
                health = Health,
                attributePoints = AttributePoints,
                strength = Strength,
                dexterity = Dexterity,
                knowledge = Knowledge,
                grit = Grit,
                digestion = Digestion,
                timberDelivered = TimberDelivered,
                characterLimit = CharacterLimit,
                requirementCharacters = RequirementCharacters,
                homeBedClaims = homeBeds,
                lifetimeTimber = LifetimeTimber,
                legend = Legend,
                minute = Minute,
                energy = (int)Math.Floor(Stamina),
                staminaFraction = Stamina - Math.Floor(Stamina),
                staminaRecoveryDelay = staminaRecoveryDelay,
                nourishment = nourishment,
                nutritionAt = Math.Min(nutritionAt, WorldMinute),
                lastMealAt = Math.Min(lastMealAt, WorldMinute),
                fullness = fullness,
                gold = 0,
                level = Level,
                experience = Experience,
                totalLevel = TotalLevel,
                ap = AP,
                skillRanks = ExportSkills(),
                career = Career,
                lifetimeHarvests = LifetimeHarvests,
                introAccepted = IntroAccepted,
                introClaimed = IntroClaimed,
                hiddenQuestProgress = this.hiddenQuestProgress,
                questWalks = ExportQuestWalks(),
                donatedGold = DonatedGold,
                donatedPotatoes = DonatedPotatoes,
                farmUpgradePending = FarmUpgradePending,
                farmLevel = FarmLevel,
                lastJobDay = LastJobDay,
                jobStatus = (int)Job,
                jobRequirement = JobRequirement,
                jobReward = JobReward,
                jobExperience = JobExperience,
                jobRewardItemId = JobRewardItemId,
                jobRewardItemCount = JobRewardItemCount,
                selectedJobId = selectedJobId,
                jobs = ExportJobs(),
                foundationStage = (int)FoundationStage,
                farmSiteId = FarmSiteId,
                plotPlacements = CapturePlotPlacements(),
                lastGuideLife = LastGuideLife,
                bagExpanded = BagExpanded,
                inventoryColumns = Inventory.Columns,
                inventoryRows = Inventory.Rows,
                inventory = Inventory.Export(),
                itemShortcuts = (string[])itemShortcuts.Clone(),
                skillShortcuts = (int[])skillShortcuts.Clone(),
                pendingHarvests = pendingHarvests.ToArray(),
                pendingPurchase = CursorItem == null ? null :
                    new CursorItemSave
                    {
                        itemId = CursorItem.ItemId, quantity = CursorItem.Quantity, condition = CursorItem.Condition,
                        splitFromInventory = cursorItemWasSplit
                    }
            };
        }

        public static VillageState Restore(CharacterSave save, VillageRules rules = null)
        {
            rules = rules ?? new VillageRules();
            VillageClockMigration.Upgrade(save, rules);
            if (save != null && !string.IsNullOrEmpty(save.mapId) && !string.IsNullOrEmpty(rules.MapId) &&
                save.mapId != rules.MapId)
                throw new ArgumentException("The save belongs to a different map.");
            // An earlier era may have collected more than the current era requires.
            int highestScale = save != null && save.characterLimit > 0 ? WorldCapacity.MaxCharacters : 1;
            if (save == null || save.schema < 1 || save.schema > CurrentSaveSchema ||
                save.day < 1 || save.lifeDay < 1 || save.life < 1 || save.day > 1000000 || save.life > 1000000 || save.lifeDay > save.day ||
                float.IsNaN(save.minute) || float.IsInfinity(save.minute) || save.minute < 0 || save.minute >= 1440 ||
                save.energy < 0 || save.energy > (save.schema < 5 ? MaxEnergy : 1000000) || save.gold < 0 || save.gold > 100000000 ||
                save.schema >= StaminaSaveSchema &&
                (!double.IsFinite(save.staminaFraction) || save.staminaFraction < 0d || save.staminaFraction >= 1d ||
                    !double.IsFinite(save.staminaRecoveryDelay) || save.staminaRecoveryDelay < 0d || save.staminaRecoveryDelay > RecoveryDelaySeconds) ||
                save.level < 1 || save.level > LevelLimit || save.experience < 0 ||
                (save.schema < 6 || save.level < LevelLimit) && save.experience >= 20 + save.level * 10 ||
                save.totalLevel < save.level || save.ap < 0 ||
                (save.schema < 5 && (save.skillRank < 0 || save.skillRank > 8)) ||
                save.career < 0 || save.career > 1000000 || save.lifetimeHarvests < 0 ||
                save.characterLimit < 0 || save.characterLimit > WorldCapacity.MaxCharacters ||
                save.requirementCharacters < 0 || save.requirementCharacters > Math.Max(1, save.characterLimit) ||
                save.donatedGold < 0 || save.donatedGold > WorldCapacity.ScaleRequirement(Math.Max(RequiredDonationGold, rules.DonationGold), highestScale) ||
                save.donatedPotatoes < 0 || save.donatedPotatoes > WorldCapacity.ScaleRequirement(Math.Max(RequiredDonationPotatoes, rules.DonationItems), highestScale) ||
                save.farmLevel < 1 || save.farmLevel > Math.Max(2, rules.ExpandedStage) ||
                save.jobStatus < 0 || save.jobStatus > 3 || save.lastJobDay > save.day || save.lastJobDay < -1 ||
                save.inventoryColumns != (save.schema < SixColumnInventorySchema ? LegacyInventoryColumns :
                    save.schema < TenColumnInventorySchema ? PreviousInventoryColumns : InventoryColumns) ||
                save.inventoryRows < BaseInventoryRows ||
                save.inventoryRows > (save.schema < SixColumnInventorySchema ? LegacyMaxInventoryRows :
                    save.schema < SingleEquipmentSaveSchema ? GridInventory.MaxRowsBeforeEquipmentMigration :
                    save.schema < InventoryListingSaveSchema ? GridInventory.MaxRowsBeforeListingMigration : GridInventory.MaxRows))
                throw new ArgumentException("Invalid village save.");
            if ((JobStatus)save.jobStatus == JobStatus.Active && (save.lastJobDay < 1 || !VillageClockMigration.IsActiveJobDate(save, rules) || save.jobRequirement < 1 || save.jobRequirement > 10000 || save.jobReward < 0 || save.jobReward > 10000 || save.jobExperience < 0 || save.jobExperience > 100000))
                throw new ArgumentException("Invalid active job.");
            var foundationStage = RestoreFoundationStage(save, rules);
            double worldMinute = VillageCalendar.Clock(save.day, save.minute);
            bool hasNutrition = save.schema >= NutritionSaveSchema;
            int grit = hasNutrition ? save.grit : 0;
            int digestion = hasNutrition ? save.digestion : 0;
            if (hasNutrition && (grit < 0 || digestion < 0 ||
                !double.IsFinite(save.nourishment) || save.nourishment < 0d || save.nourishment > FedNourishment ||
                !double.IsFinite(save.nutritionAt) || save.nutritionAt < -1d || save.nutritionAt > worldMinute ||
                !double.IsFinite(save.fullness) || save.fullness < 0d))
                throw new ArgumentException("Invalid nutrition state.");
            if (save.schema >= 6 && (double.IsNaN(save.lifeStartedAt) || save.lifeStartedAt < 0 || save.lifeStartedAt > worldMinute ||
                save.era < 1 || save.era > 1000000 || save.health < 0 || save.health > 1000000 || save.attributePoints < 0 ||
                save.strength < 0 || save.dexterity < 0 || save.knowledge < 0 ||
                (long)save.attributePoints + save.strength + save.dexterity + save.knowledge + grit + digestion > save.level - 1 ||
                save.lifetimeTimber < 0 || save.timberDelivered < 0 ||
                save.timberDelivered > WorldCapacity.ScaleRequirement(rules.Foundation?.TimberCount ?? 0, highestScale)))
                throw new ArgumentException("Invalid life or era progress.");
            if (save.jobRewardItemCount < 0 || save.jobRewardItemCount > 10000 || (save.jobRewardItemCount > 0 && !ItemCatalog.Contains(save.jobRewardItemId)))
                throw new ArgumentException("Invalid job item reward.");
            var inventory = GridInventory.Restore(save.inventoryColumns, save.inventoryRows, save.inventory);
            if (save.schema == 1 && save.gold > 0)
            {
                int remaining = save.gold;
                while (remaining > 0)
                {
                    int amount = Math.Min(remaining, 10000);
                    while (!inventory.CanAdd(ItemIds.Gold, amount) && inventory.Rows < LegacyMaxInventoryRows)
                        inventory.ExpandRows(inventory.Rows + 1);
                    if (!inventory.TryAdd(ItemIds.Gold, amount))
                        throw new ArgumentException("Legacy gold exceeds inventory capacity.");
                    remaining -= amount;
                }
            }

            if (save.schema < SingleEquipmentSaveSchema && inventory.Count(ItemIds.Hoe) > 1)
                throw new ArgumentException("Invalid equipment.");
            var state = new VillageState(rules)
            {
                AwaitingIncarnation = save.schema >= 8 && save.awaitingIncarnation,
                LifeLook = save.schema >= 8 && save.hasLifeLook ? save.lifeLook.Validated() : (CharacterLook?)null,
                Day = save.day,
                LifeDay = save.lifeDay,
                Life = save.life,
                Era = save.schema >= 6 ? save.era : (foundationStage == FarmFoundationStage.Built && rules.Foundation != null ? save.farmLevel + 1 : save.farmLevel),
                lifeStartedAt = save.schema >= 6 ? save.lifeStartedAt : worldMinute - (save.lifeDay - 1) * 1440d,
                AttributePoints = save.schema >= 6 ? save.attributePoints : save.level - 1,
                Strength = save.schema >= 6 ? save.strength : 0,
                Dexterity = save.schema >= 6 ? save.dexterity : 0,
                Knowledge = save.schema >= 6 ? save.knowledge : 0,
                Grit = grit,
                Digestion = digestion,
                nourishment = hasNutrition ? save.nourishment : FedNourishment,
                nutritionAt = hasNutrition && save.nutritionAt >= 0d ? save.nutritionAt : worldMinute,
                lastMealAt = hasNutrition && double.IsFinite(save.lastMealAt) ? Math.Clamp(save.lastMealAt, -1d, worldMinute) : -1d,
                fullness = hasNutrition ? Math.Min(save.fullness, Math.Max(1, rules.Nutrition.fullnessCapacity)) : 0d,
                TimberDelivered = save.schema >= 6 ? save.timberDelivered :
                    (int)foundationStage >= (int)FarmFoundationStage.SelectingSite ? rules.Foundation?.TimberCount ?? 0 : 0,
                CharacterLimit = save.characterLimit,
                RequirementCharacters = Math.Max(1, save.requirementCharacters),
                Minute = save.minute,
                Stamina = save.energy + (save.schema >= StaminaSaveSchema ? save.staminaFraction : 0d),
                staminaRecoveryDelay = save.schema >= StaminaSaveSchema ? save.staminaRecoveryDelay : 0d,
                Level = save.level,
                Experience = save.experience,
                TotalLevel = save.totalLevel,
                AP = save.ap,
                Career = save.career,
                LifetimeHarvests = save.lifetimeHarvests,
                IntroAccepted = rules.HasIntroQuest && save.introAccepted,
                IntroClaimed = rules.HasIntroQuest && save.introClaimed,
                hiddenQuestProgress = save.hiddenQuestProgress,
                DonatedGold = save.donatedGold,
                DonatedPotatoes = save.donatedPotatoes,
                FarmUpgradePending = rules.HasExpansionQuest && save.farmUpgradePending,
                FarmLevel = save.farmLevel,
                FoundationStage = foundationStage,
                LifetimeTimber = save.lifetimeTimber,
                Legend = RestoreLegend(save.legend),
                FarmSiteId = save.farmSiteId,
                plotPlacements = RestorePlotPlacements(save.plotPlacements),
                LastGuideLife = save.schema < 3 ? save.life : save.lastGuideLife,
                Inventory = inventory
            };
            state.RestoreIncarnationState(save);
            state.RestoreStory(save);
            state.ApplyHomeBedClaims(save.homeBedClaims);
            state.RestoreNeedState(save);
            state.RestoreSkills(save);
            state.RestoreHarvestAcquisitions(save);
            if (save.itemShortcuts != null)
                for (int index = 0; index < Math.Min(save.itemShortcuts.Length, ShortcutCount); index++)
                {
                    string id = save.itemShortcuts[index];
                    if (ItemCatalog.Contains(id) && CanAssignItemShortcut(ItemCatalog.Get(id)))
                        state.itemShortcuts[index] = id;
                }
            if (save.schema >= LoadoutSaveSchema && save.skillShortcuts != null)
                for (int index = 0; index < Math.Min(save.skillShortcuts.Length, ShortcutCount); index++)
                {
                    int id = save.skillShortcuts[index];
                    if (id > 0 && SkillProgression.CanActivate((SkillId)(id - 1)) && state.IsSkillLearned((SkillId)(id - 1)))
                    {
                        state.skillShortcuts[index] = id;
                        state.itemShortcuts[index] = null;
                    }
                }
            state.RefreshSkillStats();
            state.SyncNutrition();
            state.Health = save.schema >= 6 ? Math.Min(save.health, state.HealthLimit) : state.HealthLimit;
            state.Stamina = Math.Min(state.Stamina, state.StaminaLimit);
            state.RestoreEquipment(save);

            if (save.schema < 4 && save.bagExpanded)
            {
                if (state.BagExpanded || inventory.Count(ItemIds.Bag) != 1 || !inventory.TryRemove(ItemIds.Bag, 1))
                    throw new ArgumentException("Invalid legacy bag.");
                state.SetEquippedItem(EquipmentSlot.Bag, ItemCatalog.Get(ItemIds.Bag));
            }
            if (save.bagExpanded != state.BagExpanded || state.BagExpanded && inventory.Rows < BagInventoryRows)
                throw new ArgumentException("Invalid bag equipment.");

            if (save.pendingPurchase is CursorItemSave carried &&
                (carried.quantity != 0 || !string.IsNullOrEmpty(carried.itemId)))
            {
                if (!ItemCatalog.Contains(carried.itemId) || carried.quantity < 1)
                    throw new ArgumentException("Invalid item on the cursor.");
                var spec = ItemCatalog.Get(carried.itemId);
                bool legal = carried.splitFromInventory ? carried.quantity < spec.MaxStack :
                    state.IsPurchasable(carried.itemId) && carried.quantity <= PurchaseLimit(spec);
                if (!legal)
                    throw new ArgumentException("Invalid cursor item quantity.");
                state.CursorItem = new InventoryEntry
                {
                    ItemId = carried.itemId, Quantity = carried.quantity, Condition = carried.condition.ForItem(spec)
                };
                state.cursorItemWasSplit = carried.splitFromInventory;
            }

            state.RestorePersonalShop(save);
            state.RestoreQuestWalks(save.questWalks);
            state.RestoreJobs(save);
            state.UpdateLifeDay();
            if (state.Job == JobStatus.Active && !state.ActiveJobWindow)
                state.ExpireJob();
            if (state.AwaitingIncarnation && (state.HasVillageProgress || save.gold != 0 ||
                !string.IsNullOrEmpty(save.interior.id)))
                throw new ArgumentException("An incarnation waiting on the clouds cannot carry possessions or progress from the village.");

            if (state.FoundationStage >= FarmFoundationStage.SelectingSite)
                RemoveDocument(inventory, rules.Foundation?.DocumentItemId);
            if (inventory.Columns != InventoryColumns)
                state.Inventory = inventory.ReflowColumns(InventoryColumns);
            return state;
        }
    }
}
