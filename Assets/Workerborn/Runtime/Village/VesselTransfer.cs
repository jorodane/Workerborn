using System;
using System.Linq;
using System.Collections.Generic;

namespace Workerborn
{
    // Only the time after contact moves material. Keep the calculation independent
    // of frame rate, input device, station type and any particular recipe.
    internal readonly struct TransferMeasure
    {
        internal const double Preparation = .5;
        internal readonly int Capacity, Initial, Limit, Rate;
        internal readonly bool Pour;
        internal TransferMeasure(int capacity, int initial, int available, bool pour)
        {
            Capacity = capacity;
            Initial = initial;
            Pour = pour;
            Limit = Math.Max(0, Math.Min(available, pour ? initial : capacity - initial));
            Rate = Math.Clamp(capacity / 2, 60, 450);
        }

        internal int Amount(double elapsed)
        {
            if (!double.IsFinite(elapsed) || elapsed <= Preparation) return 0;
            return (int)Math.Min(Limit, Math.Floor((elapsed - Preparation) * Rate));
        }

        internal int Remaining(int amount) => Pour ? Initial - amount : Initial + amount;
    }

    // The hand is the reference vessel. Empty hands scoop from the target,
    // filled ones pour into it. A different source is never silently substituted.
    [Serializable]
    public sealed class VesselCommand
    {
        public int hand, target, amount;
        public FirePoint ground;
        public VesselContents held, other;
    }

    [Serializable]
    public struct VesselPart : IEquatable<VesselPart>
    {
        public string id;
        public int ml, saltMg;
        public bool diluted, addedHot;
        public string[] ingredients;
        public IngredientState[] preparation;

        internal VesselPart(VesselContents material)
        {
            id = material.id;
            ml = material.ml;
            diluted = material.diluted;
            addedHot = material.addedHot;
            saltMg = material.saltMg;
            ingredients = material.ingredients;
            preparation = material.preparation;
        }

        internal VesselContents Contents => new()
        {
            id = id, ml = ml, saltMg = saltMg, diluted = diluted, addedHot = addedHot, ingredients = ingredients, preparation = preparation
        };

        public bool Equals(VesselPart other) => Contents.Equals(other.Contents);
    }

    // Volume is measured in whole millilitres. A divided serving carries its
    // share of the salt and its source ingredients, including those in stock.
    [Serializable]
    public struct VesselContents : IEquatable<VesselContents>
    {
        public const string Water = "water";
        public const string Snow = "snow";
        public const string Mixture = "mixture";

        // The old, single-material representation remains the fast path and
        // the save format for pure contents. Never serialize a recursive tree.
        public VesselPart[] parts;
        internal bool Mixed => id == Mixture;
        internal IEnumerable<VesselContents> Portions()
        {
            if (Empty) yield break;
            if (!Mixed) yield return this;
            else foreach (var part in parts) yield return part.Contents;
        }

        internal int AmountOf(string material) => Mixed
            ? parts.FirstOrDefault(part => part.id == material).ml : id == material ? ml : 0;

        public string id;
        public int ml, saltMg;
        public bool diluted, addedHot;
        public string[] ingredients;
        public IngredientState[] preparation;
        internal bool Empty => ml == 0;
        internal bool HasIngredient(string item) => Mixed ? parts.Any(p => p.Contents.HasIngredient(item)) :
            id == item || Array.IndexOf(ingredients ?? Array.Empty<string>(), item) >= 0;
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

        internal bool Valid(int capacity)
        {
            if (ml <= 0 || ml > capacity || string.IsNullOrWhiteSpace(id)) return false;
            if (!Mixed) return !(parts?.Length > 0) && ValidMaterial();
            if (parts == null || parts.Length < 2 || parts.Length > 64 ||
                ingredients?.Length > 0 || preparation?.Length > 0) return false;
            long total = 0, salt = 0;
            string previous = null;
            foreach (var part in parts)
            {
                if (part.id == Mixture || string.CompareOrdinal(previous, part.id) >= 0 || !part.Contents.Valid(ml)) return false;
                previous = part.id;
                total += part.ml;
                salt += part.saltMg;
            }
            return total == ml && salt == saltMg;
        }

        private bool ValidMaterial() =>
            (preparation == null || preparation.Length <= 64 && Array.TrueForAll(preparation, r =>
                !string.IsNullOrEmpty(r.id) && r.id.Length <= 80 && r.cooked is >= 0 and <= 100 && r.fraction is >= 0 and < 1)) &&
            id.Length <= 80 && saltMg >= 0 && saltMg <= 100L * ml && (ingredients?.Length ?? 0) <= 64 &&
            (ingredients == null || Array.TrueForAll(ingredients, x => !string.IsNullOrEmpty(x) && x.Length <= 80));

        internal VesselContents Take(int amount)
        {
            if (amount <= 0 || amount > ml) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount == ml)
            {
                var all = this;
                this = default;
                return all;
            }
            if (Mixed) return SplitMixture(amount);
            var portion = this;
            portion.ml = amount;
            portion.saltMg = (int)((long)saltMg * amount / ml);
            ml -= amount;
            saltMg -= portion.saltMg;
            return portion;
        }

        internal void Season(int mg)
        {
            if (mg <= 0) return;
            saltMg += mg;
            if (!Mixed) return;
            parts = (VesselPart[])parts.Clone();
            int remaining = ml;
            for (int i = 0; i < parts.Length; i++)
            {
                int share = (int)((long)mg * parts[i].ml / remaining);
                parts[i].saltMg += share;
                remaining -= parts[i].ml;
                mg -= share;
            }
        }

        private VesselContents SplitMixture(int amount)
        {
            // Allocate whole mL by largest remainder. Ties follow the stable
            // material order so the host and preview never invent or lose a mL.
            var materials = Portions().ToArray();
            int total = ml;
            var shares = materials.Select(m => (int)((long)m.ml * amount / total)).ToArray();
            int extra = amount - shares.Sum();
            foreach (int i in Enumerable.Range(0, shares.Length)
                .OrderByDescending(i => (long)materials[i].ml * amount % total).Take(extra))
                shares[i]++;
            var taken = new VesselContents[materials.Length];
            for (int i = 0; i < shares.Length; i++)
                if (shares[i] > 0) taken[i] = materials[i].Take(shares[i]);
            this = Pack(materials);
            return Pack(taken);
        }

        // Coalesce equal materials only. A blend is not a new recipe and
        // retains each component's doneness, seasoning and ingredient history.
        internal static VesselContents Mix(IEnumerable<VesselContents> contents)
        {
            var materials = contents.SelectMany(c => c.Portions()).GroupBy(c => c.id)
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(group =>
                {
                    var values = group.ToArray();
                    if (values.Length == 1) return values[0];
                    return new VesselContents
                    {
                        id = group.Key, ml = values.Sum(c => c.ml), saltMg = values.Sum(c => c.saltMg),
                        diluted = values.Any(c => c.diluted), addedHot = values.All(c => c.addedHot),
                        preparation = IngredientState.Combine(values),
                        ingredients = values.SelectMany(c => c.ingredients ?? Array.Empty<string>())
                            .Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray()
                    };
                });
            return Pack(materials);
        }

        private static VesselContents Pack(IEnumerable<VesselContents> sorted)
        {
            var materials = sorted.Where(m => !m.Empty).ToArray();
            if (materials.Length < 2) return materials.FirstOrDefault();
            return new VesselContents
            {
                id = Mixture, ml = materials.Sum(m => m.ml), saltMg = materials.Sum(m => m.saltMg),
                parts = materials.Select(m => new VesselPart(m)).ToArray()
            };
        }

        public bool Equals(VesselContents other) => ml == other.ml && (ml == 0 ||
            id == other.id && saltMg == other.saltMg && diluted == other.diluted && addedHot == other.addedHot &&
            (parts ?? Array.Empty<VesselPart>()).SequenceEqual(other.parts ?? Array.Empty<VesselPart>()) &&
            (preparation ?? Array.Empty<IngredientState>()).SequenceEqual(other.preparation ?? Array.Empty<IngredientState>()) &&
            (ingredients ?? Array.Empty<string>()).SequenceEqual(other.ingredients ?? Array.Empty<string>()));
        public override bool Equals(object obj) => obj is VesselContents other && Equals(other);
        public override int GetHashCode() => ml == 0 ? 0 : HashCode.Combine(id, ml, saltMg);
    }

    internal static class VesselTransfer
    {
        internal const float Reach = 1.65f;

        internal static bool Move(ref VesselContents source, ref VesselContents destination, int capacity, int amount)
        {
            if (capacity <= 0 || capacity > KitchenRules.Limit || amount <= 0 || amount > source.ml ||
                amount > capacity - destination.ml || !source.Valid(KitchenRules.Limit) ||
                !destination.Empty && !destination.Valid(capacity)) return false;
            var remaining = source;
            var portion = remaining.Take(amount);
            if (!destination.Empty) portion = VesselContents.Mix(new[] { destination, portion });
            if (!portion.Valid(capacity)) return false;
            destination = portion;
            source = remaining;
            return true;
        }
    }

    public sealed partial class VillageState
    {
        internal bool SnowOnGround => Rules.Calendar.DateAt(Day).Season == VillageSeason.Samhain;

        internal float MeltRadius(HeatSource fire) => IsLit(fire) && string.IsNullOrEmpty(fire.facility)
            ? Math.Min(2.6f, Rules.Recipe(fire.recipe)?.radius ?? 0f) : 0;
        internal const float ThawedCampRadius = 14;
        internal bool InWarmCamp(FirePoint point) => Camp.lamps == 4 && Rules.CampJoinPoint is { } camp &&
            point.Within(new FirePoint(camp.X, camp.Z),ThawedCampRadius);
        internal bool SnowAt(FirePoint point)
        {
            if (!SnowOnGround || InWarmCamp(point)) return false;
            foreach (var fire in fires)
            {
                float radius = MeltRadius(fire);
                if (radius > 0 && point.Within(fire.point,radius)) return false;
            }
            return true;
        }

        internal bool CanTransferAt(FirePoint ground, bool pour) =>
            ground.Valid && (pour || SnowAt(ground)) && Rules.OutdoorGround?.Invoke(ground.x, ground.z) == true;

        internal bool PlanTransfer(VesselCommand cmd, FirePoint actor, out TransferMeasure measure, out string material, out string error)
        {
            measure = default;
            material = null;
            error = "용기를 다시 확인하자.";
            if (cmd == null || cmd.hand <= 0 || cmd.target < 0 || cmd.target == cmd.hand || AwaitingIncarnation || NeedsRest)
                return false;
            var hand = Inventory.Find(cmd.hand);
            if (hand == null || hand.IsListed || hand.Spec.CapacityMl <= 0 || !cmd.held.Equals(hand.Condition.contents))
                return false;
            bool pour = !cmd.held.Empty;
            material = cmd.held.id;
            int available = hand.Spec.CapacityMl;
            if (cmd.target == 0)
            {
                if (!actor.Valid || !cmd.ground.Valid || !actor.Within(cmd.ground, VesselTransfer.Reach))
                {
                    error = "손이 닿는 거리에서 시도하자.";
                    return false;
                }
                if (!CanTransferAt(cmd.ground, pour))
                {
                    error = "이곳에서는 퍼낼 수 없다.";
                    return false;
                }
                if (!pour) material = VesselContents.Snow;
            }
            else
            {
                var other = Inventory.Find(cmd.target);
                if (other == null || other.IsListed || other.Spec.CapacityMl <= 0 || !cmd.other.Equals(other.Condition.contents))
                    return false;
                if (!pour) material = cmd.other.id;
                available = pour ? other.Spec.CapacityMl - cmd.other.ml : cmd.other.ml;
            }
            measure = new TransferMeasure(hand.Spec.CapacityMl, cmd.held.ml, available, pour);
            error = measure.Limit > 0 ? null : pour ? "더 담을 공간이 없다." : "빈 용기다.";
            return error == null;
        }

        internal bool TryTransfer(VesselCommand cmd, FirePoint actor)
        {
            if (!PlanTransfer(cmd, actor, out var measure, out var material, out var error) ||
                cmd.amount <= 0 || cmd.amount > measure.Limit)
                return Result(false, error ?? "옮길 수 있는 양을 확인하자.");
            var hand = Inventory.Find(cmd.hand);
            var target = Inventory.Find(cmd.target);
            var held = cmd.held;
            var other = target != null ? cmd.other : measure.Pour ? default :
                new VesselContents { id = material, ml = cmd.amount };
            bool moved = measure.Pour ?
                VesselTransfer.Move(ref held, ref other, target?.Spec.CapacityMl ?? hand.Spec.CapacityMl, cmd.amount) :
                VesselTransfer.Move(ref other, ref held, hand.Spec.CapacityMl, cmd.amount);
            if (!moved) return Result(false, "내용물을 옮길 수 없다.");
            Inventory.SetCondition(hand, new EquipmentCondition { contents = held });
            if (target != null) Inventory.SetCondition(target, new EquipmentCondition { contents = other });
            return Result(true, null, false);
        }
    }
}
