using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        // A menu belongs to a particular inventory entry or worn instance.
        // Revalidate after trades, equipment changes, and network checkpoints.
        private readonly struct DyeSelection
        {
            internal readonly int Entry;
            internal readonly EquipmentSlot Slot;
            internal readonly string Item;
            internal readonly EquipmentCondition Condition;

            internal DyeSelection(int entry, EquipmentSlot slot, string item, EquipmentCondition condition)
            {
                Entry = entry; Slot = slot; Item = item; Condition = condition;
            }

            internal bool IsCurrent(VillageState state) => Slot != EquipmentSlot.None
                ? state.Equipment.TryGetValue(Slot, out string item) && item == Item && state.EquippedCondition(Slot).Equals(Condition)
                : state.Inventory.Find(Entry) is InventoryEntry entry && entry.ItemId == Item &&
                    entry.Quantity == 1 && !entry.IsListed && entry.Condition.Equals(Condition);
        }

        private bool CanDye(DyeSelection target) => !IsHoldingItem && !HasQuantityPrompt && !WorldActionsLocked &&
            !game.IsWorldTransitioning && !game.AwaitingWorldCommand && !game.State.AwaitingIncarnation &&
            target.IsCurrent(game.State) && ItemCatalog.Get(target.Item).DyeRegions.Count > 0;

        private void ShowItemMenu(string name, IReadOnlyList<WorldContextAction> actions, Vector2 screen, Func<bool> valid)
        {
            HideItemTooltip();
            if (OpenWindow("worldcontext") is WorldContextView view && view.Show(name, actions, valid))
                PlaceContextMenu(view, screen);
        }

        internal void OpenEquipmentContext(EquipmentSlot slot, Vector2 screen)
        {
            if (IsHoldingItem)
            {
                CancelItemDrag();
                return;
            }
            if (HasQuantityPrompt || WorldActionsLocked && !IsShopOpen ||
                !game.State.Equipment.TryGetValue(slot, out string id))
                return;
            var target = new DyeSelection(0, slot, id, game.State.EquippedCondition(slot));
            var actions = new List<WorldContextAction>
            {
                new WorldContextAction("장비 해제", () => UnequipItem(slot))
            };
            AddDyeAction(actions, target, screen);
            ShowItemMenu(ItemCatalog.Get(id).Name, actions, screen, () => target.IsCurrent(game.State));
        }

        private void AddDyeAction(List<WorldContextAction> actions, DyeSelection target, Vector2 screen)
        {
            if (CanDye(target))
                actions.Add(new WorldContextAction("염색", () => OpenDyeRegions(target, screen)));
        }

        private void OpenDyeRegions(DyeSelection target, Vector2 screen)
        {
            if (!CanDye(target))
                return;
            var actions = new List<WorldContextAction>();
            foreach (var region in ItemCatalog.Get(target.Item).DyeRegions)
            {
                Color? swatch = null;
                if (target.Condition.DyeFor(region.id) is ItemDyeChoice selected &&
                    ItemDyeCatalog.TryResolve(region.material, selected.method, selected.color, out _, out var color))
                    swatch = PigmentColor(color);
                actions.Add(new WorldContextAction($"{region.label} ({ItemDyeCatalog.MaterialName(region.material)})",
                    () => OpenDyeMethods(target, region, screen), swatch));
            }
            actions.Add(new WorldContextAction("닫기", null));
            ShowItemMenu("염색 · " + ItemCatalog.Get(target.Item).Name, actions, screen, () => CanDye(target));
        }

        private void OpenDyeMethods(DyeSelection target, DyeRegion region, Vector2 screen)
        {
            if (!CanDye(target))
                return;
            var actions = new List<WorldContextAction>();
            foreach (var method in ItemDyeCatalog.Methods(region.material))
                actions.Add(new WorldContextAction(method.Label, () => OpenDyeColors(target, region, method, screen)));
            if (target.Condition.DyeFor(region.id).HasValue)
                actions.Add(new WorldContextAction("기본색 복구", () => ApplyDye(target, region, null, null, screen)));
            actions.Add(new WorldContextAction("돌아가기", () => OpenDyeRegions(target, screen)));
            ShowItemMenu(region.label + " · " + ItemDyeCatalog.MaterialName(region.material), actions, screen, () => CanDye(target));
        }

        private void OpenDyeColors(DyeSelection target, DyeRegion region, DyeMethod method, Vector2 screen)
        {
            if (!CanDye(target))
                return;
            var actions = new List<WorldContextAction>();
            foreach (var color in method.Colors)
            {
                bool current = target.Condition.DyeFor(region.id) is ItemDyeChoice selected &&
                    selected.method == method.Id && selected.color == color.Id;
                actions.Add(new WorldContextAction(current ? color.Label + " (현재)" : color.Label,
                    () => ApplyDye(target, region, method, color, screen), PigmentColor(color)));
            }
            actions.Add(new WorldContextAction("돌아가기", () => OpenDyeMethods(target, region, screen)));
            ShowItemMenu(method.Label, actions, screen, () => CanDye(target));
        }

        private void ApplyDye(DyeSelection target, DyeRegion region, DyeMethod method, DyeColor color, Vector2 screen)
        {
            if (!CanDye(target))
                return;
            bool changed = game.Perform(() => target.Slot != EquipmentSlot.None
                ? game.State.TryDyeEquipment(target.Slot, region.id, method?.Id, color?.Id)
                : game.State.TryDyeItem(target.Entry, region.id, method?.Id, color?.Id));
            if (changed)
                ShowToast(color == null ? region.label + " 기본색 복구" : region.label + " · " + color.Label);
            var condition = target.Slot != EquipmentSlot.None ? game.State.EquippedCondition(target.Slot) :
                game.State.Inventory.Find(target.Entry)?.Condition ?? default;
            OpenDyeRegions(new DyeSelection(target.Entry, target.Slot, target.Item, condition), screen);
        }

        private static Color PigmentColor(DyeColor color) =>
            new Color32((byte)(color.RGB >> 16), (byte)(color.RGB >> 8), (byte)color.RGB, 255);
    }
}
