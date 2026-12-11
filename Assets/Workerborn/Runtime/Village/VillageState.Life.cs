using System;

namespace Workerborn
{
    public enum LifeAttribute { Strength, Dexterity, Knowledge, Grit, Digestion }

    [Serializable]
    public sealed class VillageWorldRecord
    {
        public string mapId;
        public int era = 1;
        public int clockVersion;
        public CampPhase campStage;
        public double campEstablishedAt = -1d;
        public EraProjectSave eraProject;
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
        public HomeBedClaim[] homeBedClaims = Array.Empty<HomeBedClaim>();
        public WoodcuttingLegend legend = new WoodcuttingLegend();
        public PlotPlacement[] plotPlacements = Array.Empty<PlotPlacement>();

        public double Clock => VillageCalendar.Clock(day, minute);

        internal void AddMinutes(double amount)
        {
            VillageCalendar.FromClock(Clock + amount, out day, out minute);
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
        internal const int LegacyAppearanceHistorySaveSchema = MapLayoutSaveSchema + 1;
        private const int IncarnationDepartureSaveSchema = LegacyAppearanceHistorySaveSchema + 1;
        private const int AppearanceParametersSaveSchema = IncarnationDepartureSaveSchema + 1;
        private const int ItemDyeSaveSchema = AppearanceParametersSaveSchema + 1;
        internal const int LuckyChainSaveSchema = ItemDyeSaveSchema + 1;
        internal const int StoryJourneySaveSchema = LuckyChainSaveSchema + 1;
        internal const int SunsetCalendarSaveSchema = StoryJourneySaveSchema + 1;
        public const int CurrentSaveSchema = SunsetCalendarSaveSchema;
        public const int LevelLimit = 200;
        private double lifeStartedAt;
        public bool AwaitingIncarnation { get; private set; }
        public CharacterLook? LifeLook { get; private set; }
        public LifeAppearanceChange AppearanceChange { get; private set; }
        public IncarnationDeparture Departure { get; private set; }
        public bool HasDepartedForIncarnation => AwaitingIncarnation && Departure != IncarnationDeparture.None;

        // Authored residents use the same persisted look as a player. Older
        // resident records receive their definition's look once on binding.
        internal void RememberInitialAppearance(CharacterLook look)
        {
            if (!LifeLook.HasValue)
                LifeLook = look.Validated();
        }

        private static LifeAppearanceChange CompareLooks(CharacterLook previous, CharacterLook next) =>
            previous.SameAppearance(next) ? LifeAppearanceChange.Same : LifeAppearanceChange.Different;

        private void RestoreIncarnationState(CharacterSave save)
        {
            if (save.schema >= IncarnationDepartureSaveSchema)
            {
                if (AwaitingIncarnation)
                    Departure = save.incarnationDeparture is IncarnationDeparture.KeepAppearance or IncarnationDeparture.EditAppearance
                        ? save.incarnationDeparture : IncarnationDeparture.None;
                else if (Life > 1 && LifeLook.HasValue)
                    AppearanceChange = save.appearanceChange is LifeAppearanceChange.Same or LifeAppearanceChange.Different
                        ? save.appearanceChange : LifeAppearanceChange.Unknown;
                return;
            }
            // Older saves without a known preceding look stay Unknown.
            // A version-26 save can briefly supply that look during migration.
            if (save.schema != LegacyAppearanceHistorySaveSchema || AwaitingIncarnation ||
                Life <= 1 || !LifeLook.HasValue || save.appearanceHistory == null)
                return;
            CharacterLook? previous = null;
            int last = 0;
            foreach (var span in save.appearanceHistory)
            {
                if (span.firstLife <= last || span.lastLife < span.firstLife || span.lastLife > Life)
                    return;
                if (span.firstLife <= Life - 1 && span.lastLife >= Life - 1)
                    previous = span.look;
                if (span.lastLife == Life && !span.look.SameAppearance(LifeLook.Value))
                    return;
                last = span.lastLife;
            }
            if (previous.HasValue)
                AppearanceChange = CompareLooks(previous.Value, LifeLook.Value);
        }

        internal bool TryDepartIncarnation(IncarnationDeparture route)
        {
            if (!AwaitingIncarnation || HasDepartedForIncarnation || HasVillageProgress || NeedsEraGoalFromGuide ||
                route is not (IncarnationDeparture.KeepAppearance or IncarnationDeparture.EditAppearance))
                return Result(false, "지금은 새 생으로 떠날 수 없어요.");
            Departure = route;
            return Result(true, "");
        }

        internal bool TryCancelIncarnationDeparture()
        {
            if (!AwaitingIncarnation || Departure != IncarnationDeparture.EditAppearance)
                return Result(false, "취소할 외형 편집이 없어요.");
            Departure = IncarnationDeparture.None;
            return Result(true, "구름 위로 돌아왔어요.");
        }

        public int Era { get; private set; } = 1;
        public int CharacterLimit { get; private set; }
        public int RequirementCharacters { get; private set; } = 1;
        public double WorldMinute => VillageCalendar.Clock(Day, Minute);
        public double LifeMinutes => AwaitingIncarnation ? 0 : Math.Max(0, WorldMinute - lifeStartedAt);
        public double RebirthMinutesLeft => Math.Max(0, Rules.RebirthDays * 1440d - LifeMinutes);
        public bool CanRebirth => !AwaitingIncarnation && !IsPrologue && RebirthMinutesLeft <= 0;
        public bool CanAdvanceEra => HasJourneyStory ? EraGoalProposed : FoundationStage == FarmFoundationStage.ReadyToRebirth || Rules.HasExpansionQuest && FarmUpgradePending;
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
            if (HasJourneyStory && !CanApplyEraFacilities(EraGoal))
                return Result(false, "다음 시대의 시설 배치 설정을 확인해 주세요.");
            if (HasJourneyStory)
                AdvanceStoryEra();
            else if (FoundationStage == FarmFoundationStage.ReadyToRebirth)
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
            Departure = IncarnationDeparture.None;
            AppearanceChange = LifeAppearanceChange.Unknown;
            lifeStartedAt = WorldMinute;
            LifeDay = 1;
            Level = 1;
            Experience = 0;
            AttributePoints = Strength = Dexterity = Knowledge = Grit = Digestion = 0;
            RestoreNutritionForNewLife();
            ResetNeedState();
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
                TryIncarnate(LifeLook.GetValueOrDefault().Validated());
        }

        internal static VillageState BeforeFirstLife(VillageRules rules) => new VillageState(rules) { AwaitingIncarnation = true };

        internal static VillageState CreatePlayer(VillageRules rules, CharacterLook look)
        {
            if (rules.Story != null)
            {
                var refugee = new VillageState(rules);
                refugee.StartRefugeeLife(look);
                return refugee;
            }
            var state = BeforeFirstLife(rules);
            if (!rules.GuidedIncarnation)
                state.TryIncarnate(look.Validated());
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
            if (state.HasJourneyStory && state.Journey == SoulJourney.None)
            {
                state.Journey = SoulJourney.Journey;
                state.acceptedEraGoal = state.AwaitingIncarnation ? null : state.EraGoal?.id;
            }
            bool entered = state.AwaitingIncarnation && !state.Rules.GuidedIncarnation &&
                state.TryIncarnate(state.LifeLook.GetValueOrDefault().Validated());
            learnedSoulGrowth = entered || (!state.AwaitingIncarnation && !state.IsPrologue && state.LearnSkill(SkillId.SoulGrowth));
            return state;
        }

        internal bool CanIncarnate(CharacterLook look) => AwaitingIncarnation && !HasVillageProgress && !NeedsEraGoalFromGuide;
        internal bool CanIncarnate(int selection) => CharacterLook.TryFromSelection(selection, out var look) && CanIncarnate(look);

        internal bool TryIncarnate(int selection)
        {
            if (!CharacterLook.TryFromSelection(selection, out var look))
                return Result(false, "운명의 인도자에게서 다시 환생을 준비해 주세요.");
            return TryIncarnate(look);
        }

        internal bool TryIncarnate(CharacterLook requested)
        {
            if (!CanIncarnate(requested))
                return Result(false, "운명의 인도자에게서 다시 환생을 준비해 주세요.");
            // Keeping a previous life must never discard its custom morphs.
            var look = (Departure == IncarnationDeparture.KeepAppearance && LifeLook.HasValue ? LifeLook.Value : requested).Validated();
            AppearanceChange = Life > 1 && LifeLook.HasValue
                ? CompareLooks(LifeLook.Value, look) : LifeAppearanceChange.Unknown;
            LifeLook = look;
            AwaitingIncarnation = false;
            Departure = IncarnationDeparture.None;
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
            clockVersion = VillageCalendar.ClockVersion,
            campStage = CampStage, campEstablishedAt = CampEstablishedAt, eraProject = eraProject,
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
            homeBedClaims = homeBeds,
            legend = Legend,
            plotPlacements = CapturePlotPlacements()
        };

        internal void ApplyWorld(VillageWorldRecord world)
        {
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
            UpdateLifeDay();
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
            if (Job == JobStatus.Active && !ActiveJobWindow)
            {
                ExpireJob();
                changed = true;
            }
            if (ApplyPlotPlacements(world.plotPlacements) | ApplyStoryWorld(world) | ApplyHomeBedClaims(world.homeBedClaims) | changed)
                Version++;
        }

        internal void BeginInWorld(VillageWorldRecord world)
        {
            lifeStartedAt = world.Clock;
            nutritionAt = world.Clock;
            thermalAt = world.Clock;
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
