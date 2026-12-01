using System;

namespace Workerborn
{
    public sealed partial class VillageState
    {
        private const int PersonalShopSaveSchema = 20;
        internal const int PersonalShopColumns = InventoryColumns;
        internal const int PersonalShopRows = 4;
        internal GridInventory PersonalShop { get; private set; } = new GridInventory(PersonalShopColumns, PersonalShopRows);

        internal bool CanListPersonalShopItem(string itemId) =>
            CanSell(itemId) && IsPurchasable(itemId) && ItemCatalog.Get(itemId).Price > 0;

        internal bool TryListPersonalShopItem(int entryId, int? x = null, int y = 0)
        {
            var entry = CarriedItem(entryId);
            if (AwaitingIncarnation || entry == null || !CanListPersonalShopItem(entry.ItemId))
                return Result(false, "나의 상점에 진열할 수 없는 물건입니다.");

            var stock = PersonalShop.Copy();
            bool fits = x.HasValue ? stock.PlaceCursorItem(entry, x.Value, y) == entry.Quantity
                : stock.TryAdd(entry.ItemId, entry.Quantity, entry.Condition);
            if (!fits)
                return Result(false, "묶음 전체를 진열할 자리가 부족해요.");
            int quantity = entry.Quantity;
            if (!TryRemoveCarriedItem(entryId, quantity))
                return false;
            PersonalShop.ReplaceWith(stock);
            return Result(true, $"{entry.Spec.Name} {quantity:N0}개를 개당 {entry.Spec.Price:N0} Gold에 진열했어요.");
        }

        internal bool TryWithdrawPersonalShopItem(int listingId)
        {
            var listing = PersonalShop.Find(listingId);
            if (AwaitingIncarnation || listing == null)
                return false;
            int quantity = listing.Quantity;
            if (!Inventory.TryAdd(listing.ItemId, quantity, listing.Condition))
                return Result(false, "진열품을 회수할 소지품 공간이 부족합니다.");
            PersonalShop.TryRemoveAt(listingId, quantity);
            return Result(true, $"{listing.Spec.Name} {quantity:N0}개를 회수했어요.");
        }

        internal InventoryEntry FindPersonalShopOffer(VillageState buyer, bool foodOnly = false)
        {
            if (AwaitingIncarnation || buyer == this || buyer.AwaitingIncarnation)
                return null;
            foreach (var listing in PersonalShop.Entries)
                if ((!foodOnly || listing.Spec.IsFood && buyer.CanFinishServing(listing.Spec)) &&
                    buyer.InventoryAfterListingPurchase(listing) != null && Inventory.CanAdd(ItemIds.Gold, listing.Spec.Price))
                    return listing;
            return null;
        }

        internal bool TrySellPersonalShopItem(VillageState buyer, int listingId)
        {
            var listing = PersonalShop.Find(listingId);
            if (listing == null || AwaitingIncarnation || buyer == this || buyer.AwaitingIncarnation)
                return false;
            var purchase = buyer.InventoryAfterListingPurchase(listing);
            if (purchase == null)
                return false;
            var payment = Inventory.Copy();
            if (!payment.TryAdd(ItemIds.Gold, listing.Spec.Price))
                return Result(false, "판매 대금을 받을 소지품 공간이 부족해요.");

            PersonalShop.TryRemoveAt(listingId, 1);
            Inventory.ReplaceWith(payment);
            buyer.Inventory.ReplaceWith(purchase);
            return Result(true, $"{listing.Spec.Name} 1개 판매 · {listing.Spec.Price:N0} Gold");
        }

        private GridInventory InventoryAfterListingPurchase(InventoryEntry listing)
        {
            if (Gold < listing.Spec.Price || AlreadyOwnsUniquePurchase(listing.ItemId))
                return null;
            var inventory = Inventory.Copy();
            return inventory.TryRemove(ItemIds.Gold, listing.Spec.Price) &&
                inventory.TryAdd(listing.ItemId, 1, listing.Condition) ? inventory : null;
        }

        private void RestorePersonalShop(CharacterSave save)
        {
            if (save.schema < PersonalShopSaveSchema || save.personalShop == null || save.personalShop.Length == 0)
                return;
            PersonalShop = GridInventory.Restore(PersonalShopColumns, PersonalShopRows, save.personalShop);
            foreach (var listing in PersonalShop.Entries)
                if (!CanListPersonalShopItem(listing.ItemId))
                    throw new ArgumentException("Invalid personal shop listing.");
        }
    }
}
