using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class VillageStateTests
    {
        [TestCase(13f, 1f, 1.54f)]
        [TestCase(8f, 1.1f, 1.72f)]
        public void AppearanceOrbitPreservesTheStraightZoomTrackAtEveryDistance(float bodyPitch, float height, float eyes)
        {
            const float radians = MathF.PI / 180f;
            var body = OrbitZoom.AppearanceDistance;
            var face = OrbitZoom.FaceDistance;
            for (int step = 0; step <= 100; ++step)
            {
                float t = step / 100f;
                var orbit = OrbitZoom.AppearanceOrbit(body + (face - body) * t, height, eyes, bodyPitch, 1f);
                float angle = (bodyPitch + (1f - bodyPitch) * t) * radians;
                float expectedY = (height + body * MathF.Sin(bodyPitch * radians)) * (1f - t) +
                    (eyes + face * MathF.Sin(radians)) * t;
                float expectedDepth = body * MathF.Cos(bodyPitch * radians) * (1f - t) + face * MathF.Cos(radians) * t;
                Assert.That(orbit.Height + orbit.Radius * MathF.Sin(angle), Is.EqualTo(expectedY).Within(.00001f));
                Assert.That(orbit.Radius * MathF.Cos(angle), Is.EqualTo(expectedDepth).Within(.00001f));
            }
        }

        [Test]
        public void AppearanceWheelApproachesTheFaceWithoutPassingTheTabFraming()
        {
            float distance = OrbitZoom.AppearanceDistance;
            Assert.That(OrbitZoom.HeadBlend(distance), Is.Zero);
            for (int i = 0; i < 24; i++)
            {
                float next = OrbitZoom.Apply(distance, i % 2 == 0 ? 120f : 1f, OrbitZoom.FaceDistance, 22f);
                Assert.That(OrbitZoom.HeadBlend(next), Is.GreaterThanOrEqualTo(OrbitZoom.HeadBlend(distance)));
                Assert.That(next, Is.GreaterThanOrEqualTo(OrbitZoom.FaceDistance));
                distance = next;
            }
            Assert.That(distance, Is.EqualTo(OrbitZoom.FaceDistance));
            Assert.That(OrbitZoom.HeadBlend(distance), Is.EqualTo(1f));
            for (int step = 0; step <= 100; step++)
            {
                float progress = step / 100f;
                float sample = OrbitZoom.AppearanceDistance + (OrbitZoom.FaceDistance - OrbitZoom.AppearanceDistance) * progress;
                Assert.That(OrbitZoom.HeadBlend(sample), Is.EqualTo(progress).Within(.00001f));
            }
            Assert.That(OrbitZoom.HeadBlend(22f), Is.Zero);
        }

        [Test]
        public void CampaignAcceptsRoundedNutritionAtAFractionalMinuteWithoutResettingTheProfile()
        {
            var rules = new VillageRules { MapId = "refugee_camp" };
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("local", "A", out _), Is.True);
            var record = campaign.Export();
            record.world.day = 8;
            record.world.minute = 783.1234f;
            var saved = record.profiles[0].character;
            saved.lifeStartedAt = saved.nutritionAt = record.world.Clock + .000061d;
            saved.nourishment = (float)VillageState.FedNourishment;
            saved.fullness = 27;
            var loaded = new VillageCampaign(rules, sites, 0, 0, record);
            var state = VillageState.Restore(loaded.Profile("local").character, rules);
            var next = state.Export();
            Assert.That(next.nutritionAt, Is.EqualTo(loaded.World.Clock));
            Assert.That(next.lifeStartedAt, Is.EqualTo(loaded.World.Clock));
            Assert.That(next.nourishment, Is.EqualTo(VillageState.FedNourishment));
            Assert.That(next.fullness, Is.EqualTo(27));
            next.nutritionAt += 1;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(next, rules));
            next.nutritionAt = double.NaN;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(next, rules));
            next.nutritionAt = loaded.World.Clock;
            next.nourishment = 2;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(next, rules));
        }

        [Test]
        public void HarvestDeliveryFailureLeavesStaminaAndProgressIntact()
        {
            var state = new VillageState();
            Assert.That(state.LearnSkill(SkillId.SoulGrowth), Is.True);
            int energy = state.Energy;
            int requested = 0;
            Assert.That(state.TryGather(SkillId.Harvesting, ItemIds.Potato, 1, 5, WorkOutcome.Success,
                quantity => { requested = quantity; return false; }, out int harvested, out int experience), Is.False);
            Assert.That(requested, Is.EqualTo(1));
            Assert.That(harvested, Is.Zero);
            Assert.That(experience, Is.Zero);
            Assert.That(state.Energy, Is.EqualTo(energy));
            Assert.That(state.LifetimeHarvests, Is.Zero);
            Assert.That(state.Experience, Is.Zero);
        }

        [Test]
        public void VillageAndResidentRecordsUseTheSameCharacterProgressAndEquipmentRules()
        {
            var resident = new VillageState();
            Assert.That(resident.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(resident.TryEquip(resident.Inventory.Entries.Single().Id), Is.True);
            Assert.That(resident.TryGather(ItemIds.Potato, 1, 5, WorkOutcome.Success, out int quantity), Is.True);
            Assert.That(resident.Inventory.TryAdd(ItemIds.Potato, quantity), Is.True);

            var world = new VillageState().Export();
            var saved = resident.Export<CharacterSave>();
            saved.characterId = "farmer";
            saved.playerX = -5f;
            saved.harvestTargetId = "farm-01";
            saved.harvestProgress = .6f;
            world.characters = new[] { saved };

            var restored = VillageState.Restore(world.characters.Single());
            Assert.That(restored.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Axe));
            Assert.That(restored.Inventory.Count(ItemIds.Potato), Is.EqualTo(quantity));
            Assert.That(restored.Energy, Is.EqualTo(resident.Energy));
            Assert.That(restored.LifetimeHarvests, Is.EqualTo(1));
            Assert.That(VillageState.Restore(world).LifetimeHarvests, Is.Zero);

            var resumed = restored.Export<VillageSave>();
            resumed.CopyPoseAndAction(saved);
            Assert.That(resumed.characterId, Is.EqualTo("farmer"));
            Assert.That(resumed.playerX, Is.EqualTo(-5f));
            Assert.That(resumed.harvestTargetId, Is.EqualTo("farm-01"));
            Assert.That(resumed.harvestProgress, Is.EqualTo(.6f));
        }

        [Test]
        public void ItemShortcutsKeepTheirBindingWhenAStackRunsOutAndIsReplaced()
        {
            var state = new VillageState();
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.HealthPotion, 1), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, 1), Is.True);
            var axe = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Axe);
            var potion = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.HealthPotion);
            var potato = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Potato);
            int inventoryVersion = state.Inventory.Version;
            Assert.That(state.TryAssignItemShortcut(0, axe.Id), Is.True);
            Assert.That(state.TryAssignItemShortcut(9, potion.Id), Is.True);
            Assert.That(state.TryAssignItemShortcut(9, potato.Id), Is.False);
            Assert.That(state.Inventory.Version, Is.EqualTo(inventoryVersion));
            Assert.That(state.Inventory.Find(potion.Id), Is.SameAs(potion));

            var reloaded = VillageState.Restore(state.Export());
            Assert.That(reloaded.ItemShortcutAt(0), Is.EqualTo(ItemIds.Axe));
            Assert.That(reloaded.ItemShortcutAt(9), Is.EqualTo(ItemIds.HealthPotion));
            reloaded.TakeHit(10);
            Assert.That(reloaded.TryDrinkPotion(reloaded.FindShortcutEntry(9).Id), Is.True);
            Assert.That(reloaded.FindShortcutEntry(9), Is.Null);
            reloaded = VillageState.Restore(reloaded.Export());
            Assert.That(reloaded.ItemShortcutAt(9), Is.EqualTo(ItemIds.HealthPotion));
            Assert.That(reloaded.Inventory.TryAdd(ItemIds.HealthPotion, 1), Is.True);
            Assert.That(reloaded.FindShortcutEntry(9)?.ItemId, Is.EqualTo(ItemIds.HealthPotion));

            Assert.That(reloaded.TryClearItemShortcut(9), Is.True);
            Assert.That(reloaded.ItemShortcutAt(9), Is.Null);
            Assert.That(reloaded.Inventory.Count(ItemIds.HealthPotion), Is.EqualTo(1));
        }

        [Test]
        public void ShiftShortcutsPersistActiveSkillsAndReplaceOnlyTheirOwnBanksBinding()
        {
            var state = new VillageState();
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            int axe = state.Inventory.Entries.Single().Id;
            int shifted = VillageState.ItemShortcutCount + 1;
            Assert.That(state.TryAssignItemShortcut(1, axe), Is.True);
            state = VillageState.Restore(state.Export());
            Assert.That(state.ItemShortcutAt(1), Is.EqualTo(ItemIds.Axe));
            Assert.That(state.SkillShortcutAt(shifted), Is.Null);
            Assert.That(state.TryAssignSkillShortcut(shifted, SkillId.Throwing), Is.False);
            state.LearnSkill(SkillId.Throwing);
            state.LearnSkill(SkillId.RestMaster);
            Assert.That(state.TryAssignSkillShortcut(shifted, SkillId.RestMaster), Is.False);
            Assert.That(state.TryAssignSkillShortcut(shifted, SkillId.Throwing), Is.True);
            state = VillageState.Restore(state.Export());
            Assert.That(state.ItemShortcutAt(1), Is.EqualTo(ItemIds.Axe));
            Assert.That(state.SkillShortcutAt(shifted), Is.EqualTo(SkillId.Throwing));
            Assert.That(state.TryAssignItemShortcut(shifted, state.Inventory.Entries.Single().Id), Is.True);
            Assert.That(state.SkillShortcutAt(shifted), Is.Null);
            Assert.That(state.TryAssignSkillShortcut(shifted, SkillId.Throwing), Is.True);
            Assert.That(state.ItemShortcutAt(shifted), Is.Null);
            Assert.That(state.TryClearItemShortcut(shifted), Is.True);
            Assert.That(state.SkillShortcutAt(shifted), Is.Null);
            Assert.That(state.ItemShortcutAt(1), Is.EqualTo(ItemIds.Axe));
        }

        [Test]
        public void HealthPotionHealsUpToTheLimitAndConsumesOnlyTheSelectedStack()
        {
            var state = new VillageState();
            var potion = ItemCatalog.Get(ItemIds.HealthPotion);
            int quantity = potion.MaxStack + 1;
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, potion.Price * quantity), Is.True);
            Assert.That(state.TryBuy(ItemIds.HealthPotion, quantity), Is.True);
            var second = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.HealthPotion && item.Quantity == 1);
            Assert.That(state.TryDrinkPotion(second.Id), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.HealthPotion), Is.EqualTo(quantity));

            int stamina = state.Energy;
            state.TakeHit(potion.HealthRestore + 8);
            Assert.That(state.TryDrinkPotion(second.Id), Is.True);
            Assert.That(state.Inventory.Find(second.Id), Is.Null);
            var remaining = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.HealthPotion);
            Assert.That(remaining.Quantity, Is.EqualTo(potion.MaxStack));
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 8));

            Assert.That(state.TryDrinkPotion(remaining.Id), Is.True);
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit));
            Assert.That(state.Energy, Is.EqualTo(stamina));
            var restored = VillageState.Restore(state.Export());
            Assert.That(restored.Health, Is.EqualTo(state.HealthLimit));
            Assert.That(restored.Inventory.Count(ItemIds.HealthPotion), Is.EqualTo(potion.MaxStack - 1));
        }

        [Test]
        public void ExpandedWorldCreatesLargerOrdersAsWellAsMorePlants()
        {
            var rules = PrototypeTestContent.Rules();
            var save = new VillageState(rules).Export();
            save.farmLevel = 2;
            var state = VillageState.Restore(save, rules);
            state.TryAcceptJob();
            Assert.That(state.JobRequirement, Is.EqualTo(10));
            Assert.That(state.JobReward, Is.EqualTo(7500));
            Assert.That(state.JobExperience, Is.EqualTo(55));
            Assert.That(VillageState.Restore(state.Export(), state.Rules).JobRequirement, Is.EqualTo(10));
        }

        [Test]
        public void FullInventoryPurchaseDoesNotChargeGold()
        {
            var state = Funded();
            int freeCells = state.Inventory.Columns * state.Inventory.Rows - 1;
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, freeCells * ItemCatalog.Get(ItemIds.Potato).MaxStack), Is.True);
            Assert.That(state.TryBuy(ItemIds.Bread), Is.False);
            Assert.That(state.Gold, Is.EqualTo(50000));
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.Zero);
        }

        [Test]
        public void EquippedBagPersistsAndCanOnlyBeRemovedWhenItsContentsFit()
        {
            var state = Funded();
            Assert.That(state.TryBuy(ItemIds.Bag), Is.True);
            Assert.That(state.Inventory.Rows, Is.EqualTo(6));
            int potatoes = state.Inventory.Columns * VillageState.BaseInventoryRows * ItemCatalog.Get(ItemIds.Potato).MaxStack;
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, potatoes), Is.True);

            state = VillageState.Restore(state.Export());
            Assert.That(state.Equipment[EquipmentSlot.Bag], Is.EqualTo(ItemIds.Bag));
            Assert.That(state.TryUnequip(EquipmentSlot.Bag), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(potatoes));
            Assert.That(state.Inventory.Rows, Is.EqualTo(6));

            Assert.That(state.Inventory.TryRemove(ItemIds.Potato, potatoes), Is.True);
            Assert.That(state.TryUnequip(EquipmentSlot.Bag), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Bag), Is.EqualTo(1));
            Assert.That(state.Inventory.Rows, Is.EqualTo(4));
            Assert.That(state.TryEquip(state.Inventory.Entries[1].Id), Is.True);
            Assert.That(state.Inventory.Rows, Is.EqualTo(6));
        }

        [Test]
        public void InvalidActiveJobTermsAreRejectedOnLoad()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            state.TryAcceptJob();
            var save = state.Export();
            save.jobs.Single().gold = -1;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save, state.Rules));
        }

        private static VillageState Funded()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            foreach (var skill in SkillProgression.All.Where(skill => (int)skill < (int)SkillId.HarvestAcquisition))
                state.LearnSkill(skill, SkillProgression.IsGathering(skill) && skill != SkillId.Fishing ? 2 : 0);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, 50000), Is.True);
            var save = state.Export();
            save.level = 3;
            save.totalLevel = 10;
            save.ap = 20;
            save.career = 4;
            save.jobs = new[] { new PartTimeJobSave { id = state.Rules.JobId, completions = save.career } };
            save.introAccepted = save.introClaimed = true;
            return VillageState.Restore(save, state.Rules);
        }

        [Test]
        public void FirstJobQuestGrantsGrowthBeforeRebirthBecomesAvailable()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            Assert.That(state.LearnSkill(SkillId.SoulGrowth), Is.True);
            state.AcceptIntroQuest();
            Assert.That(state.TryAcceptJob(), Is.True);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(state.TryHarvest(2, false, out int drops), Is.True);
                Assert.That(state.Inventory.TryAdd(ItemIds.Potato, drops), Is.True);
            }
            Assert.That(state.TryDeliverJob(), Is.True);
            Assert.That(state.TryClaimIntroQuest(), Is.True);
            Assert.That(state.Level, Is.EqualTo(3));
            Assert.That(state.CanRebirth, Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(state.Gold, Is.EqualTo(7500));
        }

        [Test]
        public void TimeAdvancesAtTheConfiguredRateAndDialogueCanPauseIt()
        {
            var state = new VillageState(new VillageRules { InitialMinute = 480 });
            state.AdvanceTime(10f);
            Assert.That(state.Minute, Is.EqualTo(500f));
            state.AdvanceTime(10f, true);
            Assert.That(state.Minute, Is.EqualTo(500f));
        }

        [Test]
        public void AnimalDamageUsesHealthAndFollowsTheExistingCollapseFlow()
        {
            var state = new VillageState(new VillageRules { InitialMinute = 480 });
            Assert.That(state.TakeHit(7), Is.EqualTo(7));
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 7));
            Assert.That(state.Energy, Is.EqualTo(state.StaminaLimit));
            Assert.That(state.TakeHit(1000), Is.EqualTo(VillageState.MaxEnergy - 7));
            Assert.That(state.TakeHit(7), Is.Zero);
            Assert.That(state.AdvanceTime(0), Is.True);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Energy, Is.EqualTo(state.Rules.CollapseEnergy));
        }

        [Test]
        public void JobFailsAtDeadlineAndCannotPayAfterClosing()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            state.TryAcceptJob();
            state.Inventory.TryAdd(ItemIds.Potato, 6);
            state.AdvanceTime(300f);
            Assert.That(state.Job, Is.EqualTo(JobStatus.Failed));
            Assert.That(state.TryDeliverJob(), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(6));
            Assert.That(state.Gold, Is.Zero);
            Assert.That(state.Career, Is.Zero);
        }

        [Test]
        public void JobRewardAndIntroQuestCannotBeClaimedTwice()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            Assert.That(state.CanClaimIntroQuest, Is.False);
            state.TryAcceptJob();
            Assert.That(state.CanClaimIntroQuest, Is.False);
            state.Inventory.TryAdd(ItemIds.Potato, 12);
            Assert.That(state.TryDeliverJob(), Is.True);
            Assert.That(state.CanClaimIntroQuest, Is.True);
            Assert.That(state.TryDeliverJob(), Is.False);
            Assert.That(state.TryAcceptJob(), Is.False);
            Assert.That(state.TryClaimIntroQuest(), Is.True);
            Assert.That(state.CanClaimIntroQuest, Is.False);
            Assert.That(state.TryClaimIntroQuest(), Is.False);
            Assert.That(VillageState.Restore(state.Export(), state.Rules).CanClaimIntroQuest, Is.False);
            Assert.That(state.Gold, Is.EqualTo(7500));
            Assert.That(state.Career, Is.EqualTo(1));
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(6));
            Assert.That(state.Experience, Is.Zero);
            Assert.That(state.Level, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ARegularQuestCanHoldTimeWhileOpenWithoutLockingTheWorldAfterClosing(bool pause)
        {
            const string id = "orchard-tour";
            var rules = new VillageRules();
            if (pause)
                rules.ClockPauseConditions.Add(state => state.IsQuestWalkActive(id));
            rules.Walks.Add(id, new QuestWalkRule
            {
                CheckpointCount = 1,
                Phase = (state, progress) => progress.checkpoint == 0 ? QuestWalkPhase.Walking : QuestWalkPhase.Inactive
            });
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0, 0);
            Assert.That(campaign.Connect("owner", "One", out _), Is.True);
            Assert.That(campaign.Connect("guest", "Two", out var traveler), Is.True);
            var state = VillageState.Restore(traveler.character, rules);
            Assert.That(state.TryGetQuestWalk(id, out _), Is.False);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            var progress = state.BeginQuestWalk(id);
            Assert.That(state.ConfirmQuestWalkLine(progress, 1), Is.True);
            Assert.That(campaign.Checkpoint("guest", state.Export()), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.EqualTo(pause));
            state.SuspendQuestWalk(id);
            Assert.That(campaign.Checkpoint("guest", state.Export()), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            campaign.Disconnect("guest");
            Assert.That(campaign.Connect("guest", "Two", out traveler), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            state = VillageState.Restore(traveler.character, rules);
            progress = state.BeginQuestWalk(id);
            Assert.That(progress.nextLine, Is.EqualTo(1));
            Assert.That(campaign.Checkpoint("guest", state.Export()), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.EqualTo(pause));
            Assert.That(state.PassQuestWalkCheckpoint(progress, 1, true, true), Is.True);
            Assert.That(campaign.Checkpoint("guest", state.Export()), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
        }

        [Test]
        public void QuestWalkCheckpointsRequireConfirmedDialogueArrivalAndConditions()
        {
            var state = new VillageState();
            const string questId = "village_walk";
            var start = state.BeginQuestWalk(questId);
            Assert.That(state.PassQuestWalkCheckpoint(start, 2, partyArrived: true, requirementsMet: true), Is.False);
            Assert.That(state.ConfirmQuestWalkLine(start, 1), Is.True);
            Assert.That(state.ConfirmQuestWalkLine(start, 1), Is.False);

            var restored = VillageState.Restore(state.Export());
            Assert.That(restored.TryGetQuestWalk(questId, out var resumed), Is.True);
            Assert.That(resumed.checkpoint, Is.Zero);
            Assert.That(resumed.nextLine, Is.EqualTo(1));
            Assert.That(restored.ConfirmQuestWalkLine(resumed, 2), Is.True);
            Assert.That(restored.TryGetQuestWalk(questId, out var read), Is.True);
            Assert.That(restored.PassQuestWalkCheckpoint(read, 2, partyArrived: false, requirementsMet: true), Is.False);
            Assert.That(restored.PassQuestWalkCheckpoint(read, 2, partyArrived: true, requirementsMet: false), Is.False);
            Assert.That(restored.PassQuestWalkCheckpoint(read, 2, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(restored.PassQuestWalkCheckpoint(read, 2, partyArrived: true, requirementsMet: true), Is.False);
            var next = restored.BeginQuestWalk(questId);
            Assert.That(next.checkpoint, Is.EqualTo(1));
            Assert.That(next.nextLine, Is.Zero);
        }

        [Test]
        public void QuestWalkCanAdvanceWithUnreadLinesWhenItsConditionsAreMet()
        {
            var state = new VillageState();
            var start = state.BeginQuestWalk("timed_walk");
            Assert.That(state.PassQuestWalkCheckpoint(start, 0, partyArrived: false, requirementsMet: true), Is.False);
            Assert.That(state.PassQuestWalkCheckpoint(start, 0, partyArrived: true, requirementsMet: false), Is.False);
            Assert.That(state.PassQuestWalkCheckpoint(start, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(state.TryGetQuestWalk(start.questId, out var next), Is.True);
            Assert.That(next.checkpoint, Is.EqualTo(1));
            Assert.That(next.nextLine, Is.Zero);
        }

        [Test]
        public void QuestProgressKeepsTheDeliveryCountAndCompletesAfterTheFinalAction()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            Assert.That(state.TryAcceptJob(), Is.True);
            string item = state.Rules.JobItemId;
            string name = ItemCatalog.Get(item).Name;
            var progress = new List<QuestProgress>();

            Assert.That(state.Inventory.TryAdd(item, state.JobRequirement - 1), Is.True);
            var delivery = Read(VillageQuestPage.FarmJob);
            Assert.That(delivery.Objectives.Single().Text, Is.EqualTo($"{name} ({state.JobRequirement - 1}/{state.JobRequirement})"));
            Assert.That(delivery.ObjectivesComplete, Is.False);
            Assert.That(delivery.Finish, Is.EqualTo(QuestFinish.None));

            Assert.That(state.Inventory.TryAdd(item, 2), Is.True);
            delivery = Read(VillageQuestPage.FarmJob);
            Assert.That(delivery.Objectives.Single().Text, Is.EqualTo($"{name} ({state.JobRequirement + 1}/{state.JobRequirement})"));
            Assert.That(delivery.ObjectivesComplete, Is.True);
            Assert.That(delivery.Status, Is.EqualTo(QuestProgressStatus.Active));
            Assert.That(delivery.DisplayTitle, Is.EqualTo(state.Rules.JobTitle + " (완료)"));
            Assert.That(delivery.Finish, Is.EqualTo(QuestFinish.Delivery));
            Assert.That(delivery.FinishText, Is.EqualTo("미라에게 납품"));

            Assert.That(state.TryDeliverJob(), Is.True);
            Assert.That(Read(VillageQuestPage.FarmJob).Status, Is.EqualTo(QuestProgressStatus.Completed));
            var report = Read(VillageQuestPage.FirstWork);
            Assert.That(report.ObjectivesComplete, Is.True);
            Assert.That(report.Status, Is.EqualTo(QuestProgressStatus.Active));
            Assert.That(report.Finish, Is.EqualTo(QuestFinish.Report));
            Assert.That(report.FinishText, Is.EqualTo("미라에게 보고"));
            Assert.That(state.TryClaimIntroQuest(), Is.True);
            report = Read(VillageQuestPage.FirstWork);
            Assert.That(report.Status, Is.EqualTo(QuestProgressStatus.Completed));
            Assert.That(report.DisplayTitle, Is.EqualTo(state.Rules.IntroTitle + " (완료)"));
            Assert.That(report.FinishText, Is.Null);

            QuestProgress Read(VillageQuestPage page)
            {
                QuestProgress.Read(state, "player", "미라", "기억의 우물", progress);
                return progress.Single(quest => quest.Page == page);
            }
        }

        [Test]
        public void QuestWorldLabelsDeduplicateRoutesAndPreferReadyToReport()
        {
            var label = new QuestWorldLabel();
            label.Add("foundation", "첫 농장", QuestNpcMark.Available);
            label.Add("foundation", "첫 농장");
            Assert.That(label.Count, Is.EqualTo(1));
            Assert.That(label.Summary, Is.EqualTo("첫 농장"));
            Assert.That(label.Details, Is.Null);
            label.SetJob("감자 납품");
            label.Add("job:potato", "감자 납품", QuestNpcMark.TurnIn);
            Assert.That(label.Count, Is.EqualTo(1));
            Assert.That(label.Mark, Is.EqualTo(QuestNpcMark.Available));
            Assert.That(label.JobTitle, Is.EqualTo("감자 납품"));
            label.Add("quest:expansion", "목재 지원", QuestNpcMark.TurnIn);
            label.Add("quest:expansion", "목재 지원", QuestNpcMark.Available);
            Assert.That(label.Summary, Is.EqualTo("2개의 퀘스트"));
            Assert.That(label.Details, Is.EqualTo("• 첫 농장\n• 목재 지원"));
            Assert.That(label.Mark, Is.EqualTo(QuestNpcMark.TurnIn));
            label.Clear();
            Assert.That(label.Summary, Is.Null);
            Assert.That(label.JobTitle, Is.Null);
            Assert.That(label.Mark, Is.EqualTo(QuestNpcMark.None));
        }

        [Test]
        public void QuestMarksFollowActualAcceptanceDeliveryAndClaimState()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            var job = state.Rules.DefaultJob;
            Assert.That(Mark(VillageQuestPage.FirstWork), Is.EqualTo(QuestNpcMark.None));
            Assert.That(Mark(VillageQuestPage.FarmJob), Is.EqualTo(QuestNpcMark.None));
            Assert.That(QuestProgress.ShowsJobClock(state, job), Is.True);
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(Mark(VillageQuestPage.FirstWork), Is.EqualTo(QuestNpcMark.None));
            Assert.That(Mark(VillageQuestPage.FarmJob), Is.EqualTo(QuestNpcMark.None));
            Assert.That(state.Inventory.TryAdd(job.ItemId, state.JobRequirement), Is.True);
            Assert.That(Mark(VillageQuestPage.FarmJob), Is.EqualTo(QuestNpcMark.None));
            Assert.That(QuestProgress.ShowsJobClock(state, job), Is.True);
            Assert.That(state.TryDeliverJob(), Is.True);
            Assert.That(QuestProgress.ShowsJobClock(state, job), Is.False);
            Assert.That(Mark(VillageQuestPage.FarmJob), Is.EqualTo(QuestNpcMark.None));
            Assert.That(Mark(VillageQuestPage.FirstWork), Is.EqualTo(QuestNpcMark.TurnIn));
            Assert.That(state.TryClaimIntroQuest(), Is.True);
            Assert.That(Mark(VillageQuestPage.FirstWork), Is.EqualTo(QuestNpcMark.None));

            QuestNpcMark Mark(VillageQuestPage page) => QuestProgress.MarkFor(state, page, "player");
        }

        [Test]
        public void QuestProgressPreferencesSurviveAProfileReloadAndNewContractsDefaultToVisible()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.ShowsQuestProgress(VillageQuestPage.FarmJob), Is.True);
            Assert.That(state.ShowsQuestProgress(VillageQuestPage.FirstWork), Is.True);
            state.SetQuestProgressVisible(VillageQuestPage.FarmJob, visible: false);
            state.SetQuestProgressVisible(VillageQuestPage.FirstWork, visible: false);

            state = VillageState.Restore(state.Export(), state.Rules);
            Assert.That(state.ShowsQuestProgress(VillageQuestPage.FarmJob), Is.False);
            Assert.That(state.ShowsQuestProgress(VillageQuestPage.FirstWork), Is.False);
            Assert.That(state.TrySleep(false), Is.True);
            Assert.That(state.TryWaitForWork(), Is.True);
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.ShowsQuestProgress(VillageQuestPage.FarmJob), Is.True);
            Assert.That(state.ShowsQuestProgress(VillageQuestPage.FirstWork), Is.False);
        }

        [Test]
        public void InsufficientDeliveryDoesNotSpendItemsOrAwardAnything()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            state.TryAcceptJob();
            state.Inventory.TryAdd(ItemIds.Potato, 5);
            Assert.That(state.TryDeliverJob(), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
            Assert.That(state.Job, Is.EqualTo(JobStatus.Active));
            Assert.That(state.Gold, Is.Zero);
        }

        [Test]
        public void CareerUnlocksLargerJobsAndSurvivesRebirth()
        {
            var state = Funded();
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.JobRequirement, Is.EqualTo(10));
            for (int day = 0; day < state.Rules.RebirthDays; day++)
                state.TrySleep(false);
            state.TryWaitForWork();
            Assert.That(state.TryRebirth(), Is.True);
            Assert.That(state.Career, Is.EqualTo(4));
            Assert.That(state.TryIncarnate(default(CharacterLook).Validated().ToSelection()), Is.True);
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.JobRequirement, Is.EqualTo(10));
        }

        [Test]
        public void HarvestConsumesEnergyAndGrantsExperienceButDoesNotAutoLoot()
        {
            var state = new VillageState();
            Assert.That(state.LearnSkill(SkillId.SoulGrowth), Is.True);
            Assert.That(state.TryHarvest(2, false, out int drops), Is.True);
            Assert.That(drops, Is.EqualTo(2));
            Assert.That(state.Energy, Is.EqualTo(85));
            Assert.That(state.Experience, Is.EqualTo(8));
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.Zero);
        }

        [Test]
        public void LuckyHarvestUsesTheSpecificWorkRankRatherThanMultiplyingASingleCharge()
        {
            var state = new VillageState();
            Assert.That(state.RollLuckyChainActions(SkillId.Harvesting, 0f), Is.EqualTo(1));
            Assert.That(state.TryHarvest(2, true, out int drops), Is.True);
            Assert.That(drops, Is.EqualTo(2));
            Assert.That(state.Experience, Is.Zero);

            Assert.That(state.Inventory.TryAdd(ItemIds.LuckyBonusBook, 1), Is.True);
            Assert.That(state.TryReadSkillBook(state.Inventory.Entries.Single().Id), Is.False);
            Assert.That(state.LearnSkill(SkillId.Harvesting, 1), Is.True);
            Assert.That(state.LuckyChainChance(SkillId.Harvesting), Is.EqualTo(.01f).Within(.000001f));
            Assert.That(state.RollLuckyChainActions(SkillId.Harvesting, .005f), Is.EqualTo(2));
            Assert.That(state.RollLuckyChainActions(SkillId.Harvesting, .011f), Is.EqualTo(1));
            Assert.That(state.RollLuckyChainActions(SkillId.EggGathering, 0f), Is.EqualTo(1));
            Assert.That(state.TryHarvest(2, true, out drops), Is.True);
            Assert.That(drops, Is.EqualTo(4)); // Normal rank yield, not bonus multiplication.
            Assert.That(state.LifetimeHarvests, Is.EqualTo(2));
        }

        [Test]
        public void CriticalHitChanceUsesRankAndDamageUsesGrade()
        {
            var save = new VillageState().Export();
            save.ap = 100;
            var state = VillageState.Restore(save);
            Assert.That(state.ResolveCombatDamage(20, 0f, out bool critical), Is.EqualTo(20));
            Assert.That(critical, Is.False);

            Assert.That(state.Inventory.TryAdd(ItemIds.CriticalHitBook, 1), Is.True);
            Assert.That(state.TryReadSkillBook(state.Inventory.Entries.Single().Id), Is.True);
            Assert.That(state.ResolveCombatDamage(20, .049f, out critical), Is.EqualTo(30));
            Assert.That(critical, Is.True);
            Assert.That(state.ResolveCombatDamage(20, .051f, out _), Is.EqualTo(20));

            Assert.That(state.TryUpgradeSkillToNextGrade(SkillId.CriticalHit), Is.True);
            Assert.That(state.ResolveCombatDamage(20, .051f, out _), Is.EqualTo(32));
            Assert.That(state.TryUpgradeSkill(SkillId.CriticalHit), Is.True);
            Assert.That(state.ResolveCombatDamage(20, .053f, out _), Is.EqualTo(32));
            Assert.That(state.TryUpgradeSkillToNextGrade(SkillId.CriticalHit), Is.True);
            Assert.That(state.ResolveCombatDamage(20, .07f, out _), Is.EqualTo(34));
        }

        [Test]
        public void NewSkillsRequireLearningAndReadingASecondCopyDoesNotConsumeIt()
        {
            var save = new VillageState().Export();
            save.ap = 5;
            var state = VillageState.Restore(save);
            Assert.That(SkillProgression.All.All(skill => !state.IsSkillLearned(skill)), Is.True);
            Assert.That(state.TryUpgradeSkill(SkillId.Fishing), Is.False);
            Assert.That(state.AP, Is.EqualTo(5));

            Assert.That(state.Inventory.TryAdd(ItemIds.FishingBook, 1), Is.True);
            int bookId = state.Inventory.Entries.Single().Id;
            Assert.That(state.TryReadSkillBook(bookId), Is.True);
            Assert.That(state.IsSkillLearned(SkillId.Fishing), Is.True);
            Assert.That(state.RankOf(SkillId.Fishing), Is.Zero);
            Assert.That(state.Inventory.Count(ItemIds.FishingBook), Is.Zero);

            state = VillageState.Restore(state.Export());
            Assert.That(state.IsSkillLearned(SkillId.Fishing), Is.True);
            Assert.That(state.TryUpgradeSkill(SkillId.Fishing), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.FishingBook, 1), Is.True);
            Assert.That(state.TryReadSkillBook(state.Inventory.Entries.Single().Id), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.FishingBook), Is.EqualTo(1));
            Assert.That(state.IsSkillLearned(SkillId.Harvesting), Is.False);
        }

        [Test]
        public void HarvestAcquisitionIsLearnedFromItsBookAndRaisesThePickupRateByGrade()
        {
            var save = new VillageState().Export();
            save.ap = 10_000;
            var state = VillageState.Restore(save);
            var skill = SkillId.HarvestAcquisition;
            Assert.That(state.IsSkillLearned(skill), Is.False);
            Assert.That(state.HarvestItemsPerSecond, Is.Zero);
            Assert.That(state.TryAcquireHarvestImmediately(ItemIds.Potato, 2), Is.False);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, ItemCatalog.Get(ItemIds.HarvestAcquisitionBook).Price), Is.True);
            Assert.That(state.TryBuy(ItemIds.HarvestAcquisitionBook), Is.True);
            Assert.That(state.TryReadSkillBook(state.Inventory.Entries.Single().Id), Is.True);
            Assert.That(state.HarvestItemsPerSecond, Is.EqualTo(1));
            Assert.That(state.TryAcquireHarvestImmediately(ItemIds.Potato, 2), Is.False);

            Assert.That(state.TryUpgradeSkill(skill), Is.True);
            Assert.That(state.HarvestItemsPerSecond, Is.EqualTo(2));
            Assert.That(state.TryUpgradeSkillToNextGrade(skill), Is.True);
            Assert.That(state.RankOf(skill), Is.EqualTo(11));
            Assert.That(state.HarvestItemsPerSecond, Is.EqualTo(3));
            Assert.That(state.LearnSkill(skill, SkillProgression.MaxRank), Is.True);
            Assert.That(state.HasInstantHarvestAcquisition, Is.True);
            Assert.That(state.TryAcquireHarvestImmediately(ItemIds.Potato, 3), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(3));
            Assert.That(state.Export().pendingHarvests, Is.Empty);
        }

        [Test]
        public void PendingHarvestsKeepTheirYieldWhenBagSpaceFillsUpAndClearOnRebirth()
        {
            const long now = 100_000;
            var state = new VillageState();
            state.LearnSkill(SkillId.HarvestAcquisition);
            int goldStack = ItemCatalog.Get(ItemIds.Gold).MaxStack;
            int potatoStack = ItemCatalog.Get(ItemIds.Potato).MaxStack;
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, state.Inventory.Columns * state.Inventory.Rows * goldStack), Is.True);
            var save = state.Export();
            save.pendingHarvests = new[] { new HarvestAcquisitionSave { itemId = ItemIds.Potato, quantity = potatoStack, readyAtUtc = now + 3_000 } };

            state = VillageState.Restore(save);
            state.CollectReadyHarvests(now + 3_000);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(state.Export().pendingHarvests.Length, Is.EqualTo(1));

            Assert.That(state.Inventory.TryRemove(ItemIds.Gold, goldStack), Is.True);
            state.CollectReadyHarvests(now + 3_000);
            state.CollectReadyHarvests(now + 3_001);
            Assert.That(state.Inventory.Count(ItemIds.Potato), Is.EqualTo(potatoStack));
            Assert.That(state.Export().pendingHarvests, Is.Empty);

            state = VillageState.Restore(save);
            state.RebirthPersonalLife();
            state.CollectReadyHarvests(now + 7_000);
            Assert.That(state.Inventory.Entries, Is.Empty);
            Assert.That(state.Export().pendingHarvests, Is.Empty);
            Assert.That(state.IsSkillLearned(SkillId.HarvestAcquisition), Is.True);
        }

        [Test]
        public void SkillUpgradeSpendsApAndIncreasesYield()
        {
            var state = Funded();
            int cost = state.NextSkillCost;
            int ap = state.AP;
            int yieldMultiplier = state.YieldMultiplier;
            Assert.That(state.TryUpgradeSkill(), Is.True);
            Assert.That(state.AP, Is.EqualTo(ap - cost));
            Assert.That(state.YieldMultiplier, Is.GreaterThan(yieldMultiplier));
        }

        [Test]
        public void UpgradingToTheNextGradeChargesEveryRankOrLeavesTheSkillIntact()
        {
            var skill = SkillId.HarvestAcquisition;
            var state = new VillageState();
            Assert.That(state.NextSkillGradeRankFor(skill), Is.Zero);
            Assert.That(state.TryUpgradeSkillToNextGrade(skill), Is.False);
            state.LearnSkill(skill);
            Assert.That(state.NextSkillGradeRankFor(skill), Is.EqualTo(1));
            Assert.That(state.NextSkillGradeCostFor(skill), Is.EqualTo(1));

            state.LearnSkill(skill, 8);
            var save = state.Export();
            save.ap = 3;
            state = VillageState.Restore(save);
            Assert.That(state.NextSkillCostFor(skill), Is.EqualTo(1));
            Assert.That(state.NextSkillGradeRankFor(skill), Is.EqualTo(11));
            Assert.That(state.NextSkillGradeCostFor(skill), Is.EqualTo(4));
            Assert.That(state.TryUpgradeSkillToNextGrade(skill), Is.False);
            Assert.That(state.AP, Is.EqualTo(3));
            Assert.That(state.RankOf(skill), Is.EqualTo(8));

            save.ap = 4;
            state = VillageState.Restore(save);
            Assert.That(state.TryUpgradeSkillToNextGrade(skill), Is.True);
            Assert.That(state.AP, Is.Zero);
            Assert.That(state.RankOf(skill), Is.EqualTo(11));
            Assert.That(state.NextSkillCostFor(skill), Is.EqualTo(2));
            Assert.That(state.NextSkillGradeRankFor(skill), Is.EqualTo(21));
            state.LearnSkill(skill, 91);
            Assert.That(state.NextSkillGradeRankFor(skill), Is.Zero);
            Assert.That(state.NextSkillCostFor(skill), Is.EqualTo(10));
        }

        [Test]
        public void AllAffordableSkillRanksUseExactlyThePreviewedApBudget()
        {
            const SkillId skill = SkillId.HarvestAcquisition;
            var state = new VillageState();
            state.LearnSkill(skill, 8);
            var save = state.Export();
            save.ap = 5;
            state = VillageState.Restore(save);
            int target = state.AffordableSkillRankFor(skill);
            int cost = state.Rules.Skill(skill).UpgradeCost(8, target);
            Assert.That(target, Is.EqualTo(11));
            Assert.That(cost, Is.EqualTo(4));
            Assert.That(state.TryUpgradeSkillToMaximum(skill), Is.True);
            Assert.That(state.RankOf(skill), Is.EqualTo(target));
            Assert.That(state.AP, Is.EqualTo(5 - cost));
            Assert.That(state.TryUpgradeSkillToMaximum(skill), Is.False);
        }

        [Test]
        public void IndependentSkillsReachRankOneHundredAndSurviveSaving()
        {
            var state = new VillageState();
            foreach (var skill in new[] { SkillId.Harvesting, SkillId.Woodcutting, SkillId.EggGathering })
                state.LearnSkill(skill, 4);
            var save = state.Export();
            save.ap = 20_000;
            state = VillageState.Restore(save);
            Assert.That(state.RankOf(SkillId.Harvesting), Is.EqualTo(4));
            Assert.That(state.RankOf(SkillId.Woodcutting), Is.EqualTo(4));
            Assert.That(state.RankOf(SkillId.EggGathering), Is.EqualTo(4));
            Assert.That(state.RankOf(SkillId.Carving), Is.Zero);
            Assert.That(state.RankOf(SkillId.UnarmedCombat), Is.Zero);
            for (int rank = 5; rank <= SkillProgression.MaxRank; rank++)
                Assert.That(state.TryUpgradeSkill(SkillId.Woodcutting), Is.True);

            Assert.That(state.TryUpgradeSkill(SkillId.Woodcutting), Is.False);
            Assert.That(state.RankOf(SkillId.Woodcutting), Is.EqualTo(100));
            Assert.That(state.RankOf(SkillId.Harvesting), Is.EqualTo(4));
            Assert.That(state.YieldMultiplierFor(SkillId.Woodcutting), Is.GreaterThan(state.YieldMultiplier));
            var restored = VillageState.Restore(state.Export());
            Assert.That(restored.RankOf(SkillId.Woodcutting), Is.EqualTo(100));
            Assert.That(restored.RankOf(SkillId.Harvesting), Is.EqualTo(4));
            Assert.That(restored.UnarmedDamageBonus, Is.Zero);
        }

        [Test]
        public void SkillEffectRowsAccumulateByRankAndChangeActualStats()
        {
            var rules = new VillageRules();
            rules.Nutrition.nourishmentLossPerHour = 0f;
            rules.SetSkill(new SkillProgression(SkillId.UnarmedCombat, "맨손전투", new[]
            {
                new SkillRankEffect(0, 0, SkillEffect.MaxStamina, 4),
                new SkillRankEffect(1, 2, SkillEffect.UnarmedDamage, 3, 2),
                new SkillRankEffect(2, 2, SkillEffect.MaxStamina, 6)
            }));
            var state = new VillageState(rules);
            state.LearnSkill(SkillId.UnarmedCombat);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, 1500), Is.True);
            var save = state.Export();
            save.ap = 10;
            state = VillageState.Restore(save, rules);
            Assert.That(state.StaminaLimit, Is.EqualTo(104));
            Assert.That(state.TryUpgradeSkill(SkillId.UnarmedCombat), Is.True);
            Assert.That(state.UnarmedDamageBonus, Is.EqualTo(3));
            Assert.That(state.TryUpgradeSkill(SkillId.UnarmedCombat), Is.True);
            Assert.That(state.UnarmedDamageBonus, Is.EqualTo(8));
            Assert.That(state.TrySleep(true), Is.True);
            Assert.That(state.Energy, Is.EqualTo(110));
            Assert.That(VillageState.Restore(state.Export(), rules).Energy, Is.EqualTo(110));
        }

        [Test]
        public void SellingADraggedStackDebitsOnlyThatStack()
        {
            var state = new VillageState();
            var sales = new List<(string Item, int Quantity, int Gold)>();
            state.ItemSold += (item, quantity, gold) => sales.Add((item, quantity, gold));
            int capacity = ItemCatalog.Get(ItemIds.Potato).MaxStack;
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, capacity + 5), Is.True);
            int first = state.Inventory.Entries[0].Id;
            int selected = state.Inventory.Entries[1].Id;
            Assert.That(state.MaximumSellQuantity(selected), Is.EqualTo(5));
            Assert.That(state.TrySellStack(selected, 6), Is.False);
            Assert.That(state.Inventory.Find(selected).Quantity, Is.EqualTo(5));
            Assert.That(sales, Is.Empty);
            int failureNotice = state.NoticeSerial;
            Assert.That(state.TrySellStack(selected, 3), Is.True);
            Assert.That(state.Inventory.Find(first).Quantity, Is.EqualTo(capacity));
            Assert.That(state.Inventory.Find(selected).Quantity, Is.EqualTo(2));
            Assert.That(state.Gold, Is.EqualTo(ItemCatalog.Get(ItemIds.Potato).Price * 3));
            Assert.That(sales, Is.EqualTo(new[] { (ItemIds.Potato, 3, state.Gold) }));
            Assert.That(state.NoticeSerial, Is.EqualTo(failureNotice));
        }

        [Test]
        public void InPlaceListingSavesItsCellAndExchangesRealGoodsForTheBuyersGold()
        {
            var seller = new VillageState();
            var buyer = new VillageState();
            var purchases = new List<(string Item, int Quantity, int Gold)>();
            buyer.ItemPurchased += (item, quantity, gold) => purchases.Add((item, quantity, gold));
            Assert.That(seller.Inventory.TryAdd(ItemIds.Potato, 5), Is.True);
            int entryId = seller.Inventory.Entries[0].Id;
            Assert.That(seller.Inventory.TryMove(entryId, 2, 1), Is.True);
            Assert.That(seller.TryListPersonalShopItem(entryId), Is.True);
            Assert.That(seller.Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
            Assert.That(seller.Inventory.AvailableCount(ItemIds.Potato), Is.Zero);
            Assert.That(seller.TrySellStack(entryId, 1), Is.False);
            seller = VillageState.Restore(seller.Export());
            var listing = seller.FindPersonalShopListing(entryId);
            Assert.That((listing.X, listing.Y, listing.Quantity), Is.EqualTo((2, 1, 5)));
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id), Is.False);
            Assert.That(listing.Quantity, Is.EqualTo(5));
            Assert.That(purchases, Is.Empty);

            int price = listing.Spec.Price;
            var sales = new List<(string Item, int Quantity, int Gold)>();
            seller.ItemSold += (item, quantity, gold) => sales.Add((item, quantity, gold));
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, price * 2), Is.True);
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id), Is.True);
            Assert.That(sales, Is.EqualTo(new[] { (ItemIds.Potato, 1, price) }));
            Assert.That(purchases, Is.EqualTo(new[] { (ItemIds.Potato, 1, price) }));
            Assert.That(seller.Gold, Is.EqualTo(price));
            Assert.That(buyer.Gold, Is.EqualTo(price));
            Assert.That(buyer.Inventory.Count(ItemIds.Potato), Is.EqualTo(1));
            Assert.That(seller.TryCancelPersonalShopListing(listing.Id), Is.True);
            Assert.That(seller.Inventory.Count(ItemIds.Potato), Is.EqualTo(4));
            Assert.That(seller.Inventory.AvailableCount(ItemIds.Potato), Is.EqualTo(4));
            Assert.That(seller.PersonalShopCatalog.Entries, Is.Empty);
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id), Is.False);
        }

        [Test]
        public void ListedInventoryKeepsTheEntryIdsCellsAndEquipmentCondition()
        {
            var condition = new EquipmentCondition(5, 12);
            var save = new VillageState().Export();
            save.inventory = new[]
            {
                new InventoryEntrySave { id = 14, itemId = ItemIds.Axe, quantity = 1, x = 5, y = 0, condition = condition },
                new InventoryEntrySave { id = 19, itemId = ItemIds.Branch, quantity = 6, x = 4, y = 3, listed = true }
            };

            var migrated = VillageState.Restore(save);
            Assert.That(migrated.Inventory.Columns, Is.EqualTo(10));
            var axe = migrated.Inventory.Find(14);
            Assert.That((axe.X, axe.Y, axe.Condition), Is.EqualTo((5, 0, condition)));
            var listing = VillageState.Restore(migrated.Export()).FindPersonalShopListing(19);
            Assert.That((listing.X, listing.Y, listing.Quantity), Is.EqualTo((4, 3, 6)));
        }

        [Test]
        public void MealShoppingUsesPreferencesAmongAffordableListings()
        {
            ItemCatalog.Configure(new[] { new ItemSpec(ItemIds.Egg, "달걀", "", 1, 1, 20, 400, foodFullness: 10) });
            try
            {
                var seller = new VillageState();
                var buyer = new VillageState();
                Assert.That(seller.Inventory.TryAdd(ItemIds.Egg, 1, default, listed: true), Is.True);
                Assert.That(seller.Inventory.TryAdd(ItemIds.Bread, 1, default, listed: true), Is.True);
                float Preference(InventoryEntry food) => food.ItemId == ItemIds.Bread ? 0f : 1f;
                Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, 400), Is.True);
                Assert.That(seller.FindPersonalShopOffer(buyer, Preference)?.ItemId, Is.EqualTo(ItemIds.Egg));
                Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, 600), Is.True);
                Assert.That(seller.FindPersonalShopOffer(buyer, Preference)?.ItemId, Is.EqualTo(ItemIds.Bread));
            }
            finally
            {
                ItemCatalog.ResetDefaults();
            }
        }

        [Test]
        public void BuyingAReserveStackPaysForEveryLoafAndCommitsOnlyIfBothInventoriesFit()
        {
            var seller = new VillageState();
            var buyer = new VillageState();
            const int quantity = 3;
            Assert.That(seller.Inventory.TryAdd(ItemIds.Bread, quantity), Is.True);
            int listingId = seller.Inventory.Entries.Single().Id;
            Assert.That(seller.TryListPersonalShopItem(listingId), Is.True);
            int cells = seller.Inventory.Columns * seller.Inventory.Rows;
            Assert.That(seller.Inventory.TryAdd(ItemIds.Potato, (cells - 1) * ItemCatalog.Get(ItemIds.Potato).MaxStack), Is.True);
            int bill = quantity * ItemCatalog.Get(ItemIds.Bread).Price;
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, bill), Is.True);

            var listing = seller.FindPersonalShopListing(listingId);
            Assert.That(seller.MaximumPersonalShopPurchase(buyer, listing, quantity - 1), Is.Zero);
            Assert.That(seller.TrySellPersonalShopItem(buyer, listingId, quantity - 1), Is.False);
            Assert.That(listing.Quantity, Is.EqualTo(quantity));
            Assert.That(buyer.Gold, Is.EqualTo(bill));
            Assert.That(buyer.Inventory.Count(ItemIds.Bread), Is.Zero);

            Assert.That(seller.MaximumPersonalShopPurchase(buyer, listing, quantity), Is.EqualTo(quantity));
            Assert.That(seller.TrySellPersonalShopItem(buyer, listingId, quantity), Is.True);
            Assert.That(seller.FindPersonalShopListing(listingId), Is.Null);
            Assert.That(buyer.Inventory.Count(ItemIds.Bread), Is.EqualTo(quantity));
            Assert.That(buyer.Gold, Is.Zero);
            Assert.That(seller.Gold, Is.EqualTo(bill));
        }

        [Test]
        public void FullInventorySaleCanUseTheLastItemsCellForPayment()
        {
            var seller = new VillageState();
            var buyer = new VillageState();
            Assert.That(seller.Inventory.TryAdd(ItemIds.Potato, 2), Is.True);
            int id = seller.Inventory.Entries[0].Id;
            Assert.That(seller.TryListPersonalShopItem(id), Is.True);
            var listing = seller.FindPersonalShopListing(id);
            int price = listing.Spec.Price;
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, price), Is.True);
            int slots = seller.Inventory.Columns * seller.Inventory.Rows;
            Assert.That(seller.Inventory.TryAdd(ItemIds.Potato, (slots - 1) * listing.Spec.MaxStack), Is.True);
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id), Is.False);
            Assert.That(buyer.Gold, Is.EqualTo(price));
            Assert.That(buyer.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(seller.FindPersonalShopListing(id).Quantity, Is.EqualTo(2));
            Assert.That(seller.TryCancelPersonalShopListing(id), Is.True);
            Assert.That(seller.Inventory.TryRemoveAt(id, 1), Is.True);
            Assert.That(seller.TryListPersonalShopItem(id), Is.True);
            Assert.That(seller.FindPersonalShopOffer(buyer).Id, Is.EqualTo(id));
            Assert.That(seller.TrySellPersonalShopItem(buyer, id), Is.True);
            Assert.That(seller.FindPersonalShopListing(id), Is.Null);
            Assert.That(seller.Gold, Is.EqualTo(price));
            Assert.That(buyer.Gold, Is.Zero);
        }

        [Test]
        public void DirectListingFitsAnEntireHeldStackAndKeepsItOnTheCursorIfStockIsFull()
        {
            var seller = new VillageState();
            var inventory = seller.Inventory;
            int stackSize = ItemCatalog.Get(ItemIds.Potato).MaxStack;
            int capacity = inventory.Columns * inventory.Rows * stackSize;
            Assert.That(inventory.TryAdd(ItemIds.Potato, capacity), Is.True);
            var inBag = inventory.Entries[0];
            Assert.That(seller.TrySplitStack(inBag.Id, 2), Is.True);

            Assert.That(seller.TryListPersonalShopItem(0), Is.False);
            Assert.That(seller.CursorItem.Quantity, Is.EqualTo(2));
            Assert.That(seller.PersonalShopCatalog.Entries, Is.Empty);
            Assert.That(inventory.TryRemoveAt(inventory.Entries[1].Id, stackSize), Is.True);
            Assert.That(seller.TryListPersonalShopItem(0), Is.True);
            Assert.That(seller.CursorItem, Is.Null);
            Assert.That(seller.PersonalShopCatalog.Count(ItemIds.Potato), Is.EqualTo(2));
            Assert.That(inventory.Count(ItemIds.Potato), Is.EqualTo(capacity - stackSize));
        }

        [Test]
        public void FailedPurchaseDoesNotChargeGoldOrGrantTheItem()
        {
            var state = new VillageState();
            Assert.That(state.TryBuy(ItemIds.Bread), Is.False);
            Assert.That(state.Gold, Is.Zero);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.Zero);
        }

        [Test]
        public void SuccessfulPurchasesAndEquipmentChangesReportCommittedTransactions()
        {
            var state = Funded();
            var receipts = new List<(string Item, int Quantity, int Gold)>();
            state.ItemPurchased += (item, quantity, gold) => receipts.Add((item, quantity, gold));
            int equipmentChanges = 0;
            state.EquipmentChanged += () => equipmentChanges++;
            int wallet = state.Gold;
            int breadPrice = ItemCatalog.Get(ItemIds.Bread).Price;
            Assert.That(state.TryBuy(ItemIds.Bread, 2), Is.True);
            Assert.That(state.TryBuyForPlacement(ItemIds.Bread, 3), Is.True);
            Assert.That(state.TryBuyForPlacement(ItemIds.Bread, 1), Is.False);
            Assert.That(receipts, Is.EqualTo(new[] { (ItemIds.Bread, 2, breadPrice * 2), (ItemIds.Bread, 3, breadPrice * 3) }));
            Assert.That(state.Gold, Is.EqualTo(wallet - breadPrice * 5));
            Assert.That(equipmentChanges, Is.Zero);
            Assert.That(state.TryStowCursorItem(), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            var axe = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.Axe);
            Assert.That(state.TryEquip(-1), Is.False);
            Assert.That(equipmentChanges, Is.Zero);
            Assert.That(state.TryEquip(axe.Id), Is.True);
            Assert.That(state.TryUnequip(EquipmentSlot.MainHand), Is.True);
            Assert.That(state.TryUnequip(EquipmentSlot.MainHand), Is.False);
            Assert.That(equipmentChanges, Is.EqualTo(2));
            Assert.That(state.TryBuy(ItemIds.Bag), Is.True);
            Assert.That(equipmentChanges, Is.EqualTo(3));
            Assert.That(receipts.Last(), Is.EqualTo((ItemIds.Bag, 1, ItemCatalog.Get(ItemIds.Bag).Price)));
        }

        [Test]
        public void CursorPurchaseSurvivesReloadAndPlacesOnlyWhatFitsInTheChosenCell()
        {
            var state = Funded();
            var bag = state.Inventory;
            var bread = ItemCatalog.Get(ItemIds.Bread);
            Assert.That(bag.TryAdd(bread.Id, bread.MaxStack - 1), Is.True);
            Assert.That(bag.TryAdd(ItemIds.Potato, (bag.Columns * bag.Rows - 2) * ItemCatalog.Get(ItemIds.Potato).MaxStack), Is.True);
            int gold = state.Gold;
            Assert.That(state.TryBuy(ItemIds.FishingRod), Is.False);
            Assert.That(state.Gold, Is.EqualTo(gold));

            int amount = bread.MaxStack + 2;
            Assert.That(state.TryBuyForPlacement(bread.Id, amount), Is.True);
            Assert.That(state.TryBuyForPlacement(bread.Id, 1), Is.False);
            Assert.That(state.Gold, Is.EqualTo(gold - amount * bread.Price));
            Assert.That(bag.Count(bread.Id), Is.EqualTo(bread.MaxStack - 1));

            state = VillageState.Restore(state.Export());
            Assert.That(state.CursorItem.Quantity, Is.EqualTo(amount));
            Assert.That(state.TryStowCursorItem(), Is.False);
            Assert.That(state.TryPlaceCursorItem(0, 0), Is.False);
            bag = state.Inventory;
            var existing = bag.Entries[1];
            Assert.That(state.TryPlaceCursorItem(existing.X, existing.Y), Is.True);
            Assert.That(existing.Quantity, Is.EqualTo(bread.MaxStack));
            Assert.That(state.CursorItem.Quantity, Is.EqualTo(amount - 1));
            var potato = bag.Entries[2];
            Assert.That(bag.TryRemoveAt(potato.Id, potato.Quantity), Is.True);
            Assert.That(state.TryPlaceCursorItem(potato.X, potato.Y), Is.True);
            Assert.That(bag.Count(bread.Id), Is.EqualTo(bread.MaxStack * 2));
            Assert.That(state.CursorItem.Quantity, Is.EqualTo(1));
            Assert.That(state.TrySellStack(0, 1), Is.True);
            Assert.That(state.CursorItem, Is.Null);
        }

        [Test]
        public void EquipmentConditionSurvivesSwapsAndNewEquipmentStartsAtFullDurability()
        {
            var state = new VillageState();
            var worn = new EquipmentCondition(0, 56);
            Assert.That(state.Inventory.TryAdd(ItemIds.FishingRod, 1, worn), Is.True);
            Assert.That(state.TryEquip(state.Inventory.Entries.Single().Id), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);

            var save = state.Export();
            state = VillageState.Restore(save);
            Assert.That(state.EquippedCondition(EquipmentSlot.MainHand), Is.EqualTo(worn));
            Assert.That(state.TryEquip(state.Inventory.Entries.Single().Id), Is.True);
            Assert.That(state.Inventory.Entries.Single().Condition, Is.EqualTo(worn));
            Assert.That(state.TryUnequip(EquipmentSlot.MainHand), Is.True);
            var axe = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Axe);
            Assert.That(axe.Condition, Is.EqualTo(new EquipmentCondition(axe.Spec.MaxDurability)));

            save.equipment.Single().condition = default;
            save.inventory.Single().condition = default;
            state = VillageState.Restore(save);
            Assert.That(state.EquippedCondition(EquipmentSlot.MainHand),
                Is.EqualTo(new EquipmentCondition(ItemCatalog.Get(ItemIds.FishingRod).MaxDurability)));
            Assert.That(state.Inventory.Entries.Single().Condition, Is.EqualTo(new EquipmentCondition(axe.Spec.MaxDurability)));
        }

        [Test]
        public void SplittingInAFullBagHoldsTheNewStackAcrossSaveAndRestore()
        {
            var state = new VillageState();
            int slots = state.Inventory.Columns * state.Inventory.Rows;
            int stackSize = ItemCatalog.Get(ItemIds.Gold).MaxStack;
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, slots * stackSize), Is.True);
            var source = state.Inventory.Entries.First();
            Assert.That(state.TrySplitStack(source.Id, 7), Is.True);
            Assert.That(state.TrySplitStack(source.Id, 1), Is.False);
            Assert.That(state.Inventory.Entries.Count, Is.EqualTo(slots));
            Assert.That(state.Inventory.Find(source.Id).Quantity, Is.EqualTo(stackSize - 7));

            state = VillageState.Restore(state.Export());
            Assert.That(state.CarriedItem(0).ItemId, Is.EqualTo(ItemIds.Gold));
            Assert.That(state.CarriedItem(0).Quantity, Is.EqualTo(7));
            Assert.That(state.TryPlaceCursorItem(source.X, source.Y), Is.True);
            Assert.That(state.CarriedItem(0), Is.Null);
            Assert.That(state.Gold, Is.EqualTo(slots * stackSize));
        }

        [Test]
        public void CursorPurchaseCanBeEquippedAndCannotFollowAPlayerIntoRebirth()
        {
            var state = Funded();
            Assert.That(state.TryBuyForPlacement(ItemIds.FishingRod, 1), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.FishingRod), Is.Zero);
            state = VillageState.Restore(state.Export(), state.Rules);
            Assert.That(state.CursorItem.Condition, Is.EqualTo(new EquipmentCondition(ItemCatalog.Get(ItemIds.FishingRod).MaxDurability)));
            Assert.That(state.TryEquip(0), Is.True);
            Assert.That(state.CursorItem, Is.Null);
            Assert.That(state.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.FishingRod));

            Assert.That(state.TryBuyForPlacement(ItemIds.Bread, 2), Is.True);
            state.RebirthPersonalLife();
            Assert.That(state.CursorItem, Is.Null);
            Assert.That(state.Export().pendingPurchase, Is.Null);
            var save = state.Export();
            save.pendingPurchase = new CursorItemSave { itemId = ItemIds.Bread, quantity = 2 };
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save));
        }

        [Test]
        public void BuyingABagExpandsTheGridAndCannotBeRepeated()
        {
            var state = Funded();
            Assert.That(state.TryBuy(ItemIds.Bag), Is.True);
            Assert.That(state.Inventory.Rows, Is.EqualTo(6));
            Assert.That(state.Equipment[EquipmentSlot.Bag], Is.EqualTo(ItemIds.Bag));
            Assert.That(state.TryBuy(ItemIds.Bag), Is.False);
            Assert.That(state.Gold, Is.EqualTo(40000));
        }

        [Test]
        public void BreadRestoresStaminaCapacityAndEatingStopsWhenFull()
        {
            var state = new VillageState();
            Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 6), Is.True);
            Assert.That(state.AdvanceTime(8f * 60f / state.Rules.MinutesPerSecond), Is.False);
            int hungryLimit = state.StaminaLimit;
            Assert.That(hungryLimit, Is.LessThan(state.WellFedStaminaLimit));
            double before = state.Stamina;
            Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.StaminaLimit, Is.GreaterThan(hungryLimit));
            Assert.That(state.Stamina, Is.EqualTo(before));
            Assert.That(state.Fullness, Is.EqualTo(20));
            Assert.That(state.Overeating, Is.Zero);
            for (int i = 0; i < 4; i++)
                Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.Fullness, Is.EqualTo(state.FullnessLimit));
            Assert.That(state.LastMessage, Does.Contain("너무 많이 먹은"));
            Assert.That(state.ActionSpeed, Is.LessThan(1f));
            Assert.That(state.TryEatBread(), Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.EqualTo(1));

            var restored = VillageState.Restore(state.Export());
            Assert.That(restored.Fullness, Is.EqualTo(state.Fullness));
            restored.AdvanceTime(2f * 60f / restored.Rules.MinutesPerSecond);
            Assert.That(restored.Fullness, Is.LessThan(state.Fullness));
            Assert.That(restored.ActionSpeed, Is.GreaterThan(state.ActionSpeed));
            Assert.That(restored.TryEatBread(), Is.True);
        }

        [Test]
        public void EatingConsumesTheSelectedFoodStack()
        {
            var state = new VillageState();
            Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 11), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, 1), Is.True);
            var fullStack = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Bread && entry.Quantity == 10);
            var serving = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Bread && entry.Quantity == 1);
            var potato = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Potato);

            Assert.That(state.TryEatFood(potato.Id), Is.False);
            Assert.That(state.Inventory.Find(potato.Id).Quantity, Is.EqualTo(1));
            Assert.That(state.Fullness, Is.Zero);
            Assert.That(state.TryEatFood(serving.Id), Is.True);
            Assert.That(state.Inventory.Find(fullStack.Id).Quantity, Is.EqualTo(10));
            Assert.That(state.Inventory.Find(serving.Id), Is.Null);
            Assert.That(state.TryEatFood(serving.Id), Is.False);
            Assert.That(state.Fullness, Is.EqualTo(20));
        }

        [Test]
        public void WorkUsesNourishmentAndMealsAreOncePerWindowAcrossSaves()
        {
            var state = new VillageState(new VillageRules { InitialMinute = 480 });
            double fed = state.Export().nourishment;
            Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 3), Is.True);
            state.SpendWorkStamina(30d);
            Assert.That(state.Export().nourishment, Is.LessThan(fed));
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.EqualTo(3));
            Assert.That(state.NpcMealDue, Is.True);
            Assert.That(state.TryEatBread(), Is.True);

            state = VillageState.Restore(state.Export());
            Assert.That(state.NpcMealDue, Is.False);
            AdvanceTo(10 * 60 + 1);
            Assert.That(state.NpcMealDue, Is.False);
            AdvanceTo(12 * 60 + 1);
            Assert.That(state.NpcMealDue, Is.True);
            Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.NpcMealDue, Is.False);
            AdvanceTo(18 * 60 + 1);
            Assert.That(state.NpcMealDue, Is.True);
            Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.Zero);
            Assert.That(state.NpcMealDue, Is.False);

            void AdvanceTo(int minute) => state.AdvanceTime((minute - state.Minute) / state.Rules.MinutesPerSecond);
        }

        [Test]
        public void HungerPromptsAMealEvenAfterTheWindowHasClosed()
        {
            var save = new VillageState().Export();
            save.minute = 11 * 60;
            save.nutritionAt = VillageCalendar.Clock(save.day, save.minute);
            save.nourishment = .60d;
            var state = VillageState.Restore(save);
            Assert.That(state.NpcMealDue, Is.False);
            Assert.That(state.WantsMeal, Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
            Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.WantsMeal, Is.False);
        }

        [Test]
        public void GritRaisesTheHungryFloorAndDigestionClearsFullnessFaster()
        {
            var save = new VillageState().Export();
            save.level = 3;
            save.totalLevel = 3;
            save.attributePoints = 2;
            save.nourishment = 0d;
            save.fullness = 60d;
            var character = VillageState.Restore(save);
            int hungryFloor = character.StaminaLimit;
            Assert.That(character.TrySpendAttribute(LifeAttribute.Grit), Is.True);
            Assert.That(character.StaminaLimit, Is.EqualTo(hungryFloor + 1));
            Assert.That(character.TrySpendAttribute(LifeAttribute.Digestion), Is.True);
            character = VillageState.Restore(character.Export());
            Assert.That(character.Grit, Is.EqualTo(1));
            Assert.That(character.Digestion, Is.EqualTo(1));
            var peer = VillageState.Restore(save);
            character.AdvanceTime(3f * 60f / character.Rules.MinutesPerSecond);
            peer.AdvanceTime(3f * 60f / peer.Rules.MinutesPerSecond);
            Assert.That(character.StaminaLimit, Is.EqualTo(character.MinimumStaminaLimit));
            Assert.That(character.NormalFullnessFill, Is.LessThan(peer.NormalFullnessFill));

        }

        [Test]
        public void WorldContributionsBecomeAnUpgradeOnEraTransition()
        {
            var state = Funded();
            state.Inventory.TryAdd(ItemIds.Potato, 20);
            for (int i = 0; i < 4; i++)
            {
                Assert.That(state.TryDonateGold(), Is.True);
                Assert.That(state.TryDonatePotatoes(), Is.True);
            }
            Assert.That(state.FarmUpgradePending, Is.True);
            Assert.That(state.FarmLevel, Is.EqualTo(1));
            Assert.That(state.TryAdvanceEra(), Is.True);
            Assert.That(state.FarmLevel, Is.EqualTo(2));
            Assert.That(state.FarmUpgradePending, Is.False);
            Assert.That(state.TryDonateGold(), Is.False);
        }

        [Test]
        public void CancellingTheAppearanceEditorPreservesThePendingLife()
        {
            var rules = PrototypeTestContent.Rules();
            var original = new CharacterLook { body = 1, hair = 7, outfit = 4, face = 2 };
            var state = VillageState.BeforeFirstLife(rules);
            Assert.That(state.TryCancelIncarnationDeparture(), Is.False);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            Assert.That(state.TryCancelIncarnationDeparture(), Is.True);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.AwaitingIncarnation, Is.True);
            Assert.That(state.Life, Is.EqualTo(1));
            Assert.That(state.LifeLook.HasValue, Is.False);
            Assert.That(state.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(state.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.KeepAppearance), Is.True);
            Assert.That(state.TryCancelIncarnationDeparture(), Is.False);
            Assert.That(state.TryIncarnate(original.ToSelection()), Is.True);

            state.RebirthPersonalLife();
            int ap = state.AP;
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            Assert.That(state.TryCancelIncarnationDeparture(), Is.True);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.Life, Is.EqualTo(2));
            Assert.That(state.AwaitingIncarnation, Is.True);
            Assert.That(state.LifeMinutes, Is.Zero);
            Assert.That(state.LifeLook, Is.EqualTo(original));
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
            Assert.That(state.AP, Is.EqualTo(ap));
            Assert.That(state.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            var edited = original;
            edited.hair++;
            Assert.That(state.TryIncarnate(edited.ToSelection()), Is.True);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Different));
        }

        [Test]
        public void OnlyTheLatestAppearanceComparisonIsSaved()
        {
            var rules = PrototypeTestContent.Rules();
            var first = new CharacterLook { body = 1, hair = 7, outfit = 4, face = 2 };
            var state = VillageState.BeforeFirstLife(rules);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
            Assert.That(state.TryIncarnate(first.ToSelection()), Is.True);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
            state.RebirthPersonalLife();
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            // A live authority/network snapshot retains the departure,
            // but disk persistence drops unconfirmed appearance edits.
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.Departure, Is.EqualTo(IncarnationDeparture.EditAppearance));
            Assert.That(state.LifeLook, Is.EqualTo(first));
            var stored = VillageState.Restore(state.Export().ForStorage(), rules);
            Assert.That(stored.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(stored.AwaitingIncarnation, Is.True);
            Assert.That(stored.LifeLook, Is.EqualTo(first));
            Assert.That(state.Departure, Is.EqualTo(IncarnationDeparture.EditAppearance));
            Assert.That(state.TryIncarnate(first.ToSelection()), Is.True);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
            Assert.That(state.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(state.Export().appearanceChange, Is.EqualTo(LifeAppearanceChange.Same));

            state.RebirthPersonalLife();
            var changed = first;
            changed.face = 3;
            Assert.That(state.TryIncarnate(changed.ToSelection()), Is.True);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Different));
            Assert.That(state.LifeLook, Is.EqualTo(changed));
            state.RebirthPersonalLife();
            Assert.That(state.TryIncarnate(changed.ToSelection()), Is.True);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Same), "Only the immediately preceding life matters.");
        }

        [Test]
        public void RebirthResetsPropertyButPreservesSkillsApCareerAndTheWorld()
        {
            var state = Funded();
            state.TryBuy(ItemIds.Bag);
            state.TryBuy(ItemIds.Hoe);
            state.Inventory.TryAdd(ItemIds.Potato, 10);
            state.TryDonatePotatoes();
            state.TryDonateGold();
            state.TryUpgradeSkill();
            int rank = state.SkillRank;
            int ap = state.AP;
            long total = state.TotalLevel;
            for (int day = 0; day <= state.Rules.RebirthDays; day++)
                state.TrySleep(false);
            Assert.That(state.TryRebirth(), Is.True);
            Assert.That(state.Level, Is.EqualTo(1));
            Assert.That(state.Experience, Is.Zero);
            Assert.That(state.Gold, Is.Zero);
            Assert.That(state.Inventory.Entries.Count, Is.Zero);
            Assert.That(state.Inventory.Rows, Is.EqualTo(4));
            Assert.That(state.BagExpanded, Is.False);
            Assert.That(state.SkillRank, Is.EqualTo(rank));
            Assert.That(state.AP, Is.EqualTo(ap));
            Assert.That(state.Career, Is.EqualTo(4));
            Assert.That(state.TotalLevel, Is.EqualTo(total));
            Assert.That(state.DonatedGold, Is.EqualTo(2500));
            Assert.That(state.DonatedPotatoes, Is.EqualTo(5));
        }

        [Test]
        public void RebirthRequiresTheConfiguredLifeAge()
        {
            var state = new VillageState();
            Assert.That(state.TryRebirth(), Is.False);
            Assert.That(state.Life, Is.EqualTo(1));
            Assert.That(state.Day, Is.EqualTo(1));
        }

        [Test]
        public void SleepRestoresEnergyAndOpensAnotherDaysJob()
        {
            var state = Funded();
            state.TryAcceptJob();
            Assert.That(state.TrySleep(true), Is.True);
            Assert.That(state.Energy, Is.EqualTo(state.StaminaLimit));
            Assert.That(state.Gold, Is.EqualTo(49000));
            Assert.That(state.Minute, Is.EqualTo(360));
            Assert.That(state.Job, Is.EqualTo(JobStatus.Failed));
            Assert.That(state.TryAcceptJob(), Is.False);
            Assert.That(state.TryWaitForWork(), Is.True);
            Assert.That(state.TryAcceptJob(), Is.True);
        }

        [Test]
        public void ExhaustionDoesNotCollapseTheCharacterOrAdvanceTheDay()
        {
            var state = new VillageState(new VillageRules { HarvestExperience = 0 });
            for (int i = 0; i < 20; i++) state.TryHarvest(2, false, out _);
            Assert.That(state.TryHarvest(2, false, out _), Is.False);
            state.SpendWorkStamina(state.Stamina);
            Assert.That(state.WillAdvanceDay(0f, paused: false), Is.False);
            Assert.That(state.AdvanceTime(0f), Is.False);
            Assert.That(state.RecoverInSharedWorld(), Is.False);
            Assert.That(state.Day, Is.EqualTo(1));
            Assert.That(state.Energy, Is.Zero);
            Assert.That(state.LastRestWasCollapse, Is.False);
        }

        [Test]
        public void WorkRequiresTheActualCostBeforeStartingAndChargesOnlyProgress()
        {
            var worker = new VillageState();
            int strike = worker.WorkEnergyCost(SkillId.UnarmedCombat, null, 3);
            worker.SpendWorkStamina(worker.Stamina - strike + .25d);
            Assert.That(worker.Energy, Is.EqualTo(strike), "HUD rounds fractional stamina up");
            Assert.That(worker.CanAffordWork(strike), Is.False);
            Assert.That(worker.Stamina, Is.EqualTo(strike - .25d));
            worker.RecoverStamina(1.125f, sitting: false);
            Assert.That(worker.CanAffordWork(strike), Is.True);
            worker.SpendWorkProgress(strike, 0, .25d);
            Assert.That(worker.CanAffordWork(strike), Is.False);
            worker.SpendWorkProgress(strike, .25d, 1d);
            Assert.That(worker.Stamina, Is.Zero);
            Assert.That(worker.CanAffordWork(strike), Is.False);
            Assert.That(worker.CanAffordWork(0), Is.True);
        }

        [Test]
        public void StaminaLostAfterWorkStartsDoesNotPreventCompletionOrGoNegative()
        {
            var worker = new VillageState();
            worker.SpendWorkStamina(worker.Stamina - 4d);
            Assert.That(worker.CanAffordWork(4), Is.True);
            worker.SpendWorkProgress(4, 0d, .25d);
            Assert.That(worker.Stamina, Is.EqualTo(3d));
            worker.SpendWorkStamina(3d);
            worker.SpendWorkProgress(4, .25d, 1d);
            Assert.That(worker.Stamina, Is.Zero);
            Assert.That(worker.CompleteGather(SkillId.Harvesting, ItemIds.Potato, 1, WorkOutcome.Success,
                _ => true, out _), Is.True);
            Assert.That(worker.CanAffordWork(4), Is.False);
        }

        [Test]
        public void RecoveryDelayAndFractionSurviveSavingAndRestMasterOnlyAffectsSitting()
        {
            var worker = new VillageState();
            worker.SpendWorkStamina(90.25d);
            worker.RecoverStamina(.5f, sitting: true);
            Assert.That(worker.Stamina, Is.EqualTo(9.75d));
            worker = VillageState.Restore(worker.Export());
            Assert.That(worker.Stamina, Is.EqualTo(9.75d));
            worker.RecoverStamina(.5f, sitting: false);
            Assert.That(worker.Stamina, Is.EqualTo(9.75d));
            worker.RecoverStamina(.5f, sitting: false);
            Assert.That(worker.Stamina, Is.EqualTo(10.75d));
            worker.RecoverStamina(.5f, sitting: true);
            Assert.That(worker.Stamina, Is.EqualTo(13.25d));

            Assert.That(worker.Inventory.TryAdd(ItemIds.RestMasterBook, 1), Is.True);
            Assert.That(worker.TryReadSkillBook(worker.Inventory.Entries.Single().Id), Is.True);
            worker.RecoverStamina(.5f, sitting: true);
            Assert.That(worker.Stamina, Is.EqualTo(16.25d));
            Assert.That(worker.LearnSkill(SkillId.RestMaster, 10), Is.True);
            worker.RecoverStamina(.5f, sitting: false);
            Assert.That(worker.Stamina, Is.EqualTo(17.25d));
            worker.RecoverStamina(.5f, sitting: true);
            Assert.That(worker.Stamina, Is.EqualTo(20.5d));

            worker.SpendWorkStamina(.5d);
            worker.RecoverStamina(.5f, sitting: true);
            Assert.That(worker.Stamina, Is.EqualTo(20d));
            worker.RecoverStamina(60f, sitting: true);
            Assert.That(worker.Stamina, Is.EqualTo(worker.StaminaLimit));
        }

        [Test]
        public void SaveRoundTripPreservesProgressAndInventory()
        {
            var state = Funded();
            state.TryBuy(ItemIds.Bag);
            state.TryAcceptJob();
            state.Inventory.TryAdd(ItemIds.Potato, 10);
            state.TryHarvest(2, false, out _);
            var restored = VillageState.Restore(state.Export(), state.Rules);
            Assert.That(restored.Gold, Is.EqualTo(state.Gold));
            Assert.That(restored.SkillRank, Is.EqualTo(state.SkillRank));
            Assert.That(restored.Job, Is.EqualTo(JobStatus.Active));
            Assert.That(restored.Inventory.Count(ItemIds.Potato), Is.EqualTo(10));
            Assert.That(restored.Inventory.Rows, Is.EqualTo(6));
            Assert.That(restored.Energy, Is.EqualTo(state.Energy));
        }

        [Test]
        public void CorruptSaveIsRejectedRatherThanGrantingInvalidState()
        {
            var save = new VillageState().Export();
            save.energy = -1;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save));
            save = new VillageState().Export();
            save.minute = float.NaN;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save));
            save = new VillageState().Export();
            save.schema--;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save));
            save.schema = VillageState.CurrentSaveSchema;
            save.clockVersion--;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save));
        }
    }
}
