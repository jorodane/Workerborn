using System.Collections.Generic;
using UnityEngine;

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
                initiator.IsResting || partner != null && partner.IsResting ||
                (shopping ? initiator.ShoppingConversation != null || partner?.ShoppingConversation != null :
                    !replace && (initiator.OutgoingConversation != null || partner?.IncomingConversation != null)))
                return null;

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

        internal bool CanWakeResident(VillageInteractable npc) => npc != null && npc.Routine?.CanWake == true;

        internal bool ReportUnavailableConversation(HarvestWorker visitor, VillageInteractable target)
        {
            if (target == null || !target.TryGetComponent<HarvestWorker>(out var resident) || !resident.IsResting)
                return false;
            if (visitor.IsLocallyControlled)
            {
                string message = resident.IsCollapsed ? $"{target.DisplayName} · 쓰러져서 대답이 없다." : resident.IsSleeping
                    ? $"{target.DisplayName} · 자고 있어서 대화할 수 없다."
                    : resident.IsWaking ? $"{target.DisplayName} · 일어나는 중이다." : "지금은 대화할 수 없다.";
                if (resident.IsSleeping && CanWakeResident(target))
                    message += " 우클릭 메뉴에서 깨울 수 있다.";
                hud.ShowToast(message);
            }
            return true;
        }

        internal void RequestWake(VillageInteractable target)
        {
            if (!CanWakeResident(target) || !worker.CanRequestInteraction(target))
                return;
            var resident = target.GetComponent<HarvestWorker>();
            if (!worker.SharesMap(resident.StandingPosition))
                return;

            if (CloseEnough())
                Wake();
            else
                worker.CommandApproach(target, Wake);

            bool CloseEnough() => resident != null && worker.SharesMap(resident.StandingPosition) &&
                worker.InReach(resident.StandingPosition, target.InteractionDistance + .15f) && worker.HasDirectPathTo(resident);

            void Wake()
            {
                if (!CanWakeResident(target) || !CloseEnough() || !target.Routine.WakeForVisitor())
                    return;
                hud.ShowToast($"{target.DisplayName} · 일어나는 중이다.");
            }
        }

        internal (NpcConversation Topic, bool Reverse) SmallTalkSequenceFor(ConversationInteraction conversation, SmallTalkTopic kind)
        {
            if (conversation.Initiator != worker || conversation.Partner == null ||
                conversation.Target?.Definition == null || State.AwaitingIncarnation ||
                State.IsRefugeePartyBeforeCamp(SubjectId(conversation.Target)))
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

        internal PartTimeJobRule JobFor(VillageInteractable npc)
        {
            var definition = npc != null ? npc.Definition?.Job : null;
            return definition != null && !string.IsNullOrWhiteSpace(definition.Id) ? State.Rules.FindJob(definition.Id) : null;
        }

        internal VillageInteractable JobProvider(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            VillageInteractable board = null;
            foreach (var npc in npcs)
            {
                if (npc == null || !npc.isActiveAndEnabled || npc.Definition?.Job?.Id != id)
                    continue;
                if (npc.Role != VillageRole.NoticeBoard)
                    return npc;
                board ??= npc;
            }
            return board;
        }

        internal VillageInteractable QuestProvider(VillageQuestPage page)
        {
            if (page == VillageQuestPage.EraGoal)
                return State.CanSubmitEraGoal ? EraManager : null;
            if (page == VillageQuestPage.CampKitchen)
                return QuestResident("camphunter")?.GetComponent<VillageInteractable>();
            if (page == VillageQuestPage.CampShelter)
                return CampLeader;
            if (page == VillageQuestPage.CampWork)
            {
                if (State.CanMakeWish) return StoryRelic;
                if (State.CampMorning && !State.Camp.reported)
                    return QuestResident("campwoodcutter")?.GetComponent<VillageInteractable>();
                return CampLeader;
            }
            if (page == VillageQuestPage.FarmJob)
                return JobProvider(State.CurrentJobRule?.Id);
            page = QuestProgress.DisplayPage(page);
            foreach (var npc in npcs)
                if (npc != null && SuppliesQuest(npc, page))
                    return npc;
            return null;
        }

        private bool SuppliesQuest(VillageInteractable npc, VillageQuestPage page)
        {
            var definition = npc.Definition;
            if (definition == null)
                return false;
            foreach (var quest in villageQuests)
            {
                if (quest == null || quest.Page != page)
                    continue;
                if (SuppliesQuest(definition, quest))
                    return true;
            }
            return false;
        }

        private static bool SuppliesQuest(NpcDefinition definition, QuestDefinition quest)
        {
            if (definition.Quests != null && System.Array.IndexOf(definition.Quests, quest) >= 0)
                return true;
            foreach (var offer in quest.DialogueOffers)
                if (offer?.Recipient == definition)
                    return true;
            return false;
        }

        internal IEnumerable<(DialogueTopicDefinition Topic, bool OpenOnTalk)> DialogueTopicsFor(VillageInteractable npc,
            VillageState state = null)
        {
            state ??= State;
            var recipient = npc != null ? npc.Definition : null;
            if (recipient == null)
                yield break;
            var activity = npc.CurrentActivity;
            var job = JobFor(npc);
            foreach (var entry in StoryTopics(npc, state))
                yield return entry;

            if (state.IsRefugeePartyBeforeCamp(recipient.Id))
            {
                string greeting = recipient.RefugeeGreeting(state.CampClearingFound);
                if (!string.IsNullOrWhiteSpace(greeting))
                    yield return (new DialogueTopicDefinition { action = DialogueAction.Greeting, text = greeting }, false);
                yield break;
            }

            if (recipient.Dialogue != null)
                foreach (var topic in recipient.Dialogue.Topics)
                    if (topic != null && (topic.action != DialogueAction.Job || job != null) &&
                        topic.IsAvailable(state, activity, job: job))
                        yield return (topic, false);

            foreach (var quest in villageQuests)
                if (quest != null)
                    foreach (var entry in AvailableOffers(quest.DialogueOffers, recipient, activity, quest.DialogueStage(state), state, job))
                        yield return entry;

            foreach (var entry in AvailableOffers(settings.DialogueOffers, recipient, activity, DialogueQuestStage.None, state, job))
                yield return entry;
        }

        private IEnumerable<(DialogueTopicDefinition Topic, bool OpenOnTalk)> AvailableOffers(
            DialogueOffer[] offers, NpcDefinition recipient, NpcActivity activity, DialogueQuestStage stage, VillageState state, PartTimeJobRule job)
        {
            foreach (var offer in offers)
                if (offer != null && offer.Recipient == recipient && offer.Topic != null &&
                    (offer.Topic.action != DialogueAction.Job || job != null) && offer.Topic.IsAvailable(state, activity, stage, job))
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
                if (entry.Topic == topic || topic.action >= DialogueAction.CampWork && entry.Topic.action == topic.action &&
                    (topic.action != DialogueAction.VillageLife || topic.keyword == entry.Topic.keyword))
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
