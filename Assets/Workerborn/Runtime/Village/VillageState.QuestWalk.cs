using System;
using System.Collections.Generic;

namespace Workerborn
{
    [Serializable]
    public struct QuestWalkSave
    {
        public string questId;
        public int checkpoint;
        public int nextLine;
    }

    public sealed partial class VillageState
    {
        private readonly Dictionary<string, QuestWalkSave> questWalks = new Dictionary<string, QuestWalkSave>(StringComparer.Ordinal);

        internal bool TryGetQuestWalk(string id, out QuestWalkSave progress) => questWalks.TryGetValue(id, out progress);

        internal QuestWalkSave BeginQuestWalk(string id)
        {
            if (questWalks.TryGetValue(id, out var progress))
                return progress;
            progress.questId = id;
            questWalks.Add(id, progress);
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
            current.checkpoint == expected.checkpoint && current.nextLine == expected.nextLine;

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
