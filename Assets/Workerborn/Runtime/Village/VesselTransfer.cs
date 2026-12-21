using System;
using System.Linq;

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

    internal static class VesselTransfer
    {
        internal const float Reach = 1.65f;

        internal static bool Compatible(VesselContents source, VesselContents destination) =>
            !source.Empty && (destination.Empty || source.id == destination.id);

        internal static bool Move(ref VesselContents source, ref VesselContents destination, int capacity, int amount)
        {
            if (capacity <= 0 || capacity > KitchenRules.Limit || amount <= 0 || amount > source.ml ||
                amount > capacity - destination.ml || !Compatible(source, destination)) return false;
            var remaining = source;
            var portion = remaining.Take(amount);
            if (!destination.Empty)
            {
                if (portion.preparation?.Length > 0 || destination.preparation?.Length > 0)
                    portion.preparation = IngredientState.Combine(new[] { destination, portion });
                portion.ml += destination.ml;
                portion.saltMg += destination.saltMg;
                portion.ingredients = (destination.ingredients ?? Array.Empty<string>())
                    .Concat(portion.ingredients ?? Array.Empty<string>()).Distinct()
                    .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            }
            if (!portion.Valid(capacity)) return false;
            destination = portion;
            source = remaining;
            return true;
        }
    }

    public sealed partial class VillageState
    {
        internal bool SnowOnGround => Rules.Calendar.DateAt(Day).Season == VillageSeason.Samhain;

        internal bool CanTransferAt(FirePoint ground, bool pour) =>
            ground.Valid && (pour || SnowOnGround) && Rules.OutdoorGround?.Invoke(ground.x, ground.z) == true;

        internal bool PlanTransfer(VesselCommand cmd, FirePoint actor, out TransferMeasure measure, out string material, out string error)
        {
            measure = default;
            material = null;
            error = "용기를 다시 확인해 주세요.";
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
                    error = "손이 닿는 거리에서 시도해 주세요.";
                    return false;
                }
                if (!CanTransferAt(cmd.ground, pour))
                {
                    error = "이곳에서는 퍼낼 수 없어요.";
                    return false;
                }
                if (!pour) material = VesselContents.Snow;
            }
            else
            {
                var other = Inventory.Find(cmd.target);
                if (other == null || other.IsListed || other.Spec.CapacityMl <= 0 || !cmd.other.Equals(other.Condition.contents))
                    return false;
                if (pour && !VesselTransfer.Compatible(cmd.held, cmd.other))
                {
                    error = "다른 내용물이 들어 있어요. 섞으려면 솥에 부어 주세요.";
                    return false;
                }
                if (!pour) material = cmd.other.id;
                available = pour ? other.Spec.CapacityMl - cmd.other.ml : cmd.other.ml;
            }
            measure = new TransferMeasure(hand.Spec.CapacityMl, cmd.held.ml, available, pour);
            error = measure.Limit > 0 ? null : pour ? "더 담을 공간이 없어요." : "빈 용기예요.";
            return error == null;
        }

        internal bool TryTransfer(VesselCommand cmd, FirePoint actor)
        {
            if (!PlanTransfer(cmd, actor, out var measure, out var material, out var error) ||
                cmd.amount <= 0 || cmd.amount > measure.Limit)
                return Result(false, error ?? "옮길 수 있는 양을 확인해 주세요.");
            var hand = Inventory.Find(cmd.hand);
            var target = Inventory.Find(cmd.target);
            var held = cmd.held;
            var other = target != null ? cmd.other : measure.Pour ? default :
                new VesselContents { id = material, ml = cmd.amount };
            bool moved = measure.Pour ?
                VesselTransfer.Move(ref held, ref other, target?.Spec.CapacityMl ?? hand.Spec.CapacityMl, cmd.amount) :
                VesselTransfer.Move(ref other, ref held, hand.Spec.CapacityMl, cmd.amount);
            if (!moved) return Result(false, "내용물을 옮길 수 없어요.");
            Inventory.SetCondition(hand, new EquipmentCondition { contents = held });
            if (target != null) Inventory.SetCondition(target, new EquipmentCondition { contents = other });
            return Result(true, null, false);
        }
    }
}
