using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class VesselTransferTests
    {
        private static readonly FirePoint Point = new(10, 9);
        private static readonly FirePoint Snow = new(11.5f, 9);
        private static VillageState Station()
        {
            var rules = CampaignStoryTests.FireRules();
            CookingTests.Configure(rules);
            rules.IgnitionRecipes[0].radius = 1.25f;
            rules.OutdoorGround = (x, z) => x >= Point.x;
            var s = CampaignStoryTests.PrepareFire(rules, Point);
            Assert.That(s.TryReportCampFire(s.Rules.Story.campLeaderId), Is.True);
            Assert.That(s.TrySetCookingPot(), Is.True);
            Assert.That(Cook(s, CookingAction.TakeLadle), Is.True);
            return s;
        }

        private static bool Cook(VillageState s, CookingAction action, int ml = 0, int entry = 0) =>
            s.TryCook(new KitchenCommand { action = action, point = Point,
                revision = s.KitchenAt(Point).revision, amount = ml, entry = entry }, Point);

        private static VesselCommand Plan(VillageState s, int tool, int ml, int destination = 0) =>
            new VesselCommand { hand = tool, target = destination, ground = Snow, amount = ml,
                held = s.Inventory.Find(tool).Condition.contents,
                other = s.Inventory.Find(destination)?.Condition.contents ?? default };

        private static int Ladle(VillageState s) => s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Ladle).Id;

        [Test]
        public void OneTorchClearsBothBedsInOrderWithoutStartingACampfire()
        {
            var rules = CampaignStoryTests.FireRules();
            rules.Calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain };
            var first = new FirePoint(-3, 0);
            var second = new FirePoint(3, 0);
            rules.CampRestSites.Add(first);
            rules.CampRestSites.Add(second);
            var state = VillageState.CreatePlayer(rules, default);
            Assert.That(state.SnowDepthAt(first), Is.EqualTo(SnowCover.FullDepth));
            state.CampTorchProgress = .1f;
            Assert.That(state.SnowDepthAt(first), Is.GreaterThan(0f).And.LessThan(state.SnowDepthAt(new FirePoint(-2, 0))));
            state.CampTorchProgress = 1f;
            Assert.That(state.SnowDepthAt(first), Is.Zero);
            Assert.That(state.SnowDepthAt(second), Is.EqualTo(SnowCover.FullDepth));
            state.CampTorchProgress = 2f;
            Assert.That(state.SnowDepthAt(second), Is.Zero);
            Assert.That(state.SnowDepthAt(default), Is.EqualTo(SnowCover.FullDepth));
            rules.SnowRetention = (x, z) => .5f;
            Assert.That(state.SnowDepthAt(default), Is.EqualTo(SnowCover.FullDepth / 2));
            Assert.That(state.SnowDepthAt(first), Is.Zero);
            Assert.That(state.Fires, Is.Empty);
        }

        [Test]
        public void LightingTheHearthDoesNotRestoreSnowUnderOccupiedMats()
        {
            var rules = CampaignStoryTests.FireRules();
            CookingTests.Configure(rules);
            rules.Calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain };
            var mat = new FirePoint(13, 10);
            rules.CampRestSites.Add(mat);
            var state = CampaignStoryTests.PrepareFire(rules, Point);
            Assert.That(state.AwaitingFireReport, Is.True);
            Assert.That(state.SnowDepthAt(Point), Is.EqualTo(SnowCover.FullDepth));
            Assert.That(state.SnowAt(mat), Is.False);
            Assert.That(VillageState.Restore(state.Export(), rules).SnowAt(mat), Is.False);
        }

        [Test]
        public void SnowRetreatsToTheActualHeatBoundaryAndReturnsWhenTheFireExpires()
        {
            var rules = CampaignStoryTests.FireRules();
            rules.Calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain };
            var state = CampaignStoryTests.PrepareFire(rules, Point);
            float radius = rules.IgnitionRecipes[0].radius;
            Assert.That(state.SnowOnGround, Is.True);
            var rim = new FirePoint(Point.x + radius - .01f, Point.z);
            Assert.That(state.SnowDepthAt(Point), Is.EqualTo(.42f));
            var cold = state.Export();
            state.AdvanceSnow(1f);
            float near = state.SnowDepthAt(Point);
            Assert.That(near, Is.GreaterThan(0f).And.LessThan(state.SnowDepthAt(rim)));
            Assert.That(state.SnowDepthAt(rim), Is.LessThan(.42f));
            Assert.That(VillageState.Restore(cold, rules).SnowDepthAt(Point), Is.EqualTo(.42f));
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.SnowDepthAt(Point), Is.EqualTo(near));
            state.AdvanceSnow(5f);
            Assert.That(state.SnowAt(Point), Is.False);
            Assert.That(state.SnowAt(rim), Is.True);
            state.AdvanceSnow(15f);
            Assert.That(state.SnowAt(new FirePoint(Point.x + radius + .01f, Point.z)), Is.True);
            foreach (float dx in new[] { -3f, 3f, radius - .01f })
                Assert.That(state.SnowAt(new FirePoint(Point.x + dx, Point.z)), Is.False);
            state.AdvanceTime((rules.IgnitionRecipes[0].initialMinutes + 1) / rules.MinutesPerSecond);
            Assert.That(state.SnowAt(Point), Is.True);
        }

        [Test]
        public void SharedSnowUsesElapsedHeatAndPreservesEarlierSnapshots()
        {
            var rules = CampaignStoryTests.FireRules();
            rules.Calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain };
            var state = CampaignStoryTests.PrepareFire(rules, Point);
            var snapshot = state.ExportWorld();
            var first = snapshot.fires;
            state.AdvanceSnow(1f);
            for (int i = 0; i < 5; i++)
                VillageState.AdvanceSnow(ref snapshot.fires, ref snapshot.campProjects, rules, snapshot.day, snapshot.minute, .2f);
            Assert.That(first[0].snowRemaining, Is.EqualTo(1f));
            Assert.That(snapshot.fires[0].snowRemaining, Is.EqualTo(state.Fires[0].snowRemaining).Within(.00001f));
            float normal = snapshot.fires[0].snowRemaining;
            rules.Calendar.samhainTemperature -= 10f;
            var colder = first;
            VillageState.AdvanceSnow(ref colder, ref snapshot.campProjects, rules, snapshot.day, snapshot.minute, 1f);
            Assert.That(colder[0].snowRemaining, Is.GreaterThan(normal));
        }

        [Test]
        public void CopperAndTinKeepTheirVolumesAcrossInventoryPotAndSaveTransfers()
        {
            var s = Station();
            Assert.That(s.Inventory.TryAdd(ItemIds.Bowl, 1, new EquipmentCondition
                { contents = new VesselContents { id = "copper", ml = 240 } }), Is.True);
            Assert.That(s.Inventory.TryAdd(ItemIds.WaterJug, 1, new EquipmentCondition
                { contents = new VesselContents { id = "tin", ml = 90 } }), Is.True);
            int bowl = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl).Id;
            int jug = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.WaterJug).Id;
            int ladle = Ladle(s);
            var pour = Plan(s, jug, 60, bowl);
            Assert.That(s.TryTransfer(pour, Point), Is.True);
            Assert.That(s.TryTransfer(pour, Point), Is.False);
            var snapshot = s.Export();
            var blend = s.Inventory.Find(bowl).Condition.contents;
            Assert.That(blend.AmountOf("copper"), Is.EqualTo(240));
            Assert.That(blend.AmountOf("tin"), Is.EqualTo(60));
            Assert.That(s.CanConsume(s.Inventory.Find(bowl)), Is.False);
            Assert.That(s.TryEatFood(bowl), Is.False);
            Assert.That(s.TryTransfer(Plan(s, ladle, 125, bowl), Point), Is.True);
            var held = s.Inventory.Find(ladle).Condition.contents;
            Assert.That(held.AmountOf("copper"), Is.EqualTo(100));
            Assert.That(held.AmountOf("tin"), Is.EqualTo(25));
            Assert.That(Cook(s, CookingAction.Pour, 125, ladle), Is.True);
            Assert.That(Cook(s, CookingAction.Pour, 30, jug), Is.True);
            Assert.That(s.KitchenAt(Point).Count("tin"), Is.EqualTo(55));
            Assert.That(Cook(s, CookingAction.Begin), Is.False);
            Assert.That(Cook(s, CookingAction.Draw, 31, bowl), Is.True);
            var resumed = VillageState.Restore(s.Export(), s.Rules);
            var cup = resumed.Inventory.Find(bowl).Condition.contents;
            Assert.That(cup.AmountOf("copper"), Is.EqualTo(160));
            Assert.That(cup.AmountOf("tin"), Is.EqualTo(46));
            Assert.That(cup.AmountOf("copper") + resumed.KitchenAt(Point).Count("copper"), Is.EqualTo(240));
            Assert.That(cup.AmountOf("tin") + resumed.KitchenAt(Point).Count("tin"), Is.EqualTo(90));
            Assert.That(VillageState.Restore(snapshot, s.Rules).Inventory.Find(bowl).Condition.contents, Is.EqualTo(blend));
        }

        [Test]
        public void EachWholeMillilitreSplitConservesEveryMaterialAndItsSalt()
        {
            var original = VesselContents.Mix(new[]
            {
                new VesselContents { id = "copper", ml = 173 },
                new VesselContents { id = "tin", ml = 57, saltMg = 37 },
                new VesselContents { id = "zinc", ml = 19 }
            });
            for (int amount = 1; amount <= original.ml; ++amount)
            {
                var remaining = original;
                var portion = remaining.Take(amount);
                Assert.That(portion.Valid(amount), Is.True);
                Assert.That(portion.ml, Is.EqualTo(amount));
                Assert.That(remaining.ml + portion.ml, Is.EqualTo(original.ml));
                Assert.That(VesselContents.Mix(new[] { remaining, portion }), Is.EqualTo(original));
            }
            var invalid = original;
            invalid.ml++;
            Assert.That(invalid.Valid(300), Is.False);
            var empty = default(VesselContents);
            Assert.That(VesselTransfer.Move(ref invalid, ref empty, 300, 1), Is.False);
            Assert.That(empty.Empty, Is.True);
            Assert.That(VesselTransfer.Move(ref original, ref empty, 120, 121), Is.False);
            Assert.That(original.ml, Is.EqualTo(249));
        }

        [Test]
        public void MixedDrinksCountEachPartAndPourBackAsRecipeInputs()
        {
            var s = Station();
            var mixed = VesselContents.Mix(new[]
            {
                new VesselContents { id = "stock", ml = 150, ingredients = new[] { ItemIds.Mushroom },
                    preparation = new[] { new IngredientState { id = ItemIds.Mushroom, cooked = 55 } } },
                new VesselContents { id = VesselContents.Water, ml = 150 }
            });
            Assert.That(s.Inventory.TryAdd(ItemIds.Bowl, 1, new EquipmentCondition { contents = mixed }), Is.True);
            var bowl = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl);
            Assert.That(s.CanConsume(bowl), Is.True);
            var drink = new KitchenCommand { action = CookingAction.Drink, entry = bowl.Id, expected = mixed, amount = 100,
                point = Point, revision = s.KitchenAt(Point).revision };
            Assert.That(s.TryCook(drink, Point), Is.True);
            Assert.That(s.Fullness, Is.EqualTo(5));
            Assert.That(Cook(s, CookingAction.Pour, 200, bowl.Id), Is.True);
            var pot = s.KitchenAt(Point);
            Assert.That(pot.Count(VesselContents.Water), Is.EqualTo(100));
            Assert.That(pot.Count("stock"), Is.EqualTo(100));
            Assert.That(pot.inputs.Single(i => i.id == "stock").preparation.Single().cooked, Is.EqualTo(55));
            Assert.That(s.Inventory.TryAdd(ItemIds.Mushroom, 1), Is.True);
            Assert.That(Cook(s, CookingAction.PourWater, 100), Is.True);
            Assert.That(Cook(s, CookingAction.Add, 1, s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Mushroom).Id), Is.True);
            s.AdvanceKitchens(10);
            Assert.That(s.KitchenAt(Point).output.id, Is.EqualTo("mushroom_soup"));
        }

        [Test]
        public void PreparationMovesNothingAndTheReleaseTimeDeterminesTheExactVolume()
        {
            var fill = new TransferMeasure(300, 0, 500, false);
            Assert.That(fill.Amount(0), Is.Zero);
            Assert.That(fill.Amount(TransferMeasure.Preparation), Is.Zero);
            Assert.That(fill.Amount(TransferMeasure.Preparation + .5), Is.EqualTo(75));
            Assert.That(fill.Amount(TransferMeasure.Preparation + 1), Is.EqualTo(150));
            Assert.That(fill.Amount(50), Is.EqualTo(300));
            var pour = new TransferMeasure(300, 75, 1000, true);
            Assert.That(pour.Remaining(pour.Amount(.5)), Is.EqualTo(75));
            Assert.That(pour.Remaining(pour.Amount(.9)), Is.EqualTo(15));
            Assert.That(pour.Remaining(pour.Amount(1)), Is.Zero);
            Assert.That(new TransferMeasure(300, 75, 12, true).Amount(20), Is.EqualTo(12));
            Assert.That(new TransferMeasure(150, 85, 120, false).Amount(20), Is.EqualTo(65));
            Assert.That(fill.Amount(double.NaN), Is.Zero);
        }

        [Test]
        public void GroundOptionsUseTheSameTerrainAndSeasonAsTheActualTransfer()
        {
            var s = Station();
            var outside = new FirePoint(9.9f, Point.z);
            Assert.That(s.CanTransferAt(Point, pour: false), Is.False);
            Assert.That(s.CanTransferAt(Snow, pour: false), Is.True);
            Assert.That(s.CanTransferAt(outside, pour: false), Is.False);
            Assert.That(s.CanTransferAt(outside, pour: true), Is.False);
            Assert.That(s.CanTransferAt(new FirePoint(float.PositiveInfinity, 0), pour: false), Is.False);

            var world = s.ExportWorld();
            world.day += SeasonalCalendarRules.BrightDays;
            s.ApplyWorld(world);
            Assert.That(s.CanTransferAt(Point, pour: false), Is.False);
            Assert.That(s.CanTransferAt(Snow, pour: false), Is.False);
            Assert.That(s.CanTransferAt(Point, pour: true), Is.True);
        }

        [Test]
        public void GroundChecksCapacitySeasonReachAndTheActualTerrainAndRejectsReplays()
        {
            var s = Station();
            int tool = Ladle(s);
            Assert.That(Cook(s, CookingAction.TakeLadle), Is.False);
            Assert.That(s.TryTransfer(Plan(s, tool, 151), Point), Is.False);
            Assert.That(s.TryTransfer(Plan(s, tool, 0), Point), Is.False);
            var snow = Plan(s, tool, 112);
            Assert.That(s.TryTransfer(snow, default), Is.False);
            snow.ground = new FirePoint(9.9f, 9);
            Assert.That(s.TryTransfer(snow, Point), Is.False);
            snow.ground = Snow;
            var world = s.ExportWorld();
            world.day += SeasonalCalendarRules.BrightDays;
            s.ApplyWorld(world);
            Assert.That(s.TryTransfer(snow, Point), Is.False);
            world.day -= SeasonalCalendarRules.BrightDays;
            s.ApplyWorld(world);
            Assert.That(s.TryTransfer(snow, Point), Is.True);
            Assert.That(s.TryTransfer(snow, Point), Is.False);
            Assert.That(s.Inventory.Find(tool).Condition.contents.id, Is.EqualTo(VesselContents.Snow));
            Assert.That(s.TryTransfer(Plan(s, tool, 17), Point), Is.True);
            Assert.That(s.Inventory.Find(tool).Condition.contents.ml, Is.EqualTo(95));
            Assert.That(s.TryTransfer(Plan(s, tool, 95), Point), Is.True);
            Assert.That(s.Inventory.Find(tool).Condition.contents.Empty, Is.True);
        }

        [Test]
        public void EmptyLadleScoopsFromBowlThenPoursBackPartiallyWithoutChangingSaltOrIngredients()
        {
            var s = Station();
            var meal = new VesselContents { id = "stock", ml = 300, saltMg = 1789, ingredients = new[] { ItemIds.Mushroom } };
            Assert.That(s.Inventory.TryAdd(ItemIds.Bowl, 1, new EquipmentCondition { contents = meal }), Is.True);
            int bowl = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl).Id;
            int ladle = Ladle(s);
            var take = Plan(s, ladle, 101, bowl);
            Assert.That(s.PlanTransfer(take, Point, out var measure, out var material, out _), Is.True);
            Assert.That(measure.Pour, Is.False);
            Assert.That(material, Is.EqualTo("stock"));
            Assert.That(s.TryTransfer(take, Point), Is.True);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(Cook(s, CookingAction.TakeLadle), Is.False);
            Assert.That(s.TryTransfer(Plan(s, ladle, 37, bowl), Point), Is.True);
            Assert.That(s.Inventory.Find(bowl).Condition.contents.ml, Is.EqualTo(236));
            Assert.That(s.Inventory.Find(ladle).Condition.contents.ml, Is.EqualTo(64));
            Assert.That(s.TryTransfer(Plan(s, ladle, 64, bowl), Point), Is.True);
            Assert.That(s.Inventory.Find(bowl).Condition.contents, Is.EqualTo(meal));
            Assert.That(s.Inventory.Find(ladle).Condition.contents.Empty, Is.True);
            Assert.That(s.TryTransfer(Plan(s, ladle, 95), Point), Is.True);
            Assert.That(s.TryTransfer(Plan(s, ladle, 51, bowl), Point), Is.False);
            Assert.That(s.Inventory.Find(ladle).Condition.contents.ml, Is.EqualTo(95));
            Assert.That(s.TryTransfer(Plan(s, ladle, 1, ladle), Point), Is.False);
            Assert.That(s.TryListPersonalShopItem(ladle), Is.True);
            Assert.That(s.TryTransfer(Plan(s, ladle, 1), Point), Is.False);
        }

        [Test]
        public void LadleSkimsOnlyMeltwaterWhileSnowIsStillThawing()
        {
            var s = Station();
            int tool = Ladle(s);
            Assert.That(s.TryTransfer(Plan(s, tool, 150), Point), Is.True);
            Assert.That(Cook(s, CookingAction.Pour, 150, tool), Is.True);
            s.AdvanceKitchens(2);
            var pot = s.KitchenAt(Point);
            Assert.That(pot.PlanTransfer(s.Rules.Kitchen, s.Inventory.Find(tool), false, out var measure, out var id), Is.Null);
            Assert.That(id, Is.EqualTo(VesselContents.Water));
            Assert.That(measure.Limit, Is.EqualTo(40));
            Assert.That(Cook(s, CookingAction.Draw, 41, tool), Is.False);
            Assert.That(Cook(s, CookingAction.Draw, 40, tool), Is.True);
            Assert.That(s.Inventory.Find(tool).Condition.contents.id, Is.EqualTo(VesselContents.Water));
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Snow), Is.EqualTo(110));
            s.AdvanceKitchens(2);
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Snow), Is.EqualTo(70));
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Water), Is.EqualTo(40));
        }

        [Test]
        public void SnowCanBeMeltedDrawnAndReusedWhilePreviousWorldSnapshotsRemainFrozen()
        {
            var s = Station();
            int tool = Ladle(s);
            for (int i = 0; i < 2; ++i)
            {
                Assert.That(s.TryTransfer(Plan(s, tool, 150), Point), Is.True);
                Assert.That(Cook(s, CookingAction.Pour, 150, tool), Is.True);
            }
            var snowy = s.ExportWorld();
            Assert.That(Cook(s, CookingAction.Begin), Is.False);
            s.AdvanceKitchens(1);
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Snow), Is.EqualTo(280));
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Water), Is.EqualTo(20));
            s = VillageState.Restore(s.Export(), s.Rules);
            s.AdvanceKitchens(14);
            Assert.That(snowy.fires.Single().kitchen.Count(VesselContents.Snow), Is.EqualTo(300));
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Water), Is.EqualTo(300));
            Assert.That(Cook(s, CookingAction.Draw, 66, tool), Is.True);
            var stale = new KitchenCommand { action = CookingAction.Pour, point = Point,
                revision = s.KitchenAt(Point).revision, amount = 45, entry = tool, measured = true };
            Assert.That(s.TryCook(stale, Point), Is.False);
            Assert.That(s.Inventory.Find(tool).Condition.contents.ml, Is.EqualTo(66));
            Assert.That(Cook(s, CookingAction.Pour, 66, tool), Is.True);
            Assert.That(s.Inventory.TryAdd(ItemIds.Mushroom, 1), Is.True);
            Assert.That(Cook(s, CookingAction.Add, 1, s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Mushroom).Id), Is.True);
            s.AdvanceKitchens(10);
            Assert.That(s.KitchenAt(Point).output.id, Is.EqualTo("mushroom_soup"));
        }

        [Test]
        public void FilledPortablePotMountsWithoutLosingContentsAndColdSnowStaysFrozen()
        {
            var s = Station();
            Assert.That(Cook(s, CookingAction.Pack), Is.True);
            int pot = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Pot).Id;
            Assert.That(s.TryTransfer(Plan(s, pot, 1385), Point), Is.True);
            Assert.That(Cook(s, CookingAction.Mount, entry: pot), Is.True);
            s.AdvanceTime(1500);
            s.AdvanceKitchens(30);
            Assert.That(s.KitchenAt(Point).Count(VesselContents.Snow), Is.EqualTo(1385));
        }

        [Test]
        public void MultiplayerChecksTheActualLocationAndInventorySnapshot()
        {
            var s = Station();
            var campaign = new VillageCampaign(s.Rules, new Dictionary<string,string>(), Point.x, Point.z);
            Assert.That(campaign.Connect("one", "One", out var owner), Is.True);
            var save = s.Export();
            save.playerX = Point.x;
            save.playerZ = Point.z;
            campaign.StoreSolo("one", s.ExportWorld(), save);
            var command = Plan(s, Ladle(s), 123);
            bool Submit() => campaign.Perform("one", CampaignAction.TransferContents, null, 1, false, out _, vessel: command);
            command.ground = default;
            Assert.That(Submit(), Is.False);
            command.ground = Snow;
            Assert.That(Submit(), Is.True);
            Assert.That(Submit(), Is.False);
            Assert.That(VillageState.Restore(owner.character, s.Rules).Inventory.Find(Ladle(s)).Condition.contents.ml, Is.EqualTo(123));
        }
    }
}
