using System;
using System.Collections.Generic;

namespace Workerborn
{
    public sealed partial class VillageState
    {
        private bool heldWorkBudget, committedWorkBudget;
        internal bool HasHeldWorkBudget => heldWorkBudget;
        internal bool HasCommittedWorkBudget => committedWorkBudget;
        internal void CommitHeldWorkBudget() => committedWorkBudget = heldWorkBudget;

        internal string EquippedWorkTool => equipment.TryGetValue(EquipmentSlot.MainHand, out string tool) ? tool : null;

        internal HarvestWorkBudget NewHarvestBudget() =>
            new HarvestWorkBudget(Stamina, EquippedWorkTool, EquippedCondition(EquipmentSlot.MainHand).durability);

        internal bool CanAffordHarvest(HarvestWorkCost cost) =>
            double.IsFinite(cost.Stamina) && cost.Stamina >= 0d && Stamina + .000001d >= cost.Stamina &&
            cost.Wear >= 0 && (cost.Wear == 0 || cost.Tool != null && cost.Tool == EquippedWorkTool &&
                EquippedCondition(EquipmentSlot.MainHand).durability >= cost.Wear);

        internal bool TryHoldWorkBudget(HarvestWorkCost cost, bool committed = true)
        {
            if (heldWorkBudget || !CanAffordHarvest(cost))
                return false;
            heldWorkBudget = true;
            committedWorkBudget = committed;
            return true;
        }

        // Wear changes the condition, not the equipped item. Preserve dyes
        // and dirt and do not dispatch the equipment-swap cancellation event.
        internal bool SpendWorkTool(string tool, int wear)
        {
            if (wear == 0)
                return true;
            if (wear < 0 || tool == null || !wornEquipment.Items.TryGetValue(EquipmentSlot.MainHand, out var item) ||
                item.ItemId != tool || item.Condition.durability < wear)
                return false;
            var condition = item.Condition;
            condition.durability -= wear;
            wornEquipment.Items[EquipmentSlot.MainHand] = (item.ItemId, condition);
            Version++;
            return true;
        }

        internal void FinishWorkBudget(HarvestWorkCost cost)
        {
            if (!heldWorkBudget)
                return;
            // Both are covered by the reservation; no progress drain or
            // exhaustion failure is evaluated during the committed burst.
            SpendWorkStamina(cost.Stamina);
            SpendWorkTool(cost.Tool, cost.Wear);
            heldWorkBudget = committedWorkBudget = false;
            RefreshUsableStaminaLimit();
            Version++;
        }

        internal (int Experience, int Waiting) SettleLuckyHarvest(HarvestWorkCost cost,
            IReadOnlyDictionary<string, int> yields, int actions, long now)
        {
            if (!heldWorkBudget || actions <= 0 || yields.Count == 0)
                return default;
            FinishWorkBudget(cost);
            var inventory = Inventory.Copy();
            int waiting = 0, total = 0;
            foreach (var yield in yields)
            {
                int acquired = inventory.TryAddUpTo(yield.Key, yield.Value);
                int remaining = yield.Value - acquired;
                total = (int)Math.Min(int.MaxValue, (long)total + yield.Value);
                if (remaining > 0)
                {
                    QueueHarvestAcquisition(new HarvestAcquisitionSave
                    {
                        itemId = yield.Key, quantity = remaining, readyAtUtc = Math.Max(1, now), guaranteed = true
                    });
                    waiting = (int)Math.Min(int.MaxValue, (long)waiting + remaining);
                }
                if (yield.Key == ItemIds.Timber)
                    LifetimeTimber = (int)Math.Min(int.MaxValue, (long)LifetimeTimber + yield.Value);
            }
            Inventory.ReplaceWith(inventory);
            LifetimeHarvests = (int)Math.Min(int.MaxValue, (long)LifetimeHarvests + actions);
            int experience = 0;
            int baseExperience = (int)Math.Min(int.MaxValue, (long)Rules.HarvestExperience + Knowledge / 5);
            for (int i = 0; i < actions; i++)
                experience = (int)Math.Min(int.MaxValue, (long)experience + AddExperience(baseExperience));
            Result(true, $"럭키 보너스! {actions:N0}회 연속 채집 · {total:N0}개" +
                (waiting > 0 ? $" (가방 공간 대기 {waiting:N0}개)" : ""));
            return (experience, waiting);
        }
    }
}
