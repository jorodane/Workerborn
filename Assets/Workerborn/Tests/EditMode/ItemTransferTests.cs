using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class ItemTransferTests
    {
        private static FacilityStock Store(string id, int capacity) =>
            new FacilityStock(new[] { new KeyValuePair<string, int>(id, capacity) });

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
            Assert.That(store.Deposit(sender, sender.CursorItem.Copy()), Is.EqualTo(4));
            Assert.That(sender.CursorItem.Quantity, Is.EqualTo(3));
            Assert.That(sender.Inventory.Count(ItemIds.Potato), Is.EqualTo(3));
            Assert.That(store.Count(ItemIds.Potato), Is.EqualTo(4));
            Assert.That(store.Remaining(ItemIds.Potato), Is.Zero);

            Assert.That(store.Deposit(sender, sender.CursorItem.Copy()), Is.Zero);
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
                new KeyValuePair<string, int>(ItemIds.Branch, 5),
                new KeyValuePair<string, int>(ItemIds.Potato, 8)
            });
            Assert.That(sender.Inventory.TryAdd(ItemIds.Branch, 9), Is.True);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Potato, 3), Is.True);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Bread, 2), Is.True);
            Assert.That(store.Deposit(sender, sender.Inventory.Entries[0].Copy()), Is.EqualTo(5));
            Assert.That(store.Deposit(sender, sender.Inventory.Entries[1].Copy()), Is.EqualTo(3));
            Assert.That(store.Deposit(sender, sender.Inventory.Entries[1].Copy()), Is.Zero);
            Assert.That(sender.Inventory.Count(ItemIds.Bread), Is.EqualTo(2));
            Assert.That(store.TryConsume(ItemIds.Branch, 6), Is.False);
            Assert.That(store.TryConsume(ItemIds.Branch, 2), Is.True);

            Assert.That(store.Withdraw(cook, ItemIds.Potato, 8), Is.EqualTo(3));
            Assert.That(cook.Inventory.Count(ItemIds.Potato), Is.EqualTo(3));
            Assert.That(store.Remaining(ItemIds.Branch), Is.EqualTo(2));
            Assert.That(store.Remaining(ItemIds.Potato), Is.EqualTo(8));
        }

        [Test]
        public void ItemConditionAndStockSurviveASaveAndChangedCapacity()
        {
            var sender = new VillageState(PrototypeTestContent.Rules());
            var receiver = new VillageState(sender.Rules);
            Assert.That(sender.Inventory.TryAdd(ItemIds.Hoe, 1, new EquipmentCondition(31, 43)), Is.True);
            var stack = sender.Inventory.Entries[0].Copy();
            var condition = stack.Condition;
            var store = Store(ItemIds.Hoe, 2);
            Assert.That(store.Deposit(sender, stack), Is.EqualTo(1));
            var saved = new VillageSave { facilityStocks = new[] { new FacilityStockSave { id = "plot/a/stock/1", items = store.Capture() } } };

            // A later layout can reduce the limit; this must not delete previously stored items.
            var relocated = Store(ItemIds.Hoe, 0);
            relocated.Restore(saved.facilityStocks[0].items);
            Assert.That(relocated.Count(ItemIds.Hoe), Is.EqualTo(1));
            Assert.That(relocated.Remaining(ItemIds.Hoe), Is.Zero);
            Assert.That(relocated.Withdraw(receiver, ItemIds.Hoe, 1), Is.EqualTo(1));
            Assert.That(receiver.Inventory.Entries[0].Condition, Is.EqualTo(condition));
        }
    }
}
