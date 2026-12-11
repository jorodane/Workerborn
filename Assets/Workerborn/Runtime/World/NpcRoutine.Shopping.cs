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
        private bool shoppingFromPlayer;
        private string requestedReserve;

        private bool AtCheckout => merchant != null && merchant.Routine != null && merchant.Routine.customer == this;
        private bool ReadyToTrade => IsAvailableResident && !character.IsEating && !character.IsStandingUp &&
            FreeToTalk && !AtCheckout && !HoldingConversation;
        private bool OffersStock => IsAvailableResident && questState == null && mealSchedule == null && !restPeriod && !PlayerEngaged;
        private bool CanServeStock => OffersStock && !character.IsEating && !character.IsStandingUp &&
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
            if (listing == null && (eatingNow || requestedReserve != null))
                listing = FindPlayerRequestedOffer(requestedReserve, eatingNow);
            bool bought = false;
            for (int attempt = 0; listing != null && attempt < 16; attempt++)
            {
                var item = listing.Spec;
                int before = character.CharacterState.Inventory.AvailableCount(item.Id);
                int amount = game.State.MaximumPersonalShopPurchase(character.CharacterState, listing, StockNeeded(item));
                if (amount == 0 || !shoppingInteraction.TryBuy(listing.ItemId, amount, listingId: listing.Id))
                    break;
                bought = true;
                if (character.CharacterState.Inventory.AvailableCount(item.Id) <= before)
                    break;
                if (requestedReserve != null)
                    listing = FindPlayerRequestedOffer(requestedReserve, eatingNow: false);
                else if (item.IsFood)
                    listing = FindPlayerMealOffer(eatingNow);
                else if (StockNeeded(item) > 0)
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

        private bool TryFindSeller(out VillageInteractable chosen, string reserveItem = null)
        {
            var playerOffer = CanVisitPersonalShop ? FindPlayerRequestedOffer(reserveItem) : null;
            float bestCost = playerOffer != null &&
                game.TryMeasureRoute(character, game.Worker.StandingPosition, PersonalShopReach * .6f, out _, out float playerDistance)
                ? playerDistance + OfferCost(playerOffer.Spec, reserveItem) : float.PositiveInfinity;
            chosen = null;
            foreach (var subject in WorldInteractable.Active)
            {
                if (subject is not VillageInteractable seller || seller == npc || !seller.CanInteract ||
                    seller.gameObject.scene != npc.gameObject.scene || seller.Routine is not { CanServeStock: true, customer: null } ||
                    FindStockOffer(seller, reserveItem).Item is not { } food || !game.TryMeasureRoute(character, seller.transform.position,
                        seller.InteractionDistance * .7f, out _, out float distance))
                    continue;
                float cost = distance + OfferCost(food, reserveItem);
                if (cost >= bestCost)
                    continue;
                chosen = seller;
                bestCost = cost;
            }
            return !float.IsPositiveInfinity(bestCost);
        }

        private float OfferCost(ItemSpec item, string reserveItem) =>
            reserveItem == null ? npc.Definition.MealCost(item) : item.Price * .2f;

        private int MealStockNeeded()
        {
            int needed = FestivalStockTarget(npc.Definition.MealStockTarget);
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
            var resident = character.CharacterState;
            int personal = resident.PersonalReserveTarget(item.Id);
            int? authored = npc.Definition.StockTargetFor(item.Id);
            int held = resident.Inventory.AvailableCount(item.Id);
            int explicitNeed = Mathf.Max(0, Mathf.Max(personal, authored.HasValue ? FestivalStockTarget(authored.Value) : 0) - held);
            int meals = item.IsFood ? MealStockNeeded() : 0;
            if (!item.IsFood)
                return explicitNeed;
            int foodNeed = authored.HasValue ? Mathf.Min(meals, explicitNeed) : meals;
            return Mathf.Max(foodNeed, Mathf.Max(0, personal - held));
        }

        private InventoryEntry FindPlayerMealOffer(bool eatingNow = true) =>
            MealStockNeeded() > 0 ? game.State.FindPersonalShopOffer(character.CharacterState, npc.Definition.MealCost, StockNeeded, eatingNow) : null;

        private InventoryEntry FindPlayerRequestedOffer(string reserveItem, bool eatingNow = true) =>
            reserveItem == null ? FindPlayerMealOffer(eatingNow) :
                game.State.FindPersonalShopOffer(character.CharacterState,
                    wanted: item => item.Id == reserveItem ? StockNeeded(item) : 0, eatingNow: false);

        private bool PrefersMeal(ItemSpec candidate, ItemSpec current)
        {
            if (current == null)
                return true;
            int comparison = npc.Definition.MealCost(candidate).CompareTo(npc.Definition.MealCost(current));
            return comparison < 0 || comparison == 0 && string.CompareOrdinal(candidate.Id, current.Id) < 0;
        }

        private bool ContinuePlayerStockShopping()
        {
            if (!shoppingFromPlayer)
                return false;

            if (!CanVisitPersonalShop)
            {
                StopPlayerStockApproach();
                return false;
            }
            Vector3 seller = game.Worker.StandingPosition;
            bool approaching = ContinueShopApproach(seller);
            if (character.IsStandingUp || Time.time < shopRetryAt)
                return true;
            shopRetryAt = Time.time + RetryDelay;
            if (FindPlayerRequestedOffer(requestedReserve) == null)
            {
                StopPlayerStockApproach();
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
            StopPlayerStockApproach();
            return false;
        }

        private bool ArrivedAtPlayerShop()
        {
            if (!shoppingFromPlayer)
                return false;
            StopPlayerStockApproach();
            var listing = CanBrowsePersonalShop ? FindPlayerRequestedOffer(requestedReserve) : null;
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

        private void StopPlayerStockApproach()
        {
            if (!shoppingFromPlayer)
                return;
            shoppingFromPlayer = false;
            shoppingStep = null;
            shopRetryAt = 0f;
            if (!character.IsLocallyControlled && (character.Action == WorkerAction.Moving || character.IsStandingUp))
                character.Cancel();
        }

        private (ItemSpec Item, int Amount, int ListingId) FindStockOffer(VillageInteractable seller, string reserveItem)
        {
            if (reserveItem == null && MealStockNeeded() == 0 || seller == null ||
                !seller.TryGetComponent<HarvestWorker>(out var owner) || owner.IsReplica || owner.CharacterState == null)
                return default;
            var source = owner.CharacterState;
            System.Func<ItemSpec, int> wanted = reserveItem == null ? StockNeeded :
                item => item.Id == reserveItem ? StockNeeded(item) : 0;
            System.Func<ItemSpec, float> cost = reserveItem == null ? npc.Definition.MealCost : null;
            var listing = source.FindPersonalShopOffer(character.CharacterState, cost, wanted);
            return listing == null ? default : (listing.Spec,
                source.MaximumPersonalShopPurchase(character.CharacterState, listing, wanted(listing.Spec)), listing.Id);
        }

        private bool ContinueShopping()
        {
            if (ReferenceEquals(merchant, null))
                return false;
            if (merchant == null || !merchant.CanInteract || merchant.Routine is not { OffersStock: true } || game.IsWorldTransitioning)
            {
                StopShopping();
                return false;
            }

            if (AtCheckout)
            {
                if (shoppingInteraction?.IsActive != true || !merchant.Routine.CanServeStock || !character.SharesMap(merchant.transform.position) ||
                    !character.InReach(merchant.transform.position, merchant.InteractionDistance))
                {
                    StopShopping();
                    return false;
                }
                if (!checkedOut && Time.time >= checkoutAt)
                {
                    checkedOut = true;
                    BuyStock();
                    conversationEndsAt = Time.time + ReceiptSeconds;
                }
                if (checkedOut && Time.time >= conversationEndsAt)
                    StopShopping();
                return true;
            }
            Vector3 seller = merchant.transform.position;
            if (character.IsStandingUp || ContinueShopApproach(seller) || Time.time < shopRetryAt)
                return true;
            if (merchant.Routine is not { CanServeStock: true, customer: null } || FindStockOffer(merchant, requestedReserve).Amount == 0 || !game.TryMeasureRoute(character, seller,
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
            if (state is not (RoutineState.Meal or RoutineState.Stocking) || seller != merchant || seller == null ||
                seller.Routine is not { CanServeStock: true, customer: null } shop || shop.character.ShoppingConversation != null)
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

        private void BuyStock()
        {
            // One trip can fill the requested reserve across several stacks.
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var (item, amount, listingId) = FindStockOffer(merchant, requestedReserve);
                if (item == null || amount <= 0)
                    break;
                int before = character.CharacterState.Inventory.AvailableCount(item.Id);
                if (!shoppingInteraction.TryBuy(item.Id, amount, listingId: listingId) ||
                    character.CharacterState.Inventory.AvailableCount(item.Id) <= before)
                    break;
            }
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
