using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class MapLayoutTests
    {
        private sealed class Change
        {
            internal int era;
            internal string position;
            internal bool? present;
        }

        [Test]
        public void EraChangesInheritEachPropertyAndOnlyNewChangesApplyDuringDevelopment()
        {
            var moved = new Change { era = 2, position = "new location" };
            var cleared = new Change { era = 3, present = false };
            var movedAgain = new Change { era = 5, position = "next location" };
            var changes = new[] { cleared, movedAgain, moved };
            Assert.That(EraTimeline.LastChange(changes, 0, 1, c => c.era), Is.Null);
            Assert.That(EraTimeline.LastChange(changes, 0, 3, c => c.era, c => c.position != null), Is.SameAs(moved));
            Assert.That(EraTimeline.LastChange(changes, 0, 4, c => c.era, c => c.present.HasValue), Is.SameAs(cleared));
            Assert.That(EraTimeline.LastChange(changes, 2, 3, c => c.era, c => c.position != null), Is.Null);
            Assert.That(EraTimeline.LastChange(changes, 2, 3, c => c.era, c => c.present.HasValue), Is.SameAs(cleared));
            Assert.That(EraTimeline.LastChange(changes, 3, 4, c => c.era), Is.Null);
            Assert.That(EraTimeline.LastChange(changes, 3, 7, c => c.era, c => c.position != null), Is.SameAs(movedAgain));
        }

        private static VillageRules Rules()
        {
            var rules = new VillageRules
            {
                MapId = "coast", GuidedIncarnation = false, ExpansionTitle = "Expand",
                DonationItemId = ItemIds.Branch, MinutesPerSecond = 1f
            };
            var land = new PlotFootprint(2, 2, PlotGround.Land);
            rules.BuildPlots.Add("commons", land);
            rules.BuildPlots.Add("new-field", new PlotFootprint(2, 2, PlotGround.Land, firstEra: 2));
            rules.PlotFacilities = new[] { new PlotFacilityRule("hall", "Hall", land, false) };
            return rules;
        }

        [Test]
        public void EraDevelopmentKeepsEarlierSlotsAndUnlocksNewOnesWithoutResettingWorldState()
        {
            var rules = Rules();
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out var profile), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "commons", 0, false, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "new-field", 0, false, out _), Is.False);
            var state = VillageState.Restore(profile.character, rules);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, 25), Is.True);
            var checkpoint = state.Export();
            checkpoint.playerX = 5;
            checkpoint.playerZ = 6;
            checkpoint.cropStates = new[] { new CropStateSave { id = "crop", remaining = 0 } };
            checkpoint.cropStates = new[] { new CropStateSave { id = "field/1", remaining = 0 } };
            checkpoint.collectedPickupIds = new[] { "found-item" };
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            var previousEraCheckpoint = state.Export();
            campaign.World.expansionReady = true;
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 1, out _), Is.True);
            Assert.That(campaign.Tick(1440), Is.True);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            var updated = campaign.Profile("a").character;
            Assert.That(updated.mapId, Is.EqualTo("coast"));
            Assert.That(updated.cropStates[0].remaining, Is.Zero);
            Assert.That(updated.cropStates[0].id, Is.EqualTo("field/1"));
            Assert.That(updated.collectedPickupIds, Is.EqualTo(new[] { "found-item" }));
            var changed = VillageState.Restore(updated, rules);
            Assert.That(changed.Gold, Is.Zero);
            Assert.That(changed.FacilityAt("commons"), Is.EqualTo("hall"));
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "commons", 0, false, out _), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "new-field", 0, false, out _), Is.True);
            Assert.That(campaign.Checkpoint("a", previousEraCheckpoint), Is.False);
            var restored = new VillageCampaign(rules, sites, 2, 3, campaign.Export());
            Assert.That(restored.World.mapId, Is.EqualTo("coast"));
            Assert.That(restored.World.era, Is.EqualTo(2));
            Assert.That(restored.Connect("a", "Worker", out var resumed), Is.True);
            var resumedState = VillageState.Restore(resumed.character, rules);
            Assert.That(resumedState.FacilityAt("commons"), Is.EqualTo("hall"));
            Assert.That(resumedState.FacilityAt("new-field"), Is.EqualTo("hall"));
            Assert.That(resumedState.Gold, Is.Zero);
        }

        [Test]
        public void RebirthDuringEraDevelopmentKeepsWorldResourcesAndFacilities()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out var profile), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "commons", 0, false, out _), Is.True);
            var checkpoint = VillageState.Restore(profile.character, rules).Export();
            checkpoint.cropStates = new[] { new CropStateSave { id = "field", remaining = 0 } };
            checkpoint.collectedPickupIds = new[] { "taken" };
            checkpoint.animalStates = new[] { new AnimalStateSave { id = "rabbit", health = 0, lootTaken = true } };
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            campaign.World.expansionReady = true;
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(1), Is.True);
            var arrived = campaign.Profile("a").character;
            Assert.That(arrived.life, Is.EqualTo(2));
            Assert.That(arrived.era, Is.EqualTo(2));
            Assert.That(arrived.cropStates[0].remaining, Is.Zero);
            Assert.That(arrived.collectedPickupIds, Is.EqualTo(new[] { "taken" }));
            Assert.That(arrived.animalStates[0].health, Is.Zero);
            Assert.That(VillageState.Restore(arrived, rules).FacilityAt("commons"), Is.EqualTo("hall"));
        }

        [Test]
        public void InitialFacilitiesAreCapturedAndCannotBeReplacedAsEmptyPlots()
        {
            var rules = new VillageRules { MapId = "camp" };
            rules.BuildPlots.Add("shelter", new PlotFootprint(3, 5, PlotGround.Land));
            rules.BuildPlots.Add("kitchen", new PlotFootprint(2, 3, PlotGround.Land));
            rules.PlotFacilities = new[]
            {
                new PlotFacilityRule("tent", "Tent", new PlotFootprint(3, 5, PlotGround.Land), false),
                new PlotFacilityRule("dining", "Dining", new PlotFootprint(2, 3, PlotGround.Land), false)
            };
            rules.InitialPlotFacilities.Add("shelter", "tent");
            rules.InitialPlotFacilities.Add("kitchen", "dining");
            var state = new VillageState(rules);
            Assert.That(state.FacilityAt("shelter"), Is.EqualTo("tent"));
            Assert.That(state.FacilityAt("kitchen"), Is.EqualTo("dining"));
            Assert.That(state.ExportWorld().plotPlacements.Length, Is.EqualTo(2));
            Assert.That(state.TryInstallFacility("shelter", 1), Is.False);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.FacilityAt("shelter"), Is.EqualTo("tent"));
            Assert.That(state.FacilityAt("kitchen"), Is.EqualTo("dining"));
        }

        [Test]
        public void EraChangeClearsLooseGoodsAndInputsEvenForOfflineProfiles()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out var first), Is.True);
            Assert.That(campaign.Connect("b", "Other", out var offline), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "commons", 0, false, out _), Is.True);
            var state = VillageState.Restore(first.character, rules);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            var checkpoint = state.Export();
            checkpoint.playerX = 2;
            checkpoint.playerZ = 3;
            checkpoint.facilityStocks = Supplies();
            checkpoint.collectedPickupIds = new[] { "collected" };
            checkpoint.drops = new[]
            {
                new GroundDropSave { id = "authored", itemId = ItemIds.Branch, quantity = 1 },
                new GroundDropSave { itemId = ItemIds.Branch, quantity = 9 }
            };
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            int entry = state.Inventory.Entries[0].Id;
            Assert.That(campaign.TryPlaceGroundDrop("a", entry,
                new GroundDropSave { itemId = ItemIds.Branch, quantity = 5, x = 2, z = 3 },
                100, out _, out _), Is.True);
            offline.character.facilityStocks = Supplies();
            campaign.Disconnect("b");
            Assert.That(campaign.SharedGroundDrops, Is.Not.Empty);
            campaign.World.expansionReady = true;
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(1), Is.True);
            Assert.That(campaign.SharedGroundDrops, Is.Empty);
            Assert.That(first.character.facilityStocks, Is.Empty);
            Assert.That(offline.character.facilityStocks, Is.Empty);
            Assert.That(first.character.drops.Length, Is.EqualTo(1));
            Assert.That(first.character.drops[0].id, Is.EqualTo("authored"));
            Assert.That(first.character.collectedPickupIds, Is.EqualTo(new[] { "collected" }));
            Assert.That(VillageState.Restore(first.character, rules).FacilityAt("commons"), Is.EqualTo("hall"));

            static FacilityStockSave[] Supplies() => new[] { new FacilityStockSave
            {
                id = "station",
                items = new[] { new FacilityStockItemSave { itemId = ItemIds.Branch, quantity = 8 } }
            } };
        }

        [Test]
        public void SoloRebirthClearsSharedDropsAndFacilityInputsWithoutChangingEraOrPlots()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out var profile), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "commons", 0, false, out _), Is.True);
            var state = VillageState.Restore(profile.character, rules);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 3), Is.True);
            var checkpoint = state.Export();
            checkpoint.playerX = 2;
            checkpoint.playerZ = 3;
            checkpoint.facilityStocks = new[] { new FacilityStockSave { id = "stock",
                items = new[] { new FacilityStockItemSave { itemId = ItemIds.Branch, quantity = 4 } } } };
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            Assert.That(campaign.TryPlaceGroundDrop("a", state.Inventory.Entries[0].Id,
                new GroundDropSave { itemId = ItemIds.Branch, quantity = 3, x = 2, z = 3 }, 100, out _, out _), Is.True);
            var newLife = VillageState.Restore(profile.character, rules);
            newLife.RebirthPersonalLife();
            var save = newLife.Export();
            save.facilityStocks = checkpoint.facilityStocks;
            campaign.StoreSolo("a", newLife.ExportWorld(), save);
            Assert.That(campaign.SharedGroundDrops, Is.Empty);
            Assert.That(profile.character.facilityStocks, Is.Empty);
            Assert.That(profile.character.era, Is.EqualTo(1));
            Assert.That(profile.character.life, Is.EqualTo(2));
            Assert.That(VillageState.Restore(profile.character, rules).FacilityAt("commons"), Is.EqualTo("hall"));
        }

        [Test]
        public void OnlinePersonalRebirthLeavesTheCurrentErasWorldInputsAndDropsIntact()
        {
            var rules = Rules();
            rules.RebirthDays = 1;
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out var profile), Is.True);
            var state = VillageState.Restore(profile.character, rules);
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 3), Is.True);
            var checkpoint = state.Export();
            checkpoint.playerX = 2;
            checkpoint.playerZ = 3;
            checkpoint.facilityStocks = new[] { new FacilityStockSave { id = "stock",
                items = new[] { new FacilityStockItemSave { itemId = ItemIds.Branch, quantity = 4 } } } };
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            Assert.That(campaign.TryPlaceGroundDrop("a", state.Inventory.Entries[0].Id,
                new GroundDropSave { itemId = ItemIds.Branch, quantity = 3, x = 2, z = 3 }, 100, out _, out _), Is.True);
            campaign.World.day += 2;
            Assert.That(campaign.Perform("a", CampaignAction.Rebirth, null, 1, false, out _), Is.True);
            Assert.That(campaign.SharedGroundDrops, Is.Not.Empty);
            Assert.That(profile.character.facilityStocks[0].items[0].quantity, Is.EqualTo(4));
            Assert.That(profile.character.era, Is.EqualTo(1));
            Assert.That(profile.character.life, Is.EqualTo(2));
        }

        [Test]
        public void MapIdentityStillPreventsRestoringTheWrongWorld()
        {
            var save = new VillageState(Rules()).Export();
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save, new VillageRules { MapId = "mountains" }));
        }
    }
}
