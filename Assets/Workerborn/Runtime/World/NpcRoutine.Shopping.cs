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

        private bool AtCheckout => merchant != null && merchant.Routine != null && merchant.Routine.customer == this;
        private bool ReadyToTrade => IsAvailableResident && !character.IsEating && !character.IsStandingUp &&
            FreeToTalk && !AtCheckout && !HoldingConversation;
        private bool OffersMeals => IsAvailableResident && questState == null && mealSchedule == null && !PlayerEngaged;
        private bool CanServeMeals => OffersMeals && !character.IsEating && !character.IsStandingUp &&
            (FreeToTalk || character.Action == WorkerAction.Moving) && !AtCheckout && !HoldingConversation &&
            state is (RoutineState.Inactive or RoutineState.Scheduled or RoutineState.Serving);
        private bool CanVisitPersonalShop => npc.CanInteract && !game.Hud.IsShopOpen &&
            game.Worker.isActiveAndEnabled &&
            (game.Worker.Conversation == null || game.Worker.Conversation.Other(game.Worker) == character) &&
            (game.Worker.ShoppingConversation == null || game.Worker.ShoppingConversation == shoppingInteraction);
        private bool CanBrowsePersonalShop => ReadyToTrade && CanVisitPersonalShop &&
            character.SharesMap(game.Worker.StandingPosition) && character.InReach(game.Worker.StandingPosition, PersonalShopReach) &&
            character.HasDirectPathTo(game.Worker);

        private bool TryStartBrowsing()
        {
            if (Time.time < nextPersonalShopCheck || !CanBrowsePersonalShop ||
                game.State.PersonalShopCatalog.Entries.Count == 0)
                return false;
            nextPersonalShopCheck = Time.time + RetryDelay;
            var listing = game.State.FindPersonalShopOffer(character.CharacterState);
            if (listing == null)
                return false;
            ChangeState(RoutineState.Browsing, keepSeat: true);
            StartPersonalShopping(listing.Id);
            return true;
        }

        private bool StartPersonalShopping(int listingId)
        {
            shoppingInteraction = game.StartConversation(character, null, partner: game.Worker, shopping: true);
            if (shoppingInteraction?.OpenShop() != true)
            {
                EndShoppingInteraction();
                return false;
            }
            personalListing = listingId;
            personalShopCheckoutAt = Time.time + CheckoutDelay;
            nextPersonalShopCheck = Time.time + PersonalShopCooldown;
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

        private bool TryFindMealSeller(out VillageInteractable chosen)
        {
            var playerOffer = CanVisitPersonalShop ? FindPlayerMealOffer() : null;
            float bestCost = playerOffer != null &&
                game.TryMeasureRoute(character, game.Worker.StandingPosition, PersonalShopReach * .6f, out _, out float playerDistance)
                ? playerDistance + npc.Definition.MealCost(playerOffer.Spec) : float.PositiveInfinity;
            chosen = null;
            foreach (var subject in WorldInteractable.Active)
            {
                if (subject is not VillageInteractable seller || seller == npc || !seller.CanInteract ||
                    seller.gameObject.scene != npc.gameObject.scene || seller.Routine is not { CanServeMeals: true, customer: null } ||
                    FindFoodOffer(seller) is not { } food || !game.TryMeasureRoute(character, seller.transform.position,
                        seller.InteractionDistance * .7f, out _, out float distance))
                    continue;
                float cost = distance + npc.Definition.MealCost(food);
                if (cost >= bestCost)
                    continue;
                chosen = seller;
                bestCost = cost;
            }
            return !float.IsPositiveInfinity(bestCost);
        }

        private InventoryEntry FindPlayerMealOffer() => game.State.FindPersonalShopOffer(character.CharacterState, npc.Definition.MealCost);

        private bool PrefersMeal(ItemSpec candidate, ItemSpec current)
        {
            if (current == null)
                return true;
            int comparison = npc.Definition.MealCost(candidate).CompareTo(npc.Definition.MealCost(current));
            return comparison < 0 || comparison == 0 && string.CompareOrdinal(candidate.Id, current.Id) < 0;
        }

        private bool ContinuePlayerFoodShopping()
        {
            if (!shoppingForFoodFromPlayer)
                return false;

            if (!CanVisitPersonalShop)
            {
                StopPlayerFoodApproach();
                return false;
            }
            Vector3 seller = game.Worker.StandingPosition;
            bool approaching = ContinueShopApproach(seller);
            if (character.IsStandingUp || Time.time < shopRetryAt)
                return true;
            shopRetryAt = Time.time + RetryDelay;
            if (FindPlayerMealOffer() == null)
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
            var listing = CanBrowsePersonalShop ? FindPlayerMealOffer() : null;
            return listing != null && StartPersonalShopping(listing.Id);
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
            if (!character.IsLocallyControlled && (character.Action == WorkerAction.Moving || character.IsStandingUp))
                character.Cancel();
        }

        private ItemSpec FindFoodOffer(VillageInteractable seller)
        {
            var state = character.CharacterState;
            string crop = state.Rules.JobItemId;
            long budget = state.Gold;
            if (state.CanSell(crop) && !ItemCatalog.Get(crop).IsFood)
                budget += (long)state.Inventory.AvailableCount(crop) * ItemCatalog.Get(crop).Price;
            ItemSpec best = null;
            if (seller.Definition?.ShopItems == null)
                return null;
            foreach (var item in seller.Definition.ShopItems)
            {
                if (item == null || !ItemCatalog.Contains(item.Id))
                    continue;
                var spec = ItemCatalog.Get(item.Id);
                if (spec.IsFood && state.CanFinishServing(spec) && spec.Price <= budget && PrefersMeal(spec, best) &&
                    (spec.Price > state.Gold || state.Inventory.CanAdd(spec.Id, 1) || state.Gold == spec.Price && spec.Price > 0))
                    best = spec;
            }
            return best;
        }

        private bool ContinueShopping()
        {
            if (ReferenceEquals(merchant, null))
                return false;
            if (merchant == null || !merchant.CanInteract || merchant.Routine is not { OffersMeals: true } || game.IsWorldTransitioning)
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
            if (merchant.Routine is not { CanServeMeals: true, customer: null } || FindFoodOffer(merchant) == null || !game.TryMeasureRoute(character, seller,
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
            if (state != RoutineState.Meal || seller != merchant || seller == null ||
                seller.Routine is not { CanServeMeals: true, customer: null } shop || shop.character.ShoppingConversation != null)
                return;
            conversation?.End();
            shoppingInteraction = game.StartConversation(character, seller, shopping: true);
            if (shoppingInteraction?.OpenShop() != true)
            {
                StopShopping();
                return;
            }
            shop.ChangeState(RoutineState.Serving, keepSeat: true);
            shop.customer = this;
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
            if (!character.IsLocallyControlled && shoppingStep != null && character.IsInteractingWith(shoppingStep))
                character.Cancel();
            shoppingStep = null;
            shopRetryAt = 0f;
        }

        private void EndShoppingInteraction()
        {
            shoppingInteraction?.End();
            shoppingInteraction = null;
        }
    }
}
