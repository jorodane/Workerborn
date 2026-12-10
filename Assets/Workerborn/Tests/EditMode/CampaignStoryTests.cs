using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class CampaignStoryTests
    {
        private static PlotPlacement Placement(string plot, string facility) =>
            new PlotPlacement { plotId = plot, facilityId = facility };
        private static MaterialRequirement Material(string item, int amount) =>
            new MaterialRequirement { itemId = item, quantity = amount };

        private static VillageRules Rules()
        {
            var rules = new VillageRules
            {
                GuidedIncarnation = true,
                Calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain },
                Story = new CampaignStoryRules
                {
                    campLeaderId = "leader",
                    relicId = "relic",
                    minimumSurvivalDays = 2,
                    hungryPeopleRequired = 3,
                    refugeeResidents = new[] { "resident1", "resident2", "resident3" },
                    startingGoods = new[] { Material(ItemIds.Axe, 1), Material(ItemIds.Bread, 2) },
                    campFacilities = new[] { Placement("shelter", "tent"), Placement("kitchen", "dining") },
                    eraGoals = new[]
                    {
                        new EraGoalRule
                        {
                            id = "food", era = 1, title = "Food production", managerId = "leader",
                            materials = new[] { Material(ItemIds.Branch, 5), Material(ItemIds.Potato, 2) },
                            yearsToNextEra = 1, nextFacilities = new[] { Placement("field", "farm") }
                        },
                        new EraGoalRule
                        {
                            id = "next-food", era = 2, title = "More food", managerId = "leader",
                            materials = new[] { Material(ItemIds.Potato, 10) }, yearsToNextEra = 1
                        }
                    }
                }
            };
            var footprint = new PlotFootprint(1, 1, PlotGround.Land);
            rules.BuildPlots.Add("shelter", footprint);
            rules.BuildPlots.Add("kitchen", footprint);
            rules.BuildPlots.Add("field", new PlotFootprint(1, 1, PlotGround.Land, 2));
            rules.PlotFacilities = new[]
            {
                new PlotFacilityRule("tent", "Tent", footprint, false, new[] { Material(ItemIds.Branch, 3) }),
                new PlotFacilityRule("dining", "Dining", footprint, false, new[] { Material(ItemIds.Branch, 2) }),
                new PlotFacilityRule("farm", "Farm", footprint, true)
            };
            return rules;
        }

        private static VillageState ReachGuide(VillageRules rules)
        {
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(state.TryInstallFacility("shelter", 0), Is.True);
            Assert.That(state.TryInstallFacility("kitchen", 1), Is.True);
            var world = state.ExportWorld();
            world.day += 2;
            state.ApplyWorld(world);
            Assert.That(state.TryObserveCampShortage(3), Is.True);
            Assert.That(state.TryMakeWish("relic"), Is.True);
            return state;
        }

        private static void ReceiveAndIncarnate(VillageState state)
        {
            Assert.That(state.TryReceiveEraGoal(), Is.True);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.KeepAppearance), Is.True);
            Assert.That(state.TryIncarnate(default(CharacterLook)), Is.True);
        }

        [Test]
        public void FirstLifeNeedsActualCampConstructionAndShortageBeforeTheWish()
        {
            var rules = Rules();
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.Date.Season, Is.EqualTo(VillageSeason.Samhain));
            Assert.That(state.AwaitingIncarnation, Is.False);
            Assert.That(state.Journey, Is.EqualTo(SoulJourney.Refugee));
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(state.CanRebirth, Is.False);
            Assert.That(state.FacilityAt("shelter"), Is.Null);
            Assert.That(state.TryMakeWish("relic"), Is.False);
            Assert.That(state.TryAcceptCampWork("random"), Is.False);
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            Assert.That(state.TryAcceptCampWork("leader"), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Axe), Is.EqualTo(1));
            Assert.That(state.TryInstallFacility("shelter", 0), Is.False);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(state.TryInstallFacility("shelter", 1), Is.False);
            Assert.That(state.TryInstallFacility("shelter", 0), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Branch), Is.EqualTo(2));
            Assert.That(state.TryInstallFacility("kitchen", 1), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Branch), Is.Zero);
            Assert.That(state.CampStage, Is.EqualTo(CampPhase.Survival));
            Assert.That(state.TryObserveCampShortage(4), Is.False);
            var world = state.ExportWorld();
            world.day += 2;
            state.ApplyWorld(world);
            Assert.That(state.TryObserveCampShortage(2), Is.False);
            Assert.That(state.TryObserveCampShortage(3), Is.True);
            state = VillageState.RestorePlayer(state.Export(), rules, out _);
            Assert.That(state.CampStage, Is.EqualTo(CampPhase.Searching));
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(state.TryMakeWish("wrong relic"), Is.False);
            Assert.That(state.TryMakeWish("relic"), Is.True);
            Assert.That(state.AwaitingIncarnation, Is.True);
            Assert.That(state.Life, Is.EqualTo(2));
            Assert.That(state.Journey, Is.EqualTo(SoulJourney.AwaitingGuide));
            Assert.That(state.Inventory.Entries, Is.Empty);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.KeepAppearance), Is.False);
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            ReceiveAndIncarnate(state);
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            Assert.That(state.HasStartedJourney, Is.True);
            Assert.That(state.FacilityAt("shelter"), Is.EqualTo("tent"));
            Assert.That(state.FacilityAt("kitchen"), Is.EqualTo("dining"));
            Assert.That(state.EraGoal.id, Is.EqualTo("food"));
        }

        [Test]
        public void CampConstructionIsGatedByFindingTheClearingWithTheParty()
        {
            var rules = Rules();
            rules.Story.campArrivalQuestId = "find-clearing";
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.CampArrivalComplete, Is.False);
            Assert.That(state.TryAcceptCampWork("leader"), Is.False);
            var arrival = state.BeginQuestWalk(rules.Story.campArrivalQuestId);
            Assert.That(state.PassQuestWalkCheckpoint(arrival, 2, partyArrived: false, requirementsMet: true), Is.False);
            Assert.That(state.TryAcceptCampWork("leader"), Is.False);
            Assert.That(state.PassQuestWalkCheckpoint(arrival, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(state.CampArrivalComplete, Is.True);
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            state = VillageState.RestorePlayer(state.Export(), rules, out _);
            Assert.That(state.CampArrivalComplete, Is.True);
            var progress = new List<QuestProgress>();
            QuestProgress.Read(state, "player", "leader", "well", progress);
            Assert.That(progress.Single(quest => quest.Page == VillageQuestPage.CampWork).Objectives
                .Single(objective => objective.ItemId == ItemIds.Branch).Required, Is.EqualTo(5));
        }

        [Test]
        public void EraProposalConsumesOnlyRealMaterialsAndPreservesInstalledFacilities()
        {
            var rules = Rules();
            var state = ReachGuide(rules);
            ReceiveAndIncarnate(state);
            Assert.That(state.TryAdvanceEra(), Is.False);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 3), Is.True);
            Assert.That(state.TryContributeEraGoal("stranger"), Is.False);
            Assert.That(state.TryContributeEraGoal("leader"), Is.False);
            Assert.That(state.DeliveredFor(ItemIds.Branch), Is.Zero);
            Assert.That(state.Inventory.Count(ItemIds.Branch), Is.EqualTo(3));
            Assert.That(state.TryProposeEraGoal("leader"), Is.False);
            Assert.That(QuestProgress.MarkFor(state, VillageQuestPage.EraGoal, "player"), Is.EqualTo(QuestNpcMark.None));
            state = VillageState.RestorePlayer(state.Export(), rules, out _);
            Assert.That(state.DeliveredFor(ItemIds.Branch), Is.Zero);
            state.Inventory.TryAdd(ItemIds.Branch, 8);
            state.Inventory.TryAdd(ItemIds.Potato, 2);
            Assert.That(QuestProgress.MarkFor(state, VillageQuestPage.EraGoal, "player"), Is.EqualTo(QuestNpcMark.TurnIn));
            var progress = new List<QuestProgress>();
            QuestProgress.Read(state, "player", "farmer", "well", progress, eraManager: "leader");
            var ready = progress.Single(quest => quest.Page == VillageQuestPage.EraGoal);
            Assert.That(ready.Objectives[0].Owned, Is.EqualTo(11));
            Assert.That(ready.Objectives[0].Required, Is.EqualTo(5));
            Assert.That(ready.FinishText, Is.EqualTo("leader에게 전달"));
            Assert.That(state.TryProposeEraGoal("leader"), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Branch), Is.EqualTo(6));
            Assert.That(state.EraGoalProposed, Is.True);
            Assert.That(state.TryProposeEraGoal("leader"), Is.False);
            Assert.That(QuestProgress.MarkFor(state, VillageQuestPage.EraGoal, "player"), Is.EqualTo(QuestNpcMark.None));
            int oldDay = state.Day;
            Assert.That(state.TryAdvanceEra(), Is.True);
            Assert.That(state.Era, Is.EqualTo(2));
            Assert.That(state.Day, Is.EqualTo(oldDay + rules.Calendar.DaysPerYear));
            Assert.That(state.FacilityAt("shelter"), Is.EqualTo("tent"));
            Assert.That(state.FacilityAt("kitchen"), Is.EqualTo("dining"));
            Assert.That(state.FacilityAt("field"), Is.EqualTo("farm"));
            Assert.That(state.EraGoal.id, Is.EqualTo("next-food"));
            Assert.That(state.DeliveredFor(ItemIds.Potato), Is.Zero);
            Assert.That(state.NeedsEraGoalFromGuide, Is.True);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.KeepAppearance), Is.False);
            ReceiveAndIncarnate(state);
            Assert.That(state.CanAdvanceEra, Is.False);
        }

        [Test]
        public void ExistingCampSaveIsNotForcedToRepeatThePrologueOrPayForExistingFacilities()
        {
            var old = new VillageState().Export();
            old.schema = VillageState.LuckyChainSaveSchema;
            old.life = 3;
            old.ap = 15;
            var state = VillageState.RestorePlayer(old, Rules(), out _);
            Assert.That(state.CampStage, Is.EqualTo(CampPhase.Journey));
            Assert.That(state.Journey, Is.EqualTo(SoulJourney.Journey));
            Assert.That(state.FacilityAt("shelter"), Is.EqualTo("tent"));
            Assert.That(state.FacilityAt("kitchen"), Is.EqualTo("dining"));
            Assert.That(state.Life, Is.EqualTo(3));
            Assert.That(state.AP, Is.EqualTo(15));
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.True);
        }

        [Test]
        public void CalendarCrossesSeasonsAndKeepsDeterministicTemperature()
        {
            var calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain };
            Assert.That(calendar.DateAt(1).Title, Is.EqualTo("1년 사윈 1일"));
            Assert.That(calendar.DateAt(15).DayOfSeason, Is.EqualTo(15));
            Assert.That(calendar.DateAt(16).Title, Is.EqualTo("1년 이몰륵 1일"));
            Assert.That(calendar.DateAt(61).Title, Is.EqualTo("2년 사윈 1일"));
            Assert.That(calendar.SeasonStart(1, VillageSeason.Beltane), Is.EqualTo(31));
            Assert.That(calendar.Temperature(1, 840f), Is.GreaterThan(calendar.Temperature(1, 120f)));
            Assert.That(calendar.Temperature(31, 840f), Is.GreaterThan(calendar.Temperature(1, 840f)));
            Assert.That(calendar.Temperature(31, 840f), Is.EqualTo(calendar.Temperature(31, 840f)));
        }

        [Test]
        public void BasicAndPeriodicNeedsFollowActualActionsAndSeason()
        {
            var rules = Rules();
            rules.Calendar.festivalDemandMultiplier = 1f;
            rules.Needs.needs = new[]
            {
                new CharacterNeedRule { id = "hunger", source = NeedSource.Food },
                new CharacterNeedRule { id = "warmth", source = NeedSource.ThermalComfort, seasons = VillageSeasons.Samhain },
                new CharacterNeedRule { id = "breakfast", source = NeedSource.Meal, startMinute = 480, endMinute = 600 },
                new CharacterNeedRule { id = "reserve", source = NeedSource.ItemReserve, seasons = VillageSeasons.Samhain,
                    firstSeasonDay = 1, lastSeasonDay = 15, itemId = ItemIds.Branch, targetStock = 4 }
            };
            var state = VillageState.CreatePlayer(rules, default);
            var world = state.ExportWorld();
            world.minute = 570;
            state.ApplyWorld(world);
            state.UpdateThermalComfort(-10f, indoors: false, fire: false);
            Assert.That(state.NeedSatisfaction("warmth"), Is.LessThan(1f));
            Assert.That(state.NeedSatisfaction("breakfast"), Is.EqualTo(0f));
            Assert.That(state.NeedSatisfaction("reserve"), Is.EqualTo(0f));
            state.Inventory.TryAdd(ItemIds.Branch, 2);
            Assert.That(state.NeedSatisfaction("reserve"), Is.EqualTo(.5f));
            state.Inventory.TryAdd(ItemIds.Bread, 1);
            Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.NeedSatisfaction("breakfast"), Is.EqualTo(1f));
            var restored = VillageState.RestorePlayer(state.Export(), rules, out _);
            Assert.That(restored.ThermalComfort, Is.EqualTo(state.ThermalComfort));
            world.day = 16;
            world.minute = 700f;
            restored.ApplyWorld(world);
            restored.UpdateThermalComfort(12f, indoors: true, fire: false);
            Assert.That(restored.ThermalComfort, Is.EqualTo(1f));
            Assert.That(restored.NeedSatisfaction("warmth"), Is.Null);
            Assert.That(restored.NeedSatisfaction("breakfast"), Is.Null);
            Assert.That(restored.NeedSatisfaction("reserve"), Is.Null);
            Assert.That(restored.NeedSatisfaction("hunger"), Is.Not.Null);
        }

        [Test]
        public void ServerPersistsPrologueAndApprovedEraAcrossProfilesAndRestarts()
        {
            var rules = Rules();
            var sites = new Dictionary<string, string>();
            var initial = ReachGuide(rules);
            ReceiveAndIncarnate(initial);
            initial.Inventory.TryAdd(ItemIds.Branch, 5);
            initial.Inventory.TryAdd(ItemIds.Potato, 2);
            var saved = new CampaignRecord { world = initial.ExportWorld(), profiles = new[]
            {
                new CampaignProfile { identity = "one", id = "one", name = "One", character = initial.Export(), enteredEra = 1 }
            }};
            var campaign = new VillageCampaign(rules, sites, 0, 0, saved);
            Assert.That(campaign.Connect("one", "One", out var profile), Is.True);
            Assert.That(campaign.Perform("one", CampaignAction.ProposeEraGoal, "leader", 1, false, out _), Is.True);
            Assert.That(campaign.CanAdvance, Is.True);
            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.CanAdvance, Is.True);
            Assert.That(campaign.Connect("one", "One", out profile), Is.True);
            Assert.That(campaign.Perform("one", CampaignAction.VoteForEra, null, 1, false, out _), Is.True);
            Assert.That(campaign.Tick(0f), Is.True);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            Assert.That(campaign.World.plotPlacements.Any(row => row.plotId == "field" && row.facilityId == "farm"), Is.True);
            Assert.That(campaign.World.eraProject, Is.Null);
            Assert.That(profile.character.awaitingIncarnation, Is.True);
        }
    }
}
