using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed class CampWorkSpot : WorldInteractable
    {
        internal string Title, Verb;
        internal Action Use, Alternate;
        internal string AlternateVerb;
        internal Func<string> AlternateBlocked;
        internal Vector3? Footing;
        internal int Shop = -1;
        internal StallAwning Awning;
        internal bool Stock, Quiet, MaterialPile;
        public override bool CanInteract => base.CanInteract && Use != null;
        public override bool CanTarget => CanInteract;
        public override bool ShowNameByDefault => !Quiet;
        public override string DisplayName => Title;
        public override string InteractionVerb => Verb;
        public override Vector3 NamePosition => transform.position + Vector3.up * 1.22f;

        protected override void Interact(HarvestWorker worker)
        {
            if (Footing.HasValue) worker.CommandApproachAt(this, Footing.Value, Use);
            else worker.CommandApproach(this, Use);
        }

        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            base.AddContextActions(village, actions);
            if (Alternate != null) actions.Add(new WorldContextAction(AlternateVerb, Alternate, blockedReason: AlternateBlocked));
            if (Shop >= 0) village.AddStallActions(Shop, actions);
            if (!Stock) return;
            void Store(string id, int kind) => actions.Add(new WorldContextAction(ItemCatalog.Get(id).Name + " 넣기",
                () => village.Worker.CommandApproach(this, () => village.PerformWorld(CampaignAction.HelpCamp, "supply", kind)),
                blockedReason: () => village.State.Inventory.AvailableCount(id) == 0 ? "가방에 남은 재료가 없다." : null));
            Store(ItemIds.Mushroom, 0);
            Store(CampProjects.Meat, 1);
        }
    }
}
