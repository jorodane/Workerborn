using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private const float SelectionSeconds = 3f;
        private const float ReceiptSeconds = 2.5f;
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
        private bool OffersMeals => IsAvailableResident && questState == null && mealSchedule == null && !restPeriod && !PlayerEngaged;
        private bool CanServeMeals => OffersMeals && !character.IsEating && !character.IsStandingUp &&
            (FreeToTalk || character.Action == WorkerAction.Moving) && !AtCheckout && !HoldingConversation &&
            state is (RoutineState.Inactive or RoutineState.Scheduled or RoutineState.Serving);
        private bool CanVisitPersonalShop => npc.CanInteract && !game.Hud.IsShopOpen &&
            game.Worker.isActiveAndEnabled && game.CanVisitArea(character, game.Worker.StandingPosition) &&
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
            var listing = game.State.FindPersonalShopOffer(character.CharacterState, wanted: StockNeeded);
            if (listing == null)
                return false;
            ChangeState(RoutineState.Browsing, keepSeat: true);
            return StartPersonalShopping(listing.Id);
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
            personalShopCheckoutAt = Time.time + Mathf.Max(SelectionSeconds, ConversationInteraction.ReadingSeconds(shoppingInteraction.Line));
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
            if (personalListing > 0 && BuyPersonalStock())
            {
                personalListing = -1;
                personalShopCheckoutAt = Time.time + ReceiptSeconds;
                return true;
            }
            StopPersonalShopping();
            return false;
        }

        private bool BuyPersonalStock()
        {
            bool eatingNow = state == RoutineState.Meal;
            var listing = game.State.FindPersonalShopListing(personalListing);
            if (listing == null && eatingNow)
                listing = FindPlayerMealOffer();
            bool bought = false;
            while (listing != null)
            {
                var item = listing.Spec;
                int amount = game.State.MaximumPersonalShopPurchase(character.CharacterState, listing, StockNeeded(item));
                if (amount == 0 || !shoppingInteraction.TryBuy(listing.ItemId, amount, listingId: listing.Id))
                    break;
                bought = true;
                if (item.IsFood)
                    listing = FindPlayerMealOffer(eatingNow);
                else if (npc.Definition.StockTargetFor(item.Id) != null && StockNeeded(item) > 0)
                    listing = game.State.FindPersonalShopOffer(character.CharacterState, wanted: offer => offer.Id == item.Id ? StockNeeded(offer) : 0);
                else
                    break;
            }
            return bought;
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
                    FindFoodOffer(seller).Food is not { } food || !game.TryMeasureRoute(character, seller.transform.position,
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

        private int MealStockNeeded()
        {
            int needed = npc.Definition.MealStockTarget;
            foreach (var entry in character.CharacterState.Inventory.Entries)
            {
                if (entry.IsListed || !entry.Spec.IsFood)
                    continue;
                needed -= entry.Quantity;
                if (needed <= 0)
                    return 0;
            }
            return needed;
        }

        private int StockNeeded(ItemSpec item)
        {
            int remaining = item.IsFood ? MealStockNeeded() : 1;
            if (npc.Definition.StockTargetFor(item.Id) is not int target)
                return remaining;
            int needed = Mathf.Max(0, target - character.CharacterState.Inventory.AvailableCount(item.Id));
            return item.IsFood ? Mathf.Min(remaining, needed) : needed;
        }

        private InventoryEntry FindPlayerMealOffer(bool eatingNow = true)
        {
            return MealStockNeeded() > 0
                ? game.State.FindPersonalShopOffer(character.CharacterState, npc.Definition.MealCost, StockNeeded, eatingNow) : null;
        }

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

        private (ItemSpec Food, int Amount) FindFoodOffer(VillageInteractable seller)
        {
            var state = character.CharacterState;
            int needed = MealStockNeeded();
            if (needed == 0 || seller.Definition?.ShopItems == null)
                return default;
            string goods = npc.Definition.Job?.Item?.Id;
            var produce = state.CanSell(goods) ? ItemCatalog.Get(goods) : null;
            int producePrice = produce is { IsFood: false } ? produce.Price : 0;
            long proceeds = producePrice > 0 ? (long)state.Inventory.AvailableCount(produce.Id) * producePrice : 0;
            long budget = System.Math.Min(int.MaxValue, state.Gold + proceeds);
            ItemSpec best = null;
            int amount = 0;
            foreach (var item in seller.Definition.ShopItems)
            {
                if (item == null || !ItemCatalog.Contains(item.Id))
                    continue;
                var spec = ItemCatalog.Get(item.Id);
                if (!spec.IsFood || !state.CanFinishServing(spec) || !PrefersMeal(spec, best))
                    continue;
                int limit = Mathf.Min(StockNeeded(spec), VillageState.PurchaseLimit(spec));
                if (spec.Price > 0)
                    limit = (int)System.Math.Min(limit, budget / spec.Price);
                for (int count = limit; count > 0; count--)
                {
                    int cost = count * spec.Price;
                    var inventory = state.Inventory.Copy();
                    if (cost > state.Gold)
                    {
                        int cropCount = (int)(((long)cost - state.Gold + producePrice - 1) / producePrice);
                        long payment = (long)cropCount * producePrice;
                        if (payment > int.MaxValue || !inventory.TryExchange(produce.Id, cropCount, ItemIds.Gold, (int)payment))
                            continue;
                    }
                    if (!inventory.TryExchange(ItemIds.Gold, cost, spec.Id, count))
                        continue;
                    best = spec;
                    amount = count;
                    break;
                }
            }
            return (best, amount);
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
                    conversationEndsAt = Time.time + ReceiptSeconds;
                }
                if (checkedOut && Time.time >= conversationEndsAt)
                    StopShopping();
                return true;
            }
            Vector3 seller = merchant.transform.position;
            if (character.IsStandingUp || ContinueShopApproach(seller) || Time.time < shopRetryAt)
                return true;
            if (merchant.Routine is not { CanServeMeals: true, customer: null } || FindFoodOffer(merchant).Amount == 0 || !game.TryMeasureRoute(character, seller,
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
            checkoutAt = Time.time + Mathf.Max(SelectionSeconds, ConversationInteraction.ReadingSeconds(shoppingInteraction.Line));
            checkedOut = false;
        }

        private void BuyMeal()
        {
            var (food, amount) = FindFoodOffer(merchant);
            if (food == null)
                return;
            var state = character.CharacterState;
            string crop = npc.Definition.Job?.Item?.Id;
            int cost = food.Price * amount;
            if (state.Gold < cost)
            {
                int price = ItemCatalog.Get(crop).Price;
                while (state.Gold < cost)
                {
                    InventoryEntry bundle = null;
                    for (int i = state.Inventory.Entries.Count - 1; i >= 0; i--)
                    {
                        var entry = state.Inventory.Entries[i];
                        if (entry.ItemId != crop || entry.IsListed)
                            continue;
                        bundle = entry;
                        break;
                    }
                    long needed = ((long)cost - state.Gold + price - 1) / price;
                    if (bundle == null || !shoppingInteraction.TrySell(bundle.Id, (int)System.Math.Min(bundle.Quantity, needed)))
                        return;
                }
            }
            shoppingInteraction.TryBuy(food.Id, amount);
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
