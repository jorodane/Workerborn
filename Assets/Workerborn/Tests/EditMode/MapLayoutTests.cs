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
            checkpoint.cropRemaining = new[] { 0 };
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
            Assert.That(updated.cropRemaining, Is.EqualTo(new[] { 0 }));
            Assert.That(updated.cropStates[0].id, Is.EqualTo("field/1"));
            Assert.That(updated.collectedPickupIds, Is.EqualTo(new[] { "found-item" }));
            var changed = VillageState.Restore(updated, rules);
            Assert.That(changed.Gold, Is.EqualTo(25));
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
        public void MapIdentityStillPreventsRestoringTheWrongWorld()
        {
            var save = new VillageState(Rules()).Export();
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save, new VillageRules { MapId = "mountains" }));
        }
    }
}
