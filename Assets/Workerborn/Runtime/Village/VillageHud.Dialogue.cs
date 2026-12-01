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
        internal bool IsSpeakingWith(VillageInteractable target) => target != null && dialogueTarget == target;
        internal bool IsCurrentDialogue(ConversationInteraction interaction) =>
            interaction is { IsActive: true } && dialogueInteraction == interaction;

        public void OpenDialogue(VillageInteractable target, DialogueAction? topic = null) =>
            OpenDialogueTopic(target, topic.HasValue ? game.FindDialogueTopic(target, topic.Value) : null);

        internal void OpenDialogueTopic(VillageInteractable target, DialogueTopicDefinition topic)
        {
            if (target == null || game.State.AwaitingIncarnation && target != game.RebirthArea?.Guide)
                return;
            CloseDialogue();
            CloseWorldContext();
            dialogueInteraction = game.StartConversation(game.Worker, target, replace: true);
            if (dialogueInteraction == null)
                return;
            DialogueStartedInReach = game.Worker.InReach(target.transform.position, target.InteractionDistance + .25f);
            var selected = game.IsDialogueTopicAvailable(target, topic) ? topic : null;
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
            bool wasTrading = views.TryGetValue("shop", out var shop) && shop.IsOpen;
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
