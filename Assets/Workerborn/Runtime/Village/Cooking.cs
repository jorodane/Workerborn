using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    public enum CookingMotion { Slice, Stir, Flip }
    public enum FoodFlavor { None, Earthy, Savory, Sweet, Spicy, Fresh }
    public enum Seasoning { None, Mild, Balanced, Salty, Excessive }

    [Serializable]
    public sealed class FoodPreference
    {
        public string[] favorites = Array.Empty<string>();
        public FoodFlavor flavor;
        public Seasoning seasoning;

        internal int Score(string food, DishRecipe dish, VesselContents serving)
        {
            int score = 0;
            foreach (var id in favorites ?? Array.Empty<string>())
                if (food == id || serving.HasIngredient(id)) score += 2;
            if (dish == null) return score;
            if (flavor != FoodFlavor.None && flavor == dish.flavor) score += 2;
            if (seasoning != Seasoning.None)
                score += seasoning == serving.Seasoning ? 2 : -1;
            if (serving.Seasoning == Seasoning.Excessive) score -= 4;
            return score;
        }
    }

    // Volume is measured in whole millilitres. A divided serving carries its
    // share of the salt and its source ingredients, including those in stock.
    [Serializable]
    public struct VesselContents : IEquatable<VesselContents>
    {
        public const string Water = "water";
        public const string Snow = "snow";
        public string id;
        public int ml, saltMg;
        public string[] ingredients;
        internal bool Empty => ml == 0;
        internal bool HasIngredient(string item) => id == item || Array.IndexOf(ingredients ?? Array.Empty<string>(), item) >= 0;
        internal Seasoning Seasoning => ml <= 0 ? Seasoning.None :
            saltMg < 4 * ml ? Seasoning.Mild : saltMg <= 8 * ml ? Seasoning.Balanced :
            saltMg <= 12 * ml ? Seasoning.Salty : Seasoning.Excessive;

        internal string Taste => Seasoning switch
        {
            Seasoning.Mild => "담백한 맛",
            Seasoning.Balanced => "알맞은 간",
            Seasoning.Salty => "짭짤한 맛",
            Seasoning.Excessive => "너무 짠맛",
            _ => ""
        };

        internal bool Valid(int capacity) => ml > 0 && ml <= capacity && !string.IsNullOrWhiteSpace(id) &&
            id.Length <= 80 && saltMg >= 0 && saltMg <= 100L * ml && (ingredients?.Length ?? 0) <= 64 &&
            (ingredients == null || Array.TrueForAll(ingredients, x => !string.IsNullOrEmpty(x) && x.Length <= 80));

        internal VesselContents Take(int amount)
        {
            if (amount <= 0 || amount > ml) throw new ArgumentOutOfRangeException(nameof(amount));
            var portion = this;
            portion.ml = amount;
            portion.saltMg = (int)((long)saltMg * amount / ml);
            ml -= amount;
            saltMg -= portion.saltMg;
            if (ml == 0) this = default;
            return portion;
        }

        public bool Equals(VesselContents other) => ml == other.ml && (ml == 0 ||
            id == other.id && saltMg == other.saltMg &&
            (ingredients ?? Array.Empty<string>()).SequenceEqual(other.ingredients ?? Array.Empty<string>()));
        public override bool Equals(object obj) => obj is VesselContents other && Equals(other);
        public override int GetHashCode() => ml == 0 ? 0 : HashCode.Combine(id, ml, saltMg);
    }

    [Serializable]
    public sealed class IngredientRatio
    {
        public string id;
        public string substitute;
        public int parts = 1;
        internal bool Accepts(string item) => id == item || !string.IsNullOrEmpty(substitute) && substitute == item;
    }

    [Serializable]
    public sealed class CookingStep { public CookingMotion motion; }

    [Serializable]
    public sealed class DishRecipe
    {
        public string id, title;
        public FoodFlavor flavor;
        public int minimumMl = 300;
        public int tolerancePercent = 3;
        public IngredientRatio[] ratios = Array.Empty<IngredientRatio>();
        public CookingStep[] steps = Array.Empty<CookingStep>();
        public bool pourable = true;
        public int fullness = 20;
        public float nourishment = .35f;

        internal string FlavorName => flavor switch
        {
            FoodFlavor.Earthy => "구수한 맛", FoodFlavor.Savory => "감칠맛",
            FoodFlavor.Sweet => "단맛", FoodFlavor.Spicy => "매운맛",
            FoodFlavor.Fresh => "산뜻한 맛", _ => "순한 맛"
        };

        internal bool ValidFor(bool mixed = false) => !string.IsNullOrWhiteSpace(id) && id.Length <= 80 && id != VesselContents.Water && id != VesselContents.Snow &&
            !string.IsNullOrWhiteSpace(title) && minimumMl is > 0 and <= KitchenRules.Limit &&
            tolerancePercent is >= 0 and < 100 && fullness >= 0 && float.IsFinite(nourishment) && nourishment >= 0 &&
            steps is { Length: > 0 } && steps.All(step => step != null && Enum.IsDefined(typeof(CookingMotion), step.motion)) &&
            ratios is { Length: <= 32 } && (mixed || ratios.Length > 0) && ratios.All(r => r != null && !string.IsNullOrWhiteSpace(r.id) && r.parts is > 0 and <= 1000);

        // Compare shares by volume, independent of add order or number of pours.
        // A missing component never matches, even inside the configured tolerance.
        internal bool Matches(KitchenState pot)
        {
            int total = pot.Volume;
            if (total < minimumMl) return false;
            int parts = 0;
            foreach (var ratio in ratios) parts += ratio.parts;
            int used = 0;
            foreach (var ratio in ratios)
            {
                int volume = 0;
                foreach (var input in pot.inputs)
                    if (ratio.Accepts(input.id)) volume += input.ml;
                long delta = Math.Abs((long)volume * parts - (long)ratio.parts * total);
                if (volume == 0 || delta * 100 > (long)tolerancePercent * total * parts) return false;
                used += volume;
            }
            return used == total;
        }
    }

    [Serializable]
    public sealed class KitchenRules
    {
        public const int Limit = 100000;
        public string pot, bowl, ladle = ItemIds.Ladle;
        public int servingMl = 300, waterCapacityMl = 1800, bowlCount = 4;
        public DishRecipe[] recipes = Array.Empty<DishRecipe>();
        public DishRecipe mixedDish;
        internal DishRecipe Dish(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (mixedDish != null && mixedDish.id == id) return mixedDish;
            return Array.Find(recipes, r => r.id == id);
        }

        internal bool Valid
        {
            get
            {
                if (recipes == null || recipes.Length == 0 || !ItemCatalog.Contains(pot) || !ItemCatalog.Contains(bowl) ||
                    !ItemCatalog.Contains(ladle) || ItemCatalog.Get(ladle).CapacityMl <= 0 || ItemCatalog.Get(ladle).Cookware ||
                    !ItemCatalog.Get(pot).Cookware || ItemCatalog.Get(bowl).Cookware || ItemCatalog.Get(bowl).CapacityMl < servingMl ||
                    servingMl is < 1 or > Limit || bowlCount is < 1 or > 64 || waterCapacityMl is < 1 or > Limit) return false;
                var ids = new HashSet<string>();
                foreach (var recipe in recipes)
                    if (recipe == null || !recipe.ValidFor() || !ids.Add(recipe.id) || ItemCatalog.Contains(recipe.id)) return false;
                foreach (var recipe in recipes)
                {
                    var inputs = new HashSet<string>();
                    bool Known(string id) => inputs.Add(id) && (id == VesselContents.Water || ids.Contains(id) ||
                        ItemCatalog.Contains(id) && ItemCatalog.Get(id).IngredientMl > 0);
                    foreach (var ratio in recipe.ratios)
                        if (!Known(ratio.id) || !string.IsNullOrEmpty(ratio.substitute) && !Known(ratio.substitute)) return false;
                }
                return mixedDish == null || mixedDish.ValidFor(true) && !ItemCatalog.Contains(mixedDish.id) && ids.Add(mixedDish.id);
            }
        }

        internal bool Liquid(string id) => id == VesselContents.Water || Dish(id)?.pourable == true;

        internal bool CanPour(string id) => id == VesselContents.Snow || Liquid(id);

        internal string Name(string id) => id == VesselContents.Water ? "물" : id == VesselContents.Snow ? "눈" : Dish(id)?.title ??
            (ItemCatalog.Contains(id) ? ItemCatalog.Get(id).Name : id);

        internal DishRecipe Match(KitchenState pot)
        {
            foreach (var recipe in recipes)
                if (recipe.Matches(pot)) return recipe;
            // A mixed soup needs at least one liquid and one solid ingredient.
            if (mixedDish != null && pot.Volume >= mixedDish.minimumMl &&
                pot.inputs.Any(x => Liquid(x.id)) &&
                pot.inputs.Any(x => ItemCatalog.Contains(x.id) && ItemCatalog.Get(x.id).IngredientMl > 0))
                return mixedDish;
            return null;
        }

        internal KitchenState NewStation() => new KitchenState { vessel = pot, waterMl = waterCapacityMl,
            bowls = bowlCount, supplied = true };
    }

    // Snapshots are shared by the server, saved worlds and resident states.
    // Every action replaces its station and input array before publishing it.
    [Serializable]
    public sealed class KitchenState
    {
        public string vessel, recipe;
        public int revision, step, waterMl, bowls, addedSaltMg;
        public bool supplied, ladleTaken;
        internal bool Uninitialized => revision == 0 && !Mounted && !supplied && !Ready && !Cooking &&
            (inputs == null || inputs.Length == 0) && bowls == 0 && waterMl == 0 && addedSaltMg == 0 && step == 0;
        public VesselContents[] inputs = Array.Empty<VesselContents>();
        public VesselContents output;
        internal bool Mounted => !string.IsNullOrEmpty(vessel);
        internal int Capacity => Mounted ? ItemCatalog.Get(vessel).CapacityMl : 0;
        internal int Volume => output.ml + inputs.Sum(x => x.ml);
        internal bool Cooking => !string.IsNullOrEmpty(recipe);
        internal bool Ready => !output.Empty;
        internal KitchenState Copy() => (KitchenState)MemberwiseClone();
        internal int Count(string id) => inputs.Where(x => x.id == id).Sum(x => x.ml);
        internal bool Drawable(KitchenRules rules) => !Ready && !Cooking && inputs.Length > 0 &&
            rules.CanPour(inputs[0].id) && inputs.All(i => i.id == inputs[0].id);
        internal int Salt => addedSaltMg + inputs.Sum(x => x.saltMg);
        internal VesselContents Mixture(string result) => new VesselContents
        {
            id = result, ml = Volume, saltMg = Salt,
            ingredients = inputs.SelectMany(x => (x.ingredients ?? Array.Empty<string>()).Append(x.id))
                .Where(id => id != VesselContents.Water && id != result).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray()
        };

        internal bool Valid(KitchenRules rules)
        {
            if (rules == null || revision < 0 || step < 0 || bowls < 0 || bowls > rules.bowlCount ||
                waterMl < 0 || waterMl > rules.waterCapacityMl ||
                Mounted && (!ItemCatalog.Contains(vessel) || !ItemCatalog.Get(vessel).Cookware) ||
                inputs == null || inputs.Length > 64 || addedSaltMg < 0 || addedSaltMg > KitchenRules.Limit * 100)
                return false;
            foreach (var input in inputs)
            {
                if (!input.Valid(Capacity)) return false;
                if (rules.CanPour(input.id)) continue;
                if (!ItemCatalog.Contains(input.id) || ItemCatalog.Get(input.id).IngredientMl <= 0 ||
                    input.ml % ItemCatalog.Get(input.id).IngredientMl != 0) return false;
            }
            if (Ready) return output.Valid(Capacity) && rules.Dish(output.id) != null && !Cooking &&
                inputs.Length == 0 && step == 0 && addedSaltMg == 0;
            if (Volume > Capacity || Salt > 100L * Volume || inputs.Length > 0 && Mixture(recipe).ingredients.Length > 64) return false;
            if (!Cooking) return step == 0;
            var dish = rules.Dish(recipe);
            return dish != null && step < dish.steps.Length && rules.Match(this) == dish;
        }
    }

    // The host validates the gesture in normalized pan coordinates.
    [Serializable]
    public struct CookingPoint
    {
        public float x, y;
        public CookingPoint(float x, float y) { this.x = x; this.y = y; }
    }

    internal static class CookingGesture
    {
        internal const int MaxPoints = 160;
        internal static bool Completed(CookingMotion motion, IReadOnlyList<CookingPoint> path)
        {
            if (path == null || path.Count < 2 || path.Count > MaxPoints) return false;
            var start = path[0];
            var end = path[path.Count - 1];
            float turn = 0;
            for (int i = 0; i < path.Count; i++)
            {
                var p = path[i];
                if (!float.IsFinite(p.x + p.y) || Math.Abs(p.x) > 1.3f || Math.Abs(p.y) > 1.3f) return false;
                if (motion != CookingMotion.Stir) continue;
                if (p.x * p.x + p.y * p.y < .045f) return false;
                if (i == 0) continue;
                var a = path[i - 1];
                float angle = MathF.Atan2(a.x * p.y - a.y * p.x, a.x * p.x + a.y * p.y);
                if (Math.Abs(angle) > 1.8f) return false;
                turn += angle;
            }
            if (motion == CookingMotion.Stir) return Math.Abs(turn) >= MathF.PI * 1.8f;
            if (Math.Abs(start.x - end.x) > .7f || Math.Abs(start.x + end.x) > 1.2f) return false;
            return motion == CookingMotion.Slice ? start.y > .35f && end.y < -.35f :
                motion == CookingMotion.Flip && start.y < -.35f && end.y > .45f;
        }
    }
}
