using System;
using System.Linq;

namespace Workerborn
{
    public enum CookingAction
    {
        PourWater, RefillWater, Add, Pour, Season, Undo, Begin, Gesture,
        Portion, PortionAll, FillWater, Pack, Mount, Discard, TakeLadle, Melt, Draw, TakeJug, CookLonger, TakeBowl, Drink
    }

    [Serializable]
    public sealed class KitchenCommand
    {
        public FirePoint point;
        public int revision, entry, amount;
        public CookingAction action;
        public CookingPoint[] path;
        public bool measured;
        public VesselContents expected;
    }

    public sealed partial class VillageState
    {
        private readonly System.Collections.Generic.HashSet<string> learnedRecipes = new(StringComparer.Ordinal);
        internal bool KnowsRecipe(DishRecipe dish) => dish != null && (dish.knownByDefault || learnedRecipes.Contains(dish.id));
        internal bool LearnRecipe(string id) => Rules.Kitchen?.Dish(id) is { } dish &&
            dish != Rules.Kitchen.mixedDish && learnedRecipes.Add(id);

        internal int KitchenIndex(FirePoint point) => Array.FindIndex(fires, f =>
            string.IsNullOrEmpty(f.facility) && f.point.Within(point, .01f));

        internal KitchenState KitchenAt(FirePoint point)
        {
            int index = KitchenIndex(point);
            return index >= 0 && (fires[index].cooking || fires[index].kitchen?.revision > 0) ? fires[index].kitchen : null;
        }

        internal bool CanMountPot => Inventory.Entries.Any(e =>
            !e.IsListed && e.Spec.Cookware);

        // Commit the inventory and hearth together. A second cook cannot replay
        // an input, serve a batch twice or finish a different cook's gesture.
        internal bool TryCook(KitchenCommand cmd, FirePoint actor)
        {
            var rules = Rules.Kitchen;
            int index = cmd == null ? -1 : KitchenIndex(cmd.point);
            if (index < 0 || rules == null || AwaitingIncarnation || NeedsRest ||
                !actor.Valid || !actor.Within(fires[index].point, 2.5f))
                return Result(false, "모닥불 가까이에서 조리하자.");
            var pot = KitchenAt(cmd.point)?.Copy() ?? new KitchenState();
            if (cmd.revision != pot.revision || pot.revision == int.MaxValue)
                return Result(false, "솥의 내용물이 바뀌었다. 다시 확인하자.");

            if (cmd.action == CookingAction.Drink)
                return TryDrink(cmd.entry, cmd.expected, cmd.amount);

            var bag = Inventory.Copy();
            string error = Cook(rules, cmd, pot, bag, IsLit(fires[index]));
            if (error != null) return Result(false, error);
            if (!pot.Valid(rules)) return Result(false, "솥의 용량이나 재료를 확인하자.");
            if (cmd.action == CookingAction.Gesture && pot.Ready) LearnRecipe(pot.output.id);
            pot.revision++;
            fires = (HeatSource[])fires.Clone();
            fires[index].cooking = pot.Mounted || pot.supplied;
            fires[index].kitchen = pot;
            if (bag.Version != Inventory.Version) Inventory.ReplaceWith(bag);
            return Result(true, null, false);
        }

        private static string Cook(KitchenRules rules, KitchenCommand cmd, KitchenState pot, GridInventory bag, bool lit)
        {
            const string noSpace = "빈 그릇이나 가방 공간이 부족하다.";
            const string cold = "불이 꺼졌다. 연료를 더 넣자.";
            const string missing = "재료와 양을 다시 확인하자.";
            var item = bag.Find(cmd.entry);
            if (item?.IsListed == true || cmd.measured && cmd.entry != 0 &&
                (item == null || !item.Condition.contents.Equals(cmd.expected))) return missing;
            int amount = cmd.amount;
            if (cmd.action == CookingAction.Mount)
            {
                if (pot.Mounted || item == null || !item.Spec.Cookware || !bag.TryRemoveAt(item.Id, 1))
                    return "걸 수 있는 솥을 준비하자.";
                pot.vessel = item.ItemId;
                if (!item.Condition.contents.Empty)
                {
                    if (rules.Dish(item.Condition.contents.id) is { pourable: false }) pot.output = item.Condition.contents;
                    else pot.inputs = item.Condition.contents.Portions().ToArray();
                }
                return null;
            }
            if (cmd.action == CookingAction.TakeLadle && pot.supplied && !pot.ladleTaken)
            {
                if (!bag.TryAdd(rules.ladle, 1)) return "가방에 국자를 놓을 자리가 없다.";
                pot.ladleTaken = true;
                return null;
            }
            if (cmd.action == CookingAction.TakeBowl && pot.supplied && pot.bowls > 0)
            {
                if (!bag.TryAdd(rules.bowl, 1)) return noSpace;
                pot.bowls--;
                return null;
            }
            if (cmd.action == CookingAction.TakeJug && pot.supplied && !pot.jugTaken)
            {
                var water = pot.waterMl == 0 ? default : new VesselContents { id = VesselContents.Water, ml = pot.waterMl };
                if (!bag.TryAdd(ItemIds.WaterJug, 1, new EquipmentCondition { contents = water })) return noSpace;
                pot.waterMl = 0;
                pot.jugTaken = true;
                return null;
            }
            if (cmd.action == CookingAction.FillWater && pot.supplied)
            {
                if (amount < 1 || amount > pot.waterMl) return missing;
                if (!Fill(new VesselContents { id = VesselContents.Water, ml = amount }, cmd.entry)) return noSpace;
                pot.waterMl -= amount;
                return null;
            }
            if (!pot.Mounted) return "먼저 솥을 걸어야 한다.";
            if (cmd.action == CookingAction.Draw && pot.Drawable(rules))
            {
                // Only the liquid leaves the pot. Whole ingredients stay intact.
                var mixture = VesselContents.Mix(pot.inputs.Where(i => rules.CanPour(i.id)));
                if (amount < 1 || amount > mixture.ml) return missing;
                int seasoning = (int)((long)pot.addedSaltMg * amount / pot.Volume);
                var portion = mixture.Take(amount);
                portion.Season(seasoning);
                if (!Fill(portion, cmd.entry)) return noSpace;
                var solids = pot.inputs.Where(i => !rules.CanPour(i.id));
                pot.inputs = solids.Concat(mixture.Portions()).ToArray();
                pot.addedSaltMg -= seasoning;
                return null;
            }
            if (cmd.action == CookingAction.Pack)
            {
                if (pot.Volume != 0) return "솥을 비운 뒤에 챙기자.";
                if (!bag.TryAdd(pot.vessel, 1)) return "가방에 솥을 놓을 자리가 없다.";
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
            if (cmd.action == CookingAction.Pour && !pot.Cooking)
            {
                if (item == null || item.Spec.CapacityMl <= 0) return missing;
                var condition = item.Condition;
                var incoming = pot.output;
                if (amount > pot.Capacity - pot.Volume ||
                    !VesselTransfer.Move(ref condition.contents, ref incoming, pot.Capacity, amount)) return missing;
                // Topping up the same finished dish keeps it ready. Adding
                // another material starts a batch with the original dish intact.
                if (pot.Ready && !incoming.Mixed) pot.output = incoming;
                else
                {
                    pot.output = default;
                    pot.inputs = pot.inputs.Concat(incoming.Portions()).ToArray();
                }
                bag.SetCondition(item, condition);
                return null;
            }
            if (pot.Ready)
            {
                if (cmd.action == CookingAction.CookLonger)
                {
                    var dish = rules.Dish(pot.output.id);
                    if (!lit) return cold;
                    if (dish.category == CookingCategory.Cold || !CookingGesture.Completed(dish.steps.Last().motion, cmd.path))
                        return missing;
                    dish.CookLonger(ref pot.output);
                    return null;
                }
                if (cmd.action != CookingAction.Portion && cmd.action != CookingAction.PortionAll)
                    return "완성된 요리를 먼저 담자.";
                if (cmd.action == CookingAction.Portion)
                {
                    if (amount < 1 || amount > pot.output.ml) return missing;
                    return Fill(pot.output.Take(amount), cmd.entry) ? null : noSpace;
                }
                // An explicit count fills that many whole bowls and leaves the rest in the pot.
                if (amount < 0 || amount > pot.output.ml / rules.servingMl) return missing;
                for (int i = 0; pot.Ready && (amount == 0 || i < amount); i++)
                    if (!Fill(pot.output.Take(Math.Min(rules.servingMl, pot.output.ml)), 0)) return noSpace;
                return null;
            }
            if (pot.Cooking)
            {
                var recipe = rules.Dish(pot.recipe);
                if (!lit) return cold;
                if (cmd.action != CookingAction.Gesture || !CookingGesture.Completed(recipe.steps[pot.step].motion, cmd.path))
                    return "표시된 방향을 따라 다시 움직여 보자.";
                if (++pot.step == recipe.steps.Length)
                {
                    pot.output = recipe.Finish(pot);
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
                case CookingAction.Season:
                    if (amount != 1 || !pot.CanSeason ||
                        item?.ItemId != ItemIds.Salt || !bag.TryRemoveAt(item.Id, amount)) return missing;
                    pot.addedSaltMg += amount * 1000;
                    return null;
                case CookingAction.Undo:
                    if (pot.inputs.Length == 0) return missing;
                    var last = pot.inputs[pot.inputs.Length - 1];
                    if (last.id == VesselContents.Water && last.saltMg == 0 && pot.supplied && !pot.jugTaken && pot.waterMl + last.ml <= rules.waterCapacityMl)
                        pot.waterMl += last.ml;
                    else if (rules.CanPour(last.id))
                    {
                        if (!Fill(last, 0)) return noSpace;
                    }
                    else if (!bag.TryAdd(last.id, last.ml / ItemCatalog.Get(last.id).IngredientMl)) return noSpace;
                    pot.inputs = pot.inputs.Take(pot.inputs.Length - 1).ToArray();
                    if (pot.Volume == 0) pot.addedSaltMg = 0;
                    return null;
                case CookingAction.Melt:
                    if (!lit) return cold;
                    if (pot.Count(VesselContents.Snow) == 0) return missing;
                    pot.inputs = pot.inputs.Select(input =>
                    {
                        if (input.id == VesselContents.Snow) input.id = VesselContents.Water;
                        return input;
                    }).ToArray();
                    return null;
                case CookingAction.Begin:
                    if (pot.Count(VesselContents.Snow) > 0) return "먼저 눈을 녹여야 한다.";
                    if (!lit) return cold;
                    var dish = rules.Match(pot);
                    if (dish == null) return "재료의 비율과 최소량을 확인하자.";
                    pot.recipe = dish.id;
                    return null;
                default: return missing;
            }

            string Add(VesselContents input)
            {
                if (input.ml > pot.Capacity - pot.Volume) return "솥에 더 들어갈 자리가 없다.";
                pot.inputs = pot.inputs.Append(input).ToArray();
                return null;
            }

            bool Fill(VesselContents portion, int entryId)
            {
                var vessel = entryId != 0 ? bag.Find(entryId) : bag.Entries.FirstOrDefault(e =>
                    !e.IsListed && e.ItemId == rules.bowl && e.Condition.contents.Empty);
                if (vessel != null)
                {
                    var fill = vessel.Condition.contents;
                    if (vessel.IsListed || !VesselTransfer.Move(ref portion, ref fill, vessel.Spec.CapacityMl, portion.ml))
                        return false;
                    bag.SetCondition(vessel, new EquipmentCondition { contents = fill });
                }
                else
                {
                    if (entryId != 0 || pot.bowls < 1 || ItemCatalog.Get(rules.bowl).CapacityMl < portion.ml ||
                        !bag.TryAdd(rules.bowl, 1, new EquipmentCondition { contents = portion })) return false;
                    pot.bowls--;
                }
                return true;
            }
        }

        internal int SupperBowls => Inventory.Entries.Count(IsSupper);
        private bool IsSupper(InventoryEntry e) => !e.IsListed && Rules.Kitchen != null &&
            e.ItemId == Rules.Kitchen.bowl && e.Condition.contents.id == Rules.Story?.supperDish && e.Condition.contents.ml >= Rules.Kitchen.servingMl;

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

        internal bool NeedsSupperIngredients => GatheringSupperIngredients && SupperIngredients < Rules.Story.supperQuantity;

        internal bool GatheringSupperIngredients
        {
            get
            {
                if (CanServeSupper || Supper == CampSupper.Fed) return false;
                int hearth = HearthIndex;
                var pot = hearth >= 0 ? fires[hearth].kitchen : null;
                return pot?.Ready != true && pot?.Cooking != true;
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
