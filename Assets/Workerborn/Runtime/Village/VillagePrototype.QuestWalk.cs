using System.Collections.Generic;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        internal QuestDefinition AvailableQuestWalk(VillageInteractable target)
        {
            if (target == null || target.Routine is not { isActiveAndEnabled: true } ||
                !target.TryGetComponent<HarvestWorker>(out var leader))
                return null;

            QuestDefinition selected = null;
            bool continuing = false;
            foreach (var quest in villageQuests)
            {
                if (!TryGetWalkObjective(quest, out var progress) || quest.WalkAndTalk.CharacterId != leader.CharacterId ||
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
            if (interaction.Partner == null || !worker.HasDirectPathTo(interaction.Partner))
                return;
            var quest = offered ?? AvailableQuestWalk(interaction.Target);
            if (quest == null)
                return;
            var progress = State.BeginQuestWalk(quest.Id);
            interaction.ShowWalkCheckpoint(quest, progress, quest.WalkAndTalk.CheckpointAt(progress.checkpoint));
        }

        private bool TryGetWalkObjective(QuestDefinition quest, out QuestWalkSave progress)
        {
            progress = default;
            var walk = quest != null ? quest.WalkAndTalk : null;
            if (walk?.IsConfigured != true || string.IsNullOrWhiteSpace(quest.Id) || State.AwaitingIncarnation)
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
            var resident = FindCharacter(quest.WalkAndTalk.CharacterId);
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
            if (hud.CurrentDialogue is not { IsActive: true, WalkQuest: { } quest } interaction ||
                interaction.Partner != leader || !State.TryGetQuestWalk(quest.Id, out var progress) ||
                progress.checkpoint != interaction.WalkCheckpoint)
                return null;
            return quest.WalkAndTalk.CheckpointAt(progress.checkpoint);
        }

        private void UpdateQuestWalk()
        {
            if (hud.CurrentDialogue is not { IsActive: true, WalkQuest: { } quest, Target: { } target } interaction ||
                target == null || interaction.Partner == null ||
                !State.TryGetQuestWalk(quest.Id, out var progress) || progress.checkpoint != interaction.WalkCheckpoint)
                return;
            var walk = quest.WalkAndTalk;
            var checkpoint = walk.CheckpointAt(progress.checkpoint);
            if (checkpoint == null || progress.nextLine < checkpoint.RequiredLineCount ||
                !State.PassQuestWalkCheckpoint(progress, checkpoint.RequiredLineCount,
                    target.Routine != null && target.Routine.WalkPartyArrived(checkpoint, worker),
                    checkpoint.RequirementsMet(State, target.CurrentActivity, quest.DialogueStage(State))))
                return;

            int next = progress.checkpoint + 1;
            if (walk.CheckpointAt(next) is { } nextCheckpoint)
            {
                State.TryGetQuestWalk(quest.Id, out var advanced);
                interaction.ShowWalkCheckpoint(quest, advanced, nextCheckpoint);
                SaveGame(false);
            }
            else
                hud.CloseDialogue(animate: true);
        }
    }
}
