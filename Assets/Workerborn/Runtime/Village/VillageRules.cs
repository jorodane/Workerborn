using System;
using System.Collections.Generic;

namespace Workerborn
{
    public sealed class JobTier
    {
        public int RequiredCompletions;
        public int Quantity;
        public int Gold;
        public int Experience;
        public string RewardItemId;
        public int RewardItemCount;
        public JobTier(int required, int quantity, int gold, int experience, string rewardItemId = null, int rewardItemCount = 0)
        {
            RequiredCompletions = required; Quantity = quantity; Gold = gold; Experience = experience;
            RewardItemId = rewardItemId; RewardItemCount = rewardItemCount;
        }
    }

    internal sealed class PartTimeJobRule
    {
        internal string Id, Title, Description, ItemId, DocumentItemId;
        internal int Importance = 60;
        internal int Start = 480, End = 1080;
        internal JobTier[] Tiers = Array.Empty<JobTier>();
        internal int ExtraQuantity, ExtraGold, ExtraExperience;
        internal bool RequiresFoundation;

        internal bool IsConfigured => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Title) &&
            ItemCatalog.Contains(ItemId) && Start >= 0 && Start < 1440 && End >= 0 && End <= 1440 && Start != End && Tiers is { Length: > 0 } &&
            (string.IsNullOrEmpty(DocumentItemId) || ItemCatalog.Contains(DocumentItemId)) &&
            Array.TrueForAll(Tiers, tier => tier != null && tier.Quantity > 0 && tier.Gold >= 0 &&
                tier.Experience >= 0 && tier.RewardItemCount >= 0 &&
                (tier.RewardItemCount == 0 || ItemCatalog.Contains(tier.RewardItemId)));

        internal bool IsAvailable(VillageState state) => !RequiresFoundation || state.FarmAvailable;
        internal bool IsOpen(VillageState state) => IsAvailable(state) && TryScheduleDay(state.Day, state.Minute, out _);
        internal bool TryScheduleDay(int day, float minute, out int scheduledDay) =>
            VillageCalendar.TryGetScheduleDay(day, minute, Start, End, out scheduledDay);
        internal int ScheduleDay(VillageState state) => TryScheduleDay(state.Day, state.Minute, out int day) ? day : state.Day;
        internal bool HasEnded(VillageState state) => !TryScheduleDay(state.Day, state.Minute, out _) &&
            state.WorldMinute >= VillageCalendar.ScheduleEnd(state.Day, Start, End);
    }

    public sealed class FarmFoundationRules
    {
        internal int Importance = 120;
        public string Title;
        public string Description;
        public string TimberItemId;
        public int TimberCount;
        public string DocumentItemId;
        public int RewardGold;
        public int RewardAP;
        public int RewardExperience;
    }

    public sealed class VillageRules
    {
        public SeasonalCalendarRules Calendar = new SeasonalCalendarRules();
        public CharacterNeedsRules Needs = new CharacterNeedsRules();
        public CampaignStoryRules Story;
        public KitchenRules Kitchen;
        internal readonly Dictionary<int, string> FavouriteFoods = new();
        internal Func<float, float, bool> OutdoorGround;
        public WorldMilestone[] WorldProgress = Array.Empty<WorldMilestone>();
        public IgnitionRecipe[] IgnitionRecipes = Array.Empty<IgnitionRecipe>();
        internal readonly Dictionary<string, IgnitionFacilityRule> IgnitionFacilities = new(StringComparer.Ordinal);
        internal IgnitionRecipe Recipe(string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (var recipe in IgnitionRecipes)
                    if (recipe != null && recipe.id == id && recipe.Valid)
                        return recipe;
            return null;
        }
        internal (float X, float Z)? CampJoinPoint;
        internal readonly List<FirePoint> CampRestSites = new();
        internal Func<float, float, float> SnowRetention;
        internal string FirstWalkId;
        internal readonly Dictionary<string, QuestWalkRule> Walks = new(StringComparer.Ordinal);
        internal readonly List<Func<VillageState, bool>> ClockPauseConditions = new();

        // Content can address a unique resident by definition. Saves, network
        // packets and interactions always retain the individual instance ID.
        private readonly Dictionary<string, string> residents = new Dictionary<string, string>(StringComparer.Ordinal);
        internal void RegisterResident(string definition, string instance)
        {
            if (string.IsNullOrWhiteSpace(definition))
                return;
            if (string.IsNullOrWhiteSpace(instance))
                instance = definition;
            if (residents.TryGetValue(definition, out string previous) && previous != instance)
                residents[definition] = null; // Repeated roles require an explicit instance ID.
            else
                residents[definition] = instance;
        }

        internal string ResidentId(string reference) =>
            reference != null && residents.TryGetValue(reference, out string instance) ? instance ?? reference : reference;

        internal readonly Dictionary<string, PlotFootprint> BuildPlots = new Dictionary<string, PlotFootprint>();
        internal readonly Dictionary<string, string> InitialPlotFacilities = new Dictionary<string, string>();
        internal readonly Dictionary<string, HomeBedRule> HomeBeds = new Dictionary<string, HomeBedRule>(StringComparer.Ordinal);
        internal PlotFacilityRule[] PlotFacilities = Array.Empty<PlotFacilityRule>();

        internal PlotFacilityRule FindFacility(string id)
        {
            foreach (var facility in PlotFacilities)
                if (facility != null && facility.Id == id)
                    return facility;
            return null;
        }

        private readonly SkillProgression[] skills = new SkillProgression[SkillProgression.SlotCount];
        public SkillProgression Skill(SkillId id) => skills[(int)id] ?? SkillProgression.Default(id);
        public void SetSkill(SkillProgression skill) => skills[(int)skill.Id] = skill;

        public float MinutesPerSecond = 2f;
        internal string MapId;
        public int InitialDay = 1;
        public int InitialMinute = VillageCalendar.DayStartMinute;
        public bool GuidedIncarnation;
        public int WakeMinute = 360;
        public int RoomPrice = 1000;
        public int FreeRestEnergy = 70;
        public int CollapseEnergy = 45;
        public float StaminaRecoveryPerSecond = 2f;
        public float SeatedRecoveryMultiplier = 2.5f;
        public NutritionRules Nutrition = new NutritionRules();
        public int RebirthDays = SeasonalCalendarRules.BrightDays;
        public int LegendFoundingTimber;
        public int LegendTrialTimber;
        public int LegendMaturationDays = SeasonalCalendarRules.BrightDays;
        internal int LegendFoundingImportance = 20;
        internal int LegendTrialImportance = 30;
        public string LegendRewardItem;
        public int HealthPerLevel = 2;
        public int StaminaPerLevel = 1;
        public int ExpansionRewardGold;
        public int ExpansionRewardAP;
        public int ExpansionRewardExperience;
        public int APPerLevel = 2;
        public int HarvestExperience = 8;
        public int HarvestEnergy = 5;
        public float LuckyChainRadius = 5f;
        public float LuckyChainStepSeconds = .15f;
        private PartTimeJobRule primaryJob = new PartTimeJobRule();
        private readonly Dictionary<string, PartTimeJobRule> additionalJobs = new Dictionary<string, PartTimeJobRule>(StringComparer.Ordinal);

        internal PartTimeJobRule DefaultJob => primaryJob.IsConfigured ? primaryJob : null;
        internal PartTimeJobRule FindJob(string id)
        {
            if (string.IsNullOrEmpty(id) || id == primaryJob.Id)
                return DefaultJob;
            return additionalJobs.TryGetValue(id, out var job) ? job : null;
        }

        internal IEnumerable<PartTimeJobRule> Jobs
        {
            get
            {
                if (DefaultJob != null)
                    yield return DefaultJob;
                foreach (var job in additionalJobs.Values)
                    yield return job;
            }
        }

        internal void RegisterJob(PartTimeJobRule job)
        {
            if (!job.IsConfigured || FindJob(job.Id) != null)
                return;
            if (DefaultJob == null)
                primaryJob = job;
            else
                additionalJobs.Add(job.Id, job);
        }

        public string JobId { get => primaryJob.Id; set => primaryJob.Id = value; }
        public string JobTitle { get => primaryJob.Title; set => primaryJob.Title = value; }
        internal int JobQuestImportance { get => primaryJob.Importance; set => primaryJob.Importance = value; }
        public string JobDescription { get => primaryJob.Description; set => primaryJob.Description = value; }
        public string JobItemId { get => primaryJob.ItemId; set => primaryJob.ItemId = value; }
        public string JobDocumentItemId { get => primaryJob.DocumentItemId; set => primaryJob.DocumentItemId = value; }
        public int JobStart { get => primaryJob.Start; set => primaryJob.Start = value; }
        public int JobEnd { get => primaryJob.End; set => primaryJob.End = value; }
        public JobTier[] JobTiers { get => primaryJob.Tiers; set => primaryJob.Tiers = value; }
        public int WorldJobQuantity { get => primaryJob.ExtraQuantity; set => primaryJob.ExtraQuantity = value; }
        public int WorldJobGold { get => primaryJob.ExtraGold; set => primaryJob.ExtraGold = value; }
        public int WorldJobExperience { get => primaryJob.ExtraExperience; set => primaryJob.ExtraExperience = value; }
        internal bool JobRequiresFoundation { get => primaryJob.RequiresFoundation; set => primaryJob.RequiresFoundation = value; }
        internal bool HasIntroQuest => !string.IsNullOrWhiteSpace(IntroTitle);
        public string IntroTitle;
        internal int IntroQuestImportance = 110;
        public string IntroDescription;
        public int IntroRequiredJobs = 1;
        public int IntroGold = 3000;
        public int IntroAP = 2;
        public int IntroExperience = 15;
        internal bool HasExpansionQuest => !string.IsNullOrWhiteSpace(ExpansionTitle);
        public string ExpansionTitle;
        internal int ExpansionQuestImportance = 100;
        public string ExpansionDescription;
        public int DonationGold = 10000;
        public int DonationItems = 20;
        public string DonationItemId;
        public int DonationGoldStep = 2500;
        public int DonationItemStep = 5;
        public int ExpandedStage = 2;
        public FarmFoundationRules Foundation;
    }
}
