using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // The resident is the conversation target. The stall only points to whoever is minding it.
    internal sealed class MarketKeeper : VillageInteractable
    {
        internal int Shop = -1;
        internal bool Present;
        public override bool CanInteract => base.CanInteract && Present;
        public override bool CanTarget => CanInteract;
        public override bool ShowNameByDefault => CanInteract;

        protected override void Interact(HarvestWorker worker)
        {
            if (CanInteract) worker.Village.ApproachCounter(Shop, false);
        }

        public override void AddContextActions(VillagePrototype game, List<WorldContextAction> actions)
        {
            if (!CanInteract) return;
            actions.Add(new WorldContextAction("대화하기", () => game.ApproachCounter(Shop, false)));
            if (game.State.Town.MarketWork)
                actions.Add(new WorldContextAction("아르바이트", () => game.ApproachCounter(Shop, true),
                    blockedReason: () => game.CoverBlock(Shop)));
        }
    }
}
