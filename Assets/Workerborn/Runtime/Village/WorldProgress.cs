using System;

namespace Workerborn
{
    [Serializable]
    public struct WorldJournalEntry
    {
        public string id;
        public int day;
    }

    public enum WorldProgressKind { ClearingReached, CampStage, Era, FarmLevel }

    [Serializable]
    public sealed class WorldSkillReward
    {
        public SkillId skill;
        public string learnFrom;
        public int rank = 1;
    }

    // Evaluate the same durable facts for quest conditions, the journal and entry rewards.
    // A character's skill list is never used as evidence that the world reached a milestone.
    [Serializable]
    public sealed class WorldMilestone
    {
        public string id, category, title, condition, unlocks;
        public WorldProgressKind kind;
        public bool commemorate;
        internal bool InJournal => commemorate || entrySkills is { Length: > 0 };
        public bool Recorded(VillageState state) => InJournal && (state.RecordedDay(id) > 0 || Reached(state));
        public CampPhase phase;
        public int minimum = 1;
        public WorldSkillReward[] entrySkills = Array.Empty<WorldSkillReward>();

        public bool Reached(VillageState state) => kind switch
        {
            WorldProgressKind.ClearingReached => state.CampClearingFound,
            WorldProgressKind.CampStage => phase != CampPhase.None && state.CampStage >= phase,
            WorldProgressKind.Era => state.Era >= minimum,
            WorldProgressKind.FarmLevel => state.FarmLevel >= minimum,
            _ => false
        };
    }

    public sealed partial class VillageState
    {
        private WorldJournalEntry[] journal = Array.Empty<WorldJournalEntry>();
        internal int RecordedDay(string id)
        {
            foreach (var entry in journal)
                if (entry.id == id) return entry.day;
            return 0;
        }

        // Keep the original day even if a later era changes the qualifying conditions.
        // The shared world owns this list. Opening the journal never grants a reward.
        internal WorldJournalEntry[] CaptureJournal()
        {
            foreach (var milestone in Rules.WorldProgress)
                if (milestone.InJournal && RecordedDay(milestone.id) == 0 && milestone.Reached(this))
                {
                    Array.Resize(ref journal, journal.Length + 1);
                    journal[journal.Length - 1] = new WorldJournalEntry { id = milestone.id, day = Day };
                }
            return journal;
        }

        public bool HasWorldProgress(string id)
        {
            if (!string.IsNullOrWhiteSpace(id))
                foreach (var milestone in Rules.WorldProgress)
                    if (milestone.id == id)
                        return milestone.Reached(this);
            return false;
        }

        // Call only at character sign-in. Live world updates and NPC restoration
        // must never turn a reward for later arrivals into a party-wide grant.
        internal bool ApplyWorldEntryRewards()
        {
            bool changed = false;
            foreach (var milestone in Rules.WorldProgress)
            {
                if (milestone.entrySkills == null || !milestone.Recorded(this))
                    continue;
                foreach (var reward in milestone.entrySkills)
                    if (!IsSkillLearned(reward.skill))
                        changed |= LearnSkill(reward.skill, reward.rank);
            }
            return changed;
        }
    }
}
