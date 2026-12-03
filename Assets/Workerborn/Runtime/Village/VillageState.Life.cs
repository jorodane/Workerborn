using System;
using System.Collections.Generic;

namespace Workerborn
{
    public enum LifeAttribute { Strength, Dexterity, Knowledge, Grit, Digestion }

    [Serializable]
    public sealed class VillageWorldRecord
    {
        public string mapId;
        public int era = 1;
        public int day = 1;
        public float minute;
        public int farmLevel = 1;
        public int foundationStage;
        public int timberDelivered;
        public string farmSiteId;
        public int donatedGold;
        public int donatedItems;
        public bool expansionReady;
        public int characterLimit;
        public int requirementCharacters = 1;
        public WoodcuttingLegend legend = new WoodcuttingLegend();
        public PlotPlacement[] plotPlacements = Array.Empty<PlotPlacement>();

        public double Clock => (day - 1) * 1440d + minute;

        internal void AddMinutes(double amount)
        {
            double clock = Clock + amount;
            day = (int)(clock / 1440d) + 1;
            minute = (float)(clock - (day - 1) * 1440d);
            if (minute >= 1440f)
            {
                day++;
                minute = 0;
            }
        }
    }

    public sealed partial class VillageState
    {
        private const int LoadoutSaveSchema = 17;
        private const int EquipmentSetsSaveSchema = 18;
        private const int SingleEquipmentSaveSchema = 21;
        private const int TenColumnInventorySchema = 23;
        private const int JobRecordsSaveSchema = 24;
        private const int MapLayoutSaveSchema = 25;
        private const int AppearanceHistorySaveSchema = MapLayoutSaveSchema + 1;
        public const int CurrentSaveSchema = AppearanceHistorySaveSchema;
        public const int LevelLimit = 200;
        private double lifeStartedAt;
        public bool AwaitingIncarnation { get; private set; }
        public CharacterLook? LifeLook { get; private set; }
        private readonly List<LifeAppearanceSpan> appearanceHistory = new List<LifeAppearanceSpan>();
        public IReadOnlyList<LifeAppearanceSpan> AppearanceHistory => appearanceHistory;
        public LifeAppearanceChange AppearanceChange
        {
            get
            {
                if (AwaitingIncarnation || Life <= 1 || !LifeLook.HasValue)
                    return LifeAppearanceChange.Unknown;
                var previous = AppearanceInLife(Life - 1);
                if (!previous.HasValue)
                    return LifeAppearanceChange.Unknown;
                return LifeLook.Value.SameAppearance(previous.Value)
                    ? LifeAppearanceChange.Same : LifeAppearanceChange.Different;
            }
        }

        // Dialogue and future NPC memories can compare a known earlier life
        // without guessing the appearance of lives absent from legacy saves.
        public CharacterLook? AppearanceInLife(int life)
        {
            for (int i = appearanceHistory.Count - 1; i >= 0; i--)
            {
                var span = appearanceHistory[i];
                if (life >= span.firstLife && life <= span.lastLife)
                    return span.look;
            }
            return null;
        }

        private void RecordLifeAppearance(int life, CharacterLook look)
        {
            look = look.Validated();
            int lastIndex = appearanceHistory.Count - 1;
            if (lastIndex >= 0)
            {
                var previous = appearanceHistory[lastIndex];
                if (previous.lastLife == life - 1 && previous.look.SameAppearance(look))
                {
                    previous.lastLife = life;
                    appearanceHistory[lastIndex] = previous;
                    return;
                }
            }
            appearanceHistory.Add(new LifeAppearanceSpan { firstLife = life, lastLife = life, look = look });
        }

        private void RestoreAppearanceHistory(CharacterSave save)
        {
            int lastConfirmedLife = Life - (AwaitingIncarnation ? 1 : 0);
            if (save.schema >= AppearanceHistorySaveSchema && save.appearanceHistory != null)
            {
                int last = 0;
                foreach (var entry in save.appearanceHistory)
                {
                    if (entry.firstLife <= last || entry.lastLife < entry.firstLife || entry.lastLife > lastConfirmedLife)
                        throw new ArgumentException("Invalid life appearance history.");
                    var span = entry;
                    span.look = span.look.Validated();
                    appearanceHistory.Add(span);
                    last = span.lastLife;
                }
            }
            if (lastConfirmedLife < 1)
                return;
            var recorded = AppearanceInLife(lastConfirmedLife);
            if (recorded.HasValue && (!LifeLook.HasValue || !recorded.Value.SameAppearance(LifeLook.Value)))
                throw new ArgumentException("The confirmed appearance differs from its history.");
            if (!recorded.HasValue && LifeLook.HasValue)
                RecordLifeAppearance(lastConfirmedLife, LifeLook.Value);
        }

        public int Era { get; private set; } = 1;
        public int CharacterLimit { get; private set; }
        public int RequirementCharacters { get; private set; } = 1;
        public double WorldMinute => (Day - 1) * 1440d + Minute;
        public double LifeMinutes => AwaitingIncarnation ? 0 : Math.Max(0, WorldMinute - lifeStartedAt);
        public double RebirthMinutesLeft => Math.Max(0, Rules.RebirthDays * 1440d - LifeMinutes);
        public bool CanRebirth => !AwaitingIncarnation && RebirthMinutesLeft <= 0;
        public bool CanAdvanceEra => FoundationStage == FarmFoundationStage.ReadyToRebirth || Rules.HasExpansionQuest && FarmUpgradePending;
        public int Health { get; private set; }
        public int HealthLimit => 100 + (Level - 1) * Rules.HealthPerLevel;
        public int AttributePoints { get; private set; }
        public int Strength { get; private set; }
        public int Dexterity { get; private set; }
        public int Knowledge { get; private set; }
        public int Grit { get; private set; }
        public int Digestion { get; private set; }

        public bool TrySpendAttribute(LifeAttribute attribute)
        {
            if (AttributePoints < 1)
                return Result(false, "배분할 능력치 포인트가 없어요.");
            switch (attribute)
            {
                case LifeAttribute.Strength: Strength++; break;
                case LifeAttribute.Dexterity: Dexterity++; break;
                case LifeAttribute.Knowledge: Knowledge++; break;
                case LifeAttribute.Grit: Grit++; RefreshUsableStaminaLimit(); break;
                case LifeAttribute.Digestion: Digestion++; break;
                default: return false;
            }
            AttributePoints--;
            return Result(true, "능력치 포인트를 배분했어요.");
        }

        public bool TryRebirth()
        {
            if (AwaitingIncarnation)
                return Result(false, "운명의 인도자에게서 환생을 마쳐 주세요.");
            if (!CanRebirth)
                return Result(false, $"일반 환생까지 인게임 {Math.Ceiling(RebirthMinutesLeft / 60d):N0}시간 남았어요.");
            RebirthPersonalLife();
            return true;
        }

        public bool TryAdvanceEra(bool reincarnate = true)
        {
            if (!CanAdvanceEra)
                return Result(false, "시대 퀘스트를 먼저 완료해 주세요.");
            if (FoundationStage == FarmFoundationStage.ReadyToRebirth)
                FoundationStage = FarmFoundationStage.Built;
            else
            {
                FarmLevel = Rules.ExpandedStage;
                FarmUpgradePending = false;
            }
            Era++;
            RequirementCharacters = Math.Max(1, CharacterLimit);
            if (reincarnate)
                RebirthPersonalLife();
            return Result(true, $"{Era}시대가 시작됐어요.");
        }

        internal void RebirthPersonalLife()
        {
            if (AwaitingIncarnation)
                return;
            Life++;
            AwaitingIncarnation = true;
            lifeStartedAt = WorldMinute;
            LifeDay = 1;
            Level = 1;
            Experience = 0;
            AttributePoints = Strength = Dexterity = Knowledge = Grit = Digestion = 0;
            RestoreNutritionForNewLife();
            RefreshSkillStats();
            Health = HealthLimit;
            RestoreStamina(StaminaLimit);
            Inventory = new GridInventory(InventoryColumns, BaseInventoryRows);
            CursorItem = null;
            cursorItemWasSplit = false;
            ClearUncollectedHarvests();
            wornEquipment.Items.Clear();
            equipment.Clear();
            ResetJobContracts();
            LastRestWasCollapse = false;
            if (Rules.GuidedIncarnation)
                Result(true, "운명의 인도자와 다음 생을 준비하세요.");
            else
                TryIncarnate(LifeLook.GetValueOrDefault().Validated().ToSelection());
        }

        internal static VillageState BeforeFirstLife(VillageRules rules) => new VillageState(rules) { AwaitingIncarnation = true };

        internal static VillageState CreatePlayer(VillageRules rules, CharacterLook look)
        {
            var state = BeforeFirstLife(rules);
            if (!rules.GuidedIncarnation)
                state.TryIncarnate(look.Validated().ToSelection());
            return state;
        }

        internal void SetPreviewEra(int era)
        {
            Era = Math.Max(1, era);
            if (era > 1)
                FoundationStage = FarmFoundationStage.Built;
            LearnSkill(SkillId.SoulGrowth);
        }

        internal static VillageState RestorePlayer(VillageSave save, VillageRules rules, out bool learnedSoulGrowth)
        {
            var state = Restore(save, rules);
            bool entered = state.AwaitingIncarnation && !state.Rules.GuidedIncarnation &&
                state.TryIncarnate(state.LifeLook.GetValueOrDefault().Validated().ToSelection());
            learnedSoulGrowth = entered || (!state.AwaitingIncarnation && state.LearnSkill(SkillId.SoulGrowth));
            return state;
        }

        internal bool CanIncarnate(int selection) => CanIncarnate(selection, out _);

        private bool CanIncarnate(int selection, out CharacterLook look)
        {
            look = default;
            return AwaitingIncarnation && !HasVillageProgress && CharacterLook.TryFromSelection(selection, out look);
        }

        internal bool TryIncarnate(int selection)
        {
            if (!CanIncarnate(selection, out var look))
                return Result(false, "운명의 인도자에게서 다시 환생을 준비해 주세요.");
            if (Life > 1 && LifeLook.HasValue && !AppearanceInLife(Life - 1).HasValue)
                RecordLifeAppearance(Life - 1, LifeLook.Value);
            RecordLifeAppearance(Life, look);
            LifeLook = look;
            AwaitingIncarnation = false;
            lifeStartedAt = WorldMinute;
            LifeDay = 1;
            Health = HealthLimit;
            RestoreStamina(StaminaLimit);
            LastGuideLife = Life;
            bool learnedSoulGrowth = LearnSkill(SkillId.SoulGrowth);
            return Result(true, $"{Life}번째 생이 시작됐어요." + (learnedSoulGrowth ? " 영혼의 성장을 배웠어요." : ""));
        }

        private bool HasVillageProgress => Level != 1 || Experience != 0 || LifeDay != 1 || AttributePoints != 0 ||
            Strength != 0 || Dexterity != 0 || Knowledge != 0 || Grit != 0 || Digestion != 0 || Job != JobStatus.None ||
            Inventory.Entries.Count != 0 || equipment.Count != 0 ||
            CursorItem != null || pendingHarvests.Count != 0;

        public VillageWorldRecord ExportWorld() => new VillageWorldRecord
        {
            mapId = Rules.MapId,
            era = Era,
            day = Day,
            minute = Minute,
            farmLevel = FarmLevel,
            foundationStage = (int)FoundationStage,
            timberDelivered = TimberDelivered,
            farmSiteId = FarmSiteId,
            donatedGold = DonatedGold,
            donatedItems = DonatedPotatoes,
            expansionReady = FarmUpgradePending,
            characterLimit = CharacterLimit,
            requirementCharacters = RequirementCharacters,
            legend = Legend,
            plotPlacements = CapturePlotPlacements()
        };

        internal void ApplyWorld(VillageWorldRecord world)
        {
            int previousDay = Day;
            int requirementCharacters = Math.Max(1, world.requirementCharacters);
            var foundationStage = Rules.Foundation == null ? FarmFoundationStage.Built : (FarmFoundationStage)world.foundationStage;
            bool expansionPending = Rules.HasExpansionQuest && world.expansionReady;
            bool changed = Era != world.era || Day != world.day || FarmLevel != world.farmLevel ||
                FoundationStage != foundationStage || FarmSiteId != world.farmSiteId ||
                TimberDelivered != world.timberDelivered || DonatedGold != world.donatedGold ||
                DonatedPotatoes != world.donatedItems || FarmUpgradePending != expansionPending ||
                CharacterLimit != world.characterLimit || RequirementCharacters != requirementCharacters ||
                Legend.founders.Length != world.legend.founders.Length || Legend.recognized.Length != world.legend.recognized.Length;
            Era = world.era;
            Day = world.day;
            Minute = world.minute;
            SyncNutrition();
            LifeDay = AwaitingIncarnation ? 1 : Math.Max(1, Day - (int)(lifeStartedAt / 1440d));
            FarmLevel = world.farmLevel;
            FoundationStage = foundationStage;
            TimberDelivered = world.timberDelivered;
            FarmSiteId = world.farmSiteId;
            DonatedGold = world.donatedGold;
            DonatedPotatoes = world.donatedItems;
            FarmUpgradePending = expansionPending;
            CharacterLimit = world.characterLimit;
            RequirementCharacters = requirementCharacters;
            Legend = world.legend;
            if (FoundationStage >= FarmFoundationStage.SelectingSite && changed)
                RemoveDocument(Inventory, Rules.Foundation?.DocumentItemId);
            if (Job == JobStatus.Active && (Day != previousDay || Minute >= CurrentJobRule.End))
            {
                ExpireJob();
                changed = true;
            }
            if (ApplyPlotPlacements(world.plotPlacements) || changed)
                Version++;
        }

        internal void BeginInWorld(VillageWorldRecord world)
        {
            lifeStartedAt = world.Clock;
            nutritionAt = world.Clock;
            ApplyWorld(world);
        }

        internal bool NeedsRest => !AwaitingIncarnation && Health <= 0;

        internal bool RecoverInSharedWorld()
        {
            if (!NeedsRest)
                return false;
            Health = HealthLimit;
            RestoreStamina(Rules.CollapseEnergy);
            return Result(true, "숙소에서 깨어났습니다.");
        }
    }
}
