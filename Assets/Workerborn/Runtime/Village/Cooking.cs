using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    public enum CookingCategory { Boil, Fry, Cold }

    [Serializable]
    public struct IngredientState : IEquatable<IngredientState>
    {
        public string id;
        public int cooked;
        public bool Equals(IngredientState other) => id == other.id && cooked == other.cooked;

        // Only the portions containing this ingredient contribute to its doneness.
        // Moving a stock between containers must not turn its contents raw again.
        internal static IngredientState[] Combine(VesselContents[] portions, bool includeInputs = false)
        {
            var amounts = new Dictionary<string, (int heat, int volume)>();
            void Add(string id, int cooked, int ml)
            {
                amounts.TryGetValue(id, out var total);
                amounts[id] = (total.heat + cooked * ml, total.volume + ml);
            }
            foreach (var portion in portions)
            {
                bool prepared = false;
                foreach (var state in portion.preparation ?? Array.Empty<IngredientState>())
                {
                    prepared |= state.id == portion.id;
                    Add(state.id, state.cooked, portion.ml);
                }
                if (includeInputs && !prepared) Add(portion.id, 0, portion.ml);
            }
            return amounts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new IngredientState
            {
                id = p.Key, cooked = p.Value.heat / p.Value.volume
            }).ToArray();
        }
    }

    internal enum CookingResult { Raw, Ideal, Overdone }

    internal readonly struct Tasting
    {
        internal readonly FoodFlavor Flavor;
        internal readonly Seasoning Seasoning;
        internal readonly CookingResult Result;
        internal readonly string Ingredient;
        private readonly string recipeNote;

        internal Tasting(DishRecipe dish, VesselContents contents)
        {
            Flavor = dish.flavor;
            Seasoning = contents.Seasoning;
            Result = CookingResult.Ideal;
            Ingredient = null;
            foreach (var actual in contents.preparation ?? Array.Empty<IngredientState>())
            {
                var rule = Array.Find(dish.ratios, r => r.Accepts(actual.id));
                if (rule == null || !rule.checkDoneness) continue;
                Ingredient = actual.id;
                if (actual.cooked < rule.minCooked) { Result = CookingResult.Raw; break; }
                if (actual.cooked > rule.maxCooked) { Result = CookingResult.Overdone; break; }
            }
            recipeNote = Result == CookingResult.Raw ? dish.undercookedNote :
                Result == CookingResult.Ideal ? dish.idealNote : null;
        }

        internal string Describe(KitchenRules rules)
        {
            string note = !string.IsNullOrWhiteSpace(recipeNote) ? recipeNote : Result switch
            {
                CookingResult.Raw => $"{rules.Name(Ingredient)}은 아직 덜 익은 것 같다.",
                CookingResult.Overdone => $"{rules.Name(Ingredient)}의 식감이 너무 물러졌다.",
                _ when Flavor == FoodFlavor.Earthy => "구수한 향이 입안에 감돈다.",
                _ when Flavor == FoodFlavor.Fresh => "아삭하고 신선하다.",
                _ when Flavor == FoodFlavor.Savory => "입안에 감칠맛이 남는다.",
                _ when Flavor == FoodFlavor.Sweet => "은은한 단맛이 난다.",
                _ when Flavor == FoodFlavor.Spicy => "입안이 얼얼하다.",
                _ => "재료의 맛이 잘 어우러졌다."
            };
            return note + (Seasoning switch
            {
                Seasoning.Mild => " 간은 싱거운 것 같다.",
                Seasoning.Balanced => " 간이 알맞다.",
                Seasoning.Salty => " 간이 조금 세다.",
                Seasoning.Excessive => " 너무 짜다.",
                _ => ""
            });
        }
    }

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
            if (new Tasting(dish, serving).Result != CookingResult.Ideal) score -= 2;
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
        public IngredientState[] preparation;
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
            (preparation == null || preparation.Length <= 64 && Array.TrueForAll(preparation, r =>
                !string.IsNullOrEmpty(r.id) && r.id.Length <= 80 && r.cooked is >= 0 and <= 100)) &&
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
            (preparation ?? Array.Empty<IngredientState>()).SequenceEqual(other.preparation ?? Array.Empty<IngredientState>()) &&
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
        public bool checkDoneness;
        public int minCooked, maxCooked = 100;
        public float heatRate = 1;
        internal bool Accepts(string item) => id == item || !string.IsNullOrEmpty(substitute) && substitute == item;
    }

    [Serializable]
    public sealed class CookingStep { public CookingMotion motion; }

    [Serializable]
    public sealed class DishRecipe
    {
        public string id, title;
        public string undercookedNote, idealNote;
        public CookingCategory category;
        public bool knownByDefault;
        public string[] instructions = Array.Empty<string>();
        public int batchMl;
        public int heatPerPass = 35;
        internal string Method => category switch
        {
            CookingCategory.Fry => "볶기", CookingCategory.Cold => "무치기", _ => "끓이기"
        };

        internal int RecipeAmount(IngredientRatio ingredient) =>
            (int)Math.Round((double)(batchMl > 0 ? batchMl : minimumMl) * ingredient.parts / ratios.Sum(r => r.parts));

        internal string Ingredients(KitchenRules rules) => string.Join("  ·  ", ratios.Select(r =>
        {
            int ml = RecipeAmount(r);
            int unit = ItemCatalog.Contains(r.id) ? ItemCatalog.Get(r.id).IngredientMl : 0;
            return rules.Name(r.id) + (unit > 0 && ml % unit == 0 ? $" {ml / unit}개" : $" {ml} mL");
        }));

        internal string Directions(KitchenRules rules)
        {
            var lines = instructions is { Length: > 0 } ? instructions :
                steps.Select(step => step.motion switch
                {
                    CookingMotion.Slice => "재료를 손질합니다.",
                    CookingMotion.Flip => "양면이 고르게 익도록 뒤집습니다.",
                    _ => "재료를 넣고 천천히 저어 줍니다."
                }).ToArray();
            return Ingredients(rules) + "\n\n" + string.Join("\n", lines.Select((line, i) => $"{i + 1}. {line}"));
        }

        internal string Percentages(KitchenRules rules, KitchenState pot)
        {
            int total = ratios.Sum(r => r.parts);
            return string.Join("   ", ratios.Select(r =>
            {
                int actual = pot.inputs.Where(x => r.Accepts(x.id)).Sum(x => x.ml);
                return $"{rules.Name(r.id)}  {(pot.Volume == 0 ? 0 : 100f * actual / pot.Volume):0.#}% / {100f * r.parts / total:0.#}%";
            }));
        }

        internal VesselContents Finish(KitchenState pot)
        {
            var result = pot.Mixture(id, includeInputs: true);
            if (category != CookingCategory.Cold) CookLonger(ref result);
            return result;
        }

        internal void CookLonger(ref VesselContents dish)
        {
            dish.preparation = (dish.preparation ?? Array.Empty<IngredientState>()).Select(state =>
            {
                var ratio = Array.Find(ratios, r => r.Accepts(state.id));
                state.cooked = Math.Clamp(state.cooked + (int)(heatPerPass * (ratio?.heatRate ?? 1f)), 0, 100);
                return state;
            }).ToArray();
        }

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
            Enum.IsDefined(typeof(CookingCategory), category) && heatPerPass is >= 0 and <= 100 &&
            batchMl is >= 0 and <= KitchenRules.Limit &&
            !string.IsNullOrWhiteSpace(title) && minimumMl is > 0 and <= KitchenRules.Limit &&
            tolerancePercent is >= 0 and < 100 && fullness >= 0 && float.IsFinite(nourishment) && nourishment >= 0 &&
            steps is { Length: > 0 } && steps.All(step => step != null && Enum.IsDefined(typeof(CookingMotion), step.motion)) &&
            ratios is { Length: <= 32 } && (mixed || ratios.Length > 0) && ratios.All(r => r != null && !string.IsNullOrWhiteSpace(r.id) && r.parts is > 0 and <= 1000 &&
                r.heatRate is >= 0 and <= 10 && r.minCooked >= 0 && r.maxCooked <= 100 && r.minCooked <= r.maxCooked);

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
        public CookingCategory[] categories = { CookingCategory.Boil, CookingCategory.Fry, CookingCategory.Cold };
        internal bool Supports(DishRecipe dish, string vessel = null)
        {
            string tool = string.IsNullOrEmpty(vessel) ? pot : vessel;
            return dish != null && ItemCatalog.Contains(tool) && ItemCatalog.Get(tool).SupportsCooking(dish.category, categories);
        }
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
                if (Supports(recipe, pot.vessel) && recipe.Matches(pot)) return recipe;
            // A mixed soup needs at least one liquid and one solid ingredient.
            if (Supports(mixedDish, pot.vessel) && pot.Volume >= mixedDish.minimumMl &&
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
        public bool supplied, ladleTaken, jugTaken;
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
        internal bool CanSeason => Volume > 0 && Salt + 1000 <= 20 * Volume;
        internal VesselContents Mixture(string result, bool includeInputs = false) => new VesselContents
        {
            id = result, ml = Volume, saltMg = Salt,
            preparation = IngredientState.Combine(inputs, includeInputs),
            ingredients = inputs.SelectMany(x => (x.ingredients ?? Array.Empty<string>()).Append(x.id))
                .Where(id => id != VesselContents.Water && id != result).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray()
        };

        internal bool Valid(KitchenRules rules)
        {
            if (rules == null || revision < 0 || step < 0 || bowls < 0 || bowls > rules.bowlCount ||
                waterMl < 0 || waterMl > rules.waterCapacityMl || jugTaken && waterMl > 0 ||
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
            if (Volume > Capacity || Salt > 100L * Volume) return false;
            if (inputs.Length > 0)
            {
                var blend = Mixture(recipe, includeInputs: true);
                if (blend.ingredients.Length > 64 || blend.preparation.Length > 64) return false;
            }
            if (!Cooking) return step == 0;
            var dish = rules.Dish(recipe);
            // A previously started batch can finish if new equipment restrictions
            // were introduced between saves. New batches always use Match.
            return dish != null && step < dish.steps.Length &&
                (dish == rules.mixedDish ? rules.Match(this) == dish : dish.Matches(this));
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
