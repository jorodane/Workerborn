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
            MarketChange = snapshot.MarketChange;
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
        // Absolute in-game minute through which timed inputs have been consumed.
        public double consumedThrough = -1d;
        public double readyAt;
        public FacilityStockItemSave[] items = Array.Empty<FacilityStockItemSave>();
    }

    internal readonly struct FacilitySupplyRule
    {
        internal readonly string Item;
        internal readonly int Capacity, ConsumptionMinutes, ConsumptionAmount, PerUse;

        internal FacilitySupplyRule(string item, int capacity, int consumptionMinutes, int consumptionAmount, int perUse = 0)
        {
            Item = item;
            Capacity = capacity;
            ConsumptionMinutes = Math.Max(0, consumptionMinutes);
            ConsumptionAmount = Math.Max(0, consumptionAmount);
            PerUse = Math.Max(0, perUse);
        }

        internal bool Timed => ConsumptionMinutes > 0 && ConsumptionAmount > 0;
        internal bool IsConfigured => Capacity > 0 && ItemCatalog.Contains(Item) && (Timed || PerUse > 0);
    }

    // Inputs are committed to a facility's operation, never stored for later withdrawal.
    // Every accepted resource must have a periodic consumption rate or a per-use cost.
    internal sealed class FacilityStock
    {
        private readonly Dictionary<string, FacilitySupplyRule> rules = new Dictionary<string, FacilitySupplyRule>();
        private readonly List<FacilityStockItemSave> items = new List<FacilityStockItemSave>();
        internal double ConsumedThrough { get; private set; } = -1d;
        internal double ReadyAt { get; private set; }
        internal bool Occupied => ReadyAt > 0;
        internal bool Ready => Occupied && ConsumedThrough >= ReadyAt;

        internal bool TryStartBatch(double now, double duration)
        {
            if (Occupied || !double.IsFinite(now) || now < 0 || !double.IsFinite(now + duration) || duration <= 0) return false;
            AdvanceTime(now);
            if (!TryUse()) return false;
            ReadyAt = now + duration;
            return true;
        }

        internal bool TryCollect(VillageState producer, string output, int quantity)
        {
            if (!Ready || producer == null || producer.AwaitingIncarnation || quantity <= 0 ||
                !producer.Inventory.TryAdd(output, quantity)) return false;
            ReadyAt = 0;
            return true;
        }

        internal FacilityStock(IEnumerable<FacilitySupplyRule> accepted)
        {
            foreach (var rule in accepted)
                if (rule.IsConfigured)
                    rules.TryAdd(rule.Item, rule);
        }

        internal int Capacity(string itemId) => itemId != null && rules.TryGetValue(itemId, out var rule) ? rule.Capacity : 0;
        internal int Count(string itemId)
        {
            int count = 0;
            foreach (var item in items)
                if (item.itemId == itemId)
                    count += item.quantity;
            return count;
        }

        internal int Remaining(string itemId) => Math.Max(0, Capacity(itemId) - Count(itemId));

        internal int Deposit(VillageState source, InventoryEntry requested, double now)
        {
            AdvanceTime(now);
            if (!ItemTransfer.Matches(source, requested))
                return 0;
            int amount = Math.Min(requested.Quantity, Remaining(requested.ItemId));
            if (amount <= 0 || !source.TryRemoveCarriedItem(requested.Id, amount))
                return 0;
            Add(requested.ItemId, amount, requested.Condition);
            return amount;
        }

        // Use calendar boundaries rather than frame counts, including sleep and time skips.
        // Empty periods aren't charged against materials delivered later.
        internal void AdvanceTime(double now)
        {
            if (double.IsNaN(now) || double.IsInfinity(now) || now < 0)
                return;
            if (ConsumedThrough >= 0 && now > ConsumedThrough)
                foreach (var rule in rules.Values)
                {
                    if (!rule.Timed)
                        continue;
                    double ticks = Math.Floor(now / rule.ConsumptionMinutes) -
                        Math.Floor(ConsumedThrough / rule.ConsumptionMinutes);
                    int amount = (int)Math.Min(Count(rule.Item), ticks * rule.ConsumptionAmount);
                    if (amount > 0)
                        TryConsume(rule.Item, amount);
                }
            if (now > ConsumedThrough)
                ConsumedThrough = now;
        }

        internal bool CanUse
        {
            get
            {
                if (Occupied) return false;
                bool hasInputs = false;
                foreach (var rule in rules.Values)
                    if (rule.PerUse > 0)
                    {
                        hasInputs = true;
                        if (Count(rule.Item) < rule.PerUse)
                            return false;
                    }
                return hasInputs;
            }
        }

        // One use consumes the complete recipe, or nothing when any input is missing.
        internal bool TryUse()
        {
            if (!CanUse)
                return false;
            foreach (var rule in rules.Values)
                if (rule.PerUse > 0)
                    TryConsume(rule.Item, rule.PerUse);
            return true;
        }

        internal bool TryProduce(VillageState producer, string output, int quantity)
        {
            if (producer == null || producer.AwaitingIncarnation || quantity <= 0 || !CanUse)
                return false;
            var inventory = producer.Inventory.Copy();
            if (!inventory.TryAdd(output, quantity) || !TryUse())
                return false;
            producer.Inventory.ReplaceWith(inventory);
            return true;
        }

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

        internal void Clear(double now)
        {
            items.Clear();
            ReadyAt = 0;
            ConsumedThrough = -1d;
            AdvanceTime(now);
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

        internal void Restore(IEnumerable<FacilityStockItemSave> saved, double consumedThrough = -1d, double readyAt = 0)
        {
            items.Clear();
            ReadyAt = double.IsFinite(readyAt) && readyAt > 0 ? readyAt : 0;
            ConsumedThrough = double.IsFinite(consumedThrough) && consumedThrough >= 0 ? consumedThrough : -1d;
            if (saved == null)
                return;
            foreach (var item in saved)
                if (item != null && item.quantity > 0 && Capacity(item.itemId) > 0)
                {
                    int amount = Math.Min(item.quantity, Capacity(item.itemId) - Count(item.itemId));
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
