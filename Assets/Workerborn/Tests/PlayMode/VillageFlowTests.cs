using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DistantLands.Cozy;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.EventSystems;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
#if !UNITY_SERVER
using MagicaCloth2;
#endif

namespace Workerborn.Tests
{
    public sealed class VillageFlowTests
    {
        private VillagePrototype game;
        private System.Collections.Generic.IReadOnlyList<HarvestableCrop> PotatoCrops =>
            game.Crops.Where(crop => crop.Definition?.ItemId == ItemIds.Potato).ToArray();
        private string saveDirectory;
        private LocalWorld world;
        private PortableCharacter profile;
        private const string Scene = "Assets/Workerborn/Scenes/VillagePrototype.unity";

        [UnitySetUp]
        public IEnumerator LoadVillage()
        {
            saveDirectory = Path.Combine(Application.temporaryCachePath, "workerborn-test-" + Guid.NewGuid().ToString("N"));
            VillageSaveStore.DirectoryOverride = saveDirectory;
            world = LocalWorld.New();
            profile = PortableCharacter.New();
            var rules = new VillageRules { MapId = "solbaram_village", InitialMinute = 480 };
            var initial = new VillageState(rules);
            initial.LearnSkill(SkillId.SoulGrowth);
            WriteWorld(initial.Export(), rules);
            yield return OpenWorld();
            Assert.That(PotatoCrops.Count, Is.EqualTo(12));
            Assert.That(game.Interactables.Count, Is.EqualTo(5));
            Assert.That(game.InRebirthZone, Is.False);
            game.FindInteraction(VillageRole.Farmer).Routine.enabled = false;
        }

        [UnityTearDown]
        public IEnumerator LeaveVillage()
        {
            var creator = SceneManager.GetSceneByPath(CharacterCreationFlow.ScenePath);
            if (creator.isLoaded)
                yield return SceneManager.UnloadSceneAsync(creator);
            if (VillageSession.Instance.HasLocalWorld)
            {
                VillageSession.Instance.ReturnToMenu();
                yield return Until(() => SceneManager.GetActiveScene().name == VillageSession.MenuScene, 10f);
            }
            VillageSaveStore.DirectoryOverride = null;
            if (Directory.Exists(saveDirectory))
                Directory.Delete(saveDirectory, true);
        }

        private IEnumerator OpenWorld()
        {
            VillageSession.Instance.SinglePlayer(world, profile);
            yield return Until(() => SceneManager.GetActiveScene().path == Scene &&
                UnityEngine.Object.FindFirstObjectByType<VillagePrototype>() is { Worker: not null, State: not null }, 10f);
            game = UnityEngine.Object.FindFirstObjectByType<VillagePrototype>();
        }

        private IEnumerator ReopenWorld(VillageSave replacement = null)
        {
            var rules = game.State.Rules;
            VillageSession.Instance.ReturnToMenu();
            yield return Until(() => SceneManager.GetActiveScene().name == VillageSession.MenuScene, 10f);
            if (replacement != null)
                WriteWorld(replacement, rules);
            yield return OpenWorld();
        }

        private void WriteWorld(VillageSave character, VillageRules rules)
        {
            var state = VillageState.Restore(character, rules);
            var campaign = new CampaignRecord
            {
                schema = CampaignRecord.CurrentSchema,
                worldId = world.id,
                world = state.ExportWorld(),
                woodland = character.woodland,
                mounts = character.mounts,
                profiles = new[]
                {
                    new CampaignProfile
                    {
                        identity = "local:" + profile.id, id = profile.id, name = profile.name,
                        character = character.ForStorage(), enteredEra = character.era
                    }
                }
            };
            Directory.CreateDirectory(VillageSaveStore.WorldFolder);
            File.WriteAllText(world.FilePath, JsonUtility.ToJson(campaign));
        }

        [UnityTest]
        public IEnumerator VillagerTakesARealBiteAtBreakfastWhilePlayingTheEatingGesture()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var worker = farmer.GetComponent<HarvestWorker>();
            var saved = worker.CharacterState.Export();
            saved.nourishment = .5d;
            worker.SetCharacterState(VillageState.Restore(saved, game.State.Rules));
            int bread = worker.CharacterState.Inventory.Count(ItemIds.Bread);
            int playerBread = game.State.Inventory.Count(ItemIds.Bread);
            Assert.That(bread, Is.GreaterThan(0));

            farmer.Routine.enabled = true;
            yield return Until(() => worker.IsEating, 3f);
            var animation = worker.GetComponent<WorkerAnimation>();
            var part = game.Settings.FindItem(ItemIds.Bread).EatingPart;
            Assert.That(animation.Gesture, Is.EqualTo(WorkerGesture.Eat));
            var graph = (PlayableGraph)typeof(WorkerAnimation).GetField("graph", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(animation);
            var gaze = graph.GetOutput(0).GetSourcePlayable();
            Assert.That(gaze.GetPlayableType(), Is.EqualTo(typeof(AnimationScriptPlayable)));
            var layers = gaze.GetInput(0);
            Assert.That(layers.GetPlayableType(), Is.EqualTo(typeof(AnimationLayerMixerPlayable)));
            Assert.That(layers.GetInput(0).IsValid(), Is.True, "The base pose must stay connected while the villager eats.");
            Assert.That(layers.GetInput(0).GetPlayableType(), Is.EqualTo(typeof(AnimationMixerPlayable)));
            Assert.That(layers.GetInput(2).GetPlayableType(), Is.EqualTo(typeof(AnimationClipPlayable)));
            Assert.That(part, Is.Not.Null);
            Assert.That(worker.GetComponentsInChildren<CharacterPartInstance>().Any(item => item.Definition == part), Is.True);
            Assert.That(worker.CharacterState.Inventory.Count(ItemIds.Bread), Is.EqualTo(bread));

            yield return Until(() => worker.CharacterState.Inventory.Count(ItemIds.Bread) == bread - 1, 3f);
            Assert.That(worker.IsEating, Is.True);
            Assert.That(worker.CharacterState.Fullness, Is.Positive);
            yield return Until(() => !worker.IsEating, 3f);
            Assert.That(worker.GetComponentsInChildren<CharacterPartInstance>().Any(item => item.Definition == part), Is.False);
            Assert.That(game.State.Inventory.Count(ItemIds.Bread), Is.EqualTo(playerBread));
            var npcSave = game.CaptureSave().characters.Single(character => character.characterId == worker.CharacterId);
            Assert.That(npcSave.npcMealsIssued, Is.True);
            Assert.That(VillageState.Restore(npcSave, game.State.Rules).Inventory.Count(ItemIds.Bread), Is.EqualTo(bread - 1));
        }

        [UnityTest]
        public IEnumerator VillagerTracksTheMovingMerchantAndBuysAMealWithActualGold()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var visitor = farmer.GetComponent<HarvestWorker>();
            var state = visitor.CharacterState;
            Assert.That(state.Inventory.TryRemove(ItemIds.Bread, state.Inventory.Count(ItemIds.Bread)), Is.True);
            Assert.That(state.Inventory.TryRemove(ItemIds.Gold, state.Gold), Is.True);
            int price = ItemCatalog.Get(ItemIds.Bread).Price;
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, price), Is.True);
            var seller = merchant.GetComponent<HarvestWorker>();
            int sellerGold = seller.CharacterState.Gold;
            int listedBefore = seller.CharacterState.PersonalShopCatalog.Count(ItemIds.Bread);
            Vector3 start = game.Worker.StandingPosition;
            Vector3 end = NearbyDestination(9f, direct: true);
            Vector3 direction = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            Assert.That(NavMesh.SamplePosition(start + direction * 4.5f, out var merchantStart, .7f, NavMesh.AllAreas), Is.True);
            Assert.That(visitor.WarpTo(start), Is.True);
            Assert.That(seller.WarpTo(merchantStart.position), Is.True);
            seller.CommandMove(end, walk: true);
            farmer.Routine.enabled = true;

            var agent = visitor.GetComponent<NavMeshAgent>();
            yield return Until(() => visitor.IsInteractingWith(merchant) && agent.hasPath, 2f);
            Vector3 firstGoal = agent.destination;
            yield return Until(() => Vector3.Distance(agent.destination, firstGoal) > .3f &&
                !visitor.InReach(firstGoal, 1f), 2f);
            seller.CommandMove(start, walk: true);
            yield return Until(() => visitor.ShoppingConversation is { Window: ConversationWindow.MerchantShop }, 10f);
            var interaction = visitor.ShoppingConversation;
            Assert.That(merchant.GetComponent<HarvestWorker>().ShoppingConversation, Is.SameAs(interaction));
            var thoughts = game.Hud.GetComponentsInChildren<ConversationThoughtView>(true)
                .Where(thought => thought.Interaction == interaction).ToArray();
            Assert.That(thoughts, Has.Length.EqualTo(1));
            Assert.That(thoughts[0].Owner, Is.SameAs(interaction.Partner));
            Assert.That(thoughts[0].GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo(farmer.DisplayName));
            Assert.That(interaction.Line, Is.EqualTo(merchant.Definition.Dialogue.TextFor(DialogueAction.Shop)));
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(game.Hud.IsShopOpen, Is.False);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.Zero);

            yield return Until(() => state.Inventory.Count(ItemIds.Bread) == 1, 5f);
            Assert.That(state.Gold, Is.Zero);
            Assert.That(seller.CharacterState.Gold, Is.EqualTo(sellerGold + price));
            Assert.That(seller.CharacterState.PersonalShopCatalog.Count(ItemIds.Bread), Is.EqualTo(listedBefore - 1));
            yield return Until(() => visitor.IsEating, 4f);
            yield return Until(() => !state.NpcMealDue, 3f);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.Zero);
            Assert.That(state.Fullness, Is.Positive);
            Assert.That(interaction.IsActive, Is.False);
        }

        public enum LunchScenario { Merchant, PrivateGuestRoomShop, PlayerShop, PlayerShopAfterClosing }
        private static readonly LunchScenario[] LenaLunchScenarios =
            { LunchScenario.Merchant, LunchScenario.PrivateGuestRoomShop, LunchScenario.PlayerShop, LunchScenario.PlayerShopAfterClosing };

        [UnityTest]
        public IEnumerator HungryLenaResolvesHerCurrentDutyAfterBuyingAndEatingLunch(
            [ValueSource(nameof(LenaLunchScenarios))] LunchScenario scenario)
        {
            bool playerShop = scenario is LunchScenario.PlayerShop or LunchScenario.PlayerShopAfterClosing;
            bool guestRoomShop = scenario == LunchScenario.PrivateGuestRoomShop;
            bool afterClosing = scenario == LunchScenario.PlayerShopAfterClosing;
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            var reception = inn.Interior.GetComponentInChildren<VillageFacility>().StandingPoint.position;
            var keeper = game.FindInteraction(VillageRole.Innkeeper);
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var lena = keeper.GetComponent<HarvestWorker>();
            keeper.Routine.enabled = false;
            Assert.That(inn.Interior.Contains(lena.StandingPosition.x, lena.StandingPosition.z), Is.True);
            Assert.That(lena.TryGetReachablePoint(inn.Interior.Arrival.position, 0f, out var inside), Is.True);
            Assert.That(lena.WarpTo(inside), Is.True);
            Assert.That(lena.InReach(reception, 1f), Is.False);
            Assert.That(game.CurrentInterior, Is.Null);
            var state = lena.CharacterState;
            int bread = state.Inventory.Count(ItemIds.Bread);
            if (bread > 0)
                Assert.That(state.Inventory.TryRemove(ItemIds.Bread, bread), Is.True);
            int gold = state.Gold;
            int breadPrice = ItemCatalog.Get(ItemIds.Bread).Price;
            int servings = afterClosing ? 1 : keeper.Definition.MealStockTarget;
            Assert.That(gold, Is.GreaterThanOrEqualTo(servings * breadPrice));
            var seller = merchant.GetComponent<HarvestWorker>();
            int listing = 0;
            int otherListing = 0;
            if (playerShop || guestRoomShop)
            {
                var player = game.Worker;
                Assert.That(player.TryGetReachablePoint(inn.Approach.position, 0f, out var outside), Is.True);
                Assert.That(player.WarpTo(outside), Is.True);
                Assert.That(game.State.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
                listing = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Bread).Id;
                Assert.That(game.State.TryListPersonalShopItem(listing), Is.True);
                if (guestRoomShop)
                {
                    inn.RequestInteraction(player);
                    yield return Until(() => game.CurrentInterior == inn.Interior && !game.IsWorldTransitioning, 4f);
                    var guestDoor = inn.Interior.GuestRoomDoor;
                    guestDoor.RequestInteraction(player);
                    yield return Until(() => game.CurrentInterior == inn.Interior.GuestRoom && !game.IsWorldTransitioning, 8f);
                    Assert.That(game.CanVisitArea(player, player.StandingPosition), Is.True);
                    Assert.That(game.TryMeasureRoute(lena, player.StandingPosition, 1f, out _, out _), Is.False);
                    Assert.That(lena.WarpTo(guestDoor.Approach.position), Is.True);
                    Assert.That(game.UseBuildingDoor(lena, guestDoor), Is.False);
                    Assert.That(lena.SharesMap(inn.Interior.Arrival.position), Is.True);
                    var allowed = typeof(NpcDefinition).GetField("allowedInteriorIds", BindingFlags.Instance | BindingFlags.NonPublic);
                    var original = allowed.GetValue(keeper.Definition);
                    try
                    {
                        allowed.SetValue(keeper.Definition, new[] { inn.Interior.GuestRoom.Id });
                        Assert.That(game.TryMeasureRoute(lena, player.StandingPosition, 1f, out var allowedDoor, out _), Is.True);
                        Assert.That(allowedDoor, Is.SameAs(guestDoor));
                    }
                    finally
                    {
                        allowed.SetValue(keeper.Definition, original);
                    }
                }
                else
                    seller = player;
                if (scenario == LunchScenario.PlayerShop)
                {
                    Assert.That(game.State.Inventory.TryAdd(ItemIds.Bread, servings + 1), Is.True);
                    otherListing = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Bread && !entry.IsListed).Id;
                    Assert.That(game.State.TryListPersonalShopItem(otherListing), Is.True);
                }
            }
            game.State.AdvanceTime((721f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;

            Assert.That(state.NpcMealDue, Is.True);
            Assert.That(game.TryMeasureRoute(lena, seller.StandingPosition, merchant.InteractionDistance * .7f,
                out var firstDoor, out _), Is.True);
            Assert.That(firstDoor, Is.SameAs(inn.Interior.Exit));
            keeper.Routine.enabled = true;
            yield return Until(() => lena.SharesMap(inn.Approach.position), 10f);
            Assert.That(game.CurrentInterior, Is.SameAs(guestRoomShop ? inn.Interior.GuestRoom : null));
            var shopWindow = playerShop ? ConversationWindow.PersonalShop : ConversationWindow.MerchantShop;
            yield return Until(() => lena.ShoppingConversation?.Window == shopWindow, 25f);
            Assert.That(lena.ShoppingConversation.Partner, Is.SameAs(seller));
            var shopping = lena.ShoppingConversation;
            if (afterClosing)
                game.State.AdvanceTime((1201f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return Until(() => state.Inventory.Count(ItemIds.Bread) == servings, 7f);
            Assert.That(shopping.IsActive, Is.True);
            yield return Until(() => state.Gold == gold - servings * breadPrice && state.Fullness > 0 && !state.NpcMealDue, 7f);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.EqualTo(servings - 1));
            if (playerShop)
                Assert.That(game.State.FindPersonalShopListing(listing), Is.Null);
            if (otherListing != 0)
                Assert.That(game.State.FindPersonalShopListing(otherListing).Quantity, Is.EqualTo(2));
            if (guestRoomShop)
                Assert.That(game.State.FindPersonalShopListing(listing).Quantity, Is.EqualTo(1));
            if (afterClosing)
            {
                yield return Until(() => keeper.CurrentActivity == NpcActivity.Idle, 6f);
                Assert.That(lena.SharesMap(inn.Approach.position), Is.True);
                Assert.That(lena.GetComponent<NavMeshAgent>().hasPath, Is.False);
            }
            else
            {
                yield return Until(() => keeper.CurrentActivity == NpcActivity.Working && lena.InReach(reception, .5f), 30f);
                Assert.That(inn.Interior.Contains(lena.StandingPosition.x, lena.StandingPosition.z), Is.True);
                Assert.That(state.Inventory.Count(ItemIds.Bread), Is.EqualTo(servings - 1));
            }
        }

        [UnityTest]
        public IEnumerator QuestStageSwitchesAResidentToAnAuthoredFacilityAndReleasesThemBackToWork()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var resident = farmer.GetComponent<HarvestWorker>();
            var quest = game.Settings.GetQuests(farmer.Definition).Introduction;
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            var facility = inn.Interior.GetComponentInChildren<VillageFacility>();
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var assignment = new QuestNpcState();
            typeof(QuestNpcState).GetField("characterId", fields).SetValue(assignment, resident.CharacterId);
            typeof(QuestNpcState).GetField("stages", fields).SetValue(assignment, DialogueQuestStage.Available);
            typeof(QuestNpcState).GetField("facility", fields).SetValue(assignment, facility.FacilityType);
            var assignments = typeof(QuestDefinition).GetField("npcStates", fields);
            var original = assignments.GetValue(quest);
            Assert.That(quest.DialogueStage(game.State), Is.EqualTo(DialogueQuestStage.Available));

            try
            {
                game.State.AdvanceTime((601f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
                farmer.Routine.enabled = true;
                yield return Until(() => resident.ActiveCrop != null, 5f);

                assignments.SetValue(quest, new[] { assignment });
                yield return Until(() => farmer.CurrentActivity == NpcActivity.Event, 30f);
                Assert.That(resident.ActiveCrop, Is.Null);
                Assert.That(resident.InReach(facility.StandingPoint.position, .5f), Is.True);
                Assert.That(game.CurrentInterior, Is.Null);

                game.State.AcceptIntroQuest();
                yield return Until(() => resident.ActiveCrop != null, 30f);
                Assert.That(resident.SharesMap(inn.Approach.position), Is.True);
            }
            finally
            {
                assignments.SetValue(quest, original);
            }
        }

        [UnityTest]
        public IEnumerator HungryInnkeeperBuysAndEatsPlayerShopFoodWhileTheDialogueStaysOpen()
        {
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            var keeper = game.FindInteraction(VillageRole.Innkeeper);
            var visitor = keeper.GetComponent<HarvestWorker>();
            keeper.Routine.enabled = false;
            Assert.That(game.Worker.TryGetReachablePoint(inn.Approach.position, 0f, out var landing), Is.True);
            Assert.That(game.Worker.WarpTo(landing), Is.True);
            inn.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == inn.Interior && !game.IsWorldTransitioning, 4f);

            game.State.AdvanceTime((660f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var saved = visitor.CharacterState.Export();
            saved.nourishment = .60d;
            saved.fullness = 0d;
            visitor.SetCharacterState(VillageState.Restore(saved, game.State.Rules));
            var state = visitor.CharacterState;
            int bread = state.Inventory.Count(ItemIds.Bread);
            if (bread > 0)
                Assert.That(state.Inventory.TryRemove(ItemIds.Bread, bread), Is.True);
            int sellerGold = game.State.Gold;
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Bread, 2), Is.True);
            int listing = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Bread).Id;
            Assert.That(game.State.TryListPersonalShopItem(listing), Is.True);
            Assert.That(game.Worker.WarpTo(visitor.StandingPosition), Is.True);
            game.Hud.OpenDialogue(keeper);
            var dialogue = game.Worker.Conversation;
            Assert.That(state.NpcMealDue, Is.False);

            keeper.Routine.enabled = true;
            yield return Until(() => visitor.ShoppingConversation is { Window: ConversationWindow.PersonalShop }, 3f);
            Assert.That(game.Worker.ObservedConversation, Is.SameAs(visitor.ShoppingConversation));
            Assert.That(game.Worker.Conversation, Is.SameAs(dialogue));
            Assert.That(game.Hud.IsSpeakingWith(keeper), Is.True);
            yield return Until(() => visitor.IsEating, 8f);
            Assert.That(game.State.Gold, Is.EqualTo(sellerGold + 2 * ItemCatalog.Get(ItemIds.Bread).Price));
            Assert.That(game.State.FindPersonalShopListing(listing), Is.Null);
            yield return Until(() => state.Fullness > 0, 3f);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.EqualTo(1));
            Assert.That(game.Hud.IsSpeakingWith(keeper), Is.True);
        }

        [UnityTest]
        public IEnumerator AnInnkeeperWithAnEmptyPurseEarnsLunchMoneyFromTheReceptionShift()
        {
            var keeper = game.FindInteraction(VillageRole.Innkeeper);
            var resident = keeper.GetComponent<HarvestWorker>();
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            keeper.Routine.enabled = false;
            game.State.AdvanceTime((660f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var state = resident.CharacterState;
            int bread = state.Inventory.Count(ItemIds.Bread);
            if (bread > 0)
                Assert.That(state.Inventory.TryRemove(ItemIds.Bread, bread), Is.True);
            if (state.Gold > 0)
                Assert.That(state.Inventory.TryRemove(ItemIds.Gold, state.Gold), Is.True);
            keeper.Routine.IssueProvisions(new CharacterSave { npcMealsIssued = true, npcShoppingGoldIssued = true, npcLastPaidDay = game.State.Day - 1 });
            var facility = inn.Interior.GetComponentInChildren<VillageFacility>();
            var reception = facility.StandingPoint.position;
            var workDirection = facility.StandingDirection.Value;
            Assert.That(resident.TryGetReachablePoint(reception, 0f, out var point), Is.True);
            Assert.That(resident.WarpTo(point), Is.True);
            resident.transform.rotation = Quaternion.LookRotation(-workDirection);
            keeper.Routine.enabled = true;

            int wage = keeper.Definition.DailySchedule.Single(entry => entry.Activity == NpcActivity.Working).GoldPerWorkDay;
            yield return Until(() => state.Gold == wage && keeper.CurrentActivity == NpcActivity.Working, 3f);
            yield return Until(() => resident.GetComponent<WorkerAnimation>().StandingTurnAngle != 0f, 1f);
            yield return Until(() => Vector3.Dot(resident.transform.forward, workDirection) > .999f, 2f);
            Assert.That(wage, Is.GreaterThanOrEqualTo(ItemCatalog.Get(ItemIds.Bread).Price));
            Assert.That(keeper.Routine.LastPaidDay, Is.EqualTo(game.State.Day));
            Assert.That(game.Worker.TryGetReachablePoint(inn.Approach.position, 0f, out var outside), Is.True);
            Assert.That(game.Worker.WarpTo(outside), Is.True);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
            Assert.That(game.State.TryListPersonalShopItem(game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Bread).Id), Is.True);
            game.State.AdvanceTime((721f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return Until(() => state.Fullness > 0 && !state.NpcMealDue, 25f);
            yield return Until(() => keeper.CurrentActivity == NpcActivity.Working && resident.InReach(reception, .5f), 25f);
            Assert.That(state.Gold, Is.EqualTo(wage - ItemCatalog.Get(ItemIds.Bread).Price));
        }

        [UnityTest]
        public IEnumerator VillagersExchangeMorningGreetingsWithoutLosingTheirWalkingRoute()
        {
            game.State.AdvanceTime((620f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var passer = farmer.GetComponent<HarvestWorker>();
            var listener = merchant.GetComponent<HarvestWorker>();
            Vector3 start = game.Worker.StandingPosition;
            Vector3 endpoint = NearbyDestination(8f, direct: true);
            Vector3 close = start + (endpoint - start).normalized * 2f;
            Assert.That(NavMesh.SamplePosition(close, out var nearby, .6f, NavMesh.AllAreas), Is.True);
            Assert.That(passer.WarpTo(start), Is.True);
            Assert.That(listener.WarpTo(nearby.position), Is.True);
            Assert.That(passer.HasDirectPathTo(listener), Is.True);

            farmer.Routine.enabled = true;
            passer.CommandMove(endpoint, walk: true);
            var agent = passer.GetComponent<NavMeshAgent>();
            Vector3 originalDestination = agent.destination;
            Assert.That(farmer.Routine.TryFindConversation(passing: true, 4f), Is.True);
            Assert.That(NpcIsSaying("노아, 벌써 가게 열러 가?"), Is.True);
            Assert.That(passer.IsWalking, Is.True);
            Assert.That(agent.destination, Is.EqualTo(originalDestination));
            Assert.That(game.Hud.WorldActionsLocked, Is.False);

            yield return Until(() => NpcIsSaying("응, 미라. 이따 봐!"), 3.5f);
            Assert.That(passer.IsWalking, Is.True);
            Assert.That(agent.destination, Is.EqualTo(originalDestination));
        }

        [UnityTest]
        public IEnumerator SmallTalkGroupsGreetingsAndRumorsAwayFromMirasJobChoices()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            game.Hud.OpenDialogue(farmer);
            var interaction = game.Worker.Conversation;
            Assert.That(interaction.Shared, Is.False);
            var window = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            yield return Until(() => window.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "아르바이트"), 4f);
            var mainChoices = window.transform.Find("Opening content/Dialogue choices");
            Assert.That(mainChoices.GetComponentsInChildren<Button>().Select(button => button.GetComponentInChildren<TMP_Text>().text),
                Does.Not.Contain("아침 인사").And.Not.Contain("안부 묻기").And.Not.Contain("대화 공유"));
            string opening = interaction.Line;
            Button smallTalk = FindButton(window, "대화하기");
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(((RectTransform)smallTalk.transform).anchoredPosition.y, Is.Negative);
            Assert.That(((RectTransform)mainChoices).anchorMin.y, Is.Zero);
            smallTalk.onClick.Invoke();
            Assert.That(FindButton(window, "주변 소문"), Is.Not.Null);
            Assert.That(interaction.Line, Is.EqualTo(opening));
            FindButton(window, "돌아가기").onClick.Invoke();
            Assert.That(FindButton(window, "아르바이트"), Is.Not.Null);
            Assert.That(interaction.Line, Is.EqualTo(opening));
            FindButton(window, "대화하기").onClick.Invoke();
            FindButton(window, "안부 묻기").onClick.Invoke();
            Assert.That(interaction.Line, Is.EqualTo("미라, 잘 잤어?"));
            Assert.That(window.CanLeave, Is.False);
            var next = window.GetComponentsInChildren<Button>(true)
                .Single(button => button.GetComponentInChildren<TMP_Text>(true)?.text == "다음");
            yield return Until(() => next.gameObject.activeInHierarchy, 2f);
            Assert.That(interaction.HasNextLine, Is.True);
            next.onClick.Invoke();
            Assert.That(interaction.Line, Is.EqualTo("응. 오늘은 닭보다 먼저 일어났어."));
            Assert.That(interaction.HasNextLine, Is.False);
            var lockButton = window.transform.Find("Opening content/Conversation sharing").GetComponent<Button>();
            var locked = lockButton.image.sprite;
            Assert.That(lockButton.GetComponentInChildren<TMP_Text>(), Is.Null);
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(lockButton.transform) });
                yield return Until(() => game.Hud.GetComponentInChildren<WorldTooltipView>()?.Label.text == "대화 공유", 1f);
                lockButton.onClick.Invoke();
                Assert.That(interaction.Shared, Is.True);
                Assert.That(lockButton.image.sprite, Is.Not.SameAs(locked));
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator AConversationWithinTheHeadArcLeavesTheFeetPlanted()
        {
            var player = game.Worker;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var resident = farmer.GetComponent<HarvestWorker>();
            Assert.That(resident.WarpTo(NearbyDestination(1.25f, direct: true)), Is.True);
            var toward = Vector3.ProjectOnPlane(resident.StandingPosition - player.StandingPosition, Vector3.up);
            var facing = Quaternion.AngleAxis(-33f, Vector3.up) * Quaternion.LookRotation(toward);
            player.transform.rotation = facing;
            farmer.RequestInteraction(player);
            var motion = player.GetComponent<WorkerAnimation>();
            yield return new WaitForSeconds(.6f);
            Assert.That(motion.Gaze.yaw, Is.GreaterThan(12f));
            Assert.That(motion.StandingTurnAngle, Is.Zero);
            Assert.That(Quaternion.Angle(player.transform.rotation, facing), Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator ALiftReplacesAnApproachTurnAndReleaseFindsFreeGround()
        {
            var player = game.Worker;
            var passenger = game.FindInteraction(VillageRole.Farmer).GetComponent<HarvestWorker>();
            Assert.That(passenger.WarpTo(NearbyDestination(.55f, direct: true)), Is.True);
            var toward = Vector3.ProjectOnPlane(passenger.StandingPosition - player.StandingPosition, Vector3.up).normalized;
            player.transform.rotation = Quaternion.LookRotation(toward);
            player.TurnInPlace(Vector3.Cross(toward, Vector3.up));
            Assert.That(player.Lift(passenger), Is.True);
            player.TurnInPlace(toward);
            yield return Until(() => player.CarryPhase >= .7f, 3f);
            for (float until = Time.time + 1.1f; Time.time < until; )
            {
                Assert.That(Vector3.Dot(player.transform.forward, -toward), Is.GreaterThan(.99f));
                yield return null;
            }
            var start = player.StandingPosition;
            Assert.That(player.TryLanding(start + toward * .55f, 25f, out _), Is.False);
            Assert.That(player.ResolveLanding(start + toward * .55f, 25f, out var adjusted), Is.True);
            Assert.That(adjusted.Yaw, Is.EqualTo(25f));
            Assert.That(player.TryLanding(adjusted.Position, adjusted.Yaw, out _), Is.True);
            player.LeavePiggyback();
            yield return Until(() => !passenger.RidingPerson, 3f);
            Assert.That(player.InReach(start, .05f), Is.True);
            Assert.That(passenger.InReach(start, CarryLanding.MaxDistance), Is.True);
            Assert.That(passenger.InReach(start, HarvestWorker.SeatSpaceRadius * 2f), Is.False);
        }

        [UnityTest]
        public IEnumerator ActionBubblePassesRightAndMiddleDragsToTheCameraOnly()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            int cancels = 0;
            game.Hud.ShowActionBubble(this, game.Hud.Library.PutDownIcon, () => cancels++);
            try
            {
                yield return null;
                var bubble = game.Hud.GetComponentInChildren<SkillBalloonView>();
                yield return null; // Project the active bubble in LateUpdate.
                foreach (ushort buttons in new ushort[] { 2, 4 })
                {
                    Vector2 start = Center(bubble.transform);
                    Assert.That(game.Targeting.UiAt(start).GetComponentInParent<SkillBalloonView>(), Is.SameAs(bubble));
                    float yaw = game.CameraRig.CaptureOrbit().Yaw;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = start, buttons = buttons });
                    yield return null;
                    var delta = Vector2.right * 60f;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = start + delta, delta = delta, buttons = buttons });
                    yield return null;
                    Assert.That(game.CameraRig.IsOrbiting, Is.True);
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(game.CameraRig.CaptureOrbit().Yaw, yaw)), Is.GreaterThan(1f));
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = start + delta });
                    yield return null;
                    Assert.That(game.CameraRig.RightClickThisFrame, Is.False);
                    Assert.That(cancels, Is.Zero);
                }
            }
            finally
            {
                game.Hud.HideActionBubble(this);
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator StartingADialogueTurnsIdleParticipantsAndBlocksIndependentWorldActions()
        {
            var player = game.Worker;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var resident = farmer.GetComponent<HarvestWorker>();
            var near = NearbyDestination(1f, direct: true);
            Assert.That(resident.WarpTo(near), Is.True);
            Vector3 start = player.StandingPosition;
            Vector3 direction = Vector3.ProjectOnPlane(near - player.StandingPosition, Vector3.up).normalized;
            player.transform.rotation = Quaternion.LookRotation(-direction);
            resident.transform.rotation = Quaternion.LookRotation(direction);
            resident.SetDutyDirection(direction);
            Assert.That(resident.CommandEmote(ConversationGesture.Wave), Is.Positive);

            farmer.RequestInteraction(player);
            Assert.That(game.Hud.IsDialogueOpen, Is.True);
            Assert.That(Vector3.Dot(player.transform.forward, direction), Is.LessThan(-.99f));
            Assert.That(Vector3.Dot(resident.transform.forward, -direction), Is.LessThan(-.99f));
            var crop = PotatoCrops.First();
            player.CommandHarvest(crop);
            var door = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(entry => entry.BuildingId == "inn");
            door.RequestInteraction(player);
            Assert.That(player.Action, Is.EqualTo(WorkerAction.Idle));
            Assert.That(player.PlannedCrop, Is.Null);
            Assert.That(player.IsInteractingWith(door), Is.False);
            var animation = player.GetComponent<WorkerAnimation>();
            yield return Until(() => animation.StandingTurnAngle != 0f && animation.StandingTurnProgress > .2f, 2f);
            Assert.That(Vector3.Dot(player.transform.forward, direction), Is.LessThan(.99f));
            yield return Until(() => Vector3.Dot(player.transform.forward, direction) > .999f &&
                Vector3.Dot(resident.transform.forward, -direction) > .999f && animation.StandingTurnAngle == 0f, 2f);
            Assert.That(Vector3.Distance(player.StandingPosition, start), Is.LessThan(.02f));
            Assert.That(Vector3.Distance(resident.StandingPosition, near), Is.LessThan(.02f));

            player.CommandMove(NearbyDestination(2f, direct: true));
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(player.Action, Is.EqualTo(WorkerAction.Moving));
            yield return Until(() => Vector3.Dot(resident.transform.forward, direction) > .999f, 2f);
            Assert.That(Vector3.Distance(resident.StandingPosition, near), Is.LessThan(.02f));
        }

        [UnityTest]
        public IEnumerator ConversationBubbleFollowsTheSpeakerInOneFrameAndClampsToTheScreen()
        {
            var merchant = game.FindInteraction(VillageRole.Merchant);
            merchant.Routine.enabled = false;
            Assert.That(merchant.GetComponent<HarvestWorker>().WarpTo(game.Worker.StandingPosition), Is.True);
            var camera = game.WorldCamera;
            var rig = game.CameraRig;
            rig.enabled = false;
            try
            {
                MoveSpeakerProjection(.5f);
                game.Hud.OpenDialogue(merchant);
                var panel = game.Hud.GetComponentInChildren<ConversationWindowView>();
                yield return null;

                MoveSpeakerProjection(.64f);
                yield return null;
                Assert.That(PickupNames.TryProject(game, game.Hud.CanvasRect, merchant.transform.position,
                    merchant.NamePosition, out var speakerPoint, out _), Is.True);
                Rect canvas = game.Hud.CanvasRect.rect;
                Assert.That(panel.Rect.anchoredPosition.x, Is.EqualTo(speakerPoint.x - canvas.center.x).Within(.1f));

                MoveSpeakerProjection(.99f);
                yield return null;
                float right = canvas.xMax - panel.Rect.rect.width * .5f - 10f;
                Assert.That(panel.Rect.anchoredPosition.x, Is.EqualTo(right - canvas.center.x).Within(.1f));
            }
            finally
            {
                rig.enabled = true;
            }

            void MoveSpeakerProjection(float x)
            {
                float depth = camera.WorldToViewportPoint(merchant.NamePosition).z;
                camera.transform.position += merchant.NamePosition - camera.ViewportToWorldPoint(new Vector3(x, .5f, depth));
            }
        }

        [UnityTest]
        public IEnumerator ScriptedConversationBubbleMovesBetweenTheActualSpeakers()
        {
            var merchant = game.FindInteraction(VillageRole.Merchant);
            merchant.Routine.enabled = false;
            var resident = merchant.GetComponent<HarvestWorker>();
            var sequence = new NpcConversation();
            SetField(sequence, "lines", new[] { Line(true), Line(false), Line(true) });
            var rig = game.CameraRig;
            rig.enabled = false;
            try
            {
                Vector3 nearby = game.Worker.StandingPosition + game.WorldCamera.transform.right * 1.6f;
                Assert.That(NavMesh.SamplePosition(nearby, out var destination, 1f, NavMesh.AllAreas), Is.True);
                Assert.That(resident.WarpTo(destination.position), Is.True);
                game.Hud.OpenDialogue(merchant);
                var conversation = game.Worker.Conversation;
                var panel = game.Hud.GetComponentInChildren<ConversationWindowView>();
                Assert.That(conversation.SelectTopic(sequence), Is.True);
                float? previousX = null;
                foreach (var expected in new[] { resident, game.Worker, resident })
                {
                    Assert.That(conversation.TryAdvanceLine(out var actor, out _), Is.True);
                    Assert.That(actor, Is.SameAs(expected));
                    panel.Refresh();
                    if (previousX.HasValue)
                        Assert.That(panel.Rect.localScale.y, Is.LessThan(1f), "A speaker change with identical text still animates.");
                    yield return null;
                    Vector3 point = expected == resident ? merchant.NamePosition : game.PlayerActor.NamePosition;
                    Assert.That(PickupNames.TryProject(game, game.Hud.CanvasRect, expected.StandingPosition,
                        point, out var local, out _), Is.True);
                    Rect canvas = game.Hud.CanvasRect.rect;
                    float halfWidth = panel.Rect.rect.width * .5f + 10f;
                    Assert.That(panel.Rect.anchoredPosition.x,
                        Is.EqualTo(Mathf.Clamp(local.x, canvas.xMin + halfWidth, canvas.xMax - halfWidth) - canvas.center.x).Within(.1f));
                    if (previousX.HasValue)
                        Assert.That(Mathf.Abs(panel.Rect.anchoredPosition.x - previousX.Value), Is.GreaterThan(5f));
                    previousX = panel.Rect.anchoredPosition.x;
                    Assert.That(panel.transform.Find("Opening content/Speaker").GetComponent<TMP_Text>().text,
                        Is.EqualTo(conversation.NameOf(expected)));
                }
            }
            finally
            {
                rig.enabled = true;
            }

            static NpcConversationLine Line(bool partnerSpeaks)
            {
                object line = new NpcConversationLine();
                SetField(line, "partnerSpeaks", partnerSpeaks);
                SetField(line, "text", "안녕하세요.");
                return (NpcConversationLine)line;
            }

            static void SetField(object instance, string field, object value) =>
                instance.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(instance, value);
        }

        [UnityTest]
        public IEnumerator OwnDialogueThoughtIsHiddenAndAnotherConversationStillShowsItsRecipient()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var mira = farmer.GetComponent<HarvestWorker>();
            var noah = merchant.GetComponent<HarvestWorker>();
            var player = game.Worker;
            Assert.That(mira.WarpTo(player.StandingPosition), Is.True);
            Assert.That(noah.WarpTo(player.StandingPosition), Is.True);
            game.Hud.OpenDialogue(farmer);
            var incoming = mira.IncomingConversation;
            var outgoing = game.StartConversation(mira, merchant);
            Assert.That(outgoing, Is.Not.Null);
            Assert.That(mira.IncomingConversation, Is.SameAs(incoming));
            yield return null;

            var thoughts = game.Hud.GetComponentsInChildren<ConversationThoughtView>();
            Assert.That(thoughts.Any(thought => thought.Interaction == incoming), Is.False);
            Assert.That(thoughts.Any(thought => thought.Owner == noah && thought.Interaction == outgoing), Is.True);
            outgoing.End();
            Assert.That(incoming.IsActive, Is.True);
        }

        [UnityTest]
        public IEnumerator VillagersOnlyChatWithASeatedNeighbourWhenAlreadyInReach()
        {
            game.State.AdvanceTime((1280f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var seated = farmer.GetComponent<HarvestWorker>();
            var visitor = merchant.GetComponent<HarvestWorker>();
            farmer.Routine.enabled = true;
            yield return null;
            Assert.That(seated.WarpTo(game.Worker.StandingPosition), Is.True);
            Vector3 fartherAway = NearbyDestination(direct: true);
            Assert.That(visitor.WarpTo(fartherAway), Is.True);
            Assert.That(seated.ToggleSit(), Is.True);
            Vector3 seat = seated.StandingPosition;
            Assert.That(merchant.Routine.TryFindConversation(passing: false, 7f), Is.False);
            Assert.That(visitor.Action, Is.EqualTo(WorkerAction.Idle));
            Assert.That(visitor.GetComponent<NavMeshAgent>().hasPath, Is.False);

            Vector3 towardsVisitor = Vector3.ProjectOnPlane(fartherAway - seat, Vector3.up).normalized;
            Assert.That(visitor.WarpTo(seat + towardsVisitor * 1.15f), Is.True);
            Assert.That(visitor.InReach(seat, farmer.InteractionDistance), Is.True);
            Assert.That(merchant.Routine.TryFindConversation(passing: false, 7f), Is.True);
            Assert.That(visitor.Action, Is.EqualTo(WorkerAction.Idle));
            yield return Until(() => NpcIsSaying("미라, 옆자리 비었어?"), 5f);
            yield return Until(() => NpcIsSaying("응. 노아도 잠깐 앉았다 가."), 4f);
            Assert.That(seated.Action, Is.EqualTo(WorkerAction.Sitting));
            Assert.That(seated.StandingPosition, Is.EqualTo(seat));
            Assert.That(farmer.CurrentActivity, Is.EqualTo(NpcActivity.Talking));

            var previous = seated.Conversation;
            game.Hud.OpenDialogue(farmer);
            Assert.That(previous.IsActive, Is.False);
            yield return null;
            Assert.That(game.Hud.IsSpeakingWith(farmer), Is.True);
            Assert.That(seated.Action, Is.EqualTo(WorkerAction.Sitting));
            Assert.That(seated.Conversation, Is.SameAs(game.Worker.Conversation));
        }

        [UnityTest]
        public IEnumerator ClickMovementKeepsItsPaceUntilArrivalOnAStraightPath()
        {
            var player = game.Worker;
            var agent = player.GetComponent<NavMeshAgent>();
            Vector3 destination = NearbyDestination(4f, direct: true);

            player.CommandMove(destination);
            Assert.That(player.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(agent.autoBraking, Is.False);
            float pace = agent.speed;
            yield return Until(() => agent.hasPath && agent.remainingDistance is > .2f and < .7f, 3f);
            Assert.That(agent.velocity.magnitude, Is.EqualTo(pace).Within(pace * .15f));
            yield return Until(() => player.Action == WorkerAction.Idle, 2f);
            Assert.That(player.InReach(destination, .22f), Is.True);
            Assert.That(agent.hasPath, Is.False);
        }

        [UnityTest]
        public IEnumerator ClickingAWalkingVillagerFollowsUntilThePlayerChoosesAnotherDestination()
        {
            var target = game.FindInteraction(VillageRole.Farmer);
            var villager = target.GetComponent<HarvestWorker>();
            var player = game.Worker;
            var inventory = game.Hud.OpenWindow("inventory");
            Vector3 start = player.StandingPosition;
            Vector3 destination = NearbyDestination(8f, direct: true);
            Vector3 direction = Vector3.ProjectOnPlane(destination - start, Vector3.up).normalized;
            Assert.That(villager.WarpTo(start + direction * 2.6f), Is.True);
            villager.CommandMove(destination, walk: true);
            var villagerAgent = villager.GetComponent<NavMeshAgent>();
            Vector3 originalDestination = villagerAgent.destination;

            target.RequestInteraction(player);
            yield return Until(() => game.Hud.IsSpeakingWith(target), 3f);
            Assert.That(player.InReach(villager.StandingPosition, target.InteractionDistance + .1f), Is.True);
            Assert.That(game.ControlsBlocked, Is.False);
            Assert.That(inventory.IsOpen, Is.True);
            float minute = game.State.Minute;
            yield return Until(() => player.IsWalking && !player.InReach(start, 2.2f) &&
                player.InReach(villager.StandingPosition, 2.6f), 5f);
            Assert.That(game.Hud.IsSpeakingWith(target), Is.True);
            Assert.That(villager.IsWalking, Is.True);
            Assert.That(villagerAgent.destination, Is.EqualTo(originalDestination));
            Assert.That(game.State.Minute, Is.GreaterThan(minute));

            float walkTogetherUntil = Time.time + .7f;
            while (Time.time < walkTogetherUntil)
            {
                Assert.That(player.IsWalking, Is.True);
                Assert.That(villager.IsWalking, Is.True);
                yield return null;
            }

            var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            Vector3 manualDestination = NearbyDestination(2.8f, direct: true);
            player.CommandMove(manualDestination);
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(dialogue.IsClosing, Is.True);
            Assert.That(villagerAgent.destination, Is.EqualTo(originalDestination));
            yield return Until(() => player.InReach(manualDestination, .22f), 3f);
        }

        [UnityTest]
        public IEnumerator AFireLitDuringDialogueDivertsBothWalkersAndTheyStillReachTheDestination()
        {
            var target = game.FindInteraction(VillageRole.Farmer);
            var leader = target.GetComponent<HarvestWorker>();
            var player = game.Worker;
            Vector3 start = player.StandingPosition;
            Vector3 end = NearbyDestination(9f, direct: true);
            Vector3 heading = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            Assert.That(leader.WarpTo(start + heading * 2.6f), Is.True);
            leader.CommandMove(end, walk: true);
            target.RequestInteraction(player);
            yield return Until(() => game.Hud.IsSpeakingWith(target) && player.IsWalking, 4f);

            // Change the live world after both agents have committed to
            // their paths. This fire has no obstacle or physics collider.
            var state = game.State;
            var recipe = state.Rules.IgnitionRecipes[0];
            var mid = Vector3.Lerp(leader.StandingPosition, end, .5f);
            var record = state.ExportWorld();
            var fire = new FirePoint(mid.x, mid.z);
            record.fires = new[] { new HeatSource
                { recipe = recipe.id, point = fire, expiresAt = state.WorldMinute + 60 } };
            state.ApplyWorld(record);

            float deadline = Time.time + 10f;
            while (Time.time < deadline)
            {
                CheckClear(player);
                CheckClear(leader);
                if (leader.InReach(end, .25f) && player.InReach(end, target.InteractionDistance + .3f)) break;
                yield return null;
            }
            Assert.That(leader.InReach(end, .25f), Is.True);
            Assert.That(player.InReach(end, target.InteractionDistance + .3f), Is.True);
            Assert.That(game.Hud.IsSpeakingWith(target), Is.True);

            void CheckClear(HarvestWorker actor)
            {
                Vector3 position = actor.StandingPosition;
                Assert.That(new FirePoint(position.x, position.z).Within(fire, recipe.ContactRadius), Is.False);
                Assert.That(actor.CharacterState.BurningSeconds, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator QuestWalkResumesTheUnreadLineAndWaitsForBothCharactersAtItsCheckpoints()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var leader = farmer.GetComponent<HarvestWorker>();
            var player = game.Worker;
            var quest = game.Settings.GetQuests(farmer.Definition).Introduction;
            var start = player.StandingPosition;
            var end = NearbyDestination(9f, direct: true);
            Assert.That(player.TryGetReachablePoint(Vector3.Lerp(start, end, .5f), 0f, out var midpoint), Is.True);
            var firstType = ScriptableObject.CreateInstance<VillageFacilityType>();
            var lastType = ScriptableObject.CreateInstance<VillageFacilityType>();
            var firstPoint = new GameObject("Quest walk checkpoint");
            var lastPoint = new GameObject("Quest walk destination");
            firstPoint.transform.position = midpoint;
            lastPoint.transform.position = end;
            firstPoint.AddComponent<VillageFacility>().Bind(firstType);
            lastPoint.AddComponent<VillageFacility>().Bind(lastType);

            const string firstLine = "마을 길을 같이 걸어 보자.";
            const string resumeLine = "여기는 밭에서 돌아오는 길이야.";
            const string finalLine = "여기까지가 오늘 걸을 길이야.";
            var walk = new QuestWalkDefinition();
            SetField(walk, "characterId", leader.CharacterId);
            var first = new QuestWalkCheckpoint();
            SetField(first, "destination", firstType);
            SetField(first, "lines", new[] { Line(firstLine, ConversationGesture.Point), Line(resumeLine) });
            var condition = new DialogueRequirement();
            SetField(condition, "kind", DialogueRequirementKind.ItemCount);
            SetField(condition, "item", game.Settings.FindItem(ItemIds.Branch));
            SetField(condition, "minimum", game.State.Inventory.Count(ItemIds.Branch) + 1);
            SetField(first, "requirements", new[] { condition });
            var last = new QuestWalkCheckpoint();
            SetField(last, "destination", lastType);
            SetField(last, "lines", new[] { Line(finalLine) });
            SetField(last, "requireDialogueCompletion", true);
            SetField(walk, "checkpoints", new[] { first, last });
            var walkField = typeof(QuestDefinition).GetField("walkAndTalk", BindingFlags.Instance | BindingFlags.NonPublic);
            var original = walkField.GetValue(quest);
            var rules = game.State.Rules;
            using var pause = game.ClockPauses.PauseWhile(() => game.State.IsQuestWalkActive(quest.Id));

            try
            {
                walkField.SetValue(quest, walk);
                quest.RegisterRules(rules);
                game.State.AcceptIntroQuest();
                Assert.That(leader.WarpTo(start), Is.True);
                farmer.Routine.enabled = true;

                farmer.RequestInteraction(player);
                yield return Until(() => game.Hud.CurrentDialogue?.Line == firstLine, 2f);
                var gesture = leader.GetComponent<WorkerAnimation>().CurrentEmote;
                Assert.That(gesture.gesture, Is.EqualTo((int)ConversationGesture.Point));
                Assert.That((gesture.x, gesture.z), Is.EqualTo((midpoint.x, midpoint.z)));
                var panel = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
                yield return Until(() => leader.IsWalking && player.IsWalking, 3f);
                Assert.That(game.ClockPauses.IsPaused, Is.True);
                Assert.That(panel.CanLeave, Is.True);
                Assert.That(player.AcceptsDirectMovement, Is.True);
                var tracker = game.Hud.GetComponentInChildren<QuestProgressView>();
                Assert.That(tracker.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains("미라를 따라가며 대화하기")), Is.True);
                yield return Until(NextIsVisible, 3f);
                FindButton(panel, "다음").onClick.Invoke();
                Assert.That(game.Hud.CurrentDialogue.Line, Is.EqualTo(resumeLine));
                var sameWalk = game.Hud.CurrentDialogue;
                player.CommandMove(midpoint, walk: true);
                yield return null;
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(sameWalk));
                game.OpenConversation(farmer);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(sameWalk));
                Assert.That(panel.IsOpen, Is.True);
                Assert.That(game.Hud.CurrentDialogue.Line, Is.EqualTo(resumeLine));
                FindButton(panel, "대화 끝내기").onClick.Invoke();
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(game.ClockPauses.IsPaused, Is.False);
                Assert.That(game.SaveGame(true), Is.True);
                var savedWorld = JsonUtility.FromJson<CampaignRecord>(File.ReadAllText(world.FilePath));
                var restored = VillageState.Restore(savedWorld.profiles.Single().character, game.State.Rules);
                Assert.That(restored.TryGetQuestWalk(quest.Id, out var saved), Is.True);
                Assert.That(saved.nextLine, Is.EqualTo(1));
                Assert.That(saved.suspended, Is.True);

                pause.Dispose();
                SetField(walk, "preventExit", true);
                Assert.That(player.WarpTo(leader.StandingPosition), Is.True);
                farmer.RequestInteraction(player);
                yield return Until(() => game.Hud.CurrentDialogue?.Line == resumeLine, 2f);
                Assert.That(game.ClockPauses.IsPaused, Is.False);
                Assert.That(player.AcceptsDirectMovement, Is.True);
                Assert.That(panel.CanLeave, Is.False);
                game.Hud.CloseDialogue();
                Assert.That(game.Hud.IsDialogueOpen, Is.True);
                SetField(walk, "preventExit", false);
                yield return Until(() => leader.InReach(midpoint, .35f) && player.InReach(midpoint, 2f), 8f);
                Assert.That(game.Hud.CurrentDialogue.WalkCheckpoint, Is.Zero);
                Assert.That(game.State.TryGetQuestWalk(quest.Id, out var unread) && unread.nextLine == 1, Is.True);
                Assert.That(game.State.Inventory.TryAdd(ItemIds.Branch, 1), Is.True);
                yield return Until(() => game.Hud.CurrentDialogue?.Line == finalLine, 2f);
                yield return Until(() => leader.InReach(end, .35f) && player.InReach(end, 2f), 8f);
                Assert.That(game.TryGetQuestWalkObjective(VillageQuestPage.FirstWork, out var pending, out var marker), Is.True);
                Assert.That(pending.Text, Is.EqualTo("미라를 따라가며 대화하기"));
                Assert.That(pending.Complete, Is.False);
                Assert.That(marker, Is.SameAs(farmer));

                // The open conversation stays on the unread line during a detour,
                // even if this event normally advances on its own.
                var attached = game.Hud.CurrentDialogue;
                player.CommandMove(start);
                yield return Until(() => player.InReach(start, .4f) && attached.WalkLineBlocked, 8f);
                SetField(walk, "autoAdvance", true);
                yield return new WaitForSecondsRealtime(ConversationInteraction.ReadingSeconds(finalLine) + .2f);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(attached));
                Assert.That(attached.Line, Is.EqualTo(finalLine));
                Assert.That(game.AdvanceWalkLine(attached), Is.False);
                Assert.That(NextIsVisible(), Is.False);
                Assert.That(player.InReach(start, .4f), Is.True);
                SetField(walk, "autoAdvance", false);
                Assert.That(player.DialogueFollowTarget, Is.SameAs(farmer));
                farmer.RequestInteraction(player);
                Assert.That(attached.PlayerSteering, Is.False);
                Assert.That(attached.Line, Is.EqualTo(finalLine));
                yield return Until(() => player.InReach(end, farmer.InteractionDistance + .25f) && NextIsVisible(), 8f);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(attached));
                FindButton(panel, "대화 끝내기").onClick.Invoke();
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(game.NearbyWalkSpeech?.Line, Is.EqualTo(finalLine));
                Assert.That(player.WarpTo(start), Is.True);
                yield return new WaitForSecondsRealtime(ConversationInteraction.ReadingSeconds(finalLine) + .2f);
                Assert.That(game.NearbyWalkSpeech, Is.Null);
                Assert.That(game.TryGetQuestWalkObjective(VillageQuestPage.FirstWork, out var outOfRange, out _) && !outOfRange.Complete, Is.True);
                Assert.That(player.WarpTo(leader.StandingPosition), Is.True);
                yield return Until(() => game.TryGetQuestWalkObjective(VillageQuestPage.FirstWork, out var objective, out _) &&
                    objective.Complete, 8f);
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(leader.InReach(end, .35f), Is.True);
                Assert.That(player.InReach(end, 2.5f), Is.True);
                Assert.That(game.TryGetQuestWalkObjective(VillageQuestPage.FirstWork, out var complete, out _), Is.True);
                Assert.That(complete.Complete, Is.True);

                bool NextIsVisible() => panel.GetComponentsInChildren<Button>().Any(button =>
                    button.GetComponentInChildren<TMP_Text>()?.text == "다음");
            }
            finally
            {
                rules.Walks.Remove(quest.Id);
                walkField.SetValue(quest, original);
                UnityEngine.Object.Destroy(firstPoint);
                UnityEngine.Object.Destroy(lastPoint);
                UnityEngine.Object.Destroy(firstType);
                UnityEngine.Object.Destroy(lastType);
            }

            static void SetField(object target, string field, object value) =>
                target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

            static NpcConversationLine Line(string text, ConversationGesture gesture = ConversationGesture.None)
            {
                object line = new NpcConversationLine();
                SetField(line, "text", text);
                SetField(line, "partnerSpeaks", true);
                SetField(line, "gesture", gesture);
                return (NpcConversationLine)line;
            }
        }

        [UnityTest]
        public IEnumerator EmoteShortcutPointsWithoutReplacingThePlayersWalk()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var worker = game.Worker;
                var destination = NearbyDestination(7f, direct: true);
                worker.CommandMove(destination, walk: true);
                var agent = worker.GetComponent<NavMeshAgent>();
                var original = agent.destination;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
                yield return Until(() => UnityEngine.Object.FindFirstObjectByType<WorldContextView>() is { IsEmoteMenu: true }, 1f);

                var menu = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
                FindButton(menu, "가리키기").onClick.Invoke();
                Assert.That(menu.IsOpen, Is.False);
                Assert.That(worker.IsWalking, Is.True);
                Assert.That(agent.destination, Is.EqualTo(original));
                Assert.That(game.CaptureAvatar().emote.gesture, Is.EqualTo((int)ConversationGesture.Point));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator DialogueCompanionCatchesUpAfterTheVillagerStops()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var villager = farmer.GetComponent<HarvestWorker>();
            var player = game.Worker;
            Vector3 destination = NearbyDestination(6f, direct: true);
            Assert.That(villager.WarpTo(player.StandingPosition), Is.True);
            game.Hud.OpenDialogue(farmer);
            villager.CommandMove(destination);
            yield return null;
            Assert.That(villager.WarpTo(destination), Is.True);
            Assert.That(villager.Action, Is.EqualTo(WorkerAction.Idle));
            yield return Until(() => player.InReach(destination, 1.8f) && player.Action == WorkerAction.Idle, 7f);
            Assert.That(game.Hud.IsSpeakingWith(farmer), Is.True);
        }

        [UnityTest]
        public IEnumerator DialogueCompanionUsesTheVillagersEntranceAndExit()
        {
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var villager = farmer.GetComponent<HarvestWorker>();
            var player = game.Worker;
            Assert.That(player.TryGetReachablePoint(inn.Approach.position, 0f, out var landing), Is.True);
            Assert.That(player.WarpTo(landing), Is.True);
            Assert.That(villager.WarpTo(landing), Is.True);
            game.Hud.OpenDialogue(farmer);
            var dialogue = player.Conversation;
            inn.RequestInteraction(villager);
            yield return Until(() => game.CurrentInterior == inn.Interior && !game.IsWorldTransitioning, 5f);
            Assert.That(player.Conversation, Is.SameAs(dialogue));
            Assert.That(game.Hud.IsSpeakingWith(farmer), Is.True);

            inn.Interior.Exit.RequestInteraction(villager);
            yield return Until(() => game.CurrentInterior == null && !game.IsWorldTransitioning, 7f);
            Assert.That(player.Conversation, Is.SameAs(dialogue));
            Assert.That(game.Hud.IsSpeakingWith(farmer), Is.True);
        }

        [UnityTest]
        public IEnumerator InspectingAnNpcTurnsTheSeatedPlayersHeadAndDialogueMakesTheNpcLookBack()
        {
            var player = game.Worker;
            var merchant = game.FindInteraction(VillageRole.Merchant);
            merchant.Routine.enabled = false;
            var partner = merchant.GetComponent<HarvestWorker>();
            Assert.That(partner.WarpTo(NearbyDestination()), Is.True);

            Vector3 toward = partner.StandingPosition - player.StandingPosition;
            player.transform.rotation = Quaternion.AngleAxis(-50f, Vector3.up) *
                Quaternion.LookRotation(Vector3.ProjectOnPlane(toward, Vector3.up));
            Assert.That(player.ToggleSit(), Is.True);
            yield return new WaitForSeconds(1f);
            var animation = player.GetComponent<WorkerAnimation>();
            var head = player.Actor.Animator.GetBoneTransform(HumanBodyBones.Head);
            var bodyPosition = player.StandingPosition;
            var bodyRotation = player.transform.rotation;
            var headBefore = head.rotation;

            game.Hud.OpenWorldContext(merchant, new Vector2(Screen.width * .5f, Screen.height * .65f));
            Assert.That(game.Hud.ContextGazeTarget, Is.SameAs(merchant));
            yield return Until(() => animation.Gaze.weight > .8f && Quaternion.Angle(head.rotation, headBefore) > 15f, 2f);
            Assert.That(player.Action, Is.EqualTo(WorkerAction.Sitting));
            Assert.That(player.StandingPosition, Is.EqualTo(bodyPosition));
            Assert.That(Quaternion.Angle(player.transform.rotation, bodyRotation), Is.LessThan(.1f));

            partner.transform.rotation = Quaternion.AngleAxis(48f, Vector3.up) *
                Quaternion.LookRotation(Vector3.ProjectOnPlane(-toward, Vector3.up));
            game.Hud.OpenDialogue(merchant);
            var partnerAnimation = partner.GetComponent<WorkerAnimation>();
            yield return Until(() => Mathf.Abs(partnerAnimation.Gaze.yaw) > 25f && partnerAnimation.Gaze.weight > .8f, 2f);
            game.Hud.CloseDialogue();
            yield return Until(() => partnerAnimation.Gaze.weight < .04f, 1f);
        }

        [UnityTest]
        public IEnumerator CloudMovementClicksUseTheCurrentFloorInEveryCameraDirection()
        {
            yield return ReopenWorld(VillageState.BeforeFirstLife(game.State.Rules).Export());
            yield return Until(() => game.InRebirthZone && game.Worker.AcceptsDirectMovement && !game.IsWorldTransitioning, 4f);
            var worker = game.Worker;
            var camera = game.WorldCamera;
            var area = game.RebirthArea.Area;
            Vector3 center = new Vector3(area.center.x, area.max.y, area.center.z);
            var mouse = InputSystem.AddDevice<Mouse>();
            var blocker = new GameObject("Ground click blocker", typeof(BoxCollider));
            blocker.layer = VillageMapProp.PointerGeometryLayer;
            blocker.SetActive(false);
            try
            {
                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                {
                    Assert.That(worker.WarpTo(center), Is.True);
                    var orbit = new VillageCameraRig.OrbitPose(yaw, 35f, 6f);
                    game.CameraRig.BlendOrbit(orbit, orbit, 1f);
                    Vector3 towardCamera = Vector3.ProjectOnPlane(camera.transform.position - center, Vector3.up).normalized;
                    Vector3 clicked = center + towardCamera * 1.5f;
                    Vector2 screen = camera.WorldToScreenPoint(clicked);
                    Assert.That(WorkerbornInput.IsInView(camera, screen), Is.True);
                    Assert.That(game.Targeting.OverUi(screen), Is.False);
                    // Even the very first frame, before target readback has
                    // produced anything for the new camera, can move on clear ground.
                    game.Targeting.InvalidatePicking();
                    Assert.That(game.Targeting.TryMovementPoint(screen, out var destination), Is.True);
                    Assert.That(Vector3.Distance(clicked, destination), Is.LessThan(.1f));

                    if (yaw == 0f)
                    {
                        var ray = camera.ScreenPointToRay(screen);
                        blocker.transform.position = ray.GetPoint(2f);
                        blocker.SetActive(true);
                        Physics.SyncTransforms();
                        Assert.That(game.Targeting.TryMovementPoint(screen, out _), Is.False,
                            "A real intervening collider is still a blocker.");
                        blocker.SetActive(false);
                        Physics.SyncTransforms();
                    }
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, buttons = 1 });
                    yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                    yield return Until(() => worker.InReach(destination, .2f), 3f);
                }

                // With the camera outside the cloud bank, the bottom of the
                // view can point at the side of the old walkable box or miss it
                // completely. The click still walks as far as that heading allows.
                Assert.That(worker.WarpTo(center + Vector3.back * (area.extents.z - 2.4f)), Is.True);
                var lowOrbit = new VillageCameraRig.OrbitPose(0f, 18f, 7.5f);
                game.CameraRig.BlendOrbit(lowOrbit, lowOrbit, 1f);
                Vector3 outside = new Vector3(center.x, area.max.y, area.min.z - .5f);
                Vector2 edgeClick = camera.WorldToScreenPoint(outside);
                Assert.That(WorkerbornInput.IsInView(camera, edgeClick), Is.True);
                Assert.That(game.Targeting.OverUi(edgeClick), Is.False);
                game.Targeting.InvalidatePicking();
                Assert.That(game.Targeting.TryMovementPoint(edgeClick, out var edge), Is.True);
                Assert.That(game.RebirthArea.Contains(edge.x, edge.z), Is.True);
                Assert.That(edge.z, Is.LessThan(worker.StandingPosition.z - .7f));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = edgeClick, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = edgeClick });
                yield return Until(() => worker.InReach(edge, .25f), 3f);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                UnityEngine.Object.Destroy(blocker);
            }
        }

        [UnityTest]
        public IEnumerator PlayerBindingKeepsOnlyTheSelectedAppearanceAndRebuildRetargetsAnimation()
        {
            var actor = game.PlayerActor;
            var driver = actor.GetComponent<WorkerAnimation>();
            var selected = actor.VisualRoot;
            var animator = actor.Animator;
            var attachment = new GameObject("Equipment preview", typeof(Animator));
            attachment.transform.SetParent(actor.transform, false);
            // Simulate a stale prefab branch preceding the scene's configured appearance.
            var stale = CharacterAssembler.Build(actor.Appearance, actor.transform);
            stale.transform.SetAsFirstSibling();
            Assert.That(stale.activeInHierarchy, Is.True);
            actor.enabled = false;
            actor.enabled = true;
            Assert.That(stale.activeSelf, Is.False);
            Assert.That(actor.VisualRoot, Is.SameAs(selected));
            Assert.That(driver.BoundAnimator, Is.SameAs(animator));

            // Unity defers destruction. A lost reference in this frame must
            // not accidentally select the retired model again.
            typeof(CharacterActor).GetField("visualRoot", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(actor, null);
            Assert.That(actor.EnsureAnimator(), Is.SameAs(animator));
            actor.RebuildAppearance();
            Assert.That(selected.gameObject.activeSelf, Is.False);
            Assert.That(actor.Animator, Is.Not.Null.And.Not.SameAs(animator));
            Assert.That(driver.BoundAnimator, Is.SameAs(actor.Animator));
            Assert.That(actor.Deformation.transform, Is.SameAs(actor.VisualRoot));
            yield return null;
            Assert.That(stale == null && selected == null, Is.True);
            Assert.That(attachment.activeInHierarchy, Is.True);
            Assert.That(actor.GetComponentsInChildren<CharacterDeformation>(true), Is.EquivalentTo(new[] { actor.Deformation }));
        }

        [UnityTest]
        public IEnumerator IrisUsesTheActualAnimatedCharacterCoverageAndReleasesItAtBothEnds()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Character coverage requires a graphics device.");
            var camera = game.WorldCamera;
            var actor = game.PlayerActor;
            var visual = actor.VisualRoot;
            int cameraCount = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length;
            int mask = camera.cullingMask;
            using (var iris = new AppearanceIris(camera, game.Targeting, actor.RenderLayer))
            {
                iris.SetProgress(.5f);
                yield return Until(() => camera.transform.Find(AppearanceIris.MeshName)?.GetComponent<MeshRenderer>()
                    .sharedMaterial.GetTexture("_PlayerMask") is RenderTexture texture && texture.IsCreated(), 3f);
                var plane = camera.transform.Find(AppearanceIris.MeshName);
                var renderer = plane.GetComponent<MeshRenderer>();
                var material = renderer.sharedMaterial;
                var coverage = material.GetTexture("_PlayerMask") as RenderTexture;
                Assert.That(coverage, Is.Not.Null);
                Assert.That(coverage.IsCreated(), Is.True);
                Assert.That(coverage.width, Is.EqualTo(camera.pixelWidth));
                Assert.That(coverage.height, Is.EqualTo(camera.pixelHeight));
                Assert.That(material.GetVector("_IrisGeometry").z, Is.EqualTo(AppearanceIris.RadiusPixels(.5f,
                    coverage.width, coverage.height)).Within(.01f));
                var previous = RenderTexture.active;
                var readback = new Texture2D(coverage.width, coverage.height, TextureFormat.RGBA32, false, true);
                try
                {
                    RenderTexture.active = coverage;
                    readback.ReadPixels(new Rect(0f, 0f, coverage.width, coverage.height), 0, 0, false);
                    var pixels = readback.GetPixels32();
                    Assert.That(pixels.Any(pixel => pixel.a == 255), Is.True, "The live player must be present in the coverage.");
                    Assert.That(pixels.Any(pixel => pixel.a == 0), Is.True, "The scenery is not part of player coverage.");
                }
                finally
                {
                    RenderTexture.active = previous;
                    UnityEngine.Object.Destroy(readback);
                }
                Assert.That(camera.cullingMask, Is.EqualTo(mask));
                Assert.That(camera.targetTexture, Is.Null);
                Assert.That(actor.VisualRoot, Is.SameAs(visual));
                Assert.That(UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, Is.EqualTo(cameraCount));
                iris.SetProgress(1f);
                Assert.That(renderer.enabled, Is.False);
                Assert.That(material.GetTexture("_PlayerMask") as RenderTexture, Is.Null);
                iris.SetProgress(.5f);
                yield return Until(() => material.GetTexture("_PlayerMask") is RenderTexture texture && texture.IsCreated(), 3f);
                iris.SetProgress(0f);
                Assert.That(material.GetTexture("_PlayerMask") as RenderTexture, Is.Null);
            }
            yield return null;
            Assert.That(camera.transform.Find(AppearanceIris.MeshName), Is.Null);
        }

        [UnityTest]
        public IEnumerator FirstLifeWaitsOnWalkableCloudsUntilTheGuideConfirmsIncarnation()
        {
            var waiting = VillageState.BeforeFirstLife(game.State.Rules);
            waiting.AdvanceTime((float)((VillageCalendar.NextOccurrence(waiting.WorldMinute, waiting.Day, 1079) - waiting.WorldMinute) / waiting.Rules.MinutesPerSecond));
            var save = waiting.Export();
            save.ap = waiting.NextSkillCostFor(SkillId.Harvesting);
            save.skillRanks[(int)SkillId.Harvesting].learned = true;
            yield return ReopenWorld(save);
            Assert.That(game.InRebirthZone, Is.True);
            var announcement = game.Hud.transform.Find("Area announcement");
            var areaName = announcement.Find("Area name").GetComponent<TMP_Text>();
            var areaDescription = announcement.Find("Area description").GetComponent<TMP_Text>();
            yield return Until(() => areaName.text == game.RebirthArea.MapName && announcement.gameObject.activeSelf, 3f);
            Assert.That(areaDescription.text, Is.EqualTo(game.RebirthArea.MapDescription).And.Not.Empty);
            Assert.That(game.CaptureSave().awaitingIncarnation, Is.True);
            Assert.That(game.State.Level, Is.EqualTo(1));
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(game.State.Inventory.Entries, Is.Empty);
            Assert.That(game.WorldCamera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
            Assert.That(game.WorldCamera.cullingMask & (1 << VillageWeather.SkyLayer), Is.Zero);
            Assert.That(game.WeatherName, Is.Empty);
            var clock = game.Hud.GetComponentInChildren<VillageClockView>();
            Assert.That(clock.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "00:00"), Is.True);
            Assert.That(clock.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "알 수 없음"), Is.True);
            var sky = UnityEngine.Object.FindFirstObjectByType<CozyWeather>();
            var fixedWeather = sky.weatherModule.ecosystem.currentWeather;
            Assert.That(fixedWeather.name, Is.EqualTo("Clear"));
            Assert.That((float)sky.timeModule.currentTime * 1440f, Is.EqualTo(720f).Within(.1f));
            var cloudRain = new GameObject("Cloud particle render test", typeof(ParticleSystem));
            cloudRain.transform.SetParent(sky.particleFXParent, worldPositionStays: false);
            yield return null;
            Assert.That(game.WorldCamera.cullingMask & (1 << cloudRain.layer), Is.Zero);
            var cloudBackground = game.WorldCamera.backgroundColor;
            var fade = game.Hud.transform.Find("World transition").GetComponent<CanvasGroup>();
            double nextSunset = VillageCalendar.NextOccurrence(game.State.WorldMinute, game.State.Day, VillageCalendar.DayStartMinute);
            game.State.AdvanceTime((float)((nextSunset - .5d - game.State.WorldMinute) / game.State.Rules.MinutesPerSecond));
            int cloudDay = game.State.Day;
            float rolloverDeadline = Time.realtimeSinceStartup + 4f;
            while (game.State.Day == cloudDay && Time.realtimeSinceStartup < rolloverDeadline)
            {
                Assert.That(game.IsWorldTransitioning, Is.False);
                Assert.That(fade.gameObject.activeSelf, Is.False);
                Assert.That(game.WorldCamera.backgroundColor, Is.EqualTo(cloudBackground));
                yield return null;
            }
            Assert.That(game.State.Day, Is.GreaterThan(cloudDay));
            Assert.That(game.IsWorldTransitioning, Is.False);
            Assert.That(game.WorldCamera.backgroundColor, Is.EqualTo(cloudBackground));
            Assert.That(sky.weatherModule.ecosystem.currentWeather, Is.SameAs(fixedWeather));
            Assert.That((float)sky.timeModule.currentTime * 1440f, Is.EqualTo(720f).Within(.1f));
            Assert.That(game.InRebirthZone, Is.True);
            Assert.That(game.Hud.transform.Find("Normal HUD").gameObject.activeInHierarchy, Is.True);
            Assert.That(game.Hud.OpenWindow("inventory"), Is.Not.Null);
            var skills = (JournalWindowView)game.Hud.OpenWindow("skills");
            Assert.That(skills.Selected, Is.EqualTo(JournalWindowView.Tab.Character));
            var artwork = skills.transform.Find("Journal artwork");
            var selectedTab = artwork.Find("Main tabs/스탯 · 스킬/Selection");
            Assert.That(selectedTab.gameObject.activeInHierarchy, Is.True);
            Assert.That(artwork.Find("Journal sections").gameObject.activeSelf, Is.False);
            Assert.That(skills.GetComponentsInChildren<CharacterWindowView>(), Has.Length.EqualTo(1));
            var advance = skills.GetComponentsInChildren<Button>().Single(button => button.name == "Advance");
            Assert.That(advance.interactable, Is.True);
            var advanceGrade = skills.GetComponentsInChildren<Button>().Single(button => button.name == "Advance grade");
            Assert.That(advanceGrade.interactable, Is.True);
            advanceGrade.onClick.Invoke();
            Assert.That(game.State.RankOf(SkillId.Harvesting), Is.EqualTo(1));
            Assert.That(game.State.AP, Is.Zero);
            Assert.That(game.Perform(() => game.State.Inventory.TryAdd(ItemIds.Potato, 1)), Is.False);
            Assert.That(game.PerformWorld(CampaignAction.Incarnate), Is.False);
            var agent = game.Worker.GetComponent<NavMeshAgent>();
            Assert.That(agent.isOnNavMesh, Is.True);
            Vector3 target = game.Worker.transform.position + Vector3.right * 2f;
            Vector3 destination = game.SurfacePosition(target.x, target.z);
            game.Worker.CommandMove(destination);
            yield return Until(() => Vector3.Distance(game.Worker.transform.position, destination) < .2f, 4f);

            var guide = game.RebirthArea.Guide;
            game.Hud.OpenDialogue(guide);
            game.Hud.CloseDialogue();
            Assert.That(game.InRebirthZone, Is.True);
            game.Hud.OpenDialogue(guide);
            var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            var body = dialogue.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Dialogue");
            Assert.That(body.text, Does.Contain("영혼의 성장").And.Not.Contain("경험치").And.Not.Contain("레벨"));
            Assert.That(dialogue.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "캐릭터 생성"), Is.False);
            yield return Until(() => dialogue.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "다음"), 3f);
            FindButton(dialogue, "다음").onClick.Invoke();
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            var actor = game.PlayerActor;
            var original = actor.CurrentLook;
            var committedLook = game.State.LifeLook;
            var visual = actor.VisualRoot;
            var camera = game.WorldCamera;
            int homeMask = camera.cullingMask;
            var homeOrbit = game.CameraRig.CaptureOrbit();
            var hudPanel = (RectTransform)game.Hud.transform.Find("Normal HUD").GetChild(0);
            Vector2 homeHud = hudPanel.anchoredPosition;
            FindButton(dialogue, "캐릭터 생성").onClick.Invoke();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            var editor = UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>();
            Assert.That(editor.gameObject.scene.path, Is.EqualTo(CharacterCreationFlow.ScenePath));
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(Scene));
            Assert.That(game.ControlsBlocked, Is.True);
            Assert.That(game.IsAppearanceEditing && game.AppearanceCameraAllowed, Is.True);
            Assert.That(game.State.Departure, Is.EqualTo(IncarnationDeparture.EditAppearance));
            Assert.That(game.Hud.IsSpeakingWith(guide), Is.False);
            Assert.That(fade.gameObject.activeSelf, Is.False, "The actual cloud character remains visible.");
            Assert.That(game.Hud.AppearanceUiConcealed, Is.True);
            Assert.That(game.Hud.GetComponent<CanvasGroup>().alpha, Is.Zero);
            Assert.That(hudPanel.anchoredPosition, Is.Not.EqualTo(homeHud));
            Assert.That(game.WorldCamera, Is.SameAs(camera));
            Assert.That(game.PlayerActor, Is.SameAs(actor));
            Assert.That(actor.VisualRoot, Is.SameAs(visual));
            Assert.That(actor.VisualRoot.GetComponentsInChildren<CharacterDeformation>(true).Length, Is.EqualTo(1));
            Assert.That(CharacterDeformation.ForAnimator(actor.Animator), Is.SameAs(actor.Deformation));
            Assert.That(camera.cullingMask, Is.EqualTo((1 << actor.RenderLayer) | (homeMask & (1 << VillageWeather.SkyLayer))));
            Assert.That(camera.backgroundColor, Is.EqualTo(cloudBackground));
            Assert.That(game.CameraRig.Distance, Is.EqualTo(3.4f).Within(.1f));
            Assert.That(Vector3.Dot(Vector3.ProjectOnPlane(camera.transform.position - actor.transform.position, Vector3.up).normalized,
                Vector3.ProjectOnPlane(actor.transform.forward, Vector3.up).normalized), Is.GreaterThan(.98f));
            AssertWorldAppearance(editor);
            Assert.That(game.Worker.AcceptsDirectMovement, Is.False);
            Assert.That(game.Worker.AcceptsInteractionCommands, Is.False);
            Assert.That(CharacterCreationFlow.AllowsInput("Gameplay/Inventory"), Is.False);
            Assert.That(CharacterCreationFlow.AllowsInput("Gameplay/Sit"), Is.False);
            Assert.That(CharacterCreationFlow.AllowsInput("Gameplay/Move"), Is.False);
            Assert.That(CharacterCreationFlow.AllowsInput("Gameplay/Interact"), Is.False);
            Assert.That(CharacterCreationFlow.AllowsInput("Camera/OrbitLeft"), Is.True);
            Assert.That(CharacterCreationFlow.AllowsInput("Camera/OrbitRight"), Is.True);
            int hairChoice = original.hair == 13 ? 1 : original.hair + 1;
            editor.GetComponentsInChildren<Button>().Single(button => button.name == "Hair " + hairChoice).onClick.Invoke();
            Assert.That(editor.DraftLook.hair, Is.Not.EqualTo(original.hair));
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(editor.DraftLook));
            Assert.That(actor.VisualRoot, Is.SameAs(visual));
            Assert.That(game.State.LifeLook, Is.EqualTo(committedLook));
            Assert.That(game.CaptureSave().lifeLook, Is.EqualTo(committedLook));
            Assert.That(game.State.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));

            // Both mouse buttons orbit the existing camera, but neither
            // the keyboard nor a click moves the actor in the editor.
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Vector3 start = agent.nextPosition;
                var left = editor.GetComponentsInChildren<RectTransform>().Single(rect => rect.name == "Basic left");
                var right = editor.GetComponentsInChildren<RectTransform>().Single(rect => rect.name == "Basic right");
                Vector2 leftHome = left.anchoredPosition, rightHome = right.anchoredPosition;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return new WaitForSecondsRealtime(.35f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.That(Vector3.Distance(agent.nextPosition, start), Is.LessThan(.02f));

                Vector2 cursor = new Vector2(Screen.width * .5f, Screen.height * .5f);
                float zoom = game.CameraRig.Distance;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor, scroll = new Vector2(0, 120f) });
                yield return null;
                Assert.That(game.CameraRig.Distance, Is.LessThan(zoom));
                foreach (ushort buttons in new ushort[] { 1, 2 })
                {
                    float yaw = game.CameraRig.CaptureOrbit().Yaw;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor, buttons = buttons });
                    yield return null;
                    cursor += Vector2.right * 40f;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor, delta = Vector2.right * 40f, buttons = buttons });
                    yield return null;
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(game.CameraRig.CaptureOrbit().Yaw, yaw)), Is.GreaterThan(1f));
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor });
                    yield return null;
                }
                Assert.That(Vector3.Distance(agent.nextPosition, start), Is.LessThan(.02f));
                Assert.That(left.anchoredPosition, Is.EqualTo(leftHome));
                Assert.That(right.anchoredPosition, Is.EqualTo(rightHome));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
            }
            Button CreatorButton(string name) => editor.GetComponentsInChildren<Button>(true).Single(button => button.name == name);
            Slider CreatorSlider(string name) => editor.GetComponentsInChildren<Slider>(true).Single(slider => slider.name == name);
            CreatorButton("Face tab").onClick.Invoke();
            yield return Until(() => game.CameraRig.Distance < 1f, 2f);
            CreatorSlider("NoseHeight slider").value = 65f;
            Assert.That(game.PlayerActor.CurrentLook.faceShape.noseHeight, Is.EqualTo(65));
            var faceMesh = actor.VisualRoot.GetComponentsInChildren<SkinnedMeshRenderer>().Single(renderer =>
                P09MorphMesh.IsFace(renderer.name) && renderer.name.Contains("_Face_"));
            int nose = faceMesh.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.NoseHeight, true));
            Assert.That(nose, Is.GreaterThanOrEqualTo(0));
            Assert.That(faceMesh.GetBlendShapeWeight(nose), Is.EqualTo(65).Within(.01f));

            CreatorButton("Body tab").onClick.Invoke();
            yield return Until(() => game.CameraRig.Distance > 3f, 2f);
            CreatorSlider("Abdomen slider").value = 30f;
            Assert.That(editor.GetComponentsInChildren<Slider>(true).Any(slider =>
                slider.name is "Build slider" or "Legs slider" or "FullnessPreview slider"), Is.False);
            var heightNumber = editor.GetComponentsInChildren<TMP_InputField>(true).Single(field => field.name == "Height number");
            heightNumber.onEndEdit.Invoke("999");
            Assert.That(editor.DraftLook.bodyShape.height, Is.EqualTo(100));
            Assert.That(heightNumber.text, Is.EqualTo("100"));
            CreatorButton("Decrease Height").onClick.Invoke();
            Assert.That(editor.DraftLook.bodyShape.height, Is.EqualTo(99));
            var arrow = CreatorButton("Decrease Height").GetComponent<AppearanceStepButton>();
            var press = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            arrow.OnPointerDown(press);
            Assert.That(editor.DraftLook.bodyShape.height, Is.EqualTo(98));
            yield return Until(() => editor.DraftLook.bodyShape.height < 96, 1.5f);
            arrow.OnPointerUp(press);
            int afterHold = editor.DraftLook.bodyShape.height;
            Assert.That(afterHold, Is.LessThan(96));
            CreatorButton("Decrease Height").onClick.Invoke(); // release click is consumed
            Assert.That(editor.DraftLook.bodyShape.height, Is.EqualTo(afterHold));
            CreatorButton("Reset Height value").onClick.Invoke();
            Assert.That(editor.DraftLook.bodyShape.height, Is.Zero);
            Assert.That(editor.DraftLook.bodyShape.abdomen, Is.EqualTo(30));
            CreatorButton("Reset Body").onClick.Invoke();
            Assert.That(editor.DraftLook.bodyShape, Is.EqualTo(original.bodyShape));
            Assert.That(editor.DraftLook.faceShape.noseHeight, Is.EqualTo(65));

            CreatorButton("Color tab").onClick.Invoke();
            var colorRight = editor.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == "Color right");
            foreach (string part in new[] { "Hair", "HairAccent", "Brow", "Eye", "Skin" })
                Assert.That(CreatorButton("Color " + part).transform.IsChildOf(colorRight), Is.True);
            Assert.That(CreatorButton("Color preset 01").transform.IsChildOf(colorRight), Is.True);
            CreatorButton("Color Brow").onClick.Invoke();
            CreatorButton("Color preset 03").onClick.Invoke();
            Assert.That(editor.DraftLook.browTint, Is.Not.Zero);
            Assert.That(editor.DraftLook.hairTint, Is.EqualTo(original.hairTint));
            var wheel = editor.GetComponentInChildren<AppearanceHueWheel>();
            var wheelRect = wheel.GetComponent<RectTransform>();
            Vector2 wheelPoint = RectTransformUtility.WorldToScreenPoint(null,
                wheelRect.TransformPoint(new Vector3(wheelRect.rect.width * .3f, 0f, 0f)));
            wheel.OnPointerDown(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = wheelPoint });
            Assert.That(editor.DraftLook.browTint, Is.Not.EqualTo(CharacterLook.PackTint(0x73, 0x49, 0x36)));
            Assert.That(wheel.transform.IsChildOf(colorRight), Is.True);
            CreatorButton("Color Hair").onClick.Invoke();
            CreatorSlider("Brightness slider").value = 0f;
            Assert.That(editor.DraftLook.hairTint, Is.EqualTo(CharacterLook.PackTint(0, 0, 0)));
            Assert.That(wheel.GetComponent<RawImage>().color, Is.EqualTo(Color.white));
            Assert.That(editor.DraftLook.EffectiveHairAccentTint, Is.EqualTo(editor.DraftLook.hairTint));
            CreatorButton("Color HairAccent").onClick.Invoke();
            CreatorButton("Color preset 07").onClick.Invoke();
            Assert.That(editor.DraftLook.hairAccentTint, Is.EqualTo(CharacterLook.PackTint(0x9C, 0x39, 0x42)));
            Assert.That(editor.DraftLook.hairTint, Is.EqualTo(CharacterLook.PackTint(0, 0, 0)));
            CreatorButton("Default color").onClick.Invoke();
            Assert.That(editor.DraftLook.hairAccentTint, Is.Zero);
            Assert.That(editor.DraftLook.EffectiveHairAccentTint, Is.EqualTo(editor.DraftLook.hairTint));
            CreatorButton("Reset Color").onClick.Invoke();
            Assert.That(editor.DraftLook.SameColors(original), Is.True);
            Assert.That(editor.DraftLook.faceShape.noseHeight, Is.EqualTo(65));
            Assert.That(game.State.LifeLook, Is.EqualTo(committedLook));
            var cloudPosition = game.Worker.transform.position;
            FindButton(editor, "취소").onClick.Invoke();
            yield return Until(() => !CharacterCreationFlow.IsOpen && !game.State.HasDepartedForIncarnation && !game.IsWorldTransitioning, 8f);
            Assert.That(game.InRebirthZone, Is.True);
            Assert.That(game.State.AwaitingIncarnation, Is.True);
            Assert.That(game.State.Life, Is.EqualTo(1));
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(game.State.LifeMinutes, Is.Zero);
            Assert.That(game.Worker.transform.position, Is.EqualTo(cloudPosition));
            Assert.That(fade.gameObject.activeSelf, Is.False);
            Assert.That(game.Hud.IsSpeakingWith(guide), Is.False);
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(original));
            Assert.That(actor.Deformation.DisplayedFullness, Is.EqualTo(game.State.Overeating).Within(.01f));
            Assert.That(game.IsAppearanceEditing || game.Hud.AppearanceUiConcealed, Is.False);
            Assert.That(camera.cullingMask, Is.EqualTo(homeMask));
            Assert.That(game.CameraRig.Distance, Is.EqualTo(homeOrbit.Distance));
            Assert.That(game.CameraRig.CaptureOrbit().Yaw, Is.EqualTo(homeOrbit.Yaw));
            Assert.That(game.Hud.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            Assert.That(hudPanel.anchoredPosition, Is.EqualTo(homeHud));
            game.Hud.OpenDialogue(guide);
            game.OpenIncarnationEditor();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            editor = UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>();
            Assert.That(editor.DraftLook, Is.EqualTo(original), "A cancelled draft is not applied to the cloud character.");
            var look = new CharacterLook { body = 1, hair = 7, face = 2, outfit = original.outfit,
                hairTint = CharacterLook.PackTint(0x73, 0x49, 0x36), eyeTint = CharacterLook.PackTint(0x3E, 0x9F, 0x99),
                hairAccentTint = CharacterLook.PackTint(0x9C, 0x39, 0x42),
                skinTint = CharacterLook.PackTint(0xF4, 0xD9, 0xC1), beard = 2, expression = 1,
                faceShape = new CharacterFaceShape { eyeSize = 45, noseHeight = -35 },
                bodyShape = new CharacterBodyShape { height = 20, abdomen = 40, shoulders = 15 } };
            SelectCreatorLook(editor, look);
            FindButton(editor, "외형 확정").onClick.Invoke();
            Assert.That(game.AppearanceCameraAllowed, Is.False);
            Assert.That(editor.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "이 모습으로 첫 생을 시작하시겠습니까?"), Is.True);
            FindButton(editor, "계속 편집").onClick.Invoke();
            Assert.That(editor.DraftLook, Is.EqualTo(look));
            FindButton(editor, "외형 확정").onClick.Invoke();
            Assert.That(game.State.AwaitingIncarnation, Is.True);
            FindButton(editor, "예, 진행").onClick.Invoke();
            yield return Until(() => !game.InRebirthZone, 8f);
            Assert.That(game.InRebirthZone, Is.False);
            Assert.That(game.State.LifeMinutes, Is.EqualTo(0).Within(.02));
            Assert.That(game.State.LifeLook, Is.EqualTo(look));
            Assert.That(game.State.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
            Assert.That(game.State.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(game.WorldCamera.cullingMask & (1 << VillageWeather.SkyLayer), Is.Not.Zero);
            var forecast = UnityEngine.Object.FindFirstObjectByType<VillageWeather>();
            Assert.That(sky.weatherModule.ecosystem.currentWeather, Is.SameAs(forecast.ProfileForDay(game.State.Day)));
            Assert.That((float)sky.timeModule.currentTime * 1440f, Is.EqualTo(game.State.Minute).Within(.1f));
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            Assert.That(game.State.Inventory.Entries, Is.Empty);
            Assert.That(game.State.RankOf(SkillId.Harvesting), Is.EqualTo(1));
            yield return Until(() => areaName.text == "솔바람 마을" && announcement.gameObject.activeSelf, 3f);
        }

        private void AssertWorldAppearance(CharacterCreationView editor)
        {
            var previews = editor.GetComponentsInChildren<RawImage>(true);
            Assert.That(previews.Length, Is.GreaterThanOrEqualTo(26));
            Assert.That(previews.All(preview => preview.texture is Texture2D), Is.True,
                "Choice cells use static authored images, never a preview RenderTexture.");
            Assert.That(editor.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>()), Is.Empty);
            var camera = game.WorldCamera;
            Assert.That(camera.isActiveAndEnabled && camera.targetTexture == null, Is.True);
            var visual = game.PlayerActor.VisualRoot;
            Assert.That(visual.gameObject.scene, Is.EqualTo(game.gameObject.scene));
            var renderers = visual.GetComponentsInChildren<Renderer>().Where(renderer => renderer.enabled).ToArray();
            Assert.That(renderers.Length, Is.GreaterThan(0));
            Assert.That(renderers.All(renderer => (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0), Is.True);
            var planes = GeometryUtility.CalculateFrustumPlanes(camera);
            Assert.That(renderers.Any(renderer => !renderer.forceRenderingOff && GeometryUtility.TestPlanesAABB(planes, renderer.bounds)),
                Is.True, "The editable world character must be visible to the existing camera.");
        }

        internal static void ForgetCreatorBindings(UnityEngine.SceneManagement.Scene loaded, LoadSceneMode _)
        {
            if (loaded.path != CharacterCreationFlow.ScenePath)
                return;
            var view = loaded.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CharacterCreationView>(true)).Single();
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            foreach (var field in typeof(CharacterCreationView).GetFields(fields)
                .Where(field => field.IsDefined(typeof(SerializeField), false)))
                field.SetValue(view, null);
            foreach (var button in view.GetComponentsInChildren<Button>(true))
            {
                button.onClick = null;
                button.targetGraphic = null;
            }
            foreach (var slider in view.GetComponentsInChildren<Slider>(true))
            {
                slider.onValueChanged = null;
                slider.targetGraphic = null;
                slider.handleRect = null;
                slider.fillRect = null;
            }
        }

        private static void SelectCreatorLook(CharacterCreationView editor, CharacterLook look)
        {
            Button Button(string name) => editor.GetComponentsInChildren<Button>(true).Single(button => button.name == name);
            Button("Basic tab").onClick.Invoke();
            foreach (var control in new[] { AppearanceControl.Body, AppearanceControl.Hair, AppearanceControl.Face, AppearanceControl.Expression })
                Button(control + " " + look.ValueOf(control)).onClick.Invoke();
            if (look.Male)
                for (int i = 0; i <= CharacterLook.BeardCount && editor.DraftLook.beard != look.beard; i++)
                    Button("Next Beard").onClick.Invoke();
            Button("Face tab").onClick.Invoke();
            foreach (var slider in editor.GetComponentsInChildren<Slider>())
                if (System.Enum.TryParse(slider.name.Replace(" slider", ""), out AppearanceControl control))
                    slider.value = look.ValueOf(control);
            Button("Body tab").onClick.Invoke();
            foreach (var slider in editor.GetComponentsInChildren<Slider>())
                if (System.Enum.TryParse(slider.name.Replace(" slider", ""), out AppearanceControl control) && CharacterLook.Available(control, look))
                    slider.value = look.ValueOf(control);
            if (!editor.DraftLook.SameColors(look))
            {
                Button("Color tab").onClick.Invoke();
                // The full-life scenario selects actual visible preset chips.
                Button("Color Hair").onClick.Invoke(); Button("Color preset 03").onClick.Invoke();
                Button("Color HairAccent").onClick.Invoke();
                if (look.hairAccentTint == 0)
                    Button("Default color").onClick.Invoke();
                else
                    Button("Color preset 07").onClick.Invoke();
                Button("Color Eye").onClick.Invoke(); Button("Color preset 06").onClick.Invoke();
                Button("Color Skin").onClick.Invoke(); Button("Color preset 02").onClick.Invoke();
            }
            Button("Basic tab").onClick.Invoke();
            Assert.That(editor.DraftLook, Is.EqualTo(look.Validated()));
        }

#if !UNITY_SERVER
        [UnityTest]
        public IEnumerator Curl39CanMoveAndSwitchDuringAndAfterBuild()
        {
            var look = new CharacterLook { body = 0, hair = 39, face = 1 };
            var model = CharacterAssembler.Build(game.Settings.Player, null, look);
            try
            {
                var camera = game.WorldCamera.transform;
                model.transform.position = camera.position + camera.forward * 3f - Vector3.up * 1.25f;
                var deformation = model.GetComponent<CharacterDeformation>();
                void Switch(int style)
                {
                    look = look.With(AppearanceControl.Hair, style);
                    P09Wardrobe.Apply(model.transform, look);
                    deformation.ApplyLook(look, true);
                }
                foreach (var style in new[] { 39, 33, 39, 6, 39 })
                {
                    Switch(style);
                    yield return null;
                    model.transform.position += camera.right * .075f;
                    yield return null;
                }
                var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(P09StylizedHair.Owns);
                var source = skin.sharedMesh;
                MagicaCloth Team() => model.GetComponentsInChildren<MagicaCloth>()
                    .SingleOrDefault(c => c.name == "Cloth - " + skin.name);
                yield return Until(() => Team() is { } team && team.IsValid(), 10f);
                var settings = Team().SerializeData;
                Assert.That(settings.clothType, Is.EqualTo(ClothProcess.ClothType.BoneCloth));
                Assert.That(settings.rootBones.Count, Is.EqualTo(8));
                Assert.That(settings.sourceRenderers, Is.Empty);
                for (int frame = 0; frame < 25; frame++)
                {
                    model.transform.Rotate(Vector3.up, 4f);
                    model.transform.position -= camera.right * .015f;
                    yield return null;
                    Assert.That(skin.sharedMesh, Is.SameAs(source));
                    Assert.That(skin.bones.All(b => b != null && float.IsFinite(b.position.y)), Is.True);
                }
                Switch(2);
                yield return null;
                Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>().Any(P09StylizedHair.Owns), Is.False);
            }
            finally { UnityEngine.Object.Destroy(model); }
        }

        [UnityTest]
        public IEnumerator LongHairStaysNearItsFittedPoseWhenClothStarts()
        {
            var look = new CharacterLook { body = 0, hair = 43, face = 1 };
            var model = CharacterAssembler.Build(game.Settings.Player, null, look);
            var baked = new Mesh();
            try
            {
                // Keep the stationary rig in view so the cloth team is active.
                var camera = game.WorldCamera.transform;
                model.transform.position = camera.position + camera.forward * 3f - Vector3.up * 1.25f;
                var hair = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(P09StylizedHair.Owns);
                var rest = hair.sharedMesh;
                hair.BakeMesh(baked);
                var before = baked.vertices;
                var clothName = "Cloth - " + hair.name;
                MagicaCloth Team() => model.GetComponentsInChildren<MagicaCloth>().SingleOrDefault(c => c.name == clothName);
                yield return Until(() => Team() is { } team && team.IsValid() && hair.sharedMesh != rest, 15f);
                var settings = Team().SerializeData;
                Assert.That(settings.animationPoseRatio, Is.EqualTo(1f));
                Assert.That(settings.colliderCollisionConstraint.colliderList.Count,
                    Is.EqualTo(P09HairDrape.ForBody(false).Length + 3), "Only the fitted body and the skull");
                yield return new WaitForSeconds(.45f);
                hair.BakeMesh(baked);
                var after = baked.vertices;
                Assert.That(after.Length, Is.EqualTo(before.Length));
                foreach (float side in new[] { -1f, 1f })
                {
                    var locks = Enumerable.Range(0, before.Length)
                        .Where(i => before[i].y < 1.20f && before[i].z * side > .08f).ToArray();
                    Assert.That(locks, Is.Not.Empty);
                    float outward = locks.Average(i => (after[i].z - before[i].z) * side);
                    Assert.That(outward, Is.LessThan(.015f), "A resting lock should not be ejected by a body collider");
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(baked);
                UnityEngine.Object.Destroy(model);
            }
        }

        [UnityTest]
        public IEnumerator P09UsesMagicaClothForTheActiveHairAndEquippedClothMeshes()
        {
            var look = new CharacterLook { body = 0, hair = 9, face = 1 };
            var failures = new List<string>();
            void RecordBuildFailure(string message, string stackTrace, LogType type)
            {
                if (message.StartsWith("Workerborn: Magica Cloth could not build ", StringComparison.Ordinal))
                    failures.Add(message);
            }
            Application.logMessageReceived += RecordBuildFailure;
            GameObject model = null;
            try
            {
                model = CharacterAssembler.Build(game.Settings.Player, null, look);
                var deformation = model.GetComponent<CharacterDeformation>();
                Assert.That(deformation, Is.Not.Null);
                int hitboxes = model.GetComponentsInChildren<Collider>(true).Length;
                MagicaCloth FindCloth(string renderer) => model.GetComponentsInChildren<MagicaCloth>()
                    .SingleOrDefault(c => c.name == "Cloth - " + renderer);
                yield return Until(() => FindCloth("Hair_09") is { } hair && hair.IsValid(), 15f);
                var oldHair = FindCloth("Hair_09");
                Assert.That(oldHair.SerializeData.clothType, Is.EqualTo(ClothProcess.ClothType.BoneCloth));
                Assert.That(oldHair.SerializeData.rootBones, Is.Not.Empty);
                var head = model.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
                Assert.That(oldHair.SerializeData.rootBones.All(root => root.IsChildOf(head)), Is.True);
                Assert.That(oldHair.SerializeData.colliderCollisionConstraint.mode, Is.EqualTo(ColliderCollisionConstraint.Mode.Edge));
                Assert.That(model.GetComponentsInChildren<MagicaCloth>().Length, Is.EqualTo(1));
                Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.name.Contains("_Armor_")), Is.False);

                // These are the remaining styles from the runtime warning
                // report. Each must actually finish building, not merely
                // stop printing the old skipped-auto-build warning.
                foreach (int style in new[] { 5, 6, 10, 12 })
                {
                    var next = look.With(AppearanceControl.Hair, style);
                    P09Wardrobe.Apply(model.transform, next);
                    deformation.ApplyLook(next, true);
                    string rendererName = $"Hair_{style:00}";
                    yield return Until(() => FindCloth(rendererName) is { } cloth && cloth.IsValid(), 15f);
                    Assert.That(model.GetComponentsInChildren<MagicaCloth>().Length, Is.EqualTo(1));
                }
                var dressed = look.With(AppearanceControl.Hair, 4);
                dressed.outfit = 12;
                // An authored resident or test appearance may choose a
                // full outfit directly; the actual player uses equipment.
                P09Wardrobe.Apply(model.transform, dressed);
                deformation.ApplyLook(dressed, true);
                yield return Until(() => FindCloth("Hair_04") is { } hair && hair.IsValid() &&
                    FindCloth("Fem_Armor_012_Chest_Cloak") is { } cape && cape.IsValid(), 15f);
                Assert.That(oldHair == null || !oldHair.isActiveAndEnabled, Is.True);
                var cloak = FindCloth("Fem_Armor_012_Chest_Cloak");
                Assert.That(cloak.SerializeData.clothType, Is.EqualTo(ClothProcess.ClothType.MeshCloth));
                Assert.That(cloak.SerializeData.sourceRenderers.Count, Is.EqualTo(1));
                var animator = model.GetComponentInChildren<Animator>();
                foreach (var joint in new[] { HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm })
                {
                    var forearm = animator.GetBoneTransform(joint);
                    var capsule = cloak.SerializeData.colliderCollisionConstraint.colliderList
                        .OfType<MagicaCapsuleCollider>().Single(c => c.transform.parent == forearm);
                    Assert.That(FindCloth("Hair_04").SerializeData.colliderCollisionConstraint.colliderList,
                        Has.No.Member(capsule));
                }
                Assert.That(model.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(hitboxes));
                deformation.ApplyLook(dressed.With(AppearanceControl.Height, 80));
                yield return null;
                Assert.That(cloak.IsValid(), Is.True);
                Assert.That(failures, Is.Empty, "A skipped automatic build is not a solver failure.");
            }
            finally
            {
                Application.logMessageReceived -= RecordBuildFailure;
                UnityEngine.Object.Destroy(model);
            }
        }
#endif

        [UnityTest]
        public IEnumerator RebirthCanKeepItsLookOrChooseAnotherInTheSharedScene()
        {
            var rules = game.State.Rules;
            var oldLook = new CharacterLook { body = 1, hair = 6, face = 2, outfit = 5,
                skinColor = 3, hairColor = 5, beard = 1, faceShape = new CharacterFaceShape { jawWidth = 30 },
                bodyShape = new CharacterBodyShape { arms = -25, abdomen = 40 } };
            var waiting = VillageState.BeforeFirstLife(rules);
            Assert.That(waiting.TryIncarnate(oldLook), Is.True);
            waiting.RebirthPersonalLife();
            yield return ReopenWorld(waiting.Export());
            Assert.That(game.InRebirthZone, Is.True);
            game.Hud.OpenDialogue(game.RebirthArea.Guide);
            var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            yield return Until(() => dialogue.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "이 모습 그대로 환생"), 3f);
            FindButton(dialogue, "이 모습 그대로 환생").onClick.Invoke();
            yield return Until(() => !game.InRebirthZone && !game.IsWorldTransitioning, 5f);
            Assert.That(CharacterCreationFlow.IsOpen, Is.False);
            Assert.That(game.State.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
            Assert.That(game.State.LifeLook, Is.EqualTo(oldLook));

            waiting = VillageState.Restore(game.CaptureSave(), rules);
            waiting.RebirthPersonalLife();
            yield return ReopenWorld(waiting.Export());
            Assert.That(game.State.Life, Is.EqualTo(3));
            game.Hud.OpenDialogue(game.RebirthArea.Guide);
            dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            yield return Until(() => dialogue.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "새로운 모습으로 환생"), 3f);
            SceneManager.sceneLoaded += ForgetCreatorBindings;
            try
            {
                FindButton(dialogue, "새로운 모습으로 환생").onClick.Invoke();
                yield return Until(() => UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            }
            finally
            {
                SceneManager.sceneLoaded -= ForgetCreatorBindings;
            }
            var editor = UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>();
            Assert.That(editor.DraftLook, Is.EqualTo(oldLook));
            var changed = oldLook;
            changed.face = 3;
            SelectCreatorLook(editor, changed);
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(changed));
            Assert.That(game.State.LifeLook, Is.EqualTo(oldLook));
            FindButton(editor, "외형 확정").onClick.Invoke();
            Assert.That(editor.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "이 모습으로 환생하시겠습니까?"), Is.True);
            FindButton(editor, "계속 편집").onClick.Invoke();
            Assert.That(game.AppearanceCameraAllowed, Is.True);
            Assert.That(editor.DraftLook, Is.EqualTo(changed));
            FindButton(editor, "취소").onClick.Invoke();
            yield return Until(() => !CharacterCreationFlow.IsOpen && !game.State.HasDepartedForIncarnation && !game.IsWorldTransitioning, 8f);
            Assert.That(game.InRebirthZone, Is.True);
            Assert.That(game.State.AwaitingIncarnation, Is.True);
            Assert.That(game.State.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
            Assert.That(game.State.LifeLook, Is.EqualTo(oldLook));
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(oldLook));
            Assert.That(game.State.Life, Is.EqualTo(3));
            Assert.That(game.CaptureSave().incarnationDeparture, Is.EqualTo(IncarnationDeparture.None));

            // Simulate closing the game while an actual draft is open.
            game.Hud.OpenDialogue(game.RebirthArea.Guide);
            game.OpenIncarnationEditor();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            editor = UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>();
            SelectCreatorLook(editor, changed);
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(changed));
            Assert.That(game.CaptureSave().incarnationDeparture, Is.EqualTo(IncarnationDeparture.EditAppearance));
            Assert.That(game.SaveGame(true), Is.True);
            yield return ReopenWorld();
            Assert.That(game.InRebirthZone, Is.True);
            Assert.That(game.State.AwaitingIncarnation, Is.True);
            Assert.That(game.State.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(game.State.Life, Is.EqualTo(3));
            Assert.That(game.State.LifeLook, Is.EqualTo(oldLook));
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(oldLook));
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(CharacterCreationFlow.IsOpen, Is.False);
            Assert.That(game.Hud.AppearanceUiConcealed, Is.False);
            game.Hud.OpenDialogue(game.RebirthArea.Guide);
            game.OpenIncarnationEditor();
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            editor = UnityEngine.Object.FindFirstObjectByType<CharacterCreationView>();
            Assert.That(game.State.Life, Is.EqualTo(3));
            Assert.That(editor.DraftLook, Is.EqualTo(oldLook));
            SelectCreatorLook(editor, changed);
            FindButton(editor, "외형 확정").onClick.Invoke();
            Assert.That(editor.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "이 모습으로 환생하시겠습니까?"), Is.True);
            FindButton(editor, "예, 진행").onClick.Invoke();
            yield return Until(() => !game.InRebirthZone && !game.IsWorldTransitioning, 8f);
            Assert.That(game.State.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Different));
            Assert.That(game.State.LifeLook, Is.EqualTo(changed));
        }

        [UnityTest]
        public IEnumerator ASeatClickApproachesTheSelectedSocketEvenFarFromTheFurniturePivot()
        {
            var worker = game.Worker;
            Vector3 footing = NearbyDestination(4f, direct: true);
            var furniture = new GameObject("Long furniture with distant socket");
            Vector3 away = Vector3.ProjectOnPlane(footing - worker.StandingPosition, Vector3.up).normalized;
            furniture.transform.position = footing + away * 5f;
            var interactive = furniture.AddComponent<SeatInteractable>();
            var child = new GameObject("Selected socket");
            child.transform.SetParent(furniture.transform);
            child.transform.position = footing + Vector3.up * .3f;
            var seat = child.AddComponent<SeatSlot>();
            typeof(SeatSlot).GetField("radial", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(seat, true);
            try
            {
                Assert.That(worker.InReach(furniture.transform.position, interactive.InteractionDistance), Is.False);
                // The clicked socket is reserved while walking, not merely once a character sits.
                interactive.RequestInteraction(worker, new Ray(seat.Position + Vector3.up * 4f, Vector3.down));
                Assert.That(worker.ReservedSeat, Is.SameAs(seat));
                var visitor = game.FindInteraction(VillageRole.Farmer).GetComponent<HarvestWorker>();
                Assert.That(game.SeatInUse(seat.Position, visitor), Is.True);
                Assert.That(game.SeatInUse(seat.Position, worker), Is.False);
                Assert.That(visitor.CommandSitAt(interactive, seat), Is.False);
                yield return Until(() => worker.Action == WorkerAction.Sitting && worker.OccupiedSeat == seat, 8f);
                Assert.That(worker.ReservedSeat, Is.Null);
                Assert.That(game.SeatInUse(seat.Position, visitor), Is.True);
                Assert.That(worker.InReach(furniture.transform.position, interactive.InteractionDistance), Is.False);
                Assert.That(worker.InReach(footing, .4f), Is.True);
                worker.Cancel();
                yield return Until(() => !worker.IsStandingUp && worker.OccupiedSeat == null, 4f);
                Assert.That(game.SeatInUse(seat.Position, visitor), Is.False);
            }
            finally
            {
                worker.Cancel();
                UnityEngine.Object.Destroy(furniture);
            }
        }

        [UnityTest]
        public IEnumerator TheWorkerStandsInPlaceBeforeMovingAwayFromASeat()
        {
            var worker = game.Worker;
            Vector3 ground = worker.transform.position;
            worker.ToggleSit();
            Assert.That(worker.Action, Is.EqualTo(WorkerAction.Sitting));
            Assert.That(worker.transform.position, Is.EqualTo(ground));
            worker.ToggleSit();
            Assert.That(worker.Action, Is.EqualTo(WorkerAction.Idle));

            var benches = new[] { GameObject.Find("Bench square"), GameObject.Find("Bench north") };
            foreach (var furniture in benches)
                foreach (var slot in furniture.GetComponentsInChildren<SeatSlot>())
                {
                    Vector3 approach = slot.ApproachPosition;
                    Assert.That(NavMesh.SamplePosition(game.SurfacePosition(approach.x, approach.z), out var reachable, .4f, NavMesh.AllAreas), Is.True);
                    Assert.That(worker.WarpTo(reachable.position), Is.True);
                    Assert.That(worker.ToggleSit(slot), Is.True, slot.transform.parent.name + " " + slot.name);
                    Assert.That(worker.OccupiedSeat, Is.SameAs(slot));
                }

            var bench = benches[0];
            var seat = bench.GetComponentInChildren<SeatSlot>();
            Assert.That(seat.Position.y - bench.transform.position.y, Is.InRange(.83f, .92f));
            Vector3 front = seat.Position + seat.Facing * Vector3.forward * .85f;
            Assert.That(seat.Covers(front), Is.True);
            Assert.That(seat.Covers(seat.Position - seat.Facing * Vector3.forward * .5f), Is.False);
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(front.x, front.z), out var standing, .35f, NavMesh.AllAreas), Is.True);
            Assert.That(worker.WarpTo(standing.position), Is.True);
            var actorVisual = worker.Actor.VisualRoot;
            Vector3 visualRest = actorVisual.localPosition;
            Assert.That(worker.ToggleSit(seat), Is.True);
            yield return new WaitForSeconds(1.1f);
            Assert.That(worker.Action, Is.EqualTo(WorkerAction.Sitting));
            Assert.That(worker.OccupiedSeat, Is.SameAs(seat));
            Assert.That(Quaternion.Angle(worker.transform.rotation, seat.Facing), Is.LessThan(.1f));
            Assert.That(actorVisual.localPosition.y, Is.GreaterThan(visualRest.y + .15f));
            var animation = worker.GetComponent<WorkerAnimation>();
            var agent = worker.GetComponent<NavMeshAgent>();
            Vector3 foothold = worker.transform.position;
            Vector3 visibleBefore = actorVisual.position;
            Vector3 destination = NearbyDestination();
            worker.CommandMove(destination);
            Assert.That(animation.IsStandingUp, Is.True);
            Assert.That(agent.isOnNavMesh, Is.True);
            yield return Until(() =>
            {
                if (!animation.IsStandingUp)
                    return true;
                Assert.That(agent.isStopped, Is.True);
                Assert.That(worker.OccupiedSeat, Is.SameAs(seat));
                Assert.That(Vector3.Distance(worker.transform.position, foothold), Is.LessThan(.01f));
                Assert.That(Vector3.ProjectOnPlane(actorVisual.position - visibleBefore, Vector3.up).magnitude, Is.LessThan(.01f));
                return false;
            }, 2f);
            yield return Until(() => Vector3.Distance(worker.transform.position, destination) < .25f, 4f);
            Assert.That(worker.OccupiedSeat, Is.Null);
            Assert.That(actorVisual.localPosition, Is.EqualTo(visualRest));
        }

        [UnityTest]
        public IEnumerator ReloadingALandedTrunkKeepsItAndItsSavedDropsInPlace()
        {
            var tree = game.Crops.OfType<LoggingTree>().First();
            var site = tree.Site();
            var midpoint = site.Point.Offset(0f, site.Section(TimberPart.Trunk).Length * .5f);
            float floor = game.SurfacePosition(midpoint.x, midpoint.z).y;
            var landed = TimberPose.AtTilt(midpoint, floor + site.BarkRadius, 0f, 90f);
            var save = game.CaptureSave();
            save.woodland = new WoodlandSave { trees = new[] { new TimberTreeSave
            {
                id = site.Id, felledDay = save.day, falling = true, landingPose = landed,
                parts = (1 << (int)TimberPart.Stump) | (1 << (int)TimberPart.Trunk)
            } } };
            var drop = new GroundDropSave
            {
                id = Guid.NewGuid().ToString("N"), itemId = ItemIds.Branch, quantity = 2,
                x = midpoint.x, z = midpoint.z, crownYield = true, harvestYield = true
            };
            drop.ReserveFor(game.Worker.PlayerId, GroundDropSave.UtcNow);
            save.drops = new[] { drop };
            yield return ReopenWorld(save);
            game.FindInteraction(VillageRole.Farmer).Routine.enabled = false;
            var trunk = WorldInteractable.Active.OfType<TimberPiece>().Single(piece => piece.TargetId == site.Id && piece.Part == TimberPart.Trunk);
            Assert.That(trunk.CanInteract, Is.True);
            Assert.That(UnityEngine.Object.FindFirstObjectByType<TimberFall>(), Is.Null);
            Assert.That(Vector3.Distance(trunk.transform.position, TimberLocation.Position(landed)), Is.LessThan(.02f));
            yield return new WaitForSeconds(1.2f);
            var record = game.CaptureSave();
            Assert.That(record.woodland.trees.Single().falling, Is.False);
            Assert.That(record.drops.Where(item => item.crownYield).Select(item => item.id), Is.EqualTo(new[] { drop.id }));
        }

        [UnityTest]
        public IEnumerator SleepUsesTheNewDaysWeatherAndReloadKeepsIt()
        {
            var forecast = UnityEngine.Object.FindFirstObjectByType<VillageWeather>();
            var sky = UnityEngine.Object.FindFirstObjectByType<CozyWeather>();
            Assert.That(forecast, Is.Not.Null);
            Assert.That(sky, Is.Not.Null);
            var startingProfile = forecast.ProfileForDay(game.State.Day);
            Assert.That(sky.weatherModule.ecosystem.currentWeather, Is.SameAs(startingProfile));

            int nextChange = Enumerable.Range(game.State.Day + 1, 60)
                .First(day => forecast.ProfileForDay(day) != startingProfile);
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            Vector3 atDoor = inn.Approach.position;
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(atDoor.x, atDoor.z), out var at, .8f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(at.position), Is.True);
            inn.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == inn.Interior && !game.IsWorldTransitioning, 3f);
            var keeper = game.FindInteraction(VillageRole.Innkeeper);
            Assert.That(game.SharesMap(keeper.transform.position), Is.True);
            keeper.RequestInteraction(game.Worker);
            yield return Until(() => game.Hud.IsSpeakingWith(keeper), 4f);
            var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            FindButton(dialogue, "쉬었다 가도 될까요?").onClick.Invoke();
            FindButton(dialogue, "내 방으로 들어간다").onClick.Invoke();
            yield return Until(() => game.CurrentInterior?.Lobby == inn.Interior && !game.IsWorldTransitioning, 3f);
            var room = game.CurrentInterior;
            var lobby = room.Lobby;
            var rainVisual = new GameObject("Forecast particle render test", typeof(ParticleSystem));
            rainVisual.transform.SetParent(sky.particleFXParent, worldPositionStays: false);
            yield return null;
            Assert.That(game.WorldCamera.cullingMask & (1 << rainVisual.layer), Is.Zero);
            Assert.That(lobby.MapBounds.width * lobby.MapBounds.height,
                Is.GreaterThan(2 * room.MapBounds.width * room.MapBounds.height));
            var guestDoor = lobby.GuestRoomDoor;
            Assert.That(guestDoor.Interior, Is.SameAs(room));
            room.Exit.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == lobby && !game.IsWorldTransitioning, 3f);
            Assert.That(Vector3.Distance(game.Worker.transform.position, guestDoor.Approach.position), Is.LessThan(.4f));
            guestDoor.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == room && !game.IsWorldTransitioning, 3f);
            Assert.That(game.CaptureSave().interior.id, Is.EqualTo(room.Id));
            Assert.That(NavMesh.SamplePosition(room.Bed.Approach.position, out var bedside, .35f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(bedside.position), Is.True);

            var fade = game.Hud.transform.Find("World transition").GetComponent<CanvasGroup>();
            var animation = game.Worker.GetComponent<WorkerAnimation>();
            var actorVisual = game.Worker.Actor.VisualRoot;
            Vector3 restOrigin = actorVisual.localPosition;
            for (int day = game.State.Day + 1; day <= nextChange; day++)
            {
                game.Sleep(false);
                Assert.That(game.State.Day, Is.EqualTo(day - 1));
                Assert.That(game.ControlsBlocked, Is.True);
                Assert.That(animation.RestPose, Is.EqualTo(WorkerRestPose.LieDown));
                yield return Until(() => animation.RestProgress >= .95f, 4f);
                Assert.That(actorVisual.localPosition, Is.EqualTo(restOrigin));
                yield return Until(() => game.State.Day == day, 6f);
                Assert.That(fade.alpha, Is.EqualTo(1f));
                Assert.That(animation.RestPose, Is.EqualTo(WorkerRestPose.Wake));
                yield return Until(() => !game.IsWorldTransitioning, 3f);
                Assert.That(fade.gameObject.activeSelf, Is.False);
                Assert.That(actorVisual.localPosition, Is.EqualTo(restOrigin));
                Assert.That(game.CurrentInterior, Is.SameAs(room));
                Assert.That(game.Worker.InReach(room.Bed.Approach.position, .9f), Is.True);
                yield return Until(() => !game.Worker.IsResting, 5f);
            }

            var expected = forecast.ProfileForDay(nextChange);
            Assert.That(sky.weatherModule.ecosystem.currentWeather, Is.SameAs(expected));
            Assert.That((float)sky.timeModule.currentTime * 1440f, Is.EqualTo(game.State.Minute).Within(.1f));
            Assert.That(game.SaveGame(true), Is.True);

            yield return ReopenWorld();
            sky = UnityEngine.Object.FindFirstObjectByType<CozyWeather>();
            Assert.That(game.State.Day, Is.EqualTo(nextChange));
            Assert.That(sky.weatherModule.ecosystem.currentWeather, Is.SameAs(expected));
        }

        [UnityTest]
        public IEnumerator SunsetStartsTheNewDateWithoutAFadeOrCollapseAndMidnightKeepsIt()
        {
            var state = game.State;
            state.TakeHit(1);
            int health = state.Health;
            var position = game.Worker.StandingPosition;
            var room = game.CurrentInterior;
            int oldDay = state.Day;
            double nextSunset = VillageCalendar.NextOccurrence(state.WorldMinute, oldDay, VillageCalendar.DayStartMinute);
            state.AdvanceTime((float)((nextSunset - .5d - state.WorldMinute) / state.Rules.MinutesPerSecond));
            yield return Until(() => state.Day == oldDay + 1, 3f);
            var fade = game.Hud.transform.Find("World transition").GetComponent<CanvasGroup>();
            Assert.That(game.IsWorldTransitioning, Is.False);
            Assert.That(fade.gameObject.activeSelf, Is.False);
            Assert.That(state.LastRestWasCollapse, Is.False);
            Assert.That(state.Health, Is.EqualTo(health));
            Assert.That(game.CurrentInterior, Is.SameAs(room));
            Assert.That(Vector3.Distance(game.Worker.StandingPosition, position), Is.LessThan(.5f));
            double midnight = VillageCalendar.NextOccurrence(state.WorldMinute, state.Day, 0);
            state.AdvanceTime((float)((midnight - .5d - state.WorldMinute) / state.Rules.MinutesPerSecond));
            yield return Until(() => state.Minute < 2f, 3f);
            Assert.That(state.Day, Is.EqualTo(oldDay + 1));
            Assert.That(game.IsWorldTransitioning, Is.False);

            var journal = (JournalWindowView)game.Hud.OpenWindow("progress");
            yield return null;
            var date = journal.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Selected date");
            var heading = journal.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Fortnight heading");
            Assert.That(date.text, Does.StartWith(state.Date.Title));
            Assert.That(heading.text, Does.Contain(state.Date.FortnightName).And.Contain(state.Date.SeasonName));
            Assert.That(journal.GetComponentsInChildren<CalendarGlyph>(true), Has.Length.EqualTo(15));
            Assert.That(journal.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "현재 욕구"), Is.False);
            var next = journal.GetComponentsInChildren<Button>().Single(b => b.name == "Next cycle");
            string current = heading.text;
            next.onClick.Invoke();
            Assert.That(heading.text, Is.Not.EqualTo(current));
            var future = state.Rules.Calendar.DateAt(state.Day + 15);
            Assert.That(heading.text, Does.Contain(future.FortnightName).And.Contain(future.SeasonName));
            Assert.That(journal.GetComponentsInChildren<TMP_Text>().Any(t => t.name == "Milestone title"), Is.False);
            FindButton(journal, "오늘").onClick.Invoke();
            Assert.That(date.text, Does.StartWith(state.Date.Title));
            FindButton(journal, "목록 보기").onClick.Invoke();
            Assert.That(heading.gameObject.activeInHierarchy, Is.False);
            FindButton(journal, "달력 보기").onClick.Invoke();
            Assert.That(heading.gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator GeneratedClockCalendarAndJournalGraphicsAreReadyForRaycasting()
        {
            var clock = game.Hud.GetComponentInChildren<VillageClockView>();
            var clockGlyphs = clock.GetComponentsInChildren<CalendarGlyph>(true);
            Assert.That(clock.GetComponent<IPointerClickHandler>(), Is.Null);
            Assert.That(clockGlyphs.Length, Is.EqualTo(6));
            Assert.That(clockGlyphs.Any(glyph => glyph.name == "Hands"), Is.True);
            Assert.That(clockGlyphs.Any(glyph => glyph.name == "Lunar shadow"), Is.True);
            var moon = clockGlyphs.Single(glyph => glyph.name == "Moon");
            Assert.That(clockGlyphs.Any(glyph => glyph.name == "Temperature"), Is.True);

            CheckGraphics(clock.gameObject);
            RaycastMoon();

            var calendar = game.Hud.OpenWindow("calendar");
            Assert.That(calendar, Is.TypeOf<JournalWindowView>());
            Assert.That(calendar.GetComponentsInChildren<CalendarGlyph>(true).Length, Is.EqualTo(15));
            CheckGraphics(calendar.gameObject);
            yield return null;
            RaycastMoon();

            // All journal tabs build additional native uGUI objects at
            // runtime, including the large map's second clock.
            foreach (string tab in new[] { "character", "map", "progress", "system" })
            {
                var journal = game.Hud.OpenWindow(tab);
                CheckGraphics(journal.gameObject);
                yield return null;
                RaycastMoon();
            }

            void CheckGraphics(GameObject root)
            {
                foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
                    Assert.That(graphic.GetComponent<CanvasRenderer>(), Is.Not.Null, graphic.name);
            }

            void RaycastMoon()
            {
                Canvas.ForceUpdateCanvases();
                Vector2 pixel = RectTransformUtility.WorldToScreenPoint(null,
                    moon.rectTransform.TransformPoint(moon.rectTransform.rect.center));
                Assert.DoesNotThrow(() => game.Targeting.UiAt(pixel));
            }
        }

        [UnityTest]
        public IEnumerator RestClipsSampleTheOriginalFallAndWakeTiming()
        {
            var animation = game.Worker.GetComponent<WorkerAnimation>();
            var clips = (AnimationClipPlayable[])typeof(WorkerAnimation)
                .GetField("clips", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(animation);
            foreach (var pose in new[] { WorkerRestPose.Collapse, WorkerRestPose.LieDown, WorkerRestPose.Wake })
            {
                var clip = game.Settings.RestAnimation(pose);
                Assert.That(clip, Is.Not.Null, pose.ToString());
                foreach (float phase in new[] { .12f, .31f, .59f, .71f, .91f })
                {
                    animation.SetRestPose(pose, clip, phase);
                    var input = clips.Single(c => c.GetAnimationClip() == clip);
                    Assert.That(input.GetTime() / clip.length, Is.EqualTo(phase).Within(.002),
                        $"{pose} at {phase:P0}");
                }
            }
            animation.SetRestPose(WorkerRestPose.None, null);
            yield break;
        }

        [UnityTest]
        public IEnumerator LosingConsciousnessPlaysTheFallAndWakesThePlayerAtTheInnBed()
        {
            var animation = game.Worker.GetComponent<WorkerAnimation>();
            int day = game.State.Day;
            game.ReceiveAnimalHit(game.Worker, game.State.Health);
            Assert.That(animation.RestPose, Is.EqualTo(WorkerRestPose.Collapse));
            Assert.That(game.State.Day, Is.EqualTo(day));
            Assert.That(game.Worker.AcceptsMovementCommands, Is.False);
            yield return Until(() => game.State.Day == day + 1 && animation.RestPose == WorkerRestPose.Wake, 6f);
            Assert.That(game.CurrentInterior.Bed, Is.Not.Null);
            Assert.That(game.Worker.InReach(game.CurrentInterior.Bed.Approach.position, .9f), Is.True);
            yield return Until(() => !game.Worker.IsResting && !game.IsWorldTransitioning, 5f);
            Assert.That(game.State.Health, Is.EqualTo(game.State.HealthLimit));
            Assert.That(game.Worker.AcceptsMovementCommands, Is.True);
        }

        [UnityTest]
        public IEnumerator AHenCanShiftBeforeItMovesFarEnoughToInterruptHarvest()
        {
            var hen = UnityEngine.Object.FindFirstObjectByType<AnimalNpc>();
            var wander = hen.GetComponent<AnimalWander>();
            wander.SetSuspended(true);
            Assert.That(NavMesh.SamplePosition(hen.transform.position + Vector3.right * 1.6f, out var stand, .8f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(stand.position), Is.True);

            int charges = hen.Remaining;
            double stamina = game.State.Stamina;
            int drops = game.GroundItemCount;
            string notice = null;
            void Capture(string message) => notice = message;
            game.Worker.Message += Capture;
            try
            {
                game.Worker.CommandHarvest(hen);
                yield return Until(() => game.Worker.ActiveCrop == hen, 2f);
                Vector3 start = hen.transform.position;
                Vector3 away = Vector3.ProjectOnPlane(start - game.Worker.transform.position, Vector3.up).normalized;
                hen.transform.position = start + away * .55f;
                yield return null;
                Assert.That(game.Worker.ActiveCrop, Is.SameAs(hen));
                hen.transform.position = start + away * .9f;
                yield return Until(() => game.Worker.ActiveCrop == null, 1f);
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
                Assert.That(hen.Progress, Is.Zero);
                Assert.That(hen.Remaining, Is.EqualTo(charges));
                Assert.That(game.State.Stamina, Is.LessThan(stamina));
                Assert.That(game.GroundItemCount, Is.EqualTo(drops));
                Assert.That(notice, Does.Contain("채집에 실패"));
                Assert.That(game.Worker.GetComponent<WorkerAnimation>().Gesture, Is.EqualTo(WorkerGesture.GatherFailure));
            }
            finally
            {
                game.Worker.Message -= Capture;
            }
        }

        [UnityTest]
        public IEnumerator RightClickGroundWalksToTheChosenSeatAndReplacingThePathCancelsIt()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var worker = game.Worker;
                yield return null;
                var start = worker.StandingPosition;
                Vector2 screen = default;
                Vector3 spot = default;
                bool found = false;
                for (int angle = 0; angle < 360; angle += 30)
                {
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * 2.3f;
                    screen = game.WorldCamera.WorldToScreenPoint(worker.StandingPosition + offset);
                    if (!game.Targeting.TryPlacementPoint(screen, out spot, out var facility) || facility != null ||
                        worker.InReach(spot, 1f) || !worker.CanSitOnGroundAt(spot)) continue;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                    yield return null;
                    if (game.Targeting.CurrentTarget != null || game.Targeting.OverUi(screen)) continue;
                    found = true;
                    break;
                }
                Assert.That(found, Is.True);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, buttons = 2 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen + Vector2.right * 15f });
                yield return null;
                Assert.That(game.CameraRig.RightClickThisFrame, Is.False);
                Assert.That(game.Hud.GetComponentInChildren<WorldContextView>(), Is.Null);

                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, buttons = 2 });
                yield return null;
                Assert.That(game.Targeting.TryPlacementPoint(screen, out spot, out _), Is.True);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                yield return null;
                var menu = game.Hud.GetComponentInChildren<WorldContextView>();
                Assert.That(menu, Is.Not.Null);
                Assert.That(menu.IsItemMenu, Is.False);
                Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "눈 퍼담기"), Is.False);
                FindButton(menu, "여기에 앉기").onClick.Invoke();
                Assert.That(worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(worker.InReach(spot, .15f), Is.False);

                worker.CommandMove(spot);
                yield return Until(() => worker.Action != WorkerAction.Moving, 5f);
                Assert.That(worker.Action, Is.EqualTo(WorkerAction.Idle));

                Assert.That(game.Hud.TryOpenGroundContext(start, screen), Is.True);
                FindButton(menu, "여기에 앉기").onClick.Invoke();
                yield return Until(() => worker.Action == WorkerAction.Sitting, 5f);
                Assert.That(worker.InReach(start, .15f), Is.True);
                Assert.That(worker.CurrentMount, Is.Null);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator SnowMenuUsesOnlyEmptyInventoryVesselsAndMeasuresOnePortionOnRelease()
        {
            var rules = game.State.Rules;
            var calendar = rules.Calendar;
            try
            {
                rules.Calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Samhain };
                var bag = game.State.Inventory;
                Assert.That(bag.TryAdd(ItemIds.Ladle, 1), Is.True);
                Assert.That(bag.TryAdd(ItemIds.Bowl, 1, new EquipmentCondition
                {
                    contents = new VesselContents { id = VesselContents.Snow, ml = 85 }
                }), Is.True);
                var ladle = bag.Entries.Single(e => e.ItemId == ItemIds.Ladle);
                int id = ladle.Id;
                var target = NearbyDestination(2.8f, direct: true);
                Assert.That(game.Hud.TryOpenGroundContext(target, game.WorldCamera.WorldToScreenPoint(target)), Is.True);
                var menu = game.Hud.GetComponentInChildren<WorldContextView>();
                FindButton(menu, "눈 퍼담기").onClick.Invoke();
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                yield return Until(() => menu.IsOpen && menu.GetComponentInChildren<HoldButton>() != null, 5f);
                Assert.That(game.Worker.InReach(target, VesselTransfer.Reach), Is.True);
                Assert.That(menu.GetComponentsInChildren<HoldButton>().Length, Is.EqualTo(1));
                var row = menu.GetComponentInChildren<HoldButton>();
                Assert.That(row.GetComponentInChildren<TMP_Text>().text, Does.Contain(ladle.Spec.Name));
                var data = new PointerEventData(EventSystem.current);
                row.OnPointerDown(data);
                Assert.That(game.Hud.MeasuringVessel, Is.True);
                row.OnPointerUp(data);
                Assert.That(bag.Find(id).Condition.contents.Empty, Is.True);
                Assert.That(menu.IsOpen, Is.True);
                row.OnPointerDown(data);
                yield return new WaitForSecondsRealtime(.85f);
                Assert.That(bag.Find(id).Condition.contents.Empty, Is.True);
                var held = game.Worker.GetComponent<WorkerAnimation>().HeldVesselRoot;
                Assert.That(held, Is.Not.Null);
                // The handle is raised above the base of the scoop in SM_PROP_spoon_02.
                var shaft = held.TransformPoint(new Vector3(0, .047f, -.15f));
                Assert.That(Vector3.Distance(shaft, held.parent.TransformPoint(WorkerAnimation.LadlePalm)), Is.LessThan(.004f));
                row.OnPointerUp(data);
                var portion = bag.Find(id).Condition.contents;
                Assert.That(portion.id, Is.EqualTo(VesselContents.Snow));
                Assert.That(portion.ml, Is.InRange(1, ladle.Spec.CapacityMl));
                Assert.That(menu.IsOpen, Is.False);
                row.OnPointerUp(data);
                Assert.That(bag.Find(id).Condition.contents.ml, Is.EqualTo(portion.ml));
                Assert.That(bag.Entries.Single(e => e.ItemId == ItemIds.Bowl).Condition.contents.ml, Is.EqualTo(85));

                // Both vessels are now full or partially filled. A scoop cannot
                // silently become a pour, or supply another container.
                int version = bag.Version;
                Assert.That(game.Hud.TryOpenGroundContext(target, game.WorldCamera.WorldToScreenPoint(target)), Is.True);
                var scoop = FindButton(menu, "눈 퍼담기");
                Assert.That(scoop.interactable, Is.False);
                Assert.That(scoop.GetComponent<UiHoverHint>().Text, Is.EqualTo("눈을 담을 곳이 없다."));
                scoop.onClick.Invoke();
                Assert.That(menu.IsOpen, Is.True);
                Assert.That(game.Hud.MeasuringVessel, Is.False);
                Assert.That(bag.Version, Is.EqualTo(version));
                Assert.That(bag.TryAdd(ItemIds.Bowl, 1), Is.True);
                yield return null;
                Assert.That(scoop.interactable, Is.True);
                Assert.That(scoop.GetComponent<UiHoverHint>().Text, Is.Null);
                game.Hud.CloseWorldContext();
            }
            finally
            {
                rules.Calendar = calendar;
            }
        }

        [UnityTest]
        public IEnumerator SpaceSitsAndStandsWhenNoMountIsNearby()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Assert.That(game.FindNearbyMount(null), Is.Null);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return Until(() => game.Worker.Action == WorkerAction.Sitting, 1f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return Until(() => game.Worker.Action == WorkerAction.Idle, 2f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator InsufficientStaminaBlocksRepeatedAttackClicksBeforeMovementOrAnimation()
        {
            var worker = game.Worker;
            var rabbit = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(animal => animal.Combat != null);
            var tree = game.Crops.OfType<LoggingTree>().First(t => t.CanInteract);
            game.State.SpendWorkStamina(game.State.Stamina - .5d);
            int sequence = worker.WorkSequence;
            foreach (var target in new WorldInteractable[] { rabbit, tree })
            {
                var actions = new List<WorldContextAction>();
                target.AddContextActions(game, actions);
                var attack = actions.Single(a => a.Label == "공격하기");
                Assert.That(attack.BlockedReason?.Invoke(), Does.Contain("스태미나"));
                target.RequestInteraction(worker);
                Assert.That(worker.Action, Is.EqualTo(WorkerAction.Idle));
                var approach = target.transform.position + Vector3.right * (target.InteractionDistance * .8f);
                Assert.That(NavMesh.SamplePosition(approach, out var at, .5f, NavMesh.AllAreas), Is.True);
                Assert.That(worker.WarpTo(at.position), Is.True);
                for (int attempt = 0; attempt < 3; attempt++)
                    target.RequestInteraction(worker);
                Assert.That(worker.WorkSequence, Is.EqualTo(sequence));
                Assert.That(worker.Action, Is.EqualTo(WorkerAction.Idle));
                Assert.That(game.State.Stamina, Is.EqualTo(.5d));
            }
            int cost = tree.StrikeStaminaCost(game.State, 3);
            game.State.RecoverStamina(60f, sitting: false);
            game.State.SpendWorkStamina(game.State.Stamina - cost);
            Assert.That(worker.AttackObstacle(tree), Is.Null);
            tree.RequestInteraction(worker);
            yield return Until(() => worker.WorkSequence > sequence && worker.Action == WorkerAction.Idle, 4f);
            Assert.That(worker.WorkSequence, Is.EqualTo(sequence + 1));
            Assert.That(game.State.Stamina, Is.Zero.Within(.001d));
        }

        [UnityTest]
        public IEnumerator ConsecutivePunchesChangeOncePerAttackAndReplicateWithoutAnIdleFrame()
        {
            var tree = game.Crops.OfType<LoggingTree>().First(t => t.CanInteract);
            var worker = game.Worker;
            var approach = tree.transform.position + Vector3.right * (tree.InteractionDistance * .8f);
            Assert.That(NavMesh.SamplePosition(approach, out var at, .5f, NavMesh.AllAreas), Is.True);
            Assert.That(worker.WarpTo(at.position), Is.True);
            var peer = UnityEngine.Object.Instantiate(game.Settings.RemotePlayerPrefab, at.position, Quaternion.identity);
            try
            {
                var look = worker.Actor.CurrentLook;
                peer.Bind(game, "strike-peer", "동료", look);
                peer.ShowTimberCarry(game.Settings.Timber, false);
                var local = worker.GetComponent<WorkerAnimation>();
                var remote = peer.GetComponent<WorkerAnimation>();
                AnimationClip last = null;
                for (int i = 0; i < 3; i++)
                {
                    worker.CommandAttack(tree);
                    yield return Until(() => worker.Action == WorkerAction.Attacking, 2f);
                    var pose = game.CaptureAvatar();
                    Assert.That(pose.punchVariant, Is.InRange(1, 4));
                    var selected = game.Settings.Actions.Punch(pose.punchVariant);
                    Assert.That(selected, Is.Not.Null);
                    Assert.That(selected, Is.Not.SameAs(last));
                    Assert.That(WorkClip(local), Is.SameAs(selected));
                    worker.CommandAttack(tree);
                    Assert.That(game.CaptureAvatar().punchVariant, Is.EqualTo(pose.punchVariant));

                    // Deliberately deliver only the work snapshots, like two back-to-back clicks.
                    pose.look = look;
                    peer.SetPose(pose, at.position.y);
                    Assert.That(WorkClip(remote), Is.SameAs(selected));
                    last = selected;
                    yield return Until(() => worker.Action == WorkerAction.Idle, 3f);
                    Assert.That(game.CaptureAvatar().punchVariant, Is.Zero);
                }
            }
            finally { UnityEngine.Object.Destroy(peer.gameObject); }

            static AnimationClip WorkClip(WorkerAnimation animation)
            {
                var clips = (AnimationClipPlayable[])typeof(WorkerAnimation)
                    .GetField("clips", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(animation);
                return clips[(int)WorkerMotion.Work].GetAnimationClip();
            }
        }

        [UnityTest]
        public IEnumerator LosingStaminaDuringWindupDoesNotCancelTheStrike()
        {
            var rabbit = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(animal => animal.Combat != null);
            var approach = rabbit.transform.position + Vector3.right * .75f;
            Assert.That(NavMesh.SamplePosition(approach, out var at, .4f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(at.position), Is.True);
            int before = rabbit.Health;
            rabbit.RequestInteraction(game.Worker);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Attacking));
            game.State.SpendWorkStamina(game.State.Stamina);
            yield return Until(() => game.Worker.Action == WorkerAction.Idle, 3f);
            Assert.That(rabbit.Health, Is.LessThan(before));
            Assert.That(game.State.Stamina, Is.Zero);
            rabbit.RequestInteraction(game.Worker);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
        }

        [UnityTest]
        public IEnumerator RabbitRequiresAFreshClickForEachStrikeAndDropsLootOnDefeat()
        {
            var rabbit = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(animal => animal.Combat != null);
            var approach = rabbit.transform.position + Vector3.right * .75f;
            Assert.That(NavMesh.SamplePosition(approach, out var at, .4f, NavMesh.AllAreas), Is.True);
            game.Worker.WarpTo(at.position);
            game.CameraRig.SnapToTarget();
            WorldNameplateView nameplate = null;
            yield return Until(() =>
            {
                nameplate = UnityEngine.Object.FindObjectsByType<WorldNameplateView>(FindObjectsSortMode.None)
                    .SingleOrDefault(view => view.Subject == rabbit);
                return nameplate != null;
            }, 2f);
            var healthBar = nameplate.transform.Find("Health bar");
            var fill = healthBar.Find("Health fill").GetComponent<Image>();
            var change = healthBar.Find("Health change").GetComponent<Image>();
            Vector2 labelSize = nameplate.Rect.rect.size;
            int health = rabbit.Health;
            int stamina = game.State.Energy;
            int drops = game.GroundItemCount;
            rabbit.RequestInteraction(game.Worker);
            yield return Until(() => healthBar.gameObject.activeSelf, 2f);
            Assert.That(nameplate.Rect.rect.size, Is.EqualTo(labelSize));
            yield return Until(() => rabbit.Health < health, 3f);
            Assert.That(rabbit.HealthVisibleUntil - Time.unscaledTime, Is.InRange(59f, 60f));
            yield return Until(() => change.fillAmount > fill.fillAmount + .05f, .2f);
            int remaining = rabbit.Health;
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Attacking));
            rabbit.RequestInteraction(game.Worker);
            yield return Until(() => game.State.Energy < stamina && game.Worker.Action == WorkerAction.Idle, 3f);
            Assert.That(rabbit.Health, Is.EqualTo(remaining), "A click during the delay must not queue a strike.");
            Assert.That(healthBar.gameObject.activeSelf, Is.True);
            Assert.That(fill.fillAmount, Is.EqualTo((float)remaining / rabbit.Combat.Health).Within(.01f));

            while (!rabbit.IsDefeated)
            {
                int before = rabbit.Health;
                rabbit.RequestInteraction(game.Worker);
                yield return Until(() => rabbit.Health < before && game.Worker.Action == WorkerAction.Idle, 3f);
            }
            Assert.That(rabbit.LootTaken, Is.True);
            Assert.That(rabbit.CanInteract, Is.False);
            Assert.That(rabbit.GetComponent<NavMeshAgent>().enabled, Is.False);
            Assert.That(rabbit.GetComponentsInChildren<Collider>(true).All(collider => !collider.enabled), Is.True);
            Assert.That(rabbit.gameObject.activeSelf, Is.True);
            Assert.That(nameplate.Target, Is.Null);
            Assert.That(fill.fillAmount, Is.Zero);
            Assert.That(game.GroundItemCount, Is.EqualTo(drops + rabbit.Combat.LootCount));
            rabbit.RequestInteraction(game.Worker);
            Assert.That(game.GroundItemCount, Is.EqualTo(drops + rabbit.Combat.LootCount));

            yield return Until(() => !rabbit.gameObject.activeSelf, rabbit.Combat.CorpseSeconds + 2f);
            Assert.That(GameObject.Find("CorpseDespawn(Clone)"), Is.Not.Null);
            Assert.That(game.CaptureSave().animalStates.Single(animal => animal.id == rabbit.PersistentId).health, Is.Zero);
            rabbit.ResetEncounter();
            Assert.That(rabbit.gameObject.activeSelf, Is.True);
            Assert.That(rabbit.GetComponentsInChildren<Collider>(true).Any(collider => collider.enabled), Is.True);
            Assert.That(rabbit.Health, Is.EqualTo(rabbit.Combat.Health));
        }

        [UnityTest]
        public IEnumerator RabbitTakesACommittedHitAndPursuesAPlayerWhoRuns()
        {
            var rabbit = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(animal => animal.Combat != null);
            var agent = rabbit.GetComponent<NavMeshAgent>();
            Vector3 home = rabbit.transform.position;
            Vector3 start = home + Vector3.right * (rabbit.InteractionDistance - .12f);
            Vector3 sidestep = home - Vector3.right * 1.1f;
            Vector3 escape = home + Vector3.right * 12f;
            Assert.That(rabbit.Combat.ChaseRadius, Is.EqualTo(30f));
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(start.x, start.z), out var attacker, .18f, NavMesh.AllAreas), Is.True);
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(sidestep.x, sidestep.z), out var shifted, .18f, NavMesh.AllAreas), Is.True);
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(escape.x, escape.z), out var retreat, .5f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(attacker.position), Is.True);
            int health = rabbit.Health;
            rabbit.RequestInteraction(game.Worker);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Attacking));
            Assert.That(agent.Warp(shifted.position), Is.True);
            Assert.That(game.Worker.InReach(rabbit.transform.position, rabbit.InteractionDistance + .55f), Is.False);
            yield return Until(() => rabbit.Health < health, 2f);
            Assert.That(rabbit.GetComponent<HitFlash>().isActiveAndEnabled, Is.True);
            Assert.That(GameObject.Find("CombatHit(Clone)"), Is.Not.Null);

            int playerHealth = game.State.Health;
            Assert.That(game.Worker.WarpTo(retreat.position), Is.True);
            yield return Until(() => agent.hasPath && agent.velocity.sqrMagnitude > .01f, 3f);
            yield return Until(() => game.State.Health < playerHealth, 8f);
            Assert.That(game.PlayerActor.VisualRoot.GetComponent<HitFlash>().isActiveAndEnabled, Is.True);
            yield return Until(() => !rabbit.GetComponent<HitFlash>().isActiveAndEnabled, 1f);
        }

        [UnityTest]
        public IEnumerator AttackApproachUpdatesBeforeReachingTheRabbitsOldPosition()
        {
            var rabbit = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(animal => animal.Combat != null);
            var targetAgent = rabbit.GetComponent<NavMeshAgent>();
            rabbit.GetComponent<AnimalWander>().SetSuspended(true);
            Vector3 first = NearbyDestination(5f, direct: true);
            Vector3 second = NearbyDestination(8f, direct: true);
            Assert.That(targetAgent.Warp(first), Is.True);
            var worker = game.Worker;
            var agent = worker.GetComponent<NavMeshAgent>();
            int health = rabbit.Health;
            rabbit.RequestInteraction(worker);
            Assert.That(worker.Action, Is.EqualTo(WorkerAction.Moving));
            Vector3 previous = agent.destination;

            Assert.That(targetAgent.Warp(second), Is.True);
            yield return Until(() => Vector3.Distance(agent.destination, previous) > .8f &&
                !worker.InReach(previous, 1f), .8f);
            yield return Until(() => worker.Action == WorkerAction.Attacking, 5f);
            yield return Until(() => rabbit.Health < health, 2f);
        }

        [UnityTest]
        public IEnumerator TopLeftStatusShowsThePlayerAndHealthChanges()
        {
            var state = game.State;
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var potion = merchant.Definition.ShopItems.Single(item => item.Id == ItemIds.HealthPotion).ToSpec();
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, potion.Price), Is.True);
            Assert.That(game.Perform(() => state.TryBuy(ItemIds.HealthPotion)), Is.True);
            var entry = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.HealthPotion);

            var status = GameObject.Find("Character status").transform;
            Assert.That(((RectTransform)status).anchorMin, Is.EqualTo(Vector2.up));
            Assert.That(status.Find("Header/Character name").GetComponent<TMP_Text>().text, Is.EqualTo(game.LegendPlayerName));
            Assert.That(status.Find("Experience icon").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(status.Find("Health icon").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(status.Find("Stamina icon").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(status.Find("Fullness icon").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(status.Find("AP").GetComponent<TMP_Text>().text, Is.EqualTo($"{state.AP:N0} AP"));
            Assert.That(status.Find("Attributes").gameObject.activeSelf, Is.False);
            Assert.That(status.Find("Ability icon").GetComponent<Image>().sprite, Is.Not.Null);
            var gold = status.Find("Gold").GetComponent<TMP_Text>();
            yield return Until(() => gold.text == $"{state.Gold:N0} Gold", 1f);
            var health = status.Find("Health bar");
            var fill = health.Find("Health fill").GetComponent<Image>();
            var change = health.Find("Health change").GetComponent<Image>();
            var stamina = status.Find("Stamina bar background/Stamina bar").GetComponent<Image>();
            float staminaBefore = stamina.fillAmount;
            game.ReceiveAnimalHit(game.Worker, potion.HealthRestore + 10);
            yield return Until(() => change.fillAmount > fill.fillAmount + .05f, 1f);
            Assert.That(change.color.r, Is.GreaterThan(change.color.g));
            float damaged = (float)state.Health / state.HealthLimit;
            Assert.That(fill.fillAmount, Is.EqualTo(damaged).Within(.01f));
            yield return Until(() => change.fillAmount == 0f, 1f);

            game.Hud.OpenItemContext(entry.Id, new Vector2(Screen.width * .5f, Screen.height * .5f));
            var context = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
            var use = FindButton(context, "사용");
            Assert.That(use.interactable, Is.True);
            use.onClick.Invoke();
            Assert.That(state.Inventory.Find(entry.Id), Is.Null);
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 10));
            yield return Until(() => change.fillAmount > fill.fillAmount + .05f, 1f);
            Assert.That(change.color.g, Is.GreaterThan(change.color.r));
            Assert.That(fill.fillAmount, Is.LessThan((float)state.Health / state.HealthLimit));
            yield return Until(() => change.fillAmount == 0f, 1f);
            Assert.That(fill.fillAmount, Is.EqualTo((float)state.Health / state.HealthLimit).Within(.01f));
            Assert.That(stamina.fillAmount, Is.EqualTo(staminaBefore));
        }

        [UnityTest]
        public IEnumerator PlayerStatusCentersProgressAndLayersExcessFullness()
        {
            var status = UnityEngine.Object.FindFirstObjectByType<PlayerStatusView>();
            var labels = status.GetComponentsInChildren<TMP_Text>().Where(t => !t.transform.IsChildOf(status.transform.Find("Menu rail")))
                .ToDictionary(label => label.name);
            var gauge = status.transform.Find("Experience bar background");
            foreach (string row in new[] { "Health bar", "Stamina bar background", "Fullness bar background" })
            {
                var meter = (RectTransform)status.transform.Find(row);
                Assert.That(meter.position.x, Is.EqualTo(gauge.position.x).Within(.01f));
                Assert.That(meter.rect.width, Is.EqualTo(((RectTransform)gauge).rect.width));
            }
            var bars = status.GetComponentsInChildren<Image>().Where(i => !i.transform.IsChildOf(status.transform.Find("Menu rail")))
                .ToDictionary(image => image.name);
            var state = game.State;
            var save = state.Export();
            save.level = 7;
            save.totalLevel = Math.Max(save.totalLevel, 7);
            save.experience = 21;
            double threshold = state.FullnessLimit * state.Rules.Nutrition.overeatingThreshold;
            save.fullness = threshold / 2d;
            status.Refresh(game.LegendPlayerName, VillageState.Restore(save, state.Rules));

            Assert.That(labels["Character name"].text, Is.EqualTo(game.LegendPlayerName));
            Assert.That(labels["Level"].text, Is.EqualTo("Lv.7"));
            Assert.That(labels["Experience value"].text, Is.EqualTo("23%"));
            Assert.That(labels["Experience value"].raycastTarget, Is.True);
            Assert.That(labels["Experience value"].GetComponent<UiHoverHint>().Text, Does.Contain("21 / "));
            foreach (string label in new[] { "Experience value", "Health value", "Stamina value", "Fullness value" })
                Assert.That(labels[label].alignment, Is.EqualTo(TextAlignmentOptions.Center));
            foreach (var label in labels.Values)
            {
                Assert.That(label.fontSharedMaterial, Is.SameAs(labels["Gold"].fontSharedMaterial), label.name);
                Assert.That(label.GetPreferredValues(label.text).y, Is.LessThanOrEqualTo(label.rectTransform.rect.height), label.name);
                label.ForceMeshUpdate();
                var characters = label.textInfo.characterInfo.Take(label.textInfo.characterCount);
                Assert.That(characters.Count(character => character.isVisible),
                    Is.EqualTo(label.text.Count(character => !char.IsWhiteSpace(character))), label.name);
            }
            Assert.That(bars["Experience bar"].fillAmount, Is.EqualTo(21f / 90f).Within(.001f));
            Assert.That(bars["Fullness bar"].fillAmount, Is.EqualTo(.5f).Within(.001f));
            Assert.That(bars["Fullness overflow bar"].fillAmount, Is.Zero);

            save.fullness = (threshold + state.FullnessLimit) / 2d;
            status.Refresh(game.LegendPlayerName, VillageState.Restore(save, state.Rules));
            Assert.That(bars["Fullness bar"].fillAmount, Is.EqualTo(1f));
            Assert.That(bars["Fullness overflow bar"].fillAmount, Is.EqualTo(.5f).Within(.001f));
            Assert.That(bars["Fullness overflow bar"].transform.GetSiblingIndex(),
                Is.GreaterThan(bars["Fullness bar"].transform.GetSiblingIndex()));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ItemShortcutsEquipToolsAndUsePotionsOutsideChat()
        {
            var state = game.State;
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.HealthPotion, 2), Is.True);
            var axe = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.Axe);
            var potion = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.HealthPotion);
            var bar = UnityEngine.Object.FindFirstObjectByType<ItemShortcutBarView>();
            Assert.That(bar.Rect.anchorMin.y, Is.EqualTo(1f));
            float top = bar.Rect.position.y;
            var slots = bar.GetComponentsInChildren<ItemShortcutSlotView>();
            Assert.That(slots.Length, Is.EqualTo(10));
            var first = slots.Single(slot => slot.Index == 0);
            var last = slots.Single(slot => slot.Index == 9);
            var inventoryButton = GameObject.Find("Toggle inventory").GetComponent<Button>();
            inventoryButton.onClick.Invoke();
            var inventory = UnityEngine.Object.FindFirstObjectByType<InventoryWindowView>();
            yield return new WaitForSecondsRealtime(.35f);
            Canvas.ForceUpdateCanvases();
            Assert.That(bar.Rect.position.y, Is.EqualTo(top).Within(.1f));
            Assert.That(inventory.GetComponentsInChildren<EquipmentSlotPointer>(), Has.Length.EqualTo(11));
            Assert.That(inventory.GetComponentsInChildren<Button>(true).Any(button => button.name == "Minimize"), Is.False);
            Assert.That(inventory.GetComponentsInChildren<ItemShortcutSlotView>(true), Is.Empty);
            var journal = inventory.GetComponentInParent<JournalWindowView>();
            var paper = journal.transform.Find("Journal artwork").GetComponent<Image>();
            Assert.That(paper.sprite, Is.Not.Null);
            Assert.That(paper.type, Is.EqualTo(Image.Type.Sliced));
            var backdrops = inventory.GetComponentsInChildren<Image>(true).Where(image => image.name == "Bubble background").ToArray();
            Assert.That(backdrops, Has.Length.EqualTo(2));
            foreach (var backdrop in backdrops)
            {
                Assert.That(backdrop.sprite, Is.SameAs(paper.sprite));
                Assert.That(backdrop.type, Is.EqualTo(paper.type));
                Assert.That(backdrop.color, Is.EqualTo(paper.color));
            }
            var shiftRow = GameObject.Find("Shift shortcuts");
            Assert.That(shiftRow, Is.Not.Null);
            var shiftRect = (RectTransform)shiftRow.transform;
            Assert.That(inventory.Rect.position.y, Is.LessThan(shiftRect.TransformPoint(shiftRect.rect.min).y));
            var shifted = shiftRow.GetComponentsInChildren<ItemShortcutSlotView>();
            Assert.That(shifted.Select(slot => slot.Binding), Is.EquivalentTo(Enumerable.Range(10, 10)));
            var shiftFirst = shifted.Single(slot => slot.Binding == VillageState.ItemShortcutCount);
            Assert.That(shiftFirst.transform.position.y, Is.LessThan(first.transform.position.y));
            Assert.That(shiftFirst.transform.Find("Key").GetComponent<TMP_Text>().text, Is.EqualTo("1"));
            Assert.That(shiftFirst.GetComponent<Image>().sprite, Is.Not.SameAs(first.GetComponent<Image>().sprite));

            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Vector2 source = Center(inventory.GetComponentsInChildren<InventoryItemDrag>().Single(item => item.EntryId == axe.Id).transform);
                Vector2 destination = Center(first.transform);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = source, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = destination, buttons = 1 });
                yield return Until(() => game.Hud.IsHoldingItem, 1f);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = destination });
                yield return Until(() => state.ItemShortcutAt(0) == ItemIds.Axe, 1f);
                Assert.That(state.Inventory.Find(axe.Id), Is.SameAs(axe));

                game.Hud.BeginItemDrag(potion.Id, Center(last.transform));
                last.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Assert.That(state.ItemShortcutAt(9), Is.EqualTo(ItemIds.HealthPotion));
                Assert.That(state.Inventory.Find(potion.Id).Quantity, Is.EqualTo(2));
                Assert.That(game.Hud.IsHoldingItem, Is.False);

                Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
                game.Hud.BeginItemDrag(state.Inventory.Entries.Single(item => item.ItemId == ItemIds.Bread).Id, Center(first.transform));
                Assert.That(first.Binding, Is.Zero);
                shiftFirst.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Assert.That(state.ItemShortcutAt(VillageState.ItemShortcutCount), Is.EqualTo(ItemIds.Bread));
                Assert.That(state.ItemShortcutAt(0), Is.EqualTo(ItemIds.Axe));
                Assert.That(shiftRow.activeInHierarchy, Is.True);
                Assert.That(inventory.GetComponentsInChildren<EquipmentSlotPointer>(), Has.Length.EqualTo(11));
                var equipmentBubble = (RectTransform)inventory.transform.Find("Dock content/Body/Equipment bubble");
                var bagBubble = (RectTransform)inventory.transform.Find("Dock content/Inventory bubble");
                Assert.That(equipmentBubble.TransformPoint(equipmentBubble.rect.min).x,
                    Is.GreaterThan(bagBubble.TransformPoint(bagBubble.rect.max).x));
                Assert.That(bar.Rect.position.y, Is.EqualTo(top).Within(.1f));
                inventoryButton.onClick.Invoke();
                yield return Until(() => !inventory.gameObject.activeInHierarchy, 1f);
                yield return Until(() => Mathf.Abs(bar.Rect.position.y - top) < .1f, 1f);
                Assert.That(shiftRow.activeInHierarchy, Is.False);
                game.Hud.OpenWindow("inventory");
                Assert.That(equipmentBubble.gameObject.activeInHierarchy, Is.True);
                game.Hud.CloseWindow("inventory");
                yield return Until(() => !inventory.gameObject.activeInHierarchy, 1f);
                var shiftButton = GameObject.Find("Toggle Shift shortcuts").GetComponent<Button>();
                Assert.That(shiftButton.GetComponent<UiHoverHint>().Caption, Is.EqualTo("보조 단축키 고정"));
                Assert.That(shiftButton.transform.Find("BankLock icon").GetComponent<Image>().sprite, Is.Not.Null);
                shiftButton.onClick.Invoke();
                Assert.That(shiftButton.GetComponent<UiHoverHint>().Caption, Is.EqualTo("보조 단축키 고정 해제"));
                yield return Until(() => first.Binding == VillageState.ItemShortcutCount, 1f);
                Assert.That(shiftRow.activeInHierarchy, Is.False);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                yield return Until(() => first.Binding == 0, 1f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Until(() => first.Binding == VillageState.ItemShortcutCount, 1f);
                shiftButton.onClick.Invoke();
                yield return Until(() => first.Binding == 0, 1f);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit1));
                yield return Until(() => state.Equipment.TryGetValue(EquipmentSlot.MainHand, out var id) && id == ItemIds.Axe, 1f);
                first.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Assert.That(state.Equipment.ContainsKey(EquipmentSlot.MainHand), Is.False);
                first.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Assert.That(state.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Axe));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
                yield return Until(() => game.Hud.InventoryOpen, 1f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftCtrl));
                yield return null;
                game.Hud.ClickEquipment(EquipmentSlot.MainHand, Vector2.zero);
                Assert.That(state.Equipment.ContainsKey(EquipmentSlot.MainHand), Is.False);
                Assert.That(game.Hud.IsHoldingItem, Is.False);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.I));
                yield return Until(() => !game.Hud.InventoryOpen, 1f);

                game.ReceiveAnimalHit(game.Worker, 40);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
                yield return Until(() => game.Hud.IsChatTyping, 1f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit0));
                yield return null;
                Assert.That(state.Inventory.Count(ItemIds.HealthPotion), Is.EqualTo(2));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return Until(() => !game.Hud.IsChatTyping, 1f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit0));
                yield return Until(() => state.Inventory.Count(ItemIds.HealthPotion) == 1, 1f);
                Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 10));

                last.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Right });
                Assert.That(state.ItemShortcutAt(9), Is.Null);
                Assert.That(state.Inventory.Count(ItemIds.HealthPotion), Is.EqualTo(1));
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }

        }

        [UnityTest]
        public IEnumerator EquippedAxeLeavesTheAnimatedWalkAndFootContactsIntact()
        {
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            var axe = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Axe);
            Assert.That(game.State.TryEquip(axe.Id), Is.True);
            var actor = game.Worker.Actor;
            yield return Until(() => actor.HandTool != null, 1f);
            Assert.That(actor.HandTool.Definition.Grip, Is.EqualTo(ToolGrip.Axe));

            AssertWalkPose(game.Worker);
            Assert.That(actor.HandTool.gameObject.activeSelf, Is.True);
        }

        internal static void CheckPiggybackPose(HarvestWorker carrier)
        {
            var rig = carrier.Actor.Animator;
            var rider = carrier.Passenger.Actor.Animator;
            Vector3 Center(Animator actor) => (actor.GetBoneTransform(HumanBodyBones.LeftUpperArm).position +
                actor.GetBoneTransform(HumanBodyBones.RightUpperArm).position) * .5f;
            Vector3 Gap(HumanBodyBones bone) => rig.GetBoneTransform(bone).position - rider.GetBoneTransform(bone).position;
            var forward = carrier.transform.forward;
            var right = carrier.transform.right;
            var center = Center(rig);
            Assert.That(Vector3.Dot(Gap(HumanBodyBones.Hips), forward), Is.InRange(.135f, .32f));
            Assert.That(Vector3.Dot(center - Center(rider), forward), Is.InRange(.105f, .29f));
            Assert.That(Gap(HumanBodyBones.Head).magnitude, Is.GreaterThan(.19f));
            foreach (bool left in new[] { true, false })
            {
                var palm = rig.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                var thigh = rider.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var knee = rider.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var contact = Vector3.Lerp(thigh.position, knee.position, .53f);
                Assert.That(Vector3.Distance(palm.position, contact), Is.LessThan(.17f));
                Assert.That(palm.position.y, Is.LessThan(contact.y));
                var wrist = rider.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var upper = rider.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var elbow = rider.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var finger = rider.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                var forearm = wrist.position - elbow.position;
                Assert.That(Vector3.Angle(elbow.position - upper.position, forearm), Is.InRange(25f, 110f));
                Assert.That(Vector3.Dot(forearm, left ? right : -right), Is.GreaterThan(.045f));
                Assert.That(Vector3.Angle(wrist.position - elbow.position, finger.position - wrist.position), Is.LessThan(45f));
                Assert.That(wrist.position.y - center.y, Is.InRange(-.125f, .085f));
                Assert.That(Mathf.Abs(Vector3.Dot(wrist.position - center, right)), Is.LessThan(.105f));
                Assert.That(Vector3.Dot(wrist.position - center, forward), Is.InRange(.035f, .215f));
            }
        }

        private static readonly bool[] PassengerConditions = { false, true };

        [UnityTest]
        public IEnumerator CarryingAPassengerKeepsTheOriginalStrideAndFourContacts(
            [ValueSource(nameof(PassengerConditions))] bool collapsed)
        {
            var player = game.Worker;
            var passenger = game.FindInteraction(VillageRole.Farmer).GetComponent<HarvestWorker>();
            Assert.That(passenger.WarpTo(NearbyDestination(.55f, direct: true)), Is.True);
            if (collapsed)
                yield return new WaitForSecondsRealtime(passenger.BeginCollapse());
            var visual = passenger.Actor.VisualRoot;
            var original = new Pose(visual.localPosition, visual.localRotation);
            Assert.That(player.Lift(passenger), Is.True);
            yield return Until(() => player.CarryPhase >= 1f, 7f);
            Assert.That(passenger.Carrier, Is.SameAs(player));
            Assert.That(passenger.CarriedUnconscious, Is.EqualTo(collapsed));
            AssertWalkPose(player);
            yield return new WaitForSeconds(.25f);

            // Sample both actors after the Animator, proportions and contact solve.
            var frame = new WaitForEndOfFrame();
            yield return frame;
            CheckPiggybackPose(player);
            var rig = player.Actor.Animator;
            var carried = passenger.Actor.Animator;
            var carrierHip = rig.GetBoneTransform(HumanBodyBones.Hips);
            var riderHip = carried.GetBoneTransform(HumanBodyBones.Hips);
            var animation = player.GetComponent<WorkerAnimation>();
            var layers = (AnimationLayerMixerPlayable)typeof(WorkerAnimation)
                .GetField("upperBodyLayers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(animation);

            // The shoulder pad is relative to the collarbone origin in the
            // torso frame. Only the thigh pads should turn with their limb.
            var contacts = new[]
            {
                (rig.GetBoneTransform(HumanBodyBones.LeftShoulder), carried.GetBoneTransform(HumanBodyBones.LeftLowerArm)),
                (rig.GetBoneTransform(HumanBodyBones.RightShoulder), carried.GetBoneTransform(HumanBodyBones.RightLowerArm)),
                (carried.GetBoneTransform(HumanBodyBones.LeftUpperLeg), rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal)),
                (carried.GetBoneTransform(HumanBodyBones.RightUpperLeg), rig.GetBoneTransform(HumanBodyBones.RightMiddleProximal))
            };
            var bases = contacts.Select((pair, i) => i < 2 ? pair.Item1.parent : pair.Item1).ToArray();
            var locked = contacts.Select((pair, i) =>
                bases[i].InverseTransformVector(pair.Item2.position - pair.Item1.position)).ToArray();
            var clipBones = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Head,
                HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg }.Select(carried.GetBoneTransform).ToArray();
            var rotations = clipBones.Select(bone => bone.localRotation).ToArray();

            foreach (var motion in new[] { WorkerMotion.Walk, WorkerMotion.Run })
            {
                player.CommandMove(NearbyDestination(8f, direct: true), walk: motion == WorkerMotion.Walk);
                yield return Until(() => animation.CurrentAction == (int)motion, 2f);
                yield return new WaitForSeconds(.2f);
                yield return frame;
                var initial = player.transform.InverseTransformPoint(riderHip.position);
                float travel = 0f, min = float.PositiveInfinity, max = float.NegativeInfinity;
                for (float end = Time.time + 1.15f; Time.time < end; )
                {
                    yield return frame;
                    Assert.That(animation.CurrentAction, Is.EqualTo((int)motion));
                    for (int i = 1; i < layers.GetInputCount(); i++)
                        Assert.That(layers.GetInputWeight(i), Is.Zero, $"Layer {i} overrides {motion}");
                    for (int i = 0; i < contacts.Length; i++)
                    {
                        var (support, contact) = contacts[i];
                        var expected = support.position + bases[i].TransformVector(locked[i]);
                        Assert.That(Vector3.Distance(expected, contact.position), Is.LessThan(.025f),
                            $"{contact.name} slipped on {support.name} during {motion}");
                    }
                    for (int i = 0; i < clipBones.Length; i++)
                        Assert.That(Quaternion.Angle(rotations[i], clipBones[i].localRotation), Is.LessThan(.1f),
                            $"{clipBones[i].name} moved independently of the passenger clip during {motion}");
                    var seat = player.transform.InverseTransformPoint(riderHip.position);
                    Assert.That(Vector3.Dot(carrierHip.position - riderHip.position, player.transform.forward),
                        Is.InRange(.13f, .32f));
                    float gap = riderHip.position.y - carrierHip.position.y;
                    min = Mathf.Min(min, gap);
                    max = Mathf.Max(max, gap);
                    travel = Mathf.Max(travel, Vector3.Distance(initial, seat));
                }
                Assert.That(travel, Is.GreaterThan(.005f), "The passenger should ride the stride.");
                Assert.That(max - min, Is.LessThan(.09f), "The seat must stay on the carrier.");
            }
            player.LeavePiggyback();
            yield return Until(() => !passenger.RidingPerson, 7f);
            Assert.That(Vector3.Distance(visual.localPosition, original.position), Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(visual.localRotation, original.rotation), Is.LessThan(.1f));
        }

        private static void AssertWalkPose(HarvestWorker worker)
        {
            var actor = worker.Actor;
            var animation = worker.GetComponent<WorkerAnimation>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var graph = (PlayableGraph)typeof(WorkerAnimation).GetField("graph", flags).GetValue(animation);
            var lateUpdate = typeof(WorkerAnimation).GetMethod("LateUpdate", flags);
            var align = typeof(HarvestWorker).GetMethod("LateUpdate", flags);
            var joints = new List<HumanBodyBones> { HumanBodyBones.Hips, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
                HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head };
            if (worker.Passenger == null)
                joints.Add(HumanBodyBones.RightHand);
            var bones = joints.Select(actor.Animator.GetBoneTransform).ToArray();
            var pose = new Pose[bones.Length];
            // Use the default proportions and cover both support legs and the loop boundary.
            for (int frame = 0; frame <= 32; frame++)
            {
                float phase = frame / 32f;
                animation.RestoreWalkCycle(phase, 1f);
                graph.Evaluate(0f);
                for (int i = 0; i < bones.Length; i++)
                    pose[i] = new Pose(bones[i].position, bones[i].rotation);

                lateUpdate.Invoke(animation, null);
                if (worker.Passenger != null)
                    align.Invoke(worker.Passenger, null);
                actor.Deformation.Advance(0f);
                for (int i = 0; i < bones.Length; i++)
                {
                    string sample = $"{joints[i]} at {phase:P0}";
                    var settled = pose[i].position - Vector3.up * worker.Village.BootSinkAt(worker.StandingPosition);
                    Assert.That(Vector3.Distance(bones[i].position, settled), Is.LessThan(.0001f), sample);
                    Assert.That(Quaternion.Angle(bones[i].rotation, pose[i].rotation), Is.LessThan(.1f), sample);
                }
            }
            animation.SetAction((int)WorkerMotion.Idle);
        }

        [UnityTest]
        public IEnumerator GatheringFreesTheHandsAndRestoresTheEquippedHoeOnCancel()
        {
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Hoe, 1), Is.True);
            var item = game.State.Inventory.Entries.Single(e => e.ItemId == ItemIds.Hoe);
            Assert.That(game.State.TryEquip(item.Id), Is.True);
            var worker = game.Worker;
            yield return Until(() => worker.Actor.HandTool != null, 1f);
            var hoe = worker.Actor.HandTool;
            Assert.That(hoe.Definition.Grip, Is.EqualTo(ToolGrip.Hoe));
            Assert.That(hoe.gameObject.activeSelf, Is.True);
            var crop = PotatoCrops.First(c => c.CanInteract);
            Assert.That(NavMesh.SamplePosition(crop.transform.position, out var at, 1f, NavMesh.AllAreas), Is.True);
            Assert.That(worker.WarpTo(at.position), Is.True);
            worker.CommandHarvest(crop);
            yield return Until(() => worker.ActiveCrop == crop && !hoe.gameObject.activeSelf, 4f);
            Assert.That(game.State.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Hoe));
            worker.Cancel();
            yield return Until(() => hoe.gameObject.activeSelf, 1f);
            Assert.That(worker.Actor.HandTool, Is.SameAs(hoe));
        }

        [UnityTest]
        public IEnumerator TreeReactsToBareHandedAndAxeImpacts()
        {
            var tree = game.Crops.OfType<LoggingTree>().First();
            Vector3 foot = game.SurfacePosition(tree.transform.position.x, tree.transform.position.z);
            var blocker = tree.GetComponentInChildren<VillageNavigationBlocker>();
            Assert.That(blocker.GetComponent<NavMeshObstacle>().carving, Is.True);
            yield return Until(() => !NavMesh.SamplePosition(foot, out _, .18f, NavMesh.AllAreas), 1.5f);
            Vector3 approach = tree.transform.position + Vector3.right * 1.75f;
            Assert.That(NavMesh.SamplePosition(approach, out var at, .4f, NavMesh.AllAreas), Is.True);
            game.Worker.WarpTo(at.position);
            var visual = tree.transform.Find("Visual");
            Quaternion rest = visual.localRotation;
            Vector3 scale = visual.localScale;
            Assert.That(tree.InteractionVerbFor(game.Worker), Is.EqualTo("공격하기"));
            tree.RequestInteraction(game.Worker);
            yield return Until(() => Quaternion.Angle(visual.localRotation, rest) > .2f, 3f);
            Assert.That(visual.localScale, Is.EqualTo(scale));
            yield return Until(() => Quaternion.Angle(visual.localRotation, rest) < .01f, .5f);

            Assert.That(game.State.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(game.State.TryEquip(game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Axe).Id), Is.True);
            game.State.LearnSkill(SkillId.Woodcutting, 30);
            tree.RequestInteraction(game.Worker);
            yield return Until(() => game.Worker.ActiveCrop == tree, 3f);
            Assert.That(Quaternion.Angle(visual.localRotation, rest), Is.LessThan(.01f));
            Assert.That(game.Worker.DisplayedWorkSteps.Value.Next, Is.EqualTo(.35f).Within(.001f));
            float swingTime = tree.Definition.WorkAnimation.Loop.length;
            yield return Until(() => Quaternion.Angle(visual.localRotation, rest) > .2f, swingTime + 1f);
            Assert.That(game.Worker.ActiveCrop, Is.SameAs(tree));
            yield return new WaitForEndOfFrame();
            AssertAxeClip(tree.Definition.WorkAnimation.Loop, tree.Definition.WorkAnimation.LoopImpact);
            Assert.That(game.Worker.DisplayedWorkSteps.Value.Confirmed, Is.EqualTo(.35f).Within(.001f));
            Assert.That(tree.WorkCostFor(game.Worker).Stamina,
                Is.EqualTo(tree.StaminaCostFor(game.State) * .65d).Within(.001d));
            Assert.That(tree.Felled, Is.False);
            Assert.That(visual.localScale, Is.EqualTo(scale));
            yield return Until(() => tree.Felled, swingTime * 3f + 1f);
            Assert.That(blocker.gameObject.activeInHierarchy, Is.False);
            yield return Until(() => NavMesh.SamplePosition(foot, out _, .18f, NavMesh.AllAreas), 1.5f);
            var parts = WorldInteractable.Active.OfType<TimberPiece>().Where(piece => piece.TargetId == tree.PersistentId).ToArray();
            Assert.That(parts.Select(piece => piece.Part), Is.EquivalentTo(new[] { TimberPart.Stump, TimberPart.Trunk }));
            var trunk = parts.Single(piece => piece.Part == TimberPart.Trunk);
            Assert.That(trunk.CanInteract, Is.False);
            Assert.That(UnityEngine.Object.FindFirstObjectByType<TimberFall>(), Is.Not.Null);
            yield return Until(() => trunk.CanInteract, 13f);
            Assert.That(Vector3.Angle(Vector3.up, trunk.transform.up), Is.GreaterThan(20f));
            Assert.That(trunk.GetComponentInChildren<MeshFilter>().sharedMesh.subMeshCount, Is.GreaterThan(2));
            AssertNoWind(trunk);

            var stump = parts.Single(piece => piece.Part == TimberPart.Stump);
            var seat = stump.Seat;
            Vector3 besideStump = seat.Position + Vector3.right * .85f;
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(besideStump.x, besideStump.z), out var seatApproach, .35f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(seatApproach.position), Is.True);
            Assert.That(game.Worker.ToggleSit(seat), Is.True);
            yield return new WaitForSeconds(1f);
            Assert.That(game.Worker.transform.position.y, Is.LessThan(seat.Position.y - .35f));
            Assert.That(game.Worker.OccupiesSeat(seat.Position), Is.True);
            Vector3 seatFoothold = game.Worker.transform.position;
            game.Worker.ToggleSit();
            yield return Until(() => game.Worker.OccupiedSeat == null, 2f);
            Assert.That(Vector3.Distance(game.Worker.transform.position, seatFoothold), Is.LessThan(.02f));

            Vector3 besideTrunk = trunk.transform.position + trunk.transform.right * .85f;
            Assert.That(NavMesh.SamplePosition(besideTrunk, out var splitAt, .8f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(splitAt.position), Is.True);
            game.State.SpendWorkStamina(game.State.Stamina - .5d);
            Assert.That(trunk.SplitObstacle(game.Worker), Does.Contain("스태미나"));
            trunk.RequestInteraction(game.Worker);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
            game.State.RecoverStamina(60f, sitting: false);
            game.UseSkill(SkillId.Woodcutting);
            yield return Until(() => game.Worker.CurrentTimberSwing == TimberSwing.Split, 2f);
            Assert.That(trunk.StrikeImpact, Is.EqualTo(game.Settings.Timber.SplitImpact));
            float splitTime = game.Settings.Timber.Split.length;
            yield return Until(() => game.Worker.DisplayedWorkSteps is { Confirmed: > 0f }, splitTime + 1f);
            Assert.That(trunk.CanInteract, Is.True);
            Assert.That(game.Worker.DisplayedWorkSteps.Value.Confirmed, Is.EqualTo(.4f).Within(.001f));
            yield return new WaitForEndOfFrame();
            AssertAxeClip(game.Settings.Timber.Split, game.Settings.Timber.SplitImpact);
            game.State.SpendWorkStamina(game.State.Stamina);
            yield return Until(() => trunk == null, splitTime * 3f + 1f);
            Assert.That(GameObject.Find("TimberAxeImpact(Clone)"), Is.Not.Null);
            var splitPieces = WorldInteractable.Active.OfType<TimberPiece>().Where(piece => piece.TargetId == tree.PersistentId).ToArray();
            Assert.That(splitPieces.Select(piece => piece.Part), Is.EquivalentTo(new[] { TimberPart.Stump, TimberPart.Lower, TimberPart.Upper }));
            foreach (var piece in splitPieces)
            {
                Assert.That(piece.GetComponentInChildren<MeshFilter>().sharedMesh.subMeshCount, Is.EqualTo(2));
                AssertNoWind(piece);
            }

            void AssertAxeClip(AnimationClip expected, float impact)
            {
                var actor = game.Worker.Actor;
                var held = actor.HandTool;
                Assert.That(held, Is.Not.Null);
                Assert.That(held.gameObject.activeInHierarchy, Is.True);
                Assert.That(held.Definition.Grip, Is.EqualTo(ToolGrip.Axe));
                Assert.That(held.transform.parent.name, Is.EqualTo("Weapon_Target_Hand_R"));
                Assert.That(Vector3.Distance(held.transform.localPosition, held.Definition.GripPosition(true)),
                    Is.LessThan(.0001f), "Equipment must not move off the animated socket");
                var animation = game.Worker.GetComponent<WorkerAnimation>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var clips = (AnimationClipPlayable[])typeof(WorkerAnimation).GetField("clips", flags).GetValue(animation);
                var work = clips[(int)WorkerMotion.Work];
                Assert.That(work.GetAnimationClip(), Is.SameAs(expected));
                Assert.That(work.GetTime() / expected.length, Is.InRange(impact - .01d, impact + .18d));
                // Compare graph output before and after equipment and post-animation updates.
                var graph = (PlayableGraph)typeof(WorkerAnimation).GetField("graph", flags).GetValue(animation);
                graph.Evaluate(0);
                var bones = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.LeftHand,
                    HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot }
                    .Select(actor.Animator.GetBoneTransform).ToArray();
                var rotations = bones.Select(b => b.localRotation).ToArray();
                typeof(WorkerAnimation).GetMethod("LateUpdate", flags).Invoke(animation, null);
                actor.Deformation.Advance(0);
                for (int i = 0; i < bones.Length; i++)
                    Assert.That(Quaternion.Angle(rotations[i], bones[i].localRotation), Is.LessThan(.1f), bones[i].name);
            }

            static void AssertNoWind(TimberPiece piece)
            {
                var properties = new MaterialPropertyBlock();
                piece.GetComponentInChildren<MeshRenderer>().GetPropertyBlock(properties);
                Assert.That(properties.HasFloat("_Big_Wind_Amount"), Is.True);
                Assert.That(properties.GetFloat("_Big_Wind_Amount"), Is.Zero);
                Assert.That(properties.HasFloat("_Small_Wind_Amount"), Is.True);
                Assert.That(properties.GetFloat("_Small_Wind_Amount"), Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator TreeFallAcceleratesThenReleasesTheTrunkOntoFlatGround()
        {
            var source = game.Crops.OfType<LoggingTree>().First();
            var layout = source.Site();
            var bark = source.CutGeometry(game.Settings.Timber.CutSurface).Slice(layout.Section(TimberPart.Trunk), barkOnly: true);
            var platform = new GameObject("Tree fall test platform");
            platform.transform.position = new Vector3(-120f, 12f, -120f);
            var ground = platform.AddComponent<BoxCollider>();
            ground.size = new Vector3(24f, .5f, 24f);
            ground.center = Vector3.down * .25f;
            try
            {
                var site = new TimberSite("test tree", TimberLocation.Planar(platform.transform.position), ItemIds.Axe,
                    1, layout.Reach, 1f, platform.transform.position.y, layout.CutHeight, layout.TopHeight, layout.BarkRadius,
                    layout.Products);
                TimberPose resting = default;
                int landings = 0;
                Vector3 contact = default;
                var fall = TimberFall.Begin(site, 0f, bark, platform.transform, pose => resting = pose, (impact, point) =>
                {
                    Assert.That(impact.IsValid, Is.True);
                    Assert.That(resting.IsValid, Is.False);
                    landings++;
                    contact = point;
                });
                var body = fall.GetComponent<Rigidbody>();
                yield return Until(() => Tilt() >= 8f, 2f);
                float earlySpeed = body.angularVelocity.magnitude;
                yield return Until(() => Tilt() >= 55f, 3f);
                Assert.That(body.angularVelocity.magnitude, Is.GreaterThan(earlySpeed * 1.5f));
                yield return Until(() => fall.GetComponent<HingeJoint>() == null, 2f);
                TimberPoint releasedAt = TimberLocation.Planar(body.position);
                yield return Until(() => resting.IsValid, 10f);

                Assert.That(Mathf.Abs((TimberLocation.Rotation(resting) * Vector3.up).y), Is.LessThan(.15f));
                Assert.That(resting.height - platform.transform.position.y, Is.InRange(0f, .35f));
                Assert.That(resting.point.DistanceSquared(releasedAt), Is.GreaterThan(.0025f));
                Assert.That(landings, Is.EqualTo(1));
                Assert.That(contact.y, Is.EqualTo(platform.transform.position.y).Within(.08f));

                Vector3 direction = Vector3.ProjectOnPlane(TimberLocation.Rotation(resting) * Vector3.up, Vector3.up).normalized;
                var lower = site.Section(TimberPart.Lower);
                var upper = site.Section(TimberPart.Upper);
                var center = site.Section(TimberPart.Trunk).Center;
                var baseOfLower = resting.ShiftAlongTrunk(lower.Center - center);
                var baseOfUpper = resting.ShiftAlongTrunk(upper.Center - center);
                TimberPose lowerEnd = default, upperEnd = default;
                Push(lower, baseOfLower, -1, pose => lowerEnd = pose);
                Push(upper, baseOfUpper, 1, pose => upperEnd = pose);
                yield return Until(() => lowerEnd.IsValid && upperEnd.IsValid, 4f);
                Vector3 initialGap = TimberLocation.Position(baseOfUpper) - TimberLocation.Position(baseOfLower);
                Vector3 finalGap = TimberLocation.Position(upperEnd) - TimberLocation.Position(lowerEnd);
                Assert.That(Vector3.Dot(finalGap - initialGap, direction), Is.GreaterThan(.06f));

                float Tilt() => Vector3.Angle(Vector3.up, body.rotation * Vector3.up);
                void Push(TimberSection section, TimberPose start, int side, Action<TimberPose> settled)
                {
                    var slice = site.TrimCutFaces(section);
                    var collider = source.CutGeometry(game.Settings.Timber.CutSurface).Slice(slice, barkOnly: true);
                    TimberFall.Separate(site, section, start, 0f, collider, slice.Center - section.Center, side, platform.transform, settled);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(platform);
            }
        }

        [UnityTest]
        public IEnumerator CrownProductsUseTheSameCollisionAsTheLandingEffectAgainstAnotherTree()
        {
            var source = game.Crops.OfType<LoggingTree>().First();
            var layout = source.Site();
            var platform = new GameObject("Timber collision test platform");
            platform.transform.position = new Vector3(-120f, 12f, -120f);
            var ground = platform.AddComponent<BoxCollider>();
            ground.size = new Vector3(24f, .5f, 24f);
            ground.center = Vector3.down * .25f;
            var standingTree = new GameObject("Standing tree collision");
            standingTree.transform.SetParent(platform.transform, false);
            standingTree.transform.localPosition = new Vector3(.3f, 0f, 3.1f);
            var blocker = standingTree.AddComponent<BoxCollider>();
            blocker.size = source.StandingCollision.size;
            blocker.center = source.StandingCollision.center;

            try
            {
                var site = new TimberSite("test tree", TimberLocation.Planar(platform.transform.position), ItemIds.Axe,
                    1, layout.Reach, 1f, platform.transform.position.y, layout.CutHeight, layout.TopHeight, layout.BarkRadius, layout.Products);
                var work = new TimberWork(new[] { site }, () => 0f);
                var lumberjack = new VillageState();
                lumberjack.Inventory.TryAdd(ItemIds.Axe, 1);
                lumberjack.TryEquip(lumberjack.Inventory.Entries.Single().Id);
                var order = new TimberOrder { action = TimberAction.Fell, target = site.Id };
                for (int hit = 1; hit <= 20; hit++)
                    Assert.That(work.Perform(order, lumberjack, "test", site.Point.Offset(180f, 1f), 0f, 1,
                        _ => false, _ => true, _ => throw new InvalidOperationException("Yield before settling"), out _),
                        Is.EqualTo(hit < 20 ? TimberResult.InProgress : TimberResult.Succeeded));

                var bark = source.CutGeometry(game.Settings.Timber.CutSurface).Slice(site.Section(TimberPart.Trunk), barkOnly: true);
                TimberPose impact = default;
                List<TimberYield> products = null;
                var fall = TimberFall.Begin(site, 0f, bark, platform.transform, pose => work.SettlePiece(site.Id, TimberPart.Trunk, pose), (pose, _) =>
                {
                    impact = pose;
                    Assert.That(work.RecordTrunkLanding(site.Id, pose), Is.True);
                    work.ReleaseCrownProducts((_, _, items) => { products = items; return true; });
                });
                yield return Until(() => Vector3.Angle(Vector3.up, fall.transform.up) >= 8f, 2f);
                Assert.That(products, Is.Null);
                yield return Until(() => products != null, 13f);
                var crown = impact.ShiftAlongTrunk(site.Section(TimberPart.Trunk).Length * .25f);
                Assert.That(products.Single().point.DistanceSquared(crown.point), Is.LessThan(.0001f));
                Assert.That(products[0].crownHeight, Is.EqualTo(crown.height).Within(.001f));
                Assert.That(Vector3.Distance(TimberLocation.Position(crown), platform.transform.position + Vector3.forward * 4.7f), Is.GreaterThan(1f));
            }
            finally
            {
                UnityEngine.Object.Destroy(platform);
            }
        }

        [UnityTest]
        public IEnumerator WalkToNpcAndPauseTimeDuringKeywordConversation()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            game.Worker.CommandInteract(farmer);
            yield return Until(() => game.Hud.IsDialogueOpen, 8f);
            float minute = game.State.Minute;
            yield return new WaitForSeconds(0.15f);
            Assert.That(game.State.Minute, Is.EqualTo(minute));
            Assert.That(game.State.IntroAccepted, Is.True);
            Assert.That(game.Perform(game.State.TryAcceptJob), Is.True);
            game.Hud.CloseDialogue();
            yield return new WaitForSeconds(0.15f);
            Assert.That(game.State.Minute, Is.GreaterThan(minute));
        }

        [UnityTest]
        public IEnumerator MiraOffersTheFirstJobRewardOnlyAfterDeliveryAndBeforeClaiming()
        {
            const string rewardTopic = "첫 일자리 보상은요?";
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var state = game.State;
            var quests = game.Settings.GetQuests(farmer.Definition);
            var offer = quests.Introduction.DialogueOffers.Single(entry => entry.Topic.keyword == rewardTopic);
            Assert.That(offer.Recipient, Is.SameAs(farmer.Definition));
            Assert.That(farmer.Definition.Dialogue.Topics.Select(topic => topic.keyword), Does.Not.Contain(rewardTopic));
            var actions = new List<WorldContextAction>();
            bool ContextOffersReward()
            {
                actions.Clear();
                farmer.AddContextActions(game, actions);
                return actions.Any(action => action.Label == rewardTopic);
            }

            Assert.That(ContextOffersReward(), Is.False);
            game.OpenConversation(farmer);
            yield return null;
            var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            bool DialogueOffersReward() => dialogue.GetComponentsInChildren<Button>()
                .Any(button => button.GetComponentInChildren<TMP_Text>()?.text == rewardTopic);
            Assert.That(DialogueOffersReward(), Is.False);
            Assert.That(game.Perform(state.TryAcceptJob), Is.True);
            Assert.That(DialogueOffersReward(), Is.False);
            Assert.That(ContextOffersReward(), Is.False);

            Assert.That(state.Inventory.TryAdd(state.Rules.JobItemId, state.JobRequirement), Is.True);
            Assert.That(game.Perform(state.TryDeliverJob), Is.True);
            Assert.That(DialogueOffersReward(), Is.True);
            Assert.That(ContextOffersReward(), Is.True);
            Assert.That(game.FindDialogueTopic(farmer, DialogueAction.IntroQuest), Is.SameAs(offer.Topic));
            FindButton(dialogue, rewardTopic).onClick.Invoke();
            FindButton(dialogue, "보상을 받는다").onClick.Invoke();
            Assert.That(state.IntroClaimed, Is.True);

            game.OpenConversation(farmer, DialogueAction.IntroQuest);
            Assert.That(DialogueOffersReward(), Is.False);
            Assert.That(ContextOffersReward(), Is.False);
            var body = dialogue.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Dialogue");
            Assert.That(body.text, Is.EqualTo(farmer.Definition.Dialogue.TextFor(DialogueAction.Greeting)));
        }

        [UnityTest]
        public IEnumerator DialogueTopicsWithTheSameActionKeepTheirOwnAuthoredResponses()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var quests = game.Settings.GetQuests(farmer.Definition);
            var first = quests.Introduction.DialogueOffers.Single().Topic;
            var second = quests.Expansion.DialogueOffers.Single().Topic;
            var firstAction = first.action;
            var secondAction = second.action;
            var state = game.State;
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.Inventory.TryAdd(state.Rules.JobItemId, state.JobRequirement), Is.True);
            Assert.That(state.TryDeliverJob(), Is.True);

            try
            {
                first.action = second.action = DialogueAction.PlainText;
                game.OpenConversation(farmer);
                yield return null;
                var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
                var body = dialogue.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Dialogue");
                FindButton(dialogue, second.keyword).onClick.Invoke();
                Assert.That(body.text, Is.EqualTo(second.text));
                game.OpenConversation(farmer);
                FindButton(dialogue, first.keyword).onClick.Invoke();
                Assert.That(body.text, Is.EqualTo(first.text));
            }
            finally
            {
                first.action = firstAction;
                second.action = secondAction;
            }
        }

        [UnityTest]
        public IEnumerator InsufficientStaminaRejectsTheHarvestBeforeSpendingACharge()
        {
            var crop = PotatoCrops.First();
            Vector3 point = crop.transform.position + Vector3.right * .9f;
            Assert.That(NavMesh.SamplePosition(point, out var stand, .5f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(stand.position), Is.True);
            int day = game.State.Day;
            int slots = crop.Remaining;
            int drops = game.GroundItemCount;
            game.State.SpendWorkStamina(game.State.Stamina - 1d);
            game.Worker.CommandHarvest(crop);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
            Assert.That(crop.IsBeingHarvested, Is.False);
            Assert.That(game.State.Stamina, Is.EqualTo(1d).Within(.00001));
            Assert.That(game.State.Day, Is.EqualTo(day));
            Assert.That(game.IsWorldTransitioning, Is.False);
            Assert.That(crop.Remaining, Is.EqualTo(slots));
            Assert.That(game.GroundItemCount, Is.EqualTo(drops));
            Assert.That(game.Worker.ToggleSit(), Is.True);
            yield return Until(() => game.State.Stamina > 1d, 2f);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Sitting));
        }

        [UnityTest]
        public IEnumerator LuckyChainUsesRealReservedPlantsAndSettlesAtTheFinalWorkPose()
        {
            var first = PotatoCrops[0];
            var nearby = PotatoCrops.Skip(1)
                .OrderBy(crop => Vector3.Distance(first.transform.position, crop.transform.position)).ToArray();
            var occupied = nearby[0];
            var next = nearby[1];
            var worker = game.Worker;
            var other = game.FindInteraction(VillageRole.Farmer).GetComponent<HarvestWorker>();
            var definition = first.Definition;
            string original = JsonUtility.ToJson(definition);
            var oldSkill = game.State.Rules.Skill(SkillId.Harvesting);
            try
            {
                JsonUtility.FromJsonOverwrite(@"{""successChance"":1,""itemsPerHarvest"":2,""staminaCost"":1,""durabilityCost"":1}", definition);
                game.State.Rules.SetSkill(new SkillProgression(SkillId.Harvesting, "수확", new[]
                {
                    new SkillRankEffect(1, 1, SkillEffect.LuckyChainChanceBasisPoints, 10000),
                    new SkillRankEffect(1, 1, SkillEffect.LuckyChainExtraActions, 7)
                }));
                game.State.LearnSkill(SkillId.Harvesting, 1);
                game.State.Rules.LuckyChainRadius = 5f;
                foreach (var crop in PotatoCrops)
                    crop.RestoreRemaining(crop == first || crop == next || crop == occupied ? 2 : 0);
                Assert.That(occupied.TryBegin(other), Is.True);
                Assert.That(game.State.Inventory.TryAdd(ItemIds.Hoe, 1, new EquipmentCondition(3, 17)), Is.True);
                Assert.That(game.State.TryEquip(game.State.Inventory.Entries.Single(e => e.ItemId == ItemIds.Hoe).Id), Is.True);
                Assert.That(NavMesh.SamplePosition(first.transform.position + Vector3.right * .8f, out var stand, .7f, NavMesh.AllAreas), Is.True);
                Assert.That(worker.WarpTo(stand.position), Is.True);
                int before = game.State.Inventory.Count(ItemIds.Potato);
                int harvests = game.State.LifetimeHarvests;
                double stamina = game.State.Stamina;
                int ground = game.GroundItemCount;
                worker.CommandHarvest(first);
                yield return Until(() => worker.IsLuckyHarvesting, 8f);
                stamina = game.State.Stamina;
                Assert.That(first.Remaining, Is.EqualTo(1));
                Assert.That(game.State.EquippedCondition(EquipmentSlot.MainHand).durability, Is.EqualTo(3));
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(before));
                float deadline = Time.realtimeSinceStartup + 5f;
                bool successPose = false;
                while (worker.IsLuckyHarvesting && Time.realtimeSinceStartup < deadline)
                {
                    Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(before));
                    Assert.That(game.State.Stamina, Is.EqualTo(stamina).Within(.00001));
                    Assert.That(game.State.EquippedCondition(EquipmentSlot.MainHand).durability, Is.EqualTo(3));
                    successPose |= worker.GetComponent<WorkerAnimation>().Gesture == WorkerGesture.GatherSuccess;
                    yield return null;
                }
                Assert.That(worker.IsLuckyHarvesting, Is.False);
                Assert.That(successPose, Is.True);
                Assert.That(first.Remaining, Is.Zero);
                Assert.That(occupied.Remaining, Is.EqualTo(2));
                Assert.That(occupied.IsBeingHarvested, Is.True);
                Assert.That(next.Remaining, Is.EqualTo(1));
                Assert.That(worker.LuckyStepSerial, Is.GreaterThanOrEqualTo(2));
                Assert.That(Vector3.Distance(worker.StandingPosition, next.transform.position), Is.LessThan(next.InteractionDistance + .35f));
                Assert.That(game.State.Stamina, Is.EqualTo(stamina - 9d).Within(.00001));
                Assert.That(game.State.EquippedCondition(EquipmentSlot.MainHand).durability, Is.Zero);
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(before + 6));
                Assert.That(game.State.LifetimeHarvests, Is.EqualTo(harvests + 3));
                Assert.That(game.GroundItemCount, Is.EqualTo(ground));
            }
            finally
            {
                occupied.Cancel(other);
                worker.Cancel();
                game.State.Rules.SetSkill(oldSkill);
                JsonUtility.FromJsonOverwrite(original, definition);
            }
        }

        [UnityTest]
        public IEnumerator FailedVillageHarvestKeepsTheCropAvailable()
        {
            var crop = PotatoCrops[0];
            var definition = crop.Definition;
            string original = JsonUtility.ToJson(definition);
            try
            {
                int charges = crop.Remaining;
                int drops = game.GroundItemCount;
                JsonUtility.FromJsonOverwrite("{\"successChance\":0}", definition);
                Assert.That(crop.TryBegin(game.Worker), Is.True);
                Assert.That(crop.Advance(game.Worker, definition.HarvestSeconds), Is.True);
                Assert.That(crop.Remaining, Is.EqualTo(charges));
                Assert.That(game.GroundItemCount, Is.EqualTo(drops));
                Assert.That(game.Worker.GetComponent<WorkerAnimation>().Gesture, Is.EqualTo(WorkerGesture.GatherFailure));

                JsonUtility.FromJsonOverwrite("{\"successChance\":1}", definition);
                Assert.That(crop.TryBegin(game.Worker), Is.True);
                Assert.That(crop.Advance(game.Worker, definition.HarvestSeconds), Is.True);
                Assert.That(crop.Remaining, Is.EqualTo(charges - 1));
                Assert.That(game.GroundItemCount, Is.GreaterThan(drops));
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(original, definition);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PracticeRankHarvestLandsAndCollectsOneItemPerSecond()
        {
            var worker = game.Worker;
            var crop = PotatoCrops[0];
            Vector3 start = crop.transform.position;
            Assert.That(NavMesh.SamplePosition(start, out var standing, 1.4f, NavMesh.AllAreas), Is.True);
            Assert.That(worker.WarpTo(standing.position), Is.True);
            Assert.That(game.State.LearnSkill(SkillId.HarvestAcquisition), Is.True);
            var definition = crop.Definition;
            string original = JsonUtility.ToJson(definition);
            int drops = game.GroundItemCount;
            try
            {
                JsonUtility.FromJsonOverwrite("{\"successChance\":1,\"itemsPerHarvest\":3," +
                    "\"scatterRadius\":{\"x\":0.1,\"y\":0.15}}", definition);
                Assert.That(crop.TryBegin(worker), Is.True);
                Assert.That(crop.Advance(worker, definition.HarvestSeconds), Is.True);
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.Zero);
                Assert.That(game.GroundItemCount, Is.GreaterThan(drops));
                Assert.That(game.CaptureSave().pendingHarvests, Is.Empty);
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(original, definition);
            }

            yield return Until(() => game.State.Inventory.Count(ItemIds.Potato) == 1, 3f);
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(1));
            Assert.That(game.GroundItemCount, Is.GreaterThan(drops));
            yield return Until(() => game.State.Inventory.Count(ItemIds.Potato) == 3, 4f);
            Assert.That(game.GroundItemCount, Is.EqualTo(drops));
        }

        [UnityTest]
        public IEnumerator MaxRankHarvestAcquisitionDeliversThroughThePlayerHarvestAction()
        {
            var crop = PotatoCrops[0];
            var definition = crop.Definition;
            string original = JsonUtility.ToJson(definition);
            try
            {
                JsonUtility.FromJsonOverwrite("{\"successChance\":1,\"itemsPerHarvest\":8}", definition);
                int charges = crop.Remaining;
                int drops = game.GroundItemCount;
                int trails = UnityEngine.Object.FindObjectsByType<LootFlightTrail>(FindObjectsSortMode.None).Length;
                int potatoes = game.State.Inventory.Count(ItemIds.Potato);
                Assert.That(game.State.LearnSkill(SkillId.HarvestAcquisition, SkillProgression.MaxRank), Is.True);
                Assert.That(crop.TryBegin(game.Worker), Is.True);
                Assert.That(crop.Advance(game.Worker, definition.HarvestSeconds), Is.True);
                Assert.That(crop.Remaining, Is.EqualTo(charges - 1));
                Assert.That(game.GroundItemCount, Is.EqualTo(drops));
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(potatoes + definition.ItemsPerHarvest));
                Assert.That(UnityEngine.Object.FindObjectsByType<LootFlightTrail>(FindObjectsSortMode.None).Length, Is.EqualTo(trails + 4));
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(original, definition);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HarvestPickUpDeliverClaimQuestAndRebirth()
        {
            Assert.That(game.Perform(game.State.TryAcceptJob), Is.True);
            for (int i = 0; i < PotatoCrops.Count && game.State.Inventory.Count(ItemIds.Potato) < game.State.JobRequirement; i++)
            {
                var crop = PotatoCrops[i];
                int charges = crop.Remaining;
                game.Worker.CommandHarvest(crop);
                yield return Until(() => game.Worker.ActiveCrop == crop, 12f);
                yield return Until(() => game.Worker.ActiveCrop == null, crop.Definition.HarvestSeconds + 1f);
                if (crop.Remaining == charges)
                    continue;
                var item = UnityEngine.Object.FindFirstObjectByType<GroundPickup>();
                Assert.That(item, Is.Not.Null);
                Assert.That(game.Worker.GetComponent<WorkerAnimation>().Gesture, Is.EqualTo(WorkerGesture.GatherSuccess));
                int before = game.State.Inventory.Count(ItemIds.Potato);
                game.Worker.CommandPickup(item);
                yield return Until(() => game.State.Inventory.Count(ItemIds.Potato) > before, 8f);
            }

            game.Worker.CommandInteract(game.FindInteraction(VillageRole.Farmer));
            yield return Until(() => game.Hud.IsDialogueOpen, 10f);
            Assert.That(game.Perform(game.State.TryDeliverJob), Is.True);
            Assert.That(game.Perform(game.State.TryClaimIntroQuest), Is.True);
            for (int day = 0; day <= game.State.Rules.RebirthDays; day++)
                game.State.TrySleep(false);
            Assert.That(game.State.CanRebirth, Is.True);
            Assert.That(game.Perform(game.State.TryUpgradeSkill), Is.True);
            int rank = game.State.SkillRank;
            int ap = game.State.AP;
            game.Hud.CloseDialogue();
            game.Rebirth();
            yield return Until(() => !game.IsWorldTransitioning, 3f);
            Assert.That(game.InRebirthZone, Is.True);
            Assert.That(game.State.Life, Is.EqualTo(2));
            Assert.That(game.State.Level, Is.EqualTo(1));
            Assert.That(game.State.Gold, Is.Zero);
            Assert.That(game.State.Inventory.Entries.Count, Is.Zero);
            Assert.That(game.State.SkillRank, Is.EqualTo(rank));
            Assert.That(game.State.AP, Is.EqualTo(ap));
            Assert.That(game.State.Career, Is.EqualTo(1));
            Assert.That(game.GroundItemCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator MiraWorksNearTheFarmAndRestsOnAFreeSeatAfterClosing()
        {
            game.State.AdvanceTime((601f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var character = farmer.GetComponent<HarvestWorker>();
            Assert.That(character.CharacterState.RankOf(SkillId.HarvestAcquisition), Is.EqualTo(SkillProgression.MaxRank));
            Assert.That(character.CharacterState.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            long residentExperience = character.CharacterState.Experience;
            int charges = game.RemainingHarvests;
            int playerHarvests = game.State.LifetimeHarvests;
            int playerEnergy = game.State.Energy;
            int groundItems = game.GroundItemCount;
            farmer.Routine.enabled = true;
            yield return Until(() => farmer.CurrentActivity == NpcActivity.Harvesting, 3f);
            Assert.That(PotatoCrops.Any(crop => Vector3.Distance(crop.transform.position, farmer.transform.position) < 2f), Is.True);
            Assert.That(game.DialogueTopicsFor(farmer).Any(entry => entry.Topic.keyword == "밭일은 어때요?"), Is.True);
            yield return Until(() => farmer.GetComponent<WorkerAnimation>().CurrentAction == (int)WorkerMotion.Work, 3f);
            yield return Until(() => character.CharacterState.Inventory.Count(ItemIds.Potato) > 0, 12f);
            Assert.That(game.RemainingHarvests, Is.LessThan(charges));
            Assert.That(character.CharacterState.LifetimeHarvests, Is.GreaterThan(0));
            Assert.That(character.CharacterState.Experience, Is.EqualTo(residentExperience));
            Assert.That(game.State.LifetimeHarvests, Is.EqualTo(playerHarvests));
            Assert.That(game.State.Energy, Is.EqualTo(playerEnergy));
            Assert.That(game.GroundItemCount, Is.EqualTo(groundItems));
            Vector3 restingPosition = character.StandingPosition;
            yield return new WaitForSeconds(NpcRoutine.MinimumHarvestPause * .75f);
            Assert.That(character.Action, Is.EqualTo(WorkerAction.Idle));
            Assert.That(Vector3.Distance(character.StandingPosition, restingPosition), Is.LessThan(.01f));
            yield return Until(() => character.ActiveCrop != null, 9f);

            var state = game.State;
            state.AdvanceTime((1201f - state.Minute) / state.Rules.MinutesPerSecond);
            yield return Until(() => farmer.CurrentActivity == NpcActivity.Resting && farmer.Routine.IsSeated, 28f);
            Assert.That(game.SeatInUse(character.OccupiedSeat.Position), Is.True);
            Assert.That(game.DialogueTopicsFor(farmer).Any(entry => entry.Topic.keyword == "밭일은 어때요?"), Is.False);
            Assert.That(game.DialogueTopicsFor(farmer).Any(entry => entry.Topic.keyword == "오늘 일은 끝났나요?"), Is.True);
        }

        [UnityTest]
        public IEnumerator AResidentSitsToRecoverBeforeStartingAnUnaffordableHarvest()
        {
            game.State.AdvanceTime((610f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var resident = farmer.GetComponent<HarvestWorker>();
            var state = resident.CharacterState;
            int before = game.RemainingHarvests;
            state.SpendWorkStamina(state.Stamina - .5d);
            farmer.Routine.enabled = true;

            yield return Until(() => resident.Action == WorkerAction.Sitting, 12f);
            Assert.That(game.RemainingHarvests, Is.EqualTo(before));
            Assert.That(resident.ActiveCrop, Is.Null);
            yield return Until(() => resident.ActiveCrop != null, 18f);
            Assert.That(state.Stamina, Is.GreaterThanOrEqualTo(resident.ActiveCrop.StaminaCostFor(state) - .01d));
        }

        [UnityTest]
        public IEnumerator RestingNpcWaitsForVacantSeatsAndFollowsAvailableFacilities()
        {
            game.State.AdvanceTime((601f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            farmer.Routine.enabled = true;
            yield return Until(() => farmer.CurrentActivity == NpcActivity.Harvesting, 3f);
            var restType = farmer.Definition.DailySchedule.Single(entry => entry.Activity == NpcActivity.Resting).Facility;
            var benches = UnityEngine.Object.FindObjectsByType<VillageFacility>(FindObjectsSortMode.None)
                .Where(facility => facility.FacilityType == restType)
                .OrderByDescending(facility => (facility.transform.position - farmer.transform.position).sqrMagnitude)
                .ToArray();
            Assert.That(benches.Length, Is.GreaterThanOrEqualTo(2));
            foreach (var bench in benches.Skip(1))
                bench.enabled = false;

            var seats = benches[0].GetComponentsInChildren<SeatSlot>();
            var agent = farmer.GetComponent<NavMeshAgent>();
            var path = new NavMeshPath();
            var firstSeat = seats.FirstOrDefault(seat =>
            {
                var candidateApproach = seat.ApproachPosition;
                return NavMesh.SamplePosition(game.SurfacePosition(candidateApproach.x, candidateApproach.z), out var hit, .7f, NavMesh.AllAreas) &&
                    seat.Covers(hit.position) && agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete;
            });
            Assert.That(firstSeat, Is.Not.Null);
            foreach (var seat in seats.Where(seat => seat != firstSeat))
                seat.enabled = false;
            Vector3 front = firstSeat.ApproachPosition;
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(front.x, front.z), out var standing, .7f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(standing.position), Is.True);
            Assert.That(game.Worker.ToggleSit(firstSeat), Is.True);
            Assert.That(game.Worker.OccupiesSeat(firstSeat.Position), Is.True);
            var state = game.State;
            state.AdvanceTime((1201f - state.Minute) / state.Rules.MinutesPerSecond);
            yield return Until(() => farmer.CurrentActivity == NpcActivity.Resting || farmer.CurrentActivity == NpcActivity.Walking, 8f);
            Assert.That(farmer.Routine.ReservesSeat(firstSeat.Position), Is.False);
            Assert.That(farmer.Routine.IsSeated, Is.False);

            benches[1].enabled = true;
            yield return Until(() => farmer.Routine.IsSeated, 32f);
            Assert.That(benches[1].GetComponentsInChildren<SeatSlot>()
                .Any(seat => farmer.Routine.ReservesSeat(seat.Position)), Is.True);
            Assert.That(game.Worker.OccupiesSeat(firstSeat.Position), Is.True);

            benches[1].gameObject.SetActive(false);
            yield return Until(() => !farmer.Routine.IsSeated, 4f);
            game.Worker.ToggleSit();
            yield return Until(() => farmer.Routine.IsSeated, 32f);
            Assert.That(farmer.Routine.ReservesSeat(firstSeat.Position), Is.True);
        }

        [UnityTest]
        public IEnumerator EquipmentDyeMenuUsesRegionTechniqueAndColorWithoutRemovingTheGarment()
        {
            Assert.That(game.State.Inventory.TryAdd("travel_cloak", 1), Is.True);
            var entry = game.State.Inventory.Entries.Single(item => item.ItemId == "travel_cloak");
            Assert.That(game.State.TryEquip(entry.Id), Is.True);
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            inventory.Refresh();
            yield return null;
            var slot = inventory.GetComponentsInChildren<EquipmentSlotPointer>().Single(pointer => pointer.Slot == EquipmentSlot.Outerwear);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, slot.transform.position);
            game.Hud.OpenEquipmentContext(EquipmentSlot.Outerwear, screen);
            var menu = game.Hud.GetComponentsInChildren<WorldContextView>(true).Single();
            FindButton(menu, "염색").onClick.Invoke();
            FindButton(menu, "겉감 (천)").onClick.Invoke();
            FindButton(menu, "천 염색").onClick.Invoke();
            FindButton(menu, "쪽빛").onClick.Invoke();
            yield return null;
            Assert.That(game.State.Equipment[EquipmentSlot.Outerwear], Is.EqualTo("travel_cloak"));
            Assert.That(game.State.EquippedCondition(EquipmentSlot.Outerwear).DyeFor("fabric")?.color, Is.EqualTo("indigo"));
            FindButton(menu, "겉감 (천)").onClick.Invoke();
            FindButton(menu, "기본색 복구").onClick.Invoke();
            Assert.That(game.State.EquippedCondition(EquipmentSlot.Outerwear).dyes, Is.Null);
        }

        [UnityTest]
        public IEnumerator CharacterEquipmentAndWorkSurviveReloadWhileThePlayerIsInsideTheInn()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var character = farmer.GetComponent<HarvestWorker>();
            const string coat = "field_coat";
            var slot = ItemCatalog.Get(coat).EquipmentSlot;
            Assert.That(character.CharacterState.Inventory.TryAdd(coat, 1), Is.True);
            var entry = character.CharacterState.Inventory.Entries.Single(item => item.ItemId == coat);
            Assert.That(character.CharacterState.TryEquip(entry.Id), Is.True);
            Assert.That(game.State.Equipment.Values, Does.Not.Contain(coat));

            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            Vector3 approach = inn.Approach.position;
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(approach.x, approach.z), out var standing, .8f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(standing.position), Is.True);
            inn.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == inn.Interior && !game.IsWorldTransitioning, 3f);

            game.State.AdvanceTime((601f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return null;
            farmer.Routine.enabled = true;
            yield return Until(() => character.CharacterState.Inventory.Count(ItemIds.Potato) > 0, 12f);
            yield return Until(() => character.ActiveCrop != null && character.HarvestProgress >= .4f, 10f);
            Vector3 workPosition = character.StandingPosition;
            string cropId = character.ActiveCrop.PersistentId;
            float savedProgress = character.HarvestProgress;
            int harvested = character.CharacterState.LifetimeHarvests;
            Assert.That(game.SaveGame(true), Is.True);
            farmer.Routine.enabled = false;

            yield return ReopenWorld();
            Assert.That(game.CurrentInterior?.Id, Is.EqualTo("inn"));
            farmer = game.FindInteraction(VillageRole.Farmer);
            character = farmer.GetComponent<HarvestWorker>();
            Assert.That(character.CharacterState.RankOf(SkillId.HarvestAcquisition), Is.EqualTo(SkillProgression.MaxRank));
            Assert.That(Vector3.Distance(character.StandingPosition, workPosition), Is.LessThan(.75f));
            Assert.That(character.CharacterState.Equipment[slot], Is.EqualTo(coat));
            Assert.That(character.CharacterState.Inventory.Count(ItemIds.Potato), Is.GreaterThan(0));
            yield return Until(() => character.ActiveCrop?.PersistentId == cropId && character.HarvestProgress >= savedProgress, 3f);
            yield return Until(() => character.CharacterState.LifetimeHarvests > harvested, 12f);
            Assert.That(game.CurrentInterior?.Id, Is.EqualTo("inn"));
        }

        [UnityTest]
        public IEnumerator SaveReloadPreservesBagTimeAndDepletedCrops()
        {
            game.State.Inventory.TryAdd(ItemIds.Potato, 7);
            PotatoCrops[0].RestoreRemaining(0);
            PotatoCrops[1].RestoreRemaining(2);
            game.State.AdvanceTime(10f);
            Assert.That(game.SaveGame(true), Is.True);
            yield return ReopenWorld();
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(7));
            Assert.That(PotatoCrops[0].Remaining, Is.Zero);
            Assert.That(PotatoCrops[1].Remaining, Is.EqualTo(2));
            Assert.That(game.State.Minute, Is.GreaterThanOrEqualTo(510f));
            Assert.That(game.State.Minute, Is.LessThan(520f));
        }

        [UnityTest]
        public IEnumerator PendingWorldUpgradeBuildsTwentyFourPlantsAfterRebirth()
        {
            var save = game.CaptureSave();
            save.level = 3;
            save.totalLevel = 3;
            save.introAccepted = save.introClaimed = true;
            save.career = 1;
            save.donatedGold = 10000;
            save.donatedPotatoes = 20;
            save.farmUpgradePending = true;
            yield return ReopenWorld(save);
            Assert.That(game.State.FarmUpgradePending, Is.True);
            Assert.That(PotatoCrops.Count, Is.EqualTo(12));
            game.AdvanceEra();
            yield return Until(() => !game.IsWorldTransitioning, 3f);
            Assert.That(game.State.FarmLevel, Is.EqualTo(2));
            Assert.That(PotatoCrops.Count, Is.EqualTo(24));
            Assert.That(game.State.OfferedJobRequirement, Is.EqualTo(10));
        }

        [UnityTest]
        public IEnumerator PrefabWindowsBindWithoutRebuildingTheirAuthoredContent()
        {
            foreach (string id in new[]
            {
                "inventory",
                "skills",
                "quests",
                "questdetail",
                "character",
                "map",
                "system",
                "shop"
            }

            )
            {
                var view = game.Hud.OpenWindow(id);
                Assert.That(view, Is.Not.Null, id);
                view.Refresh();
                yield return null;
                Assert.That(view.transform.Find(id == "inventory" ? "Dock content/Body" : "Body"), Is.Not.Null, id);
                game.Hud.ToggleWindow(id);
            }

            var farmer = game.FindInteraction(VillageRole.Farmer);
            game.Hud.OpenDialogue(farmer);
            yield return null;
            Assert.That(game.Hud.IsDialogueOpen, Is.True);
            Assert.That(game.Hud.OpenWindow("conversation").GetComponent<ConversationWindowView>(), Is.Not.Null);
            game.Hud.CloseDialogue();
        }

        [UnityTest]
        public IEnumerator ClickingAnItemNameApproachesAndCollectsWithinTwoMetres()
        {
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var item = UnityEngine.Object.Instantiate(game.Settings.FindItem(ItemIds.Potato).GroundPrefab);
            try
            {
                Vector3 at = NearbyDestination();
                item.Initialize(PotatoCrops[0].Definition, at, at, true);
                Assert.That(game.Worker.IsInPickupRange(item), Is.False);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftAlt));
                yield return null;
                yield return null;
                WorldNameplateView view = null;
                foreach (var candidate in UnityEngine.Object.FindObjectsByType<WorldNameplateView>(FindObjectsSortMode.None))
                    if (candidate.Target == item)
                        view = candidate;
                Assert.That(view, Is.Not.Null);
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, view.Rect.TransformPoint(view.Rect.rect.center));
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = screen });
                yield return null;
                Assert.That(game.Targeting.CurrentTarget, Is.SameAs(item));
                int before = game.State.Inventory.Count(ItemIds.Potato);
                int quantity = item.Quantity;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = screen, buttons = 1 });
                yield return null;
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(before));
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(GameObject.Find("WorldClick(Clone)"), Is.Null);
                yield return Until(() => game.State.Inventory.Count(ItemIds.Potato) == before + quantity, 6f);
                Vector3 offset = game.Worker.transform.position - at;
                offset.y = 0f;
                Assert.That(offset.magnitude, Is.LessThanOrEqualTo(2.001f));
                Assert.That(item == null || !item.gameObject.activeSelf, Is.True);
            }
            finally
            {
                if (item != null)
                    UnityEngine.Object.Destroy(item.gameObject);
                UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator ACarriedStackWalksIntoReachBeforeBeingPlaced()
        {
            var worker = game.Worker;
            Vector3 start = worker.StandingPosition;
            var destination = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }
                .Select(direction => start + direction * 4f)
                .Select(point => game.SurfacePosition(point.x, point.z))
                .First(point => worker.TryGetReachablePoint(point, 0f, out _));
            Assert.That(worker.InReach(destination, HarvestWorker.DefaultPickupDistance), Is.False);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 4), Is.True);
            var stack = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Potato);
            game.Hud.OpenWindow("inventory");
            game.Hud.BeginItemDrag(stack.Id, WorkerbornInput.Point);
            Assert.That(game.Hud.IsHoldingItem, Is.True);

            int drops = game.GroundItemCount;
            Assert.That(worker.CommandDrop(stack.Id, destination), Is.True);
            Assert.That(worker.HasPendingDrop, Is.True);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(4));
            Assert.That(game.GroundItemCount, Is.EqualTo(drops));
            game.Hud.CancelItemDrag();

            yield return Until(() => !worker.HasPendingDrop, 7f);
            Assert.That(worker.InReach(destination, HarvestWorker.DefaultPickupDistance), Is.True);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(game.GroundItemCount, Is.EqualTo(drops + 1));
            var drop = game.CaptureSave().drops.Single(item => item.ownerId == worker.PlayerId && item.itemId == ItemIds.Potato);
            Assert.That(drop.x, Is.EqualTo(destination.x).Within(.01f));
            Assert.That(drop.z, Is.EqualTo(destination.z).Within(.01f));
        }

        [UnityTest]
        public IEnumerator AHoveredMeshUsesTheSamePixelForCollection()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Picking the rendered mesh requires a graphics device.");
            var mouse = InputSystem.AddDevice<Mouse>();
            var pickup = UnityEngine.Object.Instantiate(game.Settings.FindItem(ItemIds.Egg).GroundPrefab);
            var camera = game.WorldCamera;
            game.CameraRig.enabled = false;
            try
            {
                Vector3 at = game.Worker.transform.position + Vector3.forward;
                pickup.Initialize(null, at, at, true);
                Vector3 cameraPosition = at + new Vector3(0, 2.5f, 2f);
                camera.transform.SetPositionAndRotation(cameraPosition, Quaternion.LookRotation(at + Vector3.up * .8f - cameraPosition));
                yield return null;

                Vector2 pixel = camera.WorldToScreenPoint(pickup.GetComponentInChildren<MeshRenderer>().bounds.center);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
                yield return Until(() => game.Targeting.CurrentTarget == pickup, 3f);
                Assert.That(game.Targeting.CursorKind, Is.EqualTo(InteractionCursor.PickUp));
                int before = game.State.Inventory.Count(ItemIds.Egg);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel, buttons = 1 });
                yield return Until(() => game.State.Inventory.Count(ItemIds.Egg) == before + 1, 2f);
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
            }
            finally
            {
                game.CameraRig.enabled = true;
                if (pickup != null)
                    UnityEngine.Object.Destroy(pickup.gameObject);
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator HoverAssistPicksAGapAndRespectsACloserObstacle()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Picking around the rendered mesh requires a graphics device.");
            var mouse = InputSystem.AddDevice<Mouse>();
            var crop = PotatoCrops[0];
            var assist = crop.GetComponentsInChildren<Collider>().Single(c => c.gameObject.layer == PointerTargeting.HoverAssistLayer);
            var visual = crop.transform.Find("Plant visual");
            Vector3 originalPosition = visual.localPosition;
            var camera = game.WorldCamera;
            var obstacle = new GameObject("Hover assist test obstacle");
            var blocker = obstacle.AddComponent<BoxCollider>();
            blocker.enabled = false;
            game.CameraRig.enabled = false;
            try
            {
                // Expose a gap under the pointer while keeping the target's mesh visible beside it.
                visual.localPosition += Vector3.right * 2f;
                Physics.SyncTransforms();
                Vector3 center = assist.bounds.center;
                camera.transform.SetPositionAndRotation(center + Vector3.up * 4f,
                    Quaternion.LookRotation(Vector3.down, Vector3.forward));
                Vector2 pixel = camera.WorldToScreenPoint(center);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
                yield return Until(() => game.Targeting.CurrentTarget == crop, 3f);
                Assert.That(game.Targeting.TryDropPoint(pixel, out _), Is.True);

                obstacle.transform.position = center + Vector3.up * 1.3f;
                blocker.enabled = true;
                Physics.SyncTransforms();
                yield return Until(() => game.Targeting.CurrentTarget == null, 2f);

                blocker.enabled = false;
                Physics.SyncTransforms();
                yield return Until(() => game.Targeting.CurrentTarget == crop, 2f);
                var invalid = new Vector2(float.NaN, float.NegativeInfinity);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = invalid, buttons = 1 });
                yield return null;
                Assert.That(WorkerbornInput.TryGetPointerPosition(out var lastPosition), Is.False);
                Assert.That(lastPosition, Is.EqualTo(pixel));
                Assert.That(game.Targeting.CurrentTarget, Is.Null);
                Assert.That(game.Targeting.UiAt(invalid), Is.Null);
                Assert.That(game.Targeting.TryDropPoint(invalid, out _), Is.False);
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
                yield return Until(() => game.Targeting.CurrentTarget == crop, 2f);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel, buttons = 1 });
                yield return Until(() => game.Worker.LastCrop == crop, 2f);
            }
            finally
            {
                visual.localPosition = originalPosition;
                game.CameraRig.enabled = true;
                UnityEngine.Object.Destroy(obstacle);
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator AnUnreachableGroundClickKeepsTheCurrentRouteAndStaysQuiet()
        {
            game.Worker.CommandMove(NearbyDestination());
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(GameObject.Find("WorldClick(Clone)"), Is.Not.Null);
            var agent = game.Worker.GetComponent<NavMeshAgent>();
            var destination = agent.destination;
            int messages = 0;
            void OnMessage(string message) => messages++;
            game.Worker.Message += OnMessage;
            try
            {
                game.Worker.CommandMove(new Vector3(10000, 0, 10000));
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(agent.destination, Is.EqualTo(destination));
                Assert.That(messages, Is.Zero);
                yield return null;
            }
            finally
            {
                game.Worker.Message -= OnMessage;
            }
        }

        [UnityTest]
        public IEnumerator PickupDuringHarvestDoesNotMoveOrCancelTheWorkerEvenDuringDropFlight()
        {
            var crop = PotatoCrops[0];
            game.Worker.CommandHarvest(crop);
            yield return Until(() => game.Worker.Action == WorkerAction.Harvesting, 10f);
            var at = game.Worker.transform.position;
            var item = UnityEngine.Object.Instantiate(game.Settings.FindItem(ItemIds.Potato).GroundPrefab);
            Vector3 start = at + Vector3.up * 4;
            Vector3 elevated = at + Vector3.up * 3;
            item.Initialize(crop.Definition, start, elevated + Vector3.right * 2.1f);
            Assert.That(game.TryCollectPickup(item), Is.False);
            item.Initialize(crop.Definition, start, elevated + Vector3.right * 1.9f);
            int before = game.State.Inventory.Count(ItemIds.Potato);
            item.RequestInteraction(game.Worker);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(before + item.Quantity));
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Harvesting));
            Assert.That(game.Worker.ActiveCrop, Is.SameAs(crop));
            Assert.That(game.Worker.transform.position, Is.EqualTo(at));
            Assert.That(item.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator EquippingAnotherItemCancelsAnActiveHarvest()
        {
            var crop = PotatoCrops[0];
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            int axe = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Axe).Id;
            game.Worker.CommandHarvest(crop);
            yield return Until(() => game.Worker.Action == WorkerAction.Harvesting, 10f);
            Assert.That(crop.IsBeingHarvested, Is.True);
            Assert.That(game.State.TryEquip(axe), Is.True);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
            Assert.That(crop.IsBeingHarvested, Is.False);
            Assert.That(game.Worker.DisplayedWorkSkill, Is.Null);
        }

        [UnityTest]
        public IEnumerator DepletedCropLeavesRaycastsAndRestoresItsInteractionAfterReset()
        {
            var crop = PotatoCrops[0];
            var collider = crop.GetComponent<Collider>();
            var assist = crop.GetComponentsInChildren<Collider>().Single(c => c.gameObject.layer == PointerTargeting.HoverAssistLayer);
            crop.RestoreRemaining(0);
            Physics.SyncTransforms();
            Assert.That(crop.CanInteract, Is.False);
            Assert.That(collider.enabled, Is.False);
            Assert.That(assist.enabled, Is.False);
            foreach (var hit in Physics.RaycastAll(crop.transform.position + Vector3.up * 4, Vector3.down, 5, ~(1 << 2), QueryTriggerInteraction.Collide))
                Assert.That(hit.collider.GetComponentInParent<HarvestableCrop>(), Is.Not.SameAs(crop));
            crop.ResetHarvests();
            Assert.That(crop.CanInteract, Is.True);
            Assert.That(collider.enabled, Is.True);
            Assert.That(assist.enabled, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NameplateColorsAndPointerAreaOnlyActivateWithAlt()
        {
            var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var view = UnityEngine.Object.Instantiate(game.Hud.Library.Nameplate, game.Hud.transform);
            try
            {
                view.Bind(game.FindInteraction(VillageRole.Farmer), null);
                var background = view.GetComponent<UnityEngine.UI.Image>();
                var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                {
                    button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
                };
                view.SetBox(true);
                view.OnPointerEnter(pointer);
                Assert.That(background.color.a, Is.Zero);
                Assert.That(background.raycastTarget, Is.False);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftAlt));
                yield return null;
                view.SetBox(true);
                Color normal = background.color;
                view.OnPointerEnter(pointer);
                Color hover = background.color;
                view.OnPointerDown(pointer);
                Color pressed = background.color;
                Assert.That(hover, Is.Not.EqualTo(normal));
                Assert.That(pressed, Is.Not.EqualTo(hover));
                view.OnPointerUp(pointer);
                Assert.That(background.color, Is.EqualTo(hover));
                view.OnPointerExit(pointer);
                Assert.That(background.color, Is.EqualTo(normal));
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null;
                Assert.That(background.color.a, Is.Zero);
                Assert.That(background.raycastTarget, Is.False);
            }
            finally
            {
                UnityEngine.Object.Destroy(view.gameObject);
                UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator RepeatedMoveCommandsKeepTheWalkAnimationPhase()
        {
            Vector3 at = game.Worker.transform.position;
            Vector3 goal = at + Vector3.forward * 3;
            goal.y = game.GroundTerrain.SampleHeight(goal) + game.GroundTerrain.transform.position.y;
            game.Worker.CommandMove(goal);
            yield return null;
            var animation = game.Worker.GetComponent<WorkerAnimation>();
            Assert.That(animation.CurrentAction, Is.EqualTo(1));
            double phase = animation.ActionTime;
            game.Worker.CommandMove(goal + Vector3.right * .1f);
            Assert.That(animation.CurrentAction, Is.EqualTo(1));
            Assert.That(animation.ActionTime, Is.EqualTo(phase));
            yield return null;
            Assert.That(animation.CurrentAction, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AltShowsThePlayerNameBoxAndHealthForLivingCombatTargets()
        {
            var rabbit = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(animal => animal.Combat != null);
            Assert.That(NavMesh.SamplePosition(rabbit.transform.position + Vector3.right * .75f,
                out var at, .4f, NavMesh.AllAreas), Is.True);
            game.Worker.WarpTo(at.position);
            game.CameraRig.SnapToTarget();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = -Vector2.one });
                yield return null;
                yield return null;
                var playerName = UnityEngine.Object.FindFirstObjectByType<PlayerOverheadView>().Nameplate;
                var rabbitName = UnityEngine.Object.FindObjectsByType<WorldNameplateView>(FindObjectsSortMode.None)
                    .Single(view => view.Subject == rabbit);
                var playerBox = playerName.GetComponent<Image>();
                var playerBar = playerName.transform.Find("Health bar").gameObject;
                var rabbitBar = rabbitName.transform.Find("Health bar").gameObject;
                Assert.That(playerBox.color.a, Is.Zero);
                Assert.That(playerBar.activeInHierarchy, Is.False);
                Assert.That(rabbitBar.activeInHierarchy, Is.False);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                yield return null;
                Assert.That(playerBox.color.a, Is.GreaterThan(0f));
                Assert.That(playerBox.raycastTarget, Is.False);
                Assert.That(playerBar.activeInHierarchy, Is.True);
                Assert.That(rabbitBar.activeInHierarchy, Is.True);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                Assert.That(playerBox.color.a, Is.Zero);
                Assert.That(playerBar.activeInHierarchy, Is.False);
                Assert.That(rabbitBar.activeInHierarchy, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator CrowdedPickupNamesStayAtTheirProjectedPositionsWithAlt()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var pile = new GroundPickup[12];
            try
            {
                Vector3 position = game.Worker.transform.position + Vector3.right;
                var prefab = game.Settings.FindItem(ItemIds.Potato).GroundPrefab;
                for (int i = 0; i < pile.Length; i++)
                {
                    pile[i] = UnityEngine.Object.Instantiate(prefab);
                    Vector3 at = i == 0 ? position + game.WorldCamera.transform.forward * .75f : position;
                    pile[i].Initialize(PotatoCrops[0].Definition, at, at, true);
                }

                yield return null;
                yield return null;
                AssertPositions(false);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                yield return null;
                AssertPositions(true);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                AssertPositions(false);
            }
            finally
            {
                foreach (var pickup in pile)
                    if (pickup != null)
                        UnityEngine.Object.Destroy(pickup.gameObject);
                InputSystem.RemoveDevice(keyboard);
            }

            void AssertPositions(bool boxed)
            {
                var visibleNames = UnityEngine.Object.FindObjectsByType<WorldNameplateView>(FindObjectsSortMode.None)
                    .Where(view => view.Target is GroundPickup pickup && pile.Contains(pickup)).ToArray();
                Assert.That(visibleNames, Has.Length.EqualTo(pile.Length));
                var marked = visibleNames.Single(view => view.transform.Find("Collect key")?.gameObject.activeSelf == true);
                Assert.That(marked.Target, Is.SameAs(game.Worker.NearbyPickup()));
                Assert.That(marked.transform.Find("Collect key").GetComponentInChildren<TMP_Text>().text,
                    Is.EqualTo(GameplayBindings.Display(WorkerbornInput.Current.Actions.FindAction("Gameplay/CollectNearby"), 0)));
                foreach (var name in visibleNames)
                {
                    var projected = (Vector2)game.WorldCamera.WorldToScreenPoint(name.Target.NamePosition);
                    var center = name.Rect.TransformPoint(name.Rect.rect.center);
                    var actual = RectTransformUtility.WorldToScreenPoint(null, center);
                    Assert.That(Vector2.Distance(projected, actual), Is.LessThan(.1f));
                    Assert.That(name.GetComponent<Image>().raycastTarget, Is.EqualTo(boxed));
                }
                var far = visibleNames.Single(name => name.Target == pile[0]);
                var near = visibleNames.Single(name => name.Target == pile[1]);
                Assert.That(far.transform.GetSiblingIndex(), Is.LessThan(near.transform.GetSiblingIndex()));
            }
        }

        [UnityTest]
        public IEnumerator CameraFadesSceneryAndExpandedActorVolumesWithoutZooming()
        {
            var camera = game.WorldCamera;
            var visibility = camera.GetComponent<CameraVisibility>();
            Vector3 cameraPosition = camera.transform.position;
            float distance = game.CameraRig.Distance;
            var prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prop.transform.position = Vector3.Lerp(cameraPosition, game.Worker.transform.position + Vector3.up, .5f);
            prop.transform.localScale = Vector3.one * 2;
            var farmer = game.FindInteraction(VillageRole.Farmer);
            Vector3 farmerPosition = farmer.transform.position;
            try
            {
                Physics.SyncTransforms();
                visibility.RefreshVisibility();
                Assert.That(visibility.IsHidden(prop.GetComponent<Renderer>()), Is.False);
                prop.layer = VillageMapProp.PointerGeometryLayer;
                var geometry = prop.AddComponent<MeshCollider>();
                geometry.sharedMesh = prop.GetComponent<MeshFilter>().sharedMesh;
                Physics.SyncTransforms();
                visibility.RefreshVisibility();
                Assert.That(visibility.IsHidden(prop.GetComponent<Renderer>()), Is.True);
                visibility.AdvanceFade(.04f);
                Assert.That(visibility.Opacity(prop.GetComponent<Renderer>()), Is.InRange(.001f, .999f));
                visibility.AdvanceFade(.2f);
                Assert.That(visibility.Opacity(prop.GetComponent<Renderer>()), Is.Zero);
                Assert.That(geometry.enabled, Is.True);
                Assert.That(visibility.IgnorePointerCollider(geometry), Is.True);
                yield return null;
                Assert.That(game.CameraRig.Distance, Is.EqualTo(distance));
                Assert.That(Vector3.Distance(camera.transform.position, game.Worker.transform.position + Vector3.up * 1.1f), Is.EqualTo(distance).Within(.01f));
                prop.SetActive(false);
                visibility.RefreshVisibility();
                visibility.AdvanceFade(.05f);
                Assert.That(visibility.Opacity(prop.GetComponent<Renderer>()), Is.InRange(.001f, .999f));
                visibility.AdvanceFade(.4f);
                Assert.That(visibility.Opacity(prop.GetComponent<Renderer>()), Is.EqualTo(1));
                farmer.transform.position = prop.transform.position;
                Physics.SyncTransforms();
                visibility.RefreshVisibility();
                foreach (var renderer in farmer.GetComponentsInChildren<Renderer>())
                    Assert.That(visibility.IsHidden(renderer), Is.False);
                var capsule = farmer.GetComponent<CapsuleCollider>();
                camera.transform.position = farmer.transform.TransformPoint(capsule.center);
                Physics.SyncTransforms();
                visibility.RefreshVisibility();
                foreach (var renderer in farmer.GetComponentsInChildren<Renderer>())
                    Assert.That(visibility.IsHidden(renderer), Is.True);
                camera.transform.position = cameraPosition;
                visibility.RefreshVisibility();
                foreach (var renderer in farmer.GetComponentsInChildren<Renderer>())
                    Assert.That(visibility.IsHidden(renderer), Is.False);
            }
            finally
            {
                camera.transform.position = cameraPosition;
                farmer.transform.position = farmerPosition;
                UnityEngine.Object.Destroy(prop);
                visibility.RefreshVisibility();
            }
        }

        [UnityTest]
        public IEnumerator WheelButtonOrbitDoesNotCancelTheWorkersCommand()
        {
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            try
            {
                game.Worker.CommandHarvest(PotatoCrops[0]);
                var before = game.WorldCamera.transform.rotation;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(500, 400), buttons = 4 });
                yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = new Vector2(620, 430), delta = new Vector2(120, 30), buttons = 4 });
                yield return null;
                Assert.That(Quaternion.Angle(before, game.WorldCamera.transform.rotation), Is.GreaterThan(5f));
                Assert.That(game.Worker.Action, Is.Not.EqualTo(WorkerAction.Idle));
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator RightDragKeepsOrbitingDuringAnInteriorTransition()
        {
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            Vector3 point = inn.Approach.position;
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(point.x, point.z), out var at, .8f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(at.position), Is.True);

            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var camera = game.WorldCamera;
                Vector2 center = camera.pixelRect.center;
                var delta = new Vector2(40f, 0f);
                Quaternion original = camera.transform.rotation;
                Assert.That(game.UseBuildingDoor(inn), Is.True);
                Assert.That(game.ControlsBlocked, Is.True);

                InputSystem.QueueStateEvent(mouse, new MouseState { position = center, buttons = 2 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = center + delta, delta = delta, buttons = 2 });
                yield return null;
                Assert.That(game.IsWorldTransitioning, Is.True);
                Assert.That(game.CameraRig.IsOrbiting, Is.True);
                Assert.That(game.Targeting.CursorKind, Is.EqualTo(InteractionCursor.Orbit));
                Assert.That(Quaternion.Angle(original, camera.transform.rotation), Is.GreaterThan(4f));

                yield return Until(() => game.CurrentInterior == inn.Interior, 3f);
                Assert.That(game.IsWorldTransitioning, Is.True);
                Quaternion inRoom = camera.transform.rotation;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = center, delta = -delta, buttons = 2 });
                yield return null;
                Assert.That(Quaternion.Angle(inRoom, camera.transform.rotation), Is.GreaterThan(4f));

                yield return Until(() => !game.IsWorldTransitioning, 3f);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
                yield return null;
                Assert.That(game.CameraRig.RightClickThisFrame, Is.False);
                Assert.That(game.Targeting.CursorKind, Is.Not.EqualTo(InteractionCursor.Orbit));
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator RightClickOnAWorldNameOpensActionsUnlessTheCameraOrbits()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var item = UnityEngine.Object.Instantiate(game.Settings.FindItem(ItemIds.Potato).GroundPrefab);
            try
            {
                Vector3 position = game.Worker.transform.position + Vector3.right * .5f;
                item.Initialize(null, position, position, true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                yield return null;
                var name = UnityEngine.Object.FindObjectsByType<WorldNameplateView>(FindObjectsSortMode.None).Single(v => v.Target == item);
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, name.Rect.TransformPoint(name.Rect.rect.center));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, buttons = 2 });
                yield return null;
                Assert.That(UnityEngine.Object.FindFirstObjectByType<WorldContextView>(), Is.Null);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                yield return null;
                Assert.That(UnityEngine.Object.FindFirstObjectByType<WorldContextView>(), Is.Not.Null);

                game.Hud.CloseWorldContext();
                Quaternion pose = game.WorldCamera.transform.rotation;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, buttons = 2 });
                yield return null;
                Vector2 delta = new Vector2(50, 10);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen + delta, delta = delta, buttons = 2 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen + delta });
                yield return null;
                Assert.That(Quaternion.Angle(pose, game.WorldCamera.transform.rotation), Is.GreaterThan(4f));
                Assert.That(UnityEngine.Object.FindFirstObjectByType<WorldContextView>(), Is.Null);

                int before = game.State.Inventory.Count(ItemIds.Potato);
                int quantity = item.Quantity;
                game.Hud.OpenWorldContext(item, screen);
                var context = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
                FindButton(context, "줍기").onClick.Invoke();
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(before + quantity));
                Assert.That(GameObject.Find("WorldClick(Clone)"), Is.Null);
            }
            finally
            {
                UnityEngine.Object.Destroy(item.gameObject);
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator ConstructionSignBuildsAFullFieldAndThePondNeedsAnEquippedRod()
        {
            var plots = UnityEngine.Object.FindObjectsByType<VillagePlot>(FindObjectsSortMode.None);
            var large = plots.Single(plot => plot.name == "동쪽 큰 부지");
            var sign = large.GetComponentInChildren<VillagePlotSign>();
            var standing = sign.transform.position + sign.transform.forward * 1.4f;
            Assert.That(NavMesh.SamplePosition(standing, out var point, 2f, NavMesh.AllAreas), Is.True);
            game.Worker.WarpTo(point.position);
            sign.RequestInteraction(game.Worker);
            yield return Until(() => UnityEngine.Object.FindFirstObjectByType<PlotWindowView>() != null, 4f);

            var window = UnityEngine.Object.FindFirstObjectByType<PlotWindowView>();
            var options = window.GetComponentsInChildren<UiListRow>();
            Assert.That(options.Select(row => row.GetComponentsInChildren<TMP_Text>().First().text),
                Is.EquivalentTo(new[] { "감자밭", "상점", "여관", "광장" }));
            var field = options.Single(row => row.GetComponentsInChildren<TMP_Text>().First().text == "감자밭");
            field.GetComponent<Button>().onClick.Invoke();
            Assert.That(sign.gameObject.activeSelf, Is.False);
            Assert.That(sign.CanInteract, Is.False);
            var markerFields = BindingFlags.Instance | BindingFlags.NonPublic;
            var front = (Transform)typeof(VillagePlot).GetField("frontMarker", markerFields).GetValue(large);
            var corners = (Transform[])typeof(VillagePlot).GetField("corners", markerFields).GetValue(large);
            Assert.That(front.gameObject.activeSelf, Is.False);
            Assert.That(corners.All(corner => corner != null && !corner.gameObject.activeSelf), Is.True);
            Assert.That(VillagePlot.CellSide, Is.EqualTo(5f));
            var farmType = game.FindInteraction(VillageRole.Farmer).Definition.DailySchedule
                .Single(entry => entry.Activity == NpcActivity.Harvesting).Facility;
            var builtFarm = large.GetComponentInChildren<VillageFacility>();
            Assert.That(builtFarm.FacilityType, Is.EqualTo(farmType));
            Assert.That(builtFarm.GetComponentsInChildren<HarvestableCrop>().Length, Is.EqualTo(64));
            Assert.That(PotatoCrops.Count, Is.EqualTo(76));
            Assert.That(game.State.Export().plotPlacements.Single().facilityId, Is.EqualTo("potato_field"));

            Assert.That(game.PerformWorld(CampaignAction.BuildFacility, "east_pond", 4), Is.True);
            var pond = plots.Single(plot => plot.name == "낚시터 전용 부지");
            var fishing = pond.GetComponentInChildren<FishingWater>();
            Assert.That(fishing.Definition.Skill, Is.EqualTo(SkillId.Fishing));
            Assert.That(game.CanHarvest(fishing), Is.False);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.FishingRod, 1), Is.True);
            Assert.That(game.State.TryEquip(game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.FishingRod).Id), Is.True);
            Assert.That(game.CanHarvest(fishing), Is.True);
            Assert.That(game.State.Life, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PondWaterCanBePickedInTheTransparentPass()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Picking the rendered water requires a graphics device.");
            Assert.That(game.PerformWorld(CampaignAction.BuildFacility, "east_pond", 4), Is.True);
            var water = UnityEngine.Object.FindFirstObjectByType<FishingWater>();
            var surface = water.GetComponentInChildren<MeshCollider>();
            var center = surface.transform.TransformPoint(surface.sharedMesh.bounds.center);
            var camera = game.WorldCamera;
            var mouse = InputSystem.AddDevice<Mouse>();
            game.CameraRig.enabled = false;
            try
            {
                camera.transform.SetPositionAndRotation(center + Vector3.up * 6f,
                    Quaternion.LookRotation(Vector3.down, Vector3.forward));
                Vector2 pixel = camera.WorldToScreenPoint(center);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
                yield return Until(() => game.Targeting.CurrentTarget == water, 3f);
            }
            finally
            {
                game.CameraRig.enabled = true;
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator CastingAtTheWaterWalksToTheNearBankAndKeepsTheClickedPoint()
        {
            Assert.That(game.PerformWorld(CampaignAction.BuildFacility, "east_pond", 4), Is.True);
            var water = UnityEngine.Object.FindFirstObjectByType<FishingWater>();
            var pond = water.GetComponentInParent<VillagePlot>();
            var surface = water.GetComponentInChildren<MeshCollider>();
            Bounds mesh = surface.sharedMesh.bounds;
            Vector3 aim = mesh.center + new Vector3(mesh.extents.x * .75f, 0f, -mesh.extents.z * .31f);
            Vector3 clicked = surface.transform.TransformPoint(aim);
            Vector3 farBank = surface.transform.TransformPoint(new Vector3(mesh.min.x, aim.y, aim.z)) - pond.transform.right * 1.3f;
            Assert.That(NavMesh.SamplePosition(farBank, out var standing, 1f, NavMesh.AllAreas), Is.True);
            game.Worker.WarpTo(standing.position);
            Physics.SyncTransforms();
            var ray = new Ray(clicked + Vector3.up * 5f, Vector3.down);
            water.CastFromPointer(game.Worker, ray);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));

            Assert.That(game.State.Inventory.TryAdd(ItemIds.FishingRod, 1), Is.True);
            var rod = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.FishingRod);
            Assert.That(game.State.TryEquip(rod.Id), Is.True);
            int remaining = water.Remaining;
            water.CastFromPointer(game.Worker, ray);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            yield return Until(() => game.Worker.ActiveCrop == water, 12f);
            Vector3 nearEdge = surface.transform.TransformPoint(new Vector3(mesh.max.x, aim.y, aim.z));
            Assert.That(Vector3.Dot(game.Worker.transform.position - nearEdge, pond.transform.right), Is.GreaterThan(0f));

            var floatInWater = UnityEngine.Object.FindFirstObjectByType<FishingBobber>();
            Assert.That(floatInWater, Is.Not.Null);
            yield return Until(() => floatInWater.WetSeconds >= .28f, 3f);
            Assert.That(Vector2.Distance(new Vector2(floatInWater.transform.position.x, floatInWater.transform.position.z),
                new Vector2(clicked.x, clicked.z)), Is.LessThan(.025f));
            Assert.That(floatInWater.transform.position.y, Is.GreaterThan(clicked.y));
            yield return new WaitForEndOfFrame();
#if !UNITY_SERVER
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var map = Shader.GetGlobalTexture("_WBFlow") as Texture2D;
                Assert.That(map, Is.Not.Null);
                var window = Shader.GetGlobalVector("_WBFlowWindow");
                int x = Mathf.FloorToInt((clicked.x - window.x) / window.w);
                int z = Mathf.FloorToInt((clicked.z - window.y) / window.w);
                Assert.That(map.GetPixels(x - 7, z - 7, 15, 15).Any(pixel =>
                    Mathf.Abs(pixel.b * 255f - 128) > 2), Is.True);
            }
#endif
            var held = game.Worker.Actor.HandTool;
            Assert.That(held.Definition.Grip, Is.EqualTo(ToolGrip.Rod));
            var parked = held.transform.Find("Fishing_Rod_Tier_1_Float");
            var rope = held.transform.Find("Fishing_Rod_Tier_1_Rope");
            var line = floatInWater.GetComponent<LineRenderer>();
            Assert.That(parked.gameObject.activeSelf || rope.gameObject.activeSelf, Is.False);
            Assert.That(line.enabled && line.useWorldSpace, Is.True);
            Assert.That(held.GetComponent<MeshFilter>().sharedMesh.vertexCount,
                Is.EqualTo(held.Definition.RodBlank.vertexCount));
            var tip = held.Guide(held.Definition.WorkingPoint);
            Assert.That(Vector3.Distance(line.GetPosition(FishingBobber.TipIndex), tip), Is.LessThan(.005f));
            Assert.That(Vector3.Distance(line.GetPosition(line.positionCount - 1),
                floatInWater.Knot), Is.LessThan(.005f));
            game.Worker.Cancel();
            Assert.That(line.enabled, Is.False);
            Assert.That(parked.gameObject.activeSelf && rope.gameObject.activeSelf, Is.True);
            Assert.That(floatInWater.gameObject.activeSelf, Is.False);
            Assert.That(water.Remaining, Is.EqualTo(remaining));
        }

        [UnityTest]
        public IEnumerator InventoryPlacesTheTopLeftCellUnderThePointer()
        {
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Hoe, 1), Is.True);
            var entry = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Hoe);
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            inventory.Refresh();
            yield return null;
            Canvas.ForceUpdateCanvases();

            var grid = inventory.ItemLayer;
            Vector2 Point(float x, float y)
            {
                var rect = grid.rect;
                var step = inventory.CellSize;
                return RectTransformUtility.WorldToScreenPoint(null,
                    grid.TransformPoint(new Vector3(rect.xMin + x * step.x, rect.yMax - y * step.y, 0)));
            }

            game.Hud.BeginItemDrag(entry.Id, Point(entry.X + .75f, entry.Y + entry.Spec.Height - .25f));
            Assert.That(game.Hud.IsHoldingItem, Is.True);
            Vector2 destination = Point(3.4f, 1.6f);
            game.Hud.MoveItemDrag(destination);
            game.Hud.EndItemDrag(destination);
            var placed = game.State.Inventory.Find(entry.Id);
            Assert.That((placed.X, placed.Y), Is.EqualTo((3, 1)));
            Assert.That(game.Hud.IsHoldingItem, Is.False);
        }

        [UnityTest]
        public IEnumerator HoldingAnItemKeepsEquipmentIconsAndShowsTheNoticeAboveCenter()
        {
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Hoe, 1), Is.True);
            var hoe = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Hoe);
            Assert.That(game.State.TryEquip(hoe.Id), Is.True);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 3), Is.True);
            var stack = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Potato);
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            inventory.Refresh();
            yield return new WaitForSecondsRealtime(.35f);

            var slots = inventory.GetComponentsInChildren<EquipmentSlotPointer>().ToDictionary(item => item.Slot);
            Vector2 Footprint(int columns, int rows) => new Vector2(columns * 34f - 2f, rows * 34f - 2f);
            Assert.That(game.State.Inventory.Columns, Is.EqualTo(10));
            Assert.That(inventory.ItemViewport.rect.width, Is.EqualTo(10f * inventory.CellSize.x));
            void VerifySlot(EquipmentSlot equipmentSlot, int columns, int rows) =>
                Assert.That(((RectTransform)slots[equipmentSlot].transform).rect.size, Is.EqualTo(Footprint(columns, rows)));
            VerifySlot(EquipmentSlot.MainHand, 2, 3);
            VerifySlot(EquipmentSlot.OffHand, 2, 3);
            VerifySlot(EquipmentSlot.Body, 2, 3);
            VerifySlot(EquipmentSlot.Legs, 2, 2);
            VerifySlot(EquipmentSlot.Head, 2, 2);
            VerifySlot(EquipmentSlot.Feet, 2, 2);
            VerifySlot(EquipmentSlot.Hands, 2, 2);
            VerifySlot(EquipmentSlot.Bag, 1, 1);
            VerifySlot(EquipmentSlot.Accessory, 1, 1);
            VerifySlot(EquipmentSlot.Waist, 2, 2);
            VerifySlot(EquipmentSlot.Outerwear, 2, 3);
            Assert.That(((RectTransform)slots[EquipmentSlot.Hands].transform).anchoredPosition.y,
                Is.EqualTo(((RectTransform)slots[EquipmentSlot.Legs].transform).anchoredPosition.y));
            var slot = slots[EquipmentSlot.MainHand];
            var equipped = slot.GetComponentInChildren<UiItemView>();
            Assert.That(equipped, Is.Not.Null);
            Assert.That(equipped.Rect.rect.size, Is.EqualTo(Footprint(1, 3)));
            Assert.That(inventory.GetComponentsInChildren<RawImage>(), Is.Empty);
            Vector2 pointer = RectTransformUtility.WorldToScreenPoint(null, inventory.Rect.position);
            game.Hud.ShowItemTooltip(ItemIds.Hoe, pointer);
            var tooltip = UnityEngine.Object.FindFirstObjectByType<ItemTooltipView>();
            Assert.That(tooltip.GetComponentsInChildren<Button>(), Is.Empty);
            game.Hud.HideItemTooltip();
            game.Hud.ClickInventoryItem(stack.Id, pointer);
            Assert.That(game.Hud.IsHoldingItem, Is.True);
            Assert.That(slot.GetComponentInChildren<UiItemView>(), Is.SameAs(equipped));

            var held = game.Hud.GetComponentsInChildren<UiItemView>().Single(item => item.transform.parent == game.Hud.transform);
            Assert.That(held.GetComponent<Image>().enabled, Is.False);
            Assert.That(held.GetComponentsInChildren<Image>().Single(image => image.enabled).sprite,
                Is.SameAs(game.Settings.FindItem(ItemIds.Potato).Icon));
            Assert.That(held.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Count").enabled, Is.False);

            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var slotRect = (RectTransform)slot.transform;
                var slotPoint = RectTransformUtility.WorldToScreenPoint(null, slotRect.TransformPoint(slotRect.rect.center));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = slotPoint, buttons = 1 });
                yield return null;
                Assert.That(held.transform.GetSiblingIndex(), Is.GreaterThan(inventory.transform.GetSiblingIndex()));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = slotPoint });
                yield return null;
                Assert.That(held.gameObject.activeInHierarchy, Is.True);
                Assert.That(game.Hud.IsHoldingItem, Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }

            var notice = game.Hud.GetComponentsInChildren<CanvasGroup>(true).Single(group => group.name == "System message");
            var noticeCanvas = notice.GetComponent<Canvas>();
            Assert.That(notice.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("해당 위치에 장착할 수 없다."));
            Assert.That(notice.alpha, Is.LessThan(1f));
            Assert.That(noticeCanvas.overrideSorting, Is.True);
            Assert.That(noticeCanvas.sortingOrder, Is.GreaterThan(game.Hud.GetComponent<Canvas>().sortingOrder));
            var noticeRect = (RectTransform)notice.transform;
            Assert.That(noticeRect.anchorMin, Is.EqualTo(new Vector2(.5f, .64f)));
            Assert.That(noticeRect.anchorMax, Is.EqualTo(noticeRect.anchorMin));
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(notice.alpha, Is.EqualTo(1f).Within(.001f));

            game.Hud.CancelItemDrag();
            inventory.Refresh();
            Assert.That(slot.GetComponentInChildren<UiItemView>(), Is.SameAs(equipped));
        }

        [UnityTest]
        public IEnumerator MerchantOpensInOneClickAndStackSplittingUsesTheSharedQuantityControls()
        {
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            game.Hud.OpenDialogue(game.FindInteraction(VillageRole.Merchant));
            var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
            var normalHud = game.Hud.transform.Find("Normal HUD").gameObject;
            Canvas.ForceUpdateCanvases();
            Assert.That(dialogue.Rect.rect.width, Is.LessThan(game.Hud.CanvasRect.rect.width));
            Assert.That(normalHud.activeSelf, Is.True);
            Assert.That(inventory.gameObject.activeSelf, Is.True);
            Assert.That(game.ControlsBlocked, Is.False);
            var openingContent = (RectTransform)dialogue.transform.Find("Opening content");
            Assert.That(openingContent.anchoredPosition.y, Is.LessThan(0f));
            var bubble = openingContent.Find("Dialogue bubble").GetComponent<Image>();
            var speech = game.Hud.Library.SpeechBubble.Backdrop;
            Assert.That(bubble.sprite, Is.SameAs(speech.sprite));
            Assert.That(bubble.type, Is.EqualTo(Image.Type.Sliced));
            var tail = openingContent.Find("Speech tail").GetComponent<SpeechTail>();
            Assert.That(tail.raycastTarget, Is.False);
            Assert.That(tail.rectTransform.anchorMin, Is.EqualTo(new Vector2(.5f, 0f)));
            var speaker = (RectTransform)openingContent.Find("Speaker");
            Assert.That(speaker.anchoredPosition.y, Is.InRange(-3.1f, -.1f));
            Assert.That(speaker.anchorMin, Is.EqualTo(Vector2.up));
            Assert.That(openingContent.Find("Dialogue navigation").GetComponent<RectTransform>().anchorMin.y, Is.EqualTo(1f));
            Assert.That(speaker.pivot.y, Is.EqualTo(.5f));
            var line = dialogue.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Dialogue");
            var chatLine = game.Hud.Library.SpeechBubble.Body;
            var ambientLine = game.Hud.Library.ConversationPreview.GetComponentsInChildren<TMP_Text>(true)
                .Single(text => text.name == "Current line");
            foreach (var spokenLine in new[] { line, ambientLine })
            {
                Assert.That(spokenLine.font, Is.SameAs(chatLine.font));
                Assert.That(spokenLine.fontSize, Is.EqualTo(chatLine.fontSize));
                Assert.That(spokenLine.fontStyle, Is.EqualTo(chatLine.fontStyle));
                Assert.That(spokenLine.color, Is.EqualTo(chatLine.color));
            }
            var prose = (RectTransform)line.transform.parent;
            Assert.That(prose.offsetMin.y, Is.EqualTo(SpeechBubbleView.BottomPadding).Within(.01f));
            Assert.That(-prose.offsetMax.y, Is.EqualTo(SpeechBubbleView.TopPadding).Within(.01f));
            Assert.That(line.maxVisibleCharacters, Is.Zero);
            yield return Until(() => line.maxVisibleCharacters > 0, 1f);
            int revealed = line.maxVisibleCharacters;
            dialogue.Refresh();
            Assert.That(line.maxVisibleCharacters, Is.EqualTo(revealed));
            FindButton(dialogue, "거래하기").onClick.Invoke();
            Assert.That(game.Worker.Conversation.Window, Is.EqualTo(ConversationWindow.MerchantShop));
            Assert.That(game.Hud.IsDialogueOpen, Is.True);
            Assert.That(dialogue.isActiveAndEnabled, Is.False);
            Assert.That(game.ControlsBlocked, Is.True);

            var shop = UnityEngine.Object.FindFirstObjectByType<ShopWindowView>();
            var journal = inventory.GetComponentInParent<JournalWindowView>();
            Assert.That(shop.transform.parent, Is.EqualTo(journal.transform.parent));
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Inventory));
            var viewport = shop.GetComponentInChildren<ShopSellTarget>();
            Assert.That(viewport.name, Is.EqualTo("Stock viewport"));
            Assert.That(viewport.GetComponent<Image>().color.a, Is.Zero);
            var cells = viewport.GetComponentsInChildren<Image>().Where(image => image.name == "InventoryCell(Clone)").ToArray();
            Assert.That(cells.Length, Is.GreaterThanOrEqualTo(40));
            Assert.That(cells.Count(cell => cell.rectTransform.anchoredPosition.y == 0f), Is.EqualTo(10));
            var sellerLine = shop.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Merchant dialogue");
            Assert.That(sellerLine.text, Is.EqualTo(game.Worker.Conversation.Line));
            Assert.That(sellerLine.font, Is.SameAs(chatLine.font));
            Assert.That(shop.GetComponentsInChildren<TMP_Text>().Any(text => text.text.StartsWith("소지금")), Is.False);
            Assert.That(inventory.GetComponentsInChildren<TMP_Text>().Any(text => text.text.StartsWith("소지금")), Is.True);
            Assert.That(inventory.GetComponentsInChildren<EquipmentSlotPointer>(), Has.Length.EqualTo(11));
            Assert.That(inventory.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text is "장비" or "거래"), Is.False);
            yield return Until(() => ((RectTransform)shop.transform.Find("Body")).localScale == Vector3.one, 1f);
            var bag = (RectTransform)inventory.transform.Find("Dock content/Inventory bubble");
            var equipment = (RectTransform)inventory.transform.Find("Dock content/Body/Equipment bubble");
            Assert.That(bag.rect.height, Is.EqualTo(equipment.rect.height));
            Assert.That(equipment.Find("Equipment contents/Equipment").GetComponent<Image>(), Is.Null);
            var title = (RectTransform)inventory.transform.Find("Dock content/Title bar/Title");
            Assert.That(title.TransformPoint(title.rect.center).x, Is.EqualTo(bag.TransformPoint(bag.rect.center).x).Within(.05f));
            Assert.That(FindButton(journal, "닫기").gameObject.activeInHierarchy, Is.True);
            Assert.That(shop.Rect.position.x, Is.EqualTo(bag.TransformPoint(bag.rect.center).x).Within(.05f));
            Assert.That(shop.Rect.TransformPoint(shop.Rect.rect.max).y, Is.LessThan(bag.TransformPoint(bag.rect.min).y));

            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 9), Is.True);
            var entry = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Potato);
            game.Hud.OpenItemContext(entry.Id, new Vector2(Screen.width * .5f, Screen.height * .5f));
            var context = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
            FindButton(context, "아이템 나누기").onClick.Invoke();
            var quantity = UnityEngine.Object.FindFirstObjectByType<QuantityWindowView>();
            var input = quantity.GetComponentInChildren<TMP_InputField>();
            var slider = quantity.GetComponentInChildren<Slider>();
            FindButton(quantity, "Half").onClick.Invoke();
            Assert.That(input.text, Is.EqualTo("4"));
            FindButton(quantity, "-1").onClick.Invoke();
            Assert.That(slider.value, Is.EqualTo(3));
            slider.value = 6;
            Assert.That(input.text, Is.EqualTo("6"));
            input.text = "2";
            FindButton(quantity, "나누기").onClick.Invoke();
            Assert.That(game.State.Inventory.Find(entry.Id).Quantity, Is.EqualTo(7));
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(7));
            Assert.That(game.State.CursorItem.Quantity, Is.EqualTo(2));
            Assert.That(game.Hud.IsHoldingItem, Is.True);
            Assert.That(game.Hud.HasQuantityPrompt, Is.False);
            FindButton(shop, "거래 종료").onClick.Invoke();
            Assert.That(game.Hud.IsShopOpen, Is.False);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(9));
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(normalHud.activeSelf, Is.True);
            Assert.That(shop.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            yield return Until(() => !shop.gameObject.activeSelf, 1f);
            Assert.That(inventory.gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator VillagerBrowsesAndBuysARealItemFromThePersonalShopAfterTheBagCloses()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            foreach (var resident in game.Interactables)
                if (resident.Routine != null)
                    resident.Routine.enabled = false;
            var buyer = farmer.GetComponent<HarvestWorker>();
            Assert.That(game.Worker.WarpTo(buyer.StandingPosition), Is.True);
            int sellerGold = game.State.Gold;
            int buyerGold = buyer.CharacterState.Gold;
            int buyerStock = buyer.CharacterState.Inventory.Count(ItemIds.Branch);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Branch, 3), Is.True);
            var entry = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Branch);
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            inventory.Refresh();
            yield return new WaitForSecondsRealtime(.35f);
            Canvas.ForceUpdateCanvases();

            var tile = inventory.GetComponentsInChildren<InventoryItemDrag>().Single(pointer => pointer.EntryId == entry.Id);
            game.Hud.OpenItemContext(entry.Id, Center(tile.transform));
            var context = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
            FindButton(context, "판매 등록").onClick.Invoke();
            Assert.That(game.State.Inventory.Find(entry.Id).IsListed, Is.True);
            Assert.That(game.State.Inventory.Count(ItemIds.Branch), Is.EqualTo(3));
            game.Hud.CloseWindow("inventory");

            farmer.Routine.enabled = true;
            yield return Until(() => farmer.Routine.Activity == NpcActivity.Shopping, 3f);
            var interaction = buyer.ShoppingConversation;
            Assert.That(game.Worker.ShoppingConversation, Is.SameAs(interaction));
            Assert.That(interaction.Window, Is.EqualTo(ConversationWindow.Dialogue));
            Assert.That(interaction.NpcChoice, Is.EqualTo("거래하기"));
            yield return Until(() => interaction.Window == ConversationWindow.PersonalShop, 3f);
            Assert.That(interaction.NpcChoice, Is.EqualTo("구매하기"));
            var sellerThought = game.Hud.GetComponentsInChildren<ConversationThoughtView>(true)
                .Single(thought => thought.Owner == game.Worker && thought.Interaction == interaction);
            yield return Until(() => sellerThought.gameObject.activeInHierarchy, 2f);
            Assert.That(sellerThought.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(farmer.DisplayName));
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(game.Hud.IsShopOpen, Is.False);
            int price = ItemCatalog.Get(ItemIds.Branch).Price;
            yield return Until(() => game.State.Gold == sellerGold + price, 5f);
            Assert.That(buyer.CharacterState.Gold, Is.EqualTo(buyerGold - price));
            Assert.That(buyer.CharacterState.Inventory.Count(ItemIds.Branch), Is.EqualTo(buyerStock + 1));
            Assert.That(game.State.FindPersonalShopListing(entry.Id).Quantity, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator InventoryModifiersSplitAndListItemsInTheirInventoryCells()
        {
            var state = game.State;
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            int bundle = state.Inventory.Entries.Single(item => item.ItemId == ItemIds.Branch).Id;
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                yield return null;
                game.Hud.ClickInventoryItem(bundle, Vector2.zero);
                var quantity = UnityEngine.Object.FindFirstObjectByType<QuantityWindowView>();
                Assert.That(quantity, Is.Not.Null);
                quantity.GetComponentInChildren<Slider>().value = 2;
                FindButton(quantity, "나누기").onClick.Invoke();
                Assert.That(state.CursorItem.Quantity, Is.EqualTo(2));

                game.Hud.OpenItemContext(0, Vector2.zero);
                var context = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
                FindButton(context, "판매 등록").onClick.Invoke();
                Assert.That(state.CursorItem, Is.Null);
                Assert.That(state.PersonalShopCatalog.Count(ItemIds.Branch), Is.EqualTo(2));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                game.Hud.ClickInventoryItem(bundle, Vector2.zero);
                Assert.That(state.Inventory.Count(ItemIds.Branch), Is.EqualTo(5));
                Assert.That(state.PersonalShopCatalog.Count(ItemIds.Branch), Is.EqualTo(5));
                Assert.That(state.FindPersonalShopListing(bundle).Quantity, Is.EqualTo(3));
                Assert.That(inventory.GetComponentsInChildren<TMP_Text>().Count(text => text.text == "판매 중"), Is.EqualTo(2));
                Assert.That(inventory.GetComponentsInChildren<EquipmentSlotPointer>(), Has.Length.EqualTo(11));
                Assert.That(game.Hud.HasQuantityPrompt, Is.False);
                game.Hud.OpenItemContext(bundle, Vector2.zero);
                FindButton(context, "판매 등록 취소").onClick.Invoke();
                Assert.That(state.FindPersonalShopListing(bundle), Is.Null);
                Assert.That(state.Inventory.AvailableCount(ItemIds.Branch), Is.EqualTo(3));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator RightClickingAnInventoryItemUsesTheWorldMenuAndClickingTheBagDismissesIt()
        {
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Branch, 3), Is.True);
            var entry = game.State.Inventory.Entries.Single(item => item.ItemId == ItemIds.Branch);
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            inventory.Refresh();
            yield return new WaitForSecondsRealtime(.35f);
            Canvas.ForceUpdateCanvases();

            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var tile = inventory.GetComponentsInChildren<InventoryItemDrag>().Single(pointer => pointer.EntryId == entry.Id);
                Vector2 itemPoint = Center(tile.transform);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = itemPoint, buttons = 2 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = itemPoint });
                yield return Until(() => game.Hud.GetComponentInChildren<WorldContextView>() is { IsItemMenu: true }, 1f);
                var menu = game.Hud.GetComponentInChildren<WorldContextView>();
                Assert.That(menu.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Target name").text, Is.EqualTo(entry.Spec.Name));
                Assert.That(menu.GetComponentInChildren<WindowDragHandle>(), Is.Null);
                Assert.That(FindButton(menu, "판매 등록"), Is.Not.Null);

                Vector2 title = Center(inventory.GetComponentInChildren<WindowDragHandle>().transform);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = title, buttons = 1 });
                yield return Until(() => !menu.gameObject.activeSelf, 1f);
                Assert.That(inventory.IsOpen, Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator PurchaseArcPassesAboveAndAwayFromBothEndpoints()
        {
            var seller = new Vector3(0f, 1f, 0f);
            var buyer = new Vector3(4f, 1f, 0f);
            var center = Vector3.Lerp(seller, buyer, .5f);
            var arc = new LootFlightTrail.PurchaseArc(seller, buyer, new Vector2(.1f, .9f));
            Vector3 waypoint = arc.PositionAt(arc.WaypointProgress);
            Assert.That(waypoint.y, Is.GreaterThan(center.y + .8f));
            Assert.That(Vector3.Distance(waypoint, center), Is.EqualTo(2f).Within(.001f));
            Assert.That(Vector3.Distance(waypoint, seller), Is.GreaterThanOrEqualTo(2f));
            Assert.That(Vector3.Distance(waypoint, buyer), Is.GreaterThanOrEqualTo(2f));
            Assert.That(Vector3.Distance(arc.PositionAt(0f), seller), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(arc.PositionAt(1f), buyer), Is.LessThan(.001f));
            var overlap = new LootFlightTrail.PurchaseArc(seller, seller, Vector2.one * .5f);
            Assert.That(overlap.PositionAt(overlap.WaypointProgress).y, Is.GreaterThan(seller.y + .45f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GoldPaymentUsesStraightTrailsSizedByDenominationAndBurstsAtTheSeller()
        {
            var effects = UnityEngine.Object.FindFirstObjectByType<VillageEffects>();
            var buyer = game.Worker.transform;
            var seller = game.FindInteraction(VillageRole.Merchant).transform;
            Vector3 paymentStart = buyer.position + Vector3.up * LootFlightTrail.ReceiverHeight;
            Vector3 paymentEnd = seller.position + Vector3.up * LootFlightTrail.ReceiverHeight;
            effects.Clear();
            effects.PlayTrade(seller, buyer, 65);

            var flights = effects.GetComponentsInChildren<LootFlightTrail>();
            var item = flights.Single(trail => !trail.IsGoldPayment);
            var payment = flights.Where(trail => trail.IsGoldPayment).ToArray();
            Assert.That(Vector3.Distance(item.transform.position, paymentEnd), Is.LessThan(.001f));
            Assert.That(payment, Has.Length.EqualTo(11));
            Assert.That(payment.All(trail => Vector3.Distance(trail.transform.position, paymentStart) < .001f), Is.True);
            var denominations = payment.GroupBy(trail => trail.GetComponent<TrailRenderer>().widthMultiplier)
                .OrderBy(group => group.Key).Select(group => group.Count());
            Assert.That(denominations, Is.EqualTo(new[] { 5, 6 }));
            var first = payment.Single(trail => trail.GetComponent<TrailRenderer>().emitting);
            Assert.That(first.Advance(.135f), Is.False);
            Assert.That(Vector3.Distance(first.transform.position, (paymentStart + paymentEnd) * .5f), Is.LessThan(.001f));
            yield return Until(() => effects.transform.Cast<Transform>().Any(instance => instance.name == "GoldPaymentBurst(Clone)" &&
                instance.gameObject.activeSelf && Vector3.Distance(instance.position, seller.position + Vector3.up * LootFlightTrail.ReceiverHeight) < .2f), 2f);
        }

        [UnityTest]
        public IEnumerator TradeQuantityOpensAtTheClickAndLocksBothItemGrids()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 3), Is.True);
                Assert.That(game.State.Inventory.TryAdd(ItemIds.Bread, 2), Is.True);
                Assert.That(game.State.Inventory.TryAdd(ItemIds.LegendAxe, 1), Is.True);
                var potato = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Potato);
                var bread = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Bread);
                var seller = game.FindInteraction(VillageRole.Merchant);
                Assert.That(game.Hud.OpenWindow("shop"), Is.Null);
                yield return OpenTradeThroughDialogue(seller);
                yield return null;
                Canvas.ForceUpdateCanvases();

                var inventory = UnityEngine.Object.FindFirstObjectByType<InventoryWindowView>();
                var shop = UnityEngine.Object.FindFirstObjectByType<ShopWindowView>();
                bool TrailStartsAt(Transform sender)
                {
                    Vector3 origin = sender.position + Vector3.up * LootFlightTrail.ReceiverHeight;
                    return UnityEngine.Object.FindObjectsByType<LootFlightTrail>(FindObjectsSortMode.None)
                        .Any(trail => !trail.IsGoldPayment && (trail.transform.position - origin).sqrMagnitude < .0001f &&
                            trail.GetComponent<TrailRenderer>().emitting);
                }
                var stock = shop.GetComponentInChildren<UiItemView>().GetComponent<Button>();
                var potatoCell = inventory.ItemLayer.GetComponentsInChildren<InventoryItemDrag>().Single(cell => cell.EntryId == potato.Id);
                Vector2 ScreenCenter(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                Vector2 saleClick = ScreenCenter((RectTransform)potatoCell.transform);
                game.Hud.BeginItemDrag(potato.Id, saleClick);
                game.Hud.SellHeldItem(saleClick);
                Assert.That(game.Hud.IsHoldingItem, Is.False);
                var prompt = UnityEngine.Object.FindFirstObjectByType<QuantityWindowView>();
                Assert.That(prompt, Is.Not.Null);
                Assert.That(stock.IsInteractable(), Is.False);
                var inventoryInput = inventory.transform.Find("Dock content/Body").GetComponent<CanvasGroup>();
                Assert.That(inventoryInput.blocksRaycasts, Is.False);
                Assert.That(shop.transform.Find("Body").GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
                VerifyPopupPosition(prompt.Rect, saleClick);

                game.Hud.ClickInventoryItem(bread.Id, saleClick);
                stock.onClick.Invoke();
                FindButton(prompt, "판매").onClick.Invoke();
                Assert.That(TrailStartsAt(game.Worker.transform), Is.True);
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(2));
                Assert.That(game.State.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
                Assert.That(game.Hud.HasQuantityPrompt, Is.False);
                Assert.That(inventoryInput.blocksRaycasts, Is.True);
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftCtrl));
                yield return null;
                game.Hud.ClickInventoryItem(potato.Id, saleClick);
                Assert.That(TrailStartsAt(game.Worker.transform), Is.True);
                Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.Zero);
                Assert.That(game.Hud.HasQuantityPrompt, Is.False);
                var legend = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.LegendAxe);
                game.Hud.ClickInventoryItem(legend.Id, saleClick);
                Assert.That(game.State.Inventory.Count(ItemIds.LegendAxe), Is.EqualTo(1));
                Assert.That(FindButton(prompt, "판매 확인"), Is.Not.Null);
                game.Hud.CloseWindow("quantity");

                var axe = ItemCatalog.Get(ItemIds.Axe);
                Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, axe.Price * 3), Is.True);
                yield return null;
                stock = shop.GetComponentInChildren<UiItemView>().GetComponent<Button>();
                Assert.That(stock.IsInteractable(), Is.True);

                stock.onClick.Invoke();
                Assert.That(game.State.Inventory.Count(ItemIds.Axe), Is.EqualTo(1));
                Assert.That(TrailStartsAt(seller.transform), Is.True);
                Assert.That(game.Hud.IsHoldingItem, Is.False);
                Assert.That(game.Hud.HasQuantityPrompt, Is.False);
                yield return null;
                stock = shop.GetComponentInChildren<UiItemView>().GetComponent<Button>();
                Vector2 buyClick = ScreenCenter((RectTransform)stock.transform);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { position = buyClick });
                yield return null;
                shop.GetComponentInChildren<UiItemView>().GetComponent<Button>().onClick.Invoke();
                Assert.That(game.Hud.HasQuantityPrompt, Is.True);
                VerifyPopupPosition(prompt.Rect, buyClick);
                Assert.That(inventoryInput.blocksRaycasts, Is.False);
                FindButton(prompt, "구입").onClick.Invoke();
                Assert.That(TrailStartsAt(seller.transform), Is.True);
                Assert.That(game.Hud.IsHoldingItem, Is.True);
                Assert.That(game.State.Inventory.Count(ItemIds.Axe), Is.EqualTo(1));
                Assert.That(game.State.CursorItem.ItemId, Is.EqualTo(ItemIds.Axe));
                game.Hud.ClickEquipment(EquipmentSlot.MainHand, buyClick);
                Assert.That(game.State.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Axe));
                Assert.That(game.Hud.IsHoldingItem, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator DialoguePagesAcceptInputAndJobDetailsStayAboveTheConversation()
        {
            var merchant = game.FindInteraction(VillageRole.Merchant);
            var greeting = merchant.Definition.Dialogue.Topics.Single(topic => topic.action == DialogueAction.Greeting);
            string original = greeting.text;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                greeting.text = string.Join("\n", Enumerable.Range(1, 60).Select(line => $"대화 {line}"));
                game.Hud.OpenDialogue(merchant);
                var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
                yield return null;
                var body = dialogue.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Dialogue");
                var next = dialogue.GetComponentsInChildren<Button>(true)
                    .Single(button => button.GetComponentInChildren<TMP_Text>(true)?.text == "다음");
                Assert.That(body.textInfo.pageCount, Is.GreaterThanOrEqualTo(3));
                Assert.That(body.pageToDisplay, Is.EqualTo(1));
                Assert.That(next.gameObject.activeInHierarchy, Is.False);
                Assert.That(dialogue.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "거래하기" || text.text == "대화 끝내기"), Is.False);
                game.Hud.CloseWindow("conversation");
                Assert.That(game.Hud.IsSpeakingWith(merchant), Is.True);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                Assert.That(body.pageToDisplay, Is.EqualTo(1));
                Assert.That(body.maxVisibleCharacters, Is.GreaterThanOrEqualTo(body.textInfo.pageInfo[0].lastCharacterIndex + 1));
                Assert.That(next.gameObject.activeInHierarchy, Is.True);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
                yield return null;
                Assert.That(body.pageToDisplay, Is.EqualTo(2));
                Assert.That(next.gameObject.activeInHierarchy, Is.False);
                Assert.That(game.Hud.IsChatTyping, Is.False);
                yield return Until(() => next.gameObject.activeInHierarchy, 6f);
                Assert.That(body.maxVisibleCharacters, Is.GreaterThanOrEqualTo(body.textInfo.pageInfo[1].lastCharacterIndex + 1));
                next.onClick.Invoke();
                Assert.That(body.pageToDisplay, Is.EqualTo(3));
                Assert.That(next.gameObject.activeInHierarchy, Is.False);

                game.Hud.OpenDialogue(game.FindInteraction(VillageRole.Farmer));
                FindButton(dialogue, "아르바이트").onClick.Invoke();
                yield return null;
                var card = (RectTransform)dialogue.transform.Find("Opening content/Part-time job information");
                Assert.That(card.gameObject.activeInHierarchy, Is.True);
                Assert.That(card.anchoredPosition.y, Is.GreaterThan(0f));
                Assert.That(body.text, Does.Not.Contain("Gold"));
                var details = card.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Job details");
                Assert.That(details.text, Does.Contain("Gold").And.Contain("접수 중"));
                var leave = FindButton(dialogue, "대화 끝내기");
                Assert.That(leave.transform.GetSiblingIndex(), Is.Zero);
                FindButton(dialogue, "일을 맡는다").onClick.Invoke();
                Assert.That(game.State.Job, Is.EqualTo(JobStatus.Active));
                Assert.That(body.text, Does.Contain("계약서를 챙겨 가"));
                Assert.That(card.gameObject.activeSelf, Is.False);
                Assert.That(leave.transform.parent.GetComponentsInChildren<Button>(), Is.EqualTo(new[] { leave }));
                leave.onClick.Invoke();
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
            }
            finally
            {
                greeting.text = original;
                InputSystem.RemoveDevice(keyboard);
            }
        }

        private void VerifyPopupPosition(RectTransform popup, Vector2 screen)
        {
            var parent = game.Hud.CanvasRect;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var click);
            Vector2 origin = popup.localPosition;
            Vector2 min = origin + popup.rect.min;
            Vector2 max = origin + popup.rect.max;
            var nearest = new Vector2(Mathf.Clamp(click.x, min.x, max.x), Mathf.Clamp(click.y, min.y, max.y));
            Assert.That(Vector2.Distance(click, nearest), Is.LessThan(16f));
            Assert.That(min.x, Is.GreaterThanOrEqualTo(parent.rect.xMin - .05f));
            Assert.That(min.y, Is.GreaterThanOrEqualTo(parent.rect.yMin - .05f));
            Assert.That(max.x, Is.LessThanOrEqualTo(parent.rect.xMax + .05f));
            Assert.That(max.y, Is.LessThanOrEqualTo(parent.rect.yMax + .05f));
        }

        [UnityTest]
        public IEnumerator ClosingInventoryAlsoClosesTradeWhileClosingTradeKeepsTheBagOpen()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var merchant = game.FindInteraction(VillageRole.Merchant);
                var quests = game.Hud.OpenWindow("quests");
                yield return OpenTradeThroughDialogue(merchant);
                Assert.That(game.Hud.IsShopOpen, Is.True);
                Assert.That(game.Hud.InventoryOpen, Is.True);
                Assert.That(quests.gameObject.activeSelf, Is.True);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(game.Hud.IsShopOpen, Is.False);
                Assert.That(game.Hud.InventoryOpen, Is.True);
                Assert.That(quests.gameObject.activeSelf, Is.True);

                yield return OpenTradeThroughDialogue(merchant);
                var inventory = UnityEngine.Object.FindFirstObjectByType<InventoryWindowView>();
                FindButton(inventory.GetComponentInParent<JournalWindowView>(), "닫기").onClick.Invoke();
                Assert.That(game.Hud.InventoryOpen, Is.False);
                Assert.That(game.Hud.IsShopOpen, Is.False);
                game.Worker.CommandMove(NearbyDestination(direct: true));
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(quests.IsOpen, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator EscapeClosesWindowsBeforeCancelingAVisibleSkillAndOtherwiseOpensTheMenu()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var player = game.Worker;
                var agent = player.GetComponent<NavMeshAgent>();
                var map = game.Hud.OpenWindow("map");
                player.CommandMove(NearbyDestination(8f, direct: true));
                yield return Until(() => agent.hasPath, 1f);
                Vector3 destination = agent.destination;

                yield return TapEscape();
                Assert.That(map.IsOpen, Is.False);
                Assert.That(player.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(agent.destination, Is.EqualTo(destination));
                Assert.That(game.Hud.GetComponentInChildren<SystemWindowView>(), Is.Null);

                yield return TapEscape();
                var menu = game.Hud.GetComponentInChildren<JournalWindowView>();
                Assert.That(menu, Is.SameAs(map));
                Assert.That(menu.Selected, Is.EqualTo(JournalWindowView.Tab.System));
                Assert.That(menu.IsOpen, Is.True);
                Assert.That(player.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(agent.destination, Is.EqualTo(destination));
                yield return TapEscape();
                Assert.That(menu.IsOpen, Is.False);

                game.Hud.OpenDialogue(game.FindInteraction(VillageRole.Farmer));
                var dialogue = game.Hud.GetComponentInChildren<ConversationWindowView>();
                FindButton(dialogue, "대화하기").onClick.Invoke();
                FindButton(dialogue, "안부 묻기").onClick.Invoke();
                Assert.That(dialogue.CanLeave, Is.False);
                yield return TapEscape();
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(menu.IsOpen, Is.False);

                var crop = PotatoCrops[0];
                Assert.That(NavMesh.SamplePosition(crop.transform.position + Vector3.right * .9f, out var stand, .5f, NavMesh.AllAreas), Is.True);
                Assert.That(player.WarpTo(stand.position), Is.True);
                player.CommandHarvest(crop);
                yield return Until(() => player.ActiveCrop == crop && player.DisplayedWorkSkill.HasValue, 2f);
                int remaining = crop.Remaining;
                game.Hud.OpenWindow("map");
                yield return TapEscape();
                Assert.That(map.IsOpen, Is.False);
                Assert.That(player.ActiveCrop, Is.SameAs(crop));

                yield return TapEscape();
                Assert.That(player.Action, Is.EqualTo(WorkerAction.Idle));
                Assert.That(player.DisplayedWorkSkill, Is.Null);
                Assert.That(crop.Remaining, Is.EqualTo(remaining));
                Assert.That(menu.IsOpen, Is.False);

                yield return TapEscape();
                Assert.That(menu.IsOpen, Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }

            IEnumerator TapEscape()
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ClockFormatSettingUpdatesTheHudWithoutChangingGameTime()
        {
            const string key = SettingsWindowView.Clock24HourKey;
            bool hadValue = PlayerPrefs.HasKey(key);
            int old = PlayerPrefs.GetInt(key, 0);
            try
            {
                PlayerPrefs.DeleteKey(key);
                var world = game.State.ExportWorld();
                world.minute = 1000;
                game.State.ApplyWorld(world);
                yield return null;
                var clock = game.Hud.GetComponentInChildren<VillageClockView>();
                Assert.That(clock.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "PM 04:40"), Is.True);
                var menu = game.Hud.OpenWindow("settings");
                var settings = menu.GetComponentInChildren<SettingsWindowView>();
                Assert.That(settings.transform.localScale, Is.EqualTo(Vector3.one));
                var sample = settings.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Settings example");
                Assert.That(sample.text, Does.Contain("PM 09:30"));
                Assert.That(FindButton(settings, "12시간제").interactable, Is.True);
                FindButton(settings, "24시간제").onClick.Invoke();
                yield return null;
                Assert.That(PlayerPrefs.GetInt(key), Is.EqualTo(1));
                Assert.That(sample.text, Does.Contain("21:30"));
                Assert.That(clock.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "16:40"), Is.True);
                Assert.That(game.State.Minute, Is.EqualTo(1000f).Within(5f));
            }
            finally
            {
                if (hadValue) PlayerPrefs.SetInt(key, old); else PlayerPrefs.DeleteKey(key);
            }
        }

        [UnityTest]
        public IEnumerator AClosingWindowCanReopenAndRestoresItsInputAndAppearance()
        {
            var settings = game.Hud.OpenWindow("settings");
            var artwork = settings.transform.Find("Journal artwork").GetComponent<CanvasGroup>();
            yield return Until(() => artwork.alpha == 1f, 1f);
            Vector2 position = settings.Rect.anchoredPosition;
            game.Hud.CloseWindow("settings");
            var controls = settings.GetComponent<CanvasGroup>();
            Assert.That(settings.gameObject.activeSelf, Is.True);
            Assert.That(controls.blocksRaycasts, Is.False);
            Assert.That(controls.interactable, Is.False);

            game.Hud.ToggleWindow("settings");
            Assert.That(settings.gameObject.activeSelf, Is.True);
            Assert.That(controls.blocksRaycasts, Is.True);
            Assert.That(controls.interactable, Is.True);
            Assert.That(controls.alpha, Is.EqualTo(1f));
            Assert.That(settings.Rect.anchoredPosition, Is.EqualTo(position));

            game.Hud.CloseWindow("settings");
            yield return Until(() => !settings.gameObject.activeSelf, 1f);
            Assert.That(controls.alpha, Is.EqualTo(1f));
            Assert.That(controls.blocksRaycasts, Is.True);
        }

        [UnityTest]
        public IEnumerator JournalArtAndQuitConfirmationKeepTheCurrentPage()
        {
            var journal = (JournalWindowView)game.Hud.OpenWindow("character");
            yield return null;
            var tabs = new[] { JournalWindowView.Tab.Character, JournalWindowView.Tab.Inventory, JournalWindowView.Tab.Map,
                JournalWindowView.Tab.Progress, JournalWindowView.Tab.Recipes, JournalWindowView.Tab.Neighbours, JournalWindowView.Tab.System };
            var pictures = new[] { "Training", "Supplies", "Trail", "Moon", "Kitchen", "Village", "Camp" };
            for (int i = 0; i < tabs.Length; i++)
            {
                journal.Select(tabs[i]);
                Assert.That(journal.GetComponentsInChildren<Image>().Any(image => image.sprite != null &&
                    image.sprite.name == pictures[i] && !image.raycastTarget), Is.True, pictures[i]);
            }
            var settings = journal.GetComponentInChildren<SettingsWindowView>();
            FindButton(settings, "오디오").onClick.Invoke();
            var quit = FindButton(journal, "게임 종료");
            quit.onClick.Invoke();
            Assert.That(journal.Confirmation.Visible, Is.True);
            Assert.That(quit.IsInteractable(), Is.False);
            Assert.That(FindButton(journal, "저장하고 게임 종료").IsInteractable(), Is.True);
            journal.Cycle(1, false);
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.System));
            FindButton(journal, "취소").onClick.Invoke();
            Assert.That(journal.Confirmation.Visible, Is.False);
            Assert.That(quit.IsInteractable(), Is.True);
            Assert.That(settings.GetComponentsInChildren<PreferenceRowView>().Length, Is.EqualTo(7));
        }

        [UnityTest]
        public IEnumerator SystemMenuLoadsTheLastSoloSaveAfterConfirmation()
        {
            var menu = game.Hud.OpenWindow("system");
            menu.Refresh();
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 3), Is.True);
            FindButton(menu, "저장").onClick.Invoke();
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 4), Is.True);
            var load = FindButton(menu, "불러오기");
            Assert.That(load.interactable, Is.True);
            load.onClick.Invoke();
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(7));
            FindButton(menu, "취소").onClick.Invoke();
            load.onClick.Invoke();
            var previous = game;
            menu.GetComponentsInChildren<Button>().Single(button => button.name == "Confirm load").onClick.Invoke();
            Assert.That(previous.IsWorldTransitioning, Is.True);
            yield return Until(() => previous == null, 10f);
            game = UnityEngine.Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(game, Is.Not.Null);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator ControllerBumpersChangeMainTabsAndTriggersOnlyCycleJournalPages()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                game.Hud.OpenWindow("inventory");
                var journal = game.Hud.GetComponentInChildren<JournalWindowView>();
                yield return new WaitForSecondsRealtime(.35f);
                InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
                yield return null;
                Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Inventory));
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.RightShoulder));
                yield return Until(() => journal.Selected == JournalWindowView.Tab.Map, 1f);
                InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
                yield return Until(() => journal.Selected == JournalWindowView.Tab.Progress, 1f);
                InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1 });
                yield return Until(() => journal.Selected == JournalWindowView.Tab.Map, 1f);
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.LeftShoulder));
                yield return Until(() => journal.Selected == JournalWindowView.Tab.Inventory, 1f);
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East));
                yield return Until(() => !journal.IsOpen, 1f);
            }
            finally { InputSystem.RemoveDevice(pad); }
        }

        [UnityTest]
        public IEnumerator HandDropPreviewsAndEquipsTheAuthoredHand()
        {
            var state = game.State;
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            var axe = state.Inventory.Entries.Last(i => i.ItemId == ItemIds.Axe);
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            yield return new WaitForSecondsRealtime(.4f);
            var slots = inventory.GetComponentsInChildren<EquipmentSlotPointer>();
            var hand = slots.Single(s => s.Slot == EquipmentSlot.MainHand);
            var other = slots.Single(s => s.Slot == EquipmentSlot.OffHand);
            Assert.That(other.GetComponentInChildren<TMP_Text>().color.a, Is.EqualTo(1));
            game.Hud.BeginItemDrag(axe.Id, Center(other.transform));
            yield return null;
            var destination = inventory.transform.Find("Equip here");
            Assert.That(destination.gameObject.activeInHierarchy, Is.True);
            Assert.That(Vector2.Distance(destination.position, Center(hand.transform)), Is.LessThan(1));
            game.Hud.ClickEquipment(EquipmentSlot.OffHand, Center(other.transform));
            Assert.That(state.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Axe));
            Assert.That(game.Hud.IsHoldingItem, Is.False);
            yield return null;
            Assert.That(destination.gameObject.activeSelf, Is.False);
            game.Hud.ShowItemTooltip(ItemIds.Axe, Center(hand.transform));
            var tooltip = game.Hud.GetComponentInChildren<ItemTooltipView>();
            Assert.That(tooltip.transform.Find("Body/Icon frame").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(tooltip.transform.Find("Body/Rarity").GetComponent<TMP_Text>().text, Is.Not.Empty);
            Assert.That(tooltip.GetComponentsInChildren<TMP_Text>().Count(t => t.name == "Stat"), Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator InventorySharesTheJournalAndOnlyRendersAPreviewWhileSelected()
        {
            var inventory = (InventoryWindowView)game.Hud.OpenWindow("inventory");
            var journal = inventory.GetComponentInParent<JournalWindowView>();
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Inventory));
            Assert.That(inventory.IsFloating, Is.False);
            var portrait = journal.GetComponentInChildren<EquipmentMirror>();
            Assert.That(portrait, Is.Not.Null);
            Assert.That(portrait.GetComponent<UiHoverHint>(), Is.Null);
            Assert.That(portrait.transform.Find("Rotation hint"), Is.Not.Null);
            Assert.That(journal.GetComponentInChildren<NpcPortrait>(), Is.Null);
            Assert.That(journal.Rect.rect.height, Is.LessThan(450));
            yield return null;
            var camera = GameObject.Find("Equipment portrait").GetComponent<Camera>();
            var preview = journal.GetComponentsInChildren<RawImage>().Single(i => i.name == "Equipped character");
            Assert.That(camera.targetTexture, Is.SameAs(preview.texture));
            Assert.That(camera.orthographic, Is.True);
            var mannequin = camera.transform.parent.Find("Standing mannequin");
            Assert.That(mannequin.GetComponentInChildren<Animator>(), Is.Not.Null);
            float playerYaw = game.PlayerActor.transform.eulerAngles.y;
            portrait.Rotate(90);
            Assert.That(mannequin.localEulerAngles.y, Is.EqualTo(90).Within(.1f));
            Assert.That(game.PlayerActor.transform.eulerAngles.y, Is.EqualTo(playerYaw).Within(.1f));
            Assert.That(preview.texture, Is.Not.Null);
            yield return null;
            Assert.That(game.Hud.OpenWindow("skills"), Is.SameAs(journal));
            Assert.That(game.Hud.InventoryOpen, Is.False);
            Assert.That(portrait.isActiveAndEnabled, Is.False);
            Assert.That(camera.isActiveAndEnabled, Is.False);
            journal.Cycle(1, false);
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Inventory));
            journal.Cycle(1, false);
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Map));
            journal.Cycle(-1, true);
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Neighbours));
            journal.Cycle(1, false);
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.System));
            journal.Cycle(-1, false);
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Neighbours));
            Assert.That(game.Hud.OpenWindow("inventory"), Is.SameAs(inventory));
            Assert.That(portrait.isActiveAndEnabled, Is.True);
            game.Hud.CloseWindow("inventory");
            Assert.That(game.Hud.InventoryOpen, Is.False);
            yield return Until(() => !portrait.isActiveAndEnabled, 1f);
        }

        [UnityTest]
        public IEnumerator ControlGuideShowsPhysicalDirectionsAndIndependentKeyPresses()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return null;
                var guide = game.Hud.transform.Find("Normal HUD/Available controls");
                Assert.That(guide, Is.Not.Null);
                RectTransform KeyFace(string direction) => (RectTransform)guide.GetComponentsInChildren<TMP_Text>()
                    .Single(t => t.name == "Binding" && t.text == GameplayBindings.MovementKey(direction)).transform.parent;
                var up = KeyFace("up");
                var down = KeyFace("down");
                var left = KeyFace("left");
                var right = KeyFace("right");
                Assert.That(up.anchoredPosition.x, Is.EqualTo(down.anchoredPosition.x));
                Assert.That(up.anchoredPosition.y, Is.GreaterThan(down.anchoredPosition.y));
                Assert.That(left.anchoredPosition.x, Is.LessThan(down.anchoredPosition.x));
                Assert.That(down.anchoredPosition.x, Is.LessThan(right.anchoredPosition.x));
                Assert.That(up.GetComponent<Image>().type, Is.EqualTo(Image.Type.Sliced));
                float height = up.rect.height;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.D));
                yield return null;
                yield return null;
                Assert.That(KeyFace("up").rect.height, Is.LessThan(height));
                Assert.That(KeyFace("right").rect.height, Is.LessThan(height));
                Assert.That(KeyFace("left").rect.height, Is.EqualTo(height));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return null;
                yield return null;
                Assert.That(KeyFace("up").rect.height, Is.EqualTo(height));
                Assert.That(KeyFace("right").rect.height, Is.LessThan(height));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator JournalNavigationKeepsTabsStillAndConsumesMovementKeys()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var menu = (JournalWindowView)game.Hud.OpenWindow("character");
                yield return new WaitForSecondsRealtime(.35f);
                var tabs = menu.transform.Find("Journal artwork/Main tabs");
                var close = menu.transform.Find("Journal artwork/Close journal");
                Vector2 home = Center(tabs), closeHome = Center(close);
                Assert.That(tabs.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "Q"), Is.True);
                var sheet = menu.GetComponentInChildren<CharacterWindowView>();
                float prior = float.PositiveInfinity;
                foreach (string name in new[] { "Strength", "Dexterity", "Knowledge", "Grit", "Digestion" })
                {
                    var plus = sheet.transform.Find("Body/" + name).GetComponent<Button>();
                    Assert.That(plus.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("+1"));
                    Assert.That(plus.interactable, Is.EqualTo(game.State.AttributePoints > 0));
                    Assert.That(plus.transform.position.y, Is.LessThan(prior));
                    prior = plus.transform.position.y;
                }
                Assert.That(menu.GetComponentsInChildren<Image>().Single(i => i.name == "Ability icon").sprite, Is.Not.Null);
                var start = game.Worker.StandingPosition;
                yield return Press(Key.E, JournalWindowView.Tab.Inventory);
                yield return Press(Key.E, JournalWindowView.Tab.Map);
                yield return Press(Key.D, JournalWindowView.Tab.Progress);
                yield return Press(Key.A, JournalWindowView.Tab.Map);
                yield return Press(Key.Q, JournalWindowView.Tab.Inventory);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.D));
                yield return new WaitForSecondsRealtime(.15f);
                Assert.That(Vector3.Distance(game.Worker.StandingPosition, start), Is.LessThan(.05f));
                game.Hud.CloseWindow("inventory");
                yield return Until(() => game.Worker.Action == WorkerAction.Moving, 1f);

                IEnumerator Press(Key key, JournalWindowView.Tab target)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    yield return null;
                    Assert.That(menu.Selected, Is.EqualTo(target));
                    Assert.That(Vector2.Distance(home, Center(tabs)), Is.LessThan(.1f));
                    Assert.That(Vector2.Distance(closeHome, Center(close)), Is.LessThan(.1f));
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator TheMinimapHasExactlyThreeZoomLevelsAndKeepsCuesAndMapClicksAligned()
        {
            var mini = game.Hud.GetComponentInChildren<VillageMapView>();
            var header = mini.transform;
            var plus = header.Find("Minimap zoom in").GetComponent<Button>();
            var minus = header.Find("Minimap zoom out").GetComponent<Button>();
            var image = mini.GetComponentInChildren<RawImage>();
            var full = game.Hud.OpenWindow("map").GetComponentInChildren<VillageMapView>();
            yield return null;
            Vector2 originalSize = image.rectTransform.rect.size;
            Assert.That(mini.ZoomLevel, Is.Zero);
            Rect local = image.uvRect;
            Assert.That(local.width * game.MapBounds.width, Is.LessThanOrEqualTo(56.01f));

            plus.onClick.Invoke();
            Assert.That(mini.ZoomLevel, Is.EqualTo(1));
            Assert.That(plus.interactable, Is.False);
            plus.onClick.Invoke();
            Assert.That(mini.ZoomLevel, Is.EqualTo(1));
            Rect crop = image.uvRect;
            Assert.That(crop.width, Is.LessThan(local.width));
            Assert.That(crop.xMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(crop.xMax, Is.LessThanOrEqualTo(1.0001f));
            Assert.That(full.GetComponentInChildren<RawImage>().uvRect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Canvas.ForceUpdateCanvases();
            var imageRect = image.rectTransform;
            var screen = RectTransformUtility.WorldToScreenPoint(null, imageRect.TransformPoint(imageRect.rect.center));
            Assert.That(mini.TryGetMapPoint(screen, null, out var mapped), Is.True);
            Assert.That(Vector2.Distance(mapped, crop.center), Is.LessThan(.001f));

            var target = new GameObject("Zoomed out-of-view map target");
            try
            {
                var area = game.MapBounds;
                var outside = new Vector2(crop.center.x < .5f ? .87f : .13f, crop.center.y < .5f ? .87f : .13f);
                var world = area.min + Vector2.Scale(outside, area.size);
                target.transform.position = game.SurfacePosition(world.x, world.y);
                mini.ShowJobLocation(null, target.transform);
                Assert.That(mini.transform.Find("Job location/Direction arrow").gameObject.activeSelf, Is.True);
                minus.onClick.Invoke();
                Assert.That(mini.ZoomLevel, Is.Zero);
                Assert.That(image.uvRect, Is.EqualTo(local));
                Assert.That(mini.transform.Find("Job location/Direction arrow").gameObject.activeSelf, Is.EqualTo(!local.Contains(outside)));
                minus.onClick.Invoke();
                Assert.That(mini.ZoomLevel, Is.EqualTo(-1));
                Assert.That(minus.interactable, Is.False);
                Assert.That(image.uvRect.width, Is.GreaterThan(local.width));
                Assert.That(image.uvRect.width * area.width, Is.LessThanOrEqualTo(112.01f));
                minus.onClick.Invoke();
                Assert.That(mini.ZoomLevel, Is.EqualTo(-1));
                plus.onClick.Invoke();
                Assert.That(image.rectTransform.rect.size, Is.EqualTo(originalSize));
            }
            finally
            {
                mini.ClearJobLocation(null);
                UnityEngine.Object.Destroy(target);
            }
        }

        [UnityTest]
        public IEnumerator BothMapsUseTheRegionAndUpdateWhenItsTerrainChanges()
        {
            var region = game.MapRegion;
            var miniMap = game.Hud.GetComponentInChildren<VillageMapView>();
            var window = game.Hud.OpenWindow("map");
            yield return null;

            var miniImage = miniMap.GetComponentInChildren<RawImage>();
            var fullImage = window.GetComponentInChildren<VillageMapView>().GetComponentInChildren<RawImage>();
            Assert.That(miniImage.texture, Is.TypeOf<Texture2D>());
            Assert.That(fullImage.texture, Is.SameAs(miniImage.texture));
            Assert.That(fullImage.color, Is.EqualTo(miniImage.color));
            Assert.That(fullImage.uvRect, Is.EqualTo(new Rect(0f, 0f, 1f, 1f)));
            Assert.That(miniImage.uvRect.Contains(region.WorldToMap(game.Worker.StandingPosition)), Is.True);
            var localSize = Vector2.Scale(miniImage.uvRect.size, region.WorldBounds.size);
            Assert.That(Mathf.Max(localSize.x, localSize.y), Is.LessThanOrEqualTo(56.01f));
            Assert.That(miniImage.rectTransform.rect.width / miniImage.rectTransform.rect.height,
                Is.EqualTo(localSize.x / localSize.y).Within(.001f));
            var point = new Vector2(.35f, .66f);
            Vector2 location = region.MapToWorld(point);
            Assert.That(game.TryMapGround(point, out var hit), Is.True);
            Assert.That(hit.point.x, Is.EqualTo(location.x).Within(.01f));
            Assert.That(hit.point.z, Is.EqualTo(location.y).Within(.01f));
            Assert.That(Vector2.Distance(region.WorldToMap(hit.point), point), Is.LessThan(.001f));

            var footprints = new System.Collections.Generic.List<VillageMapFootprint>();
            game.CollectMapFootprints(footprints);
            Assert.That(footprints, Is.Not.Empty);
            Vector2 housePoint = region.WorldToMap(footprints[0].WorldCenter);
            var villageTexture = (Texture2D)miniImage.texture;
            int houseX = (int)(housePoint.x * villageTexture.width);
            int houseZ = (int)(housePoint.y * villageTexture.height);
            Color filled = villageTexture.GetPixel(houseX, houseZ);
            Assert.That(region.TerrainImage(game.GroundTerrain).GetPixel(houseX, houseZ), Is.Not.EqualTo(filled));

            // Use its own TerrainData so the authored scene can never be edited by this test.
            Rect bounds = region.WorldBounds;
            var data = new TerrainData
            {
                heightmapResolution = 33,
                alphamapResolution = 16,
                size = new Vector3(bounds.width + 8f, 30f, bounds.height + 8f),
                terrainLayers = game.GroundTerrain.terrainData.terrainLayers.Take(2).ToArray()
            };
            var sample = Terrain.CreateTerrainGameObject(data);
            sample.transform.position = new Vector3(bounds.xMin - 4f, 0f, bounds.yMin - 4f);
            try
            {
                var paint = new float[16, 16, 2];
                for (int z = 0; z < 16; z++)
                    for (int x = 0; x < 16; x++)
                        paint[z, x, 0] = 1f;
                data.SetAlphamaps(0, 0, paint);
                var texture = region.TerrainImage(sample.GetComponent<Terrain>());
                int column = texture.width / 2;
                int row = texture.height / 2;
                Color original = texture.GetPixel(column, row);

                for (int z = 0; z < 16; z++)
                    for (int x = 0; x < 16; x++)
                    {
                        paint[z, x, 0] = 0f;
                        paint[z, x, 1] = 1f;
                    }
                data.SetAlphamaps(0, 0, paint);
                Assert.That(region.TerrainImage(sample.GetComponent<Terrain>()), Is.SameAs(texture));
                Color painted = texture.GetPixel(column, row);
                Assert.That(painted, Is.Not.EqualTo(original));

                var heights = new float[33, 33];
                for (int z = 0; z < 33; z++)
                    for (int x = 0; x < 33; x++)
                        heights[z, x] = x / 32f;
                data.SetHeights(0, 0, heights);
                Assert.That(region.TerrainImage(sample.GetComponent<Terrain>()), Is.SameAs(texture));
                Assert.That(texture.GetPixel(column, row), Is.Not.EqualTo(painted));
            }
            finally
            {
                UnityEngine.Object.Destroy(sample);
                UnityEngine.Object.Destroy(data);
            }
        }

        [UnityTest]
        public IEnumerator JobSchedulesFollowTheClockAndHighlightTheWorkplaceOnEitherMap()
        {
            var miniMap = game.Hud.GetComponentInChildren<VillageMapView>();
            var miniSchedule = game.Hud.GetComponentInChildren<PartTimeScheduleView>();
            var names = game.Hud.GetComponentInChildren<PickupNames>();
            var normalHud = game.Hud.transform.Find("Normal HUD");
            Assert.That(normalHud.GetSiblingIndex(), Is.GreaterThan(names.transform.GetSiblingIndex()));
            Assert.That(miniSchedule.transform.IsChildOf(normalHud), Is.True);
            Assert.That(miniSchedule.HasUpcomingRows, Is.True);
            Assert.That(miniSchedule.GetComponent<Image>().enabled, Is.True);
            Assert.That(miniMap.transform.IsChildOf(normalHud), Is.True);

            var pointer = new PointerEventData(EventSystem.current);
            var miniRow = miniSchedule.GetComponentInChildren<PartTimeScheduleRowView>();
            miniRow.OnPointerEnter(pointer);
            var miniMarker = miniMap.transform.Find("Job location");
            Assert.That(miniMarker.gameObject.activeSelf, Is.True);
            miniRow.OnPointerExit(pointer);
            Assert.That(miniMarker.gameObject.activeSelf, Is.False);

            var map = game.Hud.OpenWindow("map");
            Assert.That(map.GetComponentInChildren<VillageClockView>(), Is.Not.Null);
            var hours = map.GetComponentsInChildren<TMP_Text>().Where(label => label.name == "Job hours").ToArray();
            Assert.That(hours.Length, Is.EqualTo(1));
            var schedule = map.GetComponentInChildren<PartTimeScheduleView>();
            var date = schedule.transform.Find("Schedule date").GetComponent<TMP_Text>();
            var previousDay = schedule.transform.Find("Previous schedule day").GetComponent<Button>();
            var nextDay = schedule.transform.Find("Next schedule day").GetComponent<Button>();
            Assert.That(date.text, Is.EqualTo(VillageClockView.DateLabel(game.State.Rules.Calendar, game.State.Day)));
            Assert.That(previousDay.interactable, Is.False);
            for (int day = 1; day <= SeasonalCalendarRules.BrightDays; day++)
            {
                nextDay.onClick.Invoke();
                Assert.That(date.text, Is.EqualTo(VillageClockView.DateLabel(game.State.Rules.Calendar, game.State.Day + day)));
            }
            Assert.That(nextDay.interactable, Is.False);
            for (int day = 1; day <= SeasonalCalendarRules.BrightDays; day++)
                previousDay.onClick.Invoke();
            Assert.That(previousDay.interactable, Is.False);
            var fullRow = map.GetComponentInChildren<PartTimeScheduleRowView>();
            var fullMarker = map.GetComponentInChildren<VillageMapView>().transform.Find("Job location");
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var workplace = farmer.transform;
            var guide = game.Hud.GetComponentInChildren<GroundTrackingGuide>();
            Vector3 position = workplace.position;
            var routine = farmer.Routine;
            var workerAgent = farmer.GetComponent<NavMeshAgent>();
            routine.enabled = false;
            workerAgent.enabled = false;
            try
            {
                workplace.position += Vector3.right * 300f;
                fullRow.OnPointerEnter(pointer);
                Assert.That(fullMarker.gameObject.activeSelf, Is.True);
                Assert.That(fullMarker.Find("Direction arrow").gameObject.activeSelf, Is.True);
                Assert.That(miniMarker.gameObject.activeSelf, Is.False);
                fullRow.OnPointerExit(pointer);
                Assert.That(fullMarker.gameObject.activeSelf, Is.False);

                fullRow.OnPointerClick(pointer);
                yield return Until(() => miniMarker.gameObject.activeSelf && fullMarker.gameObject.activeSelf, 2f);
                Assert.That(miniMarker.Find("Direction arrow").gameObject.activeSelf, Is.True);
                Assert.That(guide.Visible, Is.True);
                var ground = GameObject.Find("Ground tracking guide").GetComponent<MeshRenderer>();
                Assert.That(ground.GetComponentInParent<Canvas>(), Is.Null);
                Assert.That(ground.sharedMaterial.color.a, Is.LessThan(1f));
                Vector3 direction = Vector3.ProjectOnPlane(workplace.position - game.Worker.StandingPosition, Vector3.up).normalized;
                Assert.That(Vector3.Distance(guide.Direction, direction), Is.LessThan(.001f));
                Vector3 right = Vector3.ProjectOnPlane(game.WorldCamera.transform.right, Vector3.up).normalized;
                workplace.position = game.Worker.StandingPosition + right;
                yield return null;
                yield return null;
                var nameplate = names.GetComponentsInChildren<WorldNameplateView>().Single(view => view.Subject == farmer);
                Assert.That(nameplate.transform.Find("Tracking left").gameObject.activeInHierarchy, Is.True);
                Assert.That(nameplate.transform.Find("Tracking right").gameObject.activeInHierarchy, Is.True);
                Assert.That(Vector3.Distance(guide.Direction, right), Is.LessThan(.001f));
                Assert.That(fullMarker.gameObject.activeSelf, Is.True);
                fullRow.transform.Find("Job tracking").GetComponent<Button>().onClick.Invoke();
                yield return Until(() => !miniMarker.gameObject.activeSelf && !fullMarker.gameObject.activeSelf, 2f);
                Assert.That(guide.Visible, Is.False);
                Assert.That(nameplate.transform.Find("Tracking left").gameObject.activeSelf, Is.False);
                fullRow.transform.Find("Job tracking").GetComponent<Button>().onClick.Invoke();
                yield return Until(() => guide.Visible, 2f);
            }
            finally
            {
                workplace.position = position;
                workerAgent.enabled = true;
                routine.enabled = true;
            }

            var state = game.State;
            state.AdvanceTime((state.Rules.JobEnd - state.Minute + 10) / state.Rules.MinutesPerSecond);
            yield return Until(() => !guide.Visible && !miniMarker.gameObject.activeSelf && !fullMarker.gameObject.activeSelf, 2f);
            Assert.That(game.Hud.Jobs.IsPinned(game.Hud.Jobs.Jobs.Single(job => job.Id == state.Rules.JobId)), Is.True);
            yield return Until(() => !miniRow.gameObject.activeInHierarchy, 1f);
            Assert.That(miniSchedule.transform.Find("Empty schedule").gameObject.activeInHierarchy, Is.False);
            Assert.That(fullRow.GetComponentsInChildren<TMP_Text>().Single(label => label.name == "Job status").text,
                Is.EqualTo("예정"));
        }

        [UnityTest]
        public IEnumerator HudHeadersReserveOneLineForTitlesAndKeepActionsAtTheRightEdge()
        {
            var normal = game.Hud.transform.Find("Normal HUD");
            var mini = normal.Find("Mini map");
            var tracker = (RectTransform)mini.Find("Quest progress");
            var clock = normal.Find("Clock and date");
            yield return null;
            Canvas.ForceUpdateCanvases();
            foreach (Transform panel in new[] { normal.Find("Character status"), mini, tracker, clock })
            {
                var header = (RectTransform)panel.Find("Header");
                var title = header.GetChild(0).GetComponent<TMP_Text>();
                Assert.That(header.rect.height, Is.EqualTo(40f).Within(.01f), panel.name);
                Assert.That(title.horizontalAlignment, Is.EqualTo(panel == tracker ? HorizontalAlignmentOptions.Center : HorizontalAlignmentOptions.Left), panel.name);
                Assert.That(title.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap), panel.name);
                var overflow = panel == clock ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
                Assert.That(title.overflowMode, Is.EqualTo(overflow), panel.name);
                Assert.That(title.rectTransform.rect.width, Is.GreaterThan(100f), panel.name);

                float edge = header.rect.xMin + 12f;
                foreach (RectTransform child in header)
                {
                    var center = header.InverseTransformPoint(child.TransformPoint(child.rect.center));
                    Assert.That(center.x - child.rect.width * .5f, Is.EqualTo(edge).Within(.01f), child.name);
                    Assert.That(center.y, Is.EqualTo(header.rect.yMax - 21f).Within(.01f), child.name);
                    if (child != title.rectTransform)
                    {
                        Assert.That(child.GetComponent<Button>(), Is.Not.Null, child.name);
                        Assert.That(child.rect.size, Is.EqualTo(new Vector2(28, 28)), child.name);
                    }
                    edge = center.x + child.rect.width * .5f + 6f;
                }
                Assert.That(edge - 6f, Is.EqualTo(header.rect.xMax - 12f).Within(.01f), panel.name);
            }
            Assert.That(tracker.rect.width, Is.EqualTo(((RectTransform)mini).rect.width));
            var cells = tracker.GetComponentsInChildren<QuestProgressCellView>();
            Assert.That(cells, Is.Not.Empty);
            float bodyHeight = cells.Sum(cell => ((RectTransform)cell.transform).rect.height);
            Assert.That(tracker.rect.height, Is.EqualTo(40f + bodyHeight + 4f).Within(.01f));
        }

        [UnityTest]
        public IEnumerator TheMenuRailOpensTheCorrectJournalPages()
        {
            var normal = game.Hud.transform.Find("Normal HUD");
            var mini = normal.Find("Mini map");
            var trackerHeader = mini.Find("Quest progress/Header");
            var rail = normal.Find("Character status/Menu rail");
            Assert.That(rail.childCount, Is.EqualTo(5));
            Assert.That(normal.Find("System bar"), Is.Null);
            var questTitle = trackerHeader.Find("Quest progress title").GetComponent<TMP_Text>();
            var journalButton = rail.Find("Journal button").GetComponent<Button>();
            var flyout = journalButton.transform.Find("Journal pages");
            Canvas.ForceUpdateCanvases();
            Assert.That(questTitle.text, Is.EqualTo("진행 중인 퀘스트"));
            var controls = new (Button Button, string Window)[]
            {
                (journalButton, "journal"),
                (rail.Find("System button").GetComponent<Button>(), "system"),
                (rail.Find("Skills button").GetComponent<Button>(), "skills"),
                (rail.Find("Character button").GetComponent<Button>(), "character")
            };
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(journalButton.transform) });
                yield return Until(() => flyout.gameObject.activeInHierarchy, 1f);
                Assert.That(flyout.GetComponentsInChildren<Button>(), Has.Length.EqualTo(4));
                var submenu = flyout.GetComponentsInChildren<Button>().Single(b => b.name == "세계 일지 · 달력");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(submenu.transform) });
                yield return null;
                Assert.That(flyout.gameObject.activeInHierarchy, Is.True);
                submenu.onClick.Invoke();
                var open = game.Hud.GetComponentInChildren<JournalWindowView>();
                Assert.That(open.Selected, Is.EqualTo(JournalWindowView.Tab.Progress));
                Assert.That(flyout.gameObject.activeSelf, Is.False);
                open.Select(JournalWindowView.Tab.Inventory);
                journalButton.onClick.Invoke();
                Assert.That(open.Selected, Is.EqualTo(JournalWindowView.Tab.Progress));
                open.Select(JournalWindowView.Tab.Map);
                game.Hud.CloseWindow("journal");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(rail.Find("Skills button")) });
                yield return Until(() => game.Hud.GetComponentInChildren<WorldTooltipView>()?.Label.text == $"스킬({GameplayBindings.PrimaryKey("Skills")})", 1f);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
            foreach (var (button, window) in controls)
            {
                var icon = button.transform.Find("Icon").GetComponent<Image>();
                Assert.That(icon.sprite, Is.Not.Null);
                var hint = button.GetComponent<UiHoverHint>();
                Assert.That(button.transform.Find("Key/Binding").GetComponent<TMP_Text>().text,
                    Is.EqualTo(GameplayBindings.PrimaryKey(hint.Action)));
                button.onClick.Invoke();
                Assert.That(JournalWindowView.TryTab(window, out var page), Is.True);
                var panel = game.Hud.GetComponentInChildren<JournalWindowView>();
                Assert.That(panel.Selected, Is.EqualTo(page));
                Assert.That(panel.IsOpen, Is.True);
                button.onClick.Invoke();
                Assert.That(panel.IsOpen, Is.False);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator UpcomingJobCardsSlideOnlyAtTheStartAndEndOfTheShift()
        {
            var view = game.Hud.GetComponentInChildren<PartTimeScheduleView>();
            var state = game.State;
            Assert.That(state.TrySleep(false), Is.True);
            yield return null;
            var upcoming = view.GetComponentInChildren<PartTimeScheduleRowView>();
            Assert.That(upcoming.GetComponent<CanvasGroup>().alpha, Is.LessThan(1f));
            state.AdvanceTime(5f / state.Rules.MinutesPerSecond);
            yield return null;
            Assert.That(upcoming.Rect.anchoredPosition.y, Is.Zero);

            Assert.That(state.TryWaitForWork(), Is.True);
            yield return Until(() => view.GetComponentsInChildren<PartTimeScheduleRowView>().Any(row => row != upcoming), 1f);
            var current = view.GetComponentsInChildren<PartTimeScheduleRowView>().Single(row => row != upcoming);
            Assert.That(current.Rect.anchoredPosition.y, Is.LessThan(0f));
            Assert.That(current.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            Assert.That(current.GetComponent<WindowTransition>().IsPlaying, Is.True);
            yield return Until(() => !upcoming.gameObject.activeSelf && current.Rect.anchoredPosition.y == 0f &&
                !current.GetComponent<WindowTransition>().IsPlaying, 1f);
            Assert.That(current.Rect.localScale, Is.EqualTo(Vector3.one));
            state.AdvanceTime(1f / state.Rules.MinutesPerSecond);
            yield return null;
            Assert.That(current.GetComponent<WindowTransition>().IsPlaying, Is.False);

            state.AdvanceTime((state.Rules.JobEnd - state.Minute + 1f) / state.Rules.MinutesPerSecond);
            yield return Until(() => current.Rect.anchoredPosition.y > 0f, 1f);
            yield return Until(() => !current.gameObject.activeSelf, 1f);
            Assert.That(view.transform.Find("Empty schedule").gameObject.activeInHierarchy, Is.False);
            var nextDate = view.GetComponentInChildren<PartTimeScheduleRowView>();
            Assert.That(nextDate, Is.Not.Null);
            Assert.That(nextDate.GetComponentsInChildren<TMP_Text>().Single(label => label.name == "Job status").text,
                Is.EqualTo("예정"));
        }

        [UnityTest]
        public IEnumerator QuestProgressShowsThreeQuestsAndSeparatesReportingFromDelivery()
        {
            var state = game.State;
            var tracker = game.Hud.GetComponentInChildren<QuestProgressView>();
            Assert.That(tracker.transform.parent.name, Is.EqualTo("Mini map"));
            Assert.That(tracker.GetComponentsInChildren<QuestProgressCellView>(true).Length, Is.EqualTo(3));
            Assert.That(state.TryAcceptJob(), Is.True);
            yield return null;
            Assert.That(VisibleTitles(), Is.EqualTo(new[] { state.Rules.IntroTitle, state.Rules.ExpansionTitle, state.Rules.JobTitle }));

            var introCard = tracker.GetComponentsInChildren<QuestProgressCellView>().Single(cell => cell.Page == VillageQuestPage.FirstWork);
            introCard.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            var introDetail = game.Hud.GetComponentInChildren<QuestDetailWindowView>();
            Assert.That(introDetail, Is.Not.Null);
            Assert.That(introDetail.GetComponentsInChildren<TMP_Text>().Any(label => label.text.StartsWith(state.Rules.IntroTitle)), Is.True);
            game.Hud.CloseWindow("questdetail");

            var quests = game.Hud.OpenWindow("quests");
            quests.Refresh();
            var introRow = quests.GetComponentsInChildren<QuestProgressCellView>().Single(row => row.Page == VillageQuestPage.FirstWork);
            var visibility = FindButton(introRow.transform.parent, "미니맵 아래에 이 퀘스트 표시");
            var check = visibility.transform.Find("Visibility checkbox/Check icon");
            Assert.That(check.gameObject.activeSelf, Is.True);
            visibility.onClick.Invoke();
            Assert.That(check.gameObject.activeSelf, Is.False);
            Assert.That(VisibleTitles(), Is.EqualTo(new[] { state.Rules.ExpansionTitle, state.Rules.JobTitle, "전설의 나무꾼 이야기" }));
            visibility.onClick.Invoke();
            Assert.That(check.gameObject.activeSelf, Is.True);
            Assert.That(VisibleTitles()[0], Is.EqualTo(state.Rules.IntroTitle));

            Assert.That(state.Inventory.TryAdd(state.Rules.JobItemId, state.JobRequirement), Is.True);
            yield return null;
            string readyTitle = state.Rules.JobTitle + " (완료)";
            var delivery = Objectives(readyTitle);
            var count = delivery.transform.parent.GetComponentsInChildren<TMP_Text>().Single(label => label.name == "Owned / required");
            Assert.That(count.text, Is.EqualTo($"({state.JobRequirement}/{state.JobRequirement})"));
            Assert.That(count.color.g, Is.GreaterThan(count.color.r));
            Assert.That(delivery.text, Does.EndWith("미라에게 납품"));

            Assert.That(state.TryDeliverJob(), Is.True);
            yield return null;
            string reportTitle = state.Rules.IntroTitle + " (완료)";
            Assert.That(Objectives(reportTitle).text, Is.EqualTo("미라에게 보고"));
            Assert.That(Objectives(readyTitle).gameObject.activeSelf, Is.False);
            Assert.That(state.TryClaimIntroQuest(), Is.True);
            yield return null;
            Assert.That(Objectives(reportTitle).gameObject.activeSelf, Is.False);

            string[] VisibleTitles() => tracker.GetComponentsInChildren<QuestProgressCellView>()
                .Select(cell => cell.transform.Find("Quest title").GetComponent<TMP_Text>().text).ToArray();

            TMP_Text Objectives(string title) => tracker.GetComponentsInChildren<QuestProgressCellView>()
                .Single(cell => cell.transform.Find("Quest title").GetComponent<TMP_Text>().text == title)
                .transform.Find("Objectives").GetComponent<TMP_Text>();
        }

        [UnityTest]
        public IEnumerator JobQuestHoverHighlightsBothMapsAndRoutesThroughTheInnDoor()
        {
            var state = game.State;
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.Inventory.TryAdd(state.Rules.JobItemId, state.JobRequirement), Is.True);
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var mini = game.Hud.GetComponentInChildren<VillageMapView>();
            var map = game.Hud.OpenWindow("map").GetComponentInChildren<VillageMapView>();
            var guide = game.Hud.GetComponentInChildren<GroundTrackingGuide>();
            yield return null;
            yield return Until(() => game.Hud.QuestMapCues.ContainsKey(farmer), 1f);
            Assert.That(mini.GetComponentsInChildren<QuestMapMarkerView>(), Is.Not.Empty);
            Assert.That(map.GetComponentsInChildren<QuestMapMarkerView>(), Is.Not.Empty);

            var mouse = InputSystem.AddDevice<Mouse>();
            var agent = farmer.GetComponent<NavMeshAgent>();
            Vector3 farmPosition = farmer.transform.position;
            bool wasEnabled = agent.enabled;
            try
            {
                var tracker = game.Hud.GetComponentInChildren<QuestProgressView>().GetComponentsInChildren<QuestProgressCellView>().Single(cell => cell.Page == VillageQuestPage.FarmJob);
                yield return Hover(tracker.transform);
                Assert.That(game.Hud.IsTrackingQuest(VillageQuestPage.FarmJob), Is.False);
                Assert.That(game.Hud.TrackedTarget, Is.Null);
                Assert.That(guide.Visible, Is.True);
                Vector3 towardFarmer = Vector3.ProjectOnPlane(farmer.transform.position - game.Worker.StandingPosition, Vector3.up).normalized;
                Assert.That(Vector3.Distance(guide.Direction, towardFarmer), Is.LessThan(.001f));
                Assert.That(mini.GetComponentsInChildren<QuestMapMarkerView>().Any(marker => marker.Rect.localScale.x > 1.3f), Is.True);
                Assert.That(map.GetComponentsInChildren<QuestMapMarkerView>().Any(marker => marker.Rect.localScale.x > 1.3f), Is.True);

                var pin = mini.GetComponentsInChildren<QuestMapMarkerView>().Single(marker => marker.Target == farmer);
                yield return Hover(pin.transform);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(-1f, -1f) });
                yield return Until(() => !guide.Visible, 1f);

                var trackerButton = tracker.GetComponentInChildren<QuestTrackingButton>();
                trackerButton.GetComponent<Button>().onClick.Invoke();
                Assert.That(trackerButton.Hint, Is.EqualTo("퀘스트 추적 해제"));
                yield return Until(() => game.Hud.TrackedTarget == farmer && guide.Visible, 1f);

                var quests = game.Hud.OpenWindow("quests");
                quests.Refresh();
                var row = quests.GetComponentsInChildren<QuestProgressCellView>()
                    .Single(cell => cell.Page == VillageQuestPage.FarmJob);
                yield return new WaitForSecondsRealtime(.3f);
                yield return Hover(row.transform);
                var questButton = row.transform.parent.GetComponentInChildren<QuestTrackingButton>();
                Assert.That(questButton.Hint, Is.EqualTo("퀘스트 추적 해제"));
                questButton.GetComponent<Button>().onClick.Invoke();
                Assert.That(trackerButton.Hint, Is.EqualTo("퀘스트 추적"));
                Assert.That(game.Hud.IsTrackingQuest(VillageQuestPage.FarmJob), Is.False);
                Assert.That(game.Hud.GetComponentInChildren<QuestDetailWindowView>(), Is.Null);
                game.Hud.CloseWindow("quests");

                var inventory = game.Hud.OpenWindow("inventory");
                inventory.Refresh();
                var document = inventory.GetComponentsInChildren<UiItemView>()
                    .Single(item => item.DisplayedItemId == state.Rules.JobDocumentItemId);
                yield return new WaitForSecondsRealtime(.3f);
                yield return Hover(document.transform);

                agent.enabled = false;
                farmer.transform.position += Vector3.right * 300f;
                yield return Until(() => mini.GetComponentsInChildren<QuestMapMarkerView>().Any(marker =>
                    marker.Rect.localScale.x > 1.3f && marker.transform.Find("Direction arrow").gameObject.activeSelf), 1f);
                farmer.transform.position = farmPosition;
            }
            finally
            {
                farmer.transform.position = farmPosition;
                agent.enabled = wasEnabled;
                InputSystem.RemoveDevice(mouse);
            }

            game.Hud.CloseWindow("inventory");
            var inn = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "inn");
            Assert.That(game.Worker.TryGetReachablePoint(inn.Approach.position, 0f, out var outside), Is.True);
            Assert.That(game.Worker.WarpTo(outside), Is.True);
            inn.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == inn.Interior && !game.IsWorldTransitioning, 5f);
            yield return Until(() => game.Hud.QuestMapCues.TryGetValue(inn.Interior.Exit, out var cue) && cue.ThroughDoor, 2f);
            Assert.That(game.Hud.QuestLabelFor(inn.Interior.Exit)?.Count, Is.GreaterThan(0));
            Assert.That(game.Hud.QuestLabelFor(inn.Interior.Exit).Mark, Is.EqualTo(QuestNpcMark.None));

            IEnumerator Hover(Transform control)
            {
                Canvas.ForceUpdateCanvases();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(control) });
                yield return Until(() => game.Targeting.HoveredUi != null &&
                    game.Targeting.HoveredUi.transform.IsChildOf(control) &&
                    game.Hud.QuestMapCues.TryGetValue(farmer, out var cue) && cue.Emphasized, 2f);
            }
        }

        [UnityTest]
        public IEnumerator HeldItemsCanFollowAMovingCharacterAndBeGivenWithoutADrop()
        {
            var recipient = game.FindInteraction(VillageRole.Farmer).GetComponent<HarvestWorker>();
            var recipientAgent = recipient.GetComponent<NavMeshAgent>();
            recipient.Cancel();
            Assert.That(recipientAgent.Warp(NearbyDestination(5f, direct: true)), Is.True);
            int before = recipient.CharacterState.Inventory.Count(ItemIds.Potato);
            int carriedBefore = game.State.Inventory.Count(ItemIds.Potato);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 5), Is.True);
            int entryId = game.State.Inventory.Entries.First(item => item.ItemId == ItemIds.Potato).Id;
            int amount = game.State.Inventory.Find(entryId).Quantity;
            int groundItems = WorldInteractable.Active.OfType<GroundPickup>().Count();
            game.Hud.OpenWindow("inventory");
            yield return null;
            game.Hud.BeginItemDrag(entryId, new Vector2(Screen.width * .5f, Screen.height * .5f));
            Assert.That(game.Hud.IsHoldingItem, Is.True);
            Assert.That(game.Worker.CommandGiveItem(entryId, recipient), Is.True,
                "Holding the stack must not disable its own movement/transfer command.");
            Assert.That(game.State.Inventory.Find(entryId).Quantity, Is.EqualTo(amount));
            Assert.That(recipientAgent.Warp(NearbyDestination(7f, direct: true)), Is.True);
            yield return Until(() => recipient.CharacterState.Inventory.Count(ItemIds.Potato) == before + amount, 12f);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(carriedBefore + 5 - amount));
            Assert.That(game.State.Inventory.Find(entryId), Is.Null);
            yield return null;
            Assert.That(game.Hud.IsHoldingItem, Is.False);
            Assert.That(WorldInteractable.Active.OfType<GroundPickup>().Count(), Is.EqualTo(groundItems));

            // The receiver's AI can issue exactly the same command back to the player's actual bag.
            var returning = recipient.CharacterState.Inventory.Entries.First(item => item.ItemId == ItemIds.Potato);
            int returnAmount = returning.Quantity;
            int playerCount = game.State.Inventory.Count(ItemIds.Potato);
            Assert.That(recipient.CommandGiveItem(returning.Id, game.Worker), Is.True);
            yield return Until(() => game.State.Inventory.Count(ItemIds.Potato) == playerCount + returnAmount, 4f);
        }

        [UnityTest]
        public IEnumerator HeldItemClickDepositsOnlyWhatFitsAndStockSurvivesReload()
        {
            var facility = UnityEngine.Object.FindFirstObjectByType<VillageFacilityStock>();
            Assert.That(facility, Is.Not.Null);
            int capacity = facility.Capacity(ItemIds.Potato);
            Assert.That(capacity, Is.GreaterThan(3));
            // Fill all but three spaces, so the held quantity has a genuine remainder.
            facility.Stock.Restore(new[] { new FacilityStockItemSave { itemId = ItemIds.Potato, quantity = capacity - 3 } });
            Assert.That(game.Worker.TryGetReachablePoint(facility.transform.position, facility.InteractionDistance * .6f, out var near), Is.True);
            game.Worker.Cancel();
            Assert.That(game.Worker.GetComponent<NavMeshAgent>().Warp(near), Is.True);
            game.CameraRig.SnapToTarget();
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 10), Is.True);
            int entryId = game.State.Inventory.Entries.First(item => item.ItemId == ItemIds.Potato).Id;
            Assert.That(game.State.TrySplitStack(entryId, 7), Is.True);

            var view = UnityEngine.Object.Instantiate(game.Hud.Library.Nameplate, game.Hud.transform);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                view.Bind(facility, game.Targeting);
                view.SetBox(true);
                view.PlaceAt(Vector2.zero);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                Canvas.ForceUpdateCanvases();
                Vector2 screen = Center(view.transform);
                Assert.That(game.Targeting.HeldItemTarget(screen), Is.SameAs(facility));
                int drops = WorldInteractable.Active.OfType<GroundPickup>().Count();
                game.Hud.DropHeldOnGround(screen);
                yield return Until(() => facility.Count(ItemIds.Potato) == capacity, 5f);
                Assert.That(game.State.CursorItem.Quantity, Is.EqualTo(4));
                Assert.That(game.Hud.IsHoldingItem, Is.True);
                game.Hud.DropHeldOnGround(screen);
                Assert.That(game.State.CursorItem.Quantity, Is.EqualTo(4), "A full receiver must not turn into a ground drop.");
                Assert.That(WorldInteractable.Active.OfType<GroundPickup>().Count(), Is.EqualTo(drops));
            }
            finally
            {
                UnityEngine.Object.Destroy(view.gameObject);
                InputSystem.RemoveDevice(keyboard);
            }

            string id = facility.PersistentId;
            Assert.That(game.SaveGame(true), Is.True);
            yield return ReopenWorld();
            var restored = UnityEngine.Object.FindObjectsByType<VillageFacilityStock>(FindObjectsSortMode.None)
                .Single(stock => stock.PersistentId == id);
            Assert.That(restored.Count(ItemIds.Potato), Is.EqualTo(capacity));
            Assert.That(game.State.CursorItem.Quantity, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator QuestRelatedNpcHoverDoesNotTrackAndTheSummaryListsItsQuests()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            yield return Until(() => game.Hud.QuestLabelFor(farmer)?.JobTitle != null, 2f);
            Assert.That(game.Hud.QuestLabelFor(farmer).Mark, Is.EqualTo(QuestNpcMark.None));
            Assert.That(game.State.TryAcceptJob(), Is.True);
            Assert.That(game.State.Inventory.TryAdd(game.State.Rules.JobItemId, game.State.JobRequirement), Is.True);
            yield return null;
            Assert.That(game.Hud.QuestLabelFor(farmer).Mark, Is.EqualTo(QuestNpcMark.None));
            Assert.That(game.Hud.QuestLabelFor(farmer).JobTitle, Is.Not.Null);
            Assert.That(game.State.TryDeliverJob(), Is.True);
            yield return Until(() => game.Hud.QuestLabelFor(farmer)?.Mark == QuestNpcMark.TurnIn, 2f);
            Assert.That(game.Hud.QuestLabelFor(farmer).Count, Is.GreaterThanOrEqualTo(2));
            var view = UnityEngine.Object.Instantiate(game.Hud.Library.Nameplate, game.Hud.transform);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                view.Bind(farmer, game.Targeting);
                view.SetQuestCue(game.Hud.QuestLabelFor(farmer));
                view.SetBox(true);
                view.PlaceAt(Vector2.zero);
                Assert.That(view.transform.Find("Quest symbol").GetComponent<Image>().sprite.name, Is.EqualTo("QuestTurnIn"));
                Assert.That(view.transform.Find("Job clock").gameObject.activeSelf, Is.False);
                var summary = view.transform.Find("Quest title").GetComponent<TMP_Text>();
                Assert.That(summary.text, Is.EqualTo(game.Hud.QuestLabelFor(farmer).Summary));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftAlt));
                yield return null;
                Canvas.ForceUpdateCanvases();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(view.transform) });
                yield return Until(() => game.Targeting.CurrentTarget == farmer, 2f);
                Assert.That(game.Hud.DisplayedTrackingTarget, Is.Null);
                Assert.That(game.Hud.QuestMapCues[farmer].Emphasized, Is.False);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Center(summary.transform) });
                yield return Until(() => game.Targeting.HoveredUi == summary.gameObject &&
                    game.Hud.GetComponentInChildren<WorldTooltipView>()?.Label.text == game.Hud.QuestLabelFor(farmer).Details, 2f);
                Assert.That(game.Targeting.CurrentTarget, Is.Null);
                Assert.That(game.Hud.DisplayedTrackingTarget, Is.Null);
            }
            finally
            {
                UnityEngine.Object.Destroy(view.gameObject);
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator ItemActivityMergesGainsAndShowsTheActualSaleWithoutADuplicateGoldCard()
        {
            var feed = game.Hud.GetComponentInChildren<ItemActivityFeedView>();
            var state = game.State;
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, 2), Is.True);
            yield return Until(() => Cards().Length == 1, 1f);
            var gain = Cards().Single();
            Assert.That(Label(gain, "Item amount"), Is.EqualTo("+2"));
            Assert.That(gain.transform.Find("Item icon").GetComponent<Image>().sprite, Is.Not.Null);

            yield return new WaitForSecondsRealtime(2.6f);
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, 1), Is.True);
            yield return Until(() => Label(gain, "Item amount") == "+3", 1f);
            yield return new WaitForSecondsRealtime(1.8f);
            Assert.That(Cards().Single(), Is.SameAs(gain));
            var stack = state.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Potato);
            Assert.That(state.TrySplitStack(stack.Id, 1), Is.True);
            yield return null;
            Assert.That(Label(gain, "Item amount"), Is.EqualTo("+3"));

            Assert.That(state.TryRemoveCarriedItem(0, 1), Is.True);
            yield return Until(() => Label(gain, "Item amount") == "+2", 1f);
            Assert.That(state.TrySellStack(stack.Id, 2), Is.True);
            yield return Until(() => !gain.gameObject.activeSelf, 1f);
            var sale = Cards().Single();
            Assert.That(Label(sale, "Item name"), Is.EqualTo(ItemCatalog.Get(ItemIds.Potato).Name));
            Assert.That(Label(sale, "Item amount"), Is.EqualTo("×2"));
            Assert.That(Label(sale, "Sale proceeds"), Is.EqualTo($"판매 · +{2 * ItemCatalog.Get(ItemIds.Potato).Price:N0} Gold"));

            ItemActivityCardView[] Cards() => feed.GetComponentsInChildren<ItemActivityCardView>();
            static string Label(ItemActivityCardView card, string name) => card.transform.Find(name).GetComponent<TMP_Text>().text;
        }

        [UnityTest]
        public IEnumerator PurchasedItemsMergeAcquisitionCountsAndDisplayTheActualCost()
        {
            var feed = game.Hud.GetComponentInChildren<ItemActivityFeedView>();
            var state = game.State;
            int price = ItemCatalog.Get(ItemIds.Bread).Price;
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, price * 4), Is.True);
            yield return null;
            Assert.That(state.TryBuy(ItemIds.Bread, 2), Is.True);
            yield return Until(() => BreadCard() != null && Receipt() == $"구매 · -{price * 2:N0} Gold", 2f);
            Assert.That(BreadCard().transform.Find("Item amount").GetComponent<TMP_Text>().text, Is.EqualTo("+2"));
            Assert.That(state.TryBuyForPlacement(ItemIds.Bread, 1), Is.True);
            yield return Until(() => Receipt() == $"구매 · -{price * 3:N0} Gold", 2f);
            Assert.That(BreadCard().transform.Find("Item amount").GetComponent<TMP_Text>().text, Is.EqualTo("+3"));
            Assert.That(state.TryStowCursorItem(), Is.True);
            yield return null;
            Assert.That(BreadCard().transform.Find("Item amount").GetComponent<TMP_Text>().text, Is.EqualTo("+3"));
            ItemActivityCardView BreadCard() => feed.GetComponentsInChildren<ItemActivityCardView>().SingleOrDefault(card =>
                card.transform.Find("Item name").GetComponent<TMP_Text>().text == ItemCatalog.Get(ItemIds.Bread).Name);
            string Receipt() => BreadCard()?.transform.Find("Sale proceeds").GetComponent<TMP_Text>().text;
        }

        [UnityTest]
        public IEnumerator QuestTrackingFollowsTheAvailableObjectiveAndHidesWhenWorkCloses()
        {
            var state = game.State;
            Assert.That(state.TryAcceptJob(), Is.True);
            game.Hud.OpenQuestDetail(VillageQuestPage.FarmJob);
            var detail = UnityEngine.Object.FindFirstObjectByType<QuestDetailWindowView>();
            FindButton(detail, "추적하기").onClick.Invoke();
            yield return Until(() => game.Hud.TrackedTarget is HarvestableCrop, 2f);
            Assert.That(state.Inventory.TryAdd(state.Rules.JobItemId, state.JobRequirement), Is.True);
            yield return Until(() => game.Hud.TrackedTarget == game.FindInteraction(VillageRole.Farmer), 2f);

            state.AdvanceTime((state.Rules.JobEnd - state.Minute + 10) / state.Rules.MinutesPerSecond);
            yield return Until(() => game.Hud.TrackedTarget == null, 2f);
            FindButton(detail, "추적 해제").onClick.Invoke();
            Assert.That(game.Hud.IsTrackingQuest(VillageQuestPage.FarmJob), Is.False);

            game.Hud.OpenQuestDetail(VillageQuestPage.LegendFounding);
            FindButton(detail, "추적하기").onClick.Invoke();
            yield return null;
            Assert.That(game.Hud.IsTrackingQuest(VillageQuestPage.LegendFounding), Is.True);
            Assert.That(game.Hud.TrackedTarget, Is.Null);
        }

        [UnityTest]
        public IEnumerator JobReminderRepeatsOnEachOpeningUntilTurnedOff()
        {
            var state = game.State;
            var job = game.Hud.Jobs.Jobs.Single(row => row.Id == state.Rules.JobId);
            string preference = "Workerborn.JobReminder." + job.Id;
            bool hadPreference = PlayerPrefs.HasKey(preference);
            int original = PlayerPrefs.GetInt(preference);
            var bell = game.Hud.GetComponentInChildren<PartTimeScheduleRowView>().GetComponentInChildren<Button>();
            var message = game.Hud.GetComponentsInChildren<TMP_Text>(true).Single(label => label.name == "Message");
            try
            {
                if (job.Reminder)
                    bell.onClick.Invoke();
                Assert.That(state.TrySleep(false), Is.True);
                bell.onClick.Invoke();
                Assert.That(PlayerPrefs.GetInt(preference), Is.EqualTo(1));
                yield return null;
                Assert.That(job.LastRemindedDay, Is.LessThan(state.Day));

                for (int opening = 0; opening < 2; opening++)
                {
                    Assert.That(state.TryWaitForWork(), Is.True);
                    yield return Until(() => job.LastRemindedDay == state.Day, 2f);
                    Assert.That(message.text, Is.EqualTo($"{job.Title} 아르바이트가 시작됐다."));
                    game.Hud.ShowToast("다른 소식");
                    yield return null;
                    Assert.That(message.text, Is.EqualTo("다른 소식"));
                    Assert.That(state.TrySleep(false), Is.True);
                }

                bell.onClick.Invoke();
                Assert.That(PlayerPrefs.GetInt(preference), Is.Zero);
                Assert.That(state.TryWaitForWork(), Is.True);
                yield return null;
                Assert.That(job.LastRemindedDay, Is.LessThan(state.Day));
            }
            finally
            {
                if (hadPreference)
                    PlayerPrefs.SetInt(preference, original);
                else
                    PlayerPrefs.DeleteKey(preference);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator NearbySpeechUsesTheDialogueHeadingAndDismissesLocally()
        {
            var farmer = game.FindInteraction(VillageRole.Farmer);
            var resident = farmer.GetComponent<HarvestWorker>();
            Assert.That(resident.WarpTo(NearbyDestination(2.5f, direct: true)), Is.True);
            yield return null;
            const string line = "잠시 쉬었다 가야겠어.";
            game.Hud.SayNearbyCharacter(resident, line);
            yield return new WaitForSecondsRealtime(.4f);
            var names = game.Hud.GetComponentInChildren<PickupNames>();
            var speech = names.GetComponentsInChildren<PlayerOverheadView>()
                .Single(view => view.HasSpeech && view.GetComponentsInChildren<TMP_Text>().Any(label => label.text == line));
            var view = speech.GetComponentInChildren<SpeechBubbleView>();
            Assert.That(view.Backdrop.sprite, Is.SameAs(game.Hud.Library.SpeechBubble.Backdrop.sprite));
            Assert.That(view.Speaker.text, Is.EqualTo(farmer.DisplayName));
            Assert.That(view.transform.Find("Relationship").gameObject.activeSelf,
                Is.EqualTo(NeighbourNote.Index(farmer.DisplayName) >= 0));
            Assert.That(view.Leave.isActiveAndEnabled, Is.True);
            Assert.That(view.Sharing.gameObject.activeInHierarchy, Is.False);
            Assert.That(names.GetComponentsInChildren<WorldNameplateView>().Any(label => label.Subject == farmer), Is.False);
            var playerCaption = names.GetComponentsInChildren<PlayerOverheadView>().Single(item => item.HasDetachedName).Nameplate;
            Assert.That(playerCaption.transform.GetSiblingIndex(), Is.LessThan(speech.transform.GetSiblingIndex()));
            var before = game.Hud.CurrentDialogue;
            view.Leave.onClick.Invoke();
            yield return Until(() => !speech.HasSpeech, 1f);
            Assert.That(game.Hud.CurrentDialogue, Is.SameAs(before));
        }

        [UnityTest]
        public IEnumerator ActionBubbleClearsTheHeadLabelAtDifferentZoomLevels()
        {
            var overhead = game.Hud.GetComponentsInChildren<PlayerOverheadView>(true).Single(view => view.HasDetachedName);
            var name = overhead.Nameplate.Rect;
            game.Hud.ShowActionBubble(this, game.Hud.Library.PutDownIcon, () => { });
            try
            {
                foreach (float scroll in new[] { 0f, -5f, 8f })
                {
                    game.CameraRig.ZoomBy(scroll);
                    yield return null;
                    yield return null;
                    var skill = game.Hud.GetComponentInChildren<SkillBalloonView>().Rect;
                    Assert.That(name.gameObject.activeInHierarchy, Is.True);
                    Assert.That(name.localPosition.y, Is.EqualTo(overhead.transform.localPosition.y).Within(.1f));
                    var bottom = name.InverseTransformPoint(skill.TransformPoint(skill.rect.min));
                    Assert.That(bottom.y, Is.GreaterThan(name.rect.yMax));
                }
            }
            finally
            {
                game.Hud.HideActionBubble(this);
            }
        }

        [UnityTest]
        public IEnumerator ACancelableSkillClearsTheSpeakersTextAndControls()
        {
            game.Hud.SayNearbyCharacter(game.Worker, "여기서 조금만 더 기다려 줘.");
            int canceled = 0;
            game.Hud.ShowActionBubble(this, game.Hud.Library.PutDownIcon, () => canceled++);
            try
            {
                yield return new WaitForSecondsRealtime(.35f);
                var bubble = game.Hud.GetComponentsInChildren<SpeechBubbleView>().Single(view => view.Body.text.StartsWith("여기서"));
                var skill = game.Hud.GetComponentInChildren<SkillBalloonView>();
                var min = (Vector2)bubble.Rect.InverseTransformPoint(skill.Rect.TransformPoint(skill.Rect.rect.min));
                var max = (Vector2)bubble.Rect.InverseTransformPoint(skill.Rect.TransformPoint(skill.Rect.rect.max));
                var bounds = bubble.Rect.rect;
                bounds.yMax += bubble.SpaceAbove;
                Assert.That(bounds.Overlaps(Rect.MinMaxRect(min.x, min.y, max.x, max.y)), Is.False);
                Assert.That(game.Targeting.UiAt(Center(skill.transform)).GetComponentInParent<SkillBalloonView>(), Is.SameAs(skill));
                skill.GetComponent<Button>().onClick.Invoke();
                Assert.That(canceled, Is.EqualTo(1));
                Assert.That(bubble.isActiveAndEnabled, Is.True);
            }
            finally
            {
                game.Hud.HideActionBubble(this);
            }
        }

        [UnityTest]
        public IEnumerator ChatKeepsEditingAboveDialogueAndShowsTheNewestLinesInTheBubble()
        {
            var chat = UnityEngine.Object.FindFirstObjectByType<VillageChatView>();
            var input = chat.GetComponentInChildren<TMP_InputField>();
            var chatLayer = (RectTransform)chat.transform.parent;
            var inputFrame = chat.GetComponentInChildren<CanvasGroup>();
            var historyFrame = chat.GetComponentInChildren<VerticalGradient>();
            var inputBackground = inputFrame.GetComponent<Image>();
            var historyViewport = chat.GetComponentInChildren<ScrollRect>().viewport;
            var recent = chat.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == "Recent messages");
            var overhead = UnityEngine.Object.FindFirstObjectByType<PlayerOverheadView>(FindObjectsInactive.Include);
            var speech = overhead.GetComponentInChildren<SpeechBubbleView>(true);
            var bubble = speech.Body;
            var speechFrame = speech.Rect;
            var label = overhead.Nameplate.GetComponentsInChildren<TMP_Text>(true).Single(text => text.text == game.LegendPlayerName);
            Assert.That(inputFrame.alpha, Is.Zero);
            Assert.That(historyFrame.enabled, Is.False);
            Assert.That(recent.alignment, Is.EqualTo(TextAlignmentOptions.BottomLeft));
            Assert.That(recent.GetComponentInParent<RectMask2D>(), Is.Not.Null);

            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Canvas.ForceUpdateCanvases();
                float chatLeft = chatLayer.TransformPoint(chatLayer.rect.min).x;
                Assert.That(chatLayer.anchoredPosition.y, Is.EqualTo(10f));
                Assert.That(chatLeft, Is.GreaterThan(game.Hud.CanvasRect.TransformPoint(game.Hud.CanvasRect.rect.center).x));
                Assert.That(chatLayer.pivot, Is.EqualTo(Vector2.right));
                var playerHealth = overhead.Nameplate.transform.Find("Health bar");
                yield return MovePointer(overhead.Nameplate.Rect);
                Assert.That(playerHealth.gameObject.activeSelf, Is.True);
                yield return MovePointer(historyViewport);
                Assert.That(playerHealth.gameObject.activeSelf, Is.False);
                Assert.That(inputFrame.alpha, Is.Zero);
                Assert.That(historyFrame.enabled, Is.False);
                yield return MovePointer((RectTransform)inputFrame.transform);
                Assert.That(inputFrame.alpha, Is.EqualTo(1f));
                Assert.That(historyFrame.enabled, Is.False);
                Assert.That(inputBackground.color, Is.EqualTo(historyFrame.color));
                yield return MovePointer(historyViewport);
                Assert.That(inputFrame.alpha, Is.Zero);

                game.Hud.OpenDialogue(game.FindInteraction(VillageRole.Merchant));
                var dialogue = UnityEngine.Object.FindFirstObjectByType<ConversationWindowView>();
                Assert.That(inputFrame.gameObject.activeInHierarchy, Is.True);
                Assert.That(chatLayer.GetSiblingIndex(), Is.LessThan(dialogue.transform.GetSiblingIndex()));
                Assert.That(game.TrySendChat("첫 번째"), Is.True);
                AssertTextAtBottom(recent);
                yield return new WaitForSecondsRealtime(.3f);
                AssertSpeechAboveRim();
                yield return TapEnter();
                Assert.That(input.isFocused, Is.True);
                Assert.That(chatLayer.GetSiblingIndex(), Is.GreaterThan(dialogue.transform.GetSiblingIndex()));
                Assert.That(inputFrame.alpha, Is.EqualTo(1f));
                Assert.That(historyFrame.enabled, Is.True);
                Assert.That(inputBackground.color.a, Is.Zero);

                var history = chat.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "Messages");
                AssertTextAtBottom(history);
                foreach (string post in new[] { "두 번째", "세 번째", "네 번째" })
                {
                    input.text = post;
                    input.onSubmit.Invoke(post);
                    input.DeactivateInputField(); // TMP does this as it finishes the submitted line.
                    yield return null;
                    yield return null;
                    Assert.That(input.isFocused, Is.True);
                    Assert.That(input.text, Is.Empty);
                }

                Assert.That(history.text, Does.Contain(game.LegendPlayerName + " : 첫 번째"));
                Assert.That(bubble.text, Is.EqualTo("두 번째\n세 번째\n네 번째"));
                yield return new WaitForSecondsRealtime(.3f);
                float nameY = speechFrame.InverseTransformPoint(label.rectTransform.TransformPoint(label.rectTransform.rect.center)).y;
                Assert.That(nameY, Is.InRange(speechFrame.rect.yMax - 4f, speechFrame.rect.yMax));
                Assert.That(overhead.Nameplate.transform.GetSiblingIndex(), Is.GreaterThan(overhead.transform.GetSiblingIndex()));
                AssertSpeechAboveRim();

                input.text = new string('W', 225) + "끝";
                yield return TapEnter();
                bubble.ForceMeshUpdate();
                Assert.That(bubble.text, Does.EndWith("끝").And.Not.Contain("네 번째"));
                Assert.That(bubble.textInfo.lineCount, Is.LessThanOrEqualTo(4));
                Assert.That(bubble.maxVisibleLines, Is.EqualTo(4));

                yield return TapEnter();
                Assert.That(input.isFocused, Is.False);
                Assert.That(historyFrame.enabled, Is.False);
                Assert.That(history.gameObject.activeInHierarchy, Is.False);
                Assert.That(inputFrame.gameObject.activeInHierarchy, Is.True);
                Assert.That(chatLayer.GetSiblingIndex(), Is.LessThan(dialogue.transform.GetSiblingIndex()));
                Assert.That(game.Hud.IsDialogueOpen, Is.True);
                game.Hud.CloseDialogue();
                Assert.That(history.gameObject.activeInHierarchy, Is.False);
                Assert.That(recent.gameObject.activeInHierarchy, Is.True);
                Assert.That(recent.text, Does.Contain("네 번째").And.Not.Contain("첫 번째"));
                yield return Until(() => string.IsNullOrEmpty(recent.text), 8f);
                yield return TapEnter();
                Assert.That(history.gameObject.activeInHierarchy, Is.True);
                Assert.That(history.alignment, Is.EqualTo(TextAlignmentOptions.BottomLeft));
                Assert.That(history.text, Does.Contain("첫 번째").And.EndWith("끝"));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
            }

            void AssertTextAtBottom(TMP_Text text)
            {
                text.ForceMeshUpdate();
                float bottom = historyViewport.InverseTransformPoint(
                    text.rectTransform.TransformPoint(new Vector3(0f, text.textBounds.min.y))).y;
                Assert.That(bottom, Is.InRange(historyViewport.rect.yMin, historyViewport.rect.yMin + 14f));
            }

            void AssertSpeechAboveRim()
            {
                bubble.ForceMeshUpdate();
                var viewport = (RectTransform)bubble.GetComponentInParent<RectMask2D>().transform;
                float maskBottom = speechFrame.InverseTransformPoint(viewport.TransformPoint(viewport.rect.min)).y;
                float bottom = speechFrame.InverseTransformPoint(
                    bubble.rectTransform.TransformPoint(new Vector3(0f, bubble.textBounds.min.y))).y;
                Assert.That(maskBottom - speechFrame.rect.yMin, Is.EqualTo(SpeechBubbleView.BottomPadding).Within(.1f));
                Assert.That(bottom, Is.GreaterThanOrEqualTo(maskBottom - .1f));
            }

            IEnumerator MovePointer(RectTransform area)
            {
                Vector2 position = RectTransformUtility.WorldToScreenPoint(null, area.TransformPoint(area.rect.center));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
                yield return null;
                yield return null;
            }

            IEnumerator TapEnter()
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }

        private IEnumerator OpenTradeThroughDialogue(VillageInteractable seller)
        {
            game.Hud.OpenDialogue(seller);
            Assert.That(game.Hud.IsSpeakingWith(seller), Is.True);
            Assert.That(game.Hud.IsShopOpen, Is.False);
            var dialogue = game.Hud.GetComponentInChildren<ConversationWindowView>();
            yield return Until(() => dialogue.GetComponentsInChildren<Button>().Any(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "거래하기"), 4f);
            FindButton(dialogue, "거래하기").onClick.Invoke();
            Assert.That(game.Hud.IsShopOpen, Is.True);
        }

        private static Button FindButton(Component root, string label) =>
            root.GetComponentsInChildren<Button>().Single(button => button.GetComponentInChildren<TMP_Text>()?.text == label);

        private static Vector2 Center(Transform control)
        {
            var rect = (RectTransform)control;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        [UnityTest]
        public IEnumerator ShiftSelectsWalkingWhenTheMapIsClicked()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Vector3 destination = NearbyDestination();
                var map = game.Hud.OpenWindow("map").GetComponentInChildren<VillageMapView>();
                yield return null;
                var image = map.GetComponentInChildren<RawImage>().rectTransform;
                var point = Rect.NormalizedToPoint(image.rect, game.MapRegion.WorldToMap(destination));
                var click = new PointerEventData(EventSystem.current)
                {
                    position = RectTransformUtility.WorldToScreenPoint(null, image.TransformPoint(point)),
                    button = PointerEventData.InputButton.Left
                };
                var mapClick = map.GetComponent<VillageMapClick>();
                mapClick.OnPointerClick(click);
                yield return null;
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(game.Worker.IsWalking, Is.False);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                yield return null;
                Assert.That(game.Worker.IsWalking, Is.False);
                mapClick.OnPointerClick(click);
                yield return null;
                Assert.That(game.Worker.IsWalking, Is.True);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.That(game.Worker.IsWalking, Is.True);
                Assert.That(game.Worker.GetComponent<WorkerAnimation>().CurrentAction, Is.EqualTo(3));
                mapClick.OnPointerClick(click);
                Assert.That(game.Worker.IsWalking, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator RidingTheVillageHorseUsesBothMovementModesAndParksItOnDismount()
        {
            var worker = game.Worker;
            var horse = UnityEngine.Object.FindFirstObjectByType<VillageMount>();
            Assert.That(horse, Is.Not.Null);
            Assert.That(horse.PersistentId, Is.EqualTo("village-chestnut-horse"));
            Assert.That(horse.RiderPose.isHumanMotion, Is.True);
            Assert.That(horse.GetComponentInChildren<Animator>().runtimeAnimatorController, Is.Not.Null);
            var skin = horse.GetComponentsInChildren<SkinnedMeshRenderer>().Single(mesh => mesh.enabled);
            var saddle = horse.GetComponentsInChildren<MeshFilter>().Single().transform;
            Assert.That(saddle.parent.name, Is.EqualTo("body"));
            Assert.That(saddle.Find("Rider root"), Is.Not.Null);

            var agent = worker.GetComponent<NavMeshAgent>();
            float onFoot = agent.speed;
            float standingHeight = worker.Actor.VisualRoot.localPosition.y;
            horse.RequestInteraction(worker);
            yield return Until(() => worker.CurrentMount == horse, 4f);
            Vector2 screen = new Vector2(Screen.width, Screen.height) * .5f;
            game.Hud.OpenWorldContext(horse, screen);
            var menu = UnityEngine.Object.FindFirstObjectByType<WorldContextView>();
            FindButton(menu, "내리기").onClick.Invoke();
            Assert.That(worker.CurrentMount, Is.Null);
            game.Hud.OpenWorldContext(horse, screen);
            FindButton(menu, "타기").onClick.Invoke();
            Assert.That(worker.CurrentMount, Is.SameAs(horse));
            game.Hud.OpenWorldContext(horse, screen);
            FindButton(menu, "내리기").onClick.Invoke();
            Assert.That(worker.CurrentMount, Is.Null);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return Until(() => worker.CurrentMount == horse, 2f);
                Assert.That(horse.Rider, Is.EqualTo(worker.CharacterId));
                Assert.That(worker.Actor.VisualRoot.localPosition.y, Is.GreaterThan(standingHeight));
                Assert.That(agent.speed, Is.GreaterThan(onFoot));
                horse.RequestInteraction(worker);
                Assert.That(worker.CurrentMount, Is.SameAs(horse));

                var oldRay = new Ray(skin.bounds.center + Vector3.up * 4f, Vector3.down);
                Assert.That(horse.CoversPointer(oldRay), Is.True);
                Vector3 destination = NearbyDestination();
                worker.CommandMove(destination);
                yield return Until(() => Vector3.Distance(horse.transform.position, destination) < .3f, 4f);
                Assert.That(horse.CoversPointer(oldRay), Is.False);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                yield return null;
                Assert.That(agent.speed, Is.EqualTo(horse.Speed(walk: true)));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                Assert.That(agent.speed, Is.EqualTo(horse.Speed(walk: false)));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return Until(() => worker.CurrentMount == null, 2f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }

            Assert.That(agent.speed, Is.EqualTo(onFoot));
            Assert.That(worker.Actor.VisualRoot.localPosition.y, Is.EqualTo(standingHeight).Within(.01f));
            Assert.That(horse.Rider, Is.Null);
            var saved = game.CaptureSave().mounts.Single();
            Assert.That(saved.rider, Is.Null);
            Assert.That(saved.x, Is.EqualTo(horse.transform.position.x));
            Assert.That(saved.z, Is.EqualTo(horse.transform.position.z));
        }

        [UnityTest]
        public IEnumerator ThrownTimberSpinsAndStopsAtAnObstacleBeforeTheAimPoint()
        {
            Vector3 center = new Vector3(200f, 60f, 200f);
            var floor = new GameObject("Throw test floor");
            floor.transform.position = center - Vector3.up * .5f;
            floor.AddComponent<BoxCollider>().size = new Vector3(24f, 1f, 16f);
            var wall = new GameObject("Throw test wall");
            wall.transform.position = center + new Vector3(2.4f, 2.5f, 0f);
            wall.AddComponent<BoxCollider>().size = new Vector3(.6f, 5f, 12f);
            TimberPose settled = default;
            TimberFall flight = null;
            try
            {
                var release = TimberLocation.Pose(center + Vector3.up * 2.13f, Quaternion.Euler(90f, 0f, 0f));
                Vector3 aim = center + new Vector3(7f, .20f, 0f);
                flight = TimberFall.Throw(release, aim, .20f, 1.2f, null, 0f, 0f, null,
                    pose => settled = pose, null);
                yield return new WaitForFixedUpdate();
                var body = flight.GetComponent<Rigidbody>();
                Assert.That(body.isKinematic, Is.False);
                Assert.That(body.angularVelocity.sqrMagnitude, Is.GreaterThan(1f));
                yield return Until(() => settled.IsValid, 8f);
                Assert.That(settled.point.x, Is.LessThan(wall.transform.position.x));
                Assert.That(settled.point.DistanceSquared(TimberLocation.Planar(aim)), Is.GreaterThan(1f));
            }
            finally
            {
                if (flight != null)
                    UnityEngine.Object.Destroy(flight.gameObject);
                UnityEngine.Object.Destroy(floor);
                UnityEngine.Object.Destroy(wall);
            }
        }

        [UnityTest]
        public IEnumerator WorkRingPreviewsTheNextAxeSwingAndCommitsAtImpact()
        {
            var animation = game.Worker.GetComponent<WorkerAnimation>();
            var work = game.Settings.Timber.Felling;
            animation.BeginWork(work.WorkAnimation, work.HarvestSeconds);
            var first = animation.WorkSteps(0f);
            Assert.That(first.Confirmed, Is.Zero);
            Assert.That(first.Next, Is.GreaterThan(0f));
            float hit = Enumerable.Range(1, 1000).Select(step => step / 1000f)
                .First(progress => animation.WorkSteps(progress).Confirmed > 0f);
            Assert.That(animation.WorkSteps(hit - .0011f).Confirmed, Is.Zero);
            Assert.That(animation.WorkSteps(hit).Confirmed, Is.EqualTo(first.Next).Within(.001f));

            var ring = UnityEngine.Object.Instantiate(game.Hud.Library.SkillBalloon);
            try
            {
                ring.SetWorkSteps(first.Confirmed, first.Next, 1);
                var outline = ring.transform.Find("Next action outline").GetComponent<Image>();
                Assert.That(outline.fillAmount, Is.EqualTo(first.Next).Within(.001f));
                Assert.That(ring.Progress.fillAmount, Is.Zero);
                var done = animation.WorkSteps(hit);
                yield return Until(() =>
                {
                    ring.SetWorkSteps(done.Confirmed, done.Next, 1);
                    return ring.Progress.fillAmount >= done.Confirmed && outline.fillAmount >= done.Next - .001f;
                }, .5f);
                animation.BeginWork(game.Crops.First(crop => crop.Definition.Skill == SkillId.Harvesting).Definition.WorkAnimation, 2.4f);
                var continuous = animation.WorkSteps(.27f);
                ring.SetProgress(continuous.Confirmed);
                Assert.That(ring.Progress.fillAmount, Is.EqualTo(.27f).Within(.001f));
                Assert.That(outline.fillAmount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.Destroy(ring.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator MountedPlayerCanApproachDropsTalkAndAttackWithTheHorse()
        {
            var worker = game.Worker;
            var horse = UnityEngine.Object.FindFirstObjectByType<VillageMount>();
            var saddle = horse.GetComponentsInChildren<MeshFilter>().Single().transform;
            var riderRoot = saddle.Find("Rider root");
            Vector3 onFootOffset = worker.Actor.VisualRoot.localPosition;
            Assert.That(worker.WarpTo(horse.transform.position), Is.True);
            game.RequestMount(horse);
            Assert.That(worker.CurrentMount, Is.SameAs(horse));

            var item = UnityEngine.Object.Instantiate(game.Settings.FindItem(ItemIds.Potato).GroundPrefab);
            try
            {
                Vector3 at = NearbyDestination();
                item.Initialize(PotatoCrops[0].Definition, at, at, true);
                Assert.That(worker.IsInPickupRange(item), Is.False);
                int quantity = game.State.Inventory.Count(ItemIds.Potato) + item.Quantity;
                item.RequestInteraction(worker);
                yield return Until(() => game.State.Inventory.Count(ItemIds.Potato) == quantity, 4f);
                Assert.That(worker.CurrentMount, Is.SameAs(horse));
            }
            finally
            {
                if (item != null)
                    UnityEngine.Object.Destroy(item.gameObject);
            }

            var farmer = game.FindInteraction(VillageRole.Farmer);
            farmer.RequestInteraction(worker);
            yield return Until(() => game.Hud.IsSpeakingWith(farmer), 6f);
            Assert.That(worker.CurrentMount, Is.SameAs(horse));
            game.Hud.CloseDialogue();
            yield return Until(() => !game.ControlsBlocked, 2f);

            var enemy = UnityEngine.Object.FindObjectsByType<MonsterInteractable>(FindObjectsSortMode.None)
                .Single(target => target.Combat != null);
            var enemyAgent = enemy.GetComponent<NavMeshAgent>();
            enemy.GetComponent<AnimalWander>().SetSuspended(true);
            Assert.That(enemyAgent.Warp(NearbyDestination()), Is.True);
            int health = enemy.Health;
            double stamina = game.State.Stamina;
            enemy.RequestInteraction(worker);
            var horseAnimation = horse.GetComponentInChildren<Animator>();
            int attack = Animator.StringToHash("Base Layer.Attack");
            yield return Until(() => horseAnimation.GetCurrentAnimatorStateInfo(0).fullPathHash == attack, 4f);
            Vector3 expectedPosition = riderRoot.position + worker.transform.TransformVector(onFootOffset);
            Assert.That(Vector3.Distance(worker.Actor.VisualRoot.position, expectedPosition), Is.LessThan(.02f));
            yield return Until(() => enemy.Health < health, 2f);
            Assert.That(enemy.Health, Is.EqualTo(Mathf.Max(0, health - horse.AttackDamage)));
            Assert.That(game.State.Stamina, Is.GreaterThanOrEqualTo(stamina));
            Assert.That(worker.CurrentMount, Is.SameAs(horse));
        }

        [UnityTest]
        public IEnumerator MountedHarvestRidesToTheCropAndResumesTheSameCommandOnFoot()
        {
            var worker = game.Worker;
            var horse = UnityEngine.Object.FindFirstObjectByType<VillageMount>();
            Assert.That(worker.WarpTo(horse.transform.position), Is.True);
            Assert.That(game.RequestMount(horse), Is.True);
            var crop = PotatoCrops.Where(candidate => !worker.InReach(candidate.transform.position, candidate.InteractionDistance + 2f))
                .OrderBy(candidate => (candidate.transform.position - worker.StandingPosition).sqrMagnitude)
                .First(candidate => worker.TryGetReachablePoint(candidate.transform.position, candidate.InteractionDistance * .8f, out _));
            Assert.That(game.CanHarvest(crop), Is.True);

            crop.RequestInteraction(worker);
            Assert.That(worker.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(worker.CurrentMount, Is.SameAs(horse));
            Assert.That(worker.IsInteractingWith(crop), Is.True);
            worker.Cancel();
            yield return null;
            Assert.That(worker.CurrentMount, Is.SameAs(horse));
            Assert.That(worker.IsInteractingWith(crop), Is.False);

            crop.RequestInteraction(worker);
            yield return Until(() => worker.ActiveCrop == crop, 18f);
            Assert.That(worker.CurrentMount, Is.Null);
            Assert.That(horse.Rider, Is.Null.Or.Empty);
            Assert.That(Vector3.Distance(horse.transform.position, crop.transform.position),
                Is.LessThan(crop.InteractionDistance + 1f));
        }

        [UnityTest]
        public IEnumerator KeyboardMovementWalksOnlyWhileShiftIsHeld()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                var agent = game.Worker.GetComponent<NavMeshAgent>();
                Vector3 right = Vector3.ProjectOnPlane(game.WorldCamera.transform.right, Vector3.up).normalized;
                Vector3 forward = Vector3.Cross(right, Vector3.up);
                Quaternion facing = Quaternion.LookRotation(forward);
                game.Worker.transform.rotation = Quaternion.LookRotation(-forward);
                game.Hud.OpenDialogue(game.FindInteraction(VillageRole.Merchant));
                Assert.That(game.Hud.IsDialogueOpen, Is.True);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                Assert.That(game.Hud.IsDialogueOpen, Is.False);
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(Quaternion.Angle(game.Worker.transform.rotation, facing),
                    Is.EqualTo(Mathf.Max(0f, 180f - agent.angularSpeed * Time.deltaTime)).Within(.5f));
                Assert.That(game.Worker.IsWalking, Is.False);
                float running = agent.speed;

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                yield return null;
                Assert.That(game.Worker.IsWalking, Is.True);
                Assert.That(agent.speed, Is.LessThan(running));
                Assert.That(game.Worker.GetComponent<WorkerAnimation>().CurrentAction, Is.EqualTo((int)WorkerMotion.Walk));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                Assert.That(game.Worker.IsWalking, Is.False);
                Assert.That(agent.speed, Is.EqualTo(running));
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator KeyboardMovementStopsAtUnbakedWorldGeometry()
        {
            var agent = game.Worker.GetComponent<NavMeshAgent>();
            Vector3 start = agent.nextPosition;
            Vector3 right = Vector3.ProjectOnPlane(game.WorldCamera.transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            var (key, direction) = new[] { (Key.W, forward), (Key.S, -forward), (Key.A, -right), (Key.D, right) }
                .First(move => !agent.Raycast(start + move.Item2 * 1.5f, out _));
            var wall = new GameObject("Unbaked pointer geometry") { layer = VillageMapProp.PointerGeometryLayer };
            wall.transform.SetPositionAndRotation(start + direction * .85f + Vector3.up * .8f, Quaternion.LookRotation(direction));
            var collider = wall.AddComponent<BoxCollider>();
            collider.size = new Vector3(1.5f, 1.6f, .14f);
            Physics.SyncTransforms();

            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                yield return new WaitForSeconds(.65f);
                Assert.That(Vector3.Dot(agent.nextPosition - start, direction), Is.InRange(.15f, .5f));
                // A tree uses a separate trunk for solid collision. The same
                // picking surface on a leaf card must not become a wall.
                var tree = game.Crops.OfType<LoggingTree>().First(t => t.StandingCollision != null);
                wall.transform.SetParent(tree.transform, true);
                Physics.SyncTransforms();
                yield return Until(() => Vector3.Dot(agent.nextPosition - start, direction) > 1f, 1f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                UnityEngine.Object.Destroy(wall);
            }
        }

        [UnityTest]
        public IEnumerator CameraCanZoomOverTheWorldDuringDialogue()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                game.Hud.OpenDialogue(game.FindInteraction(VillageRole.Merchant));
                float start = game.CameraRig.Distance;
                Assert.That(game.ControlsBlocked, Is.False);
                InputSystem.QueueStateEvent(mouse, new MouseState
                {
                    position = new Vector2(Screen.width * .5f, Screen.height * .75f),
                    scroll = new Vector2(0f, 120f)
                });
                yield return null;
                Assert.That(game.CameraRig.Distance, Is.LessThan(start));
                Assert.That(game.Hud.IsDialogueOpen, Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator BuildingRestoresItsInteriorAndAlwaysLetsPlayersLeave()
        {
            var store = WorldInteractable.Active.OfType<VillageBuildingDoor>().Single(door => door.BuildingId == "general-store");
            Assert.That(store.IsOpen, Is.True);
            Assert.That(store.DisplayName, Is.EqualTo("잡화점"));
            Assert.That(store.ShowNameByDefault, Is.True);
            var hingedModel = store.transform.Find("Hinged door model");
            var frame = hingedModel.Find("Original door frame").GetComponent<MeshRenderer>();
            Assert.That(store.NamePosition.y, Is.GreaterThan(frame.bounds.max.y));
            var leaf = hingedModel.Find("Door leaf");
            Assert.That(leaf.GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("MOD_Door_part_interior"));
            Assert.That(leaf.GetComponent<BoxCollider>(), Is.Not.Null);
            var backing = hingedModel.Find("Doorway shade");
            Assert.That(backing.GetComponent<MeshRenderer>(), Is.Not.Null);
            Assert.That(backing.localPosition.z, Is.LessThan(leaf.localPosition.z));
            Assert.That(backing.GetComponent<Collider>(), Is.Null);

            var fade = game.Hud.transform.Find("World transition").GetComponent<CanvasGroup>();
            CameraClearFlags outdoorClear = game.WorldCamera.clearFlags;
            int outdoorMask = game.WorldCamera.cullingMask;
            Vector3 approach = store.Approach.position;
            Assert.That(NavMesh.SamplePosition(game.SurfacePosition(approach.x, approach.z), out var outside, .8f, NavMesh.AllAreas), Is.True);
            Assert.That(game.Worker.WarpTo(outside.position), Is.True);
            store.RequestInteraction(game.Worker);
            Assert.That(game.CurrentInterior, Is.Null);
            yield return Until(() => game.CurrentInterior == store.Interior, 3f);
            Assert.That(fade.alpha, Is.EqualTo(1f));
            yield return Until(() => !game.IsWorldTransitioning, 3f);
            var inside = game.CurrentInterior;
            Assert.That(inside.Id, Is.EqualTo("general-store"));
            Assert.That(game.MapBounds, Is.EqualTo(inside.MapBounds));
            Assert.That(game.SharesMap(store.transform.position), Is.False);
            Assert.That(game.TryMapGround(Vector2.one * .5f, out var floor), Is.True);
            Assert.That(floor.collider, Is.SameAs(inside.Floor));
            Assert.That(game.WorldCamera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
            Assert.That(game.WorldCamera.backgroundColor, Is.EqualTo(Color.black));
            Assert.That(game.WorldCamera.cullingMask & (1 << VillageWeather.SkyLayer), Is.Zero);

            game.State.AdvanceTime((20f * 60f + 10f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            Assert.That(store.IsOpen, Is.False);
            Assert.That(store.ShowNameByDefault, Is.True);
            Assert.That(inside.Exit.IsOpen, Is.True);
            Assert.That(inside.Exit.ShowNameByDefault, Is.True);
            Assert.That(inside.Exit.DisplayName, Is.EqualTo("솔바람 마을"));
            var save = game.CaptureSave();
            Assert.That(save.interior.id, Is.EqualTo(inside.Id));
            yield return ReopenWorld(save);
            inside = game.CurrentInterior;
            Assert.That(inside.Id, Is.EqualTo("general-store"));
            Assert.That(game.WorldCamera.backgroundColor, Is.EqualTo(Color.black));
            store = inside.Entrance;
            Assert.That(store.IsOpen, Is.False);

            inside.Exit.RequestInteraction(game.Worker);
            yield return Until(() => game.CurrentInterior == null, 3f);
            yield return Until(() => !game.IsWorldTransitioning, 3f);
            Assert.That(game.WorldCamera.clearFlags, Is.EqualTo(outdoorClear));
            Assert.That(game.WorldCamera.cullingMask, Is.EqualTo(outdoorMask));
            Assert.That(game.Worker.InReach(store.Approach.position, 1f), Is.True);
            store.RequestInteraction(game.Worker);
            yield return null;
            Assert.That(game.CurrentInterior, Is.Null);
        }

        [UnityTest]
        public IEnumerator InventoryDropWaitsForArrival()
        {
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Potato, 3), Is.True);
            var stack = game.State.Inventory.Entries.Single(entry => entry.ItemId == ItemIds.Potato);
            Vector3 destination = NearbyDestination();
            int before = game.GroundItemCount;
            Assert.That(game.Worker.CommandDrop(stack.Id, destination), Is.True);
            yield return null;
            Assert.That(game.State.Inventory.Find(stack.Id).Quantity, Is.EqualTo(3));
            Assert.That(game.GroundItemCount, Is.EqualTo(before));
            game.Worker.Cancel();
            Assert.That(game.Worker.HasPendingDrop, Is.False);
            Assert.That(game.State.Inventory.Find(stack.Id).Quantity, Is.EqualTo(3));

            Assert.That(game.Worker.CommandDrop(stack.Id, destination), Is.True);
            yield return Until(() => game.GroundItemCount == before + 1, 5f);
            var drop = UnityEngine.Object.FindObjectsByType<GroundPickup>(FindObjectsSortMode.None)
                .Single(i => i.ItemId == ItemIds.Potato && i.Quantity == 3);
            Assert.That(game.State.Inventory.Find(stack.Id), Is.Null);
            Assert.That(drop.DropRecord.ownerId, Is.EqualTo(game.Worker.PlayerId));
            Assert.That(drop.DropRecord.CanCollect("another-player", drop.DropRecord.reservedUntilUtc - 1), Is.False);
            Assert.That(drop.DropRecord.CanCollect("another-player", drop.DropRecord.reservedUntilUtc), Is.True);
            Assert.That(Vector2.Distance(new Vector2(drop.LandingPosition.x, drop.LandingPosition.z),
                new Vector2(destination.x, destination.z)), Is.LessThan(.01f));
        }

        [UnityTest]
        public IEnumerator ExpiredGroundDropsLoadAsOnePileWithTheCombinedName()
        {
            Vector3 position = game.Worker.StandingPosition;
            long expired = GroundDropSave.UtcNow - 1;
            var save = game.CaptureSave();
            save.drops = new[]
            {
                new GroundDropSave { id = "first-potatoes", itemId = ItemIds.Potato, quantity = 50, ownerId = game.Worker.PlayerId,
                    reservedUntilUtc = expired, x = position.x + .5f, z = position.z },
                new GroundDropSave { id = "second-potatoes", itemId = ItemIds.Potato, quantity = 75, ownerId = "another-player",
                    reservedUntilUtc = expired, x = position.x + 1f, z = position.z }
            };
            yield return ReopenWorld(save);
            var pile = UnityEngine.Object.FindObjectsByType<GroundPickup>(FindObjectsSortMode.None)
                .Single(item => item.ItemId == ItemIds.Potato);
            Assert.That(pile.Quantity, Is.EqualTo(125));
            Assert.That(pile.DisplayName, Is.EqualTo("감자(125)"));
            Assert.That(game.TryCollectPickup(pile), Is.True);
            Assert.That(game.State.Inventory.Count(ItemIds.Potato), Is.EqualTo(125));
        }

        [UnityTest]
        public IEnumerator GroundDropsReuseTheSameInstanceWithNewItemDataAndOneLandingEvent()
        {
            Vector3 destination = game.Worker.transform.position + Vector3.right * 1.9f;
            var potato = DropStack(ItemIds.Potato, 3, destination);
            var firstFilter = potato.GetComponentInChildren<MeshFilter>();
            Mesh firstMesh = firstFilter.sharedMesh;
            Assert.That(firstMesh, Is.Not.Null);
            long firstGeneration = potato.InteractionGeneration;
            yield return Until(() => FindPickupName(potato) != null, 2f);
            var oldName = FindPickupName(potato);
            int previousLandings = 0;
            potato.Landed += _ => previousLandings++;
            Assert.That(game.TryCollectPickup(potato), Is.True);
            Assert.That(potato.gameObject.activeSelf, Is.False);

            var egg = DropStack(ItemIds.Egg, 1, destination);
            Assert.That(egg, Is.SameAs(potato));
            Assert.That(egg.Quantity, Is.EqualTo(1));
            Assert.That(egg.DisplayName, Is.EqualTo(game.Settings.FindItem(ItemIds.Egg).DisplayName));
            Assert.That(egg.InteractionGeneration, Is.GreaterThan(firstGeneration));
            Assert.That(egg.IsInFlight, Is.True);
            Assert.That(egg.GetComponentInChildren<MeshFilter>(), Is.SameAs(firstFilter));
            Assert.That(firstFilter.sharedMesh, Is.Not.Null.And.Not.SameAs(firstMesh));
            Assert.That(oldName.Target, Is.Null, "The old nameplate cannot select a reused drop.");

            int landings = 0;
            egg.Landed += _ => landings++;
            yield return Until(() => FindPickupName(egg) != null && landings > 0, 3f);
            Assert.That(FindPickupName(egg), Is.SameAs(oldName));
            Assert.That(landings, Is.EqualTo(1));
            Assert.That(previousLandings, Is.Zero);
        }

        [UnityTest]
        public IEnumerator PickupTrailAndArrivalParticlesReturnClearedAndPlayAgain()
        {
            var effects = UnityEngine.Object.FindFirstObjectByType<VillageEffects>();
            Transform worker = game.Worker.transform;
            Vector3 start = worker.position + Vector3.right;
            effects.PlayPickupTrail(start, worker);
            var flight = effects.GetComponentsInChildren<LootFlightTrail>().Single();
            var trail = flight.GetComponent<TrailRenderer>();

            yield return Until(() => !flight.gameObject.activeSelf, 3f);
            Assert.That(trail.positionCount, Is.Zero);
            Assert.That(trail.emitting, Is.False);
            var particle = effects.GetComponentsInChildren<ParticleSystem>().First();
            yield return Until(() => !particle.gameObject.activeInHierarchy, 6f);
            Assert.That(particle.particleCount, Is.Zero);

            start = worker.position + Vector3.left;
            effects.PlayPickupTrail(start, worker);
            Assert.That(effects.GetComponentsInChildren<LootFlightTrail>().Single(), Is.SameAs(flight));
            Assert.That(flight.transform.position, Is.EqualTo(start));
            Assert.That(trail.emitting, Is.True);
            yield return Until(() => particle.gameObject.activeInHierarchy, 3f);
        }

        private GroundPickup DropStack(string itemId, int quantity, Vector3 destination)
        {
            Assert.That(game.State.Inventory.TryAdd(itemId, quantity), Is.True);
            var stack = game.State.Inventory.Entries.Single(entry => entry.ItemId == itemId);
            Assert.That(game.Worker.CommandDrop(stack.Id, destination), Is.True);
            return WorldInteractable.Active.OfType<GroundPickup>().Single(item => item.ItemId == itemId);
        }

        private static WorldNameplateView FindPickupName(GroundPickup item) =>
            UnityEngine.Object.FindObjectsByType<WorldNameplateView>(FindObjectsSortMode.None).SingleOrDefault(view => view.Target == item);

        private bool NpcIsSaying(string line) => game.Hud.GetComponentsInChildren<ConversationThoughtView>(true)
            .Any(thought => thought.Interaction.IsActive && thought.Interaction.Line == line);

        private Vector3 NearbyDestination(float distance = 3.5f, bool direct = false)
        {
            var worker = game.Worker.transform;
            var agent = worker.GetComponent<NavMeshAgent>();
            var path = new NavMeshPath();
            for (int angle = 0; angle < 360; angle += 45)
            {
                var point = worker.position + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                if (NavMesh.SamplePosition(point, out var hit, .7f, NavMesh.AllAreas) && agent.CalculatePath(hit.position, path)
                    && path.status == NavMeshPathStatus.PathComplete && (!direct || !agent.Raycast(hit.position, out _)))
                    return hit.position;
            }
            Assert.Fail("No reachable ground near the village spawn.");
            return default;
        }

        private static IEnumerator Until(Func<bool> condition, float timeout)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(condition(), Is.True, "The expected village interaction did not finish before the timeout.");
        }
    }
}
