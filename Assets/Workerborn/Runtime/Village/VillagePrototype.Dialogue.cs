using System.Collections.Generic;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        internal ConversationInteraction StartConversation(HarvestWorker initiator, VillageInteractable target,
            HarvestWorker partner = null, bool replace = false, bool shopping = false)
        {
            if (target != null && partner == null)
                target.TryGetComponent(out partner);
            if (initiator == null || initiator == partner || target == null && partner == null ||
                (shopping ? initiator.ShoppingConversation != null || partner?.ShoppingConversation != null :
                    !replace && (initiator.OutgoingConversation != null || partner?.IncomingConversation != null)))
                return null;

            if (partner != null)
            {
                initiator.FaceNewConversation(partner.StandingPosition);
                partner.FaceNewConversation(initiator.StandingPosition);
            }
            var conversation = new ConversationInteraction(this, initiator, partner, target);
            if (shopping)
            {
                initiator.ShoppingConversation = conversation;
                if (partner != null)
                    partner.ShoppingConversation = conversation;
            }
            else
            {
                initiator.OutgoingConversation?.End();
                partner?.IncomingConversation?.End();
                initiator.OutgoingConversation = conversation;
                if (partner != null)
                    partner.IncomingConversation = conversation;
            }
            hud?.TrackConversation(conversation);
            return conversation;
        }

        internal (NpcConversation Topic, bool Reverse) SmallTalkSequenceFor(ConversationInteraction conversation, SmallTalkTopic kind)
        {
            if (conversation.Initiator != worker || conversation.Partner == null ||
                conversation.Target?.Definition == null || State.AwaitingIncarnation)
                return default;
            var partner = conversation.Partner;
            var target = conversation.Target;
            var playerActivity = worker.Action switch
            {
                WorkerAction.Moving => NpcActivity.Walking,
                WorkerAction.Sitting => NpcActivity.Resting,
                WorkerAction.Harvesting => NpcActivity.Harvesting,
                _ => NpcActivity.Idle
            };
            (NpcConversation Topic, bool Reverse) best = default;
            foreach (var topic in settings.NpcConversations)
            {
                if (topic == null || topic.SmallTalk != kind || best.Topic != null && best.Topic.Priority >= topic.Priority)
                    continue;
                if (topic.Matches(null, null, State, playerActivity, target.Definition, partner.CharacterState, target.CurrentActivity))
                    best = (topic, false);
                else if (topic.Matches(null, target.Definition, partner.CharacterState, target.CurrentActivity, null, State, playerActivity))
                    best = (topic, true);
            }
            return best;
        }

        internal DialogueTopicDefinition SmallTalkLineFor(VillageInteractable npc, SmallTalkTopic kind)
        {
            foreach (var entry in DialogueTopicsFor(npc))
                if (entry.Topic.SmallTalk == kind)
                    return entry.Topic;
            return null;
        }

        internal IEnumerable<(DialogueTopicDefinition Topic, bool OpenOnTalk)> DialogueTopicsFor(VillageInteractable npc,
            VillageState state = null)
        {
            state ??= State;
            var recipient = npc != null ? npc.Definition : null;
            if (recipient == null)
                yield break;
            var activity = npc.CurrentActivity;

            if (recipient.Dialogue != null)
                foreach (var topic in recipient.Dialogue.Topics)
                    if (topic != null && topic.IsAvailable(state, activity))
                        yield return (topic, false);

            foreach (var quest in villageQuests)
                if (quest != null)
                    foreach (var entry in AvailableOffers(quest.DialogueOffers, recipient, activity, quest.DialogueStage(state), state))
                        yield return entry;

            foreach (var entry in AvailableOffers(settings.DialogueOffers, recipient, activity, DialogueQuestStage.None, state))
                yield return entry;
        }

        private IEnumerable<(DialogueTopicDefinition Topic, bool OpenOnTalk)> AvailableOffers(
            DialogueOffer[] offers, NpcDefinition recipient, NpcActivity activity, DialogueQuestStage stage, VillageState state)
        {
            foreach (var offer in offers)
                if (offer != null && offer.Recipient == recipient && offer.Topic != null && offer.Topic.IsAvailable(state, activity, stage))
                    yield return (offer.Topic, offer.OpenOnTalk);
        }

        internal DialogueTopicDefinition FindDialogueTopic(VillageInteractable npc, DialogueAction action, VillageState state = null)
        {
            foreach (var entry in DialogueTopicsFor(npc, state))
                if (entry.Topic.action == action)
                    return entry.Topic;
            return null;
        }

        internal bool IsDialogueTopicAvailable(VillageInteractable npc, DialogueTopicDefinition topic)
        {
            if (topic == null)
                return false;
            foreach (var entry in DialogueTopicsFor(npc))
                if (entry.Topic == topic)
                    return true;
            return false;
        }

        internal DialogueTopicDefinition OpeningDialogueTopic(VillageInteractable npc, DialogueAction fallbackAction)
        {
            DialogueTopicDefinition fallback = null;
            foreach (var entry in DialogueTopicsFor(npc))
            {
                if (entry.OpenOnTalk)
                    return entry.Topic;
                if (fallback == null && entry.Topic.action == fallbackAction)
                    fallback = entry.Topic;
            }
            return fallback;
        }
    }
}
