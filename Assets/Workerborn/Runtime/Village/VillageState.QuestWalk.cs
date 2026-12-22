using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal enum QuestWalkPhase { Inactive, Walking, FollowUp }

    // Zero preserves walks already in progress in earlier saves.
    public enum WalkOpening { None, LookAround, Rejoin }

    internal sealed class QuestWalkRule
    {
        internal int CheckpointCount;
        internal bool TeachMovement;
        internal Func<VillageState, QuestWalkSave, QuestWalkPhase> Phase;
    }

    [Serializable]
    public struct QuestWalkSave
    {
        public string questId;
        public int checkpoint;
        public int nextLine;
        public bool suspended;
        public WalkOpening opening;
        public bool greeted;
    }

    public sealed partial class VillageState
    {
        private readonly Dictionary<string, QuestWalkSave> questWalks = new Dictionary<string, QuestWalkSave>(StringComparer.Ordinal);

        internal bool TryGetQuestWalk(string id, out QuestWalkSave progress) => questWalks.TryGetValue(id, out progress);

        internal bool FinishedWalk(string id) => !string.IsNullOrEmpty(id) &&
            Rules.Walks.TryGetValue(id, out var rule) && rule.CheckpointCount > 0 &&
            TryGetQuestWalk(id, out var progress) && progress.checkpoint >= rule.CheckpointCount;

        internal void BeginFirstWalk()
        {
            string id = Rules.FirstWalkId;
            if (id != null && !questWalks.ContainsKey(id) && Rules.Walks.TryGetValue(id, out var rule) &&
                rule.Phase(this, default) == QuestWalkPhase.Walking)
            {
                questWalks.Add(id, new QuestWalkSave
                {
                    questId = id,
                    opening = rule.TeachMovement ? WalkOpening.LookAround : WalkOpening.None
                });
                Version++;
            }
        }

        internal WalkOpening Opening => Rules.FirstWalkId is { } id && TryGetQuestWalk(id, out var progress) &&
            progress.opening != WalkOpening.None && progress.checkpoint == 0 && progress.nextLine == 0 &&
            Rules.Walks.TryGetValue(id, out var rule) && rule.TeachMovement && rule.Phase(this, progress) == QuestWalkPhase.Walking
                ? progress.opening : WalkOpening.None;

        internal bool LookedAround()
        {
            if (Opening != WalkOpening.LookAround) return false;
            var progress = questWalks[Rules.FirstWalkId];
            progress.opening = WalkOpening.Rejoin;
            questWalks[progress.questId] = progress;
            Version++;
            return true;
        }

        internal bool MarkWalkGreeting()
        {
            if (Opening != WalkOpening.Rejoin) return false;
            var progress = questWalks[Rules.FirstWalkId];
            if (progress.greeted) return false;
            progress.greeted = true;
            questWalks[progress.questId] = progress;
            Version++;
            return true;
        }

        internal bool IsQuestWalkActive(string id) => !string.IsNullOrEmpty(id) &&
            TryGetQuestWalk(id, out var progress) && !progress.suspended && progress.opening == WalkOpening.None &&
            Rules.Walks.TryGetValue(id, out var rule) && rule.Phase(this, progress) != QuestWalkPhase.Inactive;

        internal void SuspendQuestWalk(string id)
        {
            if (!questWalks.TryGetValue(id, out var progress) || progress.suspended)
                return;
            progress.suspended = true;
            questWalks[id] = progress;
            Version++;
        }

        internal QuestWalkSave BeginQuestWalk(string id)
        {
            if (questWalks.TryGetValue(id, out var progress) && !progress.suspended && progress.opening == WalkOpening.None)
                return progress;
            progress.opening = WalkOpening.None;
            progress.questId = id;
            progress.suspended = false;
            questWalks[id] = progress;
            Version++;
            return progress;
        }

        internal bool ConfirmQuestWalkLine(QuestWalkSave expected, int nextLine)
        {
            if (nextLine <= expected.nextLine || !IsCurrentWalkProgress(expected))
                return false;
            expected.nextLine = nextLine;
            questWalks[expected.questId] = expected;
            Version++;
            return true;
        }

        internal bool PassQuestWalkCheckpoint(QuestWalkSave expected, int requiredLineCount, bool partyArrived, bool requirementsMet)
        {
            if (expected.nextLine < requiredLineCount || !partyArrived || !requirementsMet || !IsCurrentWalkProgress(expected))
                return false;
            expected.checkpoint++;
            expected.nextLine = 0;
            questWalks[expected.questId] = expected;
            Version++;
            return true;
        }

        private bool IsCurrentWalkProgress(QuestWalkSave expected) =>
            !string.IsNullOrEmpty(expected.questId) && questWalks.TryGetValue(expected.questId, out var current) &&
            current.checkpoint == expected.checkpoint && current.nextLine == expected.nextLine &&
            current.suspended == expected.suspended && current.opening == WalkOpening.None && expected.opening == WalkOpening.None;

        private QuestWalkSave[] ExportQuestWalks()
        {
            var saves = new QuestWalkSave[questWalks.Count];
            questWalks.Values.CopyTo(saves, 0);
            return saves;
        }

        private void RestoreQuestWalks(QuestWalkSave[] saves)
        {
            if (saves == null)
                return;
            foreach (var progress in saves)
                if (!string.IsNullOrWhiteSpace(progress.questId) && progress.checkpoint >= 0 && progress.nextLine >= 0)
                    questWalks.TryAdd(progress.questId, progress);
        }
    }
}
