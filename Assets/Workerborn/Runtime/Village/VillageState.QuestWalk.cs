using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal enum QuestWalkPhase { Inactive, Walking, FollowUp }

    // Both the scene and the session authority evaluate the same authored
    // conditions. A checkpoint never carries permission to pause a world.
    internal sealed class QuestWalkRule
    {
        internal int CheckpointCount;
        internal bool PauseClock;
        internal Func<VillageState, QuestWalkSave, QuestWalkPhase> Phase;
    }

    [Serializable]
    public struct QuestWalkSave
    {
        public string questId;
        public int checkpoint;
        public int nextLine;
        public bool suspended;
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
                BeginQuestWalk(id);
        }

        internal bool WalkPausesClock
        {
            get
            {
                foreach (var progress in questWalks.Values)
                    if (!progress.suspended && Rules.Walks.TryGetValue(progress.questId, out var rule) &&
                        rule.PauseClock && rule.Phase(this, progress) != QuestWalkPhase.Inactive)
                        return true;
                return false;
            }
        }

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
            if (questWalks.TryGetValue(id, out var progress) && !progress.suspended)
                return progress;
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
            current.suspended == expected.suspended;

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
