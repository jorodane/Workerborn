using System.Linq;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        internal Transform GroundGuideRoot => effects != null ? effects.transform : transform;

        internal Rect TrackingGroundBounds
        {
            get
            {
                if (CurrentInterior != null)
                    return CurrentInterior.MapBounds;
                var terrain = GroundTerrain;
                if (terrain != null && terrain.terrainData != null)
                {
                    Vector3 origin = terrain.transform.position;
                    Vector3 size = terrain.terrainData.size;
                    return new Rect(origin.x, origin.z, size.x, size.z);
                }
                var floor = navigation != null ? navigation.GroundBox : null;
                if (floor == null)
                    return default;
                Bounds bounds = floor.bounds;
                return new Rect(bounds.min.x, bounds.min.z, bounds.size.x, bounds.size.z);
            }
        }

        internal bool CanTrackQuest(VillageQuestPage page)
        {
            var s = State;
            if (s.AwaitingIncarnation)
                return false;
            if (TryGetQuestWalkObjective(page, out var walk, out var leader) && !walk.Complete)
                return leader != null && leader.CanInteract;
            return page switch
            {
                VillageQuestPage.Neighbour => s.TownActive && s.Town.Favour != null,
                VillageQuestPage.EraGoal => s.HasEraQuest && !s.EraGoalProposed && !s.FinalChapterComplete,
                VillageQuestPage.CampShelter => s.BuildingCamp && !s.Camp.Built,
                VillageQuestPage.CampKitchen => s.BuildingCamp && !s.Camp.CookingDone,
                VillageQuestPage.CampWork => !s.BuildingCamp && s.IsPrologue && (s.CampStage == CampPhase.Establish || s.PreparingSupper || s.CampMorning || s.CanMakeWish),
                VillageQuestPage.FirstWork => s.Rules.HasIntroQuest && s.FarmAvailable && s.IntroAccepted && !s.IntroClaimed,
                VillageQuestPage.Expansion => s.ExpansionQuestActive || s.FarmUpgradePending,
                VillageQuestPage.FarmFoundation => !s.FarmAvailable,
                VillageQuestPage.TimberContract => s.TimberContractActive,
                VillageQuestPage.FarmJob => s.CurrentJobRule?.IsAvailable(s) == true && s.Job == JobStatus.Active,
                VillageQuestPage.LegendFounding => s.Rules.LegendFoundingTimber > 0 && !s.HasFoundedLegend(LegendPlayerId),
                VillageQuestPage.LegendTrial or VillageQuestPage.LegendGuidance => s.Legend.founders.Length > 0 && !s.HasProvenLegend(LegendPlayerId),
                _ => false
            };
        }

        internal WorldInteractable QuestTrackingTarget(VillageQuestPage page)
        {
            if (!CanTrackQuest(page))
                return null;
            if (TryGetQuestWalkObjective(page, out var walk, out var leader) && !walk.Complete)
                return leader;
            var s = State;
            var provider = QuestProvider(page);
            WorldInteractable TrackWork(WorkOrder task)
            {
                var resident = Shopper(s.InterviewTarget(task));
                if (resident != null && resident.CanInteract) return resident;
                if (task.Id == Milestone.Recommend && s.Town?.market is { } market)
                {
                    int shop = MarketState.Index(task.Site);
                    if (market.Serving(shop, LegendPlayerId) &&
                        Shopper(market.Visitor(shop, s.WorldMinute)) is { CanInteract: true } customer) return customer;
                }
                return TownSpot(task.Site);
            }
            switch (page)
            {
                case VillageQuestPage.Neighbour:
                    return s.Town?.Favour is { } favour ? TrackWork(favour) : null;
                case VillageQuestPage.EraGoal:
                    if (!s.HasEraQuest || s.EraGoalProposed || s.AwaitingIncarnation)
                        return null;
                    if (s.CanSubmitEraGoal) return EraManager;
                    if (s.ProjectReady)
                    {
                        if (!s.Commissioned || s.EraMaterialsDelivered) return EraManager;
                        return TownSpot(s.EraGoal.Site);
                    }
                    if (s.NextWork is { } next)
                    {
                        if (s.Era == 6 && s.Town.Past(Milestone.Chart))
                        {
                            bool onIsland = worker.StandingPosition.z > 335f;
                            if (next.Site >= WorkSite.Offshore && !onIsland) return TownSpot(WorkSite.Wharf);
                            if (next.Site == WorkSite.Wharf && onIsland) return TownSpot(WorkSite.Offshore);
                        }
                        return TrackWork(next);
                    }
                    foreach (var row in s.EraGoal.materials)
                        if (s.Inventory.AvailableCount(row.itemId) < s.EraRemainingFor(row) &&
                            HarvestTrackingTarget(row.itemId) is { } resource)
                            return resource;
                    return null;
                case VillageQuestPage.CampShelter:
                    return s.Camp.barracks ? workTarget : CampLeader;
                case VillageQuestPage.CampKitchen:
                    return KitchenTarget();
                case VillageQuestPage.CampWork:
                    if (!s.HasJourneyStory || !s.IsPrologue)
                        return null;
                    if (LightingCampFire) return null;
                    if (s.CanMakeWish) return StoryRelic;
                    if (s.MakingBeds || s.CampMorning || s.ExtendedCamp && s.CanRestAtHearth) return ProjectTarget();
                    if (s.AwaitingFireReport || s.CanReclaimFire || s.CanDeferSupper) return CampLeader;
                    if (s.PreparingSupper)
                    {
                        if (s.NeedsSupperIngredients) return HarvestTrackingTarget(s.Rules.Story.supperIngredient, requireReady: false);
                        if (!s.CanServeSupper && s.HearthIndex >= 0 && s.HearthIndex < activeFires.Count)
                            return activeFires[s.HearthIndex];
                        return CampLeader;
                    }
                    if (s.Journey == SoulJourney.Refugee)
                        return CampLeader;
                    if (s.CampFire is { } fire)
                    {
                        if (s.Inventory.AvailableCount(fire.material) < fire.quantity)
                            return HarvestTrackingTarget(fire.material);
                        return s.CanLearnIgnition ? CampLeader : null;
                    }
                    foreach (var plot in s.Rules.Story.campFacilities)
                        if (s.FacilityAt(plot.plotId) != plot.facilityId && buildPlots.TryGetValue(plot.plotId, out var site))
                            return site.GetComponentInChildren<VillagePlotSign>(true);
                    return null;
                case VillageQuestPage.FarmFoundation when s.FoundationStage == FarmFoundationStage.SelectingSite:
                    return NearestTrackingTarget(farmSites);
                case VillageQuestPage.FarmFoundation when s.FoundationStage == FarmFoundationStage.ReadyToRebirth:
                    return s.CanAdvanceEra ? FindInteraction(VillageRole.Shrine) : null;
                case VillageQuestPage.FarmFoundation:
                case VillageQuestPage.TimberContract:
                    var contract = s.Rules.Foundation;
                    return s.CanConfirmTimberDelivery || s.Inventory.Count(contract.DocumentItemId) == 0 || s.Inventory.Count(contract.TimberItemId) > 0
                        ? provider : HarvestTrackingTarget(contract.TimberItemId);
                case VillageQuestPage.FirstWork:
                    if (s.CanClaimIntroQuest)
                        return provider;
                    if (!s.JobWindowOpen)
                        return null;
                    var jobProvider = JobProvider(s.CurrentJobRule?.Id);
                    return s.Job == JobStatus.Active ? FarmJobTrackingTarget(jobProvider) : s.LastJobDay != s.CurrentJobRule.ScheduleDay(s) ? jobProvider : null;
                case VillageQuestPage.FarmJob:
                    return s.JobWindowOpen ? FarmJobTrackingTarget(provider) : null;
                case VillageQuestPage.Expansion when s.FarmUpgradePending:
                    return FindInteraction(VillageRole.Shrine);
                case VillageQuestPage.Expansion:
                    int goldNeeded = Mathf.Min(s.Rules.DonationGoldStep, s.ExpansionGoldRequired - s.DonatedGold);
                    int itemsNeeded = Mathf.Min(s.Rules.DonationItemStep, s.ExpansionItemsRequired - s.DonatedPotatoes);
                    if (s.CanConfirmExpansion || goldNeeded > 0 && s.Gold >= goldNeeded ||
                        itemsNeeded > 0 && s.Inventory.Count(s.Rules.DonationItemId) >= itemsNeeded)
                        return provider;
                    return itemsNeeded > 0 ? HarvestTrackingTarget(s.Rules.DonationItemId) : null;
                case VillageQuestPage.LegendFounding:
                    return s.CanRecordLegend(LegendPlayerId) ? FindInteraction(VillageRole.Shrine) : null;
                case VillageQuestPage.LegendTrial:
                case VillageQuestPage.LegendGuidance:
                    return s.CanProveLegend(LegendPlayerId) ? FindInteraction(VillageRole.Shrine) : null;
                default:
                    return null;
            }
        }

        internal WorldInteractable QuestMapDestination(VillageQuestPage page, out WorldInteractable trackingTarget)
        {
            trackingTarget = QuestTrackingTarget(page);
            if (trackingTarget != null || TryGetQuestWalkObjective(page, out var walk, out _) && !walk.Complete)
                return trackingTarget;

            var provider = QuestProvider(page);
            return page switch
            {
                VillageQuestPage.FirstWork when State.Job != JobStatus.Active => provider,
                VillageQuestPage.FirstWork or VillageQuestPage.FarmJob => FarmJobTrackingTarget(JobProvider(State.CurrentJobRule?.Id), requireReady: false) ?? provider,
                VillageQuestPage.Expansion when State.DonatedPotatoes < State.ExpansionItemsRequired =>
                    HarvestTrackingTarget(State.Rules.DonationItemId, requireReady: false) ?? provider,
                VillageQuestPage.Expansion => provider,
                VillageQuestPage.FarmFoundation when State.FoundationStage == FarmFoundationStage.ReadyToRebirth => FindInteraction(VillageRole.Shrine),
                VillageQuestPage.FarmFoundation when State.FoundationStage == FarmFoundationStage.CollectingTimber =>
                    HarvestTrackingTarget(State.Rules.Foundation.TimberItemId, requireReady: false) ?? provider,
                VillageQuestPage.LegendFounding or VillageQuestPage.LegendTrial => FindInteraction(VillageRole.Shrine),
                _ => null
            };
        }

        internal System.Collections.Generic.IEnumerable<(string Key, string Title, QuestNpcMark Mark)> RelatedQuests(VillageInteractable npc)
        {
            if (npc == null || npc.Definition == null || !npc.CanInteract || npc.IsRemotePlayer || State.AwaitingIncarnation)
                yield break;

            if ((State.CanSubmitEraGoal || State.ProjectReady && !State.Commissioned) && npc == EraManager)
                yield return (QuestProgress.KeyFor(VillageQuestPage.EraGoal), State.EraGoal.title, QuestNpcMark.TurnIn);

            if (State.CampMorning && !State.CanMakeWish)
            {
                string subject = SubjectId(npc);
                if (State.BuildingCamp)
                {
                    if (subject == "campcook" && !State.Camp.barracks)
                        yield return (QuestProgress.KeyFor(VillageQuestPage.CampShelter), "간이 막사 건설", QuestNpcMark.Available);
                    if (subject == "camphunter" && !State.Camp.kitchen)
                        yield return (QuestProgress.KeyFor(VillageQuestPage.CampKitchen), "야외 조리장 건설", QuestNpcMark.Available);
                }
                else if (subject == State.CampContact)
                {
                    bool waiting = State.Camp.reported ? State.Camp.logging : State.Camp.hunting;
                    bool done = State.Camp.reported ? State.Inventory.AvailableCount(ItemIds.Timber) >= CampProjects.Wood :
                        State.Inventory.AvailableCount(CampProjects.Meat) >= 2*CampProjects.Herd;
                    if (!State.Camp.installing && (!waiting || done))
                        yield return (QuestProgress.KeyFor(VillageQuestPage.CampWork), State.CampTitle,
                            waiting ? QuestNpcMark.TurnIn : QuestNpcMark.Available);
                }
            }
            var walkOffer = AvailableQuestWalk(npc);
            foreach (var quest in villageQuests)
            {
                if (quest == null)
                    continue;
                var page = quest.Page;
                if (page == VillageQuestPage.CampWork && (State.CampMorning || State.CanMakeWish)) continue;
                bool walking = TryGetQuestWalkObjective(page, out var objective, out var leader) && !objective.Complete;
                bool provider = SuppliesQuest(npc.Definition, quest) ||
                    quest.WalkAndTalk is { IsConfigured: true } route && QuestResident(route.CharacterId) is { } guide &&
                    guide.gameObject == npc.gameObject;
                if (!provider && !(walking && leader == npc))
                    continue;

                var mark = provider ? QuestProgress.MarkFor(State, page, LegendPlayerId) : QuestNpcMark.None;
                DialogueAction action = page switch
                {
                    VillageQuestPage.CampWork => State.PreparingSupper || State.CanReclaimFire ? DialogueAction.CampSurvival : DialogueAction.Ignition,
                    VillageQuestPage.FarmFoundation => DialogueAction.Foundation,
                    VillageQuestPage.FirstWork => DialogueAction.IntroQuest,
                    VillageQuestPage.Expansion => DialogueAction.Contribution,
                    _ => DialogueAction.PlainText
                };
                if ((mark != QuestNpcMark.None && FindDialogueTopic(npc, action) == null) ||
                    (mark == QuestNpcMark.TurnIn && walking))
                    mark = QuestNpcMark.None;
                if (walkOffer == quest && !State.TryGetQuestWalk(quest.Id, out _))
                    mark = QuestNpcMark.Available;

                if (QuestStatus(page) == QuestProgressStatus.Active || mark != QuestNpcMark.None)
                    yield return (QuestProgress.KeyFor(page), page == VillageQuestPage.CampWork
                        ? QuestProgress.TitleFor(State, page, LegendPlayerId) : quest.Title, mark);
            }

            if (FindDialogueTopic(npc, DialogueAction.Legend) != null)
                foreach (var page in new[] { VillageQuestPage.LegendFounding, VillageQuestPage.LegendTrial })
                    if (QuestStatus(page) == QuestProgressStatus.Active)
                        yield return (QuestProgress.KeyFor(page), QuestProgress.TitleFor(State, page, LegendPlayerId),
                            QuestProgress.MarkFor(State, page, LegendPlayerId));
        }

        internal PartTimeJobRule VisibleJobCue(VillageInteractable npc)
        {
            if (npc == null || !npc.CanInteract || npc.IsRemotePlayer || npc.Role == VillageRole.NoticeBoard ||
                !npc.TryGetComponent<CharacterActor>(out _) || FindDialogueTopic(npc, DialogueAction.Job) == null)
                return null;
            var job = JobFor(npc);
            return QuestProgress.ShowsJobClock(State, job) ? job : null;
        }

        private WorldInteractable FarmJobTrackingTarget(VillageInteractable provider, bool requireReady = true)
        {
            var job = State.CurrentJobRule;
            if (job == null)
                return null;
            return State.Inventory.Count(job.ItemId) >= State.JobRequirement ? provider : HarvestTrackingTarget(job.ItemId, requireReady);
        }

        internal System.Collections.Generic.IEnumerable<HarvestableCrop> SupperCrops()
        {
            foreach (var crop in allCrops)
                if (crop != null && crop.Definition?.ItemId == State.Rules.Story.supperIngredient &&
                    crop.isActiveAndEnabled && crop.Remaining > 0) yield return crop;
        }

        private void UpdateSupperStock()
        {
            if (State.Supper != CampSupper.Cooking) return;
            string item = State.Rules.Story.supperIngredient;
            State.CampMushroomsExhausted = !SupperCrops().Any() &&
                !pickups.Any(p => p != null && p.isActiveAndEnabled && p.ItemId == item) &&
                !localGroundDrops.Active.Any(drop => drop.itemId == item);
        }

        private WorldInteractable HarvestTrackingTarget(string item, bool requireReady = true)
        {
            WorldInteractable closest = null;
            float bestDistance = float.PositiveInfinity;
            Vector3 origin = CurrentInterior != null ? ExteriorPosition(CurrentInterior) : worker.StandingPosition;
            foreach (var crop in allCrops)
            {
                if (crop == null || !crop.isActiveAndEnabled || !crop.CanInteract || crop.Definition == null ||
                    crop.Definition.ItemId != item && !(crop is LoggingTree tree && tree.Produces(item)) || requireReady && !(crop is LoggingTree branchTree && branchTree.Produces(item)) &&
                        !CanHarvest(worker, crop, showNotice: false, requireSameMap: false))
                    continue;
                PreferCloser(crop, origin, ref closest, ref bestDistance);
            }
            foreach (var target in WorldInteractable.Active)
                if (target is MonsterInteractable animal && animal.Combat?.Loot?.Id == item)
                    PreferCloser(animal, origin, ref closest, ref bestDistance);
            return closest;
        }

        private WorldInteractable NearestTrackingTarget(VillageFarmSite[] sites)
        {
            WorldInteractable closest = null;
            float bestDistance = float.PositiveInfinity;
            Vector3 origin = CurrentInterior != null ? ExteriorPosition(CurrentInterior) : worker.StandingPosition;
            foreach (var site in sites)
                PreferCloser(site, origin, ref closest, ref bestDistance);
            return closest;
        }

        private static void PreferCloser(WorldInteractable target, Vector3 origin, ref WorldInteractable closest, ref float best)
        {
            if (target == null || !target.isActiveAndEnabled || !target.CanInteract)
                return;
            Vector3 delta = target.transform.position - origin;
            float distance = delta.x * delta.x + delta.z * delta.z;
            if (distance < best)
            {
                closest = target;
                best = distance;
            }
        }
    }
}
