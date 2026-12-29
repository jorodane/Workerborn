using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    public enum CampPhase { None, Establish, Survival, Searching, Journey }
    public enum SoulJourney { None, Refugee, CampHelper, AwaitingGuide, Journey }

    [Serializable]
    public sealed class MaterialRequirement
    {
        public string itemId;
        public int quantity = 1;
    }

    [Serializable]
    public sealed class EraGoalRule
    {
        public string id, title, description, proposal, managerId;
        public int era = 1;
        public int yearsToNextEra = 1;
        public bool workshop;
        public int commissionGold;
        public string materialSite;
        internal bool Commission => commissionGold > 0;
        internal WorkSite Site => Enum.TryParse<WorkSite>(materialSite, out var site) ? site : default;
        internal int Cost(int population) => (int)Math.Min(int.MaxValue, (long)commissionGold * Math.Max(1, population));
        public MaterialRequirement[] materials;
        public PlotPlacement[] nextFacilities;

        internal bool IsConfigured => era > 0 && !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(title) &&
            !string.IsNullOrWhiteSpace(managerId) && materials != null && commissionGold >= 0 &&
            (!Commission || workshop && Site is WorkSite.Trail or WorkSite.HarbourYard && materials.Length > 0 &&
                materials.All(row => row != null && row.itemId != ItemIds.Gold)) && (materials.Length == 0 ? workshop :
                CampaignStoryRules.ValidMaterials(materials, allowEmpty: false) && materials.All(row => ItemCatalog.Contains(row.itemId)));
    }

    [Serializable]
    public sealed class CampaignStoryRules
    {
        public string campLeaderId, relicId, campArrivalQuestId;
        public string introduction, survival, search, wish, guide;
        public string[] refugeeOutfit;
        public MaterialRequirement[] startingGoods;
        public PlotPlacement[] campFacilities = Array.Empty<PlotPlacement>();
        public string campFireRecipe;
        public string fuelGatheringHint;
        public string gatherFuel, teachIgnition, guideIgnition, teachAfterArrival, joinRequest;
        public string campWorkRequires, searchRequires;
        public string supperIngredient, requestFood, supperReady;
        public int supperQuantity, supperServings;
        public string supperDish;
        public float fireRadius = 1.25f;
        public FirePoint[] fireSites;
        public int firstRebirthYears;
        public int minimumSurvivalDays = 2;
        public int hungryPeopleRequired = 3;
        public EraGoalRule[] eraGoals;
        public string[] refugeeResidents;

        internal bool IsConfigured => !string.IsNullOrWhiteSpace(campLeaderId) && !string.IsNullOrWhiteSpace(relicId) &&
            (campFacilities is { Length: > 0 } || !string.IsNullOrWhiteSpace(campFireRecipe) && fireRadius > 0 && fireSites is { Length: > 0 }) &&
            campFacilities != null && campFacilities.All(p => p != null &&
                !string.IsNullOrWhiteSpace(p.plotId) && !string.IsNullOrWhiteSpace(p.facilityId)) &&
            ValidMaterials(startingGoods, allowEmpty: true) && (startingGoods == null || startingGoods.All(row => ItemCatalog.Contains(row.itemId)));

        internal EraGoalRule Goal(int era)
        {
            foreach (var goal in eraGoals ?? Array.Empty<EraGoalRule>())
                if (goal != null && goal.era == era && goal.IsConfigured) return goal;
            return null;
        }

        internal static bool ValidMaterials(MaterialRequirement[] rows, bool allowEmpty)
        {
            if (rows == null || rows.Length == 0)
                return allowEmpty;
            var unique = new HashSet<string>();
            return rows.All(row => row != null && !string.IsNullOrWhiteSpace(row.itemId) && row.quantity > 0 &&
                row.quantity <= 1000000 && unique.Add(row.itemId));
        }
    }

    [Serializable]
    public sealed class EraProjectSave
    {
        public string goalId;
        public MaterialRequirement[] delivered = Array.Empty<MaterialRequirement>();
        public int paidGold;
        public bool proposed;
    }

    public sealed partial class VillageState
    {
        public CampPhase CampStage { get; private set; }
        public SoulJourney Journey { get; private set; }
        public double CampEstablishedAt { get; private set; } = -1d;
        private bool campClearingFound;
        private EraProjectSave eraProject;
        private string acceptedEraGoal;
        public EraGoalRule EraGoal => Rules.Story?.Goal(Era);
        public bool HasJourneyStory => Rules.Story != null;
        public bool HasStartedJourney => Journey == SoulJourney.Journey;
        internal bool IsPrologue => HasJourneyStory && Journey is SoulJourney.Refugee or SoulJourney.CampHelper;
        internal bool IsCampSearch => string.IsNullOrEmpty(Rules.Story?.searchRequires)
            ? CampStage is CampPhase.Searching or CampPhase.Journey : HasWorldProgress(Rules.Story.searchRequires);
        internal bool NeedsEraGoalFromGuide => HasJourneyStory && AwaitingIncarnation &&
            (Journey == SoulJourney.AwaitingGuide || acceptedEraGoal != EraGoal?.id);
        public bool EraGoalProposed => EraGoal != null && eraProject?.goalId == EraGoal.id && eraProject.proposed && EraMaterialsDelivered && (!EraGoal.Commission || PaidGold >= ProjectCost);
        public bool EraMaterialsDelivered => EraGoal != null && EraGoal.materials.All(row => DeliveredFor(row.itemId) >= RequiredFor(row));
        private bool CampIsOperating => CampStage is CampPhase.Survival or CampPhase.Searching or CampPhase.Journey;
        internal bool CampClearingFound => campClearingFound || CampIsOperating || FinishedWalk(Rules.Story?.campArrivalQuestId);
        internal bool CampArrivalComplete => Journey != SoulJourney.Refugee ||
            (string.IsNullOrEmpty(Rules.Story?.campWorkRequires)
                ? string.IsNullOrEmpty(Rules.Story?.campArrivalQuestId) || CampClearingFound
                : HasWorldProgress(Rules.Story.campWorkRequires));
        internal bool CampConstructionSiteVisible(string plot) => !HasJourneyStory || CampIsOperating || Journey != SoulJourney.Refugee ||
            !Rules.Story.campFacilities.Any(placement => placement.plotId == plot);
        internal bool IsRefugeePartyBeforeCamp(string residentId) => CampStage == CampPhase.Establish &&
            Rules.Story?.refugeeResidents?.Contains(residentId) == true;
        internal bool CanBeginCampWork => IsPrologue && Journey == SoulJourney.Refugee && CampArrivalComplete;
        internal bool ReturningFromEra => HasStartedJourney && AwaitingIncarnation && acceptedEraGoal != null && acceptedEraGoal != EraGoal?.id;
        internal bool HasEraQuest => HasStartedJourney && EraGoal != null && acceptedEraGoal == EraGoal.id;
        internal int EraRemainingFor(MaterialRequirement row) => Math.Max(0, RequiredFor(row) - DeliveredFor(row.itemId));
        internal bool CanSubmitEraGoal => HasEraQuest && !AwaitingIncarnation && !EraGoalProposed &&
            (!EraGoal.workshop || Rules.Story.Goal(Era + 1) != null && Town?.Finished == true) &&
            (EraGoal.Commission ? Commissioned && EraMaterialsDelivered && SpendableGold >= ProjectBalance :
                EraGoal.materials.All(row => Inventory.AvailableCount(row.itemId) >= EraRemainingFor(row)));
        internal bool CanMakeWish => Journey == SoulJourney.CampHelper && IsCampSearch && !AwaitingIncarnation && Rules.GuidedIncarnation;
        internal bool IsCampEstablished => Rules.Story != null &&
            (string.IsNullOrEmpty(Rules.Story.campFireRecipe) || CampFireLit) &&
            Rules.Story.campFacilities.All(row => FacilityAt(row.plotId) == row.facilityId);

        private void InitializeStory()
        {
            if (HasJourneyStory)
                CampStage = CampPhase.Establish;
        }

        private void StartRefugeeLife(CharacterLook look)
        {
            Journey = SoulJourney.Refugee;
            AwaitingIncarnation = false;
            LifeLook = look.Validated();
            LastGuideLife = 0;
            DressNewArrival();
        }

        // Called only for a new life. Loading must preserve an unequipped slot.
        private void DressNewArrival()
        {
            foreach (string id in Rules.Story.refugeeOutfit ?? Array.Empty<string>())
            {
                var item = ItemCatalog.Get(id);
                if (item.EquipmentSlot is not (EquipmentSlot.Body or EquipmentSlot.Legs or EquipmentSlot.Feet or
                    EquipmentSlot.Hands or EquipmentSlot.Head or EquipmentSlot.Waist or EquipmentSlot.Outerwear) ||
                    equipment.ContainsKey(item.EquipmentSlot))
                    throw new ArgumentException($"Invalid starting garment {id}.");
                SetEquippedItem(item.EquipmentSlot, item);
            }
        }

        internal bool TryAcceptCampWork(string leader)
        {
            if (!CanBeginCampWork || leader != Rules.Story.campLeaderId)
                return Result(false, "지금은 캠프 준비 요청을 받을 수 없다.");
            var inventory = Inventory.Copy();
            foreach (var row in Rules.Story.startingGoods ?? Array.Empty<MaterialRequirement>())
                if (!inventory.TryAdd(row.itemId, row.quantity))
                    return Result(false, "준비물을 받을 가방 공간이 필요하다.");
            Inventory.ReplaceWith(inventory);
            Journey = SoulJourney.CampHelper;
            CheckCampConstruction();
            return Result(true, NeedsCampFire ? null : "캠프 마련을 돕기 시작했다.", announce: false);
        }

        private void CheckCampConstruction()
        {
            if (CampStage == CampPhase.Establish && IsCampEstablished)
            {
                CampStage = CampPhase.Survival;
                CampEstablishedAt = WorldMinute;
                if (Rules.Story.supperQuantity > 0 && ItemCatalog.Contains(Rules.Story.supperIngredient))
                    Supper = CampSupper.ReportFire;
                Version++;
            }
        }

        internal bool CanObserveCampShortage => !ExtendedCamp && HasJourneyStory && CampStage == CampPhase.Survival &&
            CampEstablishedAt >= 0d && WorldMinute >= CampEstablishedAt + Math.Max(1, Rules.Story.minimumSurvivalDays) * 1440d;

        internal bool TryObserveCampShortage(int hungryPeople)
        {
            if (!CanObserveCampShortage || hungryPeople < Math.Max(1, Rules.Story.hungryPeopleRequired))
                return false;
            CampStage = CampPhase.Searching;
            return Result(true, "모두의 식량이 부족해졌다. 캠프 밖에서 다른 먹을 것을 찾아보자.");
        }

        internal bool TryMakeWish(string relic)
        {
            if (!CanMakeWish || relic != Rules.Story.relicId)
                return Result(false, "아직 이 소원을 말할 때가 아니다.");
            if (ExtendedCamp && CampStage == CampPhase.Searching)
            {
                Day = (int)Math.Min(int.MaxValue / 2, (long)Day + Math.Clamp(Rules.Story.firstRebirthYears, 1, 10) * Rules.Calendar.DaysPerYear);
                BeginEraSupplies(Era);
            }
            CampStage = CampPhase.Journey;
            Journey = SoulJourney.AwaitingGuide;
            RebirthPersonalLife();
            return Result(true, "눈부신 빛이 온몸을 감싼다.");
        }

        internal bool TryReceiveEraGoal()
        {
            if (!NeedsEraGoalFromGuide)
                return Result(false, "이미 이번 생의 인도를 받았다.");
            Journey = SoulJourney.Journey;
            acceptedEraGoal = EraGoal?.id;
            EnsureTown();
            bool learned = LearnSkill(SkillId.SoulGrowth);
            return Result(true, (learned ? "영혼의 성장을 배웠다. " : "") +
                (EraGoal != null ? "시대 목표: " + EraGoal.title : "다음 생을 준비하자."));
        }

        internal int RequiredFor(MaterialRequirement row) => (int)Math.Min(int.MaxValue,
            (long)row.quantity * Math.Max(1, RequirementCharacters));

        internal int DeliveredFor(string item) => eraProject?.goalId == EraGoal?.id ?
            eraProject?.delivered?.FirstOrDefault(row => row != null && row.itemId == item)?.quantity ?? 0 : 0;

        // The old contribution action is kept as an alias for saved/legacy UI
        // callers, but it no longer commits a partial payment.
        internal bool CanContributeEraGoal => CanSubmitEraGoal;
        internal bool TryContributeEraGoal(string manager) => TryProposeEraGoal(manager);

        internal bool TryProposeEraGoal(string manager)
        {
            var goal = EraGoal;
            if (!CanSubmitEraGoal || goal.managerId != manager)
                return Result(false, "시대 목표에 필요한 물품을 모두 마련하자.");
            if (!CanApplyEraFacilities(goal))
                return Result(false, "다음 시대의 시설 배치 설정을 확인하자.");
            var inventory = Inventory.Copy();
            if (goal.Commission && ProjectBalance > 0 && !inventory.TryRemove(ItemIds.Gold, ProjectBalance))
                return Result(false, "공사 잔금이 모자란다.");
            foreach (var row in goal.materials)
            {
                int remaining = EraRemainingFor(row);
                if (remaining > 0 && !inventory.TryRemove(row.itemId, remaining))
                    return Result(false, "준비한 물품을 확인하자.");
            }
            Inventory.ReplaceWith(inventory);
            eraProject = new EraProjectSave
            {
                goalId = goal.id, proposed = true, paidGold = ProjectCost,
                delivered = goal.materials.Select(row => new MaterialRequirement
                { itemId = row.itemId, quantity = Math.Max(RequiredFor(row), DeliveredFor(row.itemId)) }).ToArray()
            };
            return Result(true, goal.workshop ? "마을의 다음 계획을 모이라에게 맡겼다." : "준비한 물품을 모두 전달하고 시대 목표를 완료했다.");
        }

        private bool CanApplyEraFacilities(EraGoalRule goal)
        {
            foreach (var row in goal.nextFacilities ?? Array.Empty<PlotPlacement>())
            {
                if (row == null || !Rules.BuildPlots.TryGetValue(row.plotId, out var plot) || plot.FirstEra > Era + 1 ||
                    Rules.FindFacility(row.facilityId) is not PlotFacilityRule facility || !plot.Contains(facility.Footprint))
                    return false;
                string current = FacilityAt(row.plotId);
                if (current != null && current != row.facilityId && Rules.FindFacility(current)?.Replaceable != true)
                    return false;
            }
            return true;
        }

        // Changing eras is a world event. Reincarnating in the same era leaves everyone's stores alone.
        private void BeginEraSupplies(int era)
        {
            fires = Array.Empty<HeatSource>();
            var next = Camp.Next();
            next.venison = next.mushrooms = next.meals = 0;
            next.nextFuel = next.nextDinner = 0;
            next.settlement = Rules.Story?.Goal(era)?.workshop == true
                ? Settlement.Start(era, Camp.settlement, WorldMinute) : null;
            Camp = next;
        }

        private void AdvanceStoryEra()
        {
            var goal = EraGoal;
            foreach (var row in goal.nextFacilities ?? Array.Empty<PlotPlacement>())
                RecordPlotPlacement(row.plotId, row.facilityId);
            int elapsed = Math.Clamp(goal.yearsToNextEra, 0, 10) * Rules.Calendar.DaysPerYear;
            Day = (int)Math.Min(int.MaxValue / 2, (long)Day + elapsed);
            eraProject = null;
        }

        private void RestoreStory(CharacterSave save)
        {
            if (!HasJourneyStory)
                return;
            CampStage = Enum.IsDefined(typeof(CampPhase), save.campStage) ? save.campStage : CampPhase.Establish;
            Journey = Enum.IsDefined(typeof(SoulJourney), save.journey) ? save.journey : SoulJourney.None;
            campClearingFound = save.campClearingFound;
            Camp = save.campProjects is { Valid: true } ? save.campProjects : new CampProjects();
            CampEstablishedAt = double.IsFinite(save.campEstablishedAt) ? Math.Clamp(save.campEstablishedAt, -1d, WorldMinute) : -1d;
            acceptedEraGoal = save.acceptedEraGoal;
            if (EraGoal?.workshop == true && (Era == 1 && acceptedEraGoal == "cultivate-food" ||
                Era == 2 && acceptedEraGoal == "cultivate-more" || Era == 3 && HasStartedJourney && !AwaitingIncarnation))
                acceptedEraGoal = EraGoal.id;
            EnsureTown();
            eraProject = NormalizeEraProject(save.eraProject);
            CheckCampConstruction();
        }

        private EraProjectSave NormalizeEraProject(EraProjectSave value)
        {
            var goal = EraGoal;
            if (goal == null || value?.goalId != goal.id)
                return null;
            var rows = new List<MaterialRequirement>();
            foreach (var row in goal.materials)
            {
                var saved = value.delivered?.FirstOrDefault(entry => entry != null && entry.itemId == row.itemId);
                rows.Add(new MaterialRequirement { itemId = row.itemId, quantity = Math.Max(0, saved?.quantity ?? 0) });
            }
            return new EraProjectSave { goalId = goal.id, delivered = rows.ToArray(), proposed = value.proposed,
                paidGold = Math.Max(0, value.paidGold) };
        }

        private bool ApplyStoryWorld(VillageWorldRecord world)
        {
            if (!HasJourneyStory)
                return false;
            CampPhase nextStage = world.campStage == CampPhase.None ? CampPhase.Journey : world.campStage;
            bool changed = CampStage != nextStage || CampEstablishedAt != world.campEstablishedAt ||
                world.campClearingFound && !campClearingFound;
            bool projectChanged = eraProject?.goalId != world.eraProject?.goalId || eraProject?.proposed != world.eraProject?.proposed || eraProject?.paidGold != world.eraProject?.paidGold;
            if (!projectChanged && world.eraProject?.delivered != null)
                projectChanged = world.eraProject.delivered.Any(row => row != null && DeliveredFor(row.itemId) != row.quantity);
            CampStage = nextStage;
            EnsureTown();
            CampEstablishedAt = world.campEstablishedAt;
            campClearingFound |= world.campClearingFound;
            if (projectChanged || eraProject?.goalId != EraGoal?.id && eraProject != null)
                eraProject = NormalizeEraProject(world.eraProject);
            return changed || projectChanged;
        }
    }
}
