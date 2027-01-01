using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private ConversationInteraction dialogueInteraction;
        private VillageInteractable dialogueTarget => dialogueInteraction?.Target;
        internal bool WalkLineVisible => views.TryGetValue("conversation", out var panel) &&
            panel is ConversationWindowView { WalkLineVisible: true };
        internal bool DialogueExitBlocked => dialogueInteraction?.PreventsExit == true;
        internal bool DialogueStartedInReach { get; private set; }
        internal VillageInteractable ConversationTarget => dialogueTarget;
        internal ConversationInteraction CurrentDialogue => dialogueInteraction;
        internal bool IsSpeakingWith(VillageInteractable target) => target != null && dialogueInteraction is { IsActive: true } && dialogueTarget == target;
        internal bool DialogueDisplaysSpeaker(HarvestWorker actor) =>
            actor != null && IsDialogueOpen && !IsShopOpen && dialogueInteraction.LineActor == actor;
        internal bool IsCurrentDialogue(ConversationInteraction interaction) =>
            interaction is { IsActive: true } && dialogueInteraction == interaction;

        internal void ReceivePeerDialogue(ConversationInteraction interaction)
        {
            if (interaction?.IsActive != true)
            {
                if (dialogueInteraction?.IsPeer == true)
                    CloseDialogue(animate: true);
                return;
            }
            if (IsCurrentDialogue(interaction))
                return;
            if (DialogueExitBlocked)
            {
                game.SendConversation(ConversationCommand.End, interaction.Id);
                return;
            }
            CloseDialogue();
            CloseWorldContext();
            dialogueInteraction = interaction;
            if (interaction.Initiator == game.Worker)
                game.Worker.OutgoingConversation = interaction;
            else
                game.Worker.IncomingConversation = interaction;
            DialogueStartedInReach = true;
            (OpenWindow("conversation") as ConversationWindowView)?.OpenTopic(interaction, null);
            string partner = interaction.NameOf(interaction.Other(game.Worker));
            chat?.SetConversationInput(partner, text => IsCurrentDialogue(interaction) &&
                game.SendConversation(ConversationCommand.Speak, interaction.Id, text));
        }

        internal void OpenConversationInput() => chat?.OpenInput();

        private string ConversationSharingHint(Vector2 pointer)
        {
            if (IsShopOpen && views.TryGetValue("shop", out var shop) && shop is ShopWindowView trade)
                return trade.SharingHint(pointer);
            return views.TryGetValue("conversation", out var panel) && panel is ConversationWindowView dialogue
                ? dialogue.SharingHint(pointer) : null;
        }

        internal void ToggleDialogueSharing()
        {
            if (dialogueInteraction is not { IsActive: true, StoryLocked: false } current)
                return;
            if (current.IsPeer)
                game.SendConversation(ConversationCommand.Share, current.Id, share: !current.Shared);
            else
                current.SetSharing(!current.Shared);
        }

        public void OpenDialogue(VillageInteractable target, DialogueAction? topic = null) =>
            OpenDialogueTopic(target, topic.HasValue ? game.FindDialogueTopic(target, topic.Value) : null);

        internal void OpenDialogueTopic(VillageInteractable target, DialogueTopicDefinition topic, QuestDefinition offeredWalk = null,
            bool ongoingWalk = false)
        {
            if (DialogueExitBlocked || target == null || game.State.HasDepartedForIncarnation || game.Worker.IsResting ||
                IsSpeakingWith(target) && dialogueInteraction is { IsActive: true, WalkQuest: not null } ||
                game.ReportUnavailableConversation(game.Worker, target))
                return;
            if (target is MarketKeeper || target.IsRemotePlayer && game.CounterFor(target) >= 0)
            {
                OpenNeighbour(target, false);
                return;
            }
            if (target.IsRemotePlayer)
            {
                game.BeginConversation(game.Worker, target);
                return;
            }
            if (game.State.AwaitingIncarnation && target != game.RebirthArea?.Guide)
                return;
            // Reach belongs to the person we met, even when the guide
            // answers for the group at the start of a walk.
            bool inReach = game.Worker.SharesMap(target.transform.position) &&
                (ongoingWalk || game.Worker.InReach(target.transform.position, target.InteractionDistance + .25f));
            if (inReach && topic == null && offeredWalk == null && game.ReunionGuideFor(target) is { } guide)
                target = guide;
            game.Worker.StopWorkForConversation();
            CloseDialogue();
            CloseWorldContext();
            dialogueInteraction = game.StartConversation(game.Worker, target, replace: true);
            if (dialogueInteraction == null)
                return;
            DialogueStartedInReach = inReach;
            var selected = topic?.action != DialogueAction.Shop && game.IsDialogueTopicAvailable(target, topic) ? topic : null;
            if (topic == null && DialogueStartedInReach)
                game.TryOpenQuestWalk(dialogueInteraction, offeredWalk);
            else if (offeredWalk != null && selected != null)
                dialogueInteraction.BeginEvent(offeredWalk);
            (OpenWindow("conversation") as ConversationWindowView)?.OpenTopic(dialogueInteraction, selected, alreadySpeaking: ongoingWalk);
            if (!ongoingWalk && dialogueInteraction.EventQuest != null)
                game.SaveGame(false);
        }

        internal void ShowFollowUp(ConversationInteraction current, DialogueTopicDefinition topic)
        {
            if (IsCurrentDialogue(current))
                (OpenWindow("conversation") as ConversationWindowView)?.OpenTopic(current, topic);
        }

        internal bool ConsumesSitInput => IsDialogueOpen || IsTextInputFocused ||
            stationMeasure.HasValue || handworkPanel != null || handworkClosedFrame == Time.frameCount;

        private bool HandleDialoguePageInput()
        {
            if (!IsDialogueOpen || game.AwaitingWorldCommand || game.IsWorldTransitioning || IsChatTyping || HasQuantityPrompt)
                return false;
            bool space = WorkerbornInput.Pressed("Gameplay/Sit");
            if (!space && !WorkerbornInput.Pressed("Gameplay/Chat"))
                return false;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && selected.GetComponent<TMP_InputField>() is { isFocused: true })
                return false;
            return views.TryGetValue("conversation", out var panel) &&
                panel is ConversationWindowView dialogue && dialogue.TryAdvancePage(pagingOnly: !space);
        }

        internal void TryLeaveDialogue()
        {
            if (Recommending && views["conversation"] is ConversationWindowView source)
            {
                source.TryReturnFromSmallTalk();
                return;
            }
            if (IsShopOpen)
                CloseDialogue(animate: true);
            else if (views.TryGetValue("conversation", out var panel) && panel is ConversationWindowView dialogue)
                dialogue.Leave();
        }

        internal bool AwaitingDialogueReply => views.TryGetValue("conversation", out var panel) &&
            panel is ConversationWindowView { AwaitingWorldReply: true };
        internal void FinishDialogueWorldReply(bool success, string message)
        {
            if (views.TryGetValue("conversation", out var panel) && panel is ConversationWindowView dialogue)
                dialogue.FinishWorldReply(success, message);
        }

        public void CloseDialogue() => CloseDialogue(animate: false);

        internal void CloseDialogue(bool animate)
        {
            if (dialogueInteraction == null || DialogueExitBlocked)
                return;
            if (dialogueTarget != null && dialogueTarget is MarketKeeper resident) resident.ResumeActivity();
            bool saveWalk = dialogueInteraction.EventQuest != null;
            if (saveWalk)
            {
                game.State.SuspendQuestWalk(dialogueInteraction.EventQuest.Id);
                dialogueInteraction.EndEvent();
            }
            CloseRecommendation();
            bool wasTrading = views.TryGetValue("shop", out var shop) && shop.IsOpen;
            if (dialogueInteraction.IsPeer)
            {
                if (dialogueInteraction.IsActive)
                    game.SendConversation(ConversationCommand.End, dialogueInteraction.Id);
                chat?.SetConversationInput(null, null);
            }
            if (!game.SuspendWalkDialogue(dialogueInteraction))
                dialogueInteraction.End();
            dialogueInteraction = null;
            DialogueStartedInReach = false;
            if (wasTrading)
            {
                HideWindow("quantity", animate);
                HideWindow("shop", animate);
                CancelItemDrag();
                if (InventoryOpen && views["inventory"] is InventoryWindowView inventory)
                    inventory.GetComponentInParent<JournalWindowView>()?.SetTradeLayout(false);
            }
            HideWindow("conversation", animate);
            if (saveWalk)
                game.SaveGame(false);
        }

    }
}
