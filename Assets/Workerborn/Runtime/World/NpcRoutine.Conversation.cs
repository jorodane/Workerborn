using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed partial class NpcRoutine
    {
        private const float GreetingRange = 4f;
        private ConversationEncounter conversation;
        private readonly Dictionary<NpcConversation, float> recentTopics = new Dictionary<NpcConversation, float>();
        private readonly Dictionary<NpcRoutine, float> recentPartners = new Dictionary<NpcRoutine, float>();
        private float nextGreetingCheck, nextNearbyConversationCheck, conversationCooldown;

        private bool PlayerEngaged => game.Hud.IsSpeakingWith(npc);
        private bool CanSocialize => npc != null && npc.CanInteract && IsAvailableResident && character.isActiveAndEnabled &&
            questState == null && state is (RoutineState.Inactive or RoutineState.Scheduled) &&
            !character.IsEating && !character.IsStandingUp && character.CarriedLogs == 0 && character.CurrentMount == null &&
            (character.Action is WorkerAction.Idle or WorkerAction.Moving or WorkerAction.Sitting) &&
            merchant == null && customer == null && personalListing == 0 && !shoppingFromPlayer;
        private bool FreeToTalk => character.Action is WorkerAction.Idle or WorkerAction.Sitting;
        private bool ReadyToMeet => conversation == null && character.OutgoingConversation == null &&
            Time.time >= conversationCooldown && CanSocialize;
        private bool HoldingConversation => conversation is { Passing: false, Started: true };

        private void SetFirstConversationChecks()
        {
            nextGreetingCheck = Time.time + SocialInterval(.6f, 1.4f);
            nextNearbyConversationCheck = Time.time + SocialInterval(8f, 14f);
        }

        private float SocialInterval(float min, float max) => npc.Definition.Personality.SocialInterval(Random.Range(min, max));

        private void TryPassingGreeting()
        {
            if (character.Action != WorkerAction.Moving || !ReadyToMeet || Time.time < nextGreetingCheck)
                return;
            nextGreetingCheck = Time.time + SocialInterval(.65f, 1.3f);
            TryFindConversation(passing: true, GreetingRange);
        }

        private void TryNearbyConversation()
        {
            if (!ReadyToMeet || !FreeToTalk || Time.time < nextNearbyConversationCheck)
                return;
            nextNearbyConversationCheck = Time.time + SocialInterval(2.5f, 4.5f);
            TryFindConversation(passing: false, GreetingRange);
        }

        internal bool TryFindConversation(bool passing, float range)
        {
            if (!ReadyToMeet || (passing ? character.Action != WorkerAction.Moving : !FreeToTalk))
                return false;
            NpcRoutine partner = null;
            NpcConversation selected = null;
            float bestDistance = range * range;
            foreach (var subject in WorldInteractable.Active)
            {
                if (subject is not VillageInteractable target || target.Routine is not { } candidate || candidate == this ||
                    candidate.game != game || !candidate.ReadyToMeet || candidate.character.IncomingConversation != null ||
                    recentPartners.TryGetValue(candidate, out float until) && Time.time < until ||
                    !passing && !candidate.FreeToTalk)
                    continue;
                Vector3 point = candidate.character.StandingPosition;
                float distance = (point - character.StandingPosition).sqrMagnitude;
                if (distance >= bestDistance || !character.SharesMap(point) || !character.HasDirectPathTo(candidate.character) ||
                    !passing && !character.InReach(point, target.InteractionDistance))
                    continue;
                var topic = SelectConversation(candidate, passing);
                if (topic == null)
                    continue;
                partner = candidate;
                selected = topic;
                bestDistance = distance;
            }
            if (partner == null)
                return false;

            var meeting = new ConversationEncounter(this, partner, selected, passing);
            conversation = partner.conversation = meeting;
            if (passing)
                meeting.Start();
            else
                character.TryInteractInReach(partner.npc);
            if (!meeting.Started)
                meeting.End();
            return meeting.Started;
        }

        private NpcConversation SelectConversation(NpcRoutine partner, bool passing)
        {
            NpcConversation chosen = null;
            int count = 0;
            foreach (var candidate in game.Settings.NpcConversations)
            {
                if (candidate == null || !MatchesConversation(candidate, partner, passing) ||
                    recentTopics.TryGetValue(candidate, out float ours) && Time.time < ours ||
                    partner.recentTopics.TryGetValue(candidate, out float theirs) && Time.time < theirs)
                    continue;
                // Variety within contextual priorities. A resident with no
                // fresh appropriate line simply goes on with their day.
                if (chosen == null || candidate.Priority > chosen.Priority)
                {
                    chosen = candidate;
                    count = 1;
                }
                else if (candidate.Priority == chosen.Priority && Random.Range(0, ++count) == 0)
                    chosen = candidate;
            }
            return chosen;
        }

        private bool MatchesConversation(NpcConversation topic, NpcRoutine partner, bool passing) =>
            topic.Matches(passing, npc.Definition, character.CharacterState, RoutineActivity,
                partner.npc.Definition, partner.character.CharacterState, partner.RoutineActivity);

        internal void ArrivedAtConversation(VillageInteractable target)
        {
            if (merchant == target)
                ArrivedAtShop(target);
            else if (conversation is { Passing: false } meeting && meeting.Initiator == this && meeting.Partner.npc == target)
                meeting.Start();
        }

        private bool ContinueConversation()
        {
            if (conversation?.Initiator == this)
                conversation.Update();
            return HoldingConversation;
        }

        private sealed class ConversationEncounter
        {
            internal readonly NpcRoutine Initiator, Partner;
            internal readonly bool Passing;
            internal bool Started { get; private set; }
            private NpcConversation topic;
            private float lineEndsAt;
            private ConversationInteraction interaction;

            internal ConversationEncounter(NpcRoutine initiator, NpcRoutine partner, NpcConversation topic, bool passing)
            {
                Initiator = initiator;
                Partner = partner;
                this.topic = topic;
                Passing = passing;
            }

            private bool CanContinue => Initiator != null && Partner != null && Initiator.CanSocialize && Partner.CanSocialize &&
                Initiator.character.SharesMap(Partner.character.StandingPosition);

            internal void Start()
            {
                if (Started)
                    return;
                if (!CanContinue || !Passing && (!Initiator.FreeToTalk || !Partner.FreeToTalk || !WithinConversationReach()))
                {
                    End();
                    return;
                }
                if (!Initiator.MatchesConversation(topic, Partner, Passing))
                    topic = Initiator.SelectConversation(Partner, Passing);
                interaction = topic != null ? Initiator.game.StartConversation(Initiator.character, Partner.npc) : null;
                if (interaction?.SelectTopic(topic) != true)
                {
                    End();
                    return;
                }
                Started = true;
                float repeatAt = Time.time + 180f;
                Initiator.recentTopics[topic] = Partner.recentTopics[topic] = repeatAt;
                NextLine();
            }

            internal void Update()
            {
                if (interaction?.IsActive != true || !CanContinue)
                {
                    End();
                    return;
                }
                if (!WithinConversationReach() || !Passing && (!Initiator.FreeToTalk || !Partner.FreeToTalk))
                    End();
                else if (Time.time >= lineEndsAt)
                    NextLine();
            }

            private bool WithinConversationReach()
            {
                float reach = Passing ? 13f : Partner.npc.InteractionDistance + .65f;
                return Initiator.character.InReach(Partner.character.StandingPosition, reach);
            }

            private void NextLine()
            {
                if (interaction.TryAdvanceLine(out var speaker, out var line))
                {
                    float reading = ConversationInteraction.ReadingSeconds(line.Text);
                    float seconds = Passing ? Mathf.Min(reading, 3.2f) : reading + .5f;
                    lineEndsAt = Time.time + seconds;
                    interaction.PlayLineGesture(speaker, line, seconds);
                    if (interaction.Shared)
                        Initiator.game.Hud.SayNearbyCharacter(speaker, line.Text);
                    return;
                }
                End();
            }

            internal void End()
            {
                interaction?.End();
                if (Initiator != null)
                    Release(Initiator);
                if (Partner != null)
                    Release(Partner);
            }

            private void Release(NpcRoutine person)
            {
                if (person.conversation != this)
                    return;
                person.conversation = null;
                person.conversationCooldown = Time.time + (Started ? person.SocialInterval(40f, 65f) : person.SocialInterval(4f, 7f));
                if (Started)
                    person.recentPartners[person == Initiator ? Partner : Initiator] = Time.time + person.SocialInterval(80f, 130f);
            }
        }
    }
}
