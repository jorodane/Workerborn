using System;
using UnityEngine;

namespace Workerborn
{
    internal sealed class ConversationInteraction
    {
        private readonly VillagePrototype game;
        internal HarvestWorker Initiator { get; }
        internal HarvestWorker Partner { get; }
        internal VillageInteractable Target { get; }
        internal ConversationWindow Window { get; private set; }
        internal bool IsActive { get; private set; } = true;
        internal bool HasShop => IsActive && Window != ConversationWindow.Dialogue;
        internal string Id { get; }
        internal bool IsObserved { get; }
        internal bool IsPeer { get; }
        internal bool Shared { get; private set; }
        internal bool StoryLocked { get; private set; }
        internal bool CanRead(HarvestWorker viewer) => Shared || viewer == Initiator || viewer == Partner;
        internal GridInventory ObservedShopStock { get; private set; }
        internal int BuyerGold => IsObserved ? observedGold : Initiator.CharacterState.Gold;
        private int observedGold;
        private int observedVersion = -1;
        private NpcConversationLine[] sequence;
        private bool reverseSequence;
        private int nextLine;
        private HarvestWorker gesturingActor;
        private int lineEmoteId;
        internal bool HasSequence => sequence != null;
        internal bool HasNextLine => sequence != null && nextLine < sequence.Length;
        internal QuestDefinition WalkQuest { get; private set; }
        internal QuestDefinition EventQuest { get; private set; }
        internal bool PreventsExit => EventQuest?.WalkAndTalk.PreventExit == true;
        internal bool BlocksPlayerInput => EventQuest?.WalkAndTalk.BlockPlayerInput == true;

        internal void BeginEvent(QuestDefinition quest) => EventQuest = quest;
        internal void EndEvent() => EventQuest = null;

        internal void FinishSequence()
        {
            StopLineGesture();
            WalkQuest = null;
            WalkLineBlocked = false;
            HasWalkLineToConfirm = false;
            sequence = null;
            nextLine = 0;
            Version++;
        }

        internal int WalkCheckpoint { get; private set; }
        internal bool HasWalkLineToConfirm { get; private set; }
        internal bool WalkLineBlocked { get; private set; }
        internal bool PlayerSteering { get; set; }
        internal void BlockWalkLine(bool blocked)
        {
            if (WalkLineBlocked == blocked) return;
            WalkLineBlocked = blocked;
            Version++;
        }
        internal int SequenceLineRevision { get; private set; }
        internal string Line { get; private set; } = "";
        internal HarvestWorker LineActor { get; private set; }
        internal string SpeakerName { get; private set; }
        internal int Version { get; private set; }

        internal ConversationInteraction(VillagePrototype game, HarvestWorker initiator, HarvestWorker partner, VillageInteractable target,
            ConversationSnapshot observed = null)
        {
            this.game = game;
            Initiator = initiator;
            Partner = partner;
            Target = target;
            Id = observed?.id ?? Guid.NewGuid().ToString("N");
            IsObserved = observed != null;
            IsPeer = observed?.peer == true;
            Shared = !initiator.HasPlayerOwner && (partner == null || !partner.HasPlayerOwner);
            SpeakerName = NameOf(partner);
            if (observed != null)
                ApplySnapshot(observed);
        }

        internal HarvestWorker Other(HarvestWorker person) => person == Initiator ? Partner : Initiator;

        internal string NameOf(HarvestWorker person) => person != null && person == game.Worker ? game.LegendPlayerName :
            person != null && person.TryGetComponent<VillageInteractable>(out var resident) ? resident.DisplayName : Target?.DisplayName;

        internal bool SetSharing(bool shared)
        {
            if (!IsActive || IsObserved || StoryLocked)
                return false;
            if (Shared != shared)
            {
                Shared = shared;
                Version++;
            }
            return true;
        }

        internal void SetStoryLock(bool locked)
        {
            if (StoryLocked == locked)
                return;
            StoryLocked = locked;
            if (locked)
                Shared = false;
            else if (!Initiator.HasPlayerOwner && Partner?.HasPlayerOwner != true)
                Shared = true;
            Version++;
        }

        internal bool SelectTopic(NpcConversation topic, bool reverse = false)
        {
            if (!IsActive || IsObserved || HasShop || topic == null)
                return false;
            SelectSequence(topic.Lines, topic.Locked, 0, reverse);
            return HasNextLine;
        }

        private void SelectSequence(NpcConversationLine[] lines, bool locked, int startingLine, bool reverse = false)
        {
            sequence = lines;
            reverseSequence = reverse;
            nextLine = Math.Clamp(startingLine, 0, lines.Length);
            SetStoryLock(locked);
            SkipEmptyLines();
        }

        internal void ShowWalkCheckpoint(QuestDefinition quest, QuestWalkSave progress, QuestWalkCheckpoint checkpoint)
        {
            WalkQuest = quest;
            WalkCheckpoint = progress.checkpoint;
            WalkLineBlocked = false;
            HasWalkLineToConfirm = false;
            if (Target != null)
                Target.Routine?.EnterWalkCheckpoint(checkpoint);
            SelectSequence(checkpoint.Lines, quest.WalkAndTalk.Locked, progress.nextLine);
            if (TryAdvanceLine(out var actor, out var line))
            {
                PlayLineGesture(actor, line, GestureSeconds(line));
                return;
            }

            StopLineGesture();
            // If these lines have been read, keep the last one visible while the party is still on the way.
            if (progress.nextLine < nextLine)
                game.State.ConfirmQuestWalkLine(progress, nextLine);
            SequenceLineRevision++;
            Version++;
            for (int i = sequence.Length - 1; i >= 0; i--)
                if (!string.IsNullOrWhiteSpace(sequence[i].Text))
                {
                    PresentLine(SpeakerFor(sequence[i]), sequence[i].Text);
                    return;
                }
            PresentLine(Partner, string.Empty);
        }

        private HarvestWorker SpeakerFor(NpcConversationLine line)
        {
            if (WalkQuest != null && !string.IsNullOrWhiteSpace(line.SpeakerId) &&
                game.QuestResident(line.SpeakerId) is { } resident) return resident;
            return line.PartnerSpeaks ^ reverseSequence ? Partner : Initiator;
        }

        internal void ShowWalkArrival(string line)
        {
            HasWalkLineToConfirm = false;
            nextLine = sequence.Length;
            Version++;
            if (string.IsNullOrWhiteSpace(line)) return;
            StopLineGesture();
            SequenceLineRevision++;
            PresentLine(Partner, line);
        }

        internal bool ConfirmWalkLine()
        {
            if (!IsActive || WalkLineBlocked || !HasWalkLineToConfirm || !game.State.TryGetQuestWalk(WalkQuest.Id, out var progress) ||
                progress.checkpoint != WalkCheckpoint || !game.State.ConfirmQuestWalkLine(progress, nextLine))
                return false;
            HasWalkLineToConfirm = false;
            return true;
        }

        internal bool TryAdvanceLine(out HarvestWorker speaker, out NpcConversationLine line)
        {
            speaker = null;
            line = default;
            if (!IsActive || !HasNextLine)
                return false;
            line = sequence[nextLine++];
            speaker = SpeakerFor(line);
            // Do not allow two advances to race the first evaluation of a line action.
            WalkLineBlocked = WalkQuest?.WalkAndTalk.CheckpointAt(WalkCheckpoint)?.Rescues.Length > 0;
            SequenceLineRevision++;
            Version++;
            HasWalkLineToConfirm = WalkQuest != null;
            PresentLine(speaker, line.Text);
            SkipEmptyLines();
            return true;
        }

        private void SkipEmptyLines()
        {
            while (HasNextLine && string.IsNullOrWhiteSpace(sequence[nextLine].Text))
                nextLine++;
        }

        internal static float GestureSeconds(NpcConversationLine line) =>
            Math.Clamp(1.1f + line.Text.Length * .046f, 1.45f, 2.9f);

        internal static float ReadingSeconds(string line) => Math.Clamp(1.5f + (line?.Length ?? 0) * .075f, 2.4f, 12f);

        internal void PlayLineGesture(HarvestWorker speaker, NpcConversationLine line, float seconds) =>
            PlayLineGesture(speaker, line.Gesture, line.PointTargetId, seconds);

        internal void PlayLineGesture(HarvestWorker speaker, ConversationGesture gesture, string pointTargetId, float seconds)
        {
            StopLineGesture();
            if (speaker == null || gesture == ConversationGesture.None)
                return;
            var point = gesture == ConversationGesture.Point ? FindPointingTarget(pointTargetId) : null;
            lineEmoteId = speaker.CommandEmote(gesture, seconds, point);
            if (lineEmoteId != 0)
                gesturingActor = speaker;
        }

        private Vector3? FindPointingTarget(string id)
        {
            if (!string.IsNullOrWhiteSpace(id))
                foreach (var subject in WorldInteractable.Active)
                    if (subject != null && subject.gameObject.scene == game.gameObject.scene && subject.PersistentId == id)
                        return subject.TargetCenter;

            var destination = WalkQuest?.WalkAndTalk.CheckpointAt(WalkCheckpoint)?.Destination;
            return Target != null ? Target.Routine?.WalkDestination(destination) + Vector3.up * .75f : null;
        }

        internal void StopLineGesture()
        {
            if (gesturingActor != null)
                gesturingActor.StopEmote(lineEmoteId);
            gesturingActor = null;
            lineEmoteId = 0;
        }

        internal bool IsPointingForLine(HarvestWorker person) =>
            lineEmoteId != 0 && gesturingActor == person && person.IsPointing(lineEmoteId);

        internal void PresentLine(HarvestWorker speaker, string line)
        {
            string name = NameOf(speaker);
            if (LineActor == speaker && SpeakerName == name && Line == line)
                return;
            LineActor = speaker;
            SpeakerName = name;
            Line = line ?? "";
            Version++;
        }

        internal bool Invited { get; set; }
        internal string NpcChoice { get; private set; }
        private float choiceStarted, choiceEnds;
        internal float ChoiceProgress => Mathf.InverseLerp(choiceStarted, choiceEnds, Time.time);

        internal void PlanChoice(string label, float duration)
        {
            NpcChoice = label;
            choiceStarted = Time.time;
            choiceEnds = choiceStarted + duration;
            Version++;
        }

        private ResidentSpeech BuyerSpeech => Initiator != null && Initiator.TryGetComponent<VillageInteractable>(out var actor)
            ? actor.Definition?.Speech : null;

        internal void Examine(string name)
        {
            var buyer = BuyerSpeech;
            PresentLine(Initiator, buyer?.WithItem(buyer.examine, name));
        }

        internal void AskToTrade()
        {
            PresentLine(Initiator, BuyerSpeech?.askToTrade);
            PlanChoice("거래하기", 1.65f);
        }

        internal void EndShoppingChoice(bool bought)
        {
            NpcChoice = null;
            PresentLine(Initiator, bought ? BuyerSpeech?.thank : BuyerSpeech?.leave);
        }

        internal int Counter { get; private set; } = -1;
        private GridInventory displayed;
        private int first = -1, second = -1, shownCounter = -1;
        private long shownGarments = -1;
        internal void MeetKeeper(int shop)
        {
            Counter = shop;
            SetStoryLock(true);
        }

        internal string CounterLine => Target is MarketKeeper resident ? CustomerDialogue.CounterGreeting(resident.Neighbour) :
            Target != null && Target.IsRemotePlayer ? game.State.Town.market.Title(Counter) : string.Empty;

        internal GridInventory CounterStock(int recommendation = -1)
        {
            int shop = recommendation >= 0 ? recommendation : Counter;
            if (!IsActive || (uint)shop >= 3 || game.State.Town?.market is not MarketState m) return null;
            int a = m.Available(shop * 2), b = m.Available(shop * 2 + 1);
            long garments = shop == 1 && recommendation < 0 ? m.SoldOn(game.State.Day) : -1;
            if (shownCounter != shop || first != a || second != b || shownGarments != garments)
            {
                displayed = game.State.StockAt(shop, recommendation >= 0);
                shownGarments = garments;
                shownCounter = shop;
                first = a;
                second = b;
            }
            return displayed;
        }

        internal bool OpenShop()
        {
            if (!IsActive || IsObserved || !Initiator.CharacterState.CommerceOpen)
                return false;
            if (HasShop)
                return true;
            if (Counter >= 0)
            {
                if (Target == null || game.AtCounter(Counter) != Target) return false;
                Window = ConversationWindow.MerchantShop;
                SpeakerName = Target.DisplayName;
                Line = CounterLine;
                return true;
            }
            if (Partner == null || Partner.IsReplica)
                return false;
            if (Target != null && (Target.Definition?.AcceptsPlayerSales == true ||
                Partner.CharacterState.PersonalShopCatalog.Entries.Count > 0))
            {
                Window = ConversationWindow.MerchantShop;
                var topic = game.FindDialogueTopic(Target, DialogueAction.Shop, Initiator.CharacterState);
                SetStoryLock(topic?.Locked == true);
                PresentLine(Partner, topic?.text ?? Target.Definition?.Speech.offer);
            }
            else if (Target == null && Partner != null && Partner.CharacterState.PersonalShopCatalog.Entries.Count > 0)
            {
                Window = ConversationWindow.PersonalShop;
                PresentLine(Partner, string.Empty);
            }
            else
                return false;
            Version++;
            return true;
        }

        internal bool TryBuy(string itemId, int quantity, bool placeOnCursor = false, int listingId = 0) =>
            Counter >= 0 ? HasShop && !IsObserved && quantity > 0 && quantity <= MaximumBuy(itemId, listingId, placeOnCursor) &&
                game.PerformWorld(CampaignAction.HelpCamp, game.State.CounterCommand(Counter,
                    VillageState.ProductIndex(itemId), -1, placeOnCursor), quantity, interruptPlayer: false) :
            HasShop && !IsObserved && Partner != null && !Partner.IsReplica &&
            Partner.CharacterState.ListingFor(itemId, listingId) is { } listing &&
            game.BuyPersonalShopItem(Initiator, Partner, listing.Id, quantity, placeOnCursor);

        internal int MaximumBuy(string itemId, int listingId, bool placeOnCursor) =>
            Counter >= 0 ? StockEntry(itemId, listingId) is { } row ?
                Math.Min(row.Quantity, game.State.CounterLimit(Counter, VillageState.ProductIndex(itemId), placeOnCursor)) : 0 :
            HasShop && Partner != null && !Partner.IsReplica
                ? Partner.CharacterState.MaximumPersonalShopPurchase(Initiator.CharacterState,
                    Partner.CharacterState.ListingFor(itemId, listingId), int.MaxValue, placeOnCursor) : 0;

        internal InventoryEntry StockEntry(string itemId, int listingId) =>
            Counter >= 0 ? CounterStock()?.Find(listingId) is { } entry && entry.ItemId == itemId ? entry : null :
            HasShop && Partner != null && !Partner.IsReplica ? Partner.CharacterState.ListingFor(itemId, listingId) : null;

        internal bool CanSellToPartner => Counter >= 0 && HasShop || HasShop && Initiator.CharacterState.CommerceOpen && !IsObserved && Target?.Definition?.AcceptsPlayerSales == true &&
            Partner != null && !Partner.IsReplica;

        internal int MaximumSell(int entryId) => Counter >= 0 ? game.State.SupplyLimit(Counter, entryId) : CanSellToPartner && Initiator.CharacterState.CarriedItem(entryId) is { } item
            ? Initiator.CharacterState.MaximumDirectSale(Partner.CharacterState, entryId,
                Target.Definition.DirectSaleDemand(Partner.CharacterState, item.ItemId)) : 0;

        internal bool TrySell(int entryId, int quantity) => HasShop && !IsObserved && quantity > 0 && quantity <= MaximumSell(entryId) &&
            (Counter >= 0 ? game.PerformWorld(CampaignAction.HelpCamp, game.State.CounterCommand(Counter,
                Array.IndexOf(MarketState.Items, game.State.CarriedItem(entryId).ItemId), entryId, false), quantity, interruptPlayer: false) :
                game.SellTo(Initiator, Target, entryId, quantity));

        internal GridInventory MerchantStock() => Counter >= 0 ? CounterStock() : Partner != null && !Partner.IsReplica
            ? Partner.CharacterState.PersonalShopCatalog : null;

        internal ConversationSnapshot Snapshot()
        {
            if (!IsActive || IsObserved || Partner == null)
                return null;
            var state = new ConversationSnapshot
            {
                id = Id, initiator = NetworkActorId(Initiator), recipient = NetworkActorId(Partner),
                initiatorName = NameOf(Initiator), recipientName = NameOf(Partner),
                shared = Shared, storyLocked = StoryLocked, version = Version
            };
            if (!Shared)
                return state;
            state.speaker = SpeakerName;
            state.speakerId = LineActor != null ? NetworkActorId(LineActor) : null;
            state.line = Line;
            state.window = Window;
            if (HasShop)
            {
                var stock = Window == ConversationWindow.PersonalShop ? Partner.CharacterState.PersonalShopCatalog : MerchantStock();
                state.stock = stock.Export();
                if (state.stock.Length > ConversationSnapshot.MaximumStockEntries)
                    Array.Resize(ref state.stock, ConversationSnapshot.MaximumStockEntries);
                state.gold = BuyerGold;
                state.version = HashCode.Combine(Version, stock.Version, state.gold);
            }
            return state;
        }

        private static string NetworkActorId(HarvestWorker person) =>
            person.HasPlayerOwner ? person.PlayerId : ConversationSnapshot.NpcPrefix + person.CharacterId;

        internal void ApplySnapshot(ConversationSnapshot state)
        {
            if (observedVersion == state.version && Shared == state.shared && StoryLocked == state.storyLocked && Line == (state.line ?? ""))
                return;
            observedVersion = state.version;
            Shared = state.shared;
            StoryLocked = state.storyLocked;
            Window = state.window;
            HarvestWorker actor = null;
            if (!string.IsNullOrEmpty(state.speakerId))
                actor = state.speakerId == state.initiator ? Initiator : state.speakerId == state.recipient ? Partner : null;
            else if (!string.IsNullOrEmpty(state.speaker))
                actor = state.speaker == state.initiatorName && state.speaker != state.recipientName ? Initiator : Partner;
            if (LineActor != actor || Line != (state.line ?? ""))
                SequenceLineRevision++;
            LineActor = actor;
            Line = state.line ?? "";
            SpeakerName = state.speaker;
            observedGold = state.gold;
            ObservedShopStock = null;
            if (HasShop && state.stock != null)
            {
                try
                {
                    ObservedShopStock = ConversationSnapshot.RestoreStock(Window, state.stock);
                }
                catch (ArgumentException) { }
            }
            Version++;
        }

        internal void End()
        {
            if (!IsActive)
                return;
            IsActive = false;
            EndEvent();
            StopLineGesture();
            DetachParticipants();
        }

        internal void DetachParticipants()
        {
            Release(Initiator);
            Release(Partner);
        }

        private void Release(HarvestWorker worker)
        {
            if (worker == null)
                return;
            if (worker.IncomingConversation == this)
                worker.IncomingConversation = null;
            if (worker.OutgoingConversation == this)
                worker.OutgoingConversation = null;
            if (worker.ShoppingConversation == this)
                worker.ShoppingConversation = null;
        }
    }
}
