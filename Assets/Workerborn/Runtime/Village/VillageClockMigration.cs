using System;
using System.Linq;

namespace Workerborn
{
    // v0 used midnight; v1 began each date at 18:00. The current
    // date begins at 21:00. Anchor each older clock in the preceding
    // evening so all historical absolute times remain nonnegative. The
    // civil time, elapsed durations, resources and active contracts survive.
    internal static class VillageClockMigration
    {
        private const int PreviousEveningStart = 18 * 60;
        private static int OriginShift(int version) => version == 0
            ? VillageCalendar.CivilEpochShift
            : VillageCalendar.MinutesPerDay + PreviousEveningStart - VillageCalendar.DayStartMinute;

        private static int DateShift(int version, float minute) =>
            version == 0 ? (minute >= VillageCalendar.DayStartMinute ? 1 : 0) :
            minute >= VillageCalendar.DayStartMinute || minute < PreviousEveningStart ? 1 : 0;

        private static double Shift(double value, int offset) => value >= 0d ? value + offset : value;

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
            int version = save.clockVersion;
            int offset = OriginShift(version);
            int oldDay = save.day;
            int dayShift = DateShift(version, save.minute);
            save.day += dayShift;
            if (save.schema >= 6)
            {
                save.lifeStartedAt = Shift(save.lifeStartedAt, offset);
                if (double.IsFinite(save.lifeStartedAt) && save.lifeStartedAt >= 0)
                    save.lifeDay = save.awaitingIncarnation ? 1 : Math.Max(1, save.day - VillageCalendar.DayAt(save.lifeStartedAt) + 1);
            }
            save.nutritionAt = Shift(save.nutritionAt, offset);
            save.lastMealAt = Shift(save.lastMealAt, offset);
            save.thermalAt = Shift(save.thermalAt, offset);
            save.campEstablishedAt = Shift(save.campEstablishedAt, offset);
            save.legend = ShiftLegend(save.legend, offset);
            string selected = save.selectedJobId ?? rules.LegacyJobId;
            save.lastJobDay = ShiftJobDay(save.lastJobDay, rules.FindJob(selected), save.day, version);
            if (save.jobs != null)
                save.jobs = save.jobs.Select(row =>
                {
                    if (row == null)
                        return null;
                    var copy = row.Copy();
                    copy.day = ShiftJobDay(copy.day, rules.FindJob(copy.id), save.day, version);
                    return copy;
                }).ToArray();

            // Resident pay belongs to the start of a work shift, not
            // simply to the civil time at which a save was written.
            if (save.npcLastPaidDay > 0)
            {
                int shiftStart = rules.FindJob(selected)?.Start ?? 480;
                save.npcLastPaidDay = Math.Min(save.day, save.npcLastPaidDay + DateShift(version, shiftStart));
            }

            // The old day equality is no longer an invariant: an active
            // evening-spanning shift can have started on the preceding date.
            save.clockVersion = VillageCalendar.ClockVersion;
            if (save is VillageSave world)
            {
                world.woodland = ShiftWoodland(world.woodland, oldDay, dayShift);
                if (world.facilityStocks != null)
                    world.facilityStocks = world.facilityStocks.Select(row => row == null ? null : new FacilityStockSave
                    {
                        id = row.id, items = row.items, consumedThrough = Shift(row.consumedThrough, offset)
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
                int version = world.clockVersion;
                int offset = OriginShift(version);
                int shift = DateShift(version, world.minute);
                saved.woodland = ShiftWoodland(saved.woodland, world.day, shift);
                world.day += shift;
                world.campEstablishedAt = Shift(world.campEstablishedAt, offset);
                world.legend = ShiftLegend(world.legend, offset);
                if (saved.deadline > 0d)
                    saved.deadline = Shift(saved.deadline, offset);
                world.clockVersion = VillageCalendar.ClockVersion;
            }
            if (saved.profiles != null)
                foreach (var profile in saved.profiles)
                    Upgrade(profile?.character, rules);
        }

        private static int ShiftJobDay(int day, PartTimeJobRule job, int currentDay, int version) =>
            day > 0 && job != null ? Math.Min(currentDay, day + DateShift(version, job.Start)) : day;

        internal static bool IsActiveJobDate(CharacterSave save, VillageRules rules)
        {
            string id = save.selectedJobId ?? rules.LegacyJobId;
            var job = rules.FindJob(id);
            // Closed contracts can be restored and expired normally.
            if (job == null)
                return save.lastJobDay <= save.day;
            return save.lastJobDay <= save.day && save.lastJobDay >= Math.Max(1, save.day - 1);
        }

        private static WoodcuttingLegend ShiftLegend(WoodcuttingLegend value, int offset)
        {
            if (value == null)
                return null;
            return new WoodcuttingLegend
            {
                recognized = value.recognized,
                founders = value.founders?.Select(row => row == null ? null : new LegendFounder
                {
                    player = row.player, name = row.name, era = row.era, life = row.life, recordedAt = Shift(row.recordedAt, offset)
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
            if (version is not (0 or 1) || day < 1 || day > 1000000 || !float.IsFinite(minute) || minute < 0f || minute >= 1440f)
                throw new ArgumentException("Invalid world clock.");
        }
    }
}
