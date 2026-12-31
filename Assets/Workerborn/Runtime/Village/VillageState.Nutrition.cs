using System;
using System.Linq;

namespace Workerborn
{
    [Serializable]
    public sealed class NutritionRules
    {
        public int fullnessCapacity = 100;
        public float overeatingThreshold = .70f;
        public float digestionPerHour = 12f;
        public float nourishmentLossPerHour = .05f;
        public float nourishmentLossPerWorkStamina = .0025f;
        public int breakfastMinute = 8 * 60;
        public int lunchMinute = 12 * 60;
        public int dinnerMinute = 18 * 60;
        public int mealWindowMinutes = 120;
        public float hungryStaminaFraction = .55f;
        public int breadFullness = 20;
        public int waterFullnessPerLiter = 20;
        public float breadNourishment = .33f;
    }

    public sealed partial class VillageState
    {
        internal const double FedNourishment = 1.10d;
        private const double HungryNourishment = .65d;
        private double nourishment = FedNourishment;
        private double nutritionAt;
        private double lastMealAt = -1d;
        private double fullness;
        private int restedStaminaLimit;

        public int Fullness => (int)Math.Ceiling(fullness);
        public int FullnessLimit => Math.Max(1, Rules.Nutrition.fullnessCapacity);
        private double OvereatingThreshold => FullnessLimit * Math.Clamp(Rules.Nutrition.overeatingThreshold, 0f, .99f);
        internal float NormalFullnessFill => OvereatingThreshold > 0d ? (float)Math.Min(1d, fullness / OvereatingThreshold) : 0f;
        internal float Overeating => (float)Math.Clamp((fullness - OvereatingThreshold) / (FullnessLimit - OvereatingThreshold), 0d, 1d);
        internal bool WantsMeal => !AwaitingIncarnation && !NeedsRest &&
            (NpcMealDue || nourishment < HungryNourishment && fullness < OvereatingThreshold);
        internal bool NpcMealDue
        {
            get
            {
                if (AwaitingIncarnation || NeedsRest)
                    return false;
                var rules = Rules.Nutrition;
                double latest = Math.Max(MealStartedAt(rules.breakfastMinute),
                    Math.Max(MealStartedAt(rules.lunchMinute), MealStartedAt(rules.dinnerMinute)));
                return latest >= 0d && lastMealAt < latest;
            }
        }
        private double MealStartedAt(int start)
        {
            int duration = Math.Clamp(Rules.Nutrition.mealWindowMinutes, 1, 1440);
            if (start < 0 || start >= 1440)
                return -1d;
            int end = start + duration;
            if (duration == 1440)
                return WorldMinute - ((Minute - start + 1440) % 1440);
            if (end > 1440)
                end -= 1440;
            return VillageCalendar.TryGetScheduleStart(Day, Minute, start, end, out _, out double at) ? at : -1d;
        }
        internal float ActionSpeed => 1f - .35f * Overeating;
        public int WellFedStaminaLimit => restedStaminaLimit;
        public int MinimumStaminaLimit => Math.Min(restedStaminaLimit, Math.Max(1,
            (int)Math.Ceiling(restedStaminaLimit * Math.Clamp(Rules.Nutrition.hungryStaminaFraction, 0f, 1f))) + Grit);

        private void RefreshUsableStaminaLimit()
        {
            // The short lucky-work reservation protects the whole budget
            // against rounding/clamping while the world clock continues.
            if (HasHeldWorkBudget)
                return;
            int floor = MinimumStaminaLimit;
            StaminaLimit = floor + (int)Math.Round((restedStaminaLimit - floor) * Math.Min(1d, nourishment));
            SetStamina(Stamina);
        }

        private void SyncNutrition()
        {
            double elapsedHours = (WorldMinute - nutritionAt) / 60d;
            if (elapsedHours <= 0d)
                return;
            nutritionAt = WorldMinute;
            if (AwaitingIncarnation)
                return;
            var rules = Rules.Nutrition;
            fullness = Math.Max(0d, fullness - elapsedHours * Math.Max(0f, rules.digestionPerHour) * (1d + Digestion * .02d));
            nourishment = Math.Max(0d, nourishment - elapsedHours * Math.Max(0f, rules.nourishmentLossPerHour));
            RefreshUsableStaminaLimit();
        }

        private void RestoreNutritionForNewLife()
        {
            nutritionAt = WorldMinute;
            nourishment = FedNourishment;
            fullness = 0d;
            lastMealAt = -1d;
        }

        private void UseNutritionForWork(double spentStamina)
        {
            float rate = Rules.Nutrition.nourishmentLossPerWorkStamina;
            if (AwaitingIncarnation || spentStamina <= 0d || nourishment <= 0d || !float.IsFinite(rate) || rate <= 0f)
                return;
            SyncNutrition();
            nourishment = Math.Max(0d, nourishment - spentStamina * rate);
            RefreshUsableStaminaLimit();
        }

        public bool TryEatBread()
        {
            foreach (var entry in Inventory.Entries)
                if (entry.ItemId == ItemIds.Bread && !entry.IsListed)
                    return TryEatFood(entry.Id);
            return Result(false, AwaitingIncarnation || NeedsRest ? "지금은 음식을 먹을 수 없다." : "가방에 빵이 없다.");
        }

        internal bool CanEatFood(InventoryEntry entry, out string message, bool avoidOvereating = false, int amountMl = 0)
        {
            SyncNutrition();
            message = null;
            if (AwaitingIncarnation || NeedsRest)
                message = "지금은 음식을 먹을 수 없다.";
            else if (entry == null || entry.IsListed || amountMl < 0 || amountMl > entry.Condition.contents.ml || !CanConsume(entry))
                message = "가방에 먹을 음식이 없다.";
            else if (fullness + Serving(entry, amountMl).Fullness > (avoidOvereating ? OvereatingThreshold : FullnessLimit) + .0001d)
                message = "배가 부르다. 조금 소화한 뒤에 먹자.";
            return message == null;
        }

        internal bool CanConsume(InventoryEntry entry) => entry.Condition.contents.Empty
            ? entry.Spec.IsFood : Edible(entry.Condition.contents);

        internal bool Edible(VesselContents contents) => !contents.Empty && contents.Portions().All(part =>
            part.id == VesselContents.Water || Rules.Kitchen?.Dish(part.id) is { fullness: > 0 });

        internal bool Drinkable(VesselContents contents) => !contents.Empty && Rules.Kitchen != null &&
            contents.Portions().All(part => Rules.Kitchen.Liquid(part.id));

        internal bool IsMeal(InventoryEntry entry) => entry.Condition.contents.id != VesselContents.Water && CanConsume(entry);

        internal DishRecipe Meal(InventoryEntry entry) => entry.Condition.contents.Empty ? null :
            Rules.Kitchen?.Dish(entry.Condition.contents.id);

        private (double Fullness, float Nourishment) Serving(InventoryEntry entry, int amountMl = 0)
        {
            var meal = entry.Condition.contents;
            if (meal.Empty) return Serving(entry.Spec);
            return Serving(amountMl > 0 ? meal.Take(amountMl) : meal);
        }

        internal (double Fullness, float Nourishment) Serving(VesselContents portion)
        {
            double fill = 0;
            float nutrition = 0;
            var kitchen = Rules.Kitchen;
            foreach (var part in portion.Portions())
            {
                if (part.id == VesselContents.Water)
                    fill += (double)part.ml * Math.Max(1, Rules.Nutrition.waterFullnessPerLiter) / 1000;
                else if (kitchen?.Dish(part.id) is { } recipe)
                {
                    fill += (double)part.ml * recipe.fullness / kitchen.servingMl;
                    nutrition += (float)part.ml * recipe.nourishment / kitchen.servingMl;
                }
            }
            return (fill, portion.Seasoning == Seasoning.Excessive ? nutrition * .5f : nutrition);
        }

        internal bool CanFinishServing(InventoryEntry entry, bool avoidOvereating = true) =>
            fullness + Serving(entry).Fullness <= (avoidOvereating ? OvereatingThreshold : FullnessLimit) + .0001d;

        internal bool CanFinishServing(ItemSpec food, bool avoidOvereating = true) =>
            fullness + Serving(food).Fullness <= (avoidOvereating ? OvereatingThreshold : FullnessLimit) + .0001d;

        internal int DrinkLimit(InventoryEntry entry)
        {
            if (entry == null || !Drinkable(entry.Condition.contents) || !CanEatFood(entry, out _, amountMl: 1)) return 0;
            int limit = entry.Condition.contents.ml;
            if (CanFinishServing(entry, false)) return limit;
            int low = 1;
            while (low < limit)
            {
                int mid = (low + limit + 1) / 2;
                if (fullness + Serving(entry, mid).Fullness <= FullnessLimit + .0001d) low = mid;
                else limit = mid - 1;
            }
            return low;
        }

        private bool TryDrink(int entryId, VesselContents expected, int amountMl)
        {
            var entry = Inventory.Find(entryId);
            if (entry == null || amountMl <= 0 || !entry.Condition.contents.Equals(expected) || amountMl > DrinkLimit(entry))
                return Result(false, "마실 수 있는 양을 다시 확인하자.");
            return TryEatFood(entryId, amountMl);
        }

        internal bool TryEatFood(int entryId) => TryEatFood(entryId, 0);

        private bool TryEatFood(int entryId, int amountMl)
        {
            var entry = Inventory.Find(entryId);
            if (!CanEatFood(entry, out string message, amountMl: amountMl))
                return Result(false, message);
            var food = entry.Spec;
            var serving = Serving(entry, amountMl);
            var condition = entry.Condition;
            bool water = false;
            string ate;
            if (!condition.contents.Empty)
            {
                var consumed = condition.contents.Take(amountMl > 0 ? amountMl : condition.contents.ml);
                Inventory.SetCondition(entry, condition);
                water = consumed.id == VesselContents.Water;
                if (water) ate = $"시원한 물을 {consumed.ml:N0} mL 마셨다.";
                else
                {
                    var main = consumed.Portions().Where(p => p.id != VesselContents.Water).OrderByDescending(p => p.ml).First();
                    // Judge cooking by the dominant dish, seasoning by the diluted serving.
                    main.ml = consumed.ml;
                    main.saltMg = consumed.saltMg;
                    ate = new Tasting(Rules.Kitchen.Dish(main.id), main).Describe(Rules.Kitchen);
                }
            }
            else
            {
                if (!Inventory.TryRemoveAt(entryId, 1)) return Result(false, "가방에 먹을 음식이 없다.");
                ate = food.Id == ItemIds.Bread ? "빵을 먹었다." : $"{food.Name} 1개를 먹었다.";
            }
            if (!water) lastMealAt = WorldMinute;
            fullness = Math.Min(FullnessLimit, fullness + serving.Fullness);
            int previous = StaminaLimit;
            nourishment = Math.Min(FedNourishment, nourishment + serving.Nourishment);
            RefreshUsableStaminaLimit();
            string effect = StaminaLimit > previous ? $" 최대 스태미나가 {StaminaLimit - previous} 올랐다." : "";
            string overeating = Overeating > 0f ? " 너무 많이 먹은 듯하다." : "";
            return Result(true, ate + effect + overeating);
        }

        internal (int Fullness, float Nourishment) Serving(ItemSpec food) => food.FoodFullness > 0
            ? (food.FoodFullness, food.FoodNourishment)
            : (Math.Max(1, Rules.Nutrition.breadFullness), Math.Max(0f, Rules.Nutrition.breadNourishment));
    }
}
