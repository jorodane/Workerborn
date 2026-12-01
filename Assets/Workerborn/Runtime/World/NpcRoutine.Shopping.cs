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
        private Vector3 playerShopApproach;
        internal Vector3? ReturnPoint { get; set; }

        private bool AtCheckout => merchant != null && merchant.Routine != null && merchant.Routine.customer == this;
        private bool ReadyToTrade => IsAvailableResident && !character.IsEating && !character.IsStandingUp &&
            FreeToTalk && !AtCheckout && !HoldingConversation;
        private bool AvailableToTrade => ReadyToTrade && personalListing == 0 && !PlayerEngaged;
        private bool CanVisitPersonalShop => npc.CanInteract && !game.Hud.IsShopOpen &&
            character.SharesMap(game.Worker.StandingPosition) &&
            (game.Worker.Conversation == null || game.Worker.Conversation.Other(game.Worker) == character) &&
            (game.Worker.ShoppingConversation == null || game.Worker.ShoppingConversation == shoppingInteraction);
        private bool CanBrowsePersonalShop => ReadyToTrade && CanVisitPersonalShop &&
            character.InReach(game.Worker.StandingPosition, PersonalShopReach) && character.HasDirectPathTo(game.Worker);

        private bool BrowsePersonalShop(bool foodOnly = false)
        {
            if ((!foodOnly && Time.time < nextPersonalShopCheck) || !CanBrowsePersonalShop ||
                game.State.PersonalShop.Entries.Count == 0)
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
            shoppingInteraction.PresentLine(character, "안녕하세요. 물건 좀 봐도 될까요?");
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
            var listing = game.State.PersonalShop.Find(personalListing);
            if (listing != null && shoppingInteraction.TryBuy(listing.ItemId, 1, listingId: personalListing))
            {
                shoppingInteraction.PresentLine(character, $"{listing.Spec.Name} 하나 살게요.");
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
                character.TryGetReachablePoint(game.Worker.StandingPosition, PersonalShopReach * .6f, out _, out float playerDistance)
                ? playerDistance : float.PositiveInfinity;
            VillageInteractable chosen = null;
            foreach (var subject in WorldInteractable.Active)
            {
                if (subject is not VillageInteractable seller || seller == npc || !seller.CanInteract ||
                    seller.gameObject.scene != npc.gameObject.scene || seller.Routine is not { AvailableToTrade: true, customer: null } ||
                    FindFoodOffer(seller) == null || !TryShopStep(seller, out _, out float distance) || distance >= nearest)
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
            if (character.IsStandingUp || Time.time < shopRetryAt)
                return true;
            if (game.State.FindPersonalShopOffer(state, foodOnly: true) == null)
            {
                StopPlayerFoodApproach();
                return false;
            }
            if (CanBrowsePersonalShop)
            {
                StopPlayerFoodApproach();
                return BrowsePersonalShop(foodOnly: true);
            }
            Vector3 seller = game.Worker.StandingPosition;
            shopRetryAt = Time.time + RetryDelay;
            if (character.Action == WorkerAction.Moving && (seller - playerShopApproach).sqrMagnitude < .7f * .7f)
                return true;
            if (!character.TryGetReachablePoint(seller, PersonalShopReach * .6f, out var point))
            {
                StopPlayerFoodApproach();
                return false;
            }
            // Approach the seller directly if the closer point is across an obstacle.
            if (character.InReach(point, .35f))
                point = seller;
            playerShopApproach = seller;
            character.CommandMove(point, walk: true);
            return true;
        }

        private void StopPlayerFoodApproach()
        {
            if (!shoppingForFoodFromPlayer)
                return;
            shoppingForFoodFromPlayer = false;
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
                budget += (long)state.Inventory.Count(crop) * ItemCatalog.Get(crop).Price;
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

        private bool TryShopStep(VillageInteractable seller, out WorldInteractable step, out float distance)
        {
            step = game.ShopApproach(character, seller);
            distance = 0f;
            if (step == null || !step.CanInteract)
                return false;
            var door = step as VillageBuildingDoor;
            Vector3 target = door != null ? door.Approach.position : seller.transform.position;
            if (door != null)
                target = game.SurfacePosition(target.x, target.z);
            float offset = door != null ? 0f : seller.InteractionDistance * .7f;
            return character.TryGetReachablePoint(target, offset, out _, out distance);
        }

        private bool ContinueShopping()
        {
            if (ReferenceEquals(merchant, null))
                return false;
            if (merchant == null || !merchant.CanInteract || (!checkedOut && !character.CharacterState.WantsMeal) ||
                merchant.Routine == null || !merchant.Routine.IsAvailableResident || game.IsWorldTransitioning)
            {
                StopShopping();
                return false;
            }

            if (AtCheckout)
            {
                if (shoppingInteraction?.IsActive != true || !merchant.Routine.AvailableToTrade || !character.SharesMap(merchant.transform.position) ||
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
            if (character.IsStandingUp || character.Action == WorkerAction.Moving || Time.time < shopRetryAt)
                return true;
            if (FindFoodOffer(merchant) == null || !TryShopStep(merchant, out var next, out _))
            {
                StopShopping();
                return false;
            }
            shopRetryAt = Time.time + RetryDelay;
            if (next == merchant && (!merchant.Routine.AvailableToTrade || merchant.Routine.customer != null))
                return true;
            shoppingStep = next;
            next.RequestInteraction(character);
            return true;
        }

        private void ArrivedAtShop(VillageInteractable seller)
        {
            if (seller != merchant || seller == null || !character.CharacterState.WantsMeal ||
                seller.Routine == null || !seller.Routine.AvailableToTrade || seller.Routine.customer != null)
                return;
            conversation?.End();
            seller.Routine.conversation?.End();
            shoppingInteraction = game.StartConversation(character, seller, shopping: true);
            if (shoppingInteraction?.OpenShop() != true)
            {
                StopShopping();
                return;
            }
            seller.Routine.customer = this;
            seller.Routine.character.FaceConversationPartner(character.StandingPosition);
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
                            if (entry.ItemId == crop)
                            {
                                bundle = entry;
                                break;
                            }
                        long needed = ((long)food.Price - state.Gold + price - 1) / price;
                        if (bundle == null || !shoppingInteraction.TrySell(bundle.Id, (int)System.Math.Min(bundle.Quantity, needed)))
                            return;
                    }
            }
            if (shoppingInteraction.TryBuy(food.Id, 1))
                shoppingInteraction.PresentLine(character, $"{food.Name} 하나 살게요.");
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
