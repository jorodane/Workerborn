using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    internal sealed partial class VillageCampaign
    {
        private bool StoryReadyForEra()
        {
            var goal = rules.Story.Goal(World.era);
            var progress = World.eraProject;
            return goal != null && progress?.goalId == goal.id && progress.proposed && (!goal.Commission || progress.paidGold >= goal.Cost(World.requirementCharacters)) &&
                goal.materials.All(row => (progress.delivered?.FirstOrDefault(entry => entry?.itemId == row.itemId)?.quantity ?? 0) >=
                    (long)row.quantity * Math.Max(1, World.requirementCharacters));
        }

        private int CountHungryRefugees(VillageState player, CharacterSave[] residents)
        {
            int hungry = player.FoodInShortSupply ? 1 : 0;
            if (rules.Story == null || residents == null)
                return hungry;
            var seen = new HashSet<string>();
            foreach (var save in residents)
                if (save != null && (rules.Story.refugeeResidents ?? Array.Empty<string>()).Any(id => rules.ResidentId(id) == save.characterId) &&
                    seen.Add(save.characterId))
                    try
                    {
                        var resident = VillageState.Restore(save, rules);
                        resident.ApplyWorld(World);
                        if (resident.FoodInShortSupply)
                            hungry++;
                    }
                    catch (ArgumentException) { }
            return hungry;
        }
    }
}
