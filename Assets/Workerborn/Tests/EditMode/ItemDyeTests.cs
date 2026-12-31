using System;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class ItemDyeTests
    {
        private const string Coat = "test_dye_coat", Trousers = "test_dye_trousers", Belt = "test_dye_belt", Cloak = "test_dye_cloak";

        private static DyeRegion Region(string id, DyeMaterial material) => new DyeRegion { id = id, label = id, material = material };

        [SetUp]
        public void Configure()
        {
            ItemCatalog.Configure(new[]
            {
                new ItemSpec(Coat, "Coat", "", 1, 2, 1, 10, EquipmentSlot.Body,
                    dyeRegions: new[] { Region("fabric", DyeMaterial.Cloth), Region("leather", DyeMaterial.Leather) }),
                new ItemSpec("traveler_belt", "Travel clothes", "", 2, 1, 1, 10, EquipmentSlot.Legs),
                new ItemSpec(Trousers, "Trousers", "", 1, 2, 1, 10, EquipmentSlot.Legs, dyeRegions: new[] { Region("fabric", DyeMaterial.Cloth) }),
                new ItemSpec(Belt, "Belt", "", 2, 1, 1, 10, EquipmentSlot.Waist, dyeRegions: new[] { Region("leather", DyeMaterial.Leather) }),
                new ItemSpec(Cloak, "Cloak", "", 2, 3, 1, 10, EquipmentSlot.Outerwear, dyeRegions: new[] { Region("fabric", DyeMaterial.Cloth) }),
                new ItemSpec(ItemIds.Axe, "Axe", "", 1, 2, 1, 10, EquipmentSlot.MainHand,
                    dyeRegions: new[] { Region("handle", DyeMaterial.Wood), Region("iron", DyeMaterial.Iron) })
            });
        }

        [TearDown]
        public void Reset() => ItemCatalog.ResetDefaults();

        private static InventoryEntry Add(VillageState state, string id, EquipmentCondition condition = default)
        {
            Assert.That(state.Inventory.TryAdd(id, 1, condition), Is.True);
            return state.Inventory.Entries.Last(e => e.ItemId == id);
        }

        [Test]
        public void DyeingIsPerItemPerRegionAndNeverChangesWearOrTheOtherCopy()
        {
            var state = new VillageState();
            int first = Add(state, Coat, new EquipmentCondition(27, 44)).Id;
            int second = Add(state, Coat).Id;
            Assert.That(state.TryDyeItem(first, "fabric", "cloth_dye", "indigo"), Is.True);
            var saved = state.Export();
            Assert.That(state.TryDyeItem(first, "leather", "leather_oil", "honey"), Is.True);
            var dyed = state.Inventory.Find(first).Condition;
            Assert.That(dyed.durability, Is.EqualTo(27));
            Assert.That(dyed.contamination, Is.EqualTo(44));
            Assert.That(dyed.DyeFor("fabric")?.color, Is.EqualTo("indigo"));
            Assert.That(dyed.DyeFor("leather")?.color, Is.EqualTo("honey"));
            Assert.That(state.Inventory.Find(second).Condition.dyes, Is.Null);
            Assert.That(VillageState.Restore(saved).Inventory.Find(first).Condition.DyeFor("leather"), Is.Null);
            Assert.That(state.TryDyeItem(first, "fabric", null, null), Is.True);
            Assert.That(state.Inventory.Find(first).Condition.DyeFor("fabric"), Is.Null);
            Assert.That(state.Inventory.Find(first).Condition.DyeFor("leather")?.color, Is.EqualTo("honey"));
        }

        [Test]
        public void EveryMaterialHasItsOwnTechniquesAndInvalidOrListedEditsAreRejected()
        {
            var state = new VillageState();
            int axe = Add(state, ItemIds.Axe).Id;
            int coat = Add(state, Coat).Id;
            Assert.That(state.TryDyeItem(axe, "handle", "wood_paint", "blue"), Is.True);
            Assert.That(state.TryDyeItem(axe, "iron", "iron_oxide", "blue_steel"), Is.True);
            int version = state.Version;
            Assert.That(state.TryDyeItem(axe, "iron", "wood_paint", "blue"), Is.False);
            Assert.That(state.TryDyeItem(axe, "handle", "cloth_dye", "indigo"), Is.False);
            Assert.That(state.TryDyeItem(axe, "handle", "wood_stain", "ivory"), Is.False);
            Assert.That(state.TryDyeItem(coat, "fake", "cloth_dye", "indigo"), Is.False);
            Assert.That(state.TryDyeItem(axe, "handle", "wood_paint", null), Is.False);
            Assert.That(state.Version, Is.EqualTo(version));
            Assert.That(state.TryListPersonalShopItem(axe), Is.True);
            Assert.That(state.TryDyeItem(axe, "handle", "wood_stain", "walnut"), Is.False);
            Assert.That(state.Inventory.Find(axe).Condition.DyeFor("handle")?.color, Is.EqualTo("blue"));
        }

        [Test]
        public void LegacyStarterGarmentKeepsWearAndLeavesRoomForAnActualBelt()
        {
            var save = new VillageState().Export();
            save.equipment = new[] { new EquipmentEntrySave
            {
                itemId = "traveler_belt", slot = EquipmentSlot.Waist, condition = new EquipmentCondition(63, 4)
            } };
            var state = VillageState.Restore(save);
            Assert.That(state.Equipment[EquipmentSlot.Legs], Is.EqualTo("traveler_belt"));
            Assert.That(state.EquippedCondition(EquipmentSlot.Legs).durability, Is.EqualTo(63));
            Assert.That(state.TryEquip(Add(state, Belt).Id), Is.True);
            var restored = VillageState.Restore(state.Export());
            Assert.That(restored.Equipment[EquipmentSlot.Waist], Is.EqualTo(Belt));
            Assert.That(restored.EquippedCondition(EquipmentSlot.Legs).contamination, Is.EqualTo(4));
            save.equipment[0].slot = EquipmentSlot.Body;
            Assert.Throws<ArgumentException>(() => VillageState.Restore(save));
        }

        [Test]
        public void IndependentLayersRestoreAndDyeingDoesNotDispatchAnEquipmentSwap()
        {
            var state = new VillageState();
            foreach (var id in new[] { Coat, Trousers, Belt, Cloak })
                Assert.That(state.TryEquip(Add(state, id).Id), Is.True);
            int swaps = 0;
            state.EquipmentChanged += () => swaps++;
            Assert.That(state.TryDyeEquipment(EquipmentSlot.Waist, "leather", "leather_dye", "black"), Is.True);
            Assert.That(state.TryDyeEquipment(EquipmentSlot.Outerwear, "fabric", "cloth_bleach", "ivory"), Is.True);
            Assert.That(swaps, Is.Zero);
            var restored = VillageState.Restore(state.Export());
            Assert.That(restored.Equipment.Count, Is.EqualTo(4));
            Assert.That(restored.Equipment[EquipmentSlot.Body], Is.EqualTo(Coat));
            Assert.That(restored.Equipment[EquipmentSlot.Legs], Is.EqualTo(Trousers));
            Assert.That(restored.Equipment[EquipmentSlot.Waist], Is.EqualTo(Belt));
            Assert.That(restored.Equipment[EquipmentSlot.Outerwear], Is.EqualTo(Cloak));
            Assert.That(restored.EquippedCondition(EquipmentSlot.Waist).DyeFor("leather")?.color, Is.EqualTo("black"));
            Assert.That(restored.TryUnequip(EquipmentSlot.Outerwear), Is.True);
            var cloak = restored.Inventory.Entries.Single(e => e.ItemId == Cloak);
            Assert.That(cloak.Condition.DyeFor("fabric")?.color, Is.EqualTo("ivory"));
            Assert.That(restored.Equipment.Count, Is.EqualTo(3));
            Assert.That(restored.TryEquip(cloak.Id), Is.True);
            Assert.That(restored.EquippedCondition(EquipmentSlot.Outerwear).DyeFor("fabric")?.color, Is.EqualTo("ivory"));
        }

        [Test]
        public void GiftsAndPersonalSalesKeepTheActualFinishedInstance()
        {
            var sender = new VillageState();
            var buyer = new VillageState();
            int a = Add(sender, Coat).Id;
            int b = Add(sender, Coat).Id;
            Assert.That(sender.TryDyeItem(a, "fabric", "cloth_dye", "violet"), Is.True);
            Assert.That(sender.TryDyeItem(b, "fabric", "cloth_dye", "leaf"), Is.True);
            var requested = sender.Inventory.Find(a).Copy();
            Assert.That(sender.TryDyeItem(a, "leather", "leather_dye", "tan"), Is.True);
            Assert.That(ItemTransfer.Give(sender, buyer, requested), Is.Zero, "A stale transfer must not take a different finish.");
            Assert.That(ItemTransfer.Give(sender, buyer, sender.Inventory.Find(a).Copy()), Is.EqualTo(1));
            Assert.That(buyer.Inventory.Entries.Single().Condition.DyeFor("fabric")?.color, Is.EqualTo("violet"));
            Assert.That(sender.TryListPersonalShopItem(b), Is.True);
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, 100), Is.True);
            Assert.That(sender.TrySellPersonalShopItem(buyer, b), Is.True);
            Assert.That(buyer.Inventory.Entries.Where(i => i.ItemId == Coat).Select(i => i.Condition.DyeFor("fabric")?.color),
                Is.EquivalentTo(new[] { "violet", "leaf" }));
        }

        [Test]
        public void ReleasedGroundPilesOnlyCombineTheSameFinishedItems()
        {
            var state = new VillageState();
            int first = Add(state, Coat).Id, second = Add(state, Coat).Id;
            Assert.That(state.TryDyeItem(first, "fabric", "cloth_dye", "indigo"), Is.True);
            Assert.That(state.TryDyeItem(second, "fabric", "cloth_dye", "leaf"), Is.True);
            var blue = state.Inventory.Find(first).Condition;
            var green = state.Inventory.Find(second).Condition;
            var piles = new GroundDropPiles();
            Assert.That(piles.Add(new GroundDropSave { id = "blue1", itemId = Coat, condition = blue }), Is.True);
            Assert.That(piles.Add(new GroundDropSave { id = "blue2", itemId = Coat, condition = blue }), Is.True);
            Assert.That(piles.Add(new GroundDropSave { id = "green", itemId = Coat, condition = green }), Is.True);
            piles.ReleaseExpired(1);
            Assert.That(piles.Active.Count(), Is.EqualTo(2));
            Assert.That(piles.Active.Single(p => p.condition.Equals(blue)).quantity, Is.EqualTo(2));
            Assert.That(piles.Active.Single(p => p.condition.Equals(green)).quantity, Is.EqualTo(1));
        }

        [Test]
        public void SaveNormalizationRejectsUnknownChoicesAndCanonicalizesRegionOrder()
        {
            var condition = new EquipmentCondition(21, 9)
            {
                dyes = new[]
                {
                    new ItemDyeChoice("leather", "cloth_dye", "madder"),
                    new ItemDyeChoice("leather", "leather_dye", "black"),
                    new ItemDyeChoice("fabric", "cloth_dye", "indigo"),
                    new ItemDyeChoice("fabric", "cloth_dye", "leaf"),
                    new ItemDyeChoice("removed", "cloth_dye", "indigo")
                }
            };
            var normalized = condition.ForItem(ItemCatalog.Get(Coat));
            Assert.That(normalized.dyes.Select(c => c.region), Is.EqualTo(new[] { "fabric", "leather" }));
            Assert.That(normalized.DyeFor("fabric")?.color, Is.EqualTo("indigo"));
            Assert.That(normalized.DyeFor("leather")?.method, Is.EqualTo("leather_dye"));
            Assert.That(normalized.durability, Is.EqualTo(21));
            Assert.That(normalized.ForItem(ItemCatalog.Get(Coat)), Is.EqualTo(normalized));
            Assert.That(normalized.ForItem(ItemCatalog.Get(Coat)).GetHashCode(), Is.EqualTo(normalized.GetHashCode()));
            Assert.That(default(EquipmentCondition).ForItem(ItemCatalog.Get(Coat)).dyes, Is.Null);
            Assert.That(condition.ForItem(ItemCatalog.Get(ItemIds.Potato)), Is.EqualTo(default(EquipmentCondition)));
        }
    }
}
