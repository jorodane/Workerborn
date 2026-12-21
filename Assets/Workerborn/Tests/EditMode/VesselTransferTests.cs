using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class VesselTransferTests
    {
        private static readonly FirePoint Point = new(10, 9);
        private static VillageState Station()
        {
            var rules = CampaignStoryTests.FireRules();
            CookingTests.Configure(rules);
            rules.OutdoorGround = (x, z) => x >= Point.x;
            var s = CampaignStoryTests.PrepareFire(rules, Point);
            Assert.That(s.TrySetCookingPot(), Is.True);
            Assert.That(Cook(s, CookingAction.TakeLadle), Is.True);
            return s;
        }

        private static bool Cook(VillageState s, CookingAction action, int ml = 0, int entry = 0) =>
            s.TryCook(new KitchenCommand { action = action, point = Point,
                revision = s.KitchenAt(Point).revision, amount = ml, entry = entry }, Point);

        private static VesselCommand Plan(VillageState s, int tool, int ml, int destination = 0) =>
            new VesselCommand { hand = tool, target = destination, ground = Point, amount = ml,
                held = s.Inventory.Find(tool).Condition.contents,
                other = s.Inventory.Find(destination)?.Condition.contents ?? default };

        private static int Ladle(VillageState s) => s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Ladle).Id;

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
            Assert.That(s.CanTransferAt(Point, pour: false), Is.True);
            Assert.That(s.CanTransferAt(outside, pour: false), Is.False);
            Assert.That(s.CanTransferAt(outside, pour: true), Is.False);
            Assert.That(s.CanTransferAt(new FirePoint(float.PositiveInfinity, 0), pour: false), Is.False);

            var world = s.ExportWorld();
            world.day += SeasonalCalendarRules.BrightDays;
            s.ApplyWorld(world);
            Assert.That(s.CanTransferAt(Point, pour: false), Is.False);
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
            snow.ground = Point;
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
            Assert.That(Cook(s, CookingAction.Melt), Is.True);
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
            Assert.That(Cook(s, CookingAction.Begin), Is.True);
            Assert.That(s.KitchenAt(Point).recipe, Is.EqualTo("mushroom_soup"));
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
            Assert.That(Cook(s, CookingAction.Melt), Is.False);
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
            command.ground = Point;
            Assert.That(Submit(), Is.True);
            Assert.That(Submit(), Is.False);
            Assert.That(VillageState.Restore(owner.character, s.Rules).Inventory.Find(Ladle(s)).Condition.contents.ml, Is.EqualTo(123));
        }
    }
}
