using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class ItemTransferTests
    {
        private static FacilityStock Store(string id, int capacity) =>
            new FacilityStock(new[] { new FacilitySupplyRule(id, capacity, 60, 1) });

        [Test]
        public void AWholeHeldStackCanBeGivenWithoutMoneyOrADrop()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var receiver = new VillageState(sender.Rules);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Potato, 8), Is.True);
            var stack = sender.Inventory.Entries[0].Copy();
            Assert.That(ItemTransfer.Give(sender, receiver, stack), Is.EqualTo(8));
            Assert.That(sender.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(receiver.Inventory.Count(ItemIds.Potato), Is.EqualTo(8));
            Assert.That(sender.Gold + receiver.Gold, Is.Zero);
            Assert.That(ItemTransfer.Give(sender, receiver, stack), Is.Zero);
            Assert.That(receiver.Inventory.Count(ItemIds.Potato), Is.EqualTo(8));
        }

        [Test]
        public void AFullRecipientOnlyTakesTheQuantityThatFits()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var receiver = new VillageState(sender.Rules);
            receiver.Inventory.ReplaceWith(new GridInventory(VillageState.InventoryColumns, 1));
            int capacity = VillageState.InventoryColumns * ItemCatalog.Get(ItemIds.Potato).MaxStack;
            Assert.That(receiver.Inventory.TryAdd(ItemIds.Potato, capacity - 2), Is.True);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Potato, 7), Is.True);
            var stack = sender.Inventory.Entries[0].Copy();

            Assert.That(ItemTransfer.Give(sender, receiver, stack), Is.EqualTo(2));
            Assert.That(sender.Inventory.Find(stack.Id).Quantity, Is.EqualTo(5));
            Assert.That(receiver.Inventory.Count(ItemIds.Potato), Is.EqualTo(capacity));
            int senderVersion = sender.Inventory.Version, receiverVersion = receiver.Inventory.Version;
            Assert.That(ItemTransfer.Give(sender, receiver, sender.Inventory.Find(stack.Id).Copy()), Is.Zero);
            Assert.That(sender.Inventory.Version, Is.EqualTo(senderVersion));
            Assert.That(receiver.Inventory.Version, Is.EqualTo(receiverVersion));
        }

        [Test]
        public void StaleListedAndSelfTransfersDoNotChangeInventories()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var receiver = new VillageState(sender.Rules);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Potato, 7), Is.True);
            var stack = sender.Inventory.Entries[0].Copy();
            Assert.That(ItemTransfer.Give(sender, sender, stack), Is.Zero);
            Assert.That(sender.Inventory.TryRemoveAt(stack.Id, 1), Is.True);
            Assert.That(ItemTransfer.Give(sender, receiver, stack), Is.Zero);
            var current = sender.Inventory.Find(stack.Id);
            current.IsListed = true;
            Assert.That(ItemTransfer.Give(sender, receiver, current.Copy()), Is.Zero);
            Assert.That(receiver.Inventory.Count(ItemIds.Potato), Is.Zero);
            Assert.That(sender.Inventory.Count(ItemIds.Potato), Is.EqualTo(6));
        }

        [Test]
        public void SplitCursorStackRemainsHeldAfterAPartialDepositThenCanBeGiven()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var receiver = new VillageState(sender.Rules);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Potato, 10), Is.True);
            Assert.That(sender.TrySplitStack(sender.Inventory.Entries[0].Id, 7), Is.True);
            var store = Store(ItemIds.Potato, 4);
            Assert.That(store.Deposit(sender, sender.CursorItem.Copy(), sender.WorldMinute), Is.EqualTo(4));
            Assert.That(sender.CursorItem.Quantity, Is.EqualTo(3));
            Assert.That(sender.Inventory.Count(ItemIds.Potato), Is.EqualTo(3));
            Assert.That(store.Count(ItemIds.Potato), Is.EqualTo(4));
            Assert.That(store.Remaining(ItemIds.Potato), Is.Zero);

            Assert.That(store.Deposit(sender, sender.CursorItem.Copy(), sender.WorldMinute), Is.Zero);
            Assert.That(ItemTransfer.Give(sender, receiver, sender.CursorItem.Copy()), Is.EqualTo(3));
            Assert.That(sender.CursorItem, Is.Null);
            Assert.That(receiver.Inventory.Count(ItemIds.Potato), Is.EqualTo(3));
        }

        [Test]
        public void FacilityKeepsEachMaterialLimitAndCanSupplyAnotherWorkTask()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var cook = new VillageState(sender.Rules);
            var store = new FacilityStock(new[]
            {
                new FacilitySupplyRule(ItemIds.Branch, 5, 60, 1, perUse: 1),
                new FacilitySupplyRule(ItemIds.Potato, 8, 60, 1, perUse: 2)
            });
            Assert.That(sender.Inventory.TryAdd(ItemIds.Branch, 9), Is.True);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Potato, 3), Is.True);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Bread, 2), Is.True);
            Assert.That(store.Deposit(sender, sender.Inventory.Entries[0].Copy(), sender.WorldMinute), Is.EqualTo(5));
            Assert.That(store.Deposit(sender, sender.Inventory.Entries[1].Copy(), sender.WorldMinute), Is.EqualTo(3));
            Assert.That(store.Deposit(sender, sender.Inventory.Entries[1].Copy(), sender.WorldMinute), Is.Zero);
            Assert.That(sender.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
            Assert.That(store.TryConsume(ItemIds.Branch, 6), Is.False);
            Assert.That(store.TryConsume(ItemIds.Branch, 2), Is.True);

            Assert.That(store.TryProduce(cook, ItemIds.Bread, 2), Is.True);
            Assert.That(cook.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
            Assert.That(store.Remaining(ItemIds.Branch), Is.EqualTo(3));
            Assert.That(store.Remaining(ItemIds.Potato), Is.EqualTo(7));
            Assert.That(store.TryProduce(cook, ItemIds.Bread, 2), Is.False);
        }

        [Test]
        public void PreparedBatchSurvivesLeavingAndIsCollectedExactlyOnce()
        {
            var cook = new VillageState(PrototypeTestContent.Rules());
            var rules = new[] { new FacilitySupplyRule(ItemIds.Potato, 8, 0, 0, perUse: 2) };
            var station = new FacilityStock(rules);
            station.Restore(new[] { new FacilityStockItemSave { itemId = ItemIds.Potato, quantity = 4 } });
            Assert.That(station.TryStartBatch(40, 100), Is.True);
            Assert.That(station.Count(ItemIds.Potato), Is.EqualTo(2));
            Assert.That(station.TryStartBatch(41, 100), Is.False);
            var restored = new FacilityStock(rules);
            restored.Restore(station.Capture(), station.ConsumedThrough, station.ReadyAt);
            restored.AdvanceTime(139);
            Assert.That(restored.TryCollect(cook, ItemIds.Bread, 2), Is.False);
            restored.AdvanceTime(140);
            var small = new GridInventory(VillageState.InventoryColumns, 1);
            Assert.That(small.TryAdd(ItemIds.Branch, ItemCatalog.Get(ItemIds.Branch).MaxStack * (small.Columns / ItemCatalog.Get(ItemIds.Branch).Width)), Is.True);
            cook.Inventory.ReplaceWith(small);
            Assert.That(restored.TryCollect(cook, ItemIds.Bread, 2), Is.False);
            Assert.That(restored.Ready, Is.True);
            cook.Inventory.ReplaceWith(new GridInventory(VillageState.InventoryColumns, 1));
            Assert.That(restored.TryCollect(cook, ItemIds.Bread, 2), Is.True);
            Assert.That(restored.TryCollect(cook, ItemIds.Bread, 2), Is.False);
            Assert.That(cook.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
            Assert.That(restored.Count(ItemIds.Potato), Is.EqualTo(2));
        }

        [Test]
        public void AFacilityOperationCannotCreateFoodOrConsumePartialInputsWhenTheBagIsFull()
        {
            var state = new VillageState(PrototypeTestContent.Rules());
            var store = new FacilityStock(new[]
            {
                new FacilitySupplyRule(ItemIds.Branch, 8, 0, 0, perUse: 1),
                new FacilitySupplyRule(ItemIds.Potato, 8, 0, 0, perUse: 1)
            });
            store.Restore(new[]
            {
                new FacilityStockItemSave { itemId = ItemIds.Branch, quantity = 2 },
                new FacilityStockItemSave { itemId = ItemIds.Potato, quantity = 1 }
            });
            var small = new GridInventory(VillageState.InventoryColumns, 1);
            Assert.That(small.TryAdd(ItemIds.Branch, ItemCatalog.Get(ItemIds.Branch).MaxStack * (small.Columns / ItemCatalog.Get(ItemIds.Branch).Width)), Is.True);
            state.Inventory.ReplaceWith(small);
            Assert.That(store.TryProduce(state, ItemIds.Bread, 2), Is.False);
            Assert.That(store.Count(ItemIds.Branch), Is.EqualTo(2));
            Assert.That(store.Count(ItemIds.Potato), Is.EqualTo(1));
            state.Inventory.ReplaceWith(new GridInventory(VillageState.InventoryColumns, 1));
            Assert.That(store.TryProduce(state, ItemIds.Bread, 2), Is.True);
            Assert.That(state.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
            Assert.That(store.Count(ItemIds.Branch), Is.EqualTo(1));
            Assert.That(store.Count(ItemIds.Potato), Is.Zero);
            Assert.That(store.TryProduce(state, ItemIds.Bread, 2), Is.False);
            Assert.That(store.Count(ItemIds.Branch), Is.EqualTo(1));
        }

        [Test]
        public void RegisteredSurplusIsSoldFromActualInventoryAndPaidIntoTheSellersBag()
        {
            var seller = new VillageState(PrototypeTestContent.Rules());
            var buyer = new VillageState(seller.Rules);
            Assert.That(seller.Inventory.TryAdd(ItemIds.Bread, 8), Is.True);
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, 10000), Is.True);
            seller.ListSurplus(ItemIds.Bread, 3);
            var listing = seller.ListingFor(ItemIds.Bread);
            Assert.That(listing.Quantity, Is.EqualTo(5));
            Assert.That(seller.Inventory.AvailableCount(ItemIds.Bread), Is.EqualTo(3));
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id, 2, placeOnCursor: true), Is.True);
            Assert.That(buyer.CursorItem.Quantity, Is.EqualTo(2));
            Assert.That(seller.ListingFor(ItemIds.Bread).Quantity, Is.EqualTo(3));
            int cost = 2 * ItemCatalog.Get(ItemIds.Bread).Price;
            Assert.That(seller.Gold, Is.EqualTo(cost));
            Assert.That(buyer.Gold, Is.EqualTo(10000 - cost));
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id, 4), Is.False);
            Assert.That(seller.TrySellPersonalShopItem(buyer, listing.Id, 1, placeOnCursor: true), Is.False);
            Assert.That(seller.ListingFor(ItemIds.Bread).Quantity, Is.EqualTo(3));
        }

        [Test]
        public void DirectNpcPurchaseUsesActualGoldAndMovesTheGoodsInsteadOfCreatingMoney()
        {
            var seller = new VillageState(PrototypeTestContent.Rules());
            var buyer = new VillageState(seller.Rules);
            Assert.That(seller.Inventory.TryAdd(ItemIds.Potato, 6), Is.True);
            int id = seller.Inventory.Entries[0].Id;
            Assert.That(seller.TrySellToCharacter(buyer, id, 1), Is.False);
            int price = ItemCatalog.Get(ItemIds.Potato).Price;
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, price * 2), Is.True);
            Assert.That(seller.MaximumDirectSale(buyer, id, 6), Is.EqualTo(2));
            Assert.That(seller.TrySellToCharacter(buyer, id, 2), Is.True);
            Assert.That(seller.Inventory.Count(ItemIds.Potato), Is.EqualTo(4));
            Assert.That(buyer.Inventory.Count(ItemIds.Potato), Is.EqualTo(2));
            Assert.That(buyer.Gold, Is.Zero);
            Assert.That(seller.Gold, Is.EqualTo(price * 2));
        }

        [Test]
        public void SuppliesConsumeByCalendarAndCannotAcceptStorageOnlyRules()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var store = new FacilityStock(new[]
            {
                new FacilitySupplyRule(ItemIds.Branch, 20, 60, 2),
                new FacilitySupplyRule(ItemIds.Potato, 20, 0, 0)
            });
            Assert.That(store.Capacity(ItemIds.Potato), Is.Zero);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Branch, 10), Is.True);
            var stack = sender.Inventory.Entries[0].Copy();
            Assert.That(store.Deposit(sender, stack, 480), Is.EqualTo(10));
            store.AdvanceTime(599);
            Assert.That(store.Count(ItemIds.Branch), Is.EqualTo(8));
            var restored = new FacilityStock(new[] { new FacilitySupplyRule(ItemIds.Branch, 20, 60, 2) });
            restored.Restore(store.Capture(), store.ConsumedThrough);
            restored.AdvanceTime(720);
            Assert.That(restored.Count(ItemIds.Branch), Is.EqualTo(2));
            restored.AdvanceTime(900);
            Assert.That(restored.Count(ItemIds.Branch), Is.Zero);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(restored.Deposit(sender, sender.Inventory.Entries[0].Copy(), 900), Is.EqualTo(5));
            restored.AdvanceTime(959);
            Assert.That(restored.Count(ItemIds.Branch), Is.EqualTo(5));
            restored.Clear(960);
            Assert.That(restored.Count(ItemIds.Branch), Is.Zero);
        }
    }
}
