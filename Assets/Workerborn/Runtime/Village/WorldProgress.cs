using System;

namespace Workerborn
{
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
                if (!milestone.Reached(this) || milestone.entrySkills == null)
                    continue;
                foreach (var reward in milestone.entrySkills)
                    if (!IsSkillLearned(reward.skill))
                        changed |= LearnSkill(reward.skill, reward.rank);
            }
            return changed;
        }
    }
}
