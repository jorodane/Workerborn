namespace Workerborn
{
    internal enum ConversationWindow { Dialogue, MerchantShop, PersonalShop }

    internal sealed class ConversationInteraction
    {
        private readonly VillagePrototype game;
        internal HarvestWorker Initiator { get; }
        internal HarvestWorker Partner { get; }
        internal VillageInteractable Target { get; }
        internal ConversationWindow Window { get; private set; }
        internal bool IsActive { get; private set; } = true;
        internal bool HasShop => IsActive && Window != ConversationWindow.Dialogue;
        internal string Line { get; private set; } = "";
        internal string SpeakerName { get; private set; }
        internal int Version { get; private set; }

        internal ConversationInteraction(VillagePrototype game, HarvestWorker initiator, HarvestWorker partner, VillageInteractable target)
        {
            this.game = game;
            Initiator = initiator;
            Partner = partner;
            Target = target;
            SpeakerName = NameOf(partner);
        }

        internal HarvestWorker Other(HarvestWorker person) => person == Initiator ? Partner : Initiator;

        internal string NameOf(HarvestWorker person) => person != null && person == game.Worker ? game.LegendPlayerName :
            person != null && person.TryGetComponent<VillageInteractable>(out var resident) ? resident.DisplayName : Target?.DisplayName;

        internal void PresentLine(HarvestWorker speaker, string line)
        {
            string name = NameOf(speaker);
            if (SpeakerName == name && Line == line)
                return;
            SpeakerName = name;
            Line = line ?? "";
            Version++;
        }

        internal bool OpenShop()
        {
            if (!IsActive)
                return false;
            if (HasShop)
                return true;
            if (Target != null && Target.Definition?.ShopItems is { Length: > 0 })
            {
                Window = ConversationWindow.MerchantShop;
                PresentLine(Partner, game.FindDialogueTopic(Target, DialogueAction.Shop, Initiator.CharacterState)?.text);
            }
            else if (Target == null && Partner != null && Partner.CharacterState.PersonalShop.Entries.Count > 0)
                Window = ConversationWindow.PersonalShop;
            else
                return false;
            Version++;
            return true;
        }

        internal bool TryBuy(string itemId, int quantity, bool placeOnCursor = false, int listingId = 0)
        {
            if (!HasShop)
                return false;
            if (Window == ConversationWindow.MerchantShop)
                return game.BuyFrom(Initiator, Target, itemId, quantity, placeOnCursor);
            return Partner != null && quantity == 1 && !placeOnCursor &&
                Partner.CharacterState.PersonalShop.Find(listingId)?.ItemId == itemId &&
                game.BuyPersonalShopItem(Initiator, Partner, listingId);
        }

        internal bool TrySell(int entryId, int quantity) => IsActive && Window == ConversationWindow.MerchantShop &&
            game.SellTo(Initiator, Target, entryId, quantity);

        internal void End()
        {
            if (!IsActive)
                return;
            IsActive = false;
            Release(Initiator);
            Release(Partner);
        }

        private void Release(HarvestWorker worker)
        {
            if (worker == null)
                return;
            if (worker.Conversation == this)
                worker.Conversation = null;
            if (worker.ShoppingConversation == this)
                worker.ShoppingConversation = null;
        }
    }
}
