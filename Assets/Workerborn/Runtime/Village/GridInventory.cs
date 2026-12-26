using System;
using System.Collections.Generic;

namespace Workerborn
{
    [Serializable]
    public sealed class InventoryEntrySave
    {
        public int id;
        public string itemId;
        public int quantity;
        public int x;
        public int y;
        public EquipmentCondition condition;
        public bool listed;
        public int footprintVersion;
    }

    public sealed class InventoryEntry
    {
        public int Id { get; internal set; }
        public string ItemId { get; internal set; }
        public int Quantity { get; internal set; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public EquipmentCondition Condition { get; internal set; }
        internal bool IsListed { get; set; }
        public ItemSpec Spec => ItemCatalog.Get(ItemId);
        internal InventoryEntry Copy() => (InventoryEntry)MemberwiseClone();
        internal bool MatchesStack(string itemId, EquipmentCondition condition, bool listed = false) =>
            ItemId == itemId && Condition.Equals(condition) && IsListed == listed;
    }

    // Adds are transactional: a full bag never silently destroys part of a pickup.
    public sealed class GridInventory
    {
        internal const int MaxRows = 140;

        private List<InventoryEntry> entries = new List<InventoryEntry>();
        private int nextId = 1;
        public int Columns { get; }
        public int Rows { get; private set; }
        public int Version { get; private set; }
        public IReadOnlyList<InventoryEntry> Entries => entries;

        public GridInventory(int columns = 8, int rows = 4)
        {
            if (columns < 1 || columns > 16 || rows < 1 || rows > MaxRows) throw new ArgumentOutOfRangeException();
            Columns = columns; Rows = rows;
        }

        public int Count(string itemId) => Count(itemId, onlyAvailable: false);

        internal int AvailableCount(string itemId) => Count(itemId, onlyAvailable: true);

        private int Count(string itemId, bool onlyAvailable)
        {
            int count = 0;
            foreach (var entry in entries)
                if (entry.ItemId == itemId && (!onlyAvailable || !entry.IsListed))
                    count += entry.Quantity;
            return count;
        }

        public InventoryEntry Find(int id) => entries.Find(entry => entry.Id == id);

        internal void SetCondition(InventoryEntry entry, EquipmentCondition condition)
        {
            entry.Condition = condition;
            Version++;
        }

        public GridInventory Copy()
        {
            return new GridInventory(Columns, Rows) { entries = CopyEntries(), nextId = nextId, Version = Version };
        }

        public void ReplaceWith(GridInventory other)
        {
            if (other == null || other.Columns != Columns) throw new ArgumentException(nameof(other));
            entries = other.CopyEntries(); Rows = other.Rows; nextId = other.nextId; Version++;
        }

        public bool TryExchange(string removedItem, int removedCount, string addedItem, int addedCount)
        {
            var copy = Copy();
            if (removedCount < 0 || addedCount < 0 || removedCount > 0 && !copy.TryRemove(removedItem, removedCount)
                || addedCount > 0 && !copy.TryAdd(addedItem, addedCount)) return false;
            ReplaceWith(copy);
            return true;
        }

        public bool TryExchangeAt(int entryId, int removedCount, string addedItem, int addedCount)
        {
            var copy = Copy();
            if (!copy.TryRemoveAt(entryId, removedCount) || addedCount < 0 ||
                addedCount > 0 && !copy.TryAdd(addedItem, addedCount))
                return false;
            ReplaceWith(copy);
            return true;
        }

        public bool TryRemoveAt(int id, int quantity) => TryRemoveAt(id, quantity, listed: false);

        internal bool TryRemoveAt(int id, int quantity, bool listed)
        {
            var entry = Find(id);
            if (entry == null || entry.IsListed != listed || quantity < 1 || entry.Quantity < quantity) return false;
            entry.Quantity -= quantity;
            if (entry.Quantity == 0) entries.Remove(entry);
            Version++;
            return true;
        }

        public bool CanAdd(string itemId, int quantity) => BuildAdded(itemId, quantity, default, out _, out _, out _);

        public bool TryAdd(string itemId, int quantity, EquipmentCondition condition = default) =>
            TryAdd(itemId, quantity, condition, listed: false);

        internal bool TryAdd(string itemId, int quantity, EquipmentCondition condition, bool listed)
        {
            if (!BuildAdded(itemId, quantity, condition, out var added, out int next, out _, listed: listed)) return false;
            entries = added;
            nextId = next;
            Version++;
            return true;
        }

        internal int TryAddUpTo(string itemId, int quantity, EquipmentCondition condition = default)
        {
            if (!BuildAdded(itemId, quantity, condition, out var added, out int next, out int accepted, allowPartial: true))
                return 0;
            entries = added;
            nextId = next;
            Version++;
            return accepted;
        }

        private bool BuildAdded(string itemId, int quantity, EquipmentCondition condition, out List<InventoryEntry> result, out int next,
            out int accepted, bool allowPartial = false, bool listed = false)
        {
            result = null;
            next = nextId;
            accepted = 0;
            if (!ItemCatalog.Contains(itemId) || quantity <= 0) return false;
            var spec = ItemCatalog.Get(itemId);
            condition = condition.ForItem(spec);
            var copy = CopyEntries();
            int remaining = quantity;
            foreach (var entry in copy)
            {
                if (!entry.MatchesStack(itemId, condition, listed)) continue;
                int amount = Math.Min(remaining, spec.MaxStack - entry.Quantity);
                entry.Quantity += amount;
                remaining -= amount;
            }
            while (remaining > 0)
            {
                if (!FirstFit(copy, spec, out int x, out int y))
                {
                    if (!allowPartial) return false;
                    break;
                }
                int amount = Math.Min(remaining, spec.MaxStack);
                copy.Add(new InventoryEntry
                {
                    Id = next++, ItemId = itemId, Quantity = amount, X = x, Y = y, Condition = condition, IsListed = listed
                });
                remaining -= amount;
            }
            result = copy;
            accepted = quantity - remaining;
            return accepted > 0;
        }

        public bool TryRemove(string itemId, int quantity)
        {
            if (quantity <= 0 || AvailableCount(itemId) < quantity) return false;
            int remaining = quantity;
            for (int i = entries.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var entry = entries[i];
                if (entry.ItemId != itemId || entry.IsListed) continue;
                int amount = Math.Min(remaining, entry.Quantity);
                entry.Quantity -= amount;
                remaining -= amount;
                if (entry.Quantity == 0) entries.RemoveAt(i);
            }
            Version++;
            return true;
        }

        public bool TryMove(int id, int x, int y)
        {
            var entry = Find(id);
            if (entry == null || entry.IsListed) return false;
            var target = entries.Find(other => other.Id != id && other.X == x && other.Y == y);
            if (target != null && target.MatchesStack(entry.ItemId, entry.Condition) && entry.Spec.MaxStack > 1)
            {
                int transfer = Math.Min(entry.Quantity, target.Spec.MaxStack - target.Quantity);
                if (transfer == 0) return false;
                target.Quantity += transfer;
                entry.Quantity -= transfer;
                if (entry.Quantity == 0) entries.Remove(entry);
            }
            else
            {
                if (!Fits(entries, entry.Spec, x, y, id)) return false;
                entry.X = x; entry.Y = y;
            }
            Version++;
            return true;
        }

        public int MaximumSplitQuantity(int id)
        {
            var source = Find(id);
            return source is { IsListed: false } && source.Quantity > 1 && FirstFit(entries, source.Spec, out _, out _)
                ? source.Quantity - 1 : 0;
        }

        public bool TrySplit(int id) => TrySplit(id, (Find(id)?.Quantity ?? 0) / 2);

        public bool TrySplit(int id, int quantity)
        {
            var source = Find(id);
            if (source == null || source.IsListed || quantity < 1 || quantity >= source.Quantity || !FirstFit(entries, source.Spec, out int x, out int y))
                return false;
            source.Quantity -= quantity;
            entries.Add(new InventoryEntry { Id = nextId++, ItemId = source.ItemId, Quantity = quantity, X = x, Y = y, Condition = source.Condition });
            Version++;
            return true;
        }

        public bool TryPlaceHeld(int id, int x, int y, out int nextHeld)
        {
            nextHeld = id;
            var entry = Find(id);
            if (entry == null) { nextHeld = 0; return false; }
            if (!CanPlace(entry, x, y, out var target)) return false;
            if (target != null && !target.MatchesStack(entry.ItemId, entry.Condition))
            {
                int oldX = entry.X, oldY = entry.Y;
                entry.X = x; entry.Y = y; target.X = oldX; target.Y = oldY;
                nextHeld = target.Id; Version++;
                return true;
            }
            if (!TryMove(id, x, y)) return false;
            nextHeld = target != null && Find(id) != null ? id : 0;
            return true;
        }

        public bool CanPlaceHeld(int id, int x, int y)
        {
            var entry = Find(id);
            return entry != null && CanPlace(entry, x, y, out _);
        }

        internal bool CanPlaceCursorItem(InventoryEntry carried, int x, int y) => CanPlaceCursorItem(carried, x, y, out _);

        private bool CanPlaceCursorItem(InventoryEntry carried, int x, int y, out InventoryEntry target)
        {
            var spec = carried.Spec;
            target = entries.Find(item => item.X == x && item.Y == y);
            return target != null ? target.MatchesStack(spec.Id, carried.Condition) && target.Quantity < spec.MaxStack : Fits(entries, spec, x, y);
        }

        internal int PlaceCursorItem(InventoryEntry carried, int x, int y)
        {
            var spec = carried.Spec;
            if (!CanPlaceCursorItem(carried, x, y, out var target))
                return 0;
            int amount = Math.Min(carried.Quantity, spec.MaxStack - (target?.Quantity ?? 0));
            if (target != null)
                target.Quantity += amount;
            else
                entries.Add(new InventoryEntry { Id = nextId++, ItemId = spec.Id, Quantity = amount, X = x, Y = y, Condition = carried.Condition });
            Version++;
            return amount;
        }

        private bool CanPlace(InventoryEntry entry, int x, int y, out InventoryEntry target)
        {
            target = null;
            if (entry.IsListed)
                return false;
            foreach (var other in entries)
                if (other.Id != entry.Id && x >= other.X && x < other.X + other.Spec.Width
                    && y >= other.Y && y < other.Y + other.Spec.Height)
                {
                    target = other;
                    break;
                }
            if (target == null)
                return Fits(entries, entry.Spec, x, y, entry.Id);
            if (target.IsListed)
                return false;
            if (target.MatchesStack(entry.ItemId, entry.Condition))
                return target.X == x && target.Y == y && target.Quantity < target.Spec.MaxStack;

            return Fits(entries, entry.Spec, x, y, entry.Id, target.Id)
                && Fits(entries, target.Spec, entry.X, entry.Y, entry.Id, target.Id)
                && (x >= entry.X + target.Spec.Width || x + entry.Spec.Width <= entry.X
                    || y >= entry.Y + target.Spec.Height || y + entry.Spec.Height <= entry.Y);
        }

        public void ExpandRows(int rows)
        {
            if (rows < Rows || rows > MaxRows) throw new ArgumentOutOfRangeException(nameof(rows));
            Rows = rows;
            Version++;
        }

        internal bool SetListed(int id, bool listed)
        {
            var entry = Find(id);
            if (entry == null || entry.IsListed == listed)
                return false;
            entry.IsListed = listed;
            Version++;
            return true;
        }

        internal GridInventory CopyListings()
        {
            var stock = new GridInventory(Columns, Rows) { Version = Version, nextId = nextId };
            foreach (var entry in entries)
            {
                if (!entry.IsListed)
                    continue;
                if (!stock.FirstFit(stock.entries, entry.Spec, out int x, out int y))
                {
                    stock.entries = entries.FindAll(item => item.IsListed).ConvertAll(item => item.Copy());
                    break;
                }
                var listing = entry.Copy();
                listing.X = x;
                listing.Y = y;
                stock.entries.Add(listing);
            }
            stock.TrimEmptyRows();
            return stock;
        }

        internal void TrimEmptyRows()
        {
            Rows = 1;
            foreach (var entry in entries)
                Rows = Math.Max(Rows, entry.Y + entry.Spec.Height);
        }

        public bool TryShrinkRows(int rows)
        {
            if (rows < 1 || rows > Rows)
                throw new ArgumentOutOfRangeException(nameof(rows));
            var smaller = new GridInventory(Columns, rows) { nextId = nextId };
            var overflow = new List<InventoryEntry>();
            foreach (var entry in entries)
            {
                if (entry.Y + entry.Spec.Height <= rows)
                    smaller.entries.Add(entry.Copy());
                else
                    overflow.Add(entry.Copy());
            }
            foreach (var entry in overflow)
            {
                if (!smaller.FirstFit(smaller.entries, entry.Spec, out int x, out int y))
                    return false;
                entry.X = x;
                entry.Y = y;
                smaller.entries.Add(entry);
            }
            ReplaceWith(smaller);
            return true;
        }

        private bool FirstFit(List<InventoryEntry> items, ItemSpec spec, out int x, out int y)
        {
            for (y = 0; y <= Rows - spec.Height; y++)
                for (x = 0; x <= Columns - spec.Width; x++)
                    if (Fits(items, spec, x, y)) return true;
            x = y = -1;
            return false;
        }

        private bool Fits(List<InventoryEntry> items, ItemSpec spec, int x, int y, int ignore = -1, int secondIgnore = -1)
        {
            if (x < 0 || y < 0 || x > Columns - spec.Width || y > Rows - spec.Height) return false;
            foreach (var item in items)
            {
                if (item.Id == ignore || item.Id == secondIgnore) continue;
                if (x < item.X + item.Spec.Width && x + spec.Width > item.X
                    && y < item.Y + item.Spec.Height && y + spec.Height > item.Y) return false;
            }
            return true;
        }

        private List<InventoryEntry> CopyEntries()
        {
            var copy = new List<InventoryEntry>();
            foreach (var entry in entries) copy.Add(entry.Copy());
            return copy;
        }

        public InventoryEntrySave[] Export()
        {
            var result = new InventoryEntrySave[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                result[i] = new InventoryEntrySave
                {
                    id = entry.Id, itemId = entry.ItemId, quantity = entry.Quantity, x = entry.X, y = entry.Y, footprintVersion = 1,
                    condition = entry.Condition, listed = entry.IsListed
                };
            }
            return result;
        }

        public static GridInventory Restore(int columns, int rows, InventoryEntrySave[] saved)
        {
            var result = new GridInventory(columns, rows);
            if (saved == null) return result;
            if (saved.Length > columns * rows) throw new ArgumentException("Too many inventory entries.");
            var ids = new HashSet<int>();
            var occupied = new bool[columns, rows];
            var expanded = new List<InventoryEntry>();
            foreach (var item in saved)
            {
                if (item == null || item.id < 1 || item.id > 1000000 || !ids.Add(item.id) || !ItemCatalog.Contains(item.itemId))
                    throw new ArgumentException("Invalid inventory item.");
                var spec = ItemCatalog.Get(item.itemId);
                // First validate the whole original grid. Never repair an already corrupt save.
                var size = (spec.Width, spec.Height);
                if (item.footprintVersion == 0)
                {
                    var old = item.itemId switch
                    {
                        ItemIds.Axe or ItemIds.LegendAxe => (1, 2),
                        ItemIds.FishingRod => (1, 3),
                        ItemIds.Branch or ItemIds.Timber or "firewood" or "field_boots" or "traveler_boots"
                            or "field_gloves" or "traveler_gloves" => (1, 1),
                        _ => size
                    };
                    if (old.Item1 <= spec.Width && old.Item2 <= spec.Height) size = old;
                }
                if (item.footprintVersion is < 0 or > 1 || item.quantity < 1 || item.quantity > spec.MaxStack ||
                    item.x < 0 || item.y < 0 || item.x > columns - size.Width || item.y > rows - size.Height)
                    throw new ArgumentException("Invalid inventory placement or quantity.");
                for (int x = item.x; x < item.x + size.Width; x++)
                    for (int y = item.y; y < item.y + size.Height; y++)
                    {
                        if (occupied[x, y]) throw new ArgumentException("Overlapping inventory entries.");
                        occupied[x, y] = true;
                    }
                var entry = new InventoryEntry
                {
                    Id = item.id, ItemId = item.itemId, Quantity = item.quantity, X = item.x, Y = item.y,
                    Condition = item.condition.ForItem(spec), IsListed = item.listed
                };
                if (size == (spec.Width, spec.Height)) result.entries.Add(entry);
                else expanded.Add(entry);
                result.nextId = Math.Max(result.nextId, item.id + 1);
            }

            // Keep unmodified items in place and move only enlarged entries that collide.
            // Existing bags can be full. Reserve recovery rows rather than losing a stack.
            foreach (var entry in expanded)
            {
                if (!result.Fits(result.entries, entry.Spec, entry.X, entry.Y))
                {
                    int x, y;
                    while (!result.FirstFit(result.entries, entry.Spec, out x, out y))
                    {
                        if (result.Rows == MaxRows || entry.Spec.Width > columns)
                            throw new ArgumentException("No room to migrate inventory.");
                        result.Rows++;
                    }
                    entry.X = x;
                    entry.Y = y;
                }
                result.entries.Add(entry);
            }
            if (expanded.Count > 0)
            {
                var positions = new Dictionary<int, int>();
                for (int i = 0; i < saved.Length; i++) positions.Add(saved[i].id, i);
                result.entries.Sort((a, b) => positions[a.Id].CompareTo(positions[b.Id]));
            }
            return result;
        }
    }
}
