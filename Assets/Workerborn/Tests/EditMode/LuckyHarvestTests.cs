using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class LuckyHarvestTests
    {
        private static LuckyHarvestTarget<string> Target(string id, float x, int remaining,
            double stamina = 3d, int wear = 1) => new LuckyHarvestTarget<string>
        {
            Target = id, Id = id, X = x, Available = remaining,
            Cost = new HarvestWorkCost(stamina, wear > 0 ? ItemIds.Hoe : null, wear),
            Item = ItemIds.Potato, Yield = 2
        };

        [Test]
        public void PlannerSpendsCurrentStockFirstThenChoosesNearestWithinOriginalRadius()
        {
            var first = Target("first", 0, 2);
            var near = Target("near", 2, 1);
            var next = Target("next", 4, 2);
            var opposite = Target("opposite", -3, 2);
            var outside = Target("outside", 6, 20);
            var depleted = Target("depleted", 1, 0);
            // The world excludes sites owned by a different worker before planning.
            var plan = LuckyHarvestPlanner.Plan(first, new[] { outside, depleted, opposite, next, near },
                20, 5f, new HarvestWorkBudget(100, ItemIds.Hoe, 20));
            Assert.That(plan.Select(step => step.Id),
                Is.EqualTo(new[] { "first", "first", "near", "next", "next", "opposite", "opposite" }));
        }

        [Test]
        public void BothBudgetsLimitTheNumberOfRealChargesAndExactCostIsAllowed()
        {
            var first = Target("first", 0, 12);
            var budget = new HarvestWorkBudget(10, ItemIds.Hoe, 2);
            Assert.That(LuckyHarvestPlanner.Plan(first, Array.Empty<LuckyHarvestTarget<string>>(), 20, 5, budget),
                Has.Count.EqualTo(2));
            Assert.That(budget.UsedStamina, Is.EqualTo(6d));
            Assert.That(budget.UsedWear, Is.EqualTo(2));
            Assert.That(LuckyHarvestPlanner.Plan(first, Array.Empty<LuckyHarvestTarget<string>>(), 20, 5,
                new HarvestWorkBudget(9, ItemIds.Hoe, 10)), Has.Count.EqualTo(3));
            Assert.That(LuckyHarvestPlanner.Plan(first, Array.Empty<LuckyHarvestTarget<string>>(), 20, 5,
                new HarvestWorkBudget(2.99, ItemIds.Hoe, 1)), Is.Empty);
            Assert.That(LuckyHarvestPlanner.Plan(first, Array.Empty<LuckyHarvestTarget<string>>(), 20, 5,
                new HarvestWorkBudget(100, ItemIds.Hoe, 0)), Is.Empty);
        }

        [Test]
        public void CostsAndItemsAreSettledTogetherAndOnlyOnce()
        {
            var state = new VillageState();
            Assert.That(state.Inventory.TryAdd(ItemIds.Hoe, 1, new EquipmentCondition(3, 24)), Is.True);
            Assert.That(state.TryEquip(state.Inventory.Entries.Single().Id), Is.True);
            state.SpendWorkStamina(state.Stamina - 9d);
            var cost = new HarvestWorkCost(9d, ItemIds.Hoe, 3);
            Assert.That(state.TryHoldWorkBudget(cost), Is.True);
            Assert.That(state.TryUnequip(EquipmentSlot.MainHand), Is.False);
            state.RecoverStamina(10f, false);
            Assert.That(state.Stamina, Is.EqualTo(9d));
            Assert.That(state.EquippedCondition(EquipmentSlot.MainHand).durability, Is.EqualTo(3));
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.Zero);

            var yields = new Dictionary<string, int> { [ItemIds.Potato] = 6, [ItemIds.Egg] = 2 };
            state.SettleLuckyHarvest(cost, yields, 3, 1000);
            Assert.That(state.Stamina, Is.Zero);
            Assert.That(state.EquippedCondition(EquipmentSlot.MainHand).durability, Is.Zero);
            Assert.That(state.EquippedCondition(EquipmentSlot.MainHand).contamination, Is.EqualTo(24));
            Assert.That(state.HasTool(ItemIds.Hoe), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(6));
            Assert.That(state.Inventory.Count(ItemIds.Egg), Is.EqualTo(2));
            Assert.That(state.LifetimeHarvests, Is.EqualTo(3));
            state.SettleLuckyHarvest(cost, yields, 3, 1000);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(6));
            Assert.That(state.LifetimeHarvests, Is.EqualTo(3));
        }

        [Test]
        public void GuaranteedOverflowSurvivesSavingWithoutAutomaticPickupSkill()
        {
            var state = new VillageState();
            int goldStack = ItemCatalog.Get(ItemIds.Gold).MaxStack;
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, state.Inventory.Columns * state.Inventory.Rows * goldStack), Is.True);
            var cost = new HarvestWorkCost(3d);
            Assert.That(state.TryHoldWorkBudget(cost), Is.True);
            const long now = 10_000;
            state.SettleLuckyHarvest(cost, new Dictionary<string, int> { [ItemIds.Potato] = 12 }, 1, now);
            Assert.That(state.IsSkillLearned(SkillId.HarvestAcquisition), Is.False);
            Assert.That(state.Export().pendingHarvests.Single().guaranteed, Is.True);
            state = VillageState.Restore(state.Export());
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(state.Inventory.TryRemove(ItemIds.Gold, goldStack), Is.True);
            state.CollectReadyHarvests(now);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(12));
            Assert.That(state.Export().pendingHarvests, Is.Empty);
        }

        [Test]
        public void RetiredLuckSkillRefundsApOnceWithoutRenumberingOtherSkills()
        {
            var state = new VillageState();
            state.LearnSkill(SkillId.Harvesting, 11);
            state.LearnSkill(SkillId.SoulGrowth, 3);
            var old = state.Export();
            old.schema = VillageState.LuckyChainSaveSchema - 1;
            old.ap = 5;
            old.skillRanks = old.skillRanks.Concat(new[]
                { new SkillRankSave { skill = SkillId.LegacyLuckyBonus, rank = 12, learned = true } }).ToArray();
            state = VillageState.Restore(old);
            Assert.That(state.AP, Is.EqualTo(19)); // 10 * 1 AP + 2 * 2 AP returned.
            Assert.That(state.RankOf(SkillId.Harvesting), Is.EqualTo(11));
            Assert.That(state.RankOf(SkillId.SoulGrowth), Is.EqualTo(3));
            Assert.That(state.IsSkillLearned(SkillId.LegacyLuckyBonus), Is.False);
            Assert.That(state.Export().skillRanks.Any(entry => entry.skill == SkillId.LegacyLuckyBonus), Is.False);
            Assert.That(VillageState.Restore(state.Export()).AP, Is.EqualTo(19));
            Assert.That(state.LuckyChainActions(SkillId.Harvesting), Is.EqualTo(3));
            Assert.That(state.LuckyChainChance(SkillId.Harvesting), Is.EqualTo(.025f).Within(.00001f));
        }

        [Test]
        public void CampaignSharesDepletionAndPersistsTheFinalInventoryWithIt()
        {
            var rules = new VillageRules();
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("alice", "Alice", out var alice), Is.True);
            Assert.That(campaign.Connect("bob", "Bob", out var bob), Is.True);
            string token = Guid.NewGuid().ToString("N");
            string otherToken = Guid.NewGuid().ToString("N");
            int era = campaign.World.era, day = campaign.World.day;
            var claim = new HarvestClaim { id = "shared-plant", capacity = 4, remaining = 4, quantity = 3 };
            campaign.SeedHarvestSite(claim.id, 4, 4);
            Assert.That(campaign.ClaimHarvest(alice.identity, token, new[] { claim }, era, day).Single().reserved, Is.EqualTo(3));
            Assert.That(campaign.ClaimHarvest(bob.identity, otherToken, new[] { claim }, era, day), Is.Empty);

            // Model the completed rapid actions as one final character save.
            var worker = VillageState.Restore(alice.character, rules);
            Assert.That(worker.TryHoldWorkBudget(new HarvestWorkCost(9d)), Is.True);
            worker.SettleLuckyHarvest(new HarvestWorkCost(9d),
                new Dictionary<string, int> { [ItemIds.Potato] = 6 }, 3, 1000);
            var settled = worker.Export();
            Assert.That(campaign.FinishHarvest(alice.identity, token, new[] { claim }, era, day, settled), Is.True);
            Assert.That(campaign.HarvestSites().Single().remaining, Is.EqualTo(1));
            var stored = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(stored.Connect("alice", "Alice", out var loaded), Is.True);
            Assert.That(VillageState.Restore(loaded.character, rules).Inventory.Count(ItemIds.Potato), Is.EqualTo(6));
            Assert.That(stored.ClaimHarvest(loaded.identity, otherToken, new[] { claim }, era, day).Single().reserved, Is.EqualTo(1));
        }

        [Test]
        public void SharedLeasePreventsAnotherWorkerFromSpendingTheSameStock()
        {
            var ledger = new HarvestSiteLedger();
            ledger.ResetFor(1, 5);
            string alice = Guid.NewGuid().ToString("N"), bob = Guid.NewGuid().ToString("N");
            HarvestClaim Claim(int quantity, int remaining = 4) => new HarvestClaim
                { id = "crop", capacity = 4, remaining = remaining, quantity = quantity };
            Assert.That(ledger.Acquire("alice", alice, new[] { Claim(1) }).Single().reserved, Is.EqualTo(1));
            Assert.That(ledger.Acquire("bob", bob, new[] { Claim(4) }), Is.Empty);
            Assert.That(ledger.Acquire("alice", alice, new[] { Claim(3) }).Single().reserved, Is.EqualTo(3));
            Assert.That(ledger.Acquire("alice", alice, new[] { Claim(3) }).Single().reserved, Is.EqualTo(3));
            Assert.That(ledger.Finish("bob", alice, new[] { Claim(1) }), Is.False);
            Assert.That(ledger.Finish("alice", alice, new[] { Claim(4) }), Is.False);
            Assert.That(ledger.Finish("alice", alice, new[] { Claim(2) }), Is.True);
            Assert.That(ledger.Finish("alice", alice, new[] { Claim(2) }), Is.False);
            Assert.That(ledger.Acquire("bob", bob, new[] { Claim(4) }).Single().reserved, Is.EqualTo(2));
            // Cancel/disconnect leaves unperformed work available, and
            // persistence keeps only shared depletion, not stale locks.
            ledger.Release("bob");
            var restored = new HarvestSiteLedger();
            restored.Restore(1, 5, ledger.Save());
            Assert.That(restored.Acquire("bob", bob, new[] { Claim(4) }).Single().remaining, Is.EqualTo(2));
            Assert.That(restored.Finish("bob", bob, new[] { Claim(2) }), Is.True);
            Assert.That(restored.Acquire("alice", alice, new[] { Claim(1) }), Is.Empty);
            restored.ResetFor(1, 6);
            Assert.That(restored.Acquire("alice", alice, new[] { Claim(4) }).Single().reserved, Is.EqualTo(4));
        }
    }
}
