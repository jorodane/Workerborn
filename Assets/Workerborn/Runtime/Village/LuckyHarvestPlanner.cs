using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal readonly struct HarvestWorkCost
    {
        internal readonly double Stamina;
        internal readonly string Tool;
        internal readonly int Wear;

        internal HarvestWorkCost(double stamina, string tool = null, int wear = 0)
        {
            Stamina = stamina;
            Tool = tool;
            Wear = wear;
        }
    }

    // The planner reserves costs without changing any displayed character
    // state. Its budget is shared by every additional real resource charge.
    internal sealed class HarvestWorkBudget
    {
        private readonly double stamina;
        private readonly string tool;
        private readonly int durability;
        internal double UsedStamina { get; private set; }
        internal int UsedWear { get; private set; }

        internal HarvestWorkBudget(double stamina, string tool, int durability)
        {
            this.stamina = Math.Max(0d, stamina);
            this.tool = tool;
            this.durability = Math.Max(0, durability);
        }

        internal bool CanReserve(HarvestWorkCost cost) => double.IsFinite(cost.Stamina) && cost.Stamina >= 0d &&
            cost.Wear >= 0 && (cost.Wear == 0 || cost.Tool != null && cost.Tool == tool) &&
            UsedStamina + cost.Stamina <= stamina + .000001d &&
            (long)UsedWear + cost.Wear <= durability;

        internal bool TryReserve(HarvestWorkCost cost)
        {
            if (!CanReserve(cost))
                return false;
            UsedStamina += cost.Stamina;
            UsedWear += cost.Wear;
            return true;
        }
    }

    internal sealed class LuckyHarvestTarget<T>
    {
        internal T Target;
        internal string Id;
        internal float X, Z;
        internal int Available;
        internal HarvestWorkCost Cost;
        internal string Item;
        internal int Yield;
    }

    internal static class LuckyHarvestPlanner
    {
        internal const int MaxActions = 32;

        // All candidates have already passed world/ownership/path checks.
        // Consume the current plant's real charges first, then choose the
        // closest viable next plant, within the original activation radius.
        internal static List<LuckyHarvestTarget<T>> Plan<T>(LuckyHarvestTarget<T> first,
            IReadOnlyList<LuckyHarvestTarget<T>> candidates, int maximum, float radius, HarvestWorkBudget budget)
        {
            var result = new List<LuckyHarvestTarget<T>>();
            if (first == null || first.Available <= 0 || maximum <= 0 || !budget.TryReserve(first.Cost))
                return result;
            result.Add(first);
            var used = new Dictionary<LuckyHarvestTarget<T>, int> { [first] = 1 };
            var previous = first;
            float radiusSquared = Math.Max(0f, radius) * Math.Max(0f, radius);
            while (result.Count < Math.Min(MaxActions, maximum))
            {
                LuckyHarvestTarget<T> next = null;
                float best = float.PositiveInfinity;
                Consider(previous);
                if (next == null)
                    foreach (var candidate in candidates)
                        Consider(candidate);
                if (next == null || !budget.TryReserve(next.Cost))
                    break;
                used.TryGetValue(next, out int count);
                used[next] = count + 1;
                result.Add(next);
                previous = next;

                void Consider(LuckyHarvestTarget<T> candidate)
                {
                    if (candidate == null || candidate.Available <= (used.TryGetValue(candidate, out int count) ? count : 0) ||
                        !budget.CanReserve(candidate.Cost) || DistanceSquared(first, candidate) > radiusSquared)
                        return;
                    float distance = DistanceSquared(previous, candidate);
                    if (distance < best || distance == best && string.CompareOrdinal(candidate.Id, next?.Id) < 0)
                    {
                        next = candidate;
                        best = distance;
                    }
                }
            }
            return result;
        }

        private static float DistanceSquared<T>(LuckyHarvestTarget<T> a, LuckyHarvestTarget<T> b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return dx * dx + dz * dz;
        }
    }
}
