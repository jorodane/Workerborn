using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class MapLayoutTests
    {
        [Test]
        public void LatestRegisteredLayoutRemainsInUseUntilTheNextOne()
        {
            var first = new MapEraScene { firstEra = 1, scenePath = "First.unity" };
            var third = new MapEraScene { firstEra = 3, scenePath = "Third.unity" };
            var seventh = new MapEraScene { firstEra = 7, scenePath = "Seventh.unity" };
            var layouts = new[] { third, seventh, first };
            Assert.That(MapEraScene.IsValid(layouts), Is.True);
            Assert.That(MapEraScene.Select(layouts, 0), Is.Null);
            Assert.That(MapEraScene.Select(layouts, 1), Is.SameAs(first));
            Assert.That(MapEraScene.Select(layouts, 2), Is.SameAs(first));
            Assert.That(MapEraScene.Select(layouts, 3), Is.SameAs(third));
            Assert.That(MapEraScene.Select(layouts, 6), Is.SameAs(third));
            Assert.That(MapEraScene.Select(layouts, 8), Is.SameAs(seventh));
            Assert.That(MapEraScene.Select(new[] { third }, 1), Is.Null);
            Assert.That(MapEraScene.IsValid(new[] { first, new MapEraScene { firstEra = 1, scenePath = "Other.unity" } }), Is.False);
            Assert.That(MapEraScene.IsValid(new[] { first, new MapEraScene { firstEra = 2, scenePath = first.scenePath } }), Is.False);
        }

        private static VillageRules Rules(int layoutEra)
        {
            var rules = new VillageRules
            {
                MapId = "coast", LayoutEra = layoutEra, GuidedIncarnation = false,
                ExpansionTitle = "Expand", DonationItemId = ItemIds.Branch, MinutesPerSecond = 1f
            };
            var land = new PlotFootprint(2, 2, PlotGround.Land);
            var water = new PlotFootprint(2, 2, PlotGround.Fishing);
            rules.BuildPlots.Add("commons", land);
            rules.BuildPlots.Add("shore", layoutEra == 1 ? land : water);
            if (layoutEra == 1)
                rules.BuildPlots.Add("old-field", land);
            else
                rules.BuildPlots.Add("new-field", land);
            rules.PlotFacilities = new[]
            {
                new PlotFacilityRule("hall", "Hall", land, false),
                new PlotFacilityRule("pier", "Pier", water, false)
            };
            return rules;
        }

        [Test]
        public void ChangingEraLayoutPreservesCharactersAndOnlyCompatibleFacilities()
        {
            var first = Rules(1);
            var second = Rules(2);
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(first, sites, 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out var profile), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "commons", 0, false, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "shore", 0, false, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "old-field", 0, false, out _), Is.True);
            var state = VillageState.Restore(profile.character, first);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, 25), Is.True);
            var checkpoint = state.Export();
            checkpoint.playerX = 5;
            checkpoint.playerZ = 6;
            checkpoint.cropRemaining = new[] { 0 };
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);

            campaign.World.expansionReady = true;
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 1, out _), Is.True);
            Assert.That(campaign.Tick(1440), Is.True);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            Assert.That(campaign.Profile("a").character.layoutEra, Is.EqualTo(1));
            campaign.PrepareLayoutChange();
            campaign.RebindLayout(second, sites, 12, 14);
            campaign.RefreshLayoutAvatars();
            var updated = campaign.Profile("a").character;
            Assert.That(updated.mapId, Is.EqualTo("coast"));
            Assert.That(updated.layoutEra, Is.EqualTo(2));
            Assert.That(updated.playerX, Is.EqualTo(12));
            Assert.That(updated.playerZ, Is.EqualTo(14));
            Assert.That(updated.cropRemaining, Is.Empty);
            var changed = VillageState.Restore(updated, second);
            Assert.That(changed.Gold, Is.EqualTo(25));
            Assert.That(changed.FacilityAt("commons"), Is.EqualTo("hall"));
            Assert.That(changed.FacilityAt("shore"), Is.Null);
            Assert.That(changed.FacilityAt("old-field"), Is.Null);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "old-field", 0, false, out _), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "shore", 1, false, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.BuildFacility, "new-field", 0, false, out _), Is.True);

            campaign.Move("a", new SessionAvatar { mapId = "coast", era = 2, layoutEra = 1, x = 99, z = 99 });
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(12));
            // A delayed checkpoint from the previous layout cannot undo the new spawn.
            var stale = VillageState.Restore(updated, second).Export();
            stale.layoutEra = 1;
            stale.playerX = 99;
            Assert.That(campaign.Checkpoint("a", stale), Is.False);
            campaign.Move("a", new SessionAvatar { mapId = "coast", era = 2, layoutEra = 2, x = 15, z = 16 });
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(15));

            var restored = new VillageCampaign(second, sites, 12, 14, campaign.Export());
            Assert.That(restored.World.mapId, Is.EqualTo("coast"));
            Assert.That(restored.World.era, Is.EqualTo(2));
            Assert.That(restored.Connect("a", "Worker", out var resumed), Is.True);
            Assert.That(resumed.character.layoutEra, Is.EqualTo(2));
            Assert.That(resumed.character.playerX, Is.EqualTo(12));
            Assert.That(VillageState.Restore(resumed.character, second).FacilityAt("shore"), Is.EqualTo("pier"));
        }

        [Test]
        public void LegacySaveCanResumeFirstLayoutButDifferentMapsCannotBeConfused()
        {
            var legacy = new VillageState().Export();
            Assert.That(legacy.MatchesLayout(Rules(1)), Is.True);
            Assert.That(legacy.MatchesLayout(Rules(2)), Is.False);
            var save = new VillageState(Rules(1)).Export();
            var differentMap = new VillageRules { MapId = "mountains", LayoutEra = 1 };
            Assert.That(save.MatchesLayout(differentMap), Is.False);
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save, differentMap));
        }

        [Test]
        public void RebirthUsesTheNewLayoutsAvailableIncarnationFlow()
        {
            var first = Rules(1);
            first.GuidedIncarnation = true;
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(first, sites, 2, 3);
            Assert.That(campaign.Connect("a", "Worker", out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _), Is.True);
            campaign.World.expansionReady = true;
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(1), Is.True);
            Assert.That(campaign.Profile("a").character.awaitingIncarnation, Is.True);

            var second = Rules(2);
            campaign.PrepareLayoutChange();
            campaign.RebindLayout(second, sites, 12, 14);
            campaign.RefreshLayoutAvatars();
            var arrived = campaign.Profile("a").character;
            Assert.That(arrived.life, Is.EqualTo(2));
            Assert.That(arrived.awaitingIncarnation, Is.False);
            Assert.That(arrived.layoutEra, Is.EqualTo(2));
            Assert.That(arrived.playerX, Is.EqualTo(12));
            var state = VillageState.Restore(arrived, second);
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            Assert.That(campaign.Checkpoint("a", state.Export()), Is.True);
        }
    }
}
