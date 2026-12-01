using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private const float CheckoutDelay = .85f;
        private const float ConversationSeconds = 1.9f;
        private const float PersonalShopReach = 3f;
        private const float PersonalShopCooldown = 18f;
        private VillageInteractable merchant;
        private WorldInteractable shoppingStep;
        private NpcRoutine customer;
        private float shopRetryAt;
        private float checkoutAt, conversationEndsAt;
        private bool checkedOut;
        private ConversationInteraction shoppingInteraction;
        private int personalListing;
        private float nextPersonalShopCheck, personalShopCheckoutAt;
        private bool shoppingForFoodFromPlayer;
        internal Vector3? ReturnPoint { get; set; }

        private bool AtCheckout => merchant != null && merchant.Routine != null && merchant.Routine.customer == this;
        private bool ReadyToTrade => IsAvailableResident && !character.IsEating && !character.IsStandingUp &&
            FreeToTalk && !AtCheckout && !HoldingConversation;
        private bool CanServeMeals => IsAvailableResident && !character.IsEating && !character.IsStandingUp &&
            (FreeToTalk || character.Action == WorkerAction.Moving) && !AtCheckout && !HoldingConversation &&
            personalListing == 0 && !PlayerEngaged;
        private bool CanVisitPersonalShop => npc.CanInteract && !game.Hud.IsShopOpen &&
            game.Worker.isActiveAndEnabled &&
            (game.Worker.Conversation == null || game.Worker.Conversation.Other(game.Worker) == character) &&
            (game.Worker.ShoppingConversation == null || game.Worker.ShoppingConversation == shoppingInteraction);
        private bool CanBrowsePersonalShop => ReadyToTrade && CanVisitPersonalShop &&
            character.SharesMap(game.Worker.StandingPosition) && character.InReach(game.Worker.StandingPosition, PersonalShopReach) &&
            character.HasDirectPathTo(game.Worker);

        private bool BrowsePersonalShop(bool foodOnly = false)
        {
            if ((!foodOnly && Time.time < nextPersonalShopCheck) || !CanBrowsePersonalShop ||
                game.State.PersonalShopCatalog.Entries.Count == 0)
                return false;
            nextPersonalShopCheck = Time.time + RetryDelay;
            var listing = game.State.FindPersonalShopOffer(character.CharacterState, foodOnly);
            if (listing == null)
                return false;
            shoppingInteraction = game.StartConversation(character, null, partner: game.Worker, shopping: true);
            if (shoppingInteraction?.OpenShop() != true)
            {
                EndShoppingInteraction();
                return false;
            }
            personalListing = listing.Id;
            personalShopCheckoutAt = Time.time + CheckoutDelay;
            nextPersonalShopCheck = Time.time + PersonalShopCooldown;
            character.FaceConversationPartner(game.Worker.StandingPosition);
            return true;
        }

        private bool ContinuePersonalShopping()
        {
            if (personalListing == 0)
                return false;
            if (shoppingInteraction?.IsActive != true || !CanBrowsePersonalShop)
            {
                StopPersonalShopping();
                return false;
            }
            if (Time.time < personalShopCheckoutAt)
                return true;
            var listing = game.State.FindPersonalShopListing(personalListing);
            if (listing != null && shoppingInteraction.TryBuy(listing.ItemId, 1, listingId: personalListing))
            {
                personalListing = -1;
                personalShopCheckoutAt = Time.time + ConversationSeconds - CheckoutDelay;
                return true;
            }
            StopPersonalShopping();
            return false;
        }

        private void StopPersonalShopping()
        {
            if (personalListing == 0)
                return;
            personalListing = 0;
            EndShoppingInteraction();
        }

        private bool PlanFoodShopping()
        {
            var state = character.CharacterState;
            float nearest = CanVisitPersonalShop && game.State.FindPersonalShopOffer(state, foodOnly: true) != null &&
                game.TryMeasureRoute(character, game.Worker.StandingPosition, PersonalShopReach * .6f, out _, out float playerDistance)
                ? playerDistance : float.PositiveInfinity;
            VillageInteractable chosen = null;
            foreach (var subject in WorldInteractable.Active)
            {
                if (subject is not VillageInteractable seller || seller == npc || !seller.CanInteract ||
                    seller.gameObject.scene != npc.gameObject.scene || seller.Routine is not { IsAvailableResident: true, PlayerEngaged: false } ||
                    FindFoodOffer(seller) == null || !game.TryMeasureRoute(character, seller.transform.position,
                        seller.InteractionDistance * .7f, out _, out float distance) || distance >= nearest)
                    continue;
                chosen = seller;
                nearest = distance;
            }
            if (float.IsPositiveInfinity(nearest))
                return false;

            ReturnPoint ??= character.StandingPosition;
            planned = false;
            goal = default;
            merchant = chosen;
            shoppingForFoodFromPlayer = chosen == null;
            return shoppingForFoodFromPlayer ? ContinuePlayerFoodShopping() : ContinueShopping();
        }

        private bool ContinuePlayerFoodShopping()
        {
            if (!shoppingForFoodFromPlayer)
                return false;

            var state = character.CharacterState;
            if (!state.WantsMeal || !CanVisitPersonalShop)
            {
                StopPlayerFoodApproach();
                return false;
            }
            Vector3 seller = game.Worker.StandingPosition;
            bool approaching = ContinueShopApproach(seller);
            if (character.IsStandingUp || Time.time < shopRetryAt)
                return true;
            shopRetryAt = Time.time + RetryDelay;
            if (game.State.FindPersonalShopOffer(state, foodOnly: true) == null)
            {
                StopPlayerFoodApproach();
                return false;
            }
            if (approaching)
                return true;
            if (CanBrowsePersonalShop)
                return ArrivedAtPlayerShop();
            if (game.TryMeasureRoute(character, seller, PersonalShopReach * .6f, out var door, out _))
            {
                if (door != null)
                {
                    shoppingStep = door;
                    door.RequestInteraction(character);
                    return true;
                }
                shoppingStep = null;
                if (character.CommandApproachCharacter(game.Worker, PersonalShopReach, () => ArrivedAtPlayerShop()))
                    return true;
            }
            StopPlayerFoodApproach();
            return false;
        }

        private bool ArrivedAtPlayerShop()
        {
            if (!shoppingForFoodFromPlayer)
                return false;
            StopPlayerFoodApproach();
            return BrowsePersonalShop(foodOnly: true);
        }

        private bool ContinueShopApproach(Vector3 seller)
        {
            if (character.Action != WorkerAction.Moving)
                return false;
            if (shoppingStep is VillageBuildingDoor door && character.IsInteractingWith(door))
            {
                if (door == game.DoorToward(character.StandingPosition, seller))
                    return true;
                character.Cancel();
                shoppingStep = null;
                shopRetryAt = 0f;
            }
            else if ((merchant != null && character.IsInteractingWith(merchant)) || character.IsApproachingCharacter(game.Worker))
                return true;
            return false;
        }

        private void StopPlayerFoodApproach()
        {
            if (!shoppingForFoodFromPlayer)
                return;
            shoppingForFoodFromPlayer = false;
            shoppingStep = null;
            shopRetryAt = 0f;
            if (character.Action == WorkerAction.Moving || character.IsStandingUp)
                character.Cancel();
        }

        private ItemSpec FindFoodOffer(VillageInteractable seller)
        {
            var state = character.CharacterState;
            string crop = state.Rules.JobItemId;
            long budget = state.Gold;
            if (state.CanSell(crop) && !ItemCatalog.Get(crop).IsFood)
                budget += (long)state.Inventory.AvailableCount(crop) * ItemCatalog.Get(crop).Price;
            ItemSpec cheapest = null;
            if (seller.Definition?.ShopItems == null)
                return null;
            foreach (var item in seller.Definition.ShopItems)
            {
                if (item == null || !ItemCatalog.Contains(item.Id))
                    continue;
                var spec = ItemCatalog.Get(item.Id);
                if (spec.IsFood && state.CanFinishServing(spec) && spec.Price <= budget && (cheapest == null || spec.Price < cheapest.Price) &&
                    (spec.Price > state.Gold || state.Inventory.CanAdd(spec.Id, 1) || state.Gold == spec.Price && spec.Price > 0))
                    cheapest = spec;
            }
            return cheapest;
        }

        private bool ContinueShopping()
        {
            if (ReferenceEquals(merchant, null))
                return false;
            if (merchant == null || !merchant.CanInteract || (!checkedOut && !character.CharacterState.WantsMeal) ||
                merchant.Routine is not { IsAvailableResident: true, PlayerEngaged: false } || game.IsWorldTransitioning)
            {
                StopShopping();
                return false;
            }

            if (AtCheckout)
            {
                if (shoppingInteraction?.IsActive != true || !merchant.Routine.CanServeMeals || !character.SharesMap(merchant.transform.position) ||
                    !character.InReach(merchant.transform.position, merchant.InteractionDistance))
                {
                    StopShopping();
                    return false;
                }
                if (!checkedOut && Time.time >= checkoutAt)
                {
                    checkedOut = true;
                    BuyMeal();
                }
                if (Time.time >= conversationEndsAt)
                    StopShopping();
                return true;
            }
            Vector3 seller = merchant.transform.position;
            if (character.IsStandingUp || ContinueShopApproach(seller) || Time.time < shopRetryAt)
                return true;
            if (FindFoodOffer(merchant) == null || !game.TryMeasureRoute(character, seller,
                merchant.InteractionDistance * .7f, out var door, out _))
            {
                StopShopping();
                return false;
            }
            shopRetryAt = Time.time + RetryDelay;
            shoppingStep = (WorldInteractable)door ?? merchant;
            shoppingStep.RequestInteraction(character);
            return true;
        }

        private void ArrivedAtShop(VillageInteractable seller)
        {
            if (seller != merchant || seller == null || !character.CharacterState.WantsMeal ||
                seller.Routine is not { CanServeMeals: true, customer: null } shop || shop.character.ShoppingConversation != null)
                return;
            conversation?.End();
            seller.Routine.conversation?.End();
            shoppingInteraction = game.StartConversation(character, seller, shopping: true);
            if (shoppingInteraction?.OpenShop() != true)
            {
                StopShopping();
                return;
            }
            shop.customer = this;
            if (shop.character.Action == WorkerAction.Moving)
                shop.character.Cancel();
            shop.character.FaceConversationPartner(character.StandingPosition);
            shoppingStep = null;
            checkoutAt = Time.time + CheckoutDelay;
            conversationEndsAt = Time.time + ConversationSeconds;
            checkedOut = false;
        }

        private void BuyMeal()
        {
            var food = FindFoodOffer(merchant);
            if (food == null)
                return;
            var state = character.CharacterState;
            string crop = state.Rules.JobItemId;
            if (state.Gold < food.Price && state.CanSell(crop) && !ItemCatalog.Get(crop).IsFood)
            {
                int price = ItemCatalog.Get(crop).Price;
                if (price > 0)
                    while (state.Gold < food.Price)
                    {
                        InventoryEntry bundle = null;
                        foreach (var entry in state.Inventory.Entries)
                            if (entry.ItemId == crop && !entry.IsListed)
                            {
                                bundle = entry;
                                break;
                            }
                        long needed = ((long)food.Price - state.Gold + price - 1) / price;
                        if (bundle == null || !shoppingInteraction.TrySell(bundle.Id, (int)System.Math.Min(bundle.Quantity, needed)))
                            return;
                    }
            }
            shoppingInteraction.TryBuy(food.Id, 1);
        }

        private void StopShopping()
        {
            if (AtCheckout)
                merchant.Routine.customer = null;
            EndShoppingInteraction();
            merchant = null;
            checkedOut = false;
            if (shoppingStep != null && character.IsInteractingWith(shoppingStep))
                character.Cancel();
            shoppingStep = null;
            shopRetryAt = 0f;
        }

        private void EndShoppingInteraction()
        {
            shoppingInteraction?.End();
            shoppingInteraction = null;
        }

        private bool ReturnToActivity()
        {
            if (ReturnPoint is not Vector3 origin)
                return false;
            if (character.Action == WorkerAction.Moving || character.IsStandingUp || Time.time < shopRetryAt)
                return true;
            shopRetryAt = Time.time + RetryDelay;
            if (!character.SharesMap(origin))
            {
                game.DoorToward(character.StandingPosition, origin)?.RequestInteraction(character);
                return true;
            }

            if (character.InReach(origin, .8f) || !character.TryGetReachablePoint(origin, 0f, out var point))
            {
                ReturnPoint = null;
                return false;
            }
            character.CommandMove(point, walk: true);
            return true;
        }
    }
}
