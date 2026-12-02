using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Add to the clickable object of any facility: a wood rack, cooking station, storage crate, etc.
    [DisallowMultipleComponent]
    public sealed class VillageFacilityStock : WorldInteractable
    {
        [Serializable]
        private sealed class AcceptedItem
        {
            public ItemDefinition item;
            [Min(1)] public int capacity = 20;
        }

        [SerializeField] private string displayName = "물품 보관함";
        [SerializeField] private AcceptedItem[] accepts = Array.Empty<AcceptedItem>();
        private FacilityStock stock;

        public override string DisplayName => displayName;
        public override string InteractionVerb => "보관 물품 확인";
        internal FacilityStock Stock => stock ??= new FacilityStock(AcceptanceRules());
        public int Count(string itemId) => Stock.Count(itemId);
        public int Capacity(string itemId) => Stock.Capacity(itemId);
        public int Remaining(string itemId) => Stock.Remaining(itemId);
        public bool TryConsume(string itemId, int quantity) => Stock.TryConsume(itemId, quantity);

        private IEnumerable<KeyValuePair<string, int>> AcceptanceRules()
        {
            foreach (var rule in accepts)
                if (rule?.item != null && rule.capacity > 0 && ItemCatalog.Contains(rule.item.Id))
                    yield return new KeyValuePair<string, int>(rule.item.Id, rule.capacity);
        }

        protected override void Interact(HarvestWorker worker) => worker.CommandApproach(this);
        protected override void OnArrived(VillagePrototype village, HarvestWorker worker)
        {
            if (!worker.IsLocallyControlled)
                return;
            var lines = new List<string>();
            foreach (var rule in AcceptanceRules())
                lines.Add($"{ItemCatalog.Get(rule.Key).Name} ({Count(rule.Key):N0}/{rule.Value:N0})");
            village.Hud.ShowToast(lines.Count > 0 ? $"{DisplayName}: {string.Join(", ", lines)}" : $"{DisplayName}: 보관 물품이 설정되지 않았어요.");
        }
    }
}
