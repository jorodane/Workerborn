using System;
using System.Linq;

namespace Workerborn
{
    // Versions through schema 31 used midnight-based dates and absolute
    // minutes. Move their origin six hours earlier once, preserving every
    // elapsed duration, resource state and the civil clock shown to players.
    internal static class VillageClockMigration
    {
        private static double Shift(double value) => value >= 0d ? value + VillageCalendar.CivilEpochShift : value;

        internal static void Upgrade(CharacterSave save, VillageRules rules)
        {
            if (save == null)
                return;
            if (save.clockVersion == VillageCalendar.ClockVersion)
            {
                if (save is VillageSave current && current.characters != null)
                    foreach (var resident in current.characters)
                        Upgrade(resident, rules);
                return;
            }
            ValidateLegacyDate(save.clockVersion, save.day, save.minute);
            int oldDay = save.day;
            int dayShift = save.minute >= VillageCalendar.DayStartMinute ? 1 : 0;
            save.day += dayShift;
            if (save.schema >= 6)
            {
                save.lifeStartedAt = Shift(save.lifeStartedAt);
                if (double.IsFinite(save.lifeStartedAt) && save.lifeStartedAt >= 0)
                    save.lifeDay = save.awaitingIncarnation ? 1 : Math.Max(1, save.day - VillageCalendar.DayAt(save.lifeStartedAt) + 1);
            }
            save.nutritionAt = Shift(save.nutritionAt);
            save.lastMealAt = Shift(save.lastMealAt);
            save.thermalAt = Shift(save.thermalAt);
            save.campEstablishedAt = Shift(save.campEstablishedAt);
            save.legend = ShiftLegend(save.legend);
            string selected = save.selectedJobId ?? rules.LegacyJobId;
            save.lastJobDay = ShiftJobDay(save.lastJobDay, rules.FindJob(selected), save.day);
            if (save.jobs != null)
                save.jobs = save.jobs.Select(row =>
                {
                    if (row == null)
                        return null;
                    var copy = row.Copy();
                    copy.day = ShiftJobDay(copy.day, rules.FindJob(copy.id), save.day);
                    return copy;
                }).ToArray();

            // The old day equality is no longer an invariant: an active
            // evening-spanning shift can have started on the preceding date.
            save.clockVersion = VillageCalendar.ClockVersion;
            if (save is VillageSave world)
            {
                world.woodland = ShiftWoodland(world.woodland, oldDay, dayShift);
                if (world.facilityStocks != null)
                    world.facilityStocks = world.facilityStocks.Select(row => row == null ? null : new FacilityStockSave
                    {
                        id = row.id, items = row.items, consumedThrough = Shift(row.consumedThrough)
                    }).ToArray();
                if (world.characters != null)
                    foreach (var resident in world.characters)
                        Upgrade(resident, rules);
            }
        }

        internal static void Upgrade(CampaignRecord saved, VillageRules rules)
        {
            if (saved?.world == null)
                return;
            var world = saved.world;
            if (world.clockVersion != VillageCalendar.ClockVersion)
            {
                ValidateLegacyDate(world.clockVersion, world.day, world.minute);
                int shift = world.minute >= VillageCalendar.DayStartMinute ? 1 : 0;
                saved.woodland = ShiftWoodland(saved.woodland, world.day, shift);
                world.day += shift;
                world.campEstablishedAt = Shift(world.campEstablishedAt);
                world.legend = ShiftLegend(world.legend);
                if (saved.deadline > 0d)
                    saved.deadline = Shift(saved.deadline);
                world.clockVersion = VillageCalendar.ClockVersion;
            }
            if (saved.profiles != null)
                foreach (var profile in saved.profiles)
                    Upgrade(profile?.character, rules);
        }

        private static int ShiftJobDay(int day, PartTimeJobRule job, int currentDay) =>
            day > 0 && job != null && job.Start >= VillageCalendar.DayStartMinute ? Math.Min(currentDay, day + 1) : day;

        internal static bool IsActiveJobDate(CharacterSave save, VillageRules rules)
        {
            string id = save.selectedJobId ?? rules.LegacyJobId;
            var job = rules.FindJob(id);
            // Closed contracts can be restored and expired normally.
            if (job == null)
                return save.lastJobDay <= save.day;
            return save.lastJobDay <= save.day && save.lastJobDay >= Math.Max(1, save.day - 1);
        }

        private static WoodcuttingLegend ShiftLegend(WoodcuttingLegend value)
        {
            if (value == null)
                return null;
            return new WoodcuttingLegend
            {
                recognized = value.recognized,
                founders = value.founders?.Select(row => row == null ? null : new LegendFounder
                {
                    player = row.player, name = row.name, era = row.era, life = row.life, recordedAt = Shift(row.recordedAt)
                }).ToArray()
            };
        }

        private static WoodlandSave ShiftWoodland(WoodlandSave value, int oldDay, int shift)
        {
            if (value == null || shift == 0)
                return value;
            return new WoodlandSave
            {
                revision = value.revision, logs = value.logs,
                trees = value.trees?.Select(tree =>
                {
                    if (tree == null)
                        return null;
                    var copy = tree.Copy();
                    if (copy.productDay == oldDay)
                        copy.productDay += shift;
                    if (copy.felledDay == oldDay)
                        copy.felledDay += shift;
                    return copy;
                }).ToArray()
            };
        }

        private static void ValidateLegacyDate(int version, int day, float minute)
        {
            if (version != 0 || day < 1 || day > 1000000 || !float.IsFinite(minute) || minute < 0f || minute >= 1440f)
                throw new ArgumentException("Invalid world clock.");
        }
    }
}
