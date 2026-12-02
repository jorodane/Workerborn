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
            CanSell(itemId) && IsPurchasable(itemId) && ItemCatalog.Get(itemId).Price > 0;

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

        internal int MaximumPersonalShopPurchase(VillageState buyer, InventoryEntry listing, int wanted)
        {
            if (wanted <= 0 || listing == null || !listing.IsListed || AwaitingIncarnation || buyer == this || buyer.AwaitingIncarnation)
                return 0;
            int limit = Math.Min(wanted, Math.Min(listing.Quantity, buyer.MaximumBuyQuantity(listing.ItemId)));
            // A full stack sale can free a cell for the payment even when a partial sale cannot.
            for (int count = limit; count > 0; count--)
                if (buyer.InventoryAfterListingPurchase(listing, count) != null && InventoryAfterListingSale(listing, count) != null)
                    return count;
            return 0;
        }

        internal bool TrySellPersonalShopItem(VillageState buyer, int listingId, int quantity = 1)
        {
            var listing = FindPersonalShopListing(listingId);
            if (listing == null || quantity < 1 || quantity > listing.Quantity || AwaitingIncarnation || buyer == this || buyer.AwaitingIncarnation)
                return false;
            var purchase = buyer.InventoryAfterListingPurchase(listing, quantity);
            if (purchase == null)
                return false;
            var payment = InventoryAfterListingSale(listing, quantity);
            if (payment == null)
                return Result(false, "판매 대금을 받을 소지품 공간이 부족해요.");

            Inventory.ReplaceWith(payment);
            buyer.Inventory.ReplaceWith(purchase);
            buyer.ConfirmItemPurchase(listing.ItemId, quantity, listing.Spec.Price * quantity);
            return ConfirmItemSale(listing.ItemId, quantity, listing.Spec.Price * quantity);
        }

        private GridInventory InventoryAfterListingSale(InventoryEntry listing, int quantity)
        {
            var inventory = Inventory.Copy();
            return inventory.TryRemoveAt(listing.Id, quantity, listed: true) &&
                inventory.TryAdd(ItemIds.Gold, listing.Spec.Price * quantity) ? inventory : null;
        }

        private GridInventory InventoryAfterListingPurchase(InventoryEntry listing, int quantity)
        {
            if (quantity > MaximumBuyQuantity(listing.ItemId))
                return null;
            var inventory = Inventory.Copy();
            return inventory.TryRemove(ItemIds.Gold, listing.Spec.Price * quantity) &&
                inventory.TryAdd(listing.ItemId, quantity, listing.Condition) ? inventory : null;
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
