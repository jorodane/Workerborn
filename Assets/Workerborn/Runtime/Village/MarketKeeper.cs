using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // The resident is the conversation target. The stall only points to whoever is minding it.
    internal sealed class MarketKeeper : VillageInteractable
    {
        internal int Shop = -1;
        internal int Neighbour = -1;
        internal bool Present;

        protected override void Interact(HarvestWorker worker)
        {
            var game = worker.Village;
            if (!worker.IsLocallyControlled || game == null) { base.Interact(worker); return; }
            if (Present && game.AtCounter(Shop) == this) game.ApproachCounter(Shop);
            else worker.CommandApproach(this, () => game.Hud.OpenDialogue(this));
        }

        public override void AddContextActions(VillagePrototype game, List<WorldContextAction> actions)
        {
            actions.Add(new WorldContextAction("대화하기", () => RequestInteraction(game.Worker)));
            if (Present && game.AtCounter(Shop) == this) game.AddStallActions(Shop, actions);
        }
    }
}
