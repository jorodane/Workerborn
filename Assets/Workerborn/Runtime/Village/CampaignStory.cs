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
        public MaterialRequirement[] materials;
        public PlotPlacement[] nextFacilities;

        internal bool IsConfigured => era > 0 && !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(title) &&
            !string.IsNullOrWhiteSpace(managerId) && CampaignStoryRules.ValidMaterials(materials, allowEmpty: false) && materials.All(row => ItemCatalog.Contains(row.itemId));
    }

    [Serializable]
    public sealed class CampaignStoryRules
    {
        public string campLeaderId, relicId;
        public string introduction, survival, search, wish, guide;
        public MaterialRequirement[] startingGoods;
        public PlotPlacement[] campFacilities;
        public int minimumSurvivalDays = 2;
        public int hungryPeopleRequired = 3;
        public EraGoalRule[] eraGoals;
        public string[] refugeeResidents;

        internal bool IsConfigured => !string.IsNullOrWhiteSpace(campLeaderId) && !string.IsNullOrWhiteSpace(relicId) &&
            campFacilities is { Length: > 0 } && campFacilities.All(p => p != null &&
                !string.IsNullOrWhiteSpace(p.plotId) && !string.IsNullOrWhiteSpace(p.facilityId)) &&
            ValidMaterials(startingGoods, allowEmpty: true) && (startingGoods == null || startingGoods.All(row => ItemCatalog.Contains(row.itemId)));

        internal EraGoalRule Goal(int era) => Array.Find(eraGoals ?? Array.Empty<EraGoalRule>(), goal =>
            goal != null && goal.era == era && goal.IsConfigured);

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
        public bool proposed;
    }

    public sealed partial class VillageState
    {
        public CampPhase CampStage { get; private set; }
        public SoulJourney Journey { get; private set; }
        public double CampEstablishedAt { get; private set; } = -1d;
        private EraProjectSave eraProject;
        private string acceptedEraGoal;
        public EraGoalRule EraGoal => Rules.Story?.Goal(Era);
        public bool HasJourneyStory => Rules.Story != null;
        public bool HasStartedJourney => Journey == SoulJourney.Journey;
        internal bool IsPrologue => HasJourneyStory && Journey is SoulJourney.Refugee or SoulJourney.CampHelper;
        internal bool IsCampSearch => CampStage is CampPhase.Searching or CampPhase.Journey;
        internal bool NeedsEraGoalFromGuide => HasJourneyStory && AwaitingIncarnation &&
            (Journey == SoulJourney.AwaitingGuide || EraGoal != null && acceptedEraGoal != EraGoal.id);
        public bool EraGoalProposed => EraGoal != null && eraProject?.goalId == EraGoal.id && eraProject.proposed && EraMaterialsDelivered;
        public bool EraMaterialsDelivered => EraGoal != null && EraGoal.materials.All(row => DeliveredFor(row.itemId) >= RequiredFor(row));
        internal bool CanBeginCampWork => IsPrologue && Journey == SoulJourney.Refugee;
        internal bool CanMakeWish => Journey == SoulJourney.CampHelper && IsCampSearch && !AwaitingIncarnation && Rules.GuidedIncarnation;
        internal bool IsCampEstablished => Rules.Story != null && Rules.Story.campFacilities.All(row => FacilityAt(row.plotId) == row.facilityId);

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
        }

        internal bool TryAcceptCampWork(string leader)
        {
            if (!CanBeginCampWork || leader != Rules.Story.campLeaderId)
                return Result(false, "지금은 캠프 준비 요청을 받을 수 없어요.");
            var inventory = Inventory.Copy();
            foreach (var row in Rules.Story.startingGoods ?? Array.Empty<MaterialRequirement>())
                if (!inventory.TryAdd(row.itemId, row.quantity))
                    return Result(false, "준비물을 받을 가방 공간이 필요해요.");
            Inventory.ReplaceWith(inventory);
            Journey = SoulJourney.CampHelper;
            CheckCampConstruction();
            return Result(true, "캠프 마련을 돕기 시작했어요.");
        }

        private void CheckCampConstruction()
        {
            if (CampStage == CampPhase.Establish && IsCampEstablished)
            {
                CampStage = CampPhase.Survival;
                CampEstablishedAt = WorldMinute;
                Version++;
            }
        }

        internal bool CanObserveCampShortage => HasJourneyStory && CampStage == CampPhase.Survival &&
            CampEstablishedAt >= 0d && WorldMinute >= CampEstablishedAt + Math.Max(1, Rules.Story.minimumSurvivalDays) * 1440d;

        internal bool TryObserveCampShortage(int hungryPeople)
        {
            if (!CanObserveCampShortage || hungryPeople < Math.Max(1, Rules.Story.hungryPeopleRequired))
                return false;
            CampStage = CampPhase.Searching;
            return Result(true, "모두의 식량이 부족해졌어요. 캠프 밖에서 다른 먹을 것을 찾아보세요.");
        }

        internal bool TryMakeWish(string relic)
        {
            if (!CanMakeWish || relic != Rules.Story.relicId)
                return Result(false, "아직 이 소원을 말할 때가 아니에요.");
            CampStage = CampPhase.Journey;
            Journey = SoulJourney.AwaitingGuide;
            RebirthPersonalLife();
            return Result(true, "눈부신 빛이 당신을 감쌉니다.");
        }

        internal bool TryReceiveEraGoal()
        {
            if (!NeedsEraGoalFromGuide)
                return Result(false, "이미 이번 생의 인도를 받았어요.");
            Journey = SoulJourney.Journey;
            acceptedEraGoal = EraGoal?.id;
            bool learned = LearnSkill(SkillId.SoulGrowth);
            return Result(true, (learned ? "영혼의 성장을 배웠어요. " : "") +
                (EraGoal != null ? "시대 목표: " + EraGoal.title : "다음 생을 준비하세요."));
        }

        internal int RequiredFor(MaterialRequirement row) => (int)Math.Min(int.MaxValue,
            (long)row.quantity * Math.Max(1, RequirementCharacters));

        internal int DeliveredFor(string item) => eraProject?.goalId == EraGoal?.id ?
            eraProject?.delivered?.FirstOrDefault(row => row != null && row.itemId == item)?.quantity ?? 0 : 0;

        internal bool CanContributeEraGoal => HasStartedJourney && !AwaitingIncarnation && EraGoal != null &&
            EraGoal.materials.Any(row => DeliveredFor(row.itemId) < RequiredFor(row) && Inventory.AvailableCount(row.itemId) > 0);

        internal bool TryContributeEraGoal(string manager)
        {
            var goal = EraGoal;
            if (!CanContributeEraGoal || goal.managerId != manager)
                return Result(false, "지금 전달할 시대 목표 재료가 없어요.");
            var inventory = Inventory.Copy();
            var delivered = new List<MaterialRequirement>();
            foreach (var row in goal.materials)
            {
                int previous = DeliveredFor(row.itemId);
                int quantity = Math.Min(Math.Max(0, RequiredFor(row) - previous), inventory.AvailableCount(row.itemId));
                if (quantity > 0 && !inventory.TryRemove(row.itemId, quantity))
                    return Result(false, "준비한 물품을 확인해 주세요.");
                delivered.Add(new MaterialRequirement { itemId = row.itemId, quantity = previous + quantity });
            }
            Inventory.ReplaceWith(inventory);
            eraProject = new EraProjectSave { goalId = goal.id, delivered = delivered.ToArray() };
            return Result(true, EraMaterialsDelivered ? "필요한 물품을 모두 마련했어요. 다음 시대를 건의할 수 있습니다." : "준비한 물품을 전달했어요.");
        }

        internal bool TryProposeEraGoal(string manager)
        {
            if (!HasStartedJourney || AwaitingIncarnation || EraGoal == null || EraGoal.managerId != manager || EraGoalProposed)
                return Result(false, "지금은 시대 건의를 할 수 없어요.");
            if (!CanApplyEraFacilities(EraGoal))
                return Result(false, "다음 시대의 시설 배치 설정을 확인해 주세요.");
            if (!EraMaterialsDelivered)
            {
                bool enough = EraGoal.materials.All(row => Inventory.AvailableCount(row.itemId) >=
                    Math.Max(0, RequiredFor(row) - DeliveredFor(row.itemId)));
                if (!enough || !TryContributeEraGoal(manager))
                    return Result(false, "시대 목표에 필요한 물품을 먼저 마련해 주세요.");
            }
            eraProject = new EraProjectSave { goalId = eraProject.goalId, delivered = eraProject.delivered, proposed = true };
            return Result(true, "건의가 받아들여졌어요. 시대 환생으로 다음 시대를 시작할 수 있습니다.");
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
            if (save.schema < StoryJourneySaveSchema || save.campStage == CampPhase.None)
            {
                // Existing camps were already built. Never restart their
                // owners' lives or ask them to pay for those facilities again.
                CampStage = CampPhase.Journey;
                CampEstablishedAt = -1d;
                foreach (var row in Rules.Story.campFacilities)
                    if (FacilityAt(row.plotId) == null && Rules.BuildPlots.ContainsKey(row.plotId))
                        RecordPlotPlacement(row.plotId, row.facilityId);
                return;
            }
            CampStage = Enum.IsDefined(typeof(CampPhase), save.campStage) ? save.campStage : CampPhase.Establish;
            Journey = Enum.IsDefined(typeof(SoulJourney), save.journey) ? save.journey : SoulJourney.None;
            CampEstablishedAt = double.IsFinite(save.campEstablishedAt) ? Math.Clamp(save.campEstablishedAt, -1d, WorldMinute) : -1d;
            acceptedEraGoal = save.acceptedEraGoal;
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
            return new EraProjectSave { goalId = goal.id, delivered = rows.ToArray(), proposed = value.proposed };
        }

        private bool ApplyStoryWorld(VillageWorldRecord world)
        {
            if (!HasJourneyStory)
                return false;
            CampPhase nextStage = world.campStage == CampPhase.None ? CampPhase.Journey : world.campStage;
            bool changed = CampStage != nextStage || CampEstablishedAt != world.campEstablishedAt;
            bool projectChanged = eraProject?.goalId != world.eraProject?.goalId || eraProject?.proposed != world.eraProject?.proposed;
            if (!projectChanged && world.eraProject?.delivered != null)
                projectChanged = world.eraProject.delivered.Any(row => row != null && DeliveredFor(row.itemId) != row.quantity);
            CampStage = nextStage;
            CampEstablishedAt = world.campEstablishedAt;
            if (projectChanged || eraProject?.goalId != EraGoal?.id && eraProject != null)
                eraProject = NormalizeEraProject(world.eraProject);
            return changed || projectChanged;
        }
    }
}
