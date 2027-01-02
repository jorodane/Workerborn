using System;
using System.Collections.Generic;
using System.Linq;

namespace Workerborn
{
    public enum IngredientTiming { Any, BeforeBoil, AtBoil }
    public enum CookingCategory { Boil, Fry, Cold }

    [Serializable]
    public struct IngredientState : IEquatable<IngredientState>
    {
        public string id;
        public int cooked;
        public float fraction;
        public bool Equals(IngredientState other) => id == other.id && cooked == other.cooked && fraction == other.fraction;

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
            recipeNote = contents.diluted ? "국물이 묽어서 재료 맛이 희미하다." :
                Result == CookingResult.Raw ? dish.undercookedNote :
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

    [Serializable]
    public sealed class IngredientRatio
    {
        public string id;
        public string substitute;
        public int parts = 1;
        public bool checkDoneness;
        public int minCooked, maxCooked = 100;
        public float heatRate = 1;
        public IngredientTiming timing;
        internal bool Timely(VesselContents input) => timing == IngredientTiming.Any ||
            input.addedHot == (timing == IngredientTiming.AtBoil);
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
        public float secondsAtHeat = 30;
        public bool allowDilution;
        internal string Method => category switch
        {
            CookingCategory.Fry => "볶기", CookingCategory.Cold => "무치기", _ => "끓이기"
        };

        internal int RecipeAmount(IngredientRatio ingredient) =>
            (int)Math.Round((double)(batchMl > 0 ? batchMl : minimumMl) * ingredient.parts / ratios.Sum(r => r.parts));

        internal string Ingredients(KitchenRules rules) =>
            string.Join("  ·  ", ratios.Select(r => IngredientLabel(rules, r)));

        internal string IngredientLabel(KitchenRules rules, IngredientRatio r)
        {
            int ml = RecipeAmount(r);
            int unit = ItemCatalog.Contains(r.id) ? ItemCatalog.Get(r.id).IngredientMl : 0;
            return rules.Name(r.id) + (unit > 0 && ml % unit == 0 ? $" {ml / unit}개" : $" {ml} mL");
        }

        internal string Directions(KitchenRules rules) => Ingredients(rules) + "\n\n" + NumberedSteps();

        internal string NumberedSteps()
        {
            var lines = instructions is { Length: > 0 } ? instructions :
                steps.Select(step => step.motion switch
                {
                    CookingMotion.Slice => "재료를 손질합니다.",
                    CookingMotion.Flip => "양면이 고르게 익도록 뒤집습니다.",
                    _ => "재료를 넣고 천천히 저어 줍니다."
                }).ToArray();
            return string.Join("\n", lines.Select((line, i) => $"{i + 1}. {line}"));
        }

        internal VesselContents Finish(KitchenState pot)
        {
            var result = pot.Mixture(id, includeInputs: true);
            result.diluted = Diluted(pot);
            return result;
        }

        // Only excess liquid can loosen a recipe. An unrelated ingredient
        // or a missing solid still excludes it from this family of dishes.
        internal bool Diluted(KitchenState pot)
        {
            if (!allowDilution || pot.Volume < minimumMl || ratios.Length != 2) return false;
            if (pot.Count(id) > 0 && pot.Count(VesselContents.Water) > 0 &&
                pot.inputs.All(v => v.id == id || v.id == VesselContents.Water)) return true;
            var water = Array.Find(ratios, r => r.id == VesselContents.Water);
            if (water == null) return false;
            var solid = ratios[0] == water ? ratios[1] : ratios[0];
            int ml = 0, liquid = 0;
            foreach (var input in pot.inputs)
            {
                if (solid.Accepts(input.id) && solid.Timely(input)) ml += input.ml;
                else if (water.Accepts(input.id) && water.Timely(input)) liquid += input.ml;
                else return false;
            }
            return ml > 0 && (long)liquid * solid.parts > (long)ml * water.parts && !Matches(pot);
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

        internal bool ValidFor(bool mixed = false) => !string.IsNullOrWhiteSpace(id) && id.Length <= 80 && id != VesselContents.Water && id != VesselContents.Snow && id != VesselContents.Mixture &&
            Enum.IsDefined(typeof(CookingCategory), category) && heatPerPass is >= 0 and <= 100 && secondsAtHeat is > 0 and <= 86400 &&
            batchMl is >= 0 and <= KitchenRules.Limit &&
            !string.IsNullOrWhiteSpace(title) && minimumMl is > 0 and <= KitchenRules.Limit &&
            tolerancePercent is >= 0 and < 100 && fullness >= 0 && float.IsFinite(nourishment) && nourishment >= 0 &&
            steps is { Length: > 0 } && steps.All(step => step != null && Enum.IsDefined(typeof(CookingMotion), step.motion)) &&
            ratios is { Length: <= 32 } && (mixed || ratios.Length > 0) && ratios.All(r => r != null && !string.IsNullOrWhiteSpace(r.id) && r.parts is > 0 and <= 1000 &&
                Enum.IsDefined(typeof(IngredientTiming), r.timing) && r.heatRate is >= 0 and <= 10 && r.minCooked >= 0 && r.maxCooked <= 100 && r.minCooked <= r.maxCooked);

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
                    if (ratio.Accepts(input.id) && ratio.Timely(input)) volume += input.ml;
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
        public float secondsToBoil = 24, snowMlPerSecond = 20;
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
                if (!(secondsToBoil is >= 1 and <= 3600 && snowMlPerSecond is >= 1 and <= 1000) ||
                    recipes == null || recipes.Length == 0 || !ItemCatalog.Contains(pot) || !ItemCatalog.Contains(bowl) ||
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

        // A vessel can hold materials outside the food catalogue. Only
        // discrete inventory ingredients have to stay in whole units.
        internal bool CanPour(string id) => !string.IsNullOrEmpty(id) && id != VesselContents.Mixture &&
            (!ItemCatalog.Contains(id) || ItemCatalog.Get(id).IngredientMl == 0);

        internal string Describe(VesselContents contents, bool quantities = false) =>
            string.Join(" + ", contents.Portions().Select(c => Name(c) + (quantities ? $" {c.ml:N0} mL" : "")));

        internal string Name(VesselContents contents) =>
            contents.id == VesselContents.Water && contents.HasIngredient(CampProjects.Meat) ? "사슴 육수" :
            (contents.diluted ? "묽은 " : "") + Name(contents.id);

        internal string Name(string id) => id == VesselContents.Water ? "물" : id == VesselContents.Snow ? "눈" :
            id == VesselContents.Mixture ? "혼합물" : Dish(id)?.title ??
            (ItemCatalog.Contains(id) ? ItemCatalog.Get(id).Name : id);

        internal DishRecipe Match(KitchenState pot, string preferred = null)
        {
            var selected = Dish(string.IsNullOrEmpty(pot.selectedRecipe) ? preferred : pot.selectedRecipe);
            if (Supports(selected, pot.vessel) && (selected.Matches(pot) || selected.Diluted(pot))) return selected;
            foreach (var recipe in recipes)
                if (Supports(recipe, pot.vessel) && recipe.Matches(pot)) return recipe;
            foreach (var recipe in recipes)
                if (Supports(recipe, pot.vessel) && recipe.Diluted(pot)) return recipe;
            // A mixed soup needs at least one liquid and one solid ingredient.
            if (Supports(mixedDish, pot.vessel) && pot.Volume >= mixedDish.minimumMl &&
                pot.inputs.All(x => Liquid(x.id) || !CanPour(x.id)) &&
                pot.inputs.Any(x => Liquid(x.id)) &&
                pot.inputs.Any(x => ItemCatalog.Contains(x.id) && ItemCatalog.Get(x.id).IngredientMl > 0))
                return mixedDish;
            return null;
        }

        internal KitchenState NewStation() => new KitchenState { vessel = pot, waterMl = waterCapacityMl,
            bowls = bowlCount, supplied = true };
    }

    [Serializable]
    public sealed class CutIngredient
    {
        public string id;
        public int[] percentages;
        public int next, cooked;

        internal bool Valid => (cooked == 0 || id == CampProjects.Meat && cooked is > 0 and <= 100) && !string.IsNullOrEmpty(id) && ItemCatalog.Contains(id) &&
            ItemCatalog.Get(id).IngredientMl >= 20 && percentages is { Length: >= 2 and <= 20 } &&
            next >= 0 && next < percentages.Length && percentages.All(x => x >= 5 && x <= 95) &&
            percentages.Sum() == 100;

        internal int Offset => percentages.Take(next).Sum();

        // Round cumulative boundaries so even an odd-sized ingredient never
        // loses volume as consecutive pieces enter the pot.
        internal int NextMl
        {
            get
            {
                int total = ItemCatalog.Get(id).IngredientMl;
                int offset = Offset;
                return total * (offset + percentages[next]) / 100 - total * offset / 100;
            }
        }
    }

    // Snapshots are shared by the server, saved worlds and resident states.
    // Every action replaces its station and input array before publishing it.
    [Serializable]
    public sealed class KitchenState
    {
        public string vessel, recipe, selectedRecipe;
        public float temperature, simmerSeconds;
        public double meltedFraction;
        public int heat; // -2 off, -1 low, 0 medium (old saves), 1 high
        internal float Temperature => Math.Max(20, temperature);
        internal bool Boiling => Temperature >= 100 && Volume > 0;
        public int revision, step, waterMl, bowls, addedSaltMg, preparedCourse;
        // Only a whole, unserved boil of venison and water can be separated. Stock
        // remembers the flavour but is never counted as new meat on the next boil.
        public int separableMl, boiledUnits, boiledHeat;
        internal bool CanStrain => Ready && separableMl > 0 && separableMl < output.ml &&
            boiledUnits == 0 && output.saltMg <= (output.ml-separableMl)*100L &&
            output.preparation?.Any(p=>p.id==CampProjects.Meat && p.cooked>0)==true;
        internal bool Strain()
        {
            if (!CanStrain) return false;
            boiledUnits = separableMl / ItemCatalog.Get(CampProjects.Meat).IngredientMl;
            var meat = output.preparation.First(p=>p.id==CampProjects.Meat);
            boiledHeat = meat.cooked;
            inputs = new[] { new VesselContents { id=VesselContents.Water, ml=output.ml-separableMl,
                saltMg=output.saltMg, addedHot=true, ingredients=new[]{CampProjects.Meat}, preparation=new[]{meat} } };
            output = default;
            separableMl = 0;
            simmerSeconds = 0;
            return true;
        }

        public CutIngredient[] board = Array.Empty<CutIngredient>();
        internal CutIngredient[] Cuts => board ?? Array.Empty<CutIngredient>();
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
        // Snow can be scooped on its own. Once there is meltwater the ladle
        // passes under the floating snow, leaving the solid part in the pot.
        internal bool Draws(KitchenRules rules, string id) =>
            rules.CanPour(id) && (id != VesselContents.Snow || Count(VesselContents.Water) == 0);

        internal string DrawId(KitchenRules rules)
        {
            if (Cooking) return null;
            if (Ready) return output.id;
            string liquid = null;
            foreach (var input in inputs)
            {
                if (!Draws(rules, input.id)) continue;
                if (liquid != null && input.id != liquid) return VesselContents.Mixture;
                liquid = input.id;
            }
            return liquid;
        }

        internal bool Drawable(KitchenRules rules) => !Ready && DrawId(rules) != null;

        internal string PlanTransfer(KitchenRules rules, InventoryEntry hand, bool pour,
            out TransferMeasure measure, out string material)
        {
            var held = hand.Condition.contents;
            material = pour ? held.id : DrawId(rules);
            int available = pour ? Capacity - Volume : Ready ? output.ml :
                inputs.Where(i => Draws(rules, i.id)).Sum(i => i.ml);
            measure = new TransferMeasure(hand.Spec.CapacityMl, held.ml, available, pour);
            if (!Mounted) return "먼저 솥을 걸어야 한다.";
            if (Cooking) return "아직 조리 중이다.";
            if (pour)
            {
                if (held.Empty) return "용기가 비어 있다.";
                if (measure.Limit <= 0) return "솥에 더 들어갈 자리가 없다.";
            }
            else
            {
                if (material == null) return "지금은 솥에서 덜어낼 수 없다.";
                if (measure.Limit <= 0) return "용기에 더 담을 공간이 없다.";
            }
            return null;
        }

        internal int Salt => addedSaltMg + inputs.Sum(x => x.saltMg);
        internal bool CanSeason => Volume > 0 && Salt + 1000 <= 20 * Volume;
        internal VesselContents Mixture(string result, bool includeInputs = false) => new VesselContents
        {
            id = result, ml = Volume, saltMg = Salt,
            preparation = IngredientState.Combine(inputs, includeInputs),
            ingredients = inputs.SelectMany(x => (x.ingredients ?? Array.Empty<string>()).Append(x.id))
                .Where(id => id != VesselContents.Water && id != result).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray()
        };

        private float Power => heat == 1 ? 1.6f : heat == -1 ? .5f : 1f;

        internal string HeatStatus(KitchenRules rules, DishRecipe dish, bool lit)
        {
            if (Ready) return "완성";
            if (!lit || heat == -2) return lit ? "가열 멈춤" : "불 꺼짐";
            if (Volume == 0 || Cooking || dish?.category == CookingCategory.Cold) return "";
            int snow = Count(VesselContents.Snow);
            if (snow > 0) return $"눈 녹이는 중 {Math.Ceiling((snow - meltedFraction) / (rules.snowMlPerSecond * Power))}초";
            float remaining = ((dish?.category == CookingCategory.Fry ? 130 : 100) - Temperature) / HeatingRate(rules);
            if (remaining > 0) return $"예열 {Math.Ceiling(remaining)}초";
            return dish == null ? "끓는 중" : $"익히는 중 {Math.Max(0, Math.Ceiling(dish.secondsAtHeat - simmerSeconds))}초";
        }

        private float HeatingRate(KitchenRules rules) => 80 * Power / rules.secondsToBoil;

        // Spend the heat budget on thawing first. Keep sub-mL progress across
        // frames and saves. Coalesce the meltwater instead of adding a row per tick.
        private float MeltSnow(KitchenRules rules, int snow, float seconds)
        {
            double rate = rules.snowMlPerSecond * Power;
            double duration = (snow - meltedFraction) / rate;
            double available = meltedFraction + seconds * rate;
            int amount = seconds >= duration ? snow : (int)available;
            meltedFraction = amount == snow ? 0 : available - amount;
            if (amount == 0) return 0;
            var frozen = VesselContents.Mix(inputs.Where(x => x.id == VesselContents.Snow));
            var water = frozen.Take(amount);
            water.id = VesselContents.Water;
            var rest = inputs.Where(x => x.id != VesselContents.Snow && x.id != VesselContents.Water).ToList();
            rest.Add(VesselContents.Mix(inputs.Where(x => x.id == VesselContents.Water).Append(water)));
            if (!frozen.Empty) rest.Add(frozen);
            if (amount == snow || Count(VesselContents.Water) == 0) revision++;
            inputs = rest.ToArray();
            return (float)Math.Max(0, seconds - duration);
        }

        // Contents, including preparation arrays, may still belong to an older
        // world snapshot. Only write to copies and invalidate commands on phase
        // changes, never for a temperature tick while somebody is pouring.
        internal bool AdvanceHeat(KitchenRules rules, bool lit, float seconds, string preferred = null)
        {
            bool heating = lit && heat > -2 && Volume > 0;
            bool melting = heating && Count(VesselContents.Snow) > 0;
            if (melting)
            {
                seconds = MeltSnow(rules, Count(VesselContents.Snow), seconds);
                if (seconds <= 0) return true;
            }
            var dish = Ready ? rules.Dish(output.id) : rules.Match(this, preferred);
            if (Cooking || dish?.category == CookingCategory.Cold) return false;
            bool dry = dish?.category == CookingCategory.Fry;
            float threshold = dry ? 130 : 100;
            float target = heating ? (dry ? 175 : 100) : 20;
            float rate = heating ? HeatingRate(rules) : Math.Min(8, 80 / rules.secondsToBoil);
            float start = Temperature;
            if (!heating && start == target) return false;
            temperature = start + Math.Clamp(target - start, -rate * seconds, rate * seconds);
            if (!heating) return true;
            float exposure = Math.Max(0, seconds - Math.Max(0, threshold - start) / rate);
            if (exposure <= 0) return melting || start != temperature;
            if (Ready)
            {
                if (output.preparation == null || output.preparation.All(i => i.cooked >= 100)) return start != temperature;
                output.preparation = Heat(output.preparation);
                return true;
            }

            bool heatInputs = inputs.Any(v => v.preparation is { Length: > 0 }
                ? v.preparation.Any(i => i.cooked < 100) : !rules.CanPour(v.id));
            if (heatInputs)
            {
                inputs = inputs.Select(v =>
                {
                    if (v.preparation is { Length: > 0 }) v.preparation = Heat(v.preparation);
                    else if (!rules.CanPour(v.id)) v.preparation = Heat(new[] { new IngredientState { id = v.id } });
                    return v;
                }).ToArray();
            }
            if (dish == null) return melting || start != temperature || heatInputs;
            simmerSeconds = Math.Min(86400, simmerSeconds + exposure);
            if (simmerSeconds + .0001f >= dish.secondsAtHeat)
            {
                int meat = Count(CampProjects.Meat);
                separableMl = dish.category == CookingCategory.Boil && meat > 0 &&
                    meat % ItemCatalog.Get(CampProjects.Meat).IngredientMl == 0 && Count(VesselContents.Water) > 0 &&
                    Count(VesselContents.Water)+meat == Volume ? meat : 0;
                output = dish.Finish(this);
                inputs = Array.Empty<VesselContents>();
                addedSaltMg = 0;
                revision++;
            }
            return true;

            IngredientState[] Heat(IngredientState[] previous) => previous.Select(i =>
            {
                var ratio = dish == null ? null : Array.Find(dish.ratios, r => r.Accepts(i.id));
                float intensity = heat == 1 ? 1.3f : heat == -1 ? .7f : 1f;
                float increase = exposure * intensity * (dish?.heatPerPass ?? 35) * (ratio?.heatRate ?? 1) / (dish?.secondsAtHeat ?? rules.secondsToBoil);
                float value = Math.Min(100, i.cooked + i.fraction + increase);
                i.cooked = (int)value;
                i.fraction = value - i.cooked;
                return i;
            }).ToArray();
        }

        internal bool Valid(KitchenRules rules)
        {
            if (rules == null || heat is < -2 or > 1 || !float.IsFinite(temperature) || temperature < 0 || temperature > 250 ||
                !(meltedFraction is >= 0 and < 1) || !float.IsFinite(simmerSeconds) || simmerSeconds < 0 || simmerSeconds > 86400 ||
                !string.IsNullOrEmpty(selectedRecipe) && (rules.Dish(selectedRecipe) == null || rules.Dish(selectedRecipe) == rules.mixedDish) ||
                revision < 0 || step < 0 || bowls < 0 || bowls > rules.bowlCount ||
                waterMl < 0 || waterMl > rules.waterCapacityMl || jugTaken && waterMl > 0 ||
                Mounted && (!ItemCatalog.Contains(vessel) || !ItemCatalog.Get(vessel).Cookware) ||
                inputs == null || inputs.Length > 64 || addedSaltMg < 0 || addedSaltMg > KitchenRules.Limit * 100)
                return false;
            // Reserve a slot for the first meltwater portion.
            if (inputs.Length == 64 && Count(VesselContents.Snow) > 0 && Count(VesselContents.Water) == 0) return false;
            if (boiledUnits is < 0 or > 256 || boiledHeat is < 0 or > 100 || (boiledUnits == 0) != (boiledHeat == 0) ||
                separableMl < 0 || separableMl > 0 && (!Ready || separableMl >= output.ml ||
                    separableMl % ItemCatalog.Get(CampProjects.Meat).IngredientMl != 0 || !output.HasIngredient(CampProjects.Meat))) return false;
            if (Cuts.Length > 16 || Cuts.Any(c => c?.Valid != true) || Cuts.Select(c => c.id).Distinct().Count() != Cuts.Length)
                return false;
            foreach (var input in inputs)
            {
                if (input.Mixed || !input.Valid(Capacity)) return false;
                if (rules.CanPour(input.id)) continue;
                if (!ItemCatalog.Contains(input.id) || ItemCatalog.Get(input.id).IngredientMl <= 0) return false;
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

    internal enum StrokeResult { Complete, TooShort, Outside, Centre, BrokenArc, MoreTurn, Slanted, SliceDown, FlipUp }

    internal static class CookingGesture
    {
        internal const int MaxPoints = 160;
        internal static bool Completed(CookingMotion motion, IReadOnlyList<CookingPoint> path) =>
            Evaluate(motion, path) == StrokeResult.Complete;

        // Both the live trace and the final command use the same acceptance limits.
        internal static StrokeResult Evaluate(CookingMotion motion, IReadOnlyList<CookingPoint> path)
        {
            if (path == null || path.Count < 2) return StrokeResult.TooShort;
            if (path.Count > MaxPoints) return StrokeResult.BrokenArc;
            var start = path[0];
            var end = path[path.Count - 1];
            float turn = 0;
            for (int i = 0; i < path.Count; i++)
            {
                var p = path[i];
                if (!float.IsFinite(p.x + p.y) || Math.Abs(p.x) > 1.3f || Math.Abs(p.y) > 1.3f)
                    return StrokeResult.Outside;
                if (motion != CookingMotion.Stir) continue;
                if (p.x * p.x + p.y * p.y < .045f) return StrokeResult.Centre;
                if (i == 0) continue;
                var a = path[i - 1];
                float angle = MathF.Atan2(a.x * p.y - a.y * p.x, a.x * p.x + a.y * p.y);
                if (Math.Abs(angle) > 1.8f) return StrokeResult.BrokenArc;
                turn += angle;
            }
            if (motion == CookingMotion.Stir)
                return Math.Abs(turn) >= MathF.PI * 1.8f ? StrokeResult.Complete : StrokeResult.MoreTurn;
            if (Math.Abs(start.x - end.x) > .7f || Math.Abs(start.x + end.x) > 1.2f) return StrokeResult.Slanted;
            if (motion == CookingMotion.Slice)
                return start.y > .35f && end.y < -.35f ? StrokeResult.Complete : StrokeResult.SliceDown;
            return motion == CookingMotion.Flip && start.y < -.35f && end.y > .45f ? StrokeResult.Complete : StrokeResult.FlipUp;
        }
    }
}
