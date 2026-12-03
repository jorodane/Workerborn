using System;

namespace Workerborn
{
    public sealed partial class VillageState
    {
        private const int LegacyPersonalShopSaveSchema = 20;
        private const int InventoryListingSaveSchema = 22;
        internal const int LegacyPersonalShopRows = 4;
        private GridInventory catalogSource, listingCatalog;

        internal GridInventory PersonalShopCatalog
        {
            get
            {
                if (catalogSource != Inventory || listingCatalog.Version != Inventory.Version)
                {
                    catalogSource = Inventory;
                    listingCatalog = Inventory.CopyListings();
                }
                return listingCatalog;
            }
        }

        internal bool CanListPersonalShopItem(string itemId) =>
            IsPurchasable(itemId) && ItemCatalog.Get(itemId).Price > 0;

        internal InventoryEntry FindPersonalShopListing(int id) =>
            Inventory.Find(id) is { IsListed: true } entry ? entry : null;

        internal bool TryListPersonalShopItem(int entryId)
        {
            var entry = CarriedItem(entryId);
            if (AwaitingIncarnation || entry == null || entry.IsListed || !CanListPersonalShopItem(entry.ItemId))
                return Result(false, "판매 등록할 수 없는 물건입니다.");
            int quantity = entry.Quantity;
            if (entryId == 0)
            {
                if (!Inventory.TryAdd(entry.ItemId, quantity, entry.Condition, listed: true))
                    return Result(false, "판매할 묶음을 넣을 소지품 공간이 부족해요.");
                RemoveCursorQuantity(quantity);
            }
            else
                Inventory.SetListed(entryId, true);
            return Result(true, $"{entry.Spec.Name} {quantity:N0}개를 개당 {entry.Spec.Price:N0} Gold에 판매 등록했어요.");
        }

        internal bool TryCancelPersonalShopListing(int listingId)
        {
            var listing = FindPersonalShopListing(listingId);
            if (AwaitingIncarnation || listing == null || !Inventory.SetListed(listingId, false))
                return false;
            return Result(true, $"{listing.Spec.Name} {listing.Quantity:N0}개의 판매 등록을 취소했어요.");
        }

        internal InventoryEntry FindPersonalShopOffer(VillageState buyer, Func<ItemSpec, float> mealCost = null,
            Func<ItemSpec, int> wanted = null, bool eatingNow = true)
        {
            if (AwaitingIncarnation || buyer == this || buyer.AwaitingIncarnation)
                return null;
            InventoryEntry best = null;
            float bestCost = float.PositiveInfinity;
            foreach (var listing in Inventory.Entries)
            {
                if (!listing.IsListed || mealCost != null && (!listing.Spec.IsFood || eatingNow && !buyer.CanFinishServing(listing.Spec)))
                    continue;
                float cost = mealCost?.Invoke(listing.Spec) ?? listing.Spec.Price;
                if (cost > bestCost || best != null && cost == bestCost &&
                    string.CompareOrdinal(listing.ItemId, best.ItemId) >= 0 ||
                    MaximumPersonalShopPurchase(buyer, listing, wanted?.Invoke(listing.Spec) ?? 1) == 0)
                    continue;
                best = listing;
                bestCost = cost;
            }
            return best;
        }

        internal InventoryEntry ListingFor(string itemId, int listingId = 0)
        {
            if (listingId != 0)
                return FindPersonalShopListing(listingId) is { } exact && exact.ItemId == itemId ? exact : null;
            foreach (var item in Inventory.Entries)
                if (item.IsListed && item.ItemId == itemId)
                    return item;
            return null;
        }

        internal int MaximumPersonalShopPurchase(VillageState buyer, InventoryEntry listing, int wanted, bool placeOnCursor = false) =>
            MaximumTrade(buyer, listing, wanted, placeOnCursor, listed: true);

        internal int MaximumDirectSale(VillageState buyer, int entryId, int wanted) =>
            MaximumTrade(buyer, CarriedItem(entryId), wanted, placeOnCursor: false, listed: false);

        private int MaximumTrade(VillageState buyer, InventoryEntry entry, int wanted, bool placeOnCursor, bool listed)
        {
            if (wanted <= 0 || entry == null || entry.IsListed != listed || AwaitingIncarnation || buyer == this ||
                buyer == null || buyer.AwaitingIncarnation || entry.Spec.Price <= 0 ||
                listed && !CanListPersonalShopItem(entry.ItemId) || !listed && !CanSell(entry.ItemId) ||
                placeOnCursor && buyer.CursorItem != null)
                return 0;
            int affordable = listed ? buyer.MaximumBuyQuantity(entry.ItemId) : buyer.Gold / entry.Spec.Price;
            int limit = Math.Min(wanted, Math.Min(entry.Quantity, affordable));
            // A full-stack sale can free a cell for the payment even when a partial sale cannot.
            for (int count = limit; count > 0; count--)
                if (buyer.InventoryAfterTradePurchase(entry, count, placeOnCursor) != null &&
                    InventoryAfterTradeSale(entry, count, listed) != null)
                    return count;
            return 0;
        }

        internal bool TrySellPersonalShopItem(VillageState buyer, int listingId, int quantity = 1, bool placeOnCursor = false) =>
            TryTrade(buyer, FindPersonalShopListing(listingId), quantity, placeOnCursor, listed: true);

        internal bool TrySellToCharacter(VillageState buyer, int entryId, int quantity) =>
            TryTrade(buyer, CarriedItem(entryId), quantity, placeOnCursor: false, listed: false);

        private bool TryTrade(VillageState buyer, InventoryEntry entry, int quantity, bool placeOnCursor, bool listed)
        {
            if (entry == null || quantity < 1 || MaximumTrade(buyer, entry, quantity, placeOnCursor, listed) != quantity)
                return false;
            var purchase = buyer.InventoryAfterTradePurchase(entry, quantity, placeOnCursor);
            var payment = InventoryAfterTradeSale(entry, quantity, listed);
            if (purchase == null || payment == null)
                return false;

            // Both bags are planned before any asset changes hands.
            Inventory.ReplaceWith(payment);
            if (entry.Id == 0)
                RemoveCursorQuantity(quantity);
            buyer.Inventory.ReplaceWith(purchase);
            if (placeOnCursor)
            {
                buyer.CursorItem = new InventoryEntry { ItemId = entry.ItemId, Quantity = quantity, Condition = entry.Condition };
                buyer.cursorItemWasSplit = false;
                buyer.Version++;
            }
            buyer.ConfirmItemPurchase(entry.ItemId, quantity, entry.Spec.Price * quantity);
            return ConfirmItemSale(entry.ItemId, quantity, entry.Spec.Price * quantity);
        }

        private GridInventory InventoryAfterTradeSale(InventoryEntry entry, int quantity, bool listed)
        {
            var inventory = Inventory.Copy();
            return (entry.Id == 0 || inventory.TryRemoveAt(entry.Id, quantity, listed)) &&
                inventory.TryAdd(ItemIds.Gold, entry.Spec.Price * quantity) ? inventory : null;
        }

        private GridInventory InventoryAfterTradePurchase(InventoryEntry entry, int quantity, bool placeOnCursor)
        {
            var inventory = Inventory.Copy();
            return inventory.TryRemove(ItemIds.Gold, entry.Spec.Price * quantity) &&
                (placeOnCursor || inventory.TryAdd(entry.ItemId, quantity, entry.Condition)) ? inventory : null;
        }

        // A resident uses the same listing state as a player. Partial reserves are
        // split transactionally; lack of a spare cell simply leaves them unlisted.
        internal void ListSurplus(string itemId, int keep)
        {
            if (!CanListPersonalShopItem(itemId))
                return;
            int surplus = Inventory.AvailableCount(itemId) - Math.Max(0, keep);
            if (surplus <= 0)
                return;
            var entries = new System.Collections.Generic.List<InventoryEntry>(Inventory.Entries);
            foreach (var entry in entries)
            {
                if (entry.IsListed || entry.ItemId != itemId)
                    continue;
                int quantity = Math.Min(surplus, entry.Quantity);
                if (quantity == entry.Quantity)
                {
                    if (!TryListPersonalShopItem(entry.Id))
                        continue;
                }
                else
                {
                    var copy = Inventory.Copy();
                    if (!copy.TryRemoveAt(entry.Id, quantity) || !copy.TryAdd(itemId, quantity, entry.Condition, listed: true))
                        continue;
                    Inventory.ReplaceWith(copy);
                }
                surplus -= quantity;
                if (surplus <= 0)
                    break;
            }
        }

        private void RestorePersonalShop(CharacterSave save)
        {
            foreach (var entry in Inventory.Entries)
                if (entry.IsListed && (save.schema < InventoryListingSaveSchema || !CanListPersonalShopItem(entry.ItemId)))
                    throw new ArgumentException("Invalid inventory listing.");

            if (save.schema < LegacyPersonalShopSaveSchema || save.schema >= InventoryListingSaveSchema ||
                save.personalShop == null || save.personalShop.Length == 0)
                return;
            var legacy = GridInventory.Restore(PreviousInventoryColumns, LegacyPersonalShopRows, save.personalShop);
            foreach (var listing in legacy.Entries)
                if (!CanListPersonalShopItem(listing.ItemId))
                    throw new ArgumentException("Invalid personal shop listing.");

            var combined = Inventory.Copy();
            foreach (var listing in legacy.Entries)
                if (!combined.TryAdd(listing.ItemId, listing.Quantity, listing.Condition, listed: true))
                {
                    legacy.TrimEmptyRows();
                    Inventory.AppendLegacyListings(legacy);
                    return;
                }
            Inventory.ReplaceWith(combined);
        }
    }
}
