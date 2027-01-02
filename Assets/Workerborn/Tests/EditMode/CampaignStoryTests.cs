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

        internal static VillageRules FireRules()
        {
            var rules = Rules();
            rules.Story.campFacilities = Array.Empty<PlotPlacement>();
            rules.WorldProgress = new[]
            {
                new WorldMilestone
                {
                    id = "clearing", kind = WorldProgressKind.ClearingReached,
                    entrySkills = new[] { new WorldSkillReward { skill = SkillId.Ignition, rank = 1 } }
                },
                new WorldMilestone { id = "safe", kind = WorldProgressKind.CampStage, phase = CampPhase.Survival },
                new WorldMilestone { id = "farming", kind = WorldProgressKind.Era, minimum = 2 }
            };
            rules.Story.campFireRecipe = "campfire";
            rules.Story.fireSites = new[] { new FirePoint(0, -1), new FirePoint(0, 1) };
            rules.CampJoinPoint = (10, 10);
            rules.IgnitionRecipes = new[]
            {
                new IgnitionRecipe { id = "campfire", title = "Campfire", material = ItemIds.Branch }
            };
            return rules;
        }

        [Test]
        public void WalkingChecksTheWholeLegButAllowsWarmthAndEscape()
        {
            var rules = FireRules();
            rules.IgnitionRecipes[0].scale = 1.5f;
            var state = PrepareFire(rules, new FirePoint(12, 10));
            bool Unsafe(float start, float end, float z) => state.WalkFireHazard(
                new FirePoint(start, z), new FirePoint(end, z), .25f, out _, out _);

            Assert.That(Unsafe(9, 15, 10.8f), Is.True);
            Assert.That(Unsafe(9, 15, 11), Is.False);
            Assert.That(Unsafe(12, 12, 10), Is.True);
            Assert.That(Unsafe(12.2f, 15, 10), Is.False);
            Assert.That(Unsafe(12.2f, 9, 10), Is.True);
            Assert.That(Unsafe(9, 11, 10), Is.False);
            var world = state.ExportWorld();
            world.fires = new[] { new HeatSource { point = new FirePoint(12, 10), recipe = "campfire", expiresAt = state.WorldMinute } };
            state.ApplyWorld(world);
            Assert.That(Unsafe(9, 15, 10), Is.False);
        }

        internal static VillageState PrepareFire(VillageRules rules, FirePoint point)
        {
            rules.Story.startingGoods = Array.Empty<MaterialRequirement>();
            var player = VillageState.CreatePlayer(rules, default);
            int notices = player.NoticeSerial;
            Assert.That(player.TryAcceptCampWork("leader"), Is.True);
            Assert.That(player.NoticeSerial, Is.EqualTo(notices));
            Assert.That(player.Inventory.Entries, Is.Empty);
            Assert.That(player.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(player.TryLearnIgnition("leader"), Is.True);
            Assert.That(player.TryStartIgnition(new HeatSource { point = point, recipe = "campfire" }, point, out var trial), Is.True);
            for (int i = 0; i < 80 && trial.Result == IgnitionResult.Fanning; ++i)
                trial.Fan(.18 * i);
            Assert.That(player.TryLightFire(trial), Is.True);
            Assert.That(player.Fires.Single().point, Is.EqualTo(point));
            return player;
        }

        [TestCase(1.249f, true)]
        [TestCase(1.25f, true)]
        [TestCase(1.251f, false)]
        public void QuestRadiusDoesNotMoveOrVetoFreePlacement(float x, bool inside)
        {
            var rules = FireRules();
            rules.Story.fireSites = new[] { new FirePoint(0, 0) };
            var state = PrepareFire(rules, new FirePoint(10 + x, 10));
            Assert.That(state.CampFireLit, Is.EqualTo(inside));
            Assert.That(state.HasWorldProgress("safe"), Is.EqualTo(inside));
            Assert.That(rules.WorldProgress[1].Recorded(state), Is.False);
            rules.WorldProgress[1].commemorate = true;
            Assert.That(rules.WorldProgress[1].Recorded(state), Is.EqualTo(inside));
            Assert.That(rules.WorldProgress[2].Recorded(state), Is.False);
        }

        [Test]
        public void SupperAndCalendarHoldSurviveReconnectAndReleaseOnWake()
        {
            var rules = FireRules();
            rules.InitialMinute = 780;
            rules.Story.supperIngredient = ItemIds.Mushroom;
            CookingTests.Configure(rules);
            rules.ClockPauseConditions.Add(state => state.PreparingSupper || state.CampStage == CampPhase.Establish);
            var point = new FirePoint(10.5f, 9.4f);
            var state = PrepareFire(rules, point);
            for (int who = NeighbourNote.FirstCompanion; who < NeighbourNote.FirstCompanion + 3; who++)
            {
                Assert.That(state.RelationTo(who), Is.EqualTo("피난길 동료"));
                Assert.That(state.BondWith(who), Is.EqualTo(1));
                Assert.That(state.Neighbours[who].Known, Is.False);
            }
            Assert.That(state.RelationTo(0), Is.EqualTo("처음 보는 사이"));
            Assert.That(state.AwaitingFireReport, Is.True);
            Assert.That(state.TrySetCookingPot(), Is.False);
            Assert.That(state.NeedsSupperIngredients, Is.False);
            Assert.That(state.TryReportCampFire("stranger"), Is.False);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.TryReportCampFire("leader"), Is.True);
            Assert.That(state.TryReportCampFire("leader"), Is.False);
            Assert.That(state.Supper, Is.EqualTo(CampSupper.Gathering));
            Assert.That(state.TryWakeAtHearth(point), Is.False);
            Assert.That(state.TrySetCookingPot(), Is.True);
            var guest = VillageState.CreatePlayer(rules, default);
            guest.ApplyWorld(state.ExportWorld());
            Assert.That(guest.Fires.Single().cooking, Is.True);
            Assert.That(guest.RequestsClockPause, Is.True);
            Assert.That(guest.Inventory.TryAdd(ItemIds.Mushroom, 3), Is.True);
            Assert.That(guest.TryServeSupper("leader"), Is.False);
            CookingTests.MakeSoup(guest);
            Assert.That(guest.TryServeSupper("stranger"), Is.False);
            Assert.That(guest.TryServeSupper("leader"), Is.True);
            Assert.That(guest.Inventory.Count(ItemIds.Mushroom), Is.Zero);
            Assert.That(guest.TryServeSupper("leader"), Is.False);
            state.ApplyWorld(guest.ExportWorld());
            state = VillageState.Restore(state.Export(), rules);
            state.AdvanceTime(1800);
            Assert.That(state.Minute, Is.EqualTo(780));
            Assert.That(state.Supper, Is.EqualTo(CampSupper.Fed));
            Assert.That(state.TryWakeAtHearth(default), Is.False);
            Assert.That(state.TryWakeAtHearth(point), Is.True);
            Assert.That(state.Day, Is.EqualTo(rules.InitialDay + 1));
            Assert.That(state.Minute, Is.EqualTo(rules.WakeMinute));
            guest.ApplyWorld(state.ExportWorld());
            Assert.That(guest.RequestsClockPause, Is.False);
            guest.AdvanceTime(1);
            Assert.That(guest.Minute, Is.GreaterThan(rules.WakeMinute));
            Assert.That(guest.TryWakeAtHearth(point), Is.False);
        }

        [Test]
        public void JournalRetainsOnlyEarnedKeepsakesAndTheirOriginalDay()
        {
            var rules = FireRules();
            rules.InitialDay = 8;
            rules.InitialMinute = 780;
            rules.WorldProgress[1].commemorate = true;
            rules.WorldProgress[2].commemorate = true;
            rules.Story.supperIngredient = ItemIds.Mushroom;
            CookingTests.Configure(rules);
            var point = new FirePoint(10, 9);
            var player = PrepareFire(rules, point);
            var day = player.Day;
            var first = player.ExportWorld();
            Assert.That(first.journal.Select(e => e.id), Does.Contain("safe"));
            Assert.That(first.journal.Select(e => e.id), Does.Not.Contain("farming"));
            Assert.That(player.TryReportCampFire(player.Rules.Story.campLeaderId), Is.True);
            Assert.That(player.TrySetCookingPot(), Is.True);
            Assert.That(player.Inventory.TryAdd(ItemIds.Mushroom, 3), Is.True);
            CookingTests.MakeSoup(player);
            Assert.That(player.TryServeSupper("leader"), Is.True);
            Assert.That(player.TryWakeAtHearth(point), Is.True);
            var guest = VillageState.CreatePlayer(rules, default);
            guest.ApplyWorld(player.ExportWorld());
            guest = VillageState.Restore(guest.Export(), rules);
            Assert.That(guest.Day, Is.GreaterThan(day));
            Assert.That(guest.RecordedDay("safe"), Is.EqualTo(day));
            Assert.That(guest.RecordedDay("farming"), Is.Zero);
            Assert.That(guest.CaptureJournal().Count(e => e.id == "safe"), Is.EqualTo(1));
            var stove = guest.Fires.Single();
            Assert.That(stove.cooking && !guest.IsLit(stove), Is.True);
            Assert.That(guest.Inventory.TryAdd(ItemIds.Branch, 2), Is.True);
            var fuel = guest.Inventory.Entries.Single(e => e.ItemId == ItemIds.Branch);
            Assert.That(guest.TrySplitStack(fuel.Id, 1), Is.True);
            Assert.That(guest.TryFeedFire(stove, point, 0), Is.True);
            Assert.That(guest.CursorItem, Is.Null);
            Assert.That(guest.RemainingMinutes(guest.Fires.Single()), Is.EqualTo(rules.IgnitionRecipes[0].fuelMinutes));
        }

        [Test]
        public void FuelRequiresHeldStackAndProximityAndNeverConsumesAtCap()
        {
            var rules = FireRules();
            var recipe = rules.IgnitionRecipes[0];
            recipe.initialMinutes = 12;
            recipe.fuelMinutes = 11;
            recipe.maximumMinutes = 20;
            var point = new FirePoint(12, 10);
            var state = PrepareFire(rules, point);
            var fire = state.Fires.Single();
            var original = state.ExportWorld();
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 2), Is.True);
            int id = state.Inventory.Entries.Single().Id;
            Assert.That(state.TryFeedFire(fire, point, 0), Is.False);
            Assert.That(state.TryFeedFire(fire, default, id), Is.False);
            Assert.That(state.TryFeedFire(fire, point, id), Is.True);
            Assert.That(state.RemainingMinutes(state.Fires.Single()), Is.EqualTo(20));
            Assert.That(state.RemainingMinutes(original.fires.Single()), Is.EqualTo(12));
            Assert.That(state.TryFeedFire(fire, point, id), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Branch), Is.EqualTo(1));
            state = VillageState.Restore(state.Export(), rules);
            state.AdvanceTime(20f / rules.MinutesPerSecond);
            Assert.That(state.Fires, Is.Empty);
        }

        [TestCase(float.PositiveInfinity, "")]
        [TestCase(4f, "4")]
        [TestCase(1.02f, "2")]
        [TestCase(1f, "1")]
        [TestCase(.85f, "0.9")]
        [TestCase(.01f, "0.1")]
        [TestCase(0f, "")]
        public void StatusEffectTimeShowsLiveSeconds(float seconds, string text) =>
            Assert.That(VillageState.EffectTime(seconds), Is.EqualTo(text));

        [Test]
        public void WarmthAndBurnsRunInPlayTimeWhileCalendarIsHeld()
        {
            var rules = FireRules();
            rules.ClockPauseConditions.Add(_ => true);
            var center = new FirePoint(10, 9);
            var state = PrepareFire(rules, center);
            var safe = new FirePoint(11, 9);
            state.TakeHit(20);
            state.SpendWorkStamina(25);
            double before = state.Stamina;
            state.UpdateFireEffects(state, safe, false, true, 2);
            Assert.That(state.Warm, Is.True);
            Assert.That(state.Stamina, Is.EqualTo(before + 4));
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 18));
            state.UpdateFireEffects(state, safe, true, true, 4);
            state.UpdateFireEffects(state, default, false, true, 10);
            Assert.That(state.Warm && state.RestedSeconds > 0, Is.True);
            state.UpdateFireEffects(state, default, false, true, 21);
            Assert.That(state.Warm, Is.False);
            int health = state.Health;
            state.UpdateFireEffects(state, center, false, true, .1f);
            state.UpdateFireEffects(state, default, false, true, 4.1f);
            Assert.That(state.Health, Is.EqualTo(health - 16));
            Assert.That(state.BurningSeconds, Is.Zero);
        }

        [Test]
        public void GatheringUpdateWaitsForAllMaterialsAndPrioritizesDelivery()
        {
            QuestProgress Task(int wood, int food, QuestFinish finish = QuestFinish.None) =>
                new QuestProgress(VillageQuestPage.CampWork, "장보기", 1, QuestProgressStatus.Active,
                    new[] { QuestObjective.Item(ItemIds.Branch, wood, 3), QuestObjective.Item(ItemIds.Potato, food, 2),
                        new QuestObjective("요리하기") }, finish, "의뢰인에게 전달");
            var collecting = Task(2, 1);
            var partial = Task(3, 1);
            Assert.That(partial.NextAfterGathering(collecting), Is.Null);
            Assert.That(Task(3, 2, QuestFinish.Delivery).NextAfterGathering(partial), Is.EqualTo("의뢰인에게 전달"));
            Assert.That(Task(3, 2).NextAfterGathering(partial), Is.EqualTo("요리하기"));
            Assert.That(collecting.NextAfterGathering(partial), Is.Null);
        }

        [Test]
        public void QuestNoticesFollowObjectivesAndTitlesButNotLiveCounters()
        {
            QuestProgress Row(string title, string objective, int amount, QuestFinish finish = QuestFinish.None) =>
                new QuestProgress(VillageQuestPage.CampWork, title, 1, QuestProgressStatus.Active,
                    new[] { QuestObjective.Item(ItemIds.Branch, amount, 5), new QuestObjective(objective, amount, 5) },
                    finish, finish == QuestFinish.Report ? "보고하기" : null);
            var first = Row("피난", "모이라에게 돌아가기", 0);
            var gathering = Row("캠프", "모으기", 0);
            var partial = Row("캠프", "모으기", 4);
            Assert.That(first.HasUpdateFrom(default), Is.True);
            Assert.That(gathering.HasUpdateFrom(first), Is.True);
            Assert.That(partial.HasUpdateFrom(gathering), Is.False);
            Assert.That(gathering.HasUpdateFrom(partial), Is.False);
            Assert.That(Row("캠프", "피우기", 4).HasUpdateFrom(partial), Is.True);
            Assert.That(Row("식사", "모으기", 4).HasUpdateFrom(partial), Is.True);
            var report = Row("캠프", "모으기", 5, QuestFinish.Report);
            Assert.That(report.HasUpdateFrom(partial), Is.True);
            Assert.That(report.NextInstruction(), Is.EqualTo("보고하기"));
            Assert.That(report.HasUpdateFrom(report), Is.False);
            Assert.That(partial.HasUpdateFrom(report), Is.True);
            var done = new QuestProgress(first.Page, report.Title, 1, QuestProgressStatus.Completed, Array.Empty<QuestObjective>());
            Assert.That(done.HasUpdateFrom(report), Is.True);
            Assert.That(done.HasUpdateFrom(done), Is.False);
            Assert.That(first.ChangeFrom(default), Is.EqualTo(QuestChange.Accepted));
            Assert.That(gathering.ChangeFrom(first), Is.EqualTo(QuestChange.Accepted));
            Assert.That(partial.ChangeFrom(gathering), Is.EqualTo(QuestChange.None));
            Assert.That(report.ChangeFrom(partial), Is.EqualTo(QuestChange.Advanced));
            Assert.That(done.ChangeFrom(report), Is.EqualTo(QuestChange.Completed));
            Assert.That(done.ChangeFrom(done), Is.EqualTo(QuestChange.None));
        }

        [Test]
        public void LastMaterialRevealsNextObjectiveOnlyOnCrossingTheRequirement()
        {
            var state = VillageState.CreatePlayer(FireRules(), default);
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            QuestProgress Read()
            {
                var quests = new List<QuestProgress>();
                QuestProgress.Read(state, "player", "farmer", "well", quests, campLeader: "모이라");
                return quests.Single(q => q.Page == VillageQuestPage.CampWork);
            }
            var start = Read();
            Assert.That(start.Objectives.Any(o => o.ItemId == null && o.Text.Contains("모으기")), Is.True);
            state.Rules.Story.fuelGatheringHint = "주변 나무를 쳐서 나뭇가지 모으기";
            Assert.That(Read().Objectives.Any(o => o.Text == state.Rules.Story.fuelGatheringHint), Is.True);
            state.Inventory.TryAdd(ItemIds.Branch, 4);
            var almost = Read();
            Assert.That(almost.NextAfterGathering(start), Is.Null);
            state.Inventory.TryAdd(ItemIds.Branch, 1);
            var ready = Read();
            Assert.That(ready.HasUpdateFrom(almost), Is.True);
            Assert.That(ready.NextAfterGathering(almost), Is.EqualTo("모이라에게 돌아가 점화 배우기"));
            Assert.That(ready.NextAfterGathering(default), Is.Null);
            Assert.That(Read().NextAfterGathering(ready), Is.Null);
            Assert.That(state.TryLearnIgnition("leader"), Is.True);
            Assert.That(state.LastMessage, Is.Null.Or.Empty);
            Assert.That(Read().NextAfterGathering(ready), Is.Null);
        }

        [Test]
        public void IgnitionIsTaughtOnceAndOnlyPlacedAttemptsCostBranches()
        {
            var rules = FireRules();
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            Assert.That(state.NeedsCampFire, Is.True);
            var point = state.CampFireSites().First();
            var fire = new HeatSource { recipe = "campfire", point = point };
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 4), Is.True);
            Assert.That(state.TryLearnIgnition("leader"), Is.False);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 1), Is.True);
            Assert.That(state.TryStartIgnition(fire, point, out _), Is.False);
            Assert.That(state.TryLearnIgnition("stranger"), Is.False);
            Assert.That(state.TryLearnIgnition("leader"), Is.True);
            Assert.That(state.TryLearnIgnition("leader"), Is.False);
            Assert.That(state.RankOf(SkillId.Ignition), Is.EqualTo(1));
            Assert.That(state.TryStartIgnition(fire, default, out _), Is.False);
            Assert.That(state.Inventory.AvailableCount(ItemIds.Branch), Is.EqualTo(5));
            Assert.That(state.TryStartIgnition(fire, point, out var failed), Is.True);
            var progress = new List<QuestProgress>();
            QuestProgress.Read(state,"player","leader","well",progress,igniting:true);
            var lighting = progress.Single(q=>q.Page==VillageQuestPage.CampWork).Objectives;
            Assert.That(lighting.Single().Text, Does.StartWith("점화 중"));
            Assert.That(lighting.Single().ItemId, Is.Null.Or.Empty);
            failed.AdvanceTo(20);
            Assert.That(failed.Result, Is.EqualTo(IgnitionResult.Failed));
            QuestProgress.Read(state,"player","leader","well",progress);
            Assert.That(progress.Single(q=>q.Page==VillageQuestPage.CampWork).Objectives
                .Any(row=>row.ItemId==ItemIds.Branch),Is.True);
            Assert.That(state.TryLightFire(failed), Is.False);
            Assert.That(state.Fires, Is.Empty);
            Assert.That(state.NeedsCampFire, Is.True);
            Assert.That(state.Inventory.AvailableCount(ItemIds.Branch), Is.Zero);
            Assert.That(state.TryStartIgnition(fire, point, out _), Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void HeatIsLocalAndOnlyDesignatedFiresAdvanceTheWorld(int index)
        {
            var rules = FireRules();
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 10), Is.True);
            Assert.That(state.TryLearnIgnition("leader"), Is.True);
            Light(new FirePoint(50, 50));
            Assert.That(state.CampStage, Is.EqualTo(CampPhase.Establish));
            Assert.That(state.TemperatureAt(new FirePoint(51, 50)), Is.GreaterThan(state.OutdoorTemperature));
            Assert.That(state.TemperatureAt(new FirePoint(55, 50)), Is.EqualTo(state.OutdoorTemperature));
            Light(state.CampFireSites().ElementAt(index));
            Assert.That(state.CampStage, Is.EqualTo(CampPhase.Survival));
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.CampFireLit, Is.True);
            Assert.That(state.RankOf(SkillId.Ignition), Is.EqualTo(1));
            Assert.That(state.Inventory.AvailableCount(ItemIds.Branch), Is.Zero);
            var other = VillageState.CreatePlayer(rules, default);
            other.ApplyWorld(state.ExportWorld());
            Assert.That(other.Fires.Count, Is.EqualTo(2));
            Assert.That(other.CampStage, Is.EqualTo(CampPhase.Survival));
            foreach (int side in new[] { -1, 1 })
                Assert.That(other.TemperatureAt(new FirePoint(10 + side * 2, 10)),
                    Is.InRange(rules.Needs.comfortLow, rules.Needs.comfortHigh));

            void Light(FirePoint point)
            {
                var fire = new HeatSource { recipe = "campfire", point = point };
                Assert.That(state.TryStartIgnition(fire, point, out var trial), Is.True);
                for (int i = 0; i < 80 && trial.Result == IgnitionResult.Fanning; ++i)
                    trial.Fan(.18 * i);
                Assert.That(trial.Result, Is.EqualTo(IgnitionResult.Success));
                Assert.That(trial.Elapsed, Is.LessThan(trial.Recipe.duration));
                Assert.That(state.TryLightFire(trial), Is.True);
                Assert.That(state.TryLightFire(trial), Is.False);
            }
        }

        [Test]
        public void FacilitiesRequireMatchingAnchorAndRankBeforePayment()
        {
            var rules = FireRules();
            var point = new FirePoint(30, 40);
            rules.IgnitionFacilities["oven"] = new IgnitionFacilityRule { RequiredRank = 2, Point = point };
            var state = VillageState.CreatePlayer(rules, default);
            state.TryAcceptCampWork("leader");
            state.Inventory.TryAdd(ItemIds.Branch, 5);
            state.TryLearnIgnition("leader");
            var fire = new HeatSource { recipe = "campfire", point = point };
            Assert.That(state.TryStartIgnition(fire, point, out _), Is.False);
            fire.facility = "oven";
            Assert.That(state.TryStartIgnition(fire, point, out _), Is.False);
            Assert.That(state.LastMessage, Does.Contain("2랭크"));
            Assert.That(state.Inventory.AvailableCount(ItemIds.Branch), Is.EqualTo(5));
            rules.IgnitionFacilities["oven"] = new IgnitionFacilityRule { RequiredRank = 1, Point = point };
            Assert.That(state.TryStartIgnition(fire, point, out var trial), Is.True);
            Assert.That(trial.Source.facility, Is.EqualTo("oven"));
        }

        [Test]
        public void LiveEmbersGetOneExtensionAndKeepOnlyContinuousProgress()
        {
            var recipe = new IgnitionRecipe { gain = .5f, decay = .125f, duration = 3, sustain = 2, overtime = 2 };
            var trial = new IgnitionTrial(recipe, default);
            trial.Fan(0);
            trial.Fan(.1);
            trial.AdvanceTo(1);
            Assert.That(trial.Held, Is.GreaterThan(0));
            trial.AdvanceTo(2);
            Assert.That(trial.Held, Is.Zero);
            Assert.That(trial.LostHold, Is.True);
            Assert.That(trial.ChargePercent, Is.LessThan(80));
            trial.Fan(2.5);
            trial.AdvanceTo(3);
            Assert.That(trial.Extended && trial.Glowing, Is.True);
            Assert.That(trial.LostHold, Is.False);
            Assert.That(trial.ChargePercent, Is.GreaterThanOrEqualTo(80));
            Assert.That(trial.HeldTenths, Is.EqualTo(.5));
            trial.Fan(3.5);
            trial.AdvanceTo(6);
            Assert.That(trial.Result, Is.EqualTo(IgnitionResult.Success));
            Assert.That(trial.Elapsed, Is.EqualTo(4.5).Within(.001));

            recipe.threshold = .75f;
            recipe.duration = 1;
            recipe.decay = .25f;
            recipe.gain = 1;
            trial = new IgnitionTrial(recipe, default);
            trial.Fan(0);
            trial.AdvanceTo(1);
            Assert.That(trial.Glowing && trial.Extended, Is.True, "Equality qualifies for overtime");
            trial.AdvanceTo(1.1);
            Assert.That(trial.Result, Is.EqualTo(IgnitionResult.Failed));
            recipe.sustain = 5;
            trial = new IgnitionTrial(recipe, default);
            for (int i = 0; i < 12; ++i)
                trial.Fan(i * .5);
            Assert.That(trial.Result, Is.EqualTo(IgnitionResult.Failed));
            Assert.That(trial.Elapsed, Is.EqualTo(3));
        }

        [Test]
        public void ClearingRewardsOnlyApplyOnEntryIncludingReconnectsBeforeTheFireIsLit()
        {
            var rules = FireRules();
            ConfigureFirstWalk(rules, "road");
            rules.Story.campWorkRequires = "clearing";
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("walker", "Walker", out var walker), Is.True);
            Assert.That(campaign.Connect("early", "Early", out var early), Is.True);
            var first = VillageState.Restore(walker.character, rules);
            Assert.That(first.CanBeginCampWork || first.HasWorldProgress("clearing"), Is.False);
            Assert.That(first.IsSkillLearned(SkillId.Ignition), Is.False);
            var walk = first.BeginQuestWalk("road");
            Assert.That(first.PassQuestWalkCheckpoint(walk, 0, true, true), Is.True);
            Assert.That(campaign.Checkpoint("walker", first.Export()), Is.True);
            Assert.That(campaign.World.campStage, Is.EqualTo(CampPhase.Establish));
            foreach (var profile in new[] { walker, early })
            {
                var resident = VillageState.Restore(profile.character, rules);
                resident.ApplyWorld(campaign.World);
                Assert.That(resident.HasWorldProgress("clearing") && resident.CanBeginCampWork, Is.True);
                Assert.That(resident.HasWorldProgress("safe"), Is.False);
                Assert.That(resident.IsSkillLearned(SkillId.Ignition), Is.False);
            }
            Assert.That(campaign.Connect("late", "Late", out var late), Is.True);
            var guest = VillageState.Restore(late.character, rules);
            Assert.That(guest.RankOf(SkillId.Ignition), Is.EqualTo(1));
            Assert.That(guest.Inventory.AvailableCount(ItemIds.Branch), Is.Zero);
            Assert.That(guest.Fires, Is.Empty);
            Assert.That(guest.LearnSkill(SkillId.Ignition, 7), Is.True);
            Assert.That(campaign.Checkpoint("late", guest.Export()), Is.True);
            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("late", "Late", out late), Is.True);
            Assert.That(VillageState.Restore(late.character, rules).RankOf(SkillId.Ignition), Is.EqualTo(7));
            Assert.That(campaign.Connect("early", "Early", out early), Is.True);
            Assert.That(VillageState.Restore(early.character, rules).RankOf(SkillId.Ignition), Is.EqualTo(1));
        }

        [Test]
        public void HostReplaysOnePaidAttemptAndPersistsSharedHeatForLateArrivals()
        {
            var rules = FireRules();
            var sites = new Dictionary<string, string>();
            double now = 100;
            var campaign = new VillageCampaign(rules, sites, 10, 9) { IgnitionSeconds = () => now };
            Assert.That(campaign.Connect("first", "First", out var first), Is.True);
            Assert.That(campaign.Perform("first", CampaignAction.AcceptCampWork, "leader", 0, false, out _), Is.True);
            var player = VillageState.Restore(first.character, rules);
            player.Inventory.TryAdd(ItemIds.Branch, 10);
            var save = player.Export();
            save.playerX = 10;
            save.playerZ = 9;
            var target = new HeatSource { recipe = player.CampFire.id, point = player.CampFireSites().First() };
            save.fires = new[] { target };
            Assert.That(campaign.Checkpoint("first", save), Is.True);
            Assert.That(campaign.Perform("first", CampaignAction.LearnIgnition, "leader", 0, false, out _), Is.True);
            Assert.That(campaign.World.fires, Is.Empty);
            var start = new IgnitionCommand { target = target };
            var taps = new IgnitionCommand { taps = Enumerable.Range(0, 33).Select(i => i * .18f).ToArray() };
            bool Request(CampaignAction action, IgnitionCommand command) =>
                campaign.Perform("first", action, null, 0, false, out _, ignition: command);
            Assert.That(Request(CampaignAction.CompleteIgnition, taps), Is.False);
            Assert.That(Request(CampaignAction.BeginIgnition, start), Is.True);
            Assert.That(Request(CampaignAction.CompleteIgnition, taps), Is.False, "Clicks in the future are invalid");
            Assert.That(campaign.World.fires, Is.Empty);
            Assert.That(Request(CampaignAction.BeginIgnition, start), Is.True);
            now += 7;
            Assert.That(Request(CampaignAction.CompleteIgnition, taps), Is.True);
            Assert.That(Request(CampaignAction.CompleteIgnition, taps), Is.False);
            Assert.That(campaign.World.campStage, Is.EqualTo(CampPhase.Survival));
            Assert.That(VillageState.Restore(first.character, rules).Inventory.AvailableCount(ItemIds.Branch), Is.Zero);
            campaign = new VillageCampaign(rules, sites, 10, 9, campaign.Export());
            Assert.That(campaign.Connect("second", "Second", out var second), Is.True);
            var guest = VillageState.Restore(second.character, rules);
            Assert.That(guest.CampFireLit, Is.True);
            Assert.That(guest.NeedsCampFire, Is.False);
            Assert.That(guest.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(guest.HasWorldProgress("safe"), Is.True);
            Assert.That(guest.HasWorldProgress("farming"), Is.False);
            Assert.That(guest.CanLearnIgnition, Is.False);
            Assert.That(guest.RankOf(SkillId.Ignition), Is.EqualTo(1));
        }

        private static VillageState NewTown(int chapters = 3)
        {
            var rules = Rules();
            rules.Story.eraGoals = Enumerable.Range(1, chapters).Select(i => new EraGoalRule
            {
                era = i, id = "town-" + i, title = "Village", managerId = "leader", workshop = true,
                materials = Array.Empty<MaterialRequirement>()
            }).ToArray();
            var s = ReachGuide(rules);
            ReceiveAndIncarnate(s);
            return s;
        }

        internal static VillageState MarketTown() => OpenMarkets(4);

        [Test]
        public void MajungbulNamesTheClearingFromTheThirdGeneration()
        {
            var s = NewTown();
            s.Rules.CampJoinPoint = (221, -253);
            var clearing = new FirePoint(221, -253);
            Assert.That(s.SettlementArea(clearing), Is.Null);
            Assert.That(SettlementStory.Chapter(1).All(o => !o.Line.Contains("마중불")), Is.True);
            s.Town.step = s.Town.Count;
            Assert.That(s.TryProposeEraGoal("leader"), Is.True);
            Assert.That(s.TryAdvanceEra(), Is.True);
            Assert.That(s.SettlementArea(clearing), Is.Null);
            ReceiveAndIncarnate(s);
            Assert.That(s.NextWork.Line, Does.Contain("마중불 대장간"));
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.SettlementArea(clearing)?.Name, Is.EqualTo("마중불"));
            Assert.That(s.SettlementArea(s.WorkPoint(WorkSite.Tin))?.Name, Is.EqualTo("마중불"));
        }

        [Test]
        public void TheNameStaysOnThePassWhenTheMarketMovesToThePlain()
        {
            var s = OpenMarkets(6);
            var oldMarket = s.WorkPoint(WorkSite.Cloth);
            Assert.That(s.SettlementArea(oldMarket)?.Name, Is.EqualTo("마중불"));
            s.Town.step = s.Town.Count;
            Assert.That(s.TryProposeEraGoal("leader"), Is.True);
            Assert.That(s.TryAdvanceEra(), Is.True);
            ReceiveAndIncarnate(s);
            s.Town.step = Array.FindIndex(SettlementStory.Chapter(5), o => o.Id == Milestone.Transfer) + 1;
            Assert.That(s.Town.OnPlain, Is.True);
            Assert.That(s.SettlementArea(s.WorkPoint(WorkSite.Cloth))?.Name, Is.EqualTo("중앙 평원"));
            Assert.That(s.SettlementArea(s.WorkPoint(WorkSite.Wharf))?.Name, Is.EqualTo("북쪽 물가"));
            Assert.That(s.SettlementArea(oldMarket)?.Name, Is.EqualTo("마중불"));
            s.Town.step = s.Town.Count;
            Assert.That(s.TryProposeEraGoal("leader"), Is.True);
            Assert.That(s.TryAdvanceEra(), Is.True);
            ReceiveAndIncarnate(s);
            Assert.That(s.SettlementArea(s.WorkPoint(WorkSite.Pier))?.Name, Is.EqualTo("북쪽 항구"));
            Assert.That(s.SettlementArea(s.WorkPoint(WorkSite.Vault))?.Name, Is.EqualTo("조수가 감춘 섬"));
            Assert.That(s.SettlementArea(oldMarket)?.Name, Is.EqualTo("마중불"));
        }

        private static VillageState OpenMarkets(int chapters)
        {
            var s = NewTown(chapters);
            for (int era = 1; era <= 3; era++)
            {
                var save = s.Export();
                save.campProjects.settlement.step = era == 3
                    ? Array.FindIndex(SettlementStory.Chapter(3), x => x.Id == Milestone.Dinner) + 1 : s.Town.Count;
                s = VillageState.Restore(save, s.Rules);
                Assert.That(s.CanListPersonalShopItem(ItemIds.Bread), Is.False);
                if (era == 3)
                {
                    Assert.That(s.DinnerComplete && !s.FinalChapterComplete && !s.CanSubmitEraGoal, Is.True);
                    Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.MarketPlan));
                    while (s.NextWork is { } order)
                    {
                        Assert.That(s.CommerceOpen, Is.False);
                        Assert.That(s.TryCampAction(s.WorkCommand(order), order.Game == Craft.Decide ? 0 : order.Goal, s.WorkPoint(order.Site)), Is.True);
                    }
                    Assert.That(s.CanListPersonalShopItem(ItemIds.Bread), Is.True);
                    Assert.That(s.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
                }
                Assert.That(s.TryProposeEraGoal("leader"), Is.True);
                Assert.That(s.TryAdvanceEra(), Is.True);
                s = VillageState.Restore(s.Export(), s.Rules);
                ReceiveAndIncarnate(s);
            }
            Assert.That(s.Era, Is.EqualTo(4));
            Assert.That(s.Inventory.Count(ItemIds.Bread), Is.Zero);
            Assert.That(s.Town.market.Valid && s.CommerceOpen, Is.True);
            return s;
        }

        [Test]
        public void LegacyMarketConvertsCoinsQuotesAndAccruedCommissionsOnlyOnce()
        {
            var s = MarketTown();
            s.Town.step = s.Town.Count;
            var market = s.Town.market;
            for (int i = 0; i < market.visits.Length; ++i) market.visits[i].purse = 28;
            market.SetCrew(2);
            var square = s.WorkPoint(WorkSite.Square);
            Assert.That(s.TryCampAction(s.ServiceCommand("role", 0), 0, square, "owner", "가게 주인"), Is.True);
            s.Town.market.RecordSale(0, 11); // legacy commission: 0.33
            s.Town.market.wages = 3;
            ref var order = ref s.Town.market.posts[0];
            order.request = 1;
            order.quote = 11;
            order.booked = s.WorldMinute;
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 18), Is.True);
            var save = s.Export();
            save.goldUnit = 0;
            save.marketChange = 55;
            var old = save.campProjects;
            s = VillageState.Restore(save, s.Rules);
            Assert.That(s.Gold, Is.EqualTo(1855));
            Assert.That(s.MarketChange, Is.Zero);
            Assert.That(s.Town.market.wages, Is.EqualTo(300));
            Assert.That(s.Town.market.Post(0).quote, Is.EqualTo(1100));
            Assert.That(s.Town.market.Post(0).till, Is.EqualTo(3300));
            Assert.That(s.Town.market.visits[0].purse, Is.EqualTo(2800));
            Assert.That(old.settlement.market.Post(0).till, Is.EqualTo(33));
            Assert.That(VillageState.Restore(save, s.Rules).Gold, Is.EqualTo(1855));
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.TryCampAction(s.ServiceCommand("collect", 0), 0, square, "owner"), Is.True);
            Assert.That(s.Gold, Is.EqualTo(1888));
            Assert.That(s.MarketChange, Is.Zero);
        }

        [Test]
        public void FullLegacyWalletKeepsEveryWholeCoinUntilItCanCollectTheRemainder()
        {
            var s = MarketTown();
            var save = s.Export();
            var bag = new GridInventory(save.inventoryColumns, save.inventoryRows);
            int stacks = bag.Columns * bag.Rows;
            int capacity = ItemCatalog.Get(ItemIds.Gold).MaxStack;
            Assert.That(bag.TryAdd(ItemIds.Gold, stacks * capacity), Is.True);
            save.inventory = bag.Export();
            foreach (var entry in save.inventory) entry.quantity /= 100;
            save.goldUnit = 0;
            save.marketChange = 39;
            foreach (ref var visit in save.campProjects.settlement.market.visits.AsSpan())
                visit.purse /= 100;
            s = VillageState.Restore(save, s.Rules);
            Assert.That(s.Gold, Is.EqualTo(stacks * capacity));
            Assert.That(s.Inventory.TryRemove(ItemIds.Gold, 40), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Gold, Is.EqualTo(stacks * capacity - 1));
            Assert.That(s.MarketChange, Is.Zero);
        }

        [Test]
        public void SmallCommissionsAccumulateBeforePaymentAndSurviveSaving()
        {
            var s = MarketTown();
            s.Town.step = s.Town.Count;
            var square = s.WorkPoint(WorkSite.Square);
            s.Town.market.SetCrew(2);
            Assert.That(s.TryCampAction(s.ServiceCommand("role", 0), 0, square, "owner", "가게 주인"), Is.True);
            foreach (int price in new[] { 1011, 1089 })
            {
                s.Town.market.RecordSale(0, price);
                Assert.That(s.TryCampAction(s.ServiceCommand("collect", 0), 0, square, "owner"), Is.True);
                s = VillageState.Restore(s.Export(), s.Rules);
                Assert.That(s.Gold, Is.EqualTo(price == 1011 ? 30 : 63));
                Assert.That(s.MarketChange, Is.EqualTo(price == 1011 ? 33 : 0));
            }
        }

        [TestCase(4, 8000, 12, "Trail")]
        [TestCase(5, 24000, 36, "HarbourYard")]
        public void CommissionIsPaidBeforeSiteWorkAndBalanceOnlyToMoira(int era, int price, int quantity, string site)
        {
            var s = OpenMarkets(6);
            if (era == 5)
            {
                s.Town.step = s.Town.Count;
                Assert.That(s.TryProposeEraGoal("leader"), Is.True);
                Assert.That(s.TryAdvanceEra(), Is.True);
                ReceiveAndIncarnate(s);
            }
            var goal = s.EraGoal;
            goal.managerId = "campcook";
            goal.materialSite = site;
            goal.commissionGold = price;
            goal.materials = new[] { new MaterialRequirement { itemId = ItemIds.Timber, quantity = quantity } };
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, price), Is.True);
            Assert.That(s.TryCommissionWorks("campcook"), Is.False);
            s.Town.step = s.Town.Count;
            var at = s.WorkPoint(goal.Site);
            int fee = s.ProjectCost, down = s.ProjectAdvance, count = s.RequiredFor(goal.materials[0]);
            Assert.That(s.Gold, Is.EqualTo(fee));
            Assert.That(down, Is.EqualTo(price * 3 / 5));
            Assert.That(s.Inventory.TryAdd(ItemIds.Timber, count + 3), Is.True);
            Assert.That(s.TryCampAction(s.SiteCommand(ItemIds.Timber), -1, at), Is.False);
            Assert.That(s.TryProposeEraGoal("campcook"), Is.False);
            Assert.That(s.TryCommissionWorks("wrong"), Is.False);
            Assert.That(s.Inventory.TryRemove(ItemIds.Gold, fee - down + 1), Is.True);
            Assert.That(s.TryCommissionWorks("campcook"), Is.False);
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 1), Is.True);
            Assert.That(s.TryCommissionWorks("campcook"), Is.True);
            Assert.That(s.Gold, Is.Zero);
            Assert.That(s.PaidGold, Is.EqualTo(down));
            Assert.That(s.CanAdvanceEra || s.CanSubmitEraGoal || s.TryCommissionWorks("campcook"), Is.False);
            var ticket = s.SiteCommand(ItemIds.Timber);
            Assert.That(s.TryCampAction(ticket, -1, s.WorkPoint(WorkSite.Diner)), Is.False);
            Assert.That(s.TryCampAction(ticket, 999, at), Is.False);
            Assert.That(s.TryCampAction(s.SiteCommand(ItemIds.Gold), -1, at), Is.False);
            Assert.That(s.AcceptsSiteDrop(ItemIds.Timber, at), Is.True);
            Assert.That(s.Inventory.TryRemove(ItemIds.Timber, 7), Is.True);
            var before = s.ExportWorld();
            Assert.That(s.TryCampAction(ticket, -1, at), Is.True);
            Assert.That(s.DeliveredFor(ItemIds.Timber), Is.EqualTo(count - 4));
            Assert.That(s.CanSubmitEraGoal, Is.False);
            Assert.That(before.eraProject.delivered.Length, Is.Zero);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.ProjectBalance, Is.EqualTo(fee - down));
            var lumber = s.WorkAt(WorkSite.Lumber);
            Assert.That(s.TryCampAction(s.WorkCommand(lumber), lumber.Goal, s.WorkPoint(lumber.Site)), Is.True);
            Assert.That(s.Inventory.TryAdd(ItemIds.Timber, 3), Is.True);
            Assert.That(s.TryCampAction(ticket, -1, at), Is.False);
            int stack = s.Inventory.Entries.First(x => x.ItemId == ItemIds.Timber).Id;
            Assert.That(s.TryCampAction(s.SiteCommand(ItemIds.Timber), stack, at), Is.True);
            Assert.That(s.Inventory.Count(ItemIds.Timber), Is.EqualTo(3));
            Assert.That(s.EraMaterialsDelivered && !s.CanAdvanceEra, Is.True);
            Assert.That(s.TryProposeEraGoal("campcook"), Is.False);
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, fee - down), Is.True);
            Assert.That(s.TryProposeEraGoal("wrong"), Is.False);
            Assert.That(s.TryProposeEraGoal("campcook"), Is.True);
            Assert.That(s.TryProposeEraGoal("campcook"), Is.False);
            Assert.That(s.Gold, Is.Zero);
            Assert.That(s.PaidGold, Is.EqualTo(fee));
            Assert.That(s.CanAdvanceEra && s.TryAdvanceEra(), Is.True);
            Assert.That(s.PaidGold, Is.Zero);
            Assert.That(s.Inventory.Count(ItemIds.Timber), Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HaulSuppliesAcrossThePassAndFollowEitherIslandRoute(bool side)
        {
            var s = OpenMarkets(6);
            s.Town.step = s.Town.Count;
            void Do(WorkOrder work, int choice = 0)
            {
                Assert.That(s.WorkAt(work.Site)?.Id, Is.EqualTo(work.Id));
                var cmd = s.WorkCommand(work);
                var at = s.WorkPoint(work.Site);
                WorkThrough(s, work, work.Game == Craft.Decide ? choice : work.Goal);
                Assert.That(s.TryCampAction(cmd, 0, at), Is.False);
            }
            void NextEra()
            {
                Assert.That(s.TryProposeEraGoal("leader"), Is.True);
                Assert.That(s.TryAdvanceEra(), Is.True);
                s = VillageState.Restore(s.Export(), s.Rules);
                ReceiveAndIncarnate(s);
            }
            NextEra();
            Assert.That(s.Era, Is.EqualTo(5));
            Do(s.NextWork);
            var town = s.Town;
            var pack = s.NextWork;
            Assert.That(pack.Id, Is.EqualTo(Milestone.Pack));
            Assert.That(s.TryCampAction(s.WorkCommand(pack), 0, s.WorkPoint(WorkSite.Depot)), Is.False);
            int grain = town.grain;
            town.grain = 0;
            Assert.That(s.TryCampAction(s.WorkCommand(pack), 0, s.WorkPoint(pack.Site)), Is.False);
            town.grain = grain;
            int before = s.Gold;
            Do(pack);
            Assert.That(s.Town.grain, Is.EqualTo(grain - 4));
            Assert.That(s.Town.wood, Is.EqualTo(town.wood - 4));
            Assert.That(s.Town.water, Is.EqualTo(town.water - 3000));
            Assert.That(s.Town.supply.Meals, Is.Zero);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Town.supply.InTransit, Is.True);
            Do(s.NextWork, side ? 1 : 0);
            Do(s.NextWork);
            int step = s.Town.step;
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Depot), "other"), Is.False);
            Assert.That(s.Town.supply.Release("single-player"), Is.True);
            Do(s.NextWork);
            Assert.That(s.Town.step, Is.EqualTo(step));
            Assert.That(s.Town.grain, Is.EqualTo(grain - 4));
            Do(s.NextWork);
            Assert.That(s.Gold, Is.EqualTo(before + 800));
            Assert.That(s.Town.supply.Meals, Is.EqualTo(4));
            Assert.That(s.WorkPoint(WorkSite.Hearth).z, Is.Positive);
            Assert.That(s.WorkPoint(WorkSite.Diner).z, Is.Negative);
            Do(s.NextWork);
            Assert.That(s.WorkPoint(WorkSite.Diner).z, Is.Positive);
            Assert.That(s.Town.grain, Is.EqualTo(grain - 1));
            Assert.That(s.Town.Finished && s.Town.FavourAvailable, Is.True);
            Do(s.Town.Favour);
            Do(s.Town.Favour);
            Assert.That(s.Town.supply.Meals, Is.EqualTo(4));
            Assert.That(s.Town.Favour, Is.Null);
            s.AdvanceTime(2161f / s.Rules.MinutesPerSecond);
            Assert.That(s.Town.Favour?.Site, Is.EqualTo(WorkSite.Depot));
            if (s.Town.grain < 4)
            {
                Do(s.WorkAt(WorkSite.Berry));
                if (s.Town.grain < 4) Do(s.WorkAt(WorkSite.Berry));
            }
            if (s.Town.wood < 4) Do(s.WorkAt(WorkSite.Wood));
            if (s.Town.water < 3000) Do(s.WorkAt(WorkSite.Cistern));
            Do(s.Town.Favour);
            Do(s.Town.Favour);
            Assert.That(s.Town.supply.Meals, Is.EqualTo(5));
            NextEra();
            Assert.That(s.Town.supply.Meals, Is.Zero);
            Assert.That(s.Town.OnPlain, Is.True);
            var pier = s.WorkAt(WorkSite.Pier);
            Assert.That(s.WorkBlock(pier), Is.Null);
            Do(pier);
            Assert.That(s.Inventory.Count(ItemIds.FishingRod), Is.EqualTo(1));
            Assert.That(s.RankOf(SkillId.Fishing), Is.Positive);
            Assert.That(s.WorkBlock(s.WorkAt(WorkSite.Pier)), Is.Not.Null);
            Assert.That(s.Inventory.TryRemove(ItemIds.FishingRod, 1), Is.True);
            Assert.That(s.WorkBlock(s.WorkAt(WorkSite.Pier)), Is.Not.Null);
            Assert.That(s.Inventory.TryAdd(ItemIds.Timber, 1), Is.True);
            Do(s.WorkAt(WorkSite.Pier));
            Assert.That(s.Inventory.Count(ItemIds.Timber), Is.Zero);
            while (s.NextWork is { } ruin)
            {
                int choice = ruin.Id == Milestone.Trace && side ? 1 : 0;
                if (ruin.Id == Milestone.ReleasePin)
                {
                    Assert.That(ruin.Site, Is.EqualTo(side ? WorkSite.Channel : WorkSite.Lock));
                    if (!side)
                    {
                        Do(ruin, s.Town.rightPin ? 0 : 1);
                        Assert.That(s.NextWork.Id, Is.EqualTo(ruin.Id));
                        Assert.That(s.Town.alarms, Is.EqualTo(1));
                        choice = s.Town.rightPin ? 1 : 0;
                    }
                }
                Do(ruin, choice);
            }
            Assert.That(s.RankOf(SkillId.Search), Is.Positive);
            Assert.That(s.RankOf(SkillId.Disarm), Is.EqualTo(side ? 0 : 1));
            Assert.That(s.FinalChapterComplete && s.Town.Valid, Is.True);
        }

        [Test]
        public void PaidChoresDoNotInviteCustomersOrPayTwice()
        {
            var s = MarketTown();
            var old = s.ExportWorld().campProjects.settlement;
            var square = s.WorkPoint(WorkSite.Square);
            bool Act(WorkSite site, MarketAction action) =>
                s.TryCampAction(s.MarketCommand(site), (int)action, s.WorkPoint(site));
            Assert.That(Act(WorkSite.Diner, MarketAction.Sweep), Is.False);
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, square), Is.True);
            int before = s.Gold;
            Assert.That(s.Town.market.SweepPay(0), Is.EqualTo(200));
            string ticket = s.MarketCommand(WorkSite.Diner);
            Assert.That(s.TryCampAction(ticket, 0, square), Is.False);
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 1, s.WorkPoint(WorkSite.Diner)), Is.False);
            Assert.That(Act(WorkSite.Diner, MarketAction.Sweep), Is.True);
            Assert.That(s.TryCampAction(ticket, 0, s.WorkPoint(WorkSite.Diner)), Is.False);
            Assert.That(Act(WorkSite.Diner, MarketAction.Sweep), Is.False);
            Assert.That(Act(WorkSite.Cloth, MarketAction.FillA), Is.True);
            Assert.That(Act(WorkSite.Cloth, MarketAction.FillA), Is.False);
            Assert.That(s.Town.market.stock[2].store, Is.EqualTo(1));
            Assert.That(old.market.stock[2].store, Is.EqualTo(3));
            Assert.That(old.market.dust[0], Is.EqualTo(3));
            Assert.That(s.Gold - before, Is.EqualTo(300));
            Assert.That(s.Town.market.jobs, Is.EqualTo(2));
            Assert.That(s.Town.market.visits, Is.EqualTo(old.market.visits));
            // Retired stall dialogue and sales commands cannot be replayed.
            Assert.That(Act(WorkSite.Diner, (MarketAction)7), Is.False);
            Assert.That(Act(WorkSite.Diner, (MarketAction)10), Is.False);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Listen));

            if (s.Minute < 360 || s.Minute >= 1150) s.TrySleep(false);
            // A visiting resident can also be waiting for an absent shopkeeper. We need
            // both here so the player can take over before making the recommendation.
            for (int n = 0; n < 144; n++)
            {
                int k = MarketState.Index(s.NextWork.Site);
                if (s.Town.market.Visitor(k, s.WorldMinute) >= 0 && !s.Town.market.Post(k).Away) break;
                s.AdvanceTime(10);
            }
            var chosen = s.NextWork.Site;
            int shop = MarketState.Index(chosen);
            int who = s.Town.market.Visitor(shop, s.WorldMinute);
            Assert.That(who, Is.GreaterThanOrEqualTo(0));
            var counter = s.WorkPoint(chosen);
            Assert.That(s.TryCampAction(s.TalkCommand(who), (int)NeighbourTopic.Rumour, counter), Is.True);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Listen));
            Assert.That(s.TryCampAction(s.TalkCommand(who), (int)NeighbourTopic.CatchUp, counter), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Recommend));
            Assert.That(s.NextWork.Site, Is.EqualTo(chosen));
            int i = s.Town.market.WantedItem(who, s.Day, s.Date);
            int money = s.Town.market.visits[who].purse, price = s.Town.market.Price(i);
            Assert.That(s.TryCampAction(s.RecommendCommand(who, i), i, counter), Is.False);
            Assert.That(s.TryCampAction(s.ServiceCommand("cover", shop), 0, counter), Is.True);
            Assert.That(s.TryCampAction(s.RecommendCommand(who, i), i, counter, "stranger"), Is.False);
            Assert.That(s.TryCampAction(s.RecommendCommand(who, i), i, new FirePoint(1000, 1000)), Is.False);
            Assert.That(s.TryCampAction(s.RecommendCommand(who, i ^ 1), i ^ 1, counter), Is.False);
            Assert.That(s.Town.market.visits[who].purse, Is.EqualTo(money));
            int wallet = s.Gold;
            string offer = s.RecommendCommand(who, i);
            Assert.That(s.TryCampAction(offer, i, counter), Is.True);
            Assert.That(s.Gold - wallet, Is.EqualTo(s.Town.market.SalePay + price * 5 / 100));
            Assert.That(s.Town.market.visits[who].purse, Is.EqualTo(money - price));
            Assert.That(s.TryCampAction(offer, i, counter), Is.False);
            Assert.That(s.TryCampAction(s.RecommendCommand(who, i), i, counter), Is.False);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Ledger));
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, square), Is.True);
            Assert.That(s.FinalChapterComplete && !s.CanSubmitEraGoal, Is.True);
            Assert.That(Act(WorkSite.Goods, MarketAction.Sweep), Is.True);
            Assert.That(s.WorkAt(WorkSite.Goods).Game, Is.EqualTo(Craft.Service));
            Assert.That(s.Gold - before, Is.EqualTo(s.Town.market.wages));
        }

        [Test]
        public void CounterUsesTheBagAndCursorAndHonoursQuotesAndReservations()
        {
            var s = MarketTown();
            var m = s.Town.market;
            m.stock[0].demand = 6;
            int quoted = s.CounterPrice(0, ItemIds.Bread);
            Assert.That(quoted, Is.EqualTo(ItemCatalog.Get(ItemIds.Bread).Price + 200));
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 10000), Is.True);
            int purse = s.Gold;
            var here = s.WorkPoint(WorkSite.Diner);
            string buy = s.CounterCommand(0, 0, -1, true);
            Assert.That(s.TryCampAction(buy, 3, here), Is.False);
            Assert.That(s.TryCampAction(buy, 2, s.WorkPoint(WorkSite.Goods)), Is.False);
            Assert.That(s.TryCampAction(buy, 2, here), Is.True);
            Assert.That(s.TryCampAction(buy, 1, here), Is.False);
            Assert.That(s.CursorItem.ItemId, Is.EqualTo(ItemIds.Bread));
            Assert.That(s.CursorItem.Quantity, Is.EqualTo(2));
            Assert.That(s.Gold, Is.EqualTo(purse - 2 * quoted));
            Assert.That(s.StockAt(0).Count(ItemIds.Bread), Is.Zero);
            Assert.That(s.SupplyLimit(1, 0), Is.Zero);
            Assert.That(s.TryCampAction(s.CounterCommand(0, 0, 0, false), 1, here), Is.True);
            Assert.That(s.CursorItem.Quantity, Is.EqualTo(1));
            Assert.That(s.Town.market.stock[0].store, Is.EqualTo(4));
        }

        [Test]
        public void ClerkUsesCoverToCompleteWorkWithoutBringingInCustomers()
        {
            var s = MarketTown();
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Square)), Is.True);
            var before = s.Town;
            var here = s.WorkPoint(WorkSite.Diner);
            Assert.That(s.TryCampAction(s.ServiceCommand("cover", 0), 0, here), Is.True);
            Assert.That(s.Town.market.Post(0).duty, Is.EqualTo(ShopDuty.Kitchen));
            Assert.That(s.Town.market.visits, Is.EqualTo(before.market.visits));
            Assert.That(before.market.Post(0).Away, Is.False);
            s = VillageState.Restore(s.Export(), s.Rules);
            s.AdvanceTime(121f / s.Rules.MinutesPerSecond);
            Assert.That(s.Town.food, Is.EqualTo(before.food + 4));
            Assert.That(s.Town.market.Post(0).contracts, Is.EqualTo(1));
            var town = s.Town.Copy();
            int old = town.mended;
            town.market.TradeWork(town, 1, 1);
            Assert.That(town.mended, Is.EqualTo(old));
            town.market.TradeWork(town, 1, 2);
            Assert.That(town.mended, Is.EqualTo(old + 1));
            town.market.TradeWork(town, 2, 3);
            Assert.That(town.sharpened, Is.EqualTo(1));
        }

        [TestCase(true, 0)]
        [TestCase(false, 0)]
        [TestCase(false, 1)]
        [TestCase(false, 2)]
        public void TicketLocksOneItemUntilItsCarrierHandsItOver(bool serve, int k)
        {
            var s = MarketTown();
            s.Town.step = s.Town.Count;
            int i = k * 2;
            ref var p = ref s.Town.market.posts[k];
            p.request = 1; p.item = i; p.quote = 1100; p.table = serve; p.booked = s.WorldMinute - 21;
            var target = s.WorkPoint(p.Destination);
            var here = s.WorkPoint(MarketState.Site(k));
            int before = s.Gold, stock = s.Town.market.stock[i].shelf;
            Assert.That(s.TryCampAction(s.ServiceCommand("pickup", k), 0, here, "a"), Is.True);
            Assert.That(s.Town.market.Available(i), Is.EqualTo(stock - 1));
            Assert.That(s.TryCampAction(s.ServiceCommand("pickup", k), 0, here, "b"), Is.False);
            Assert.That(s.Town.market.Copy().Release("a"), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            string give = s.ServiceCommand("give", k);
            Assert.That(s.TryCampAction(give, 0, target, "b"), Is.False);
            Assert.That(s.TryCampAction(give, 0, here, "a"), Is.False);
            Assert.That(s.TryCampAction(give, 0, target, "a"), Is.True);
            Assert.That(s.TryCampAction(give, 0, target, "a"), Is.False);
            Assert.That(s.Town.market.stock[i].shelf, Is.EqualTo(stock - 1));
            Assert.That(s.Town.market.Available(i), Is.EqualTo(stock - 1));
            Assert.That(s.Gold, Is.EqualTo(before + (serve ? 100 : 300) + 55));
            Assert.That(VillageState.Restore(s.Export(), s.Rules).MarketChange, Is.Zero);
        }

        [Test]
        public void VacantCounterKeepsItsInventoryAndPublicJobs()
        {
            var s = MarketTown();
            s.Town.step = s.Town.Count;
            var square = s.WorkPoint(WorkSite.Square);
            s.Town.market.SetCrew(2);
            bool Toggle(int shop, string owner, bool manage = false) =>
                s.TryCampAction(s.ServiceCommand("role", shop), 0, square, owner, "손님", manage);
            Assert.That(Toggle(1, "a"), Is.False);
            Assert.That(Toggle(0, "a"), Is.True);
            Assert.That(Toggle(0, "b"), Is.False);
            Assert.That(s.WorkAt(WorkSite.Diner).Game, Is.EqualTo(Craft.Service));
            s.Town.market.RecordSale(0, 11);
            Assert.That(s.TryCampAction(s.ServiceCommand("collect", 0), 0, square, "b"), Is.False);
            Assert.That(s.TryCampAction(s.ServiceCommand("collect", 0), 0, square, "a"), Is.True);
            Assert.That(s.MarketChange, Is.EqualTo(33));
            Assert.That(Toggle(0, "b", true), Is.True);
            Assert.That(s.Town.market.Post(0).Assigned, Is.False);
            Assert.That(Toggle(0, "b"), Is.True);
            Assert.That(Toggle(0, "b"), Is.True);
            Assert.That(s.Town.market.Available(0), Is.EqualTo(1));
            Assert.That(s.Town.market.Valid, Is.True);
        }

        [TestCase(false, false, 20, true)]
        [TestCase(true, false, 20, false)]
        [TestCase(false, true, 20, false)]
        [TestCase(false, false, 0, false)] // The owner returns just in time.
        public void EmptyCounterOnlyCostsTheJobWhenAShopperActuallyGivesUp(bool comesBack, bool quiet, int headStart, bool failed)
        {
            double start = VillageCalendar.Clock(5, 480);
            var town = Settlement.Start(4, null, start);
            town.step = 1;
            var m = town.market;
            m.Cover(0, start, "clerk", "나");
            for (int j = 0; j < m.visits.Length; j++)
                m.visits[j] = new MarketVisit { shop = -1, purse = 7000 };
            if (!quiet) { m.visits[0].shop = 0; m.visits[0].departed = start - headStart; }
            int i = quiet ? 0 : m.WantedItem(0, 5, new SeasonalCalendarRules().DateAt(5));
            FirePoint? Position(string id) => comesBack && m.nextTick > start + 80 ?
                town.Point(WorkSite.Diner, (155,-216)) : null;
            town.WorkUntil(start + 60, locate: Position);
            Assert.That(m.Post(0).Staffed, Is.True);
            town.WorkUntil(start + 100 - headStart, locate: Position);
            Assert.That(m.Post(0).Staffed, Is.EqualTo(!failed));
            Assert.That(m.Post(0).failed == "clerk", Is.EqualTo(failed));
            Assert.That(m.stock[i].sold, Is.EqualTo(!failed && !quiet ? 1 : 0));
        }

        [Test]
        public void ARecommendationExpiresWhenTheQuoteChangesOrTheCustomerReturns()
        {
            var s = MarketTown();
            var here = s.WorkPoint(WorkSite.Diner);
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Square)), Is.True);
            var m = s.Town.market;
            m.Cover(0, s.WorldMinute, "clerk", "점원");
            m.visits[0] = new MarketVisit { shop = 0, departed = s.WorldMinute - 60, purse = 7000 };
            int item = m.WantedItem(0, s.Day, s.Date);
            m.stock[item].demand = 0;
            string offer = s.RecommendCommand(0, item);
            int gold = s.Gold, available = m.Available(item);
            bool Sell(string quote) => s.TryCampAction(quote, item, here, "clerk");
            m.stock[item].demand = 3;
            Assert.That(Sell(offer), Is.False);
            m.stock[item].demand = 0;
            m.visits[0].departed += 20;
            Assert.That(Sell(offer), Is.False);
            Assert.That(Sell(s.RecommendCommand(0, item ^ 1)), Is.False);
            Assert.That(s.Gold, Is.EqualTo(gold));
            Assert.That(m.Available(item), Is.EqualTo(available));
            Assert.That(m.visits[0].purse, Is.EqualTo(7000));
            int current = m.WantedItem(0, s.Day, s.Date);
            Assert.That(Sell(s.RecommendCommand(0, current)), Is.True);
        }

        [Test]
        public void TownBuyersTalkBeforeOrderingAndCheckOutOnlyOnce()
        {
            double start = VillageCalendar.Clock(5, 480);
            var town = Settlement.Start(4, null, start);
            var calendar = new SeasonalCalendarRules();
            var m = town.market;
            m.visits[0] = new MarketVisit { shop = 0, departed = start, purse = 7000 };
            int item = m.WantedItem(0, 5, calendar.DateAt(5));
            Assert.That(m.TryPurchase(0, item), Is.False);
            town.WorkUntil(start + MarketState.Walk, calendar);
            Assert.That(m.visits[0].step, Is.EqualTo(CustomerStep.Talking));
            Assert.That(m.TryPurchase(0, item), Is.False);
            town.WorkUntil(start + MarketState.Walk + MarketState.Interval, calendar);
            Assert.That(m.visits[0].step, Is.EqualTo(CustomerStep.Trading));
            Assert.That(m.TryPurchase(0, item + 2), Is.False);
            Assert.That(m.stock[item].sold, Is.Zero);
            town.WorkUntil(start + MarketState.Checkout, calendar);
            Assert.That(m.visits[0].sold, Is.True);
            Assert.That(m.TryPurchase(0, item), Is.False);
            Assert.That(m.stock[item].sold, Is.EqualTo(1));
            Assert.That(m.wages, Is.Zero);
        }

        [Test]
        public void ResidentsWearCompleteMixesAndOnlyClothingChangesAtFestivals()
        {
            static string Lower(System.Collections.Generic.IReadOnlyDictionary<EquipmentSlot, string> clothes) =>
                clothes.TryGetValue(EquipmentSlot.Legs, out var skirt) ? skirt : clothes[EquipmentSlot.Waist];
            var calendar = new SeasonalCalendarRules();
            var festival = Enumerable.Range(1, 400).First(day => calendar.DateAt(day).Festival == FestivalPhase.Celebration);
            int workday = festival + 2;
            for (int who = 0; who < NeighbourNote.Count; who++)
            {
                var before = TownWardrobe.Outfit(who, workday, calendar.DateAt(workday));
                Assert.That(before.Keys, Is.SupersetOf(new[] { EquipmentSlot.Body,
                    EquipmentSlot.Hands, EquipmentSlot.Feet }));
                Assert.That(before.ContainsKey(EquipmentSlot.Legs) ^ before.ContainsKey(EquipmentSlot.Waist), Is.True);
                Assert.That(before.Count, Is.InRange(4, 6));
                foreach (var pair in before)
                    Assert.That(ItemCatalog.Get(pair.Value).EquipmentSlot, Is.EqualTo(pair.Key));
                var after = TownWardrobe.Outfit(who, festival, calendar.DateAt(festival));
                Assert.That(before[EquipmentSlot.Body] != after[EquipmentSlot.Body] ||
                    Lower(before) != Lower(after), Is.True, NeighbourNote.Name(who));
                Assert.That(TownWardrobe.Outfit(who, workday, calendar.DateAt(workday)), Is.EquivalentTo(before));
            }
        }

        [Test]
        public void AYearOfOutfitsUsesTheSeparatesAndOnlyFitsAccessoriesToTheirOwnSlot()
        {
            var calendar = new SeasonalCalendarRules();
            var worn = new HashSet<string>();
            for (int day = 1; day <= calendar.DaysPerYear; day++)
            {
                var date = calendar.DateAt(day);
                for (int who = 0; who < NeighbourNote.Count; who++)
                {
                    var gear = TownWardrobe.Outfit(who, day, date);
                    foreach (var (slot, id) in gear)
                    {
                        Assert.That(ItemCatalog.Get(id).EquipmentSlot, Is.EqualTo(slot), id);
                        worn.Add(id);
                    }
                    if (NeighbourNote.Name(who) == "에다")
                    {
                        Assert.That(gear.ContainsKey(EquipmentSlot.Head), Is.EqualTo(date.Season == VillageSeason.Beltane));
                        Assert.That(gear.ContainsKey(EquipmentSlot.Outerwear), Is.EqualTo(date.Season != VillageSeason.Beltane));
                    }
                }
            }
            foreach (var piece in TownWardrobe.Pieces.Skip(5 * 4))
                Assert.That(worn.Contains(piece.Id), Is.True, piece.Id);
        }

        [Test]
        public void TheClothierSellsFittedPartsOncePerDayThroughTheSameCounter()
        {
            var s = MarketTown();
            s.Town.market.stock[2].shelf = s.Town.market.stock[3].shelf = MarketState.Slots;
            var stock = s.StockAt(1);
            var offers = s.StockAt(1, recommending: true);
            foreach (var cut in TownWardrobe.Pieces)
            {
                Assert.That(stock.Count(cut.Id), Is.EqualTo(1), cut.Id);
                Assert.That(offers.Count(cut.Id), Is.Zero);
                Assert.That(s.CounterPrice(1, cut.Id), Is.EqualTo(cut.Price));
                Assert.That(s.CounterPrice(0, cut.Id), Is.Zero);
            }
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 10000), Is.True);
            int purse = s.Gold;
            var here = s.WorkPoint(MarketState.Site(1));
            const string id = "watch_boots";
            int index = VillageState.ProductIndex(id);
            string Buy() => s.CounterCommand(1, index, -1, false);
            Assert.That(s.TryCampAction(Buy(), 2, here), Is.False);
            Assert.That(s.TryCampAction(s.CounterCommand(0, index, -1, false), 1, s.WorkPoint(WorkSite.Diner)), Is.False);
            Assert.That(s.TryCampAction(Buy(), 1, here), Is.True);
            Assert.That(s.Gold, Is.EqualTo(purse - ItemCatalog.Get(id).Price));
            Assert.That(s.TryEquip(s.Inventory.Entries.Single(row => row.ItemId == id).Id), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Equipment[EquipmentSlot.Feet], Is.EqualTo(id));
            Assert.That(s.StockAt(1).Count(id), Is.Zero);
            Assert.That(s.TryCampAction(Buy(), 1, here), Is.False);
            Assert.That(s.Town.market.SoldOn(s.Day + 1), Is.Zero);
            Assert.That(s.Town.market.stock[2].shelf, Is.EqualTo(MarketState.Slots));
        }

        [Test]
        public void MajungbulSeparatesRequireTheHillShopAndKeepTheirEmbroideryAndStockOnReload()
        {
            var s = MarketTown();
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 10000), Is.True);
            Assert.That(TownWardrobe.Index("ember_cape"), Is.EqualTo(33));
            var cuts = TownWardrobe.Pieces.Where(piece => TownWardrobe.MajungbulExclusive(piece.Id)).ToArray();
            Assert.That(cuts.Length, Is.EqualTo(10));
            var snapshot = s.StockAt(1).Export();
            Assert.That(snapshot.Length, Is.LessThanOrEqualTo(ConversationSnapshot.MaximumStockEntries));
            var restored = ConversationSnapshot.RestoreStock(ConversationWindow.MerchantShop, snapshot);
            foreach (var cut in cuts)
            {
                Assert.That(restored.Count(cut.Id), Is.EqualTo(1), cut.Id);
                Assert.That(s.StockAt(2).Count(cut.Id), Is.Zero);
                Assert.That(s.MaximumBuyQuantity(cut.Id), Is.Zero);
                Assert.That(s.TryBuy(cut.Id), Is.False);
            }
            const string id = "keeper_cap";
            var command = s.CounterCommand(1, VillageState.ProductIndex(id), -1, false);
            Assert.That(s.TryCampAction(command, 1, s.WorkPoint(WorkSite.Cloth)), Is.True);
            Assert.That(s.TryEquip(s.Inventory.Entries.Single(row => row.ItemId == id).Id), Is.True);
            Assert.That(s.TryDyeEquipment(EquipmentSlot.Head, "embroidery", "cloth_dye", "indigo"), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.EquippedCondition(EquipmentSlot.Head).DyeFor("embroidery")?.color, Is.EqualTo("indigo"));
            Assert.That(s.StockAt(1).Count(id), Is.Zero);
            Assert.That(s.StockAt(1).Count("majung_cape"), Is.EqualTo(1));
        }

        [Test]
        public void AnExistingHillShopPieceCanBeResoldWithoutCreatingAnotherOne()
        {
            var seller = new VillageState();
            var buyer = new VillageState();
            const string id = "outing_waist";
            Assert.That(seller.Inventory.TryAdd(id, 1), Is.True);
            var entry = seller.Inventory.Entries.Single(row => row.ItemId == id);
            Assert.That(seller.TryDyeItem(entry.Id, "binding", "cloth_dye", "leaf"), Is.True);
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, entry.Spec.Price), Is.True);
            Assert.That(seller.TryListPersonalShopItem(entry.Id), Is.True);
            Assert.That(seller.TrySellPersonalShopItem(buyer, entry.Id), Is.True);
            Assert.That(seller.Inventory.Count(id), Is.Zero);
            var acquired = buyer.Inventory.Entries.Single(row => row.ItemId == id);
            Assert.That(acquired.Condition.DyeFor("binding")?.color, Is.EqualTo("leaf"));
        }

        [Test]
        public void CloaksKeepTheirOwnStockAboveBit31AndTheirOwnDyeAfterReload()
        {
            var s = MarketTown();
            var here = s.WorkPoint(MarketState.Site(1));
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 10000), Is.True);
            const string id = "wayfarer_cape";
            int index = TownWardrobe.Index(id);
            Assert.That(index, Is.GreaterThanOrEqualTo(32));
            Assert.That(s.TryCampAction(s.CounterCommand(1, VillageState.ProductIndex(id), -1, false), 1, here), Is.True);
            Assert.That(s.TryEquip(s.Inventory.Entries.Single(row => row.ItemId == id).Id), Is.True);
            var slot = EquipmentSlot.Outerwear;
            Assert.That(s.TryDyeEquipment(slot, "fabric", "cloth_dye", "madder"), Is.True);
            Assert.That(s.TryDyeEquipment(slot, "trim", "cloth_dye", "indigo"), Is.True);
            Assert.That(s.TryDyeEquipment(slot, "hardware", "iron_oxide", "blue_steel"), Is.True);
            Assert.That(s.TryDyeEquipment(slot, "hardware", "cloth_dye", "indigo"), Is.False);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.StockAt(1).Count(id), Is.Zero);
            Assert.That(s.StockAt(1).Count(TownWardrobe.Pieces[index - 32].Id), Is.EqualTo(1));
            Assert.That(s.EquippedCondition(slot).DyeFor("fabric")?.color, Is.EqualTo("madder"));
            Assert.That(s.EquippedCondition(slot).DyeFor("trim")?.color, Is.EqualTo("indigo"));
            Assert.That(s.EquippedCondition(slot).DyeFor("hardware")?.color, Is.EqualTo("blue_steel"));
            Assert.That(s.TryUnequip(slot), Is.True);
            Assert.That(s.Inventory.Entries.Single(row => row.ItemId == id).Condition.DyeFor("trim")?.color, Is.EqualTo("indigo"));
        }

        [Test]
        public void AClerkCannotBuyFromThemselfOrFromAnEmptyCounter()
        {
            var s = MarketTown();
            var here = s.WorkPoint(WorkSite.Diner);
            var m = s.Town.market;
            m.Cover(0, s.WorldMinute, "clerk", "점원");
            s.Inventory.TryAdd(ItemIds.Gold, 10000);
            s.MarketPosition = id => id == "clerk" ? here : null;
            bool Buy(string id) => s.TryCampAction(s.CounterCommand(0, 0, -1, false), 1, here, id);
            Assert.That(Buy("clerk"), Is.False);
            s.MarketPosition = _ => null;
            Assert.That(Buy("other"), Is.False);
            s.MarketPosition = _ => here;
            Assert.That(Buy("other"), Is.True);
            Assert.That(s.Inventory.Count(ItemIds.Bread), Is.EqualTo(1));
        }

        [TestCase("campcook", (int)WorkSite.Store, "mushroom")]
        [TestCase("campwoodcutter", (int)WorkSite.Wood, "potato")]
        [TestCase("camphunter", (int)WorkSite.Hearth, "pond_fish")]
        public void CampFriendsShareTheirFavouriteIngredientAfterGettingAcquainted(string id, int site, string food)
        {
            var s = MarketTown();
            int who = NeighbourNote.Companion(id);
            s.Rules.FavouriteFoods[who] = food;
            bool Talk(NeighbourTopic topic) => s.TryCampAction(s.TalkCommand(who), (int)topic, s.WorkPoint((WorkSite)site));
            Assert.That(Talk(NeighbourTopic.Meal), Is.False);
            Assert.That(Talk(NeighbourTopic.CatchUp), Is.True);
            Assert.That(Talk(NeighbourTopic.Rumour), Is.True);
            Assert.That(Talk(NeighbourTopic.Meal), Is.True);
            Assert.That(s.LastMessage, Does.Contain(ItemCatalog.Get(food).Name));
            int page = 0;
            var layout = new HandworkLayout();
            layout.DrawNeighbours(s, ref page);
            Assert.That(layout.Art.Any(mark => mark.Kind == Ink.Picture && mark.Content == food), Is.True);
            Assert.That(s.Town.market.InterviewCount, Is.Zero);
        }

        [Test]
        public void TheNotebookOnlyShowsHeardInformationAndKeepsTheDateOfTheStory()
        {
            var s = MarketTown();
            var layout = new HandworkLayout();
            int page = 5;
            bool Printed(string text) => layout.Art.Any(mark => mark.Content == text);
            Assert.That(layout.DrawNeighbours(s, ref page), Is.EqualTo(1));
            Assert.That(page, Is.Zero);
            Assert.That(Printed(NeighbourNote.Name(0)), Is.False);
            int day = s.Day, fashion = 2 + MarketState.Trend(day, 1);
            Assert.That(Printed(MarketState.Name(fashion)), Is.False);
            var home = s.WorkPoint(MarketState.People[0].home);
            Assert.That(s.TryCampAction(s.TalkCommand(0), (int)NeighbourTopic.Rumour, home), Is.True);
            s.AdvanceTime(3 * 1440 / s.Rules.MinutesPerSecond);
            Assert.That(s.Day, Is.EqualTo(day + 3));
            layout.DrawNeighbours(s, ref page);
            Assert.That(Printed(MarketState.Name(fashion)), Is.True);
            Assert.That(Printed(MarketState.Name(fashion ^ 1)), Is.False);
            Assert.That(Printed(NeighbourNote.Name(0)), Is.True);
            Assert.That(Printed(NeighbourNote.Name(1)), Is.False);
            for (int i = 1; i < 7; i++) s.Neighbours[i].conversations = 1;
            Assert.That(layout.DrawNeighbours(s, ref page), Is.EqualTo(2));
            Assert.That(Printed(NeighbourNote.Name(6)), Is.False);
            page = 1;
            layout.DrawNeighbours(s, ref page);
            Assert.That(Printed(NeighbourNote.Name(6)), Is.True);
            Assert.That(Printed(NeighbourNote.Name(0)), Is.False);
        }

        [Test]
        public void UnstaffedShopsUseTheSameClockThroughSaveAndFastForward()
        {
            var start = VillageCalendar.Clock(5, 480);
            var a = Settlement.Start(4, null, start);
            var b = a.Copy();
            var calendar = new SeasonalCalendarRules();
            for (int n = 1; n <= 36; n++)
            {
                a.WorkUntil(start + n * 20, calendar);
                Assert.That(a.Valid, Is.True);
                Assert.That(a.market.visits.Where(v => v.shop >= 0).GroupBy(v => v.shop).All(g => g.Count() == 1), Is.True);
            }
            b.WorkUntil(start + 720, calendar);
            Assert.That(a.market.stock.Sum(v => v.sold), Is.GreaterThan(0));
            Assert.That(b.market.stock, Is.EqualTo(a.market.stock));
            Assert.That(b.market.visits, Is.EqualTo(a.market.visits));
            Assert.That(b.market.jobs + b.market.wages, Is.Zero);
            a.market.stock[1].shelf = 4;
            Assert.That(a.Valid, Is.False);
            Assert.That(b.Valid, Is.True);
            b.WorkUntil(start + 30 * 1440, calendar);
            Assert.That(b.Valid && !b.Working, Is.True);
            Assert.That(b.market.visits.All(v => v.shop < 0), Is.True);
        }

        [Test]
        public void PurchasingRestockingAndProductionConserveItems()
        {
            var s = MarketTown();
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Square)), Is.True);
            Assert.That(s.Inventory.TryAdd(ItemIds.Gold, 10000), Is.True);
            bool Act(MarketAction action) => s.TryCampAction(s.MarketCommand(WorkSite.Diner), (int)action, s.WorkPoint(WorkSite.Diner));
            int money = s.Gold;
            bool Buy() => s.TryCampAction(s.CounterCommand(0, 0, -1, false), 1, s.WorkPoint(WorkSite.Diner));
            Assert.That(Buy(), Is.True);
            Assert.That(Buy(), Is.True);
            Assert.That(Buy(), Is.False);
            Assert.That(s.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
            Assert.That(s.Gold, Is.EqualTo(money - 2 * ItemCatalog.Get(ItemIds.Bread).Price));
            Assert.That(Act(MarketAction.FillA), Is.True);
            Assert.That(s.Town.market.stock[0].shelf, Is.EqualTo(3));
            Assert.That(s.Town.market.stock[0].store, Is.Zero);
            int grain = s.Town.grain;
            Assert.That(s.TryCampAction(s.ServiceCommand("cover", 0), 0, s.WorkPoint(WorkSite.Diner)), Is.True);
            Assert.That(s.Town.market.Post(0).duty, Is.EqualTo(ShopDuty.Collect));
            Assert.That(Buy(), Is.False);
            s.AdvanceTime(31f / s.Rules.MinutesPerSecond);
            Assert.That(s.Town.market.stock[0].store, Is.Zero);
            s.AdvanceTime(90f / s.Rules.MinutesPerSecond);
            Assert.That(s.Town.market.stock[0].store + s.Town.market.stock[0].shelf + s.Town.market.stock[0].sold,
                Is.EqualTo(8));
            Assert.That(s.Town.grain, Is.LessThan(grain));
        }

        [Test]
        public void AQuietMarketPointsToAResidentAndLetsUsLearnAtTheirWorkplace()
        {
            var s = MarketTown();
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Square)), Is.True);
            Assert.That(s.TryCampAction(s.MarketCommand(WorkSite.Cloth), (int)MarketAction.FillA, s.WorkPoint(WorkSite.Cloth)), Is.True);
            Assert.That(s.TryCampAction(s.MarketCommand(WorkSite.Goods), (int)MarketAction.Sweep, s.WorkPoint(WorkSite.Goods)), Is.True);
            Assert.That(s.Town.market.visits.All(visit => visit.shop < 0), Is.True);
            int who = s.InterviewTarget(s.NextWork);
            Assert.That(who, Is.EqualTo(0));
            Assert.That(QuestProgress.EraObjectives(s)[1].Text, Does.Contain(NeighbourNote.Name(who)));
            Assert.That(s.TryCampAction(s.TalkCommand(who), (int)NeighbourTopic.CatchUp,
                s.WorkPoint(MarketState.People[who].home)), Is.True);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Recommend));
            Assert.That(s.InterviewTarget(s.NextWork), Is.EqualTo(-1));
            Assert.That(s.Town.market.visits.All(visit => visit.shop < 0), Is.True);
        }

        [Test]
        public void EarlyDisplayWorkAndConversationsCountWithoutChangingVisitingHours()
        {
            var s = MarketTown();
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Square)), Is.True);
            bool Act(WorkSite site, MarketAction action) => s.TryCampAction(s.MarketCommand(site), (int)action, s.WorkPoint(site));
            Assert.That(Act(WorkSite.Cloth, MarketAction.FillA), Is.True);
            Assert.That(Act(WorkSite.Goods, MarketAction.Sweep), Is.True);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Listen));
            Assert.That(s.WorkAt(WorkSite.Square).Game, Is.EqualTo(Craft.Notebook));
            int before = s.Gold;
            var layout = new HandworkLayout();
            for (int n = 0; n < 144 && !s.Town.market.KnowsCustomers; n++)
            {
                s.AdvanceTime(10);
                for (int shop = 0; shop < 3; shop++)
                {
                    var m = s.Town.market;
                    int who = m.Visitor(shop, s.WorldMinute);
                    if (who < 0 || m.notes[who] != 0) continue;
                    var site = MarketState.Site(shop);
                    bool Chat(NeighbourTopic topic) => s.TryCampAction(s.TalkCommand(who), (int)topic, s.WorkPoint(site));
                    Assert.That(Chat(NeighbourTopic.CatchUp), Is.True);
                    Assert.That(Chat(NeighbourTopic.Rumour), Is.True);
                    Assert.That(s.Town.market.visits[who].departed, Is.EqualTo(m.visits[who].departed));
                    Assert.That(s.Town.market.visits[who].purse, Is.EqualTo(m.visits[who].purse));
                    Assert.That(s.Town.market.visits[who].sold, Is.False);
                    Assert.That(m.notes[who], Is.Zero);
                    Assert.That(s.Town.market.notes[who], Is.EqualTo(8 | 1 << shop));
                }
            }
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Gold, Is.EqualTo(before));
            Assert.That(s.Town.market.KnowsCustomers, Is.True);
            Assert.That(s.Town.market.InterviewCount, Is.GreaterThanOrEqualTo(3));
            layout.DrawNotebook(s, -1);
            Assert.That(layout.At(1214, 62), Is.EqualTo(HandworkLayout.Close));
            Assert.That(layout.Art.Any(x => x.Content?.Contains("판매 수당 500 Gold") == true &&
                x.Content.Contains("판촉 보너스 판매가의 5%")), Is.True);
        }

        [Test]
        public void AConversationAtHomeRecordsOnlyHeardFactsWithoutAJobOrAShopVisit()
        {
            var s = MarketTown();
            var home = s.WorkPoint(WorkSite.Field);
            var before = s.Export();
            bool Talk(NeighbourTopic topic) => s.TryCampAction(s.TalkCommand(0), (int)topic, home);
            Assert.That(s.Neighbours[0].Known, Is.False);
            Assert.That(s.TryCampAction(s.TalkCommand(0), 0, new FirePoint(-900, 900)), Is.False);
            Assert.That(s.TryCampAction(s.TalkCommand(99), 0, home), Is.False);
            Assert.That(Talk(NeighbourTopic.Meal), Is.False);
            Assert.That(Talk(NeighbourTopic.CatchUp), Is.True);
            Assert.That(Talk(NeighbourTopic.CatchUp), Is.True);
            Assert.That(s.Neighbours[0].Familiar, Is.False);
            Assert.That(Talk(NeighbourTopic.Rumour), Is.True);
            Assert.That(s.TryCampAction(s.TalkCommand(0), 2, home), Is.False); // Retired fashion question.
            Assert.That(s.Neighbours[0].Familiar, Is.True);
            Assert.That(Talk(NeighbourTopic.Meal), Is.True);
            Assert.That(Talk(NeighbourTopic.Colour), Is.True);
            Assert.That(Talk(NeighbourTopic.Utensils), Is.True);
            Assert.That(s.Neighbours[0].facts, Is.EqualTo(15));
            Assert.That(s.Neighbours[1].Known, Is.False);
            Assert.That(before.neighbours[0].Known, Is.False);
            Assert.That(s.Town.market.visits, Is.EqualTo(before.campProjects.settlement.market.visits));
            Assert.That(s.Town.market.jobs, Is.Zero);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Hire));
            int day = s.Day;
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Neighbours[0].Details(0), Does.Contain("빵"));
            Assert.That(s.Neighbours[0].rumourDay, Is.EqualTo(day));
            Assert.That(s.Neighbours[0].fashionDay, Is.EqualTo(day));
            Assert.That(s.Neighbours[0].Familiar, Is.True);
        }

        [Test]
        public void TownWorkIsSharedButConversationsStayWithTheSpeakerAcrossReconnections()
        {
            var s = MarketTown();
            var saved = new CampaignRecord
            {
                schema = CampaignRecord.CurrentSchema, worldId = Guid.NewGuid().ToString("N"),
                world = s.ExportWorld(),
                profiles = new[]
                {
                    new CampaignProfile { identity = "one", id = "one", name = "One", enteredEra = s.Era, character = s.Export() },
                    new CampaignProfile { identity = "two", id = "two", name = "Two", enteredEra = s.Era, character = s.Export() }
                }
            };
            var sites = new Dictionary<string, string>();
            var server = new VillageCampaign(s.Rules, sites, 0, 0, saved);
            var home = s.WorkPoint(MarketState.People[0].home);
            foreach (string id in new[] { "one", "two" })
            {
                Assert.That(server.Connect(id, id, out _), Is.True);
                var checkpoint = s.Export();
                checkpoint.playerX = home.x;
                checkpoint.playerZ = home.z;
                Assert.That(server.Checkpoint(id, checkpoint), Is.True);
            }
            foreach (var topic in new[] { NeighbourTopic.CatchUp, NeighbourTopic.Rumour, NeighbourTopic.Meal, NeighbourTopic.Origin })
                Assert.That(server.Perform("one", CampaignAction.HelpCamp, s.TalkCommand(0), (int)topic, false, out string line),
                    Is.True, line);
            Assert.That(server.Checkpoint("one", s.Export()), Is.True);
            var restored = new VillageCampaign(s.Rules, sites, 0, 0, server.Export());
            Assert.That(restored.Connect("one", "One", out var first), Is.True);
            Assert.That(restored.Connect("two", "Two", out var second), Is.True);
            var a = VillageState.Restore(first.character, s.Rules);
            var b = VillageState.Restore(second.character, s.Rules);
            Assert.That(a.Neighbours[0].Familiar, Is.True);
            Assert.That(a.Neighbours[0].Details(0), Does.Contain("빵"));
            Assert.That(a.Neighbours[0].HasOrigin, Is.True);
            Assert.That(b.Neighbours[0].HasOrigin, Is.False);
            Assert.That(b.Neighbours[0].Known, Is.False);
            Assert.That(b.Town.market.InterviewCount, Is.EqualTo(1));
        }

        [Test]
        public void MovingTheJobToAnotherCounterPreservesTheAdvisersIdentity()
        {
            var state = MarketTown();
            var town = state.Town;
            town.step = Array.FindIndex(SettlementStory.Chapter(town.era), order => order.Id == Milestone.Sweep);
            var market = town.market;
            Array.Clear(market.dust, 0, market.dust.Length);
            market.dust[1] = 2;
            var work = town.Current(false);
            Assert.That(work.Site, Is.EqualTo(WorkSite.Cloth));
            Assert.That(work.Speaker, Is.EqualTo("라온"));
            Assert.That(work.Speaker, Is.Not.EqualTo(market.Keeper(1)));
        }

        [Test]
        public void EveryResidentHasTheirOwnAccountOfTheSameNews()
        {
            var accounts = new HashSet<string>();
            for (int i = 0; i < NeighbourNote.Count; i++)
            {
                Assert.That(NeighbourNote.Index(NeighbourNote.Name(i)), Is.EqualTo(i));
                for (int key = 1; key <= 10; key++)
                {
                    string line = ResidentRumours.Hear(i, key);
                    Assert.That(line, Is.Not.Empty);
                    Assert.That(accounts.Add(line), Is.True, line);
                }
                string trend = CustomerDialogue.TrendTalk(i, "하늘빛 옷");
                Assert.That(trend, Does.Contain("하늘빛 옷"));
                Assert.That(accounts.Add(trend), Is.True, trend);
            }
            for (int k = 0; k < MarketState.Slots; k++)
                foreach (int i in new[] { MarketState.People.Length + k, MarketState.Relief(k) })
                {
                    string greeting = CustomerDialogue.CounterGreeting(i);
                    Assert.That(greeting, Is.Not.Empty);
                    Assert.That(accounts.Add(greeting), Is.True, greeting);
                }
        }

        [Test]
        public void StoriesBelongToTheListenerAndDoNotCountAsSalesResearch()
        {
            var state = MarketTown();
            var layout = new HandworkLayout();
            int page = 0;
            bool Ask(NeighbourTopic topic) => state.TryCampAction(state.TalkCommand(0), (int)topic, state.WorkPoint(WorkSite.Field));
            var story = ResidentStory.For(0);
            Assert.That(Ask(NeighbourTopic.Origin), Is.False);
            Assert.That(Ask(NeighbourTopic.CatchUp), Is.True);
            Assert.That(Ask(NeighbourTopic.Rumour), Is.True);
            var stock = state.Town.market;
            int facts = stock.notes[0];
            layout.DrawNeighbours(state, ref page, 0);
            Assert.That(layout.OpenStory, Is.EqualTo(-1));
            Assert.That(state.TryCampAction(state.TalkCommand(0), (int)NeighbourTopic.Origin,
                new FirePoint(-900, -900)), Is.False);
            Assert.That(Ask(NeighbourTopic.Origin), Is.True);
            Assert.That(state.LastMessage, Is.EqualTo(story.Origin));
            Assert.That(Ask(NeighbourTopic.Origin), Is.False);
            Assert.That(Ask(NeighbourTopic.Memory), Is.False);
            Assert.That(state.Town.market.notes[0], Is.EqualTo(facts));
            Assert.That(state.Town.market, Is.SameAs(stock));
            state = VillageState.Restore(state.Export(), state.Rules);
            layout.DrawNeighbours(state, ref page, 0);
            Assert.That(layout.OpenStory, Is.Zero);
            Assert.That(layout.Art.Any(m => m.Content == story.Origin), Is.True);
            Assert.That(layout.Art.Any(m => m.Content == story.Memory || m.Content == story.FollowUp), Is.False);
            for (int i = 0; i < 2; i++)
            {
                state.AdvanceTime(1440 / state.Rules.MinutesPerSecond);
                Assert.That(Ask(NeighbourTopic.Rumour), Is.True);
            }
            Assert.That(Ask(NeighbourTopic.Memory), Is.True);
            Assert.That(state.LastMessage, Is.EqualTo(story.Memory));
            state = VillageState.Restore(state.Export(), state.Rules);
            Assert.That(Ask(NeighbourTopic.Memory), Is.False);
            Assert.That(state.Neighbours[0].HasMemory, Is.True);
            Assert.That(state.Neighbours[0].RecallsStory(state.Day), Is.True);
            Assert.That(state.Neighbours[0].RecallsStory(state.Day + 1), Is.True);
            Assert.That(state.Neighbours[0].RecallsStory(state.Day + 2), Is.False);
            Assert.That(state.Neighbours[1].HasOrigin, Is.False);
            layout.DrawNeighbours(state, ref page, 0);
            Assert.That(layout.Art.Any(m => m.Content == story.Memory), Is.True);
            layout.DrawNeighbours(state, ref page);
            Assert.That(layout.Art.Any(m => m.Content == story.Memory), Is.False);
            Assert.That(layout.Art.Any(m => m.Content == "요즘 유행"), Is.True);
        }

        [Test]
        public void EveryResidentCanShareBothMemoriesAtTheirOwnWorkplace()
        {
            var s = OpenMarkets(6);
            for (int era = 4; era < 6; era++)
            {
                s.Town.step = s.Town.Count;
                Assert.That(s.TryProposeEraGoal("leader") && s.TryAdvanceEra(), Is.True);
                ReceiveAndIncarnate(s);
            }
            var homes = new[] { WorkSite.Field, WorkSite.Berry, WorkSite.Cistern, WorkSite.Forge, WorkSite.Tailor,
                WorkSite.Diner, WorkSite.Cloth, WorkSite.Goods, s.Town.OnPlain ? WorkSite.Depot : WorkSite.Caravan,
                WorkSite.Pier, WorkSite.Offshore, WorkSite.Store, WorkSite.Wood, WorkSite.Hearth };
            Assert.That(homes.Length, Is.EqualTo(NeighbourNote.Count));
            var lines = new HashSet<string>();
            var layout = new HandworkLayout();
            for (int who = 0; who < homes.Length; who++)
            {
                var story = ResidentStory.For(who);
                Assert.That(story.Name, Is.EqualTo(NeighbourNote.Name(who)));
                Assert.That(story.Trade, Is.Not.Empty);
                foreach (string text in new[] { story.Origin, story.Memory, story.FollowUp, story.Reunion })
                    Assert.That(lines.Add(text) && !string.IsNullOrWhiteSpace(text), Is.True, story.Name);
                s.Neighbours[who] = new NeighbourNote { conversations = 3, daysMet = 3, lastVisitDay = s.Day };
                bool Ask(NeighbourTopic topic) => s.TryCampAction(s.TalkCommand(who), (int)topic, s.WorkPoint(homes[who]));
                Assert.That(Ask(NeighbourTopic.Memory), Is.False, story.Name);
                Assert.That(Ask(NeighbourTopic.Origin), Is.True, story.Name);
                Assert.That(s.LastMessage, Is.EqualTo(story.Origin));
                Assert.That(Ask(NeighbourTopic.Memory), Is.True, story.Name);
                Assert.That(s.LastMessage, Is.EqualTo(story.Memory));
                int page = who / layout.StoryRows.Length;
                layout.DrawNeighbours(s, ref page, who);
                Assert.That(layout.StoryRows[who % layout.StoryRows.Length], Is.EqualTo(who));
                Assert.That(layout.Art.Any(m => m.Content == story.Memory), Is.True);
            }
            int first = 0;
            layout.DrawNeighbours(s, ref first, homes.Length - 1);
            Assert.That(layout.OpenStory, Is.EqualTo(-1));
        }

        [Test]
        public void GettingToKnowSomeoneTakesDifferentDaysAndSurvivesAReload()
        {
            var s = MarketTown();
            var note = s.Neighbours[0];
            Assert.That(note.Bond, Is.Zero);
            note.conversations = 1;
            note.Met(1);
            Assert.That(note.Bond, Is.EqualTo(1));
            note.conversations |= 2;
            note.Met(1);
            note.Met(1);
            Assert.That(note.daysMet, Is.EqualTo(1));
            Assert.That(note.Bond, Is.EqualTo(2));
            note.Met(2);
            note.Met(3);
            s.Neighbours[0] = note;
            var other = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(other.Neighbours[0].Bond, Is.EqualTo(3));
            Assert.That(other.Neighbours[1].Known, Is.False);
        }

        [Test]
        public void BrowsingAskingAndTakingTheInitiativeDependOnTheResidentAndTheTrip()
        {
            var voices = CustomerDialogue.Voices;
            Assert.That(voices.Length, Is.EqualTo(MarketState.People.Length));
            Assert.That(voices.SelectMany(v => v.Hints).Distinct().Count(), Is.EqualTo(voices.Length * MarketState.Items.Length));
            Assert.That(voices.SelectMany(v => v.Browsing).Distinct().Count(), Is.EqualTo(voices.Length * 3));
            Assert.That(voices.Select(v => v.Request).Distinct().Count(), Is.EqualTo(voices.Length));
            int Invitations(int who)
            {
                var styles = Enumerable.Range(0, 10).Select(n => voices[who].Style(
                    new MarketVisit { shop = 0, departed = n * MarketState.Interval })).ToArray();
                Assert.That(styles.Contains(ShoppingStyle.Browse), Is.True);
                Assert.That(styles.Contains(ShoppingStyle.AskWhenGreeted), Is.True);
                return styles.Count(x => x == ShoppingStyle.ApproachClerk);
            }
            Assert.That(Invitations(2), Is.Zero);
            Assert.That(Invitations(4), Is.GreaterThan(Invitations(0)));
        }

        [Test]
        public void AChangeOfAppetiteIsStableThroughSaveAndRestockAndDoesNotOverwriteHabits()
        {
            var s = MarketTown();
            var visit = new MarketVisit { shop = 0, purse = 7000 };
            var here = s.WorkPoint(WorkSite.Diner);
            Assert.That(s.TryCampAction(s.WorkCommand(s.NextWork), 0, s.WorkPoint(WorkSite.Square)), Is.True);
            var m = s.Town.market;
            m.Cover(0, s.WorldMinute, "clerk", "점원");
            int usual = MarketState.Preference(4, 0, s.Day, s.Date);
            for (int age = 20; age < MarketState.Checkout; age += 20)
            {
                visit.departed = s.WorldMinute - age;
                m.visits[4] = visit;
                if (m.WantedItem(4, s.Day, s.Date) != usual) break;
            }
            int wanted = m.WantedItem(4, s.Day, s.Date);
            Assert.That(wanted, Is.EqualTo(usual ^ 1));
            Assert.That(s.TryCampAction(s.TalkCommand(4), (int)NeighbourTopic.CatchUp, here), Is.True);
            var note = s.Neighbours[4];
            Assert.That(note.Details(4), Does.Contain("빵"));
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Town.market.WantedItem(4, s.Day, s.Date), Is.EqualTo(wanted));
            Assert.That(s.TryCampAction(s.RecommendCommand(4, usual), usual, here, "clerk"), Is.False);
            Assert.That(s.LastMessage, Is.EqualTo(CustomerDialogue.Voices[4].Decline));
            Assert.That(s.TryCampAction(s.RecommendCommand(4, wanted), wanted, here, "clerk"), Is.True);
            Assert.That(s.LastMessage, Is.EqualTo(CustomerDialogue.Voices[4].Accept));
            Assert.That(s.Neighbours[4], Is.EqualTo(note));
        }

        [Test]
        public void AConversationCanRecordBothNewsAndTrendsButRepeatsDoNotCountAsAnotherDay()
        {
            var s = MarketTown();
            var here = s.WorkPoint(WorkSite.Field);
            bool Ask(NeighbourTopic topic) => s.TryCampAction(s.TalkCommand(0), (int)topic, here);
            Assert.That(s.Neighbours[0].Bond, Is.Zero);
            Assert.That(Ask(NeighbourTopic.Rumour), Is.True);
            Assert.That(s.Neighbours[0].rumourDay, Is.EqualTo(s.Day));
            Assert.That(s.Neighbours[0].fashionDay, Is.EqualTo(s.Day));
            Assert.That(s.Neighbours[0].Bond, Is.EqualTo(1));
            Assert.That(Ask(NeighbourTopic.CatchUp), Is.True);
            Assert.That(Ask(NeighbourTopic.CatchUp), Is.True);
            Assert.That(s.Neighbours[0].daysMet, Is.EqualTo(1));
            Assert.That(s.Neighbours[0].Bond, Is.EqualTo(2));
            for (int n = 0; n < 2; n++)
            {
                s.AdvanceTime(1440 / s.Rules.MinutesPerSecond);
                Assert.That(Ask(NeighbourTopic.Rumour), Is.True);
            }
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Neighbours[0].Bond, Is.EqualTo(3));
            var layout = new HandworkLayout();
            int page = 0;
            layout.DrawNeighbours(s, ref page);
            Assert.That(layout.Art.Any(mark => mark.Content == s.Neighbours[0].Relation), Is.True);
            Assert.That(layout.Art.Any(mark => mark.Kind == Ink.Bond && mark.Content == "3"), Is.True);
        }

        [Test]
        public void TasteAndFashionRespondToSeasonAndFestivalWithoutOverwritingPersonalPreferences()
        {
            var winter = new VillageDate(1, 1, 5);
            var summer = new VillageDate(1, 2, 5);
            var festival = new VillageDate(1, 1, 2);
            Assert.That(winter.Season, Is.EqualTo(VillageSeason.Samhain));
            Assert.That(summer.Season, Is.EqualTo(VillageSeason.Beltane));
            Assert.That(festival.IsFestival, Is.True);
            Assert.That(MarketState.Preference(2, 1, 1, winter), Is.EqualTo(MarketState.Preference(2, 1, 4, winter)));
            Assert.That(MarketState.Preference(4, 1, 1, summer), Is.Not.EqualTo(MarketState.Preference(4, 1, 4, summer)));
            Assert.That(MarketState.Preference(1, 0, 4, winter), Is.Not.EqualTo(MarketState.Preference(1, 0, 4, summer)));
            Assert.That(MarketState.Preference(0, 0, 4, winter), Is.Not.EqualTo(MarketState.Preference(0, 0, 4, festival)));
        }

        private static VillageState Forge(Milestone metal)
        {
            var s = NewTown();
            s.Town.step = s.Town.Count;
            Assert.That(s.TryProposeEraGoal("leader") && s.TryAdvanceEra(), Is.True);
            ReceiveAndIncarnate(s);
            s.Town.step = Array.FindIndex(SettlementStory.Chapter(2), o => o.Id == metal);
            s.Town.products = WorkshopProducts.AtStep(s.Town);
            return s;
        }

        [TestCase(false, 55, 48, 56)]
        [TestCase(true, 25, 23, 21)]
        public void SmallPiecesMeltEarlierAtTheSameHeat(bool tin, int whole, int broken, int expectedMl)
        {
            var s = Forge(tin ? Milestone.MeltTin : Milestone.MeltCopper);
            var order = s.NextWork;
            var point = s.WorkPoint(order.Site);
            StationWork Work() => s.Station(order);
            var empty = s.Export();
            for (int i = 0; i < 3; i++) Assert.That(s.TryCampAction(s.StationCommand(Work()), 1, point), Is.True);
            Assert.That(Work().Seconds, Is.EqualTo(whole));
            s.AdvanceTime(broken);
            Assert.That(Work().LiquidMl, Is.InRange(1, expectedMl - 1));
            var temperature = Work().Metal.Temperature;
            s = VillageState.Restore(empty, s.Rules);
            for (int i = 0; i < 3; i++) Assert.That(s.TryCampAction(s.StationCommand(Work(), true), 1, point), Is.True);
            Assert.That(Work().Seconds, Is.EqualTo(broken));
            Assert.That(s.TryCampAction(s.StationCommand(Work(), true), 1, point), Is.False);
            s.AdvanceTime(broken);
            Assert.That(Work().Metal.Temperature, Is.EqualTo(temperature).Within(.01));
            Assert.That(Work().Step.Action, Is.EqualTo(StationAction.Draw));
            Assert.That(Work().Measure.Limit, Is.EqualTo(expectedMl));
        }

        [Test]
        public void MixedSizesOnlyMeltAboveTheirMeltingPointAndPumpingNeverCreatesInstantLiquid()
        {
            var s = Forge(Milestone.MeltCopper);
            var order = s.NextWork;
            var point = s.WorkPoint(order.Site);
            StationWork Work() => s.Station(order);
            for (int i = 0; i < 3; i++) Assert.That(s.TryCampAction(s.StationCommand(Work(), i == 1), 1, point), Is.True);
            s.AdvanceTime(29);
            Assert.That(Work().Metal.Temperature, Is.LessThan(Handwork.CopperPoint));
            Assert.That(Work().LiquidMl, Is.Zero);
            Assert.That(s.TryCampAction(s.ScoopCommand(Work()), 1, point), Is.False);
            s.AdvanceTime(10);
            var before = Work();
            Assert.That(before.Metal.Melt(1), Is.GreaterThan(before.Metal.Melt(0)));
            Assert.That(s.TryCampAction(s.StationCommand(Work()), 1, point), Is.True);
            Assert.That(Work().LiquidMl, Is.EqualTo(before.LiquidMl));
            Assert.That(Work().Seconds, Is.LessThan(before.Seconds));
            var save = s.Export();
            s.AdvanceTime(9);
            var after = Work();
            Assert.That(after.Metal.Melt(1), Is.EqualTo(1));
            Assert.That(after.Metal.Melt(0), Is.LessThan(1));
            s = VillageState.Restore(save, s.Rules);
            s.AdvanceTime(90, paused: true);
            Assert.That(Work().LiquidMl, Is.EqualTo(before.LiquidMl));
            for (int i = 0; i < 36; i++) s.AdvanceTime(.25f);
            Assert.That(Work().LiquidMl, Is.EqualTo(after.LiquidMl));
            Assert.That(Work().Metal.Melt(0), Is.EqualTo(after.Metal.Melt(0)).Within(.001));
        }

        [Test]
        public void LadleOnlyTakesMoltenComponentsEvenAcrossSaveAndFinalMeltingInstant()
        {
            var s = Forge(Milestone.Bronze);
            var order = s.NextWork;
            var point = s.WorkPoint(order.Site);
            StationWork Work() => s.Station(order);
            for (int i = 0; i < 4; i++) Assert.That(s.TryCampAction(s.StationCommand(Work()), 1, point), Is.True);
            s.AdvanceTime(19);
            int liquid = Work().Measure.Limit;
            Assert.That(liquid, Is.InRange(1, 7));
            Assert.That(Work().Metal.CopperMl, Is.Zero);
            var scoop = s.ScoopCommand(Work());
            Assert.That(s.TryCampAction(scoop, liquid + 1, point), Is.False);
            Assert.That(s.TryCampAction(scoop, liquid, point), Is.True);
            Assert.That(Work().CanSkim, Is.False);
            Assert.That(Work().Batch.ladle.AmountOf("tin"), Is.EqualTo(liquid));
            Assert.That(Work().Batch.vessel.AmountOf("copper"), Is.EqualTo(56));
            s = VillageState.Restore(s.Export(), s.Rules);
            s.AdvanceTime(35);
            Assert.That(s.TryCampAction(scoop, 1, point), Is.False);
            Assert.That(Work().Metal.TinMl, Is.EqualTo(8));
            Assert.That(Work().Metal.CopperMl, Is.InRange(1, 55));
            var finalScoop = s.ScoopCommand(Work());
            s.AdvanceTime(2);
            Assert.That(Work().Measure.Initial, Is.EqualTo(liquid));
            Assert.That(s.TryCampAction(finalScoop, 64 - liquid, point), Is.True);
            Assert.That(Work().Step.Action, Is.EqualTo(StationAction.Pour));
            Assert.That(Work().Batch.vessel.ml, Is.Zero);
            Assert.That(Work().Batch.ladle.AmountOf("copper"), Is.EqualTo(56));
            Assert.That(Work().Batch.ladle.AmountOf("tin"), Is.EqualTo(8));
        }

        [Test]
        public void EverySplitCombinationPreservesTheAlloyAcrossOneMillilitreDraws()
        {
            foreach (var order in SettlementStory.Chapter(2).Where(o => o.Game == Craft.Smelt))
            {
                int pieces = order.Steps.Where(step => step.Material != null).Sum(step => step.Limit);
                for (int mask = 0; mask < (1 << pieces); mask++)
                {
                    var batch = new StationBatch { orderId = (int)order.Id, splitMask = mask };
                    foreach (var load in order.Steps.TakeWhile(step => step.Material != null))
                    {
                        for (batch.amount = 0; batch.amount < load.Limit; batch.amount++)
                            Assert.That(batch.Move(load, 1, null), Is.True);
                        batch.Next(order, 0, 1);
                    }
                    var initial = batch.vessel;
                    for (int second = 1; second < batch.deadline; second++)
                    {
                        var metal = new MetalCharge(order, batch, second, 1);
                        while (metal.Melted > batch.ladle.ml)
                            Assert.That(metal.Scoop(ref batch, 1), Is.True);
                        Assert.That(StationBatch.Valid(new[] { batch }, 2), Is.True);
                    }
                    var draw = new StationWork(order, batch, batch.deadline + .01, 1);
                    Assert.That(draw.Step.Action, Is.EqualTo(StationAction.Draw));
                    batch = draw.Batch;
                    Assert.That(batch.Move(draw.Step, draw.Measure.Limit, null), Is.True);
                    Assert.That(batch.vessel.ml, Is.Zero);
                    Assert.That(batch.ladle.AmountOf("copper"), Is.EqualTo(initial.AmountOf("copper")));
                    Assert.That(batch.ladle.AmountOf("tin"), Is.EqualTo(initial.AmountOf("tin")));
                }
            }
        }

        [Test]
        public void AChargeCanBeLeftToMeltAndResumedMidPourWithoutDuplicatingMetal()
        {
            var s = Forge(Milestone.Bronze);
            var bronze = s.NextWork;
            var point = s.WorkPoint(bronze.Site);
            StationWork Current() => s.Station(bronze);
            bool Use(int amount = 1) => s.TryCampAction(s.StationCommand(Current()), amount, point);

            Assert.That(s.TryCampAction(s.StationCommand(Current()), 1, default), Is.False);
            Assert.That(Use(3), Is.False);
            for (int i = 0; i < 4; i++) Assert.That(Use(), Is.True);
            var before = s.ExportWorld().campProjects.settlement;
            Assert.That(Current().Step.Tool, Is.EqualTo(StationTool.Bellows));
            Assert.That(Current().Batch.vessel.AmountOf("copper"), Is.EqualTo(56));
            Assert.That(Current().Batch.vessel.AmountOf("tin"), Is.EqualTo(8));
            Assert.That(Use(), Is.True);
            Assert.That(Use(), Is.False, "No duplicate stroke on the same frame");
            for (int n = 1; n < StationBatch.MaxPumps; n++)
            {
                s.AdvanceTime(1);
                Assert.That(Use(), Is.True);
            }
            Assert.That(before.Batch(bronze.Id).pumps, Is.Zero);
            Assert.That(Use(), Is.False);
            Assert.That(Current().Seconds, Is.EqualTo(28).Within(1));
            var lastStroke = s.StationCommand(Current());
            s.AdvanceTime(27);
            Assert.That(Current().Step.Timed, Is.True);
            s.AdvanceTime(2);
            Assert.That(s.TryCampAction(lastStroke, 1, point), Is.False, "Late stroke cannot scoop metal");
            Assert.That(Current().Step.Tool, Is.EqualTo(StationTool.Crucible));
            Assert.That(Current().Measure.Amount(.5), Is.Zero);
            Assert.That(Use(65), Is.False);
            Assert.That(Use(21), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(Current().Batch.ladle.ml, Is.EqualTo(21));
            Assert.That(Current().Measure.Limit, Is.EqualTo(43));
            Assert.That(Use(43), Is.True);
            Assert.That(Current().Step.Tool, Is.EqualTo(StationTool.Mould));
            Assert.That(Use(34), Is.True);
            var partiallyPoured = s.Export();
            s = VillageState.Restore(partiallyPoured, s.Rules);
            Assert.That(Current().Measure.Initial, Is.EqualTo(30));
            Assert.That(Current().Batch.vessel.ml, Is.EqualTo(34));
            Assert.That(Use(30), Is.True);
            Assert.That(Current().Batch.vessel.AmountOf("copper"), Is.EqualTo(56));
            Assert.That(Current().Batch.vessel.AmountOf("tin"), Is.EqualTo(8));
            Assert.That(partiallyPoured.campProjects.settlement.Batch(bronze.Id).ladle.ml, Is.EqualTo(30));
            Assert.That(Use(), Is.False, "Metal must cool first");
            s.AdvanceTime(26);
            Assert.That(Use(), Is.True);
            Assert.That(s.NextWork.Id, Is.EqualTo(Milestone.Cast));
            Assert.That(s.Town.batches, Is.Empty);
        }

        [Test]
        public void BakingReservesSuppliesWhileAnotherJobRunsAndSurvivesAClockPause()
        {
            var s = NewTown();
            s.Town.step = Array.FindIndex(SettlementStory.Chapter(1), o => o.Id == Milestone.Coal);
            s.Town.products = WorkshopProducts.AtStep(s.Town);
            s.Town.food = 6;
            s.Town.grain = 2;
            s.Town.water = 1000;
            s.Town.wood = 1;
            s.Town.nextMeal = s.WorldMinute + 720;
            var bread = s.WorkAt(WorkSite.Hearth);
            var coal = s.NextWork;
            bool Use(WorkOrder order) => s.TryCampAction(s.StationCommand(s.Station(order)), 1, s.WorkPoint(order.Site));
            Assert.That(Use(bread), Is.True);
            Assert.That(s.Town.grain + s.Town.wood + s.Town.water, Is.Zero);
            Assert.That(Use(coal), Is.True);
            s.AdvanceTime(80, paused: true);
            Assert.That(s.Station(bread).Seconds, Is.EqualTo(50));
            s.AdvanceTime(22);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Town.batches.Length, Is.EqualTo(2));
            Assert.That(Use(bread), Is.False);
            s.AdvanceTime(29);
            Assert.That(s.Station(coal).Step.Timed, Is.True);
            Assert.That(Use(bread), Is.True);
            Assert.That(s.Town.food, Is.EqualTo(18));
            Assert.That(s.Town.grain + s.Town.wood + s.Town.water, Is.Zero);
            s.AdvanceTime(5);
            Assert.That(Use(coal), Is.True, "Bellows are optional");
            Assert.That(s.Town.batches, Is.Empty);
        }

        [Test]
        public void AnotherWorkerCanCollectSoupAfterAHostRestartAndCountdownTicksStayQuiet()
        {
            var s = NewTown();
            s.Town.step = Array.FindIndex(SettlementStory.Chapter(1), o => o.Id == Milestone.Cook);
            s.Town.products = WorkshopProducts.AtStep(s.Town);
            var order = s.NextWork;
            var point = s.WorkPoint(order.Site);
            var save = s.Export();
            save.playerX = point.x;
            save.playerZ = point.z;
            var record = new CampaignRecord
            {
                schema = CampaignRecord.CurrentSchema, worldId = Guid.NewGuid().ToString("N"), world = s.ExportWorld(),
                profiles = new[] { new CampaignProfile { identity = "one", id = "one", name = "One", enteredEra = 1, character = save },
                    new CampaignProfile { identity = "two", id = "two", name = "Two", enteredEra = 1, character = s.Export() } }
            };
            var sites = new Dictionary<string, string>();
            var host = new VillageCampaign(s.Rules, sites, 0, 0, record);
            Assert.That(host.Connect("one", "One", out _), Is.True);
            Assert.That(host.Checkpoint("one", save), Is.True);
            Assert.That(host.Perform("one", CampaignAction.HelpCamp, s.StationCommand(s.Station(order)), 1, false, out var reason), Is.True, reason);
            host.Tick(5);
            s.ApplyWorld(host.World);
            QuestProgress Read()
            {
                var quests = new List<QuestProgress>();
                QuestProgress.Read(s, "one", "leader", "well", quests);
                return quests.Single(q => q.Page == VillageQuestPage.EraGoal);
            }
            var first = Read();
            host.Tick(4);
            s.ApplyWorld(host.World);
            var later = Read();
            Assert.That(later.Objectives.Last().Text, Is.Not.EqualTo(first.Objectives.Last().Text));
            Assert.That(later.ChangeFrom(first), Is.EqualTo(QuestChange.None));
            host = new VillageCampaign(s.Rules, sites, 0, 0, host.Export());
            Assert.That(host.Connect("two", "Two", out var profile), Is.True);
            var checkpoint = profile.character;
            checkpoint.playerX = point.x;
            checkpoint.playerZ = point.z;
            Assert.That(host.Checkpoint("two", checkpoint), Is.True);
            host.Tick(50);
            s.ApplyWorld(host.World);
            Assert.That(s.Station(order).Seconds, Is.EqualTo(1).Within(1));
            Assert.That(s.Station(order).Step.Timed, Is.True);
            host.Tick(2);
            s.ApplyWorld(host.World);
            var command = s.StationCommand(s.Station(order));
            Assert.That(host.Perform("two", CampaignAction.HelpCamp, command, 1800, false, out reason), Is.True, reason);
            Assert.That(host.Perform("two", CampaignAction.HelpCamp, command, 1800, false, out _), Is.False);
            Assert.That(host.World.campProjects.settlement.batches, Is.Empty);
        }

        private static void WorkThrough(VillageState s, WorkOrder order, int result)
        {
            var actor = s.WorkPoint(order.Site);
            string oldCommand = s.WorkCommand(order);
            if (order.Steps.Length == 0)
            {
                Assert.That(s.TryCampAction(oldCommand, result, actor), Is.True, order.Title + " " + s.LastMessage);
                return;
            }
            Assert.That(s.TryCampAction(oldCommand, result, actor), Is.False, "Cannot skip the stations");
            for (int n = 0; n < 20; n++)
            {
                var work = s.Station(order);
                var step = work.Step;
                if (step.Timed)
                {
                    s.AdvanceTime(work.Seconds + .05f);
                    Assert.That(s.Station(order).Batch.index, Is.GreaterThan(work.Batch.index), order.Title);
                    continue;
                }
                int amount = step.Action == StationAction.Add ? 1 : step.Limit;
                if (step.Action == StationAction.Hand)
                {
                    if (order.Game == Craft.Decide) amount = result;
                    if (order.Game == Craft.Hammer)
                    {
                        var hammer = new Handwork(order, s.Town, work);
                        var layout = new HandworkLayout();
                        layout.Draw(hammer, s.Town, -1);
                        Assert.That(layout.SingleAction, Is.EqualTo(hammer.Done));
                        Assert.That(layout.Available(Handwork.Bath) || layout.Available(Handwork.Wind) ||
                            layout.Available(Handwork.Tongs), Is.False);
                        for (int frame = 0; frame < 600 && !hammer.Complete; frame++)
                        {
                            hammer.Advance(.05);
                            if (hammer.Aiming && hammer.HammerTime) hammer.Press(hammer.Done);
                        }
                        Assert.That(hammer.Complete, Is.True);
                        Assert.That(hammer.Value, Is.EqualTo(step.Limit));
                    }
                }
                string command = s.StationCommand(work);
                Assert.That(s.TryCampAction(command, amount, actor), Is.True, order.Title + " " + s.LastMessage);
                Assert.That(s.TryCampAction(command, amount, actor), Is.False);
                Assert.That(s.Town.Valid, Is.True, order.Title);
                if (work.Batch.index == order.Steps.Length - 1) return;
            }
            Assert.Fail("Workshop did not finish: " + order.Title);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void EachWorkshopCanBePlayedAndRestoredThroughDinner(int path)
        {
            var s = NewTown();
            for (int era = 1; era <= 3; era++)
            {
                Assert.That(s.Era, Is.EqualTo(era));
                Assert.That(s.TownActive, Is.True);
                if (era == 2) Assert.That(s.Town.mineSide, Is.EqualTo(path == 0));
                if (era == 3)
                {
                    Assert.That(s.Town.tools, Is.Zero);
                    Assert.That(s.Town.firstAxe, Is.False);
                    Assert.That(s.Town.food + s.Town.water + s.Town.wood + s.Town.grain + s.Town.carried, Is.Zero);
                }
                for (int i = 0; i < 50 && s.NextWork != null; i++)
                {
                    Assert.That(s.CanSubmitEraGoal, Is.False);
                    var order = s.NextWork;
                    string command = s.WorkCommand(order);
                    var actor = s.WorkPoint(order.Site);
                    Assert.That(s.TryCampAction(command, -1, actor), Is.False);
                    Assert.That(s.TryCampAction(command, 0, default), Is.False);
                    var play = new Handwork(order, s.Town);
                    int timeout = 4000;
                    while (!play.Complete && timeout-- > 0)
                    {
                        switch (order.Game)
                        {
                            case Craft.Decide: play.Press(order.Alternative == null ? 0 : path); break;
                            case Craft.Strike: if (play.InZone) play.Press(0); break;
                            case Craft.Meter: play.Press(0); break;
                            case Craft.Heat:
                                if (play.Gauge < play.Target) play.Press(0); else play.Release();
                                break;
                            case Craft.Loom:
                            case Craft.Stitch:
                                play.Press(TextileAction(play));
                                play.Release();
                                break;
                            case Craft.Hone: play.Press(timeout / 9 % 2); break;
                            case Craft.Smelt:
                            case Craft.Hammer:
                            case Craft.Temper:
                                BenchStep(play);
                                break;
                            case Craft.Scrub: play.Press(timeout % 2); break;
                            case Craft.Sow: play.Press(play.Done); break;
                            default: play.Press(play.Next); break;
                        }
                        play.Advance(.05);
                        if (play.Ready) play.Confirm();
                    }
                    Assert.That(play.Complete, Is.True, order.Title);
                    var old = s.ExportWorld();
                    WorkThrough(s, order, play.Value);
                    Assert.That(old.campProjects.settlement.step, Is.EqualTo(i));
                    Assert.That(s.TryCampAction(command, play.Value, actor), Is.False);
                    s = VillageState.Restore(s.Export(), s.Rules);
                    Assert.That(s.Town.step, Is.EqualTo(i + 1));
                    if (order.Id == Milestone.Rescue)
                        Assert.That(s.NextWork.Site, Is.EqualTo(path == 0 ? WorkSite.Field : WorkSite.Berry));
                    if (path == 1 && s.Town.Favour is { } favour)
                    {
                        var quest = new List<QuestProgress>();
                        QuestProgress.Read(s, "player", "leader", "well", quest);
                        var item = quest.Single(q => q.Page == VillageQuestPage.Neighbour);
                        Assert.That(item.Objectives.Single().Text, Does.Contain(s.WorkHint(favour)));
                        Assert.That(s.WorkAt(favour.Site), Is.SameAs(favour));
                        WorkThrough(s, favour, favour.Goal);
                        s = VillageState.Restore(s.Export(), s.Rules);
                        Assert.That(s.Town.step, Is.EqualTo(i + 1));
                        Assert.That(s.Town.Favour, Is.Not.SameAs(favour));
                    }
                }
                Assert.That(s.Town.FavourComplete, Is.EqualTo(path == 1));
                Assert.That(s.Town.Finished, Is.True);
                Assert.That(s.Town.carried, Is.Zero);
                if (era == 3) break;
                Assert.That(s.TryProposeEraGoal("leader"), Is.True);
                var previous = s.ExportWorld();
                Assert.That(s.TryAdvanceEra(), Is.True);
                Assert.That(previous.campProjects.settlement.era, Is.EqualTo(era));
                Assert.That(s.ExportWorld().campProjects.settlement.era, Is.EqualTo(era + 1));
                Assert.That(s.Town.FavourAvailable, Is.False);
                Assert.That(s.Town.tools, Is.Zero);
                s = VillageState.Restore(s.Export(), s.Rules);
                ReceiveAndIncarnate(s);
            }
            Assert.That(s.DinnerComplete, Is.True);
            Assert.That(s.CanAdvanceEra || s.CanSubmitEraGoal, Is.False);
            Assert.That(s.Town.colour, Is.EqualTo(path + 1));
            Assert.That(s.WorkAt(WorkSite.Tailor).Id, Is.EqualTo(Milestone.Mending));
        }

        [Test]
        public void StoppedSettlementCanRestartFromHandPickingWithoutLosingTools()
        {
            var t = Settlement.Start(2, null, 0);
            t.tools = Settlement.Sickle | Settlement.Axe;
            t.WorkUntil(720 * 90);
            Assert.That(t.Working, Is.False);
            Assert.That(t.tools, Is.EqualTo(3));
            t.Complete(t.Job(WorkSite.Berry), 5, 720 * 90);
            Assert.That(t.Working, Is.True);
            Assert.That(t.nextMeal, Is.EqualTo(720 * 91));
            Assert.That(t.Job(WorkSite.Forge), Is.Null);
            Assert.That(t.Valid, Is.True);
            t.water = -1;
            Assert.That(t.Valid, Is.False);
        }

        [Test]
        public void MeasuredPourCanReverseMidway()
        {
            var pour = new Handwork(SettlementStory.Chapter(1).First(o => o.Id == Milestone.Fill));
            pour.Press(0);
            for (int i = 0; i < 12; i++) pour.Advance(.1);
            pour.Release();
            double held = pour.Gauge;
            pour.Advance(.1);
            Assert.That(pour.Gauge, Is.EqualTo(held));
            pour.Press(1);
            pour.Advance(.1);
            Assert.That(pour.Gauge, Is.LessThan(held));
            pour.Confirm();
            Assert.That(pour.Complete, Is.False);
            pour.Press(0);
            for (int i = 0; i < 80; i++) pour.Advance(.1);
            Assert.That(pour.Gauge, Is.EqualTo(1));
            Assert.That(pour.WaterOnPole(10000), Is.EqualTo(8200));
            Assert.That(pour.Complete, Is.False);
            pour.Press(1);
            pour.Advance(.1);
            pour.Advance(.1);
            Assert.That(pour.Gauge, Is.LessThan(.99));
            Assert.That(pour.WaterOnPole(10000), Is.GreaterThan(8200));
            pour.Press(0);
            for (int i = 0; i < 10; i++) pour.Advance(.1);
            pour.Confirm();
            Assert.That(pour.Complete, Is.True);
        }

        private static void BenchStep(Handwork play)
        {
            if (play.Trim)
            {
                if (play.HammerTime) play.Press(play.Done);
                return;
            }
            if (play.Casting && !play.Loaded)
            {
                play.Press(play.Left < play.WantedCopper ? Handwork.Copper : Handwork.Tin);
                play.Release();
            }
            else if (play.Casting && play.Poured > 0 && play.Poured >= 1) play.Release();
            else if (play.InFire)
            {
                if (play.Casting && play.CanPour) play.Press(Handwork.Mould);
                else if (!play.Casting && play.Temperature >= 970) { play.Release(); play.Press(Handwork.Embers); }
                else if (play.Fuel <= 0) play.Press(Handwork.Logs);
                else play.Press(Handwork.Wind);
            }
            else if (play.Heating || play.Casting || play.Temperature < 660) play.Press(Handwork.Embers);
            else if (play.Done >= play.Order.Goal) play.Press(Handwork.Bath);
            else if (play.NeedFlip) play.Press(Handwork.Tongs);
            else if (play.HammerTime) play.Press(play.Done);
        }

        private static int TextileAction(Handwork work) => work.Step switch
        {
            TextileStep.Pedal => Handwork.Treadle,
            TextileStep.Throw => Handwork.ShuttleGoal,
            TextileStep.Beat => Handwork.ReedIn,
            TextileStep.Return => Handwork.ReedOut,
            TextileStep.Thread => Handwork.Eye,
            TextileStep.Knot => Handwork.Tie,
            TextileStep.Pierce => work.Done,
            TextileStep.Pull => Handwork.DrawThread,
            _ => -1
        };

        private static void SettleMotion(Handwork work)
        {
            for (int i = 0; i < 30 && work.TextileMoving; i++) work.Advance(.05);
            Assert.That(work.TextileMoving, Is.False);
        }

        private static Handwork BenchOrder(Milestone id, int rank = 1) => new(Enumerable.Range(1, 3)
            .SelectMany(SettlementStory.Chapter).Concat(SettlementStory.Jobs)
                .Append(SettlementStory.WeaveStrap).Append(SettlementStory.MendStrap).Single(o => o.Id == id), rank: rank);

        [Test]
        public void TinFlowsBeforeCopperAndAStoppedPourCanBeResumed()
        {
            var t = BenchOrder(Milestone.Bronze);
            var layout = new HandworkLayout();
            void Tap(float x,float y) { layout.Draw(t, Settlement.Start(2, null, 0), -1); t.Press(layout.At(x,y)); }
            for (int i=0; i<3; i++) Tap(560,186);
            Tap(738,186);
            Assert.That(t.Loaded && Math.Abs(t.Ratio-.9)<.001, Is.True);
            t.Confirm();
            Assert.That(t.Complete, Is.False);
            Tap(601,365); Tap(116,477);
            for(int i=0;i<65;i++) t.Advance(.1);
            Assert.That(t.LiquidCopper, Is.Zero);
            Assert.That(t.LiquidTin, Is.EqualTo(1));
            Tap(900,380);
            t.Advance(.1);
            Assert.That(t.Poured, Is.Zero);
            Tap(319,514);
            for(int i=0;i<60;i++) t.Advance(.1);
            Assert.That(t.Molten, Is.True);
            t.Release();
            Tap(900,380);
            for(int i=0;i<10;i++) t.Advance(.1);
            t.Release();
            double poured=t.Poured;
            Assert.That(poured, Is.InRange(.1,.8));
            for(int i=0;i<150;i++) t.Advance(.1);
            Assert.That(t.Poured, Is.EqualTo(poured));
            Assert.That(t.Molten, Is.False);
            for(int i=0;i<500 && !t.Complete;i++) { BenchStep(t); t.Advance(.05); }
            Assert.That(t.Complete, Is.True);
            Assert.That(t.IngotTemperature, Is.LessThan(t.SolidPoint));
        }

        [Test]
        public void ColdMissedAndOffTargetStrikesDoNotAdvanceAndProgressSurvivesReheating()
        {
            var t=BenchOrder(Milestone.Forge);
            t.Press(0);
            Assert.That(t.Done,Is.Zero);
            for (int i=0;i<9;i++) t.Advance(.1);
            t.Press(Handwork.Waste);
            Assert.That(t.Done,Is.Zero);
            for(int i=0;i<400 && t.Done<2;i++) { BenchStep(t); t.Advance(.05); }
            for(int i=0;i<180;i++) t.Advance(.1);
            t.Press(2);
            Assert.That(t.Done,Is.EqualTo(2));
            Assert.That(t.CanStrike, Is.False);
            for(int i=0;i<1300 && !t.Complete;i++) { BenchStep(t); t.Advance(.05); }
            Assert.That(t.Complete && t.Back && t.Steam>0,Is.True);
        }

        [Test]
        public void SingleToolFollowsTheNextHoleOrStrikeUntilTheWorkIsFinished()
        {
            var board = new HandworkLayout();
            var town = Settlement.Start(3, null, 0);
            foreach (var id in new[] { Milestone.Sew, Milestone.Cast })
            {
                var task = BenchOrder(id, id == Milestone.Sew ? 21 : 1);
                int focus = -1;
                for (int i = 0; i < task.Order.Goal; ++i)
                {
                    for (int tick = 0; tick < 5; ++tick) task.Advance(.05);
                    if (task.Trim) task.Phase = Handwork.HammerTarget;
                    board.Draw(task, town, focus);
                    focus = i == 0 ? board.SingleAction : board.ContinueFocus(focus);
                    Assert.That(focus, Is.EqualTo(i), id.ToString());
                    task.Press(focus);
                    task.Release();
                    SettleMotion(task);
                }
                Assert.That(task.Settling, Is.True);
                board.Draw(task, town, focus);
                Assert.That(board.ContinueFocus(focus), Is.EqualTo(-1));
                Assert.That(board.SingleAction, Is.EqualTo(-1));
                Assert.That(board.At(1214, 62), Is.EqualTo(HandworkLayout.Close));
            }
        }

        [Test]
        public void WorkshopGuidesSwitchDevicesWithoutChoosingMaterialsOrStoryBranches()
        {
            var town = Settlement.Start(2, null, 0);
            var board = new HandworkLayout();
            var task = BenchOrder(Milestone.Bronze);
            bool Printed(string value) => board.Art.Any(m => m.Kind == Ink.Text && m.Content == value);
            void Draw(bool pad, int target, bool down)
            {
                board.Controls(pad, down ? target : -1, false, false, down, "Esc");
                board.Draw(task, town, target);
                board.KeyboardGuide(target, false);
            }

            Draw(false, -1, false);
            Assert.That(board.SingleAction, Is.EqualTo(-1));
            Assert.That(Printed("Shift") && Printed("Tab") && Printed("Space") && Printed("Esc"), Is.True);
            Assert.That(Printed("LB") || Printed("A"), Is.False);
            Draw(true, Handwork.Wind, true);
            Assert.That(Printed("LB") && Printed("RB") && Printed("A") && Printed("B"), Is.True);
            Assert.That(Printed("Space") || Printed("Esc") || Printed("Tab"), Is.False);
            Assert.That(Printed("길게 누르기"), Is.True);
            var downKey = board.Art.Single(m => m.Kind == Ink.Key && m.W == 68);
            var downButton = board.Art.Single(m => m.Kind == Ink.Active);
            Draw(true, Handwork.Wind, false);
            var key = board.Art.Single(m => m.Kind == Ink.Key && m.W == 68);
            var button = board.Art.Single(m => m.Kind == Ink.Active);
            Assert.That(downKey.Y, Is.GreaterThan(key.Y));
            Assert.That(downButton.Y, Is.GreaterThan(button.Y));
            Assert.That(downKey.Y + downKey.H, Is.EqualTo(key.Y + key.H));
            Assert.That(downButton.Y + downButton.H, Is.EqualTo(button.Y + button.H));
            Assert.That(board.At(button.X + button.W / 2, button.Y + 2), Is.EqualTo(Handwork.Wind));

            Draw(false, Handwork.Mould, false);
            Assert.That(Printed("길게 누르기"), Is.False, "The mould cannot be poured yet.");
            board.Draw(task, town, Handwork.Wind, "작업 중단");
            board.KeyboardGuide(Handwork.Wind, false);
            Assert.That(board.Cycle(-1, 1), Is.EqualTo(-1));
            Assert.That(Printed("Space") || Printed("Tab"), Is.False);
            Assert.That(Printed("작업 중단") && Printed("Esc"), Is.True);

            var choice = BenchOrder(Milestone.Share);
            board.Draw(choice, town, -1);
            Assert.That(board.Available(0) && board.Available(1), Is.True);
            Assert.That(board.ContinueFocus(-1), Is.EqualTo(-1));
            Assert.That(board.SingleAction, Is.EqualTo(-1));
        }

        [Test]
        public void CollectingShopWagesDoesNotInheritBellowsHoldGuide()
        {
            var state = MarketTown();
            state.Town.market.posts[1] = new MarketPost { vacant = true, keeper = "p", keeperName = "일꾼", till = 500 };
            const int collect = HandworkLayout.Collect + 1;
            var board = new HandworkLayout();
            board.Controls(true, -1, false, false, false, "Esc");
            board.DrawNotebook(state, collect, "p");
            board.KeyboardGuide(collect, true);
            Assert.That(board.Available(collect), Is.True);
            Assert.That(board.Art.Any(m => m.Content == "누르기"), Is.True);
            Assert.That(board.Art.Any(m => m.Content == "길게 누르기"), Is.False);
            Assert.That(board.Art.All(m => m.X >= 0 && m.Y >= 0 && m.X + m.W <= 1280 && m.Y + m.H <= 720), Is.True);
        }

        [Test]
        public void EveryWorkshopSurfaceAndGuidedPointIsReachableAtReferenceResolution()
        {
            var town=Settlement.Start(3,null,0);
            var board=new HandworkLayout();
            var mesh=new BenchDrawing();
            foreach(var o in Enumerable.Range(1,3).SelectMany(SettlementStory.Chapter).Concat(SettlementStory.Jobs)
                .Append(SettlementStory.WeaveStrap).Append(SettlementStory.MendStrap))
            {
                var t=new Handwork(o,town,rank:21);
                if (!t.AtBench) continue;
                mesh.Draw(t);
                Assert.That(mesh.Points.Count,Is.EqualTo(mesh.Colours.Count*3),o.Title);
                Assert.That(mesh.Points.All(p=>float.IsFinite(p.x+p.y+p.h)),Is.True,o.Title);
                if (!t.Stitching) continue;
                t.Press(1);
                Assert.That(t.Done, Is.Zero);
                for(int i=0;i<o.Goal;i++)
                {
                    board.Draw(t,town,-1);
                    var hole=t.Hole(i);
                    Assert.That(board.At(hole.x,hole.y), Is.EqualTo(i));
                    t.Press(i);
                    SettleMotion(t);
                }
                Assert.That(t.Done,Is.EqualTo(o.Goal));
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(0)]
        public void AllWorkshopOrdersCanFinishFromVisibleActions(int chapter)
        {
            var town = Settlement.Start(chapter == 0 ? 2 : chapter, null, 0);
            var board = new HandworkLayout();
            IEnumerable<WorkOrder> orders = chapter == 0
                ? SettlementStory.Jobs.Append(SettlementStory.WeaveStrap).Append(SettlementStory.MendStrap)
                : SettlementStory.Chapter(chapter);
            foreach (var order in orders)
            {
                if (order.Game is Craft.Service or Craft.Notebook) continue;
                town.step = Math.Max(0, Array.IndexOf(SettlementStory.Chapter(chapter), order));
                town.plot = 3;
                var t = new Handwork(order, town);
                int held = -1;
                for (int tick = 0; tick < 1200 && !t.Complete; tick++)
                {
                    board.Controls(chapter % 2 == 0, held, false, false, held >= 0, "Esc");
                    board.Draw(t, town, -1);
                    int action = t.Settling ? -1 : order.Game switch
                    {
                        Craft.Decide => order.Alternative == null ? 0 : 1,
                        Craft.Meter => t.Ready ? HandworkLayout.Finish : 0,
                        Craft.Gather or Craft.Weave or Craft.Hone => t.Next,
                        Craft.Scrub => Math.Max(0, t.Next),
                        Craft.Heat => t.Gauge < t.Target ? 0 : -1,
                        Craft.Strike => t.StrikeReady ? 0 : -1,
                        Craft.Loom or Craft.Stitch => TextileAction(t),
                        Craft.Sow => t.Done,
                        Craft.Smelt when !t.Loaded => t.Left < t.WantedCopper ? Handwork.Copper : Handwork.Tin,
                        Craft.Smelt when t.Poured >= 1 => -1,
                        Craft.Smelt when t.CanPour => Handwork.Mould,
                        Craft.Smelt when !t.InFire => Handwork.Crucible,
                        Craft.Hammer when t.Steam > 0 => -1,
                        Craft.Hammer when !t.Trim && !t.InFire && t.Temperature < 660 => Handwork.Embers,
                        Craft.Temper when !t.InFire => Handwork.Embers,
                        _ when t.InFire && !t.Casting && t.Temperature >= 970 => Handwork.Embers,
                        _ when t.InFire => t.Fuel <= 0 ? Handwork.Logs : Handwork.Wind,
                        Craft.Hammer when t.Done == order.Goal => Handwork.Bath,
                        Craft.Hammer when t.NeedFlip => Handwork.Tongs,
                        Craft.Hammer when t.Aiming && t.HammerTime => t.Done,
                        _ => -1
                    };
                    if (held != action) { t.Release(); held = -1; }
                    if (action >= 0 && held < 0)
                    {
                        int key = -1;
                        for (int i = 0; i < 20 && key != action; i++) key = board.Cycle(key, 1);
                        Assert.That(key, Is.EqualTo(action), $"{order.Id} at {tick}");
                        Assert.That(board.Cycle(board.Cycle(key, -1), 1), Is.EqualTo(key));
                        board.KeyboardGuide(key, false);
                        Assert.That(board.Art.All(m => m.X >= 0 && m.Y >= 0 && m.W >= 0 && m.H >= 0 &&
                            m.X + m.W <= 1280 && m.Y + m.H <= 720), Is.True, order.Title);
                        if (key == HandworkLayout.Finish) t.Confirm();
                        else t.Press(key);
                        if (order.Game is Craft.Heat or Craft.Meter || key is Handwork.Wind or Handwork.Mould) held = key;
                        else t.Release();
                    }
                    t.Advance(.05);
                }
                Assert.That(t.Complete, Is.True, order.Title);
                Assert.That(t.Value, Is.EqualTo(order.Game == Craft.Decide ? order.Alternative == null ? 0 : 1 : order.Goal));
            }
        }

        [Test]
        public void HammerRingOnlyClosesOnAcceptedFramesEvenAfterAMiss()
        {
            var town = Settlement.Start(2, null, 0);
            var board = new HandworkLayout();
            var t = BenchOrder(Milestone.Cast);
            void Check(bool ready)
            {
                board.Draw(t, town, -1);
                var point = t.StrikePoint(t.Done);
                var rings = board.Art.Where(m => m.Kind == Ink.Rim && Math.Abs(m.X + m.W / 2 - point.x) < .01).ToArray();
                Assert.That(rings.Length, Is.EqualTo(2));
                Assert.That(rings[0].W == rings[1].W, Is.EqualTo(ready));
                Assert.That(board.Art.Any(m => m.Content?.StartsWith("지금") == true), Is.EqualTo(ready));
                Assert.That(board.At(point.x, point.y), Is.EqualTo(t.Done));
            }
            t.Phase = .45;
            Check(false);
            t.Phase = .975;
            Check(false);
            t.Press(0);
            t.Phase = Handwork.HammerTarget;
            Check(false);
            t.Press(0);
            Assert.That(t.Done, Is.Zero);
            for (int i = 0; i < 5; i++) t.Advance(.05);
            t.Phase = Handwork.HammerTarget - .16;
            Check(true);
            t.Press(0);
            Assert.That(t.Done, Is.EqualTo(1));
        }

        [Test]
        public void CastStrikesFollowTheThinNeckOfEachGate()
        {
            var town = Settlement.Start(2, null, 0);
            var board = new HandworkLayout();
            var t = BenchOrder(Milestone.Cast);
            for (int i = 0; i < 4; i++)
            {
                for (int tick = 0; tick < 5; tick++) t.Advance(.05);
                t.Phase = Handwork.HammerTarget;
                board.Draw(t, town, -1);
                var point = t.StrikePoint(i);
                float offset = (point.y - 358) * (i % 2 == 0 ? -1 : 1);
                float edge = Handwork.TapRadius((point.x - 465) / 345) * 1.15f;
                Assert.That(offset, Is.InRange(edge + 3, edge + 9));
                Assert.That(offset, Is.LessThan(53 - 10));
                int key = board.At(point.x, point.y);
                Assert.That(key, Is.EqualTo(i));
                t.Press(key);
                Assert.That(t.Done, Is.EqualTo(i + 1));
                Assert.That((t.BlowX, t.BlowY), Is.EqualTo(point));
            }
        }

        [Test]
        public void LoomClickDragAndInterruptedDragShareOneRowAtATime()
        {
            var town = Settlement.Start(3, null, 0);
            var board = new HandworkLayout();
            var t = BenchOrder(Milestone.Weave, 21);
            board.Draw(t, town, -1);
            t.Press(board.At(t.ShuttleX, t.WeftY));
            t.Slide(t.DestinationX - 50);
            t.Release();
            Assert.That(t.Done, Is.Zero);
            board.Draw(t, town, -1);
            t.Press(board.At(t.DestinationX, t.WeftY));
            t.Slide(t.DestinationX);
            Assert.That(t.Done, Is.Zero);
            SettleMotion(t);
            Assert.That(t.Done, Is.EqualTo(1));
            board.Draw(t, town, -1);
            t.Press(board.At(t.ShuttleX, t.WeftY));
            t.Slide(float.NaN);
            Assert.That(float.IsFinite(t.ShuttleX), Is.True);
            t.Slide(t.DestinationX);
            Assert.That(t.Done, Is.EqualTo(1));
            SettleMotion(t);
            Assert.That(t.Done, Is.EqualTo(2));
            board.Draw(t, town, -1, "중단");
            Assert.That(board.Cycle(-1, 1), Is.EqualTo(-1));
            Assert.That(board.At(t.DestinationX, t.WeftY), Is.EqualTo(-1));
        }

        [Test]
        public void WorkshopFeedbackTracksLogicalStateBetweenFrames()
        {
            var stone = BenchOrder(Milestone.Sharpen);
            Assert.That(stone.Next, Is.EqualTo(1));
            stone.Press(1);
            Assert.That(stone.Done, Is.EqualTo(1));
            Assert.That(stone.Next, Is.Zero);
            stone.Press(1);
            Assert.That(stone.Done, Is.EqualTo(1));
            var scrub = BenchOrder(Milestone.Wash);
            scrub.Press(1);
            Assert.That(scrub.Next, Is.Zero);
            scrub.Press(1);
            Assert.That(scrub.Done, Is.Zero);
            scrub.Press(0);
            Assert.That(scrub.Done, Is.EqualTo(1));
            var pour = BenchOrder(Milestone.Fill);
            pour.Press(0);
            for (int i = 0; !pour.Ready && i < 500; i++) pour.Advance(.01);
            Assert.That(pour.Ready, Is.True);
            string full = pour.Readout;
            pour.Press(0);
            pour.Advance(.0005);
            Assert.That(pour.Ready, Is.False);
            Assert.That(pour.Readout, Is.Not.EqualTo(full));
            Assert.That(pour.WaterOnPole(10000), Is.LessThan(8200));
        }

        [Test]
        public void StaticBenchReusesOnlyTheCurrentPoseAndRebuildsMovingThreads()
        {
            var drawing = new BenchDrawing();
            foreach (var id in new[] { Milestone.Weave, Milestone.WeaveStrap, Milestone.Sew, Milestone.Cast, Milestone.Sharpen })
            {
                var t = BenchOrder(id, 21);
                Assert.That(drawing.Draw(t), Is.True);
                t.Advance(.05);
                Assert.That(drawing.Draw(t), Is.False, id.ToString());
                if (t.Weaving)
                {
                    t.Press(0);
                    t.Slide(580);
                }
                else t.Press(t.Honing ? 1 : 0);
                t.Advance(.05);
                Assert.That(drawing.Draw(t), Is.True);
                if (t.Stitching)
                {
                    SettleMotion(t);
                    Assert.That(drawing.Draw(t), Is.True);
                    t.MoveThread(580, 373);
                    Assert.That(drawing.Draw(t), Is.True);
                    t.Release();
                    Assert.That(drawing.Draw(t), Is.True);
                }
                if (t.Weaving)
                {
                    t.Release();
                    for (int row = 0; row < t.Order.Goal; row++)
                    {
                        t.Press(Handwork.ShuttleGoal);
                        t.Advance(.1);
                        Assert.That(drawing.Draw(t), Is.True);
                        SettleMotion(t);
                        Assert.That(t.Done, Is.EqualTo(row+1));
                        Assert.That(drawing.Draw(t), Is.True);
                    }
                }
                Assert.That(drawing.Points.Count, Is.EqualTo(3 * drawing.Colours.Count));
                Assert.That(drawing.Points.All(v => float.IsFinite(v.x + v.y + v.h)), Is.True);
                Assert.That(drawing.Draw(t), Is.False);
            }
        }

        [Test]
        public void CastingGuidanceAndSurfaceFollowInterruptedPourAndCooling()
        {
            var drawing = new BenchDrawing();
            var t = BenchOrder(Milestone.Bronze);
            bool stopped = false;
            for (int tick = 0; tick < 650 && !t.Complete; tick++)
            {
                BenchStep(t);
                t.Advance(.05);
                if (!stopped && t.Poured > .25)
                {
                    Assert.That(t.BenchHint, Does.Contain("누르고"));
                    t.Release();
                    Assert.That(t.BenchHint, Does.Contain("다시"));
                    stopped = true;
                }
                if (tick % 8 != 0) continue;
                drawing.Draw(t);
                Assert.That(drawing.Points.Count, Is.EqualTo(3 * drawing.Colours.Count));
                Assert.That(drawing.Points.All(v => float.IsFinite(v.x + v.y + v.h)), Is.True);
            }
            Assert.That(stopped && t.Complete, Is.True);
        }

        [Test]
        public void FieldRipensEvenWhenEveryoneIsTooHungryToWork()
        {
            var t = Settlement.Start(2, null, 0);
            t.food = 1;
            t.grain = 0;
            t.water = 2200;
            t.wood = 1;
            t.Complete(t.Job(WorkSite.Field), 0, 0);
            t.Complete(t.Job(WorkSite.Field), 0, 40);
            Assert.That(t.water, Is.EqualTo(1000));
            t.WorkUntil(720);
            Assert.That(t.Working, Is.False);
            Assert.That(t.Blocked(t.Job(WorkSite.Field)), Is.Not.Null);
            Assert.That(t.ShiftDue(759), Is.False);
            Assert.That(t.ShiftDue(760), Is.True);
            t.WorkUntil(760);
            Assert.That(t.Blocked(t.Job(WorkSite.Field)), Is.Null);
            t.Complete(t.Job(WorkSite.Field), 0, 760);
            Assert.That(t.grain, Is.EqualTo(6));
            t.Complete(t.Job(WorkSite.Hearth), 0, 760);
            Assert.That(t.Working, Is.True);
            Assert.That(t.water + t.wood, Is.Zero);
            Assert.That(t.grain, Is.EqualTo(4));
            Assert.That(t.Blocked(t.Job(WorkSite.Hearth)), Is.Not.Null);
            Assert.That(t.Valid, Is.True);
        }

        [Test]
        public void WorkLayoutsFitAndKeepBlockedMealsUnclickable()
        {
            var layout = new HandworkLayout();
            var t = Settlement.Start(2, null, 0);
            var orders = Enumerable.Range(1, 3).SelectMany(SettlementStory.Chapter).Concat(SettlementStory.Jobs)
                .Append(SettlementStory.WeaveStrap).Append(SettlementStory.MendStrap);
            foreach (var order in orders)
            {
                layout.Draw(new Handwork(order), t, 0);
                Assert.That(layout.At(1214, 62), Is.EqualTo(HandworkLayout.Close), order.Title);
                Assert.That(layout.At(640, 220), Is.EqualTo(-1), order.Title);
                foreach (var m in layout.Art)
                    Assert.That(m.X >= 0 && m.Y >= 0 && m.W >= 0 && m.H >= 0 &&
                        m.X + m.W <= 1280 && m.Y + m.H <= 720, Is.True, order.Title);
            }
            t.step = t.Count;
            var meal = new Handwork(t.Job(WorkSite.Table));
            layout.Draw(meal, t, -1, t.Blocked(meal.Order, true));
            Assert.That(layout.At(640, 563), Is.EqualTo(-1));
            Assert.That(layout.Art.Any(m => m.Content == t.Blocked(meal.Order, true)), Is.True);
            layout.Draw(meal, t, -1);
            Assert.That(layout.At(640, 563), Is.EqualTo(0));
            Assert.That(layout.At(578, 630), Is.EqualTo(0));
        }

        [Test]
        public void FloodChoicesDependOnThePresentAndSupperRemembersTheFirstNight()
        {
            var t = Settlement.Start(2, null, 0);
            t.step = t.Count;
            t.tools = Settlement.Sickle;
            t.Complete(t.Job(WorkSite.Forge), 0, 0);
            Assert.That(t.Job(WorkSite.Forge), Is.Null);
            Assert.That(t.tools, Is.EqualTo(Settlement.Sickle | Settlement.Axe));
            t.carried = 9000;
            t.plot = 3;
            t.mineSide = true;
            var flood = Settlement.Start(3, t, 0);
            Assert.That(flood.mineSide, Is.True);
            Assert.That(flood.carried + flood.food + flood.water + flood.wood + flood.grain + flood.plot + flood.tools, Is.Zero);
            flood.step = 1;
            Assert.That(flood.Current(false).Id, Is.EqualTo(Milestone.Rescue));
            Assert.That(flood.Current(false).Alternative, Is.Not.Null);
            flood.Complete(flood.Current(false), 1, 0);
            flood.step++;
            Assert.That(flood.Current(false).Site, Is.EqualTo(WorkSite.Berry));
            var empty = Settlement.Start(3, null, 0);
            empty.step = 1;
            Assert.That(empty.Current(false).Alternative, Is.Not.Null);
            empty.Complete(empty.Current(false), 0, 0);
            empty.step++;
            Assert.That(empty.Current(false).Site, Is.EqualTo(WorkSite.Field));
            flood.step = Array.FindIndex(SettlementStory.Chapter(3), o => o.Id == Milestone.Dinner);
            Assert.That(flood.Current(false).Line, Is.Not.EqualTo(flood.Current(true).Line));
            flood.Complete(flood.Current(true), 0, 100);
            Assert.That(flood.feastUntil, Is.EqualTo(130));
        }

        [Test]
        public void ChangingEraKeepsLegendRightsButClearsTheCampEvenBeforeTheGuide()
        {
            var s = NewTown();
            var initial = s.Export();
            initial.campProjects.mushrooms = 6;
            initial.campProjects.venison = 4;
            initial.campProjects.meals = 2;
            initial.campProjects.settlement.step = s.Town.Count;
            initial.campProjects.settlement.food = 41;
            initial.legend = new WoodcuttingLegend
            {
                founders = new[] { new LegendFounder { player = "woodcutter", life = s.Life, era = s.Era, recordedAt = s.WorldMinute } }
            };
            s = VillageState.Restore(initial, s.Rules);
            Assert.That(s.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
            Assert.That(s.TryProposeEraGoal("leader"), Is.True);
            Assert.That(s.TryAdvanceEra(), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.HasFoundedLegend("woodcutter"), Is.True);
            Assert.That(s.LegendPlacesAvailable, Is.EqualTo(1));
            Assert.That(s.Inventory.Entries, Is.Empty);
            Assert.That(s.Equipment, Is.Empty);
            Assert.That(s.Camp.venison + s.Camp.mushrooms + s.Camp.meals, Is.Zero);
            Assert.That(s.Town.food, Is.EqualTo(24));
            Assert.That(s.Town.grain, Is.EqualTo(14));
            Assert.That(s.Town.wood, Is.EqualTo(16));
            Assert.That(s.Town.water, Is.EqualTo(16000));
            Assert.That(s.Town.tools, Is.Zero);
            Assert.That(initial.campProjects.settlement.food, Is.EqualTo(41));
            Assert.That(initial.campProjects.meals, Is.EqualTo(2));
        }

        [Test]
        public void SharedWorkOnlyCommitsOnceAndSurvivesServerRestart()
        {
            var s = NewTown();
            var saved = new CampaignRecord
            {
                schema = CampaignRecord.CurrentSchema, worldId = Guid.NewGuid().ToString("N"),
                world = s.ExportWorld(),
                profiles = new[]
                {
                    new CampaignProfile { identity = "one", id = "one", name = "One", enteredEra = 1, character = s.Export() },
                    new CampaignProfile { identity = "two", id = "two", name = "Two", enteredEra = 1, character = s.Export() }
                }
            };
            var sites = new Dictionary<string, string>();
            var server = new VillageCampaign(s.Rules, sites, 0, 0, saved);
            var work = s.NextWork;
            string command = s.WorkCommand(work);
            var point = s.WorkPoint(work.Site);
            foreach (string id in new[] { "one", "two" })
            {
                Assert.That(server.Connect(id, id, out _), Is.True);
                // VillageSession.CampaignCommand checkpoints the character before applying the action.
                var checkpoint = s.Export();
                checkpoint.playerX = point.x;
                checkpoint.playerZ = point.z;
                Assert.That(server.Checkpoint(id, checkpoint), Is.True);
            }
            Assert.That(server.Perform("one", CampaignAction.HelpCamp, command, 0, false, out var reason), Is.True, reason);
            Assert.That(server.Perform("two", CampaignAction.HelpCamp, command, 0, false, out _), Is.False);
            var restored = new VillageCampaign(s.Rules, sites, 0, 0, server.Export());
            Assert.That(restored.World.campProjects.settlement.step, Is.EqualTo(1));
            Assert.That(restored.Connect("two", "Two", out var profile), Is.True);
            Assert.That(profile.character.campProjects.settlement.step, Is.EqualTo(1));
            Assert.That(restored.Perform("two", CampaignAction.HelpCamp, command, 0, false, out _), Is.False);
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

        [TestCase(0f, .36f, .36f, true)]
        [TestCase(.49f, .36f, .36f, true)]
        [TestCase(1f, .36f, .36f, false)]
        [TestCase(1f, .62f, .62f, true)]
        [TestCase(4f, 1.12f, 1.12f, true)]
        [TestCase(6.25f, 1.12f, 1.12f, false)]
        public void RestingFootprintsReserveSpaceWithoutMovementCollision(float squaredDistance, float first, float second, bool overlaps)
        {
            Assert.That(NpcRestPolicy.FootprintsOverlap(squaredDistance, first, second), Is.EqualTo(overlaps));
        }

        [Test]
        public void PersonalityChangesSocialCadenceAndPreferredRestDistance()
        {
            Assert.That(NpcRestPolicy.SocialInterval(40f, 1.45f), Is.LessThan(NpcRestPolicy.SocialInterval(40f, .62f)));
            Assert.That(NpcRestPolicy.RestDistanceCost(1.6f, 1.6f, 1.45f),
                Is.LessThan(NpcRestPolicy.RestDistanceCost(3.3f, 1.6f, 1.45f)));
            Assert.That(NpcRestPolicy.RestDistanceCost(3.3f, 3.3f, .62f),
                Is.LessThan(NpcRestPolicy.RestDistanceCost(1.6f, 3.3f, .62f)));
        }

        [Test]
        public void NewCampUsesTheAuthoredAfternoonWithoutChangingSavedDates()
        {
            var rules = Rules();
            var previous = VillageState.CreatePlayer(rules, default).Export();
            rules.InitialDay = 8;
            rules.InitialMinute = 13 * 60;
            rules.Story.campArrivalQuestId = "camp-arrival";

            var fresh = VillageState.CreatePlayer(rules, default);
            Assert.That(fresh.Date.Title, Is.EqualTo("1년 사윈 8일"));
            Assert.That(fresh.Minute, Is.EqualTo(780f));
            Assert.That(fresh.LifeDay, Is.EqualTo(1));
            Assert.That(QuestProgress.StatusFor(fresh, VillageQuestPage.CampWork, "local"), Is.EqualTo(QuestProgressStatus.Active));
            Assert.That(QuestProgress.MarkFor(fresh, VillageQuestPage.CampWork, "local"), Is.EqualTo(QuestNpcMark.None));
            Assert.That(VillageState.Restore(previous, rules).Day, Is.EqualTo(1));
            Assert.That(VillageState.Restore(previous, rules).Minute, Is.EqualTo(previous.minute));
        }

        [Test]
        public void InterruptedSleepOnlyRecoversTheElapsedPortion()
        {
            var resident = new VillageState(Rules());
            resident.SpendWorkStamina(resident.StaminaLimit * .65d);
            resident.TakeHit(resident.HealthLimit / 2);
            double energy = resident.Stamina, healing = 0d;
            int health = resident.Health;

            resident.RecoverDuringSleep(.25d, sheltered: true, ref healing);
            Assert.That(resident.Stamina, Is.EqualTo(energy + resident.StaminaLimit * .25d).Within(.001d));
            Assert.That(resident.Health, Is.EqualTo(health + resident.HealthLimit / 4));
            Assert.That(resident.Health, Is.LessThan(resident.HealthLimit));
            resident.RecoverDuringSleep(.75d, sheltered: true, ref healing);
            Assert.That(resident.Stamina, Is.EqualTo(resident.StaminaLimit).Within(.001d));
            Assert.That(resident.Health, Is.EqualTo(resident.HealthLimit));
        }

        [Test]
        public void FirstLifeNeedsActualCampConstructionAndShortageBeforeTheWish()
        {
            var rules = Rules();
            var look = new CharacterLook { body = 1, hair = 17, face = 2, hairTint = CharacterLook.PackTint(50, 38, 28) };
            var state = VillageState.CreatePlayer(rules, look);
            Assert.That(state.LifeLook, Is.EqualTo(look));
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
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.LifeLook, Is.EqualTo(look));
            Assert.That(state.CampStage, Is.EqualTo(CampPhase.Searching));
            var search = new List<QuestProgress>();
            QuestProgress.Read(state, "player", "leader", "well", search);
            var food = search.Single(q => q.Page == VillageQuestPage.CampWork);
            Assert.That(food.Status, Is.EqualTo(QuestProgressStatus.Active));
            Assert.That(food.Objectives.Single().Text, Does.Contain("고갯길"));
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
            ConfigureFirstWalk(rules, "find-clearing", checkpoints: 2);
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.CampArrivalComplete, Is.False);
            var progress = new List<QuestProgress>();
            QuestProgress.Read(state, "player", "leader", "well", progress);
            var evacuation = progress.Single(quest => quest.Page == VillageQuestPage.CampWork);
            Assert.That(evacuation.Title, Is.EqualTo("안전한 곳으로 피난하기"));
            Assert.That(evacuation.Objectives.Single().Text, Is.EqualTo("바람을 피할 공터 찾기"));
            Assert.That(state.TryAcceptCampWork("leader"), Is.False);
            var arrival = state.BeginQuestWalk(rules.Story.campArrivalQuestId);
            Assert.That(state.PassQuestWalkCheckpoint(arrival, 2, partyArrived: false, requirementsMet: true), Is.False);
            Assert.That(state.TryAcceptCampWork("leader"), Is.False);
            Assert.That(state.PassQuestWalkCheckpoint(arrival, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(state.CampArrivalComplete, Is.False);
            Assert.That(state.TryGetQuestWalk(arrival.questId, out var next), Is.True);
            Assert.That(state.PassQuestWalkCheckpoint(next, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(state.CampArrivalComplete, Is.True);
            QuestProgress.Read(state, "player", "leader", "well", progress, campLeader: "모이라");
            Assert.That(progress.Single(quest => quest.Page == evacuation.Page).Objectives.Single().Text,
                Is.EqualTo("모이라에게 다음 할 일을 물어보기"));
            Assert.That(state.TryAcceptCampWork("leader"), Is.True);
            Assert.That(QuestProgress.TitleFor(state, evacuation.Page, "player"), Is.EqualTo("공용 캠프 마련"));
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.CampArrivalComplete, Is.True);
            QuestProgress.Read(state, "player", "leader", "well", progress);
            Assert.That(progress.Single(quest => quest.Page == VillageQuestPage.CampWork).Objectives
                .Single(objective => objective.ItemId == ItemIds.Branch).Required, Is.EqualTo(5));
        }

        [Test]
        public void FirstWorldArrivalIsAssignedOnceEvenAfterRestartAndCharacterDeletion()
        {
            var rules = Rules();
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("first", "First", out var first), Is.True);
            Assert.That(first.FirstWorldArrival, Is.True);
            Assert.That(campaign.Connect("second", "Second", out var second), Is.True);
            Assert.That(second.FirstWorldArrival, Is.False);

            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("first", "First", out first), Is.True);
            Assert.That(first.FirstWorldArrival, Is.False);
            Assert.That(campaign.TryDeleteCharacter(first.id, () => true, out _), Is.True);
            Assert.That(campaign.TryDeleteCharacter(second.id, () => true, out _), Is.True);
            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("third", "Third", out var third), Is.True);
            Assert.That(third.FirstWorldArrival, Is.False);
        }

        [Test]
        public void UnstoredFirstArrivalDoesNotReserveTheOpening()
        {
            var campaign = new VillageCampaign(Rules(), new Dictionary<string, string>(), 0, 0);
            Assert.That(campaign.Connect("first", "First", out var first), Is.True);
            campaign.DiscardUnstoredCharacter(first);
            Assert.That(campaign.Connect("retry", "Retry", out var retry), Is.True);
            Assert.That(retry.FirstWorldArrival, Is.True);
        }

#if UNITY_EDITOR
        [Test]
        public void AnAuthoredQuestStageCanPauseWithoutAWalkOrDialogue()
        {
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/Workerborn/Data/Quests/FirstWork.asset");
            var quest = UnityEngine.Object.Instantiate(asset);
            try
            {
                typeof(QuestDefinition).GetField("pauseClockStages", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).SetValue(quest, DialogueQuestStage.InProgress);
                var rules = PrototypeTestContent.Rules();
                quest.RegisterRules(rules);
                Assert.That(rules.Walks, Is.Empty);
                var player = new VillageState(rules);
                Assert.That(player.RequestsClockPause, Is.False);
                player.AcceptIntroQuest();
                Assert.That(player.RequestsClockPause, Is.True);
                var save = player.Export();
                save.career = rules.IntroRequiredJobs;
                var ready = VillageState.Restore(save, rules);
                Assert.That(quest.DialogueStage(ready), Is.EqualTo(DialogueQuestStage.ReadyToReport));
                Assert.That(ready.RequestsClockPause, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(quest); }
        }

        [Test]
        public void RefugeesAreAlreadyOnTheRoadEvenWithoutAnOpenDialogue()
        {
            var quest = UnityEditor.AssetDatabase.LoadAssetAtPath<QuestDefinition>("Assets/Workerborn/Data/Quests/FindCampClearing.asset");
            var rules = Rules();
            rules.Story.campArrivalQuestId = quest.Id;
            quest.RegisterRules(rules);
            var observer = VillageState.CreatePlayer(rules, default);
            var walk = quest.WalkAndTalk;
            Assert.That(rules.FirstWalkId, Is.EqualTo(quest.Id));
            Assert.That(walk.PreventExit && walk.BlockPlayerInput, Is.True);
            Assert.That(walk.FollowUpTopic, Is.EqualTo(DialogueAction.CampWork));
            var traveler = VillageState.CreatePlayer(rules, default);
            traveler.BeginFirstWalk();
            Assert.That(traveler.RequestsClockPause, Is.True);
            Assert.That(traveler.Opening, Is.EqualTo(WalkOpening.LookAround));
            Assert.That(traveler.LookedAround(), Is.True);
            var progress = traveler.BeginQuestWalk(quest.Id);
            Assert.That(traveler.PassQuestWalkCheckpoint(progress, 0, true, true), Is.True);
            Assert.That(traveler.RequestsClockPause, Is.True);
            Assert.That(traveler.TryAcceptCampWork(rules.Story.campLeaderId), Is.True);
            Assert.That(traveler.RequestsClockPause, Is.True);
            Assert.That(observer.TryGetQuestWalk(quest.Id, out _), Is.False);
            Assert.That(observer.RequestsClockPause, Is.True);
            Assert.That(quest.DialogueStage(observer), Is.EqualTo(DialogueQuestStage.InProgress));
            Assert.That(walk.CanStartAt(DialogueQuestStage.Available), Is.False);
            var checkpoint = walk.CheckpointAt(0);
            Assert.That(checkpoint.Rescues.Length, Is.EqualTo(2));
            foreach (var rescue in checkpoint.Rescues)
            {
                Assert.That(rescue.collapseOnLine, Is.InRange(1, checkpoint.Lines.Length - 1));
                Assert.That(checkpoint.Lines[rescue.collapseOnLine - 1].SpeakerId, Is.EqualTo(rescue.passenger));
                Assert.That(rescue.afterLines, Is.EqualTo(rescue.collapseOnLine));
                Assert.That(checkpoint.Lines[rescue.afterLines].PartnerSpeaks, Is.True);
            }
            var destination = checkpoint.Destination;
            Assert.That(destination, Is.Not.Null);
            Assert.That(walk.Companions.Length, Is.EqualTo(2));
            foreach (var role in walk.Companions.Append(walk.CharacterId))
            {
                string instance = "resident-" + role;
                rules.RegisterResident(role, instance);
                var state = quest.NpcStateFor(instance, observer);
                Assert.That(state?.Activity, Is.EqualTo(NpcActivity.Event), role);
                Assert.That(state.Facility, Is.SameAs(destination), role);
            }
        }
#endif

        [Test]
        public void ResidentReferencesResolveUniqueDefinitionsAndKeepIndividualIds()
        {
            var rules = Rules();
            rules.RegisterResident("guide", "resident-a");
            rules.RegisterResident("guide", "resident-a");
            Assert.That(rules.ResidentId("guide"), Is.EqualTo("resident-a"));
            Assert.That(rules.ResidentId("resident-a"), Is.EqualTo("resident-a"));
            rules.RegisterResident("guide", "resident-b");
            Assert.That(rules.ResidentId("guide"), Is.EqualTo("guide"));
            Assert.That(rules.ResidentId("resident-b"), Is.EqualTo("resident-b"));
        }

        [Test]
        public void RefugeesArriveEquippedAndReloadPreservesRemovedClothes()
        {
            var rules = Rules();
            rules.Story.refugeeOutfit = new[] { "coat", "boots" };
            ItemCatalog.Configure(new[]
            {
                new ItemSpec("coat", "Coat", "", 2, 2, 1, 0, EquipmentSlot.Body),
                new ItemSpec("boots", "Boots", "", 1, 2, 1, 0, EquipmentSlot.Feet)
            });
            try
            {
                var state = VillageState.CreatePlayer(rules, default);
                Assert.That(state.Equipment[EquipmentSlot.Body], Is.EqualTo("coat"));
                Assert.That(state.EquippedCondition(EquipmentSlot.Body).durability, Is.EqualTo(100));
                Assert.That(state.Equipment[EquipmentSlot.Feet], Is.EqualTo("boots"));
                Assert.That(state.Inventory.Entries, Is.Empty);
                Assert.That(state.TryUnequip(EquipmentSlot.Body), Is.True);
                state = VillageState.Restore(state.Export(), rules);
                Assert.That(state.Equipment.ContainsKey(EquipmentSlot.Body), Is.False);
                Assert.That(state.Inventory.Count("coat"), Is.EqualTo(1));
                Assert.That(state.Equipment[EquipmentSlot.Feet], Is.EqualTo("boots"));
            }
            finally { ItemCatalog.ResetDefaults(); }
        }

        private static void ConfigureFirstWalk(VillageRules rules, string id, int checkpoints = 1)
        {
            rules.Story.campArrivalQuestId = rules.FirstWalkId = id;
            rules.ClockPauseConditions.Add(state => state.IsQuestWalkActive(id));
            rules.Walks.Add(id, new QuestWalkRule
            {
                CheckpointCount = checkpoints,
                Phase = (state, progress) => !state.CampArrivalComplete && progress.checkpoint < checkpoints
                    ? QuestWalkPhase.Walking : state.CanBeginCampWork && progress.checkpoint == checkpoints
                    ? QuestWalkPhase.FollowUp : QuestWalkPhase.Inactive
            });
        }

        [Test]
        public void LookingAroundAndRejoiningSurviveSaveWithoutReplayingTheOpening()
        {
            var rules = Rules();
            ConfigureFirstWalk(rules, "road");
            rules.Walks["road"].TeachMovement = true;
            var first = VillageState.CreatePlayer(rules, default);
            first.BeginFirstWalk();
            Assert.That(first.Opening, Is.EqualTo(WalkOpening.LookAround));
            Assert.That(first.IsQuestWalkActive("road"), Is.False);
            Assert.That(QuestProgress.StatusFor(first, VillageQuestPage.CampWork, null), Is.EqualTo(QuestProgressStatus.Inactive));
            var restored = VillageState.Restore(first.Export(), rules);
            Assert.That(restored.Opening, Is.EqualTo(WalkOpening.LookAround));
            Assert.That(restored.TryGetQuestWalk("road", out var before), Is.True);
            Assert.That(restored.PassQuestWalkCheckpoint(before, 0, true, true), Is.False);
            Assert.That(restored.MarkWalkGreeting(), Is.False);
            Assert.That(restored.LookedAround(), Is.True);
            Assert.That(restored.LookedAround(), Is.False);
            Assert.That(restored.MarkWalkGreeting(), Is.True);
            Assert.That(restored.MarkWalkGreeting(), Is.False);
            var ready = VillageState.Restore(restored.Export(), rules);
            ready.BeginFirstWalk();
            Assert.That(ready.Opening, Is.EqualTo(WalkOpening.Rejoin));
            Assert.That(ready.MarkWalkGreeting(), Is.False);
            Assert.That(QuestProgress.StatusFor(ready, VillageQuestPage.CampWork, null), Is.EqualTo(QuestProgressStatus.Active));
            Assert.That(ready.IsQuestWalkActive("road"), Is.False);
            var walk = ready.BeginQuestWalk("road");
            Assert.That(ready.ConfirmQuestWalkLine(walk, 1), Is.True);
            var ongoing = VillageState.Restore(ready.Export(), rules);
            ongoing.BeginFirstWalk();
            Assert.That(ongoing.Opening, Is.EqualTo(WalkOpening.None));
            Assert.That(ongoing.IsQuestWalkActive("road"), Is.True);
            Assert.That(ongoing.TryGetQuestWalk("road", out var line) && line.nextLine == 1, Is.True);
        }

        [Test]
        public void CampaignHoldsTheClockThroughTheOfferAndReleasesOnlyItsOwnPause()
        {
            var rules = Rules();
            ConfigureFirstWalk(rules, "road");
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0, 0);
            Assert.That(campaign.Connect("p", "First", out var profile), Is.True);
            double start = campaign.World.Clock;
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            campaign.Tick(3000f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start));
            var state = VillageState.Restore(profile.character, rules);
            var walk = state.BeginQuestWalk("road");
            Assert.That(state.ConfirmQuestWalkLine(walk, 1), Is.True);
            Assert.That(campaign.Checkpoint("p", state.Export()), Is.True);
            campaign.Disconnect("p");
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            Assert.That(campaign.Connect("p", "First", out profile), Is.True);
            Assert.That(profile.FirstWorldArrival, Is.False);
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            state = VillageState.Restore(profile.character, rules);
            Assert.That(state.TryGetQuestWalk("road", out walk) && walk.nextLine == 1, Is.True);
            Assert.That(state.PassQuestWalkCheckpoint(walk, 1, true, true), Is.True);
            Assert.That(campaign.Checkpoint("p", state.Export()), Is.True);
            campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0, 0, campaign.Export());
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            Assert.That(campaign.Connect("p", "First", out profile), Is.True);
            Assert.That(VillageState.Restore(profile.character, rules).CanBeginCampWork, Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            campaign.Tick(10f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start));
            Assert.That(campaign.Perform("p", CampaignAction.AcceptCampWork, "other", 0, false, out _), Is.False);
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            var otherEvent = campaign.ClockPauses.Pause();
            Assert.That(campaign.Perform("p", CampaignAction.AcceptCampWork, "leader", 0, false, out _), Is.True);
            campaign.Tick(1f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start));
            otherEvent.Dispose();
            otherEvent.Dispose();
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            campaign.Tick(1f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start + rules.MinutesPerSecond).Within(.001d));
            Assert.That(campaign.Connect("p2", "Later", out _), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
        }

        [Test]
        public void TheFirstSnapshotAlreadyContainsTheWalkAndOnlyItsOwnerCanResumeIt()
        {
            var rules = Rules();
            const string quest = "find-clearing";
            ConfigureFirstWalk(rules, quest);
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("first", "First", out var initial), Is.True);
            Assert.That(VillageState.Restore(initial.character, rules).TryGetQuestWalk(quest, out var walk), Is.True);
            Assert.That(walk.checkpoint, Is.Zero);
            Assert.That(walk.nextLine, Is.Zero);
            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("later", "Later", out var later), Is.True);
            Assert.That(later.FirstWorldArrival, Is.False);
            var guest = VillageState.Restore(later.character, rules);
            Assert.That(guest.TryGetQuestWalk(quest, out _), Is.False);
            guest.BeginQuestWalk(quest);
            Assert.That(campaign.Checkpoint("later", guest.Export()), Is.False);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            Assert.That(campaign.Connect("first", "First", out var first), Is.True);
            Assert.That(first.FirstWorldArrival, Is.True);

            var player = VillageState.Restore(first.character, rules);
            Assert.That(player.TryGetQuestWalk(quest, out _), Is.True);
            Assert.That(campaign.Checkpoint("first", player.Export()), Is.True);
            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("first", "First", out first), Is.True);
            Assert.That(first.FirstWorldArrival, Is.False);
        }

        [Test]
        public void LateArrivalsJoinTheClearingOrEstablishedCampAtItsCurrentProgress()
        {
            var rules = Rules();
            const string quest = "find-clearing";
            ConfigureFirstWalk(rules, quest);
            rules.CampJoinPoint = (100f, 89f);
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("first", "First", out var first), Is.True);
            var player = VillageState.Restore(first.character, rules);
            Assert.That(player.CampConstructionSiteVisible("shelter"), Is.False);
            Assert.That(first.character.playerZ, Is.Zero);
            var walk = player.BeginQuestWalk(quest);
            Assert.That(player.PassQuestWalkCheckpoint(walk, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(campaign.Checkpoint("first", player.Export()), Is.True);
            Assert.That(campaign.World.campClearingFound, Is.True);

            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("second", "Second", out var second), Is.True);
            var arriving = VillageState.Restore(second.character, rules);
            Assert.That(second.FirstWorldArrival, Is.False);
            Assert.That(arriving.CampStage, Is.EqualTo(CampPhase.Establish));
            Assert.That(arriving.CanBeginCampWork, Is.True);
            Assert.That(arriving.CampConstructionSiteVisible("shelter"), Is.False);
            Assert.That(second.character.playerZ, Is.EqualTo(89f));
            Assert.That(arriving.TryGetQuestWalk(quest, out _), Is.False);
            Assert.That(campaign.Perform("second", CampaignAction.AcceptCampWork, "leader", 0, false, out _), Is.True);
            var builder = VillageState.Restore(second.character, rules);
            Assert.That(builder.CampConstructionSiteVisible("shelter"), Is.True);
            Assert.That(builder.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(campaign.Checkpoint("second", builder.Export()), Is.True);
            Assert.That(campaign.Perform("second", CampaignAction.BuildFacility, "shelter", 0, false, out _), Is.True);
            Assert.That(campaign.Perform("second", CampaignAction.BuildFacility, "kitchen", 1, false, out _), Is.True);

            Assert.That(campaign.Connect("third", "Third", out var third), Is.True);
            var helper = VillageState.Restore(third.character, rules);
            Assert.That(third.FirstWorldArrival, Is.False);
            Assert.That(helper.CampStage, Is.EqualTo(CampPhase.Survival));
            Assert.That(helper.Journey, Is.EqualTo(SoulJourney.CampHelper));
            Assert.That(helper.FacilityAt("shelter"), Is.EqualTo("tent"));
            Assert.That(helper.Inventory.Count(ItemIds.Axe), Is.EqualTo(1));
            Assert.That(helper.TryAcceptCampWork("leader"), Is.False);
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
            state = VillageState.Restore(state.Export(), rules);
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
        public void UnresolvedNeedDoesNotRepeatItsSpeechUntilActuallyRecovered()
        {
            var memory = new NeedEpisodeMemory();
            var rule = new CharacterNeedRule { id = "fuel", source = NeedSource.ItemReserve, complainBelow = .2f };
            var unmet = new CharacterNeed(rule, 0f);
            memory.Observe(new[] { unmet }, 0);
            Assert.That(memory.TryAnnounce(unmet, 0), Is.True);
            // One persistent shortage can continue across several days.
            for (int minute = 100; minute <= 6000; minute += 100)
            {
                memory.Observe(new[] { unmet }, minute);
                Assert.That(memory.TryAnnounce(unmet, minute), Is.False);
            }
            var supplied = new CharacterNeed(rule, 1f);
            memory.Observe(new[] { supplied }, 6010d);
            memory.Observe(new[] { unmet }, 6030d);
            Assert.That(memory.TryAnnounce(unmet, 6030d), Is.False);
            memory.Observe(new[] { supplied }, 6100d);
            memory.Observe(new[] { supplied }, 6160d);
            memory.Observe(new[] { unmet }, 6170d);
            Assert.That(memory.TryAnnounce(unmet, 6170d), Is.True);
        }

        [Test]
        public void ANewMealPeriodCanHaveItsOwnNeedEpisode()
        {
            var memory = new NeedEpisodeMemory();
            var rule = new CharacterNeedRule { id = "breakfast", source = NeedSource.Meal };
            var hungry = new CharacterNeed(rule, 0f, 360d);
            memory.Observe(new[] { hungry }, 430d);
            Assert.That(memory.TryAnnounce(hungry, 430d), Is.True);
            var again = new CharacterNeed(rule, 0f, 1800d);
            memory.Observe(new[] { again }, 1870d);
            Assert.That(memory.TryAnnounce(again, 1870d), Is.True);
        }

        [Test]
        public void SharedWinterReserveMeasuresRealOperatingStockNotEveryResidentsBag()
        {
            var rules = Rules();
            rules.Calendar.festivalDemandMultiplier = 1f;
            rules.Needs.needs = new[]
            {
                new CharacterNeedRule { id = "fuel", source = NeedSource.ItemReserve, itemId = ItemIds.Branch,
                    targetStock = 4, sharedReserve = true }
            };
            var actor = new VillageState(rules);
            actor.Inventory.TryAdd(ItemIds.Branch, 8);
            Assert.That(actor.NeedSatisfaction("fuel"), Is.Null, "No accepting facility has been built.");
            actor.SetSharedReserve(ItemIds.Branch, 0);
            Assert.That(actor.NeedSatisfaction("fuel"), Is.Zero);
            actor.SetSharedReserve(ItemIds.Branch, 2);
            Assert.That(actor.NeedSatisfaction("fuel"), Is.EqualTo(.5f));
            actor.SetSharedReserve(ItemIds.Branch, 4);
            Assert.That(actor.NeedSatisfaction("fuel"), Is.EqualTo(1f));
            Assert.That(actor.PersonalReserveTarget(ItemIds.Branch), Is.Zero);
        }

        [Test]
        public void SupplierCollectsALoadBeforeTravellingUnlessNoFurtherResourceIsAvailable()
        {
            Assert.That(NpcSupplyPolicy.WorthRestocking(4, 20, 1), Is.False);
            Assert.That(NpcSupplyPolicy.WorthRestocking(4, 20, 4), Is.True);
            Assert.That(NpcSupplyPolicy.BatchSize(4, 2), Is.EqualTo(2));
            Assert.That(NpcSupplyPolicy.ShouldDeliver(1, 4, 16, true, false), Is.False);
            Assert.That(NpcSupplyPolicy.ShouldDeliver(3, 4, 16, true, false), Is.False);
            Assert.That(NpcSupplyPolicy.ShouldDeliver(4, 4, 16, true, false), Is.True);
            Assert.That(NpcSupplyPolicy.ShouldDeliver(1, 4, 16, false, false), Is.True);
            Assert.That(NpcSupplyPolicy.ShouldDeliver(1, 4, 16, true, true), Is.True);
            Assert.That(NpcSupplyPolicy.ShouldDeliver(4, 4, 0, false, true), Is.False);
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
            var restored = VillageState.Restore(state.Export(), rules);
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
            var saved = new CampaignRecord { schema = CampaignRecord.CurrentSchema, worldId = Guid.NewGuid().ToString("N"), world = initial.ExportWorld(), profiles = new[]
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
