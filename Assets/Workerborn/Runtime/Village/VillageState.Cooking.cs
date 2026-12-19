using System;
using System.Linq;

namespace Workerborn
{
    public enum CookingAction
    {
        PourWater, RefillWater, Add, Pour, Season, Undo, Begin, Gesture,
        Portion, PortionAll, FillWater, Pack, Mount, Discard
    }

    [Serializable]
    public sealed class KitchenCommand
    {
        public FirePoint point;
        public int revision, entry, amount;
        public CookingAction action;
        public CookingPoint[] path;
    }

    public sealed partial class VillageState
    {
        internal int KitchenIndex(FirePoint point) => Array.FindIndex(fires, f =>
            string.IsNullOrEmpty(f.facility) && f.point.Within(point, .01f));

        internal KitchenState KitchenAt(FirePoint point)
        {
            int index = KitchenIndex(point);
            return index >= 0 && (fires[index].cooking || fires[index].kitchen?.revision > 0) ? fires[index].kitchen : null;
        }

        internal bool CanMountPot => Inventory.Entries.Any(e =>
            !e.IsListed && e.Spec.Cookware && e.Condition.contents.Empty);

        // Commit the inventory and hearth together. A second cook cannot replay
        // an input, serve a batch twice or finish a different cook's gesture.
        internal bool TryCook(KitchenCommand cmd, FirePoint actor)
        {
            var rules = Rules.Kitchen;
            int index = cmd == null ? -1 : KitchenIndex(cmd.point);
            if (index < 0 || rules == null || AwaitingIncarnation || NeedsRest ||
                !actor.Valid || !actor.Within(fires[index].point, 2.5f))
                return Result(false, "모닥불 가까이에서 조리해 주세요.");
            var pot = KitchenAt(cmd.point)?.Copy() ?? new KitchenState();
            if (cmd.revision != pot.revision || pot.revision == int.MaxValue)
                return Result(false, "솥의 내용물이 바뀌었어요. 다시 확인해 주세요.");

            var bag = Inventory.Copy();
            string error = Cook(rules, cmd, pot, bag, IsLit(fires[index]));
            if (error != null) return Result(false, error);
            if (!pot.Valid(rules)) return Result(false, "솥의 용량이나 재료를 확인해 주세요.");
            pot.revision++;
            fires = (HeatSource[])fires.Clone();
            fires[index].cooking = pot.Mounted || pot.supplied;
            fires[index].kitchen = pot;
            if (bag.Version != Inventory.Version) Inventory.ReplaceWith(bag);
            return Result(true, null, false);
        }

        private static string Cook(KitchenRules rules, KitchenCommand cmd, KitchenState pot, GridInventory bag, bool lit)
        {
            const string noSpace = "빈 그릇이나 가방 공간이 부족해요.";
            const string cold = "불이 꺼졌어요. 연료를 더 넣어 주세요.";
            const string missing = "재료와 양을 다시 확인해 주세요.";
            var item = bag.Find(cmd.entry);
            if (item?.IsListed == true) return missing;
            int amount = cmd.amount;
            if (cmd.action == CookingAction.Mount)
            {
                if (pot.Mounted || item == null || !item.Spec.Cookware || !item.Condition.contents.Empty ||
                    !bag.TryRemoveAt(item.Id, 1)) return "빈 솥을 준비해 주세요.";
                pot.vessel = item.ItemId;
                return null;
            }
            if (cmd.action == CookingAction.RefillWater && pot.supplied)
            {
                pot.waterMl = rules.waterCapacityMl;
                return null;
            }
            if (cmd.action == CookingAction.FillWater && pot.supplied)
            {
                if (amount < 1 || amount > pot.waterMl) return missing;
                if (!Fill(new VesselContents { id = VesselContents.Water, ml = amount }, cmd.entry)) return noSpace;
                pot.waterMl -= amount;
                return null;
            }
            if (!pot.Mounted) return "먼저 솥을 걸어 주세요.";
            if (cmd.action == CookingAction.Pack)
            {
                if (pot.Volume != 0) return "솥을 비운 뒤에 챙겨 주세요.";
                if (!bag.TryAdd(pot.vessel, 1)) return "가방에 솥을 놓을 자리가 없어요.";
                pot.vessel = null;
                return null;
            }
            if (cmd.action == CookingAction.Discard && pot.Volume > 0)
            {
                pot.inputs = Array.Empty<VesselContents>();
                pot.output = default;
                pot.step = pot.addedSaltMg = 0;
                pot.recipe = null;
                return null;
            }
            if (pot.Ready)
            {
                if (cmd.action != CookingAction.Portion && cmd.action != CookingAction.PortionAll)
                    return "완성된 요리를 먼저 담아 주세요.";
                if (cmd.action == CookingAction.Portion)
                {
                    if (amount < 1 || amount > pot.output.ml) return missing;
                    return Fill(pot.output.Take(amount), cmd.entry) ? null : noSpace;
                }
                while (pot.Ready)
                    if (!Fill(pot.output.Take(Math.Min(rules.servingMl, pot.output.ml)), 0)) return noSpace;
                return null;
            }
            if (pot.Cooking)
            {
                var recipe = rules.Dish(pot.recipe);
                if (!lit) return cold;
                if (cmd.action != CookingAction.Gesture || !CookingGesture.Completed(recipe.steps[pot.step].motion, cmd.path))
                    return "표시된 방향을 따라 다시 움직여 주세요.";
                if (++pot.step == recipe.steps.Length)
                {
                    pot.output = pot.Mixture(pot.recipe);
                    pot.inputs = Array.Empty<VesselContents>();
                    pot.step = pot.addedSaltMg = 0;
                    pot.recipe = null;
                }
                return null;
            }
            switch (cmd.action)
            {
                case CookingAction.PourWater:
                    if (!pot.supplied || amount <= 0 || amount > pot.waterMl) return missing;
                    pot.waterMl -= amount;
                    return Add(new VesselContents { id = VesselContents.Water, ml = amount });
                case CookingAction.Add:
                    if (item == null || item.Spec.IngredientMl <= 0 || amount <= 0 ||
                        amount > pot.Capacity / item.Spec.IngredientMl || !bag.TryRemoveAt(item.Id, amount)) return missing;
                    return Add(new VesselContents { id = item.ItemId, ml = item.Spec.IngredientMl * amount });
                case CookingAction.Pour:
                    if (item == null || !rules.Liquid(item.Condition.contents.id) || amount <= 0 || amount > item.Condition.contents.ml) return missing;
                    var contents = item.Condition.contents;
                    var part = contents.Take(amount);
                    bag.SetCondition(item, new EquipmentCondition { contents = contents });
                    return Add(part);
                case CookingAction.Season:
                    if (amount != 1 && amount != -1 || pot.Volume == 0 || amount < 0 && pot.addedSaltMg == 0 ||
                        amount > 0 && pot.Salt + 1000 > 20 * pot.Volume) return "간을 더 조절할 수 없어요.";
                    pot.addedSaltMg += amount * 1000;
                    return null;
                case CookingAction.Undo:
                    if (pot.inputs.Length == 0) return missing;
                    var last = pot.inputs[pot.inputs.Length - 1];
                    if (last.id == VesselContents.Water && pot.supplied && pot.waterMl + last.ml <= rules.waterCapacityMl)
                        pot.waterMl += last.ml;
                    else if (last.id == VesselContents.Water || rules.Dish(last.id) != null)
                    {
                        if (!Fill(last, 0)) return noSpace;
                    }
                    else if (!bag.TryAdd(last.id, last.ml / ItemCatalog.Get(last.id).IngredientMl)) return noSpace;
                    pot.inputs = pot.inputs.Take(pot.inputs.Length - 1).ToArray();
                    if (pot.Volume == 0) pot.addedSaltMg = 0;
                    return null;
                case CookingAction.Begin:
                    if (!lit) return cold;
                    var dish = rules.Match(pot);
                    if (dish == null) return "재료의 비율과 최소량을 확인해 주세요.";
                    pot.recipe = dish.id;
                    return null;
                default: return missing;
            }

            string Add(VesselContents input)
            {
                if (input.ml > pot.Capacity - pot.Volume) return "솥에 더 들어갈 자리가 없어요.";
                pot.inputs = pot.inputs.Append(input).ToArray();
                return null;
            }

            bool Fill(VesselContents portion, int entryId)
            {
                var empty = bag.Entries.FirstOrDefault(e => (entryId == 0 || entryId == e.Id) &&
                    !e.IsListed && !e.Spec.Cookware && e.Spec.CapacityMl >= portion.ml && e.Condition.contents.Empty);
                var condition = new EquipmentCondition { contents = portion };
                if (empty != null) bag.SetCondition(empty, condition);
                else
                {
                    if (entryId != 0 || pot.bowls < 1 || ItemCatalog.Get(rules.bowl).CapacityMl < portion.ml ||
                        !bag.TryAdd(rules.bowl, 1, condition)) return false;
                    pot.bowls--;
                }
                return true;
            }
        }

        internal bool TryEmptyWater(int entryId)
        {
            var container = Inventory.Find(entryId);
            if (container == null || container.IsListed || container.Condition.contents.id != VesselContents.Water)
                return Result(false, "비울 물이 없어요.");
            Inventory.SetCondition(container, default);
            return Result(true, "물을 비웠어요.");
        }

        internal int SupperBowls => Inventory.Entries.Count(IsSupper);
        private bool IsSupper(InventoryEntry e) => !e.IsListed && Rules.Kitchen != null &&
            e.Condition.contents.id == Rules.Story?.supperDish && e.Condition.contents.ml >= Rules.Kitchen.servingMl;

        internal int SupperIngredients
        {
            get
            {
                var story = Rules.Story;
                int carried = Inventory.AvailableCount(story.supperIngredient);
                var pot = HearthIndex >= 0 ? fires[HearthIndex].kitchen : null;
                int unit = ItemCatalog.Get(story.supperIngredient).IngredientMl;
                return carried + (unit > 0 ? (pot?.Count(story.supperIngredient) ?? 0) / unit : 0);
            }
        }

        internal bool NeedsSupperIngredients
        {
            get
            {
                if (CanServeSupper || Supper == CampSupper.Fed) return false;
                int hearth = HearthIndex;
                var pot = hearth >= 0 ? fires[hearth].kitchen : null;
                return pot?.Ready != true && pot?.Cooking != true && SupperIngredients < Rules.Story.supperQuantity;
            }
        }

        private void ServeBowls()
        {
            foreach (var bowl in Inventory.Entries.Where(IsSupper).Take(Rules.Story.supperServings))
            {
                var contents = bowl.Condition.contents;
                contents.Take(Rules.Kitchen.servingMl);
                Inventory.SetCondition(bowl, new EquipmentCondition { contents = contents });
            }
        }
    }
}
