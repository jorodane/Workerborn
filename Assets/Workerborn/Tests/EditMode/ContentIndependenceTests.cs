using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class ContentIndependenceTests
    {
        [Test]
        public void EmptyWorldSupportsNewCharactersAndReconnectingWithoutContent()
        {
            var rules = new VillageRules();
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 2f, 3f);
            Assert.That(campaign.Connect("empty-world-player", "새 일꾼", out var profile), Is.True);
            var state = VillageState.RestorePlayer(profile.character, rules, out _);
            Assert.That(state.AwaitingIncarnation, Is.False);
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            Assert.That(state.Rules.Jobs, Is.Empty);
            Assert.That(state.Rules.PlotFacilities, Is.Empty);
            Assert.That(state.TryAcceptJob(), Is.False);
            Assert.That(state.TryClaimIntroQuest(), Is.False);
            Assert.That(state.ExpansionQuestActive, Is.False);
            var quests = new List<QuestProgress>();
            QuestProgress.Read(state, profile.id, "의뢰인", "시대 전환 장소", quests);
            Assert.That(quests, Is.Empty);

            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(state.TryEquip(state.Inventory.Entries[0].Id), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, 25), Is.True);
            var saved = state.Export();
            saved.playerX = -4f;
            saved.playerZ = 7f;
            Assert.That(campaign.Checkpoint("empty-world-player", saved), Is.True);
            string id = profile.id;
            campaign.Disconnect("empty-world-player");
            campaign = new VillageCampaign(new VillageRules { GuidedIncarnation = false }, sites, 2f, 3f, campaign.Export());
            Assert.That(campaign.Connect("empty-world-player", "새 일꾼", out profile), Is.True);
            Assert.That(profile.id, Is.EqualTo(id));
            Assert.That(profile.character.playerX, Is.EqualTo(-4f));
            Assert.That(profile.character.playerZ, Is.EqualTo(7f));
            var resumed = VillageState.RestorePlayer(profile.character, rules, out _);
            Assert.That(resumed.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Axe));
            Assert.That(resumed.Gold, Is.EqualTo(25));
            Assert.That(resumed.Job, Is.EqualTo(JobStatus.None));
            QuestProgress.Read(resumed, id, "의뢰인", "시대 전환 장소", quests);
            Assert.That(quests, Is.Empty);
        }

        [Test]
        public void AuthoredJobsAndFacilitiesKeepIndependentIdsOnSaveAndReload()
        {
            var rules = new VillageRules { GuidedIncarnation = false, InitialMinute = 480 };
            var first = new PartTimeJobRule
            {
                Id = "branch_bundle", Title = "나뭇가지 묶음", ItemId = ItemIds.Branch,
                Start = 420, End = 900, Tiers = new[] { new JobTier(0, 3, 20, 4), new JobTier(1, 6, 40, 8) }
            };
            var second = new PartTimeJobRule
            {
                Id = "breakfast_delivery", Title = "아침 식재료", ItemId = ItemIds.Egg,
                Start = 480, End = 1020, Tiers = new[] { new JobTier(0, 2, 15, 3) }
            };
            rules.RegisterJob(first);
            rules.RegisterJob(second);
            var footprint = new PlotFootprint(1, 1, PlotGround.Land);
            rules.BuildPlots.Add("hill_plot", footprint);
            rules.PlotFacilities = new[] { new PlotFacilityRule("hill_workshop", "언덕 작업소", footprint, false) };
            var state = VillageState.CreatePlayer(rules, default);

            Assert.That(state.TryAcceptJob(first.Id), Is.True);
            Assert.That(state.TryAcceptJob(second.Id), Is.False);
            Assert.That(state.Inventory.TryAdd(first.ItemId, 3), Is.True);
            Assert.That(state.TryDeliverJob(second.Id), Is.False);
            Assert.That(state.TryDeliverJob(first.Id), Is.True);
            Assert.That(state.Gold, Is.EqualTo(20));
            Assert.That(state.TryAcceptJob(first.Id), Is.False);
            Assert.That(state.OfferedQuantity(first), Is.EqualTo(6));
            Assert.That(state.OfferedQuantity(second), Is.EqualTo(2));

            Assert.That(state.TryAcceptJob(second.Id), Is.True);
            Assert.That(state.TryInstallFacility("hill_plot", 0), Is.True);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.JobRecord(first.Id).status, Is.EqualTo(JobStatus.Completed));
            Assert.That(state.JobRecord(first.Id).completions, Is.EqualTo(1));
            Assert.That(state.CurrentJobRule.Id, Is.EqualTo(second.Id));
            Assert.That(state.JobRequirement, Is.EqualTo(2));
            Assert.That(state.FacilityAt("hill_plot"), Is.EqualTo("hill_workshop"));
            Assert.That(state.IntroAccepted, Is.False);

            Assert.That(state.Inventory.TryAdd(second.ItemId, 2), Is.True);
            Assert.That(state.TryDeliverJob(second.Id), Is.True);
            Assert.That(state.Gold, Is.EqualTo(35));
            Assert.That(state.JobRecord(second.Id).completions, Is.EqualTo(1));
            Assert.That(state.TryAcceptJob(first.Id), Is.False);
        }

        [Test]
        public void LegacyContractsAreOnlyRestoredForTheConfiguredLegacyJob()
        {
            var oldRules = PrototypeTestContent.Rules();
            var state = new VillageState(oldRules);
            Assert.That(state.TryAcceptJob(), Is.True);
            var previous = state.Export();
            previous.schema = 23;
            previous.jobs = null;
            previous.selectedJobId = null;
            var restored = VillageState.Restore(previous, oldRules);
            Assert.That(restored.Job, Is.EqualTo(JobStatus.Active));
            Assert.That(restored.JobRecord(oldRules.JobId).quantity, Is.EqualTo(6));

            var unrelated = new VillageRules();
            unrelated.RegisterJob(new PartTimeJobRule
            {
                Id = "new_delivery", Title = "새 납품", ItemId = ItemIds.Egg,
                Tiers = new[] { new JobTier(0, 2, 10, 1) }
            });
            restored = VillageState.Restore(previous, unrelated);
            Assert.That(restored.Job, Is.EqualTo(JobStatus.None));
            Assert.That(restored.JobRecord("new_delivery"), Is.Null);
            Assert.That(restored.TryAcceptJob("new_delivery"), Is.True);
            Assert.That(restored.JobRequirement, Is.EqualTo(2));
        }
    }
}
