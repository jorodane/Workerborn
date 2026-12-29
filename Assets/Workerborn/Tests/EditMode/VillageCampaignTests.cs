using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class VillageCampaignTests
    {
        private static VillageRules Rules()
        {
            var rules = PrototypeTestContent.Rules();
            rules.MinutesPerSecond = 1;
            rules.Foundation = new FarmFoundationRules
            {
                TimberItemId = ItemIds.Timber,
                DocumentItemId = ItemIds.TimberContract,
                TimberCount = 6,
                RewardAP = 2,
                RewardExperience = 36
            };
            return rules;
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void ConversationTurnsOnlyAfterASustainedLookOutsideTheHeadArc(float side)
        {
            var turn = new ConversationTurn();
            Assert.That(turn.ShouldStep(side * 44.9f, 2f), Is.False);
            Assert.That(turn.ShouldStep(side * 90f, .15f), Is.False);
            Assert.That(turn.ShouldStep(side * 43f, .01f), Is.False);
            Assert.That(turn.ShouldStep(side * 45f, .1f), Is.False);
            Assert.That(turn.ShouldStep(side * 45f, .1f), Is.True);
            Assert.That(turn.ShouldStep(0f, .01f), Is.False);
        }

        [Test]
        public void PlacementTapChoosesAdjacentGridAndHoldKeepsItsExactAngle()
        {
            var yaw = new PlacementRotation();
            yaw.Update(0, true, false, false, false);
            Assert.That(yaw.Yaw, Is.EqualTo(315));
            yaw.Update(1, false, true, false, true);
            yaw.Update(1.1, false, false, false, false);
            Assert.That(yaw.Yaw, Is.Zero);
            yaw.Update(2, false, true, false, true);
            yaw.Update(2.1, false, false, false, true);
            Assert.That(yaw.Yaw, Is.Zero);
            yaw.Update(2.5, false, false, false, true);
            Assert.That(yaw.Yaw, Is.EqualTo(27).Within(.01));
            yaw.Update(2.6, false, false, false, false);
            Assert.That(yaw.Yaw, Is.EqualTo(36).Within(.01));
            yaw.Update(3, false, true, false, false);
            Assert.That(yaw.Yaw, Is.EqualTo(45));
            yaw.Update(4, true, false, true, false);
            yaw.Update(4.4, false, false, false, false);
            yaw.Update(5, true, false, false, false);
            Assert.That(yaw.Yaw, Is.Zero);
        }

        [Test]
        public void CarryNeedsConsentFromThatPassengerInReachAndEitherSideCanEndIt()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            Assert.That(campaign.Connect("a", "하나", out var helper), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var passenger), Is.True);
            Assert.That(campaign.Connect("c", "셋", out var third), Is.True);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.False);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            Incarnate(campaign, "c");
            SessionAvatar Rider() => campaign.Avatars().Single(a => a.id == passenger.id);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, helper.id), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            Assert.That(campaign.RequestCarry("c", CarryRequest.Accept, helper.id), Is.False);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Decline, helper.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            campaign.Move("b", new SessionAvatar { x = 8, carrierId = helper.id });
            Assert.That(Rider().carrierId, Is.Null.Or.Empty);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.False);
            campaign.Move("b", new SessionAvatar { x = 1 });
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Offer, third.id), Is.False);
            Assert.That(campaign.RequestCarry("c", CarryRequest.Offer, helper.id), Is.False);
            campaign.Move("a", new SessionAvatar { x = 7, z = 3, yaw = 70 });
            campaign.Move("b", new SessionAvatar { x = 20 });
            var pose = Rider();
            Assert.That((pose.x, pose.z, pose.yaw, pose.carrierId), Is.EqualTo((7f, 3f, 70f, helper.id)));
            Assert.That(campaign.RequestCarry("b", CarryRequest.Release, null), Is.True);
            Assert.That(Rider().carrierId, Is.Null);
            var offsetX = Rider().x - 7f;
            var offsetZ = Rider().z - 3f;
            Assert.That(Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ), Is.EqualTo(.85f).Within(.01f));
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.True);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Release, null), Is.True);
            Assert.That(Rider().carrierId, Is.Null);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.True);
            campaign.Disconnect("a");
            Assert.That(Rider().carrierId, Is.Null);
        }

        [TestCase("a")]
        [TestCase("b")]
        public void BothRidersFindOpenGroundIfTheSpaceBehindIsBlocked(string releaseBy)
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            campaign.Connect("a", "하나", out var helper);
            campaign.Connect("b", "둘", out var passenger);
            campaign.Connect("c", "셋", out _);
            foreach (var id in new[] { "a", "b", "c" }) Incarnate(campaign, id);
            campaign.Move("c", new SessionAvatar { x = 1 });
            campaign.ConfigureMounts(Array.Empty<(MountSave, float)>(), (x, z) => Math.Abs(x) > .8f && Math.Abs(z) < .25f);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.True);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, new CarryLanding(1f, 0, 0, 0)), Is.False);
            Assert.That(campaign.RequestCarry(releaseBy, CarryRequest.Release, null), Is.True);
            var rider = campaign.Avatars().Single(a => a.id == passenger.id);
            Assert.That(rider.carrierId, Is.Null.Or.Empty);
            Assert.That(rider.x, Is.InRange(-CarryLanding.MaxDistance, -.8f));
            Assert.That(Math.Abs(rider.z), Is.LessThan(.25f));
        }

        [Test]
        public void CarrierWaitsForSpaceButPassengerMayStillDismount()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            campaign.Connect("a", "하나", out var helper);
            campaign.Connect("b", "둘", out var passenger);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            campaign.ConfigureMounts(Array.Empty<(MountSave, float)>(), (_, _) => false);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.True);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Release, null), Is.False);
            Assert.That(campaign.Avatars().Single(a => a.id == passenger.id).carrierId, Is.EqualTo(helper.id));
            Assert.That(campaign.RequestCarry("b", CarryRequest.Release, null), Is.True);
            Assert.That(campaign.Avatars().Single(a => a.id == passenger.id).carrierId, Is.Null.Or.Empty);
        }

        [Test]
        public void OnlyTheCurrentCarrierCanChooseNearbyGroundAndYawForLanding()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            campaign.Connect("a", "하나", out var helper);
            campaign.Connect("b", "둘", out var passenger);
            campaign.Connect("c", "셋", out var stranger);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            Incarnate(campaign, "c");
            campaign.ConfigureMounts(Array.Empty<(MountSave, float)>(), (x, z) => z >= 0f);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Accept, helper.id), Is.True);

            var site = new CarryLanding(.8f, 0, .4f, 64.5f);
            Assert.That(campaign.RequestCarry("c", CarryRequest.Place, passenger.id, site), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, stranger.id, site), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, new CarryLanding(3, 0, 0, 0)), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, new CarryLanding(0, 2, 0, 0)), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, new CarryLanding(0, 0, -.5f, 0)), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, new CarryLanding(1, 0, 0, float.NaN)), Is.False);
            Assert.That(campaign.Avatars().Single(a => a.id == passenger.id).carrierId, Is.EqualTo(helper.id));
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, site), Is.True);
            var landed = campaign.Avatars().Single(a => a.id == passenger.id);
            Assert.That(landed.carrierId, Is.Null);
            Assert.That((landed.x, landed.y, landed.z, landed.yaw), Is.EqualTo((.8f, 0f, .4f, 64.5f)));
            Assert.That(campaign.RequestCarry("a", CarryRequest.Place, passenger.id, site), Is.False);
        }

        [Test]
        public void OnlyACollapsedPassengerCanBePickedUpWithoutAnAnswer()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            campaign.Connect("a", "하나", out var helper);
            campaign.Connect("b", "둘", out var passenger);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            campaign.Move("b", new SessionAvatar { restPose = (int)WorkerRestPose.LieDown });
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.False);
            campaign.Move("b", new SessionAvatar { restPose = (int)WorkerRestPose.Collapse });
            Assert.That(campaign.RequestCarry("b", CarryRequest.Offer, helper.id), Is.False);
            Assert.That(campaign.RequestCarry("a", CarryRequest.Offer, passenger.id), Is.True);
            var rider = campaign.Avatars().Single(a => a.id == passenger.id);
            Assert.That(rider.carrierId, Is.EqualTo(helper.id));
            Assert.That(rider.carryOffer, Is.Null.Or.Empty);
            Assert.That(campaign.RequestCarry("b", CarryRequest.Release, null), Is.True);
            Assert.That(campaign.Avatars().Single(a => a.id == passenger.id).carrierId, Is.Null.Or.Empty);
        }

        [Test]
        public void LegacyWorldAndWalletUseTheSameCoinUnitAfterEachReload()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0, 0);
            Assert.That(campaign.Connect("one", "A", out var profile), Is.True);
            Incarnate(campaign, "one");
            var record = campaign.Export();
            record.world.goldUnit = 0;
            record.world.donatedGold = 25;
            var character = record.profiles.Single().character;
            character.goldUnit = 0;
            var bag = new GridInventory(character.inventoryColumns, character.inventoryRows);
            Assert.That(bag.TryAdd(ItemIds.Gold, 1000), Is.True);
            character.inventory = bag.Export();
            character.pendingPurchase = new CursorItemSave { itemId = ItemIds.Gold, quantity = 7, splitFromInventory = true };
            character.drops = new[] { new GroundDropSave { itemId = ItemIds.Gold, quantity = 9 } };
            character.characters = new[] { new CharacterSave { inventory = bag.Export() } };
            for (int round = 0; round < 2; round++)
            {
                campaign = new VillageCampaign(rules, Sites, 0, 0, record);
                record = campaign.Export();
                var saved = record.profiles.Single().character;
                Assert.That(saved.donatedGold, Is.EqualTo(2500));
                Assert.That(record.world.donatedGold, Is.EqualTo(2500));
                Assert.That(saved.inventory.Single().quantity, Is.EqualTo(100000));
                Assert.That(saved.characters.Single().inventory.Single().quantity, Is.EqualTo(100000));
                Assert.That(saved.pendingPurchase.quantity, Is.EqualTo(700));
                Assert.That(saved.drops.Single().quantity, Is.EqualTo(900));
                Assert.That(saved.goldUnit, Is.EqualTo(100));
            }
        }

        [Test]
        public void MissingGarmentStaysInStorageAcrossReconnectionWithoutAllowingUnknownLiveEquipment()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0, 0);
            Assert.That(campaign.Connect("one", "A", out var profile), Is.True);
            Incarnate(campaign, "one");
            var missing = new EquipmentEntrySave { itemId = "traveler_trousers", slot = EquipmentSlot.Legs, condition = new EquipmentCondition(41) };
            var axe = new EquipmentEntrySave { itemId = ItemIds.Axe, slot = EquipmentSlot.MainHand, condition = new EquipmentCondition(57) };
            profile.character.equipment = new[] { missing, axe };
            var stored = campaign.Export();
            var reopened = new VillageCampaign(rules, Sites, 0, 0, stored);
            Assert.That(reopened.Connect("one", "A", out var live), Is.True);
            var character = VillageState.Restore(live.character, rules);
            Assert.That(character.Equipment.ContainsKey(EquipmentSlot.Legs), Is.False);
            Assert.That(character.EquippedCondition(EquipmentSlot.MainHand).durability, Is.EqualTo(57));
            var bad = character.Export();
            bad.equipment = new[] { missing };
            Assert.That(reopened.Checkpoint("one", bad), Is.False);
            reopened.StoreSolo("one", character.ExportWorld(), character.Export());
            var resaved = reopened.Export();
            Assert.That(resaved.worldId, Is.EqualTo(stored.worldId));
            var retained = resaved.profiles.Single().unavailableEquipment.Single();
            Assert.That(retained.itemId, Is.EqualTo(missing.itemId));
            Assert.That(retained.condition.durability, Is.EqualTo(41));
            resaved.profiles.Single().character.equipment = new[] { axe, axe };
            Assert.Throws<ArgumentException>(() => new VillageCampaign(rules, Sites, 0, 0, resaved));
        }

        [Test]
        public void RestoringSeparateProfileAndWorldClocksKeepsFoodWithoutAcceptingFutureCheckpoints()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, 0f);
            Assert.That(campaign.Connect("local", "A", out var player), Is.True);
            var record = campaign.Export();
            var save = player.character;
            VillageCalendar.FromClock(record.world.Clock + 2, out save.day, out save.minute);
            save.nutritionAt = VillageCalendar.Clock(save.day, save.minute);
            save.nourishment = .42d;
            save.fullness = 24d;

            var restored = new VillageCampaign(rules, Sites, 0f, 0f, record);
            Assert.That(restored.Connect("local", "A", out var loaded), Is.True);
            Assert.That(loaded.character.nutritionAt, Is.EqualTo(record.world.Clock));
            Assert.That(loaded.character.fullness, Is.EqualTo(24d));
            Assert.That(loaded.character.nourishment, Is.EqualTo(.42d));

            var checkpoint = VillageState.Restore(loaded.character, rules).Export();
            VillageCalendar.FromClock(record.world.Clock + 2, out checkpoint.day, out checkpoint.minute);
            checkpoint.nutritionAt = VillageCalendar.Clock(checkpoint.day, checkpoint.minute);
            Assert.That(restored.Checkpoint("local", checkpoint), Is.False);
            Assert.That(loaded.character.nutritionAt, Is.EqualTo(record.world.Clock));
            save.nutritionAt = record.world.Clock + 2;
            Assert.Throws<ArgumentException>(() => new VillageCampaign(rules, Sites, 0f, 0f, record));
        }

        [Test]
        public void ASharedStageChangeClearsOtherPlayersClockConditions()
        {
            var rules = Rules();
            rules.ClockPauseConditions.Add(state => !state.AwaitingIncarnation &&
                state.FoundationStage == FarmFoundationStage.WaitingForContract);
            var campaign = new VillageCampaign(rules, Sites, 0, 0);
            Assert.That(campaign.Connect("a", "하나", out _), Is.True);
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            const long now = 100_000;
            var draft = new GroundDropSave { itemId = ItemIds.Potato, quantity = 1 };
            Assert.That(campaign.TryPublishGatheredDrops("b", campaign.Profile("b").character, new[] { draft }, now, out var drops), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.AcceptFoundation, null, 1, true, out _), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            // The next inventory-only update must not restore the previous shared stage.
            Assert.That(campaign.TryCollectGroundDrop("b", drops[0].id, now, out _, out _), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
        }

        [Test]
        public void HomeBedsKeepUniqueOwnersAcrossCheckpointAndReload()
        {
            var rules = Rules();
            const string room = "camp/room";
            string residentBed = VillageBedId("resident"), first = VillageBedId("first"), second = VillageBedId("second");
            rules.HomeBeds.Add(residentBed, new HomeBedRule(residentBed, room, null, null, "npc:resident", false));
            rules.HomeBeds.Add(first, new HomeBedRule(first, room, null, null, null, true));
            rules.HomeBeds.Add(second, new HomeBedRule(second, room, null, null, null, false));
            var campaign = new VillageCampaign(rules, Sites, 0f, 0f);
            Assert.That(campaign.Connect("a", "하나", out var sender), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var visitor), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");

            var inside = sender.character;
            inside.interior.id = room;
            Assert.That(campaign.Checkpoint("a", inside), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.ClaimHomeBed, residentBed, 0, false, out _), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.ClaimHomeBed, first, 0, false, out _), Is.True);
            Assert.That(campaign.Perform("b", CampaignAction.ClaimHomeBed, second, 0, false, out _), Is.False);
            var otherInside = visitor.character;
            otherInside.interior.id = room;
            otherInside.homeBedClaims = new[] { new HomeBedClaim { bedId = first, ownerId = visitor.id } };
            Assert.That(campaign.Checkpoint("b", otherInside), Is.True);
            Assert.That(campaign.Perform("b", CampaignAction.ClaimHomeBed, first, 0, false, out _), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.ClaimHomeBed, second, 0, false, out _), Is.True);

            var restored = new VillageCampaign(rules, Sites, 0f, 0f, campaign.Export());
            var state = VillageState.Restore(restored.Profile("a").character, rules);
            Assert.That(state.HomeBedFor(sender.id)?.Id, Is.EqualTo(second));
            Assert.That(state.HomeBedFor("npc:resident")?.Id, Is.EqualTo(residentBed));
            Assert.That(state.AssignAutomaticHomeBed(visitor.id, visitor.name), Is.True);
            Assert.That(state.HomeBedFor(visitor.id)?.Id, Is.EqualTo(first));

            static string VillageBedId(string slot) => room + "/bed/" + slot;
        }

        [Test]
        public void PeerHandoffUsesBothFreshInventoriesAndConservesTheHeldStack()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, 0f);
            Assert.That(campaign.Connect("a", "하나", out var sender), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var receiver), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            var giver = VillageState.Restore(sender.character, rules);
            var target = VillageState.Restore(receiver.character, rules);
            Assert.That(giver.Inventory.TryAdd(ItemIds.Potato, 6), Is.True);
            // Not previously checkpointed by the recipient: the gift must preserve it.
            Assert.That(target.Inventory.TryAdd(ItemIds.Branch, 4), Is.True);
            var stack = giver.Inventory.Entries.Single(item => item.ItemId == ItemIds.Potato);
            Assert.That(giver.TrySplitStack(stack.Id, 5), Is.True);
            var sourceSave = giver.Export();
            sourceSave.facilityStocks = new[] { new FacilityStockSave { id = "stock/food",
                items = new[] { new FacilityStockItemSave { itemId = ItemIds.Potato, quantity = 7 } } } };
            var targetSave = target.Export();
            Assert.That(campaign.TryHandoffItem("a", sourceSave, "b", targetSave, 0, out var receipt, out _), Is.True);
            Assert.That(receipt.quantity, Is.EqualTo(5));
            Assert.That(receipt.giver, Is.EqualTo(sender.id));
            Assert.That(receipt.recipient, Is.EqualTo(receiver.id));
            giver = VillageState.Restore(sender.character, rules);
            target = VillageState.Restore(receiver.character, rules);
            Assert.That(giver.CursorItem, Is.Null);
            Assert.That(giver.Inventory.Count(ItemIds.Potato), Is.EqualTo(1));
            Assert.That(target.Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
            Assert.That(target.Inventory.Count(ItemIds.Branch), Is.EqualTo(4));
            Assert.That(sender.character.facilityStocks.Single().items.Single().quantity, Is.EqualTo(7));
            var reloaded = new VillageCampaign(rules, Sites, 0f, 0f, campaign.Export());
            Assert.That(VillageState.Restore(reloaded.Profile("b").character, rules).Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
        }

        [Test]
        public void PeerHandoffRejectsOtherRoomsOutOfReachAndDisconnectedRecipients()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, 0f);
            Assert.That(campaign.Connect("a", "하나", out var sender), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var receiver), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            var giver = VillageState.Restore(sender.character, rules);
            Assert.That(giver.Inventory.TryAdd(ItemIds.Potato, 5), Is.True);
            var sourceSave = giver.Export();
            var targetSave = VillageState.Restore(receiver.character, rules).Export();
            int id = giver.Inventory.Entries.Single(item => item.ItemId == ItemIds.Potato).Id;
            targetSave.playerX = sourceSave.playerX + 10f;
            Assert.That(campaign.TryHandoffItem("a", sourceSave, "b", targetSave, id, out _, out _), Is.False);
            targetSave.playerX = sourceSave.playerX;
            targetSave.interior.id = "another-room";
            Assert.That(campaign.TryHandoffItem("a", sourceSave, "b", targetSave, id, out _, out _), Is.False);
            targetSave.interior = default;
            campaign.Disconnect("b");
            Assert.That(campaign.TryHandoffItem("a", sourceSave, "b", targetSave, id, out _, out _), Is.False);
            Assert.That(VillageState.Restore(sender.character, rules).Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
            Assert.That(VillageState.Restore(receiver.character, rules).Inventory.Count(ItemIds.Potato), Is.Zero);
        }

        [Test]
        public void PlayerConversationsShareLinesOnlyWithParticipantsOrAfterAnExplicitShare()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            Assert.That(campaign.Connect("a", "하나", out var speaker), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var listener), Is.True);
            Assert.That(campaign.Connect("c", "셋", out _), Is.True);
            campaign.Move("b", new SessionAvatar { x = 8f });
            Assert.That(campaign.ChangeConversation("a", ConversationCommand.Start, listener.id, null, false), Is.False);
            campaign.Move("b", new SessionAvatar { x = 1f });
            Assert.That(campaign.ChangeConversation("a", ConversationCommand.Start, listener.id, null, false), Is.True);
            var visible = campaign.ConversationsFor("c").Single();
            Assert.That((visible.initiator, visible.recipient), Is.EqualTo((speaker.id, listener.id)));
            Assert.That(visible.shared, Is.False);
            string id = visible.id;

            Assert.That(campaign.ChangeConversation("b", ConversationCommand.Speak, id, "둘만의 이야기", false), Is.True);
            Assert.That(campaign.ConversationsFor("a").Single().line, Is.EqualTo("둘만의 이야기"));
            Assert.That(campaign.ConversationsFor("a").Single().speaker, Is.EqualTo(listener.name));
            Assert.That(campaign.ConversationsFor("a").Single().speakerId, Is.EqualTo(listener.id));
            Assert.That(campaign.ConversationsFor("c").Single().line, Is.Null);
            Assert.That(campaign.ConversationsFor("c").Single().speaker, Is.Null);
            Assert.That(campaign.ConversationsFor("c").Single().speakerId, Is.Null);
            Assert.That(campaign.ChangeConversation("c", ConversationCommand.Share, id, null, true), Is.False);
            Assert.That(campaign.ChangeConversation("a", ConversationCommand.Share, id, null, true), Is.True);
            Assert.That(campaign.ConversationsFor("c").Single().line, Is.EqualTo("둘만의 이야기"));
            Assert.That(campaign.ChangeConversation("a", ConversationCommand.Speak, id, "응", false), Is.True);
            Assert.That(campaign.ConversationsFor("b").Single().speakerId, Is.EqualTo(speaker.id));
            Assert.That(campaign.ChangeConversation("b", ConversationCommand.Share, id, null, false), Is.True);
            Assert.That(campaign.ConversationsFor("c").Single().line, Is.Null);

            campaign.Disconnect("b");
            Assert.That(campaign.ConversationsFor("a"), Is.Empty);
            Assert.That(campaign.ConversationsFor("c"), Is.Empty);
        }

        [Test]
        public void PrivateNpcScenesPublishTheReceiverWithoutDialogueShopStockOrFunds()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, 0f);
            Assert.That(campaign.Connect("a", "하나", out var player), Is.True);
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            var stock = new GridInventory(8, 8);
            Assert.That(stock.TryAdd(ItemIds.Bread, 1), Is.True);
            var request = new ConversationSnapshot
            {
                id = Guid.NewGuid().ToString("N"), initiator = player.id, recipient = "npc/noah",
                recipientName = "노아", storyLocked = true, shared = true, line = "숨겨진 내용",
                window = ConversationWindow.MerchantShop, stock = stock.Export(), gold = 50
            };
            campaign.PublishNpcConversations("a", new[] { request });
            var visible = campaign.ConversationsFor("b").Single();
            Assert.That(visible.recipient, Is.EqualTo("npc/noah"));
            Assert.That(visible.storyLocked, Is.True);
            Assert.That(visible.shared, Is.False);
            Assert.That(visible.line, Is.Null);
            Assert.That(visible.stock, Is.Null);
            Assert.That(visible.window, Is.EqualTo(ConversationWindow.Dialogue));
            Assert.That(visible.gold, Is.Zero);

            request.storyLocked = false;
            var incoming = new ConversationSnapshot
            {
                id = Guid.NewGuid().ToString("N"), initiator = "npc/mira", recipient = player.id,
                initiatorName = "미라", shared = true, line = "이 물건을 볼게요.", window = ConversationWindow.PersonalShop
            };
            campaign.PublishNpcConversations("a", new[] { request, incoming });
            Assert.That(campaign.ConversationsFor("b").Select(conversation => conversation.recipient),
                Is.EquivalentTo(new[] { "npc/noah", player.id }));
            campaign.PublishNpcConversations("a", new[] { request });
            visible = campaign.ConversationsFor("b").Single();
            Assert.That(visible.shared, Is.True);
            Assert.That(visible.stock.Single().itemId, Is.EqualTo(ItemIds.Bread));
            Assert.That(visible.window, Is.EqualTo(ConversationWindow.MerchantShop));
        }

        [Test]
        public void MountsCanOnlyHaveOneRiderAndSaveWhereTheyWereLeft()
        {
            const string horseId = "horse";
            var campaign = new VillageCampaign(Rules(), Sites, 0f, -4.4f);
            Configure(campaign);
            Assert.That(campaign.Connect("a", "하나", out var first), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var second), Is.True);
            Assert.That(campaign.TryChangeMount("a", horseId, out _), Is.False);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            first.character.playerX = 3f;
            Assert.That(campaign.TryChangeMount("a", horseId, out _), Is.False);
            first.character.playerX = 0f;
            Assert.That(campaign.TryChangeMount("a", horseId, out _), Is.True);
            Assert.That(campaign.TryChangeMount("b", horseId, out _), Is.False);
            Assert.That(campaign.Mounts().Single().rider, Is.EqualTo(first.id));

            campaign.Move("b", new SessionAvatar { x = 8f, z = -4.4f, mountId = horseId });
            Assert.That(campaign.Mounts().Single().x, Is.Zero);
            campaign.Move("a", new SessionAvatar { x = 6f, z = -3f, yaw = 80f, mountId = horseId });
            Assert.That(campaign.Mounts().Single().x, Is.EqualTo(6f));
            first.character.playerX = 6.2f;
            first.character.playerZ = -3f;
            first.character.yaw = 80f;
            Assert.That(campaign.TryChangeMount("a", null, out _), Is.True);
            Assert.That(campaign.Mounts().Single().rider, Is.Null);
            Assert.That(campaign.TryChangeMount("b", horseId, out _), Is.False);
            second.character.playerX = 6.2f;
            second.character.playerZ = -3f;
            Assert.That(campaign.TryChangeMount("b", horseId, out _), Is.True);
            campaign.Move("b", new SessionAvatar { x = 7f, z = -2.5f, yaw = 95f, mountId = horseId });
            var save = campaign.Export();
            Assert.That(campaign.Mounts().Single().rider, Is.EqualTo(second.id));
            Assert.That(save.mounts.Single().rider, Is.Null);
            campaign.Disconnect("b");
            Assert.That(campaign.Mounts().Single().rider, Is.Null);
            campaign = new VillageCampaign(Rules(), Sites, 0f, -4.4f, save);
            Configure(campaign);
            var restored = campaign.Mounts().Single();
            Assert.That(restored.rider, Is.Null);
            Assert.That(restored.x, Is.EqualTo(7f));
            Assert.That(restored.z, Is.EqualTo(-2.5f));
            Assert.That(restored.yaw, Is.EqualTo(95f));

            static void Configure(VillageCampaign world) => world.ConfigureMounts(
                new[] { (new MountSave { id = horseId, z = -4.4f }, 2f) },
                (x, z) => Math.Abs(x) < 25f && Math.Abs(z) < 25f);
        }

        [Test]
        public void EachMountKeepsItsOwnRiderAndBoardingDistance()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 0f, -4.4f);
            campaign.ConfigureMounts(new[]
            {
                (new MountSave { id = "mount-a", x = 2f, z = -4.4f }, 1f),
                (new MountSave { id = "mount-b", x = -2f, z = -4.4f }, 3f)
            }, (x, z) => Math.Abs(x) < 25f && Math.Abs(z) < 25f);
            Assert.That(campaign.Connect("a", "하나", out var first), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var second), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");

            Assert.That(campaign.TryChangeMount("a", "mount-a", out _), Is.False);
            Assert.That(campaign.TryChangeMount("a", "mount-b", out _), Is.True);
            second.character.playerX = 2f;
            Assert.That(campaign.TryChangeMount("b", "mount-a", out _), Is.True);
            Assert.That(campaign.Mounts().Single(row => row.id == "mount-a").rider, Is.EqualTo(second.id));
            Assert.That(campaign.Mounts().Single(row => row.id == "mount-b").rider, Is.EqualTo(first.id));
        }

        [Test]
        public void GroundOwnershipSurvivesWorldReloadAndOnlyOnePlayerCanClaimTheDrop()
        {
            const long now = 100_000;
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, -4.4f);
            Assert.That(campaign.Connect("a", "하나", out var owner), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var other), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            StockResources(campaign, rules, ItemIds.Potato, 5);
            var entry = VillageState.Restore(owner.character, rules).Inventory.Entries.Single();
            var draft = new GroundDropSave { itemId = entry.ItemId, quantity = entry.Quantity, x = 0f, z = -4.4f, ownerId = other.id };

            Assert.That(campaign.TryPlaceGroundDrop("a", entry.Id, draft, now, out var placed, out _), Is.True);
            Assert.That(placed.ownerId, Is.EqualTo(owner.id));
            Assert.That(campaign.TryCollectGroundDrop("b", placed.id, now + 59_999, out _, out _), Is.False);
            Assert.That(campaign.TryCollectGroundDrop("a", placed.id, now, out int collected, out _), Is.True);
            Assert.That(collected, Is.EqualTo(5));
            entry = VillageState.Restore(owner.character, rules).Inventory.Entries.Single();
            Assert.That(campaign.TryPlaceGroundDrop("a", entry.Id, draft, now, out placed, out _), Is.True);

            campaign = new VillageCampaign(rules, Sites, 0f, -4.4f, campaign.Export());
            Assert.That(campaign.Connect("a", "하나", out owner), Is.True);
            Assert.That(campaign.Connect("b", "둘", out other), Is.True);
            Assert.That(campaign.TryCollectGroundDrop("b", placed.id, now + 59_999, out _, out _), Is.False);
            Assert.That(campaign.TryCollectGroundDrop("b", placed.id, now + 60_000, out collected, out _), Is.True);
            Assert.That(collected, Is.EqualTo(5));
            Assert.That(campaign.TryCollectGroundDrop("a", placed.id, now + 60_001, out _, out _), Is.False);
            Assert.That(VillageState.Restore(owner.character, rules).Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(VillageState.Restore(other.character, rules).Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
        }

        [Test]
        public void AutomaticHarvestPickupUsesNearbyLandedQuantitiesAtTheLearnedRate()
        {
            const long now = 100_000;
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, -4.4f);
            Assert.That(campaign.Connect("a", "하나", out var owner), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var other), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            VillageState Learn(CampaignProfile profile, int rank)
            {
                var state = VillageState.Restore(profile.character, rules);
                state.LearnSkill(SkillId.HarvestAcquisition, rank);
                Assert.That(campaign.Checkpoint(profile.identity, state.Export()), Is.True);
                return state;
            }
            var state = Learn(owner, 1);
            Learn(other, 0);
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, 4), Is.True);
            Assert.That(campaign.Checkpoint("a", state.Export()), Is.True);
            var manual = new GroundDropSave { itemId = ItemIds.Potato, z = -4.4f, quantity = 4, harvestYield = true };
            Assert.That(campaign.TryPlaceGroundDrop("a", state.Inventory.Entries.Single().Id, manual, now, out var discarded, out _), Is.True);
            var drafts = new[]
            {
                new GroundDropSave { itemId = ItemIds.Potato, z = -4.4f, quantity = 5, flightMilliseconds = 480 },
                new GroundDropSave { itemId = ItemIds.Potato, x = 3f, z = -4.4f, quantity = 5 },
                new GroundDropSave { itemId = ItemIds.Potato, x = -1f, z = -4.4f, quantity = 3 }
            };
            Assert.That(campaign.TryPublishGatheredDrops("a", owner.character, drafts, now, out var drops), Is.True);
            var ids = new[] { discarded.id, drops[1].id, drops[0].id };
            Assert.That(campaign.CollectAutomaticHarvests("a", owner.character, ids, now + 479), Is.Empty);
            Assert.That(campaign.CollectAutomaticHarvests("b", other.character, ids, now + 480), Is.Empty);

            var result = campaign.CollectAutomaticHarvests("a", owner.character, ids, now + 480).Single();
            Assert.That(result.id, Is.EqualTo(drops[0].id));
            Assert.That(result.quantity, Is.EqualTo(2));
            Assert.That(result.remaining, Is.EqualTo(3));
            Assert.That(campaign.CollectAutomaticHarvests("a", owner.character, ids, now + 1_479), Is.Empty);
            Assert.That(campaign.CollectAutomaticHarvests("a", owner.character, ids, now + 1_480).Single().quantity, Is.EqualTo(2));
            Assert.That(campaign.TryCollectGroundDrop("a", drops[0].id, now + 1_481, out int manualQuantity, out _), Is.True);
            Assert.That(manualQuantity, Is.EqualTo(1));
            Assert.That(VillageState.Restore(owner.character, rules).Inventory.Count(ItemIds.Potato), Is.EqualTo(5));
            Assert.That(discarded.quantity, Is.EqualTo(4));

            campaign.ReleaseExpiredDrops(now + GroundDropSave.ReservationMilliseconds, null);
            var publicPiles = new[] { discarded.id, drops[2].id };
            result = campaign.CollectAutomaticHarvests("b", other.character, publicPiles, now + GroundDropSave.ReservationMilliseconds).Single();
            Assert.That(result.id, Is.EqualTo(drops[2].id));
            Assert.That(result.quantity, Is.EqualTo(1));
            Assert.That(result.remaining, Is.EqualTo(2));
            Assert.That(discarded.quantity, Is.EqualTo(4));
        }

        [Test]
        public void FellingDropsUseTheAuthoritativeCrownAndPreserveTheOriginalOwner()
        {
            const long now = 100_000;
            var rules = Rules();
            var site = new TimberSite("pine", default, ItemIds.Axe, 1, 2.2f, 1f, 0f, .44f, 7f, .19f,
                new[] { new TreeProduct(ItemIds.Branch, 1, 1) });
            var campaign = new VillageCampaign(rules, Sites, 0f, -1f);
            Assert.That(campaign.Connect("a", "하나", out var owner), Is.True);
            Incarnate(campaign, "a");
            var state = VillageState.Restore(owner.character, rules);
            state.LearnSkill(SkillId.HarvestAcquisition, SkillProgression.MaxRank);
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(state.TryEquip(state.Inventory.Entries.Single().Id), Is.True);
            campaign.ConfigureTimber(new[] { site }, _ => true, _ => 0f, () => 0f);
            var order = new TimberOrder { action = TimberAction.Fell, target = site.Id };
            var checkpoint = state.Export();
            checkpoint.CopyPoseAndAction(owner.character);
            for (int hit = 1; hit < 20; hit++)
            {
                Assert.That(campaign.PerformTimber("a", checkpoint, order, now, null, out _, out _, out _, out int cut),
                    Is.EqualTo(TimberResult.InProgress));
                Assert.That(cut, Is.EqualTo(hit * 500));
            }
            Assert.That(campaign.PerformTimber("a", checkpoint, order, now, null, out var message, out var drops, out var acquired, out _),
                Is.EqualTo(TimberResult.Succeeded), message);
            Assert.That(drops, Is.Empty);
            Assert.That(acquired, Is.Null);
            Assert.That(campaign.SharedGroundDrops, Is.Empty);

            var impact = TimberPose.AtTilt(new TimberPoint(4f, .7f), 1.2f, -35f, 61f);
            Assert.That(campaign.LandTimberTrunk(site.Id, impact, now, out drops), Is.True);
            Assert.That(campaign.Woodland.trees.Single().falling, Is.True);
            var drop = drops.Single();
            var crown = impact.ShiftAlongTrunk(site.Section(TimberPart.Trunk).Length * .25f);
            Assert.That(drop.itemId, Is.EqualTo(ItemIds.Branch));
            Assert.That(drop.ownerId, Is.EqualTo(owner.id));
            Assert.That(drop.originX, Is.EqualTo(crown.point.x).Within(.001f));
            Assert.That(drop.originZ, Is.EqualTo(crown.point.z).Within(.001f));
            Assert.That(drop.originY, Is.GreaterThan(crown.height));
            campaign = new VillageCampaign(rules, Sites, 0f, -1f, campaign.Export());
            Assert.That(campaign.Connect("a", "하나", out owner), Is.True);
            campaign.ConfigureTimber(new[] { site }, _ => true, _ => 0f, () => .99f);
            Assert.That(campaign.Woodland.trees.Single().falling, Is.False);
            Assert.That(campaign.Woodland.trees.Single().restingPose, Is.EqualTo(impact));
            Assert.That(campaign.LandTimberTrunk(site.Id, impact, now, out _), Is.False);
            Assert.That(campaign.ReleaseTimberCrownDrops(now), Is.Empty);
            Assert.That(campaign.SharedGroundDrops.Single().id, Is.EqualTo(drop.id));
            Assert.That(campaign.SharedGroundDrops.Single().hasDropOrigin, Is.False);
            Assert.That(campaign.CollectAutomaticHarvests("a", owner.character, new[] { drop.id }, now + drop.flightMilliseconds - 1), Is.Empty);
            Assert.That(campaign.CollectAutomaticHarvests("a", owner.character, new[] { drop.id }, now + drop.flightMilliseconds).Single().quantity, Is.EqualTo(1));
            Assert.That(campaign.SharedGroundDrops, Is.Empty);
        }

        [Test]
        public void ASelectedSoloWorldExportsTheLatestWoodlandSnapshot()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, -1f);
            Assert.That(campaign.Connect("solo", "일꾼", out var player), Is.True);
            Incarnate(campaign, "solo");
            var save = player.character;
            var earlier = new WoodlandSave { revision = 8 };
            save.woodland = earlier;
            campaign.StoreSolo("solo", campaign.World, save);

            var latest = new WoodlandSave { revision = 9 };
            save.woodland = latest;
            campaign.StoreSolo("solo", campaign.World, save);
            var stored = campaign.Export();
            Assert.That(stored.woodland, Is.SameAs(latest));
            Assert.That(stored.profiles.Single().character.woodland, Is.SameAs(latest));
            Assert.That(new VillageCampaign(rules, Sites, 0f, -1f, stored).Woodland, Is.SameAs(latest));
        }

        [Test]
        public void DroppedEquipmentKeepsItsConditionAndDoesNotMergeWithNewEquipment()
        {
            const long now = 100_000;
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, -4.4f);
            Assert.That(campaign.Connect("a", "하나", out var owner), Is.True);
            Assert.That(campaign.Connect("b", "둘", out var buyer), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");
            var state = VillageState.Restore(owner.character, rules);
            var condition = new EquipmentCondition(7, 62);
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1, condition), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(campaign.Checkpoint("a", state.Export()), Is.True);

            var draft = new GroundDropSave { itemId = ItemIds.Axe, z = -4.4f };
            var axe = state.Inventory.Entries.First();
            Assert.That(campaign.TryPlaceGroundDrop("a", axe.Id, draft, now, out var wornDrop, out _), Is.True);
            Assert.That(wornDrop.condition, Is.EqualTo(condition));
            Assert.That(campaign.TryPlaceGroundDrop("a", state.Inventory.Entries.Last().Id, draft, now, out _, out _), Is.True);
            campaign = new VillageCampaign(rules, Sites, 0f, -4.4f, campaign.Export());
            Assert.That(campaign.Connect("b", "둘", out buyer), Is.True);
            campaign.ReleaseExpiredDrops(now + 60_000, null);
            Assert.That(campaign.SharedGroundDrops.Count(), Is.EqualTo(2));
            Assert.That(campaign.TryCollectGroundDrop("b", wornDrop.id, now + 60_000, out _, out _), Is.True);
            Assert.That(VillageState.Restore(buyer.character, rules).Inventory.Entries.Single().Condition, Is.EqualTo(condition));
        }

        [Test]
        public void OnlyReleasedNearbyItemsOfTheSameKindMergeAndTheRemainderStaysOnTheGround()
        {
            const long now = 100_000;
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, -4.4f);
            Assert.That(campaign.Connect("a", "하나", out var owner), Is.True);
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            Incarnate(campaign, "a");
            Incarnate(campaign, "b");

            var samePosition = new InteriorPositionSave { id = "inn", localX = 0f, localZ = -4.4f };
            var drafts = new[]
            {
                new GroundDropSave { itemId = ItemIds.Potato, quantity = 50, x = 0f, z = -4.4f },
                new GroundDropSave { itemId = ItemIds.Potato, quantity = 10, x = 2.05f, z = -4.4f },
                new GroundDropSave { itemId = ItemIds.Bread, quantity = 5, x = 0f, z = -4.4f },
                new GroundDropSave { itemId = ItemIds.Potato, quantity = 32, x = 0f, z = -4.4f, interior = samePosition }
            };
            Assert.That(campaign.TryPublishGatheredDrops("a", owner.character, drafts, now, out var drops), Is.True);
            var late = new GroundDropSave { itemId = ItemIds.Potato, quantity = 75, x = -1.3f, z = -4.4f };
            Assert.That(campaign.TryPublishGatheredDrops("b", campaign.Profile("b").character, new[] { late }, now + 1_000, out var lateDrops), Is.True);

            campaign.ReleaseExpiredDrops(now + 60_000, null);
            Assert.That(campaign.SharedGroundDrops.Count(), Is.EqualTo(5));
            Assert.That(drops[0].quantity, Is.EqualTo(50));
            var changes = new List<string>();
            campaign.ReleaseExpiredDrops(now + 61_000, changes.Add);
            Assert.That(changes, Is.EquivalentTo(new[] { drops[0].id, lateDrops[0].id }));
            Assert.That(campaign.SharedGroundDrops.Select(drop => drop.quantity), Is.EquivalentTo(new[] { 125, 10, 5, 32 }));
            Assert.That(drops[0].combined, Is.True);

            var state = VillageState.Restore(owner.character, rules);
            int space = state.Inventory.Columns * state.Inventory.Rows * ItemCatalog.Get(ItemIds.Potato).MaxStack;
            StockResources(campaign, rules, ItemIds.Potato, space - 5);
            Assert.That(campaign.TryCollectGroundDrop("a", drops[0].id, now + 61_001, out int quantity, out _), Is.True);
            Assert.That(quantity, Is.EqualTo(5));
            Assert.That(drops[0].quantity, Is.EqualTo(120));
            Assert.That(campaign.TryCollectGroundDrop("a", drops[0].id, now + 61_001, out _, out _), Is.False);
            Assert.That(campaign.TryGetGroundDrop(drops[0].id, out _), Is.True);
        }

        [Test]
        public void HostingASoloWorldKeepsItsDroppedItemsAndReservationDeadline()
        {
            const long now = 100_000;
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 0f, -4.4f);
            Assert.That(campaign.Connect("a", "하나", out var owner), Is.True);
            Incarnate(campaign, "a");
            var drop = new GroundDropSave { id = Guid.NewGuid().ToString("N"), itemId = ItemIds.Potato, quantity = 3, z = -4.4f };
            drop.ReserveFor(owner.id, now);
            owner.character.drops = new[] { drop };
            campaign.StoreSolo("a", campaign.World, owner.character);
            Assert.That(owner.character.drops, Is.Empty);

            campaign = new VillageCampaign(rules, Sites, 0f, -4.4f, campaign.Export());
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            Incarnate(campaign, "b");
            Assert.That(campaign.SharedGroundDrops.Single().reservedUntilUtc, Is.EqualTo(now + 60_000));
            Assert.That(campaign.TryCollectGroundDrop("b", drop.id, now + 59_999, out _, out _), Is.False);
            Assert.That(campaign.TryCollectGroundDrop("b", drop.id, now + 60_000, out int quantity, out _), Is.True);
            Assert.That(quantity, Is.EqualTo(3));
        }

        [Test]
        public void APortableCharacterKeepsSeparateProgressInEachWorld()
        {
            const string identity = "local:character";
            var look = new CharacterLook { body = 1, hair = 7, outfit = 4, face = 2 };
            var rules = Rules();
            var first = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(first.Connect(identity, "첫 이름", out var profile, look), Is.True);
            Assert.That(first.Avatars()[0].look.hair, Is.EqualTo(7));
            Depart(first, identity, IncarnationDeparture.EditAppearance);
            Assert.That(first.Perform(identity, CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.True);
            var player = VillageState.Restore(profile.character, rules);
            player.Inventory.TryAdd(ItemIds.Bread, 3);
            var world = player.ExportWorld();
            world.AddMinutes(1440);
            first.StoreSolo(identity, world, player.Export());

            var loaded = new VillageCampaign(rules, Sites, 10, 22, first.Export());
            Assert.That(loaded.WorldId, Is.EqualTo(first.WorldId));
            Assert.That(loaded.Connect(identity, "새 이름", out var saved, look), Is.True);
            Assert.That(saved.name, Is.EqualTo("새 이름"));
            Assert.That(loaded.World.Clock, Is.EqualTo(world.Clock));
            Assert.That(VillageState.Restore(saved.character, rules).Inventory.Count(ItemIds.Bread), Is.EqualTo(3));

            var fresh = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(fresh.WorldId, Is.Not.EqualTo(first.WorldId));
            Assert.That(fresh.Connect(identity, "새 이름", out var newcomer, look), Is.True);
            Assert.That(newcomer.character.awaitingIncarnation, Is.True);
            Assert.That(fresh.World.Clock, Is.LessThan(loaded.World.Clock));
            Assert.That(VillageState.Restore(newcomer.character, rules).Inventory.Count(ItemIds.Bread), Is.Zero);
        }

        [Test]
        public void CharacterSlotsArePersistentAndIndependentOfTheSimultaneousConnectionLimit()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22, initialCharacterLimit: 13);
            for (int i = 0; i < 12; i++)
                Assert.That(campaign.Connect($"player-{i}", "일꾼", out _), Is.True);
            Assert.That(campaign.Connect("player-12", "일꾼", out _), Is.False);
            Assert.That(campaign.CreatedCharacters, Is.EqualTo(12));

            campaign.Disconnect("player-0");
            Assert.That(campaign.Connect("player-12", "일꾼", out _), Is.True);
            campaign.Disconnect("player-1");
            Assert.That(campaign.Connect("player-13", "일꾼", out _), Is.False);
            Assert.That(campaign.Connect("player-0", "일꾼", out _), Is.True);

            var restored = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(restored.Connect("player-0", "일꾼", out _), Is.True);
            Assert.That(restored.Connect("player-13", "일꾼", out _), Is.False);
            var status = restored.Status("player-0", false);
            Assert.That(status.connected, Is.EqualTo(1));
            Assert.That(status.characterLimit, Is.EqualTo(13));
            Assert.That(status.createdCharacters, Is.EqualTo(13));
            Assert.That(status.requirementCharacters, Is.EqualTo(13));
        }

        [Test]
        public void RaisingCharacterLimitOpensSlotsNowAndChangesTheNextEraRequirements()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22, initialCharacterLimit: 1);
            Assert.That(campaign.Connect("a", "하나", out _), Is.True);
            Assert.That(campaign.Connect("b", "둘", out _), Is.False);
            Assert.That(campaign.TrySetCharacterLimit(3, out _), Is.True);
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);

            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export(), initialCharacterLimit: 4);
            Assert.That(campaign.Connect("a", "하나", out var player), Is.True);
            Assert.That(campaign.CharacterLimit, Is.EqualTo(3));
            Assert.That(VillageState.Restore(player.character, rules).TimberRequired, Is.EqualTo(6));
            Incarnate(campaign, "a");
            Assert.That(campaign.Perform("a", CampaignAction.AcceptFoundation, null, 1, true, out _), Is.True);
            StockResources(campaign, rules, ItemIds.Timber, 6);
            Assert.That(campaign.Perform("a", CampaignAction.DeliverTimber, null, 1, true, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.SelectFarmSite, "east", 1, true, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(0), Is.True);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            Assert.That(campaign.World.requirementCharacters, Is.EqualTo(3));
            var state = VillageState.Restore(campaign.Profile("a").character, rules);
            Assert.That(state.ExpansionGoldRequired, Is.EqualTo(3 * rules.DonationGold));
            Assert.That(state.ExpansionItemsRequired, Is.EqualTo(3 * rules.DonationItems));
        }

        [Test]
        public void ReducingCharacterLimitPreservesOverTargetTimberAndExistingProfiles()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22, initialCharacterLimit: 4);
            Assert.That(campaign.Connect("a", "하나", out var player), Is.True);
            Assert.That(VillageState.Restore(player.character, rules).TimberRequired, Is.EqualTo(24));
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            campaign.Disconnect("b");
            Incarnate(campaign, "a");
            Assert.That(campaign.Perform("a", CampaignAction.AcceptFoundation, null, 1, true, out _), Is.True);
            StockResources(campaign, rules, ItemIds.Timber, 14);
            Assert.That(campaign.Perform("a", CampaignAction.DeliverTimber, null, 1, true, out _), Is.True);

            Assert.That(campaign.TrySetCharacterLimit(0, out _), Is.False);
            Assert.That(campaign.TrySetCharacterLimit(WorldCapacity.MaxCharacters + 1, out _), Is.False);
            Assert.That(campaign.TrySetCharacterLimit(1, out _), Is.False);
            Assert.That(campaign.TrySetCharacterLimit(2, out _), Is.True);
            Assert.That(campaign.World.timberDelivered, Is.EqualTo(14));
            Assert.That(campaign.World.foundationStage, Is.EqualTo((int)FarmFoundationStage.CollectingTimber));

            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("a", "하나", out player), Is.True);
            Assert.That(campaign.HasIdentity("b"), Is.True);
            var state = VillageState.Restore(player.character, rules);
            Assert.That(state.TimberRequired, Is.EqualTo(12));
            Assert.That(state.CanConfirmTimberDelivery, Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Timber), Is.Zero);
            Assert.That(campaign.Perform("a", CampaignAction.DeliverTimber, null, 1, true, out _), Is.True);
            state = VillageState.Restore(campaign.Profile("a").character, rules);
            Assert.That(state.TimberDelivered, Is.EqualTo(14));
            Assert.That(state.FoundationStage, Is.EqualTo(FarmFoundationStage.SelectingSite));
            Assert.That(state.Inventory.Count(ItemIds.TimberContract), Is.Zero);
            Assert.That(state.AP, Is.EqualTo(rules.Foundation.RewardAP + (state.Level - 1) * rules.APPerLevel));
            Assert.That(campaign.Perform("a", CampaignAction.DeliverTimber, null, 1, true, out _), Is.False);
        }

        [Test]
        public void ReducingCharacterLimitPreservesTheFarmAndBothExpansionContributions()
        {
            var rules = Rules();
            rules.DonationGold = 20;
            rules.DonationGoldStep = 30;
            rules.DonationItems = 3;
            rules.DonationItemStep = 6;
            rules.ExpansionRewardGold = 7;
            var campaign = new VillageCampaign(rules, Sites, 10, 22, initialCharacterLimit: 3);
            Assert.That(campaign.Connect("a", "하나", out _), Is.True);
            Incarnate(campaign, "a");
            Assert.That(campaign.Perform("a", CampaignAction.AcceptFoundation, null, 1, true, out _), Is.True);
            StockResources(campaign, rules, ItemIds.Timber, 18);
            Assert.That(campaign.Perform("a", CampaignAction.DeliverTimber, null, 1, true, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.SelectFarmSite, "east", 1, true, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(0), Is.True);
            Incarnate(campaign, "a");
            StockResources(campaign, rules, ItemIds.Gold, 30);
            StockResources(campaign, rules, ItemIds.Potato, 6);
            Assert.That(campaign.Perform("a", CampaignAction.DonateGold, null, 1, true, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.DonateItems, null, 1, true, out _), Is.True);
            Assert.That(campaign.World.expansionReady, Is.False);

            Assert.That(campaign.TrySetCharacterLimit(1, out _), Is.True);
            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("a", "하나", out var player), Is.True);
            var state = VillageState.Restore(player.character, rules);
            Assert.That(state.Era, Is.EqualTo(2));
            Assert.That(state.FarmSiteId, Is.EqualTo("east"));
            Assert.That(state.FarmLevel, Is.EqualTo(1));
            Assert.That(state.CanConfirmExpansion, Is.True);
            Assert.That(state.FarmUpgradePending, Is.False);
            Assert.That(state.Gold, Is.Zero);
            Assert.That(campaign.Perform("a", CampaignAction.DonateGold, null, 1, true, out _), Is.True);
            state = VillageState.Restore(campaign.Profile("a").character, rules);
            Assert.That(state.DonatedGold, Is.EqualTo(30));
            Assert.That(state.DonatedPotatoes, Is.EqualTo(6));
            Assert.That(state.FarmUpgradePending, Is.True);
            Assert.That(state.FarmLevel, Is.EqualTo(1));
            Assert.That(state.Gold, Is.EqualTo(7));
        }

        [Test]
        public void SavesWithoutACharacterLimitKeepTheirExistingQuestBalance()
        {
            var campaign = ReadyCampaign(out var rules);
            var record = campaign.Export();
            record.world.characterLimit = 0;
            record.world.requirementCharacters = 0;
            var restored = new VillageCampaign(rules, Sites, 10, 22, record);
            Assert.That(restored.Connect("a", "하나", out var player), Is.True);
            Assert.That(restored.CharacterLimit, Is.EqualTo(WorldCapacity.MaxCharacters));
            var state = VillageState.Restore(player.character, rules);
            Assert.That(state.TimberRequired, Is.EqualTo(6));
            Assert.That(state.CanAdvanceEra, Is.True);
        }

        [Test]
        public void ACharacterBanPersistsAndRejectsAReplacementToken()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22, initialCharacterLimit: 3);
            const string appearance = "7ccc4dfe484b48d592cff22787bba284";
            Assert.That(campaign.Connect("first-token", "하나", out var player, portableId: appearance), Is.True);
            Assert.That(player.createdUtc, Is.GreaterThan(0));
            Assert.That(player.lastConnectedUtc, Is.GreaterThanOrEqualTo(player.createdUtc));
            Assert.That(campaign.TrySetBan(player.id, true, () => true, out var identity), Is.True);
            Assert.That(identity, Is.EqualTo("first-token"));
            Assert.That(player.lastDisconnectedUtc, Is.GreaterThanOrEqualTo(player.lastConnectedUtc));
            Assert.That(campaign.ConnectedCount, Is.Zero);
            Assert.That(campaign.CreatedCharacters, Is.EqualTo(1));

            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("first-token", "하나", out _), Is.False);
            Assert.That(campaign.Connect("replacement-token", "하나", out _, portableId: appearance), Is.False);
            Assert.That(campaign.MatchesPortableCharacter("first-token", appearance), Is.True);
            Assert.That(campaign.MatchesPortableCharacter("first-token", "different-character"), Is.False);
            Assert.That(campaign.HasPortableCharacter(appearance), Is.True);
            Assert.That(campaign.TrySetBan(player.id, false, () => true, out _), Is.True);
            Assert.That(campaign.Connect("first-token", "하나", out var returning, portableId: appearance), Is.True);
            Assert.That(returning.id, Is.EqualTo(player.id));
            Assert.That(returning.createdUtc, Is.EqualTo(player.createdUtc));
        }

        [Test]
        public void CharacterDeletionReleasesTheSlotAndKeepsSharedProgress()
        {
            var campaign = ReadyCampaign(out var rules);
            Assert.That(campaign.Connect("b", "둘", out var second), Is.True);
            Assert.That(campaign.TrySetCharacterLimit(2, out _), Is.True);
            Assert.That(campaign.TrySetCharacterLimit(1, out _), Is.False);
            CampaignRecord saved = null;
            Assert.That(campaign.TryDeleteCharacter(second.id, () =>
            {
                saved = campaign.Export();
                return true;
            }, out var identity), Is.True);
            Assert.That(identity, Is.EqualTo("b"));
            Assert.That(campaign.ConnectedCount, Is.EqualTo(1));
            Assert.That(campaign.TrySetCharacterLimit(1, out _), Is.True);
            var restored = new VillageCampaign(rules, Sites, 10, 22, saved);
            Assert.That(restored.CreatedCharacters, Is.EqualTo(1));
            Assert.That(restored.HasIdentity("b"), Is.False);
            Assert.That(restored.World.timberDelivered, Is.EqualTo(6));
            Assert.That(restored.World.farmSiteId, Is.EqualTo("east"));
            Assert.That(restored.CanAdvance, Is.True);
        }

        [Test]
        public void FailedRosterWritesLeaveTheOriginalCharacterConnected()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22, initialCharacterLimit: 1);
            Assert.That(campaign.Connect("a", "하나", out var player), Is.True);
            Assert.That(campaign.TrySetBan(player.id, true, () => false, out _), Is.False);
            Assert.That(player.banned, Is.False);
            Assert.That(player.lastDisconnectedUtc, Is.Zero);
            Assert.That(campaign.TryDeleteCharacter(player.id, () => false, out _), Is.False);
            Assert.That(campaign.IsConnected("a"), Is.True);
            Assert.That(campaign.Profile("a"), Is.SameAs(player));
            Assert.That(campaign.HasFreeCharacterSlot, Is.False);
        }

        [Test]
        public void OperatorRightsAreStoredForOneWorldAndRequireThatCharacterToBeConnected()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(campaign.Connect("operator", "하나", out var character), Is.True);
            Assert.That(campaign.Connect("guest", "둘", out _), Is.True);
            Assert.That(campaign.IsOperator("operator"), Is.False);
            Assert.That(campaign.TrySetOperator(character, true, () => false), Is.False);
            Assert.That(campaign.IsOperator("operator"), Is.False);
            Assert.That(campaign.TrySetOperator(character, true, () => true), Is.True);
            Assert.That(campaign.IsOperator("operator"), Is.True);
            Assert.That(campaign.IsOperator("guest"), Is.False);
            campaign.Disconnect("operator");
            Assert.That(campaign.IsOperator("operator"), Is.False);

            var restored = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(restored.Connect("operator", "하나", out var restoredCharacter), Is.True);
            Assert.That(restored.IsOperator("operator"), Is.True);
            Assert.That(restored.TrySetOperator(restoredCharacter, false, () => false), Is.False);
            Assert.That(restored.IsOperator("operator"), Is.True);
            Assert.That(restored.TrySetOperator(restoredCharacter, false, () => true), Is.True);
            Assert.That(restored.IsOperator("operator"), Is.False);

            var otherWorld = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(otherWorld.Connect("operator", "하나", out _), Is.True);
            Assert.That(otherWorld.IsOperator("operator"), Is.False);
        }

        [Test]
        public void BanningAnOperatorSuspendsAccessAndDeletingTheRecordRemovesItsGrant()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("operator", "하나", out var character), Is.True);
            Assert.That(campaign.TrySetOperator(character, true, () => true), Is.True);
            Assert.That(campaign.TrySetBan(character.id, true, () => true, out _), Is.True);
            Assert.That(campaign.IsOperator("operator"), Is.False);
            Assert.That(campaign.Connect("operator", "하나", out _), Is.False);
            Assert.That(campaign.TrySetBan(character.id, false, () => true, out _), Is.True);
            Assert.That(campaign.Connect("operator", "하나", out _), Is.True);
            Assert.That(campaign.IsOperator("operator"), Is.True);
            Assert.That(campaign.TryDeleteCharacter(character.id, () => true, out _), Is.True);
            Assert.That(campaign.Connect("operator", "하나", out _), Is.True);
            Assert.That(campaign.IsOperator("operator"), Is.False);
        }

        [Test]
        public void PersonalRebirthUsesExactLifeAgeAndPreservesPartialDeliveries()
        {
            var rules = Rules();
            var player = new VillageState(rules);
            Assert.That(player.LearnSkill(SkillId.SoulGrowth), Is.True);
            player.TryAcceptFoundation();
            player.Inventory.TryAdd(ItemIds.Timber, 4);
            Assert.That(player.TryDeliverTimber(), Is.True);
            Assert.That(player.TimberDelivered, Is.EqualTo(4));
            var world = player.ExportWorld();
            world.AddMinutes(rules.RebirthDays * 1440 - 1);
            player.ApplyWorld(world);
            Assert.That(player.CanRebirth, Is.False);
            world.AddMinutes(1);
            player.ApplyWorld(world);
            Assert.That(player.TryRebirth(), Is.True);
            Assert.That(player.Era, Is.EqualTo(1));
            Assert.That(player.TimberDelivered, Is.EqualTo(4));
            Assert.That(player.Inventory.Entries, Is.Empty);
            Assert.That(player.AwaitingIncarnation, Is.True);
            Assert.That(player.TryIncarnate(0), Is.True);
            Assert.That(player.TryAcceptFoundation(), Is.True);
            player.Inventory.TryAdd(ItemIds.Timber, 4);
            Assert.That(player.TryDeliverTimber(), Is.True);
            Assert.That(player.Inventory.Count(ItemIds.Timber), Is.EqualTo(2));
            Assert.That(player.AttributePoints, Is.EqualTo(1));
            Assert.That(player.CanAdvanceEra, Is.False);
            Assert.That(player.TryChooseFarmSite("east", "동쪽 밭터"), Is.True);
            Assert.That(player.TryAdvanceEra(), Is.True);
            Assert.That(player.Life, Is.EqualTo(3));
            Assert.That(player.Era, Is.EqualTo(2));
            Assert.That(player.AP, Is.GreaterThanOrEqualTo(rules.Foundation.RewardAP));
            Assert.That(player.AttributePoints, Is.Zero);
        }

        [Test]
        public void CappedLevelKeepsExperienceAndOnePointPerEarnedLevel()
        {
            var rules = Rules();
            var save = new VillageState(rules).Export();
            save.level = 199;
            save.totalLevel = 10000000000;
            save.experience = 2009;
            var player = VillageState.Restore(save, rules);
            Assert.That(player.LearnSkill(SkillId.SoulGrowth), Is.True);
            Assert.That(player.TryHarvest(1, false, out _), Is.True);
            Assert.That(player.Level, Is.EqualTo(200));
            Assert.That(player.TotalLevel, Is.EqualTo(10000000001));
            Assert.That(player.AttributePoints, Is.EqualTo(1));
            Assert.That(player.TrySpendAttribute(LifeAttribute.Strength), Is.True);
            Assert.That(player.TrySpendAttribute(LifeAttribute.Knowledge), Is.False);
            Assert.That(player.Strength, Is.EqualTo(1));
            save = player.Export();
            save.experience = int.MaxValue;
            player = VillageState.Restore(save, rules);
            Assert.That(player.TryHarvest(1, false, out _), Is.True);
            Assert.That(player.Experience, Is.GreaterThan(int.MaxValue));
            Assert.That(player.TotalLevel, Is.EqualTo(10000000001));
            Assert.That(player.HealthLimit, Is.EqualTo(498));
            Assert.That(player.StaminaLimit, Is.EqualTo(299));
        }

        [Test]
        public void OfflineProfilesKeepTheirLifeButNotItemsAfterUnanimousEraChange()
        {
            var campaign = ReadyCampaign(out var rules);
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            Assert.That(campaign.Connect("c", "셋", out _), Is.True);
            Incarnate(campaign, "b");
            GiveItem(campaign, rules, "c");
            campaign.Disconnect("c");
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(1), Is.False);
            Assert.That(campaign.Perform("b", CampaignAction.VoteForEra, null, 1, false, out _), Is.True);
            Assert.That(campaign.Tick(1), Is.True);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            Assert.That(campaign.Profile("a").character.life, Is.EqualTo(2));
            Assert.That(campaign.Profile("b").character.inventory, Is.Empty);
            var restored = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(restored.Connect("c", "셋", out var profile), Is.True);
            Assert.That(profile.character.playerX, Is.EqualTo(10));
            Assert.That(profile.character.playerZ, Is.EqualTo(22));
            Assert.That(profile.character.era, Is.EqualTo(2));
            Assert.That(profile.character.life, Is.EqualTo(1));
            Assert.That(VillageState.Restore(profile.character, rules).Inventory.Count(ItemIds.Bread), Is.Zero);
        }

        [Test]
        public void EraChangeClearsAllGoodsButOnlyReincarnatesConnectedOptIns()
        {
            var campaign = ReadyCampaign(out var rules);
            Assert.That(campaign.Connect("b", "둘", out _), Is.True);
            Assert.That(campaign.Connect("c", "셋", out _), Is.True);
            GiveItem(campaign, rules, "a");
            GiveItem(campaign, rules, "b");
            GiveItem(campaign, rules, "c");
            Assert.That(campaign.Perform("b", CampaignAction.AnnounceEra, null, 1, false, out _), Is.False);
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 0, out _), Is.False);
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 2, out _), Is.True);
            Assert.That(campaign.Perform("b", CampaignAction.ParticipateInEra, null, 1, false, out _), Is.True);
            Assert.That(campaign.Announce(CampaignAction.CancelAnnouncement, 0, out _), Is.True);
            Assert.That(campaign.Status("b", false).optedIn, Is.False);
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 2, out _), Is.True);
            Assert.That(campaign.Perform("b", CampaignAction.ParticipateInEra, null, 1, false, out _), Is.True);
            Assert.That(campaign.Perform("c", CampaignAction.ParticipateInEra, null, 1, false, out _), Is.True);
            campaign.Disconnect("c");
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 1, out _), Is.True);
            Assert.That(campaign.Tick(1439), Is.False);
            Assert.That(campaign.Tick(1), Is.True);
            Assert.That(campaign.Profile("a").character.life, Is.EqualTo(1));
            Assert.That(VillageState.Restore(campaign.Profile("a").character, rules).Inventory.Count(ItemIds.Bread), Is.Zero);
            Assert.That(campaign.Profile("b").character.life, Is.EqualTo(2));
            Assert.That(campaign.Profile("b").character.inventory, Is.Empty);
            Assert.That(campaign.Connect("c", "셋", out var reconnect), Is.True);
            Assert.That(reconnect.character.life, Is.EqualTo(1));
            Assert.That(VillageState.Restore(reconnect.character, rules).Inventory.Count(ItemIds.Bread), Is.Zero);
        }

        [Test]
        public void CheckpointsCannotReplaceTheWorldAndStaleLivesAreRejected()
        {
            var campaign = ReadyCampaign(out _);
            var profile = campaign.Profile("a").character;
            profile.farmLevel = 2;
            profile.timberDelivered = 0;
            profile.legend = new WoodcuttingLegend();
            Assert.That(campaign.Checkpoint("a", profile), Is.True);
            Assert.That(profile.timberDelivered, Is.EqualTo(6));
            Assert.That(campaign.World.farmLevel, Is.EqualTo(1));
            Assert.That(campaign.Perform("a", CampaignAction.VoteForEra, null, 1, true, out _), Is.True);
            Assert.That(campaign.Tick(0), Is.True);
            Assert.That(campaign.Checkpoint("a", profile), Is.False);
        }

        [Test]
        public void ADifferentPlayerCanCompleteAMaturedLegend()
        {
            var rules = Rules();
            rules.LegendFoundingTimber = 1;
            rules.LegendTrialTimber = 1;
            var person = new VillageState(rules);
            Assert.That(person.TryGather(ItemIds.Timber, 1, 0, WorkOutcome.Success, out _), Is.True);
            Assert.That(person.TryRecordLegend("a", "첫 나무꾼"), Is.True);
            var world = person.ExportWorld();
            var challenger = new VillageState(rules);
            challenger.BeginInWorld(world);
            challenger.Inventory.TryAdd(ItemIds.Timber, 1);
            Assert.That(challenger.TryProveLegend("b"), Is.False);
            world.AddMinutes(rules.LegendMaturationDays * 1440d);
            person.ApplyWorld(world);
            challenger.ApplyWorld(world);
            Assert.That(person.HasLegendGuidance("a"), Is.True);
            Assert.That(challenger.TryProveLegend("b"), Is.True);
            Assert.That(challenger.Inventory.Count(ItemIds.LegendAxe), Is.EqualTo(1));
            Assert.That(challenger.Legend.founders[0].player, Is.EqualTo("a"));
            Assert.That(challenger.LegendPlacesAvailable, Is.Zero);
            Assert.That(challenger.HasProvenLegend("b"), Is.True);
        }

        [Test]
        public void ChatValidatesSizeAndPreservesPlainUnicodeText()
        {
            Assert.That(VillageChatText.TryNormalize("   안녕하세요!  ", out var message), Is.True);
            Assert.That(message, Is.EqualTo("안녕하세요!"));
            Assert.That(VillageChatText.TryNormalize(new string('가', VillageChatText.MaximumLength), out _), Is.True);
            Assert.That(VillageChatText.TryNormalize(new string('가', VillageChatText.MaximumLength + 1), out _), Is.False);
            Assert.That(VillageChatText.TryNormalize(" ", out _), Is.False);
            Assert.That(VillageChatText.TryNormalize("가\n나", out _), Is.False);
        }

        [Test]
        public async Task TcpPeersExchangeBoundedFramesOverLoopback()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accepting = listener.AcceptTcpClientAsync();
                var outgoing = new TcpClient();
                var endpoint = (IPEndPoint)listener.LocalEndpoint;
                await outgoing.ConnectAsync(endpoint.Address, endpoint.Port);
                using var client = new VillageTcpPeer(outgoing);
                using var server = new VillageTcpPeer(await accepting);
                byte[] hello = Encoding.UTF8.GetBytes("안녕하세요");
                byte[] payload = new byte[VillageTcpPeer.MaxPayload - 1];
                payload[payload.Length - 1] = 16;
                Assert.That(client.Send(hello), Is.True);
                Assert.That(client.Send(payload), Is.True);
                Assert.That(server.Send(new byte[] { 1, 2, 3 }), Is.True);
                Assert.That(await Frame(server), Is.EqualTo(hello));
                Assert.That(await Frame(server), Is.EqualTo(payload));
                Assert.That(await Frame(client), Is.EqualTo(new byte[] { 1, 2, 3 }));
                Assert.That(server.Send(new byte[VillageTcpPeer.MaxPayload + 1]), Is.False);
            }
            finally { listener.Stop(); }
        }

        private static async Task<byte[]> Frame(VillageTcpPeer peer)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                if (peer.TryRead(out var data))
                    return data;
                await Task.Delay(5);
            }
            Assert.Fail("A framed message did not reach its peer.");
            return null;
        }

        private static readonly Dictionary<string, string> Sites = new Dictionary<string, string> { ["east"] = "동쪽 밭터" };

        [Test]
        public void OnlyBasicStrikesRelayTheSelectedPunch()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out _), Is.True);
            Incarnate(campaign, "a");
            var pose = new SessionAvatar { x = 10, z = 22, motion = (int)WorkerMotion.Work,
                timberSwing = (int)TimberSwing.Strike, punchVariant = 3 };
            foreach (int id in new[] { 3, 3, 5, 1, 0, -1 })
            {
                pose.punchVariant = id;
                campaign.Move("a", pose);
                Assert.That(campaign.Avatars().Single().punchVariant, Is.EqualTo(Math.Max(0, id)));
            }
            pose.punchVariant = 6;
            pose.timberSwing = (int)TimberSwing.Split;
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars().Single().punchVariant, Is.Zero);
            pose.timberSwing = (int)TimberSwing.Strike;
            pose.motion = (int)WorkerMotion.Idle;
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars().Single().punchVariant, Is.Zero);
        }

        [Test]
        public void WorkPoseClearsStaleCastsAndRejectsInvalidSamples()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out _), Is.True);
            Incarnate(campaign, "a");
            var pose = new SessionAvatar { x = 10, z = 22, motion = (int)WorkerMotion.Work,
                workTarget = "pond", workPhase = .45f, hasCast = true, castX = 12f, castY = 1f, castZ = 23f };
            campaign.Move("a", pose);
            var shown = campaign.Avatars()[0];
            Assert.That(shown.workTarget, Is.EqualTo("pond"));
            Assert.That(shown.workPhase, Is.EqualTo(.45f));
            Assert.That(shown.hasCast, Is.True);
            Assert.That(shown.castZ, Is.EqualTo(23f));

            pose.workPhase = float.NaN;
            pose.castX = float.PositiveInfinity;
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars()[0].hasCast, Is.False);
            Assert.That(campaign.Avatars()[0].workPhase, Is.Zero);
            pose.castX = 12f;
            pose.workPhase = 2f;
            pose.timberSwing = (int)TimberSwing.Fell;
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars()[0].hasCast, Is.False);
            Assert.That(campaign.Avatars()[0].workPhase, Is.EqualTo(1f));
            pose.motion = (int)WorkerMotion.Idle;
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars()[0].workTarget, Is.Null);
            Assert.That(campaign.Avatars()[0].hasCast, Is.False);
            Assert.That(campaign.Avatars()[0].castZ, Is.Zero);
        }

        [Test]
        public void EatingPoseCarriesFoodOnlyForAnIncarnatedPlayerAtRest()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out _), Is.True);
            var pose = new SessionAvatar { x = 10, z = 22, motion = (int)WorkerMotion.GroundSit,
                gesture = (int)WorkerGesture.Eat, gestureProgress = .4f, foodItem = ItemIds.Bread };
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars()[0].foodItem, Is.Null);

            Incarnate(campaign, "a");
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars()[0].gesture, Is.EqualTo((int)WorkerGesture.Eat));
            Assert.That(campaign.Avatars()[0].gestureProgress, Is.EqualTo(.4f));
            Assert.That(campaign.Avatars()[0].foodItem, Is.EqualTo(ItemIds.Bread));

            pose.foodItem = ItemIds.Axe;
            campaign.Move("a", pose);
            Assert.That(campaign.Avatars()[0].gesture, Is.EqualTo((int)WorkerGesture.None));
            Assert.That(campaign.Avatars()[0].foodItem, Is.Null);
        }

        [Test]
        public void AvatarEmotesCarryPointingTargetsWhileWalking()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out _), Is.True);
            Incarnate(campaign, "a");
            var pose = new SessionAvatar
            {
                x = 10, z = 22, motion = (int)WorkerMotion.Walk,
                emote = new CharacterEmote { id = 3, gesture = (int)ConversationGesture.Point, seconds = 2f, elapsed = .5f, x = 14f, y = 1f, z = 28f }
            };
            campaign.Move("a", pose);
            var avatar = campaign.Avatars()[0];
            Assert.That(avatar.motion, Is.EqualTo((int)WorkerMotion.Walk));
            Assert.That(avatar.emote, Is.EqualTo(pose.emote));

            pose.motion = (int)WorkerMotion.Work;
            campaign.Move("a", pose);
            Assert.That(avatar.emote.id, Is.Zero);
            pose.motion = (int)WorkerMotion.Walk;
            pose.emote.x = float.NaN;
            campaign.Move("a", pose);
            Assert.That(avatar.emote.id, Is.Zero);
        }

        [Test]
        public void GazeTurnsTowardFocusAndFadesBeyondTheSideOfTheBody()
        {
            var front = CharacterGaze.Toward(1f, .5f, 1f);
            Assert.That(front.yaw, Is.EqualTo(45f).Within(.01f));
            Assert.That(front.pitch, Is.LessThan(0f));
            Assert.That(front.weight, Is.EqualTo(1f));

            var side = CharacterGaze.Toward(-3f, -6f, -1f);
            Assert.That(side.yaw, Is.EqualTo(-CharacterGaze.MaxYaw));
            Assert.That(side.pitch, Is.EqualTo(CharacterGaze.MaxDown));
            Assert.That(side.weight, Is.InRange(.01f, .99f));
            Assert.That(CharacterGaze.Toward(0f, 0f, -2f).weight, Is.Zero);
            Assert.That(CharacterGaze.Toward(float.NaN, 0f, 1f).weight, Is.Zero);
        }

        [Test]
        public void AStandingTurnSendsItsFootstepPhaseOnlyForAnIdleAvatar()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out _), Is.True);
            Incarnate(campaign, "a");
            var pose = new SessionAvatar { x = 10, z = 22, yaw = 41f, standingTurnAngle = -80f, standingTurnProgress = .45f };
            campaign.Move("a", pose);
            var avatar = campaign.Avatars()[0];
            Assert.That(avatar.yaw, Is.EqualTo(41f));
            Assert.That(avatar.standingTurnAngle, Is.EqualTo(-80f));
            Assert.That(avatar.standingTurnProgress, Is.EqualTo(.45f));

            pose.motion = (int)WorkerMotion.Walk;
            campaign.Move("a", pose);
            Assert.That(avatar.standingTurnAngle, Is.Zero);
            Assert.That(avatar.standingTurnProgress, Is.Zero);

            pose.motion = (int)WorkerMotion.Idle;
            pose.standingTurnAngle = float.NaN;
            campaign.Move("a", pose);
            Assert.That(avatar.standingTurnAngle, Is.Zero);
        }

        [Test]
        public void AvatarGazeIsValidatedSeparatelyFromItsBodyTurn()
        {
            var campaign = new VillageCampaign(Rules(), Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out _), Is.True);
            var pose = new SessionAvatar { x = 10, z = 22, yaw = 38f,
                gaze = new CharacterGaze { yaw = -150f, pitch = -100f, weight = 2f } };
            campaign.Move("a", pose);
            var avatar = campaign.Avatars()[0];
            Assert.That(avatar.yaw, Is.EqualTo(38f));
            Assert.That(avatar.gaze.yaw, Is.EqualTo(-CharacterGaze.MaxYaw));
            Assert.That(avatar.gaze.pitch, Is.EqualTo(-CharacterGaze.MaxUp));
            Assert.That(avatar.gaze.weight, Is.EqualTo(1f));

            pose.gaze.pitch = float.PositiveInfinity;
            campaign.Move("a", pose);
            Assert.That(avatar.gaze.weight, Is.Zero);
            Assert.That(avatar.gaze.pitch, Is.Zero);
        }

        [Test]
        public void WaitingForIncarnationSurvivesDaysAndRejectsVillageProgress()
        {
            var rules = Rules();
            bool OnClouds(float x, float z) => x is >= 90 and <= 110 && z is >= 90 and <= 110;
            var cloudSpawn = new SessionAvatar { x = 100, y = 30, z = 100 };
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            campaign.ConfigureCloudArea(OnClouds, cloudSpawn);
            Assert.That(campaign.Connect("a", "일꾼", out var profile), Is.True);
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(100));
            campaign.Move("a", new SessionAvatar { x = 10, z = 22 });
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(100));
            var waiting = VillageState.Restore(profile.character, rules);
            Assert.That(waiting.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(waiting.AdvanceTime(1440f * 2f / rules.MinutesPerSecond), Is.False);
            Assert.That(waiting.Day, Is.EqualTo(3));
            Assert.That(waiting.LifeMinutes, Is.Zero);
            Assert.That(waiting.LifeDay, Is.EqualTo(1));
            Assert.That(waiting.TrySleep(false), Is.False);
            Assert.That(waiting.TryRebirth(), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.AcceptFoundation, null, 1, false, out _), Is.False);
            var injectedLevel = waiting.Export();
            injectedLevel.level = 2;
            injectedLevel.totalLevel = 2;
            Assert.That(campaign.Checkpoint("a", injectedLevel), Is.False);
            var bypass = waiting.Export();
            bypass.awaitingIncarnation = false;
            Assert.That(campaign.Checkpoint("a", bypass), Is.False);
            Assert.That(waiting.Inventory.TryAdd(ItemIds.Gold, 1), Is.True);
            Assert.That(campaign.Checkpoint("a", waiting.Export()), Is.False);

            campaign.Tick(1440f * 2f / rules.MinutesPerSecond);
            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            campaign.ConfigureCloudArea(OnClouds, cloudSpawn);
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            Assert.That(profile.character.awaitingIncarnation, Is.True);
            Assert.That(profile.character.lifeDay, Is.EqualTo(1));
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(100));
            var look = new CharacterLook { body = 1, hair = 13, outfit = 12, face = 3 };
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.False);
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Avatars(), Is.Empty);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, -1, false, out _), Is.False);
            Assert.That(VillageState.Restore(profile.character, rules).IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out var message), Is.True);
            Assert.That(message, Does.Contain("영혼의 성장을 배웠다"));
            var born = VillageState.Restore(profile.character, rules);
            Assert.That(born.AwaitingIncarnation, Is.False);
            Assert.That(born.Level, Is.EqualTo(1));
            Assert.That(born.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            Assert.That(born.RankOf(SkillId.SoulGrowth), Is.Zero);
            Assert.That(born.ExperienceGainPercent, Is.EqualTo(100));
            Assert.That(born.LifeMinutes, Is.Zero);
            Assert.That(born.Inventory.Entries, Is.Empty);
            Assert.That(born.LifeLook, Is.EqualTo(look));
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(10));
            campaign.Move("a", new SessionAvatar { x = 100, y = 30, z = 100 });
            Assert.That(campaign.Avatars()[0].x, Is.EqualTo(10));
        }

        [Test]
        public void CancellingIncarnationRestoresTheCloudAvatarWithoutStartingALife()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            campaign.ConfigureCloudArea((x, z) => x >= 100, new SessionAvatar { x = 100, z = 100 });
            var look = new CharacterLook { body = 1, hair = 3, face = 2, outfit = 7 };
            Assert.That(campaign.Connect("a", "일꾼", out var profile, look), Is.True);
            var before = campaign.Avatars().Single();
            campaign.Move("a", new SessionAvatar { x = 102, y = 0, z = 103, yaw = 41, mapId = rules.MapId, era = campaign.World.era });
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Avatars(), Is.Empty);
            campaign.Move("a", new SessionAvatar { x = 104, y = 0, z = 106, yaw = 70, mapId = rules.MapId, era = campaign.World.era });
            // A hidden editor can move only in its current cloud map.
            campaign.Move("a", new SessionAvatar { x = 10, y = 0, z = 20, mapId = rules.MapId, era = campaign.World.era });
            Assert.That(campaign.Avatars(), Is.Empty);
            Assert.That(campaign.Perform("a", CampaignAction.CancelIncarnationDeparture, null, 0, false, out _), Is.True);
            var returned = campaign.Avatars().Single();
            Assert.That(returned.id, Is.EqualTo(before.id));
            Assert.That(returned.x, Is.EqualTo(104));
            Assert.That(returned.z, Is.EqualTo(106));
            Assert.That(returned.yaw, Is.EqualTo(70));
            Assert.That(profile.character.awaitingIncarnation, Is.True);
            Assert.That(profile.character.life, Is.EqualTo(1));
            Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.CancelIncarnationDeparture, null, 0, false, out _), Is.False);

            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            campaign.ConfigureCloudArea((x, z) => x >= 100, new SessionAvatar { x = 100, z = 100 });
            Assert.That(campaign.Connect("a", "일꾼", out profile, look), Is.True);
            Assert.That(campaign.Avatars().Single().id, Is.EqualTo(before.id));
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.True);
            Assert.That(profile.character.awaitingIncarnation, Is.False);
            Assert.That(profile.character.lifeLook, Is.EqualTo(look));
        }

        [Test]
        public void AvatarEquipmentAndDyesComeFromEquippedItemsNotTheOldAppearanceOrMovementPose()
        {
            const string coat = "field_coat";
            ItemCatalog.Configure(new[] { new ItemSpec(coat, "작업복", "", 1, 2, 1, 20, EquipmentSlot.Body,
                dyeRegions: new[] { new DyeRegion { id = "fabric", label = "천", material = DyeMaterial.Cloth } }) });
            try
            {
                var rules = Rules();
                var campaign = new VillageCampaign(rules, Sites, 10, 22);
                Assert.That(campaign.Connect("a", "일꾼", out var profile), Is.True);
                Depart(campaign, "a", IncarnationDeparture.EditAppearance);
                var oldLook = new CharacterLook { hair = 1, face = 1, outfit = 12 };
                Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _, oldLook), Is.True);
                Assert.That(campaign.Avatars().Single().equipment, Is.Empty);
                var state = VillageState.Restore(profile.character, rules);
                Assert.That(state.Inventory.TryAdd(coat, 1), Is.True);
                Assert.That(state.TryEquip(state.Inventory.Entries.Single(item => item.ItemId == coat).Id), Is.True);
                Assert.That(state.TryDyeEquipment(EquipmentSlot.Body, "fabric", "cloth_dye", "indigo"), Is.True);
                Assert.That(campaign.Checkpoint("a", state.Export()), Is.True);
                Assert.That(campaign.Avatars().Single().equipment.Single().itemId, Is.EqualTo(coat));
                Assert.That(campaign.Avatars().Single().equipment.Single().condition.DyeFor("fabric")?.color, Is.EqualTo("indigo"));
                campaign.Move("a", new SessionAvatar { x = 10, z = 22, mapId = rules.MapId, era = campaign.World.era,
                    equipment = new[] { new EquipmentEntrySave { slot = EquipmentSlot.Body, itemId = coat } } });
                Assert.That(campaign.Avatars().Single().equipment.Single().itemId, Is.EqualTo(coat));
                Assert.That(campaign.Avatars().Single().equipment.Single().condition.DyeFor("fabric")?.color, Is.EqualTo("indigo"));
                Assert.That(state.TryUnequip(EquipmentSlot.Body), Is.True);
                Assert.That(campaign.Checkpoint("a", state.Export()), Is.True);
                Assert.That(campaign.Avatars().Single().equipment, Is.Empty);
            }
            finally { ItemCatalog.ResetDefaults(); }
        }

        [Test]
        public void CampaignCommitsAndReplicatesTheWholeAppearanceNotTheLegacyPartIndex()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out var profile), Is.True);
            var look = new CharacterLook
            {
                body = 1, hair = 10, face = 2, outfit = 3, hairColor = 4, eyeColor = 2, skinColor = 1,
                beard = 6, expression = 3,
                faceShape = new CharacterFaceShape { noseWidth = 85, eyeSize = -40 },
                bodyShape = new CharacterBodyShape { height = -35, abdomen = 60, arms = 15 }
            }.Validated();
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _, look), Is.False);
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _, look), Is.True);
            Assert.That(profile.character.lifeLook, Is.EqualTo(look));
            Assert.That(campaign.Avatars().Single().look, Is.EqualTo(look));
            var checkpoint = VillageState.Restore(profile.character, rules).Export();
            checkpoint.lifeLook = look.With(AppearanceControl.Abdomen, -100);
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            Assert.That(profile.character.lifeLook, Is.EqualTo(look));
            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            Assert.That(campaign.Avatars().Single().look, Is.EqualTo(look));
            campaign.Tick((rules.RebirthDays + 1) * 1440f / rules.MinutesPerSecond);
            Assert.That(campaign.Perform("a", CampaignAction.Rebirth, null, 0, false, out _), Is.True);
            Depart(campaign, "a", IncarnationDeparture.KeepAppearance);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _, default(CharacterLook)), Is.True);
            Assert.That(profile.character.lifeLook, Is.EqualTo(look));
            Assert.That(campaign.Avatars().Single().look, Is.EqualTo(look));
            Assert.That(profile.character.appearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
        }

        [Test]
        public void CampaignHidesDepartedCharactersAndOwnsTheLatestAppearanceComparison()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out var profile), Is.True);
            var look = new CharacterLook { body = 1, hair = 3, outfit = 7, face = 2 };
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.True);
            campaign.Tick((rules.RebirthDays + 1) * 1440f / rules.MinutesPerSecond);
            Assert.That(campaign.Perform("a", CampaignAction.Rebirth, null, 0, false, out _), Is.True);
            Assert.That(profile.character.awaitingIncarnation, Is.True);
            Assert.That(campaign.Connect("b", "친구", out var other), Is.True);
            string characterId = profile.id;
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Avatars().Select(avatar => avatar.id), Is.EqualTo(new[] { other.id }));
            Assert.That(campaign.ChangeConversation("b", ConversationCommand.Start, characterId, null, false), Is.False);
            Assert.That(campaign.Perform("a", CampaignAction.DepartIncarnation, null, (int)IncarnationDeparture.KeepAppearance, false, out _), Is.False);
            var pending = VillageState.Restore(profile.character, rules).Export();
            pending.incarnationDeparture = IncarnationDeparture.None;
            Assert.That(campaign.Checkpoint("a", pending), Is.True);
            Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.EditAppearance));
            var stored = campaign.Export();
            Assert.That(stored.profiles.Single(p => p.id == characterId).character.incarnationDeparture,
                Is.EqualTo(IncarnationDeparture.None), "A disk snapshot discards only the unfinished appearance edit.");
            Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.EditAppearance));
            Assert.That(campaign.Avatars().Select(avatar => avatar.id), Is.EqualTo(new[] { other.id }));
            campaign = new VillageCampaign(rules, Sites, 10, 22, stored);
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            Assert.That(campaign.Avatars().Single().id, Is.EqualTo(characterId));
            Assert.That(profile.character.awaitingIncarnation, Is.True);
            Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(profile.character.lifeLook, Is.EqualTo(look));
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.False);
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Avatars(), Is.Empty);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, look.ToSelection(), false, out _), Is.True);
            Assert.That(campaign.Avatars().Single().id, Is.EqualTo(characterId));
            var state = VillageState.Restore(profile.character, rules);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
            var checkpoint = state.Export();
            checkpoint.lifeLook = new CharacterLook { hair = 13 };
            checkpoint.appearanceChange = LifeAppearanceChange.Different;
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            Assert.That(profile.character.lifeLook, Is.EqualTo(look));
            Assert.That(profile.character.appearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            state = VillageState.Restore(profile.character, rules);
            Assert.That(state.LifeLook, Is.EqualTo(look));
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DisconnectingFromAnAppearanceEditReturnsThePendingLifeToTheClouds(bool restartServer)
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            var cloud = new SessionAvatar { x = 100, z = 100 };
            campaign.ConfigureCloudArea((x, z) => x >= 100, cloud);
            Assert.That(campaign.Connect("a", "일꾼", out var profile), Is.True);
            var original = new CharacterLook { body = 1, hair = 3, outfit = 7, face = 2,
                hairTint = CharacterLook.PackTint(15, 40, 60), hairAccentTint = CharacterLook.PackTint(180, 40, 20) };
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _, original), Is.True);
            campaign.Tick((rules.RebirthDays + 1) * 1440f / rules.MinutesPerSecond);
            Assert.That(campaign.Perform("a", CampaignAction.Rebirth, null, 0, false, out _), Is.True);
            int life = profile.character.life;
            Depart(campaign, "a", IncarnationDeparture.EditAppearance);
            if (restartServer)
            {
                // Import an older campaign record that persisted the pending
                // edit, rather than the sanitized record written today.
                var legacy = campaign.Export();
                legacy.profiles.Single().character.incarnationDeparture = IncarnationDeparture.EditAppearance;
                campaign = new VillageCampaign(rules, Sites, 10, 22, legacy);
                campaign.ConfigureCloudArea((x, z) => x >= 100, cloud);
            }
            else
            {
                campaign.Disconnect("a");
                Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.None));
            }
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            Assert.That(profile.character.awaitingIncarnation, Is.True);
            Assert.That(profile.character.life, Is.EqualTo(life));
            Assert.That(profile.character.lifeLook, Is.EqualTo(original));
            Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(campaign.Avatars().Single().look, Is.EqualTo(original));
            Assert.That(campaign.Avatars().Single().x, Is.EqualTo(cloud.x));
            // A choice to keep the look is already confirmed and must
            // continue across a disconnect or a server restart.
            Depart(campaign, "a", IncarnationDeparture.KeepAppearance);
            campaign.Disconnect("a");
            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            Assert.That(profile.character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.KeepAppearance));
            Assert.That(campaign.Avatars(), Is.Empty);
            Assert.That(campaign.Perform("a", CampaignAction.Incarnate, null, 0, false, out _, default(CharacterLook)), Is.True);
            Assert.That(profile.character.awaitingIncarnation, Is.False);
            Assert.That(profile.character.lifeLook, Is.EqualTo(original));
        }

        [Test]
        public void CurrentCampaignRestoresItsSkillAndWorldRecords()
        {
            var rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(campaign.Connect("a", "일꾼", out var profile), Is.True);
            Incarnate(campaign, "a");
            var saved = profile.character;
            saved.skillRanks.Single(entry => entry.skill == SkillId.SoulGrowth).learned = false;
            saved.experience = 11;
            saved.cropStates = new[] { new CropStateSave { id = "crop", remaining = 2 } };
            saved.playerX = 13f;

            campaign = new VillageCampaign(rules, Sites, 10, 22, campaign.Export());
            Assert.That(campaign.Connect("a", "일꾼", out profile), Is.True);
            var restored = VillageState.Restore(profile.character, rules);
            Assert.That(restored.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(restored.Experience, Is.EqualTo(11));
            Assert.That(profile.character.cropStates.Single().remaining, Is.EqualTo(2));
            Assert.That(profile.character.playerX, Is.EqualTo(13f));

            var checkpoint = restored.Export();
            checkpoint.skillRanks.Single(entry => entry.skill == SkillId.SoulGrowth).learned = false;
            Assert.That(campaign.Checkpoint("a", checkpoint), Is.True);
            Assert.That(VillageState.Restore(profile.character, rules).IsSkillLearned(SkillId.SoulGrowth), Is.False);
        }

        private static void Depart(VillageCampaign campaign, string identity, IncarnationDeparture route) =>
            Assert.That(campaign.Perform(identity, CampaignAction.DepartIncarnation, null, (int)route, false, out _), Is.True);

        private static void Incarnate(VillageCampaign campaign, string identity)
        {
            Depart(campaign, identity, IncarnationDeparture.KeepAppearance);
            Assert.That(campaign.Perform(identity, CampaignAction.Incarnate, null, 0, false, out _), Is.True);
        }

        private static void StockResources(VillageCampaign campaign, VillageRules rules, string item, int amount)
        {
            var player = VillageState.Restore(campaign.Profile("a").character, rules);
            Assert.That(player.Inventory.TryAdd(item, amount), Is.True);
            Assert.That(campaign.Checkpoint("a", player.Export()), Is.True);
        }

        private static VillageCampaign ReadyCampaign(out VillageRules rules)
        {
            rules = Rules();
            var campaign = new VillageCampaign(rules, Sites, 10, 22);
            Assert.That(campaign.Connect("a", "하나", out _), Is.True);
            Incarnate(campaign, "a");
            Assert.That(campaign.Perform("a", CampaignAction.AcceptFoundation, null, 1, true, out _), Is.True);
            var inventory = VillageState.Restore(campaign.Profile("a").character, rules);
            inventory.Inventory.TryAdd(ItemIds.Timber, 6);
            Assert.That(campaign.Checkpoint("a", inventory.Export()), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.DeliverTimber, null, 1, true, out _), Is.True);
            Assert.That(campaign.Perform("a", CampaignAction.SelectFarmSite, "east", 1, true, out _), Is.True);
            return campaign;
        }

        private static void GiveItem(VillageCampaign campaign, VillageRules rules, string identity)
        {
            if (campaign.Profile(identity).character.awaitingIncarnation)
                Incarnate(campaign, identity);
            var state = VillageState.Restore(campaign.Profile(identity).character, rules);
            Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
            var checkpoint = state.Export();
            checkpoint.playerX = 230;
            checkpoint.playerZ = 150;
            Assert.That(campaign.Checkpoint(identity, checkpoint), Is.True);
        }
    }
}
