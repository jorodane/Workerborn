using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private ConversationInteraction dialogueInteraction;
        private VillageInteractable dialogueTarget => dialogueInteraction?.Target;
        private bool tradeOpenedInventory;
        internal bool DialogueStartedInReach { get; private set; }
        internal VillageInteractable ConversationTarget => dialogueTarget;
        internal ConversationInteraction CurrentDialogue => dialogueInteraction;
        internal bool IsSpeakingWith(VillageInteractable target) => target != null && dialogueTarget == target;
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

        internal void OpenDialogueTopic(VillageInteractable target, DialogueTopicDefinition topic, QuestDefinition offeredWalk = null)
        {
            if (target == null)
                return;
            if (target.IsRemotePlayer)
            {
                game.BeginConversation(game.Worker, target);
                return;
            }
            if (game.State.AwaitingIncarnation && target != game.RebirthArea?.Guide)
                return;
            CloseDialogue();
            CloseWorldContext();
            dialogueInteraction = game.StartConversation(game.Worker, target, replace: true);
            if (dialogueInteraction == null)
                return;
            DialogueStartedInReach = game.Worker.InReach(target.transform.position, target.InteractionDistance + .25f);
            var selected = game.IsDialogueTopicAvailable(target, topic) ? topic : null;
            if (topic == null && DialogueStartedInReach)
                game.TryOpenQuestWalk(dialogueInteraction, offeredWalk);
            (OpenWindow("conversation") as ConversationWindowView)?.OpenTopic(dialogueInteraction, selected);
            if (selected?.action == DialogueAction.Shop)
                OpenShop(target);
        }

        internal bool ConsumesSitInput => IsDialogueOpen || IsTextInputFocused;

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
            if (views.TryGetValue("conversation", out var panel) && panel is ConversationWindowView { CanLeave: true })
                CloseDialogue(animate: true);
        }

        internal void FinishDialogueWorldReply(bool success, string message)
        {
            if (views.TryGetValue("conversation", out var panel) && panel is ConversationWindowView dialogue)
                dialogue.FinishWorldReply(success, message);
        }

        public void CloseDialogue() => CloseDialogue(animate: false);

        internal void CloseDialogue(bool animate)
        {
            if (dialogueInteraction == null)
                return;
            bool saveWalk = animate && dialogueInteraction.WalkQuest != null;
            bool wasTrading = views.TryGetValue("shop", out var shop) && shop.IsOpen;
            if (dialogueInteraction.IsPeer)
            {
                if (dialogueInteraction.IsActive)
                    game.SendConversation(ConversationCommand.End, dialogueInteraction.Id);
                chat?.SetConversationInput(null, null);
            }
            dialogueInteraction.End();
            dialogueInteraction = null;
            DialogueStartedInReach = false;
            if (wasTrading)
            {
                HideWindow("quantity", animate);
                HideWindow("shop", animate: false);
                CancelItemDrag();
                if (views.TryGetValue("inventory", out var panel) && panel is InventoryWindowView inventory)
                    inventory.SetTrading(false);
            }
            HideWindow("conversation", animate);
            if (tradeOpenedInventory)
                HideWindow("inventory", animate);
            tradeOpenedInventory = false;
            if (saveWalk)
                game.SaveGame(false);
        }

        internal Rect DialogueSpace(bool trading)
        {
            Rect bounds = CanvasRect.rect;
            if (!trading || !views.TryGetValue("inventory", out var inventory) || !inventory.IsOpen)
                return bounds;
            Rect bag = WindowDragHandle.BoundsInParent(inventory.Rect);
            if (inventory is InventoryWindowView { VisibleTab: not null } dock)
                bag.xMax = Mathf.Max(bag.xMax, BoundsOnCanvas(dock.VisibleTab).xMax);
            float leftRoom = bag.xMin - bounds.xMin;
            float rightRoom = bounds.xMax - bag.xMax;
            if (Mathf.Max(leftRoom, rightRoom) < 320f)
                return bounds;
            if (leftRoom >= rightRoom)
                bounds.xMax = bag.xMin - 10f;
            else
                bounds.xMin = bag.xMax + 10f;
            return bounds;
        }

    }
}
