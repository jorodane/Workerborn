using System;
using System.Linq;

namespace Workerborn
{
    public enum CookingAction
    {
        // Keep retired commands 5, 9, 15 and 18 unmapped for older network peers.
        PourWater, RefillWater, Add, Pour, Season, Begin = 6, Gesture,
        Portion, FillWater = 10, Pack, Mount, Discard, TakeLadle, Draw = 16, TakeJug, TakeBowl = 19, Drink, SelectRecipe, Heat, Slice, AddSlice, Strain
    }

    [Serializable]
    public sealed class KitchenCommand
    {
        public FirePoint point;
        public int revision, entry, amount;
        public int secondCutEntry;
        public CookingAction action;
        public string recipeId;
        public CookingPoint[] path;
        public int[] percentages;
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

        internal void AdvanceKitchens(float seconds)
        {
            var next = AdvanceKitchens(fires, Rules.Kitchen, WorldMinute, seconds,
                Supper == CampSupper.Cooking ? Rules.Story?.supperDish : null);
            if (ReferenceEquals(next, fires)) return;
            for (int i = 0; i < next.Length; i++)
            {
                if (next[i].kitchen?.revision == fires[i].kitchen?.revision) continue;
                if (next[i].kitchen?.Ready == true) LearnRecipe(next[i].kitchen.output.id);
                Version++;
            }
            fires = next;
        }

        internal static HeatSource[] AdvanceKitchens(HeatSource[] sources, KitchenRules rules, double minute, float seconds, string preferred)
        {
            if (sources == null || rules == null || !float.IsFinite(seconds) || seconds <= 0) return sources;
            var next = sources;
            for (int i = 0; i < sources.Length; i++)
            {
                var fire = sources[i];
                if (!fire.cooking || fire.kitchen is not { Mounted: true } current || current.revision >= int.MaxValue - 1) continue;
                if (current.Temperature <= 20 && (current.Volume == 0 || current.heat == -2 || fire.expiresAt <= minute))
                    continue;
                var pot = current.Copy();
                if (!pot.AdvanceHeat(rules, fire.expiresAt > minute, seconds, pot.supplied ? preferred : null)) continue;
                if (ReferenceEquals(next, sources)) next = (HeatSource[])sources.Clone();
                next[i].kitchen = pot;
            }
            return next;
        }

        // Commit the inventory and hearth together. A second cook cannot replay
        // an input, serve a batch twice or finish a different cook's gesture.
        internal bool TryCook(KitchenCommand cmd, FirePoint actor)
        {
            var rules = Rules.Kitchen;
            int index = cmd == null ? -1 : KitchenIndex(cmd.point);
            bool slicing = cmd?.action == CookingAction.Slice;
            if (index < 0 || rules == null || AwaitingIncarnation || NeedsRest || !actor.Valid ||
                (slicing ? !Camp.kitchen || index != HearthIndex || !actor.Within(CuttingTable, 2.6f) :
                    !actor.Within(fires[index].point, 2.5f)))
                return Result(false, "모닥불 가까이에서 조리하자.");
            var pot = KitchenAt(cmd.point)?.Copy() ?? new KitchenState();
            if (cmd.revision != pot.revision || pot.revision == int.MaxValue)
                return Result(false, "솥의 내용물이 바뀌었다. 다시 확인하자.");

            if (cmd.action == CookingAction.Drink)
                return TryDrink(cmd.entry, cmd.expected, cmd.amount);

            if (cmd.action == CookingAction.Strain && (!Camp.kitchen || index != HearthIndex))
                return Result(false, "도마가 있는 야외 부엌에서 건져 내자.");
            var bag = Inventory.Copy();
            if (cmd.action == CookingAction.SelectRecipe && !string.IsNullOrEmpty(cmd.recipeId) &&
                !KnowsRecipe(rules.Dish(cmd.recipeId))) return Result(false, "아직 모르는 조리법이다.");
            // Both cuts are staged on copies, including the inventory. Never leave
            // the first ingredient cut if the second was sold, moved or prepared.
            if (cmd.secondCutEntry != 0)
            {
                var a = bag.Find(cmd.entry)?.ItemId;
                var b = bag.Find(cmd.secondCutEntry)?.ItemId;
                if (!slicing || RankOf(SkillId.KnifeWork) != SkillProgression.MaxRank ||
                    !(a == ItemIds.Mushroom && b == CampProjects.Meat || a == CampProjects.Meat && b == ItemIds.Mushroom))
                    return Result(false, "버섯과 사슴 고기를 함께 손질할 수 없다.");
            }
            int before = pot.Volume;
            string error = Cook(rules, cmd, pot, bag);
            if (error == null && cmd.secondCutEntry != 0)
                error = Cook(rules, new KitchenCommand { action = CookingAction.Slice,
                    entry = cmd.secondCutEntry, percentages = cmd.percentages }, pot, bag);
            if (error != null) return Result(false, error);
            if (cmd.action is CookingAction.Discard or CookingAction.Portion or CookingAction.Pour)
                pot.separableMl = 0;
            if (pot.Volume == 0) pot.temperature = 20;
            else if (pot.Volume > before && cmd.action is CookingAction.PourWater or CookingAction.Pour or CookingAction.Mount)
                pot.temperature = 20 + (pot.Temperature - 20) * before / pot.Volume;
            if (pot.Count(VesselContents.Snow) == 0) pot.meltedFraction = 0;
            if (cmd.action == CookingAction.AddSlice && Camp.kitchen && !Camp.relocate && !Camp.CookingDone &&
                rules.Dish(Camp.Course)?.ratios.Any(r => r.id == cmd.recipeId) == true)
                pot.preparedCourse = Camp.courses + 1;
            if (cmd.action is CookingAction.PourWater or CookingAction.Pour or CookingAction.Add or CookingAction.AddSlice or CookingAction.Draw or CookingAction.Discard ||
                pot.Volume == 0) pot.simmerSeconds = 0;
            if (!pot.Valid(rules)) return Result(false, "솥의 용량이나 재료를 확인하자.");
            if (slicing) LearnSkill(SkillId.KnifeWork, 1);
            if (cmd.action == CookingAction.Gesture && pot.Ready) LearnRecipe(pot.output.id);
            if (cmd.action == CookingAction.Portion)
                LearnRecipe(fires[index].kitchen.output.id);
            pot.revision++;
            fires = (HeatSource[])fires.Clone();
            fires[index].cooking = pot.Mounted || pot.supplied;
            fires[index].kitchen = pot;
            if (bag.Version != Inventory.Version) Inventory.ReplaceWith(bag);
            return Result(true, null, false);
        }

        private static string Cook(KitchenRules rules, KitchenCommand cmd, KitchenState pot, GridInventory bag)
        {
            const string noSpace = "빈 그릇이나 가방 공간이 부족하다.";
            const string missing = "재료와 양을 다시 확인하자.";
            var item = bag.Find(cmd.entry);
            if (item?.IsListed == true || cmd.measured && cmd.entry != 0 &&
                (item == null || !item.Condition.contents.Equals(cmd.expected))) return missing;
            int amount = cmd.amount;
            if (cmd.action == CookingAction.Strain)
                return pot.Strain() ? null : "덜어 내기 전에 물에 삶은 고기를 건져 두자.";
            if (cmd.action == CookingAction.Slice)
            {
                if (cmd.entry == -1)
                {
                    if (pot.boiledUnits<=0 || pot.Cuts.Any(row=>row.id==CampProjects.Meat)) return missing;
                    var prepared = new CutIngredient { id=CampProjects.Meat, cooked=pot.boiledHeat,
                        percentages=cmd.percentages?.ToArray() };
                    if (!prepared.Valid) return missing;
                    if (--pot.boiledUnits==0) pot.boiledHeat=0;
                    pot.board=pot.Cuts.Append(prepared).ToArray();
                    return null;
                }
                if (item == null || pot.Cuts.Any(row => row.id == item.ItemId)) return "이미 손질한 재료부터 쓰자.";
                var cut = new CutIngredient { id = item.ItemId, percentages = cmd.percentages?.ToArray() };
                if (!cut.Valid || !bag.TryRemoveAt(item.Id, 1)) return missing;
                pot.board = pot.Cuts.Append(cut).ToArray();
                return null;
            }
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
                if (!Fill(new VesselContents { id = VesselContents.Water, ml = amount })) return noSpace;
                pot.waterMl -= amount;
                return null;
            }
            if (!pot.Mounted) return "먼저 솥을 걸어야 한다.";
            if (cmd.action == CookingAction.Heat)
            {
                if (amount is < -2 or > 1) return missing;
                pot.heat = amount;
                return null;
            }
            if (cmd.action == CookingAction.SelectRecipe)
            {
                if (!string.IsNullOrEmpty(cmd.recipeId) && !rules.Supports(rules.Dish(cmd.recipeId), pot.vessel)) return missing;
                pot.selectedRecipe = cmd.recipeId;
                return null;
            }
            if (cmd.action == CookingAction.Draw && pot.Drawable(rules))
            {
                // Only the liquid leaves the pot. Whole ingredients stay intact.
                var mixture = VesselContents.Mix(pot.inputs.Where(i => pot.Draws(rules, i.id)));
                if (amount < 1 || amount > mixture.ml) return missing;
                int seasoning = (int)((long)pot.addedSaltMg * amount / pot.Volume);
                var portion = mixture.Take(amount);
                portion.Season(seasoning);
                if (!Fill(portion)) return noSpace;
                var solids = pot.inputs.Where(i => !pot.Draws(rules, i.id));
                pot.inputs = solids.Concat(mixture.Portions()).ToArray();
                pot.addedSaltMg -= seasoning;
                return null;
            }
            if (cmd.action == CookingAction.Pack)
            {
                if (pot.Volume != 0) return "솥을 비운 뒤에 챙기자.";
                if (!bag.TryAdd(pot.vessel, 1)) return "가방에 솥을 놓을 자리가 없다.";
                pot.vessel = pot.selectedRecipe = null;
                pot.temperature = pot.heat = 0;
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
                    pot.inputs = pot.inputs.Concat(incoming.Portions().Select(v =>
                    {
                        v.addedHot = pot.Boiling;
                        return v;
                    })).ToArray();
                }
                bag.SetCondition(item, condition);
                return null;
            }
            if (pot.Ready)
            {
                if (cmd.action != CookingAction.Portion) return "완성된 요리를 먼저 담자.";
                if (amount < 1 || amount > pot.output.ml) return missing;
                return Fill(pot.output.Take(amount)) ? null : noSpace;
            }
            if (pot.Cooking)
            {
                var recipe = rules.Dish(pot.recipe);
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
                case CookingAction.AddSlice:
                    var cut = pot.Cuts.FirstOrDefault(row => row.id == cmd.recipeId);
                    if (cut == null || amount != cut.next) return missing;
                    var error = Add(new VesselContents { id = cut.id, ml = cut.NextMl,
                        preparation = cut.cooked==0 ? null : new[] { new IngredientState { id=cut.id, cooked=cut.cooked } } });
                    if (error != null) return error;
                    pot.board = cut.next + 1 == cut.percentages.Length
                        ? pot.Cuts.Where(row => row != cut).ToArray()
                        : pot.Cuts.Select(row => row != cut ? row : new CutIngredient
                            { id = cut.id, percentages = cut.percentages, cooked = cut.cooked, next = cut.next + 1 }).ToArray();
                    return null;
                case CookingAction.Add:
                    if (item == null || item.Spec.IngredientMl <= 0 || amount <= 0 ||
                        amount > pot.Capacity / item.Spec.IngredientMl || !bag.TryRemoveAt(item.Id, amount)) return missing;
                    return Add(new VesselContents { id = item.ItemId, ml = item.Spec.IngredientMl * amount });
                case CookingAction.Season:
                    if (amount != 1 || !pot.CanSeason ||
                        item?.ItemId != ItemIds.Salt || !bag.TryRemoveAt(item.Id, amount)) return missing;
                    pot.addedSaltMg += amount * 1000;
                    return null;
                case CookingAction.Begin:
                    if (pot.Count(VesselContents.Snow) > 0) return "먼저 눈을 녹여야 한다.";
                    var dish = rules.Match(pot);
                    if (dish?.category != CookingCategory.Cold) return "불 위에 두면 저절로 익는다.";
                    pot.recipe = dish.id;
                    return null;
                default: return missing;
            }

            string Add(VesselContents input)
            {
                if (input.ml > pot.Capacity - pot.Volume) return "솥에 더 들어갈 자리가 없다.";
                input.addedHot = pot.Boiling;
                pot.inputs = pot.inputs.Append(input).ToArray();
                return null;
            }

            // A transfer always targets the vessel the player picked. Taking a
            // spare from the station is a separate action, even for an empty bag.
            bool Fill(VesselContents portion)
            {
                if (item == null) return false;
                var condition = item.Condition;
                if (!VesselTransfer.Move(ref portion, ref condition.contents, item.Spec.CapacityMl, portion.ml))
                    return false;
                bag.SetCondition(item, condition);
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

        // Observed from actual plants and drops, not stamina or harvesting eligibility.
        // Online commands repeat this check against the authority's harvest ledger.
        private bool campMushroomsExhausted;
        internal bool CampMushroomsExhausted
        {
            get => campMushroomsExhausted;
            set
            {
                if (value == campMushroomsExhausted) return;
                campMushroomsExhausted = value;
                Version++;
            }
        }
        internal bool NeedsSupperIngredients => PreparingSupper && GatheringSupperIngredients &&
            !CampMushroomsExhausted && SupperIngredients < Rules.Story.supperQuantity;

        internal bool CanDeferSupper => CanPostponeMeal(0);

        private bool CanPostponeMeal(int otherSoupMl)
        {
            if (!CampMushroomsExhausted || Supper != CampSupper.Cooking || CanServeSupper) return false;
            var story = Rules.Story;
            if (Inventory.AvailableCount(story.supperIngredient) > 0 || CursorItem?.ItemId == story.supperIngredient) return false;
            int soup = otherSoupMl;
            if (CursorItem?.Condition.contents.id == story.supperDish) soup += CursorItem.Condition.contents.ml;
            foreach (var item in Inventory.Entries)
                if (!item.IsListed && item.Condition.contents.id == story.supperDish) soup += item.Condition.contents.ml;
            foreach (var fire in fires)
            {
                if (fire.kitchen is not { Mounted: true } pot) continue;
                if (pot.Count(story.supperIngredient) > 0 && pot.inputs.All(v =>
                    v.id == VesselContents.Snow || Rules.Kitchen.Dish(story.supperDish).ratios.Any(r => r.Accepts(v.id))))
                    return false;
                if (pot.output.id == story.supperDish) soup += pot.output.ml;
                if (pot.inputs.All(v => v.id == story.supperDish || v.id == VesselContents.Water || v.id == VesselContents.Snow))
                    soup += pot.Count(story.supperDish);
            }
            return soup < story.supperServings * Rules.Kitchen.servingMl;
        }

        internal bool TryDeferSupper(string leader, int otherSoupMl = 0)
        {
            if (!CanPostponeMeal(otherSoupMl) || leader != Rules.Story.campLeaderId)
                return Result(false, "아직 준비할 수 있는 식사가 남아 있다.");
            Supper = CampSupper.Deferred;
            Camp = Camp.Next();
            Camp.missedSupper = true;
            return Result(true, null, false);
        }

        internal bool GatheringSupperIngredients
        {
            get
            {
                if (Supper != CampSupper.Cooking || CanServeSupper) return false;
                int hearth = HearthIndex;
                var pot = hearth >= 0 ? fires[hearth].kitchen : null;
                return pot?.Cooking != true && (pot?.Ready != true || pot.output.id != Rules.Story.supperDish);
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
