using System;
using System.Collections.Generic;

namespace Workerborn
{
    // These transactions know nothing about the cursor, AI, locomotion or a specific NPC.
    // The stack is captured when the command is issued and checked again at arrival.
    internal static class ItemTransfer
    {
        internal const float HandoffReach = 2f;
        internal static bool Matches(VillageState source, InventoryEntry requested)
        {
            if (source == null || source.AwaitingIncarnation || requested == null || requested.Quantity <= 0 ||
                requested.IsListed || !ItemCatalog.Contains(requested.ItemId))
                return false;
            var current = source.CarriedItem(requested.Id);
            return current != null && current.Quantity == requested.Quantity &&
                current.MatchesStack(requested.ItemId, requested.Condition);
        }

        internal static int Give(VillageState source, VillageState recipient, InventoryEntry requested)
        {
            if (recipient == null || recipient == source || recipient.AwaitingIncarnation || !Matches(source, requested))
                return 0;

            // Plan against a copy. If the receiver is full or the source changes, neither inventory is changed.
            var receiving = recipient.Inventory.Copy();
            int amount = receiving.TryAddUpTo(requested.ItemId, requested.Quantity, requested.Condition);
            if (amount == 0 || !source.TryRemoveCarriedItem(requested.Id, amount))
                return 0;
            recipient.Inventory.ReplaceWith(receiving);
            return amount;
        }
    }

    public sealed partial class VillageState
    {
        internal void ApplyHandoffInventory(VillageState snapshot)
        {
            Inventory.ReplaceWith(snapshot.Inventory);
            CursorItem = snapshot.CursorItem?.Copy();
            cursorItemWasSplit = snapshot.cursorItemWasSplit;
            Version++;
        }
    }

    [Serializable]
    public sealed class FacilityStockItemSave
    {
        public string itemId;
        public int quantity;
        public EquipmentCondition condition;
    }

    [Serializable]
    public sealed class FacilityStockSave
    {
        public string id;
        public FacilityStockItemSave[] items = Array.Empty<FacilityStockItemSave>();
    }

    // Physical facilities may accept different items up to independently authored limits.
    // Unlike a character's grid this is a material stock, with no cell packing.
    internal sealed class FacilityStock
    {
        private readonly Dictionary<string, int> limits = new Dictionary<string, int>();
        private readonly List<FacilityStockItemSave> items = new List<FacilityStockItemSave>();

        internal FacilityStock(IEnumerable<KeyValuePair<string, int>> accepted)
        {
            foreach (var rule in accepted)
                if (ItemCatalog.Contains(rule.Key) && rule.Value > 0)
                    limits.TryAdd(rule.Key, rule.Value);
        }

        internal int Capacity(string itemId) => itemId != null && limits.TryGetValue(itemId, out int capacity) ? capacity : 0;
        internal int Count(string itemId)
        {
            int count = 0;
            foreach (var item in items)
                if (item.itemId == itemId)
                    count += item.quantity;
            return count;
        }

        internal int Remaining(string itemId) => Math.Max(0, Capacity(itemId) - Count(itemId));

        internal int Deposit(VillageState source, InventoryEntry requested)
        {
            if (!ItemTransfer.Matches(source, requested))
                return 0;
            int amount = Math.Min(requested.Quantity, Remaining(requested.ItemId));
            if (amount <= 0 || !source.TryRemoveCarriedItem(requested.Id, amount))
                return 0;
            Add(requested.ItemId, amount, requested.Condition);
            return amount;
        }

        // A future crafting or cooking action can consume its materials without creating a world drop.
        internal bool TryConsume(string itemId, int quantity)
        {
            if (quantity <= 0 || Count(itemId) < quantity)
                return false;
            for (int i = items.Count - 1; i >= 0 && quantity > 0; i--)
            {
                var item = items[i];
                if (item.itemId != itemId)
                    continue;
                int used = Math.Min(quantity, item.quantity);
                item.quantity -= used;
                quantity -= used;
                if (item.quantity == 0)
                    items.RemoveAt(i);
            }
            return true;
        }

        // Workers can collect materials for another task. Their bag capacity still applies.
        internal int Withdraw(VillageState recipient, string itemId, int quantity)
        {
            if (recipient == null || recipient.AwaitingIncarnation || quantity <= 0)
                return 0;
            int transferred = 0;
            for (int i = 0; i < items.Count && transferred < quantity;)
            {
                var item = items[i];
                if (item.itemId != itemId)
                {
                    i++;
                    continue;
                }
                int amount = recipient.Inventory.TryAddUpTo(itemId, Math.Min(quantity - transferred, item.quantity), item.condition);
                item.quantity -= amount;
                transferred += amount;
                if (item.quantity == 0)
                    items.RemoveAt(i);
                else
                    i++;
            }
            return transferred;
        }

        internal FacilityStockItemSave[] Capture()
        {
            var result = new FacilityStockItemSave[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                result[i] = new FacilityStockItemSave { itemId = item.itemId, quantity = item.quantity, condition = item.condition };
            }
            return result;
        }

        internal void Restore(IEnumerable<FacilityStockItemSave> saved)
        {
            items.Clear();
            if (saved == null)
                return;
            foreach (var item in saved)
                if (item != null && item.quantity > 0 && ItemCatalog.Contains(item.itemId))
                {
                    // Keep existing materials even if a later era reduces the receiving limit.
                    int amount = Math.Min(item.quantity, int.MaxValue - Count(item.itemId));
                    if (amount > 0)
                        Add(item.itemId, amount, item.condition);
                }
        }

        private void Add(string itemId, int quantity, EquipmentCondition condition)
        {
            condition = condition.ForItem(ItemCatalog.Get(itemId));
            foreach (var entry in items)
                if (entry.itemId == itemId && entry.condition.Equals(condition))
                {
                    entry.quantity += quantity;
                    return;
                }
            items.Add(new FacilityStockItemSave { itemId = itemId, quantity = quantity, condition = condition });
        }
    }
}
