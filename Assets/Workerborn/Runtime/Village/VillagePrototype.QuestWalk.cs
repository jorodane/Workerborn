using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private const float WalkSpeechRange = 8f;
        private ConversationInteraction activeQuestWalk;
        private HashSet<HarvestWorker> arrivalParty;
        internal bool InArrivalWalk => arrivalParty != null && InArrivalDialogue;
        internal float WalkPace(HarvestWorker traveler) =>
            arrivalParty != null && arrivalParty.Contains(traveler) ? .43f : 1f;
        private System.IDisposable tutorialPause;
        internal bool InArrivalTutorial => tutorialPause != null && State.Journey == SoulJourney.Refugee;
        private float walkSpeechSeconds;
        private int walkSpeechRevision;

        internal ConversationInteraction NearbyWalkSpeech => !hud.IsDialogueOpen && !IsWorldTransitioning &&
            activeQuestWalk is { IsActive: true, HasWalkLineToConfirm: true, LineActor: { } actor, Partner: { } leader } &&
            actor != null && actor.isActiveAndEnabled && leader != null && leader.isActiveAndEnabled &&
            worker.SharesMap(leader.StandingPosition) && worker.InReach(leader.StandingPosition, WalkSpeechRange)
            ? activeQuestWalk : null;

        internal bool InArrivalDialogue => activeQuestWalk?.WalkQuest?.Kind == QuestKind.CampArrival &&
            hud.IsCurrentDialogue(activeQuestWalk);

        private HarvestWorker QuestResident(string id) =>
            string.IsNullOrWhiteSpace(id) ? null : FindCharacter(State.Rules.ResidentId(id));

        // Reconstruct the existing walk before the scene's first Update. There
        // is no approach command, idle greeting or interaction to accept here.
        private void BindArrivalWalk(bool firstReveal)
        {
            if (State.CampArrivalComplete)
            {
                // A save between reaching the clearing and accepting supplies
                // resumes at the offer without replaying the road.
                OpenCampOffer(CampLeader);
                return;
            }
            var quest = settings.CampArrivalQuest;
            if (!TryGetWalkObjective(quest, out _) || QuestResident(quest.WalkAndTalk.CharacterId) is not { } leader ||
                !leader.TryGetComponent<VillageInteractable>(out var target) || target.Routine == null)
            {
                Debug.LogError("The arrival quest needs a bound leader and a walk checkpoint.", this);
                return;
            }

            hud.OpenDialogueTopic(target, null, quest, ongoingWalk: true);
            if (!InArrivalDialogue)
            {
                Debug.LogError("Could not bind the opening walk to its saved conversation.", target);
                return;
            }

            // Run the same quest assignments and navigation as subsequent
            // frames, including the companions' authored formation offsets.
            arrivalParty = new HashSet<HarvestWorker> { worker, leader };
            hud.SetOpeningShot(true);
            target.Routine.TickSchedule();
            // Stagger the strides instead of starting everyone on the same foot.
            var companions = quest.WalkAndTalk.Companions;
            float step = 1f / (companions.Length + 2);
            leader.RestoreWalkPose(0f);
            for (int i = 0; i < companions.Length; i++)
            {
                var companion = QuestResident(companions[i]);
                if (companion == null)
                    continue;
                arrivalParty.Add(companion);
                companion.GetComponent<NpcRoutine>()?.TickSchedule();
                companion.RestoreWalkPose((i + 1) * step);
            }
            worker.UpdateDialogueFollow();
            worker.RestoreWalkPose(1f - step);
            TryWorldTransition(null, revealSeconds: firstReveal && !TitleSettingsView.ReducedMotion ? 3.8f : .7f);
            SaveGame(false);
        }

        internal QuestDefinition AvailableQuestWalk(VillageInteractable target)
        {
            if (target == null || target.Routine is not { isActiveAndEnabled: true } ||
                !target.TryGetComponent<HarvestWorker>(out var leader))
                return null;

            QuestDefinition selected = null;
            bool continuing = false;
            foreach (var quest in villageQuests)
            {
                if (!TryGetWalkObjective(quest, out var progress) || QuestResident(quest.WalkAndTalk.CharacterId) != leader ||
                    quest.WalkAndTalk.CheckpointAt(progress.checkpoint) == null)
                    continue;
                bool started = !string.IsNullOrEmpty(progress.questId);
                if (selected == null || started && !continuing || started == continuing && quest.Importance > selected.Importance)
                {
                    selected = quest;
                    continuing = started;
                }
            }
            return selected;
        }

        internal void TryOpenQuestWalk(ConversationInteraction interaction, QuestDefinition offered)
        {
            if (interaction.Partner == null || !worker.SharesMap(interaction.Partner.StandingPosition))
                return;
            var quest = offered ?? AvailableQuestWalk(interaction.Target);
            if (!TryGetWalkObjective(quest, out _) || QuestResident(quest.WalkAndTalk.CharacterId) != interaction.Partner)
                return;
            var progress = State.BeginQuestWalk(quest.Id);
            var checkpoint = quest.WalkAndTalk.CheckpointAt(progress.checkpoint);
            if (checkpoint == null)
                return;
            EndQuestWalk();
            activeQuestWalk = interaction;
            if (quest.Kind == QuestKind.CampArrival)
                tutorialPause ??= ClockPauses.Pause();
            interaction.ShowWalkCheckpoint(quest, progress, checkpoint);
            ResetWalkSpeech(interaction);
        }

        internal bool SuspendWalkDialogue(ConversationInteraction interaction)
        {
            if (interaction == null || activeQuestWalk != interaction || !interaction.IsActive)
                return false;
            EndOpeningShot();
            interaction.DetachParticipants();
            ResetWalkSpeech(interaction);
            return true;
        }

        private void ResetWalkSpeech(ConversationInteraction interaction)
        {
            walkSpeechRevision = interaction.SequenceLineRevision;
            walkSpeechSeconds = 0f;
        }

        private void OpenCampOffer(VillageInteractable leader)
        {
            if (leader == null || !State.CanBeginCampWork)
                return;
            tutorialPause ??= ClockPauses.Pause();
            hud.OpenDialogueTopic(leader, FindDialogueTopic(leader, DialogueAction.CampWork));
            if (!hud.IsSpeakingWith(leader))
                ReleaseTutorialClock();
        }

        private void ReleaseTutorialClock()
        {
            tutorialPause?.Dispose();
            tutorialPause = null;
        }

        private void EndOpeningShot()
        {
            if (arrivalParty == null)
                return;
            arrivalParty = null;
            hud.SetOpeningShot(false);
        }

        private void EndQuestWalk()
        {
            EndOpeningShot();
            activeQuestWalk?.End();
            activeQuestWalk = null;
        }

        private bool TryGetWalkObjective(QuestDefinition quest, out QuestWalkSave progress)
        {
            progress = default;
            var walk = quest != null ? quest.WalkAndTalk : null;
            if (walk?.IsConfigured != true || string.IsNullOrWhiteSpace(quest.Id) || State.AwaitingIncarnation ||
                quest.Kind == QuestKind.CampArrival && State.CampArrivalComplete)
                return false;
            return State.TryGetQuestWalk(quest.Id, out progress) || walk.CanStartAt(quest.DialogueStage(State));
        }

        internal bool TryGetQuestWalkObjective(VillageQuestPage page, out QuestObjective objective, out VillageInteractable leader)
        {
            foreach (var quest in villageQuests)
                if (quest != null && quest.Page == QuestProgress.DisplayPage(page) && DescribeQuestWalk(quest, out objective, out leader))
                    return true;
            objective = default;
            leader = null;
            return false;
        }

        private bool DescribeQuestWalk(QuestDefinition quest, out QuestObjective objective, out VillageInteractable leader)
        {
            objective = default;
            leader = null;
            if (!TryGetWalkObjective(quest, out var progress))
                return false;
            var resident = QuestResident(quest.WalkAndTalk.CharacterId);
            leader = resident != null ? resident.GetComponent<VillageInteractable>() : null;
            string name = leader != null ? leader.DisplayName?.Trim() : null;
            if (string.IsNullOrEmpty(name))
                name = "대상";
            char last = name[name.Length - 1];
            bool hasFinalConsonant = last >= '가' && last <= '힣' && (last - '가') % 28 != 0;
            objective = new QuestObjective($"{name}{(hasFinalConsonant ? "을" : "를")} 따라가며 대화하기",
                progress.checkpoint >= quest.WalkAndTalk.Count);
            return true;
        }

        internal void ReadQuestProgress(List<QuestProgress> progress)
        {
            string Provider(VillageQuestPage page) => QuestProvider(page)?.DisplayName ?? "의뢰인";
            string well = FindInteraction(VillageRole.Shrine)?.DisplayName ?? "시대 전환 장소";
            QuestProgress.Read(State, LegendPlayerId, Provider(VillageQuestPage.FirstWork), well, progress,
                Provider(VillageQuestPage.FarmJob), Provider(VillageQuestPage.FarmFoundation), Provider(VillageQuestPage.Expansion),
                EraManager?.DisplayName ?? "관리자", CampLeader?.DisplayName ?? "캠프 대표");
            AppendQuestWalkObjectives(progress);
        }

        internal QuestProgressStatus QuestStatus(VillageQuestPage page) =>
            TryGetQuestWalkObjective(page, out var objective, out _) && !objective.Complete
                ? QuestProgressStatus.Active : QuestProgress.StatusFor(State, page, LegendPlayerId);

        internal void AppendQuestWalkObjectives(List<QuestProgress> quests)
        {
            foreach (var quest in villageQuests)
            {
                if (!DescribeQuestWalk(quest, out var objective, out _))
                    continue;
                int index = quests.FindIndex(progress => progress.Page == quest.Page);
                if (index >= 0)
                    quests[index] = quests[index].WithWalkObjective(objective);
                else if (!objective.Complete)
                    quests.Add(new QuestProgress(quest.Page, quest.Title, quest.Importance, QuestProgressStatus.Active, new[] { objective }));
            }
        }

        internal QuestWalkCheckpoint ActiveWalkCheckpoint(HarvestWorker leader)
        {
            if (activeQuestWalk is not { IsActive: true, WalkQuest: { } quest } interaction ||
                interaction.Partner != leader || !State.TryGetQuestWalk(quest.Id, out var progress) ||
                progress.checkpoint != interaction.WalkCheckpoint)
                return null;
            return quest.WalkAndTalk.CheckpointAt(progress.checkpoint);
        }

        private bool WalkCompanionsArrived(QuestWalkDefinition walk, HarvestWorker leader)
        {
            foreach (string id in walk.Companions)
            {
                var companion = QuestResident(id);
                if (companion == null || !companion.isActiveAndEnabled || companion.CharacterState.Health <= 0 ||
                    !companion.SharesMap(leader.StandingPosition) || !companion.InReach(leader.StandingPosition, 3.5f))
                    return false;
            }
            return true;
        }

        private void UpdateQuestWalk()
        {
            if (tutorialPause != null && (!InArrivalTutorial || activeQuestWalk == null && !hud.IsDialogueOpen))
                ReleaseTutorialClock();
            if (activeQuestWalk == null || IsWorldTransitioning)
                return;
            if (activeQuestWalk is not { IsActive: true, WalkQuest: { } quest, Target: { } target } interaction ||
                target == null || interaction.Partner == null || State.AwaitingIncarnation)
            {
                EndQuestWalk();
                ReleaseTutorialClock();
                return;
            }
            var walk = quest.WalkAndTalk;
            if (quest.Kind == QuestKind.CampArrival && State.CampArrivalComplete)
            {
                FinishQuestWalk(interaction);
                return;
            }
            if (!State.TryGetQuestWalk(quest.Id, out var progress) || progress.checkpoint != interaction.WalkCheckpoint)
            {
                EndQuestWalk();
                ReleaseTutorialClock();
                return;
            }
            var checkpoint = walk.CheckpointAt(progress.checkpoint);
            if (checkpoint == null || progress.nextLine < checkpoint.RequiredLineCount ||
                !State.PassQuestWalkCheckpoint(progress, checkpoint.RequiredLineCount,
                    target.Routine != null && target.Routine.WalkPartyArrived(checkpoint, worker) &&
                    WalkCompanionsArrived(walk, interaction.Partner),
                    checkpoint.RequirementsMet(State, target.CurrentActivity, quest.DialogueStage(State))))
            {
                if (NearbyWalkSpeech == interaction || InArrivalDialogue && interaction.HasWalkLineToConfirm)
                    AdvanceWalkSpeech(interaction);
                return;
            }

            int next = progress.checkpoint + 1;
            if (walk.CheckpointAt(next) is { } nextCheckpoint)
            {
                State.TryGetQuestWalk(quest.Id, out var advanced);
                interaction.ShowWalkCheckpoint(quest, advanced, nextCheckpoint);
                ResetWalkSpeech(interaction);
                SaveGame(false);
            }
            else
                FinishQuestWalk(interaction);
        }

        private void FinishQuestWalk(ConversationInteraction interaction)
        {
            bool closeWindow = hud.IsCurrentDialogue(interaction);
            bool foundCamp = interaction.WalkQuest?.Kind == QuestKind.CampArrival && State.CampClearingFound;
            var recipient = interaction.Target;
            EndQuestWalk();
            if (foundCamp)
                RefreshBuiltPlots();
            if (closeWindow && foundCamp && State.CanBeginCampWork)
                OpenCampOffer(recipient);
            else if (closeWindow)
                hud.CloseDialogue(animate: true);
            SaveGame(false);
        }

        private void AdvanceWalkSpeech(ConversationInteraction interaction)
        {
            if (walkSpeechRevision != interaction.SequenceLineRevision)
                ResetWalkSpeech(interaction);
            walkSpeechSeconds += Time.unscaledDeltaTime;
            if (walkSpeechSeconds < ConversationInteraction.ReadingSeconds(interaction.Line) ||
                InArrivalDialogue && !hud.WalkLineVisible)
                return;
            AdvanceWalkLine(interaction);
        }

        internal bool AdvanceWalkLine(ConversationInteraction interaction)
        {
            if (interaction == null || interaction != activeQuestWalk || !interaction.ConfirmWalkLine())
                return false;
            if (interaction.TryAdvanceLine(out var actor, out var line))
                interaction.PlayLineGesture(actor, line, ConversationInteraction.GestureSeconds(line));
            else
                interaction.StopLineGesture();
            ResetWalkSpeech(interaction);
            SaveGame(false);
            return true;
        }
    }
}
