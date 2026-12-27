using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private int greetedEra = -1, greetedVisitor = -1;
        private double greetedDeparture;

        // Use the real shop in selection mode. Keep the dialogue active and never
        // grant the player purchase, sale, cursor or quantity rights over this stock.
        private int recommendationCounter = -1;
        internal bool Recommending => recommendationCounter >= 0;
        private float StockHeight => views["shop"].Rect.rect.height;
        internal float RecommendationHeight => 12 + StockHeight * RecommendationScale;
        private float RecommendationScale => Mathf.Min(1, (CanvasRect.rect.width - 24) / 490f,
            CanvasRect.rect.height * .51f / Mathf.Max(1, StockHeight));

        internal bool ChooseRecommendation(ConversationWindowView source, int shop, int who)
        {
            if (WorldActionsLocked || IsHoldingItem || !source.IsOpen || dialogueTarget is not MarketKeeper clerk ||
                clerk.Neighbour != who || shop < 0 || game.State.CustomerAt(who, game.LegendPlayerId) != shop) return false;
            recommendationCounter = shop;
            if (OpenWindow("shop") is not ShopWindowView panel)
            {
                recommendationCounter = -1;
                return false;
            }
            panel.Open(dialogueInteraction, source: source, counter: shop);
            PlaceRecommendation(source.Rect);
            return true;
        }

        internal void PlaceRecommendation(RectTransform dialogue)
        {
            var panel = views["shop"].Rect;
            panel.localScale = Vector3.one * RecommendationScale;
            panel.anchoredPosition = dialogue.anchoredPosition + Vector2.down *
                (dialogue.rect.height * .5f + 12 + StockHeight * RecommendationScale * .5f);
        }

        internal void CloseRecommendation()
        {
            if (!Recommending) return;
            recommendationCounter = -1;
            HideWindow("shop", false);
            HideItemTooltip();
        }

        private bool FreeToListen()
        {
            var worker = game.Worker;
            if (worker == null || worker.Action != WorkerAction.Idle || worker.IsResting || worker.IsFighting ||
                IsDialogueOpen || WorldActionsLocked || IsHoldingItem || IsTextInputFocused || IsChatTyping ||
                game.WorldToolInput || game.AwaitingWorldCommand || game.IsWorldTransitioning ||
                AppearanceUiConcealed || Measuring || bubbleOwner != null ||
                worker.TimberSkill != null || worker.DisplayedWorkSkill != null || localOverhead?.HasSpeech == true ||
                skillBalloon != null && skillBalloon.gameObject.activeInHierarchy ||
                toast != null && toast.gameObject.activeInHierarchy || floating.Count > 0) return false;
            foreach (var window in windowFocus)
                if (window != null && window.IsOpen && window.Id != "tooltip") return false;
            return true;
        }

        private void TryCustomerGreeting()
        {
            var state = game.State;
            if (game.CurrentInterior != null || !state.TownActive || state.Town.market is not MarketState market || !state.Town.MarketWork ||
                game.Worker.ShoppingConversation != null || !FreeToListen()) return;
            for (int i = 0; i < market.visits.Length; i++)
            {
                var visit = market.visits[i];
                int shop = state.CustomerAt(i, game.LegendPlayerId);
                if (shop < 0 || CustomerDialogue.Voices[i].Style(visit) != ShoppingStyle.ApproachClerk ||
                    greetedEra == state.Era && greetedVisitor == i && greetedDeparture == visit.departed ||
                    state.WorldMinute - visit.departed >= MarketState.Checkout - 6 ||
                    !game.PlayerPoint.Within(state.WorkPoint(MarketState.Site(shop)), 3.25f)) continue;
                var customer = game.Shopper(i);
                if (customer != null && customer.CanInteract && OpenNeighbour(customer, true)) return;
            }
        }

        private bool OpenNeighbour(VillageInteractable person, bool incoming)
        {
            if (WorldActionsLocked || IsHoldingItem || DialogueExitBlocked || !person.CanInteract ||
                !game.Worker.SharesMap(person.transform.position) ||
                (game.Worker.StandingPosition - person.transform.position).sqrMagnitude > 4.5f * 4.5f) return false;
            if (!incoming) game.Worker.StopWorkForConversation();
            CloseDialogue();
            CloseWorldContext();
            dialogueInteraction = game.StartConversation(game.Worker, person, replace: !incoming);
            if (dialogueInteraction == null) return false;
            int counter = game.CounterFor(person);
            if (counter >= 0) dialogueInteraction.MeetKeeper(counter);
            dialogueInteraction.Invited = incoming;
            if (person is MarketKeeper neighbour && game.State.CustomerAt(neighbour.Neighbour, game.LegendPlayerId) >= 0)
            {
                greetedVisitor = neighbour.Neighbour;
                greetedDeparture = game.State.Town.market.visits[greetedVisitor].departed;
                greetedEra = game.State.Era;
            }
            if (person is MarketKeeper resident)
            {
                resident.ListenTo(game.Worker.EyePosition);
                var story = ResidentStory.For(resident.Neighbour);
                resident.Respond(game.Settings, game.State.Neighbours[resident.Neighbour].HasMemory &&
                    story.Gesture == ConversationGesture.Talk ? ConversationGesture.Wave : story.Gesture);
            }
            DialogueStartedInReach = true;
            (OpenWindow("conversation") as ConversationWindowView)?.OpenTopic(dialogueInteraction, null);
            return true;
        }

        private void CheckNeighbourDistance()
        {
            int k = dialogueInteraction.Counter;
            if (k < 0 && dialogueTarget is not MarketKeeper) return;
            if (dialogueTarget == null || !dialogueTarget.CanInteract || !game.State.TownActive ||
                game.Worker == null || !game.Worker.SharesMap(dialogueTarget.transform.position) ||
                (game.Worker.StandingPosition - dialogueTarget.transform.position).sqrMagnitude > 5f * 5f ||
                k >= 0 && (game.AtCounter(k) != dialogueTarget ||
                    !game.PlayerPoint.Within(game.State.WorkPoint(MarketState.Site(k)), 4f)))
                CloseDialogue(animate: true);
            else if (dialogueTarget is MarketKeeper resident)
                resident.ListenTo(game.Worker.EyePosition);
        }
    }
}
