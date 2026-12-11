using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Workerborn
{
    public enum NpcActivity { Idle, Walking, Working, Harvesting, Resting, Event, Eating, Shopping, Talking, Sleeping }

    public enum NpcProductionMode { None, HarvestInput, HuntInput, OperateFacility }

    [Serializable]
    public sealed class NpcScheduleEntry
    {
        [SerializeField] private NpcActivity activity;
        [SerializeField, Tooltip("Facility type to find in the current village layout. Leave empty to stay in place.")]
        private VillageFacilityType facility;
        [SerializeField, FormerlySerializedAs("weekdays"), HideInInspector] private int legacyWeekdays;
        [SerializeField, Tooltip("Days 1–15 within either lunar fortnight. Each fortnight has 15 days.")]
        private VillageFortnightDays fortnightDays;
        [SerializeField] private VillageFortnights fortnights = VillageFortnights.All;
        [SerializeField] private VillageSeasons seasons = VillageSeasons.All;
        [SerializeField, Range(0, 1439)] private int startMinute = 480;
        [SerializeField, Range(0, 1440)] private int endMinute = 1080;
        [SerializeField, Tooltip("Festival/event entries take priority over the fortnight routine outside the job shift.")]
        private VillageCalendarEvent calendarEvent;
        [SerializeField, Tooltip("Follow the NPC's part-time job hours and reserve this time for the workplace.")]
        private bool useJobHours;
        [SerializeField, Min(0), Tooltip("How many in-game minutes before the job opens the NPC heads to work.")]
        private int leadMinutes = 45;
        [SerializeField, Min(0), Tooltip("Gold earned once per day when the NPC starts working at this facility.")]
        private int goldPerWorkDay;
        [Header("Optional production work")]
        [SerializeField] private NpcProductionMode productionMode;
        [SerializeField] private ItemDefinition supplyItem;
        [SerializeField] private VillageFacilityType deliveryFacility;
        [SerializeField, Min(1)] private int outputStockTarget = 8;
        [SerializeField, Min(1), Tooltip("Collect this many input units before making a delivery trip. Deliver partial loads only if further work is unavailable.")]
        private int supplyBatchSize = 4;
        [SerializeField, Min(1)] private int shareBatchSize = 2;
        [SerializeField] private bool shareFood;
        [SerializeField, Min(0)] private int personalFoodReserve = 2;

        internal NpcProductionMode Production => productionMode;
        internal string SupplyItem => supplyItem != null ? supplyItem.Id : null;
        internal VillageFacilityType DeliveryFacility => deliveryFacility;
        internal int OutputStockTarget => Mathf.Max(1, outputStockTarget);
        internal int SupplyBatchSize => Mathf.Max(1, supplyBatchSize);
        internal int ShareBatchSize => Mathf.Max(1, shareBatchSize);
        internal bool ShareFood => shareFood;
        internal int PersonalFoodReserve => Mathf.Max(0, personalFoodReserve);

        internal NpcActivity Activity => activity;
        internal VillageFacilityType Facility => facility;
        internal int GoldPerWorkDay => goldPerWorkDay;

        internal double SleepDuration => VillageCalendar.ScheduleDuration(startMinute, endMinute);

        internal double SleepEnd(VillageState state, PartTimeJobDefinition job) =>
            TryGetScheduledDay(state, job, out int day) ? VillageCalendar.ScheduleEnd(day, startMinute, endMinute) : state.WorldMinute;

        internal static NpcScheduleEntry Resolve(NpcScheduleEntry[] entries, VillageState state, PartTimeJobDefinition job)
        {
            NpcScheduleEntry recurring = null, special = null;
            foreach (var entry in entries)
            {
                if (entry == null)
                    continue;
                if (entry.useJobHours)
                {
                    if (entry.TryGetScheduledDay(state, job, out int workDay) && entry.MatchesDate(state.Rules.Calendar.DateAt(workDay)))
                        return entry;
                    continue;
                }
                if (!entry.TryGetScheduledDay(state, job, out int day) || !entry.MatchesDate(state.Rules.Calendar.DateAt(day)))
                    continue;
                if (entry.calendarEvent == null)
                    recurring ??= entry;
                else if (entry.calendarEvent.OccursOn(day, state.Rules.Calendar))
                    special ??= entry;
            }
            return special ?? recurring;
        }

        private bool MatchesDate(VillageDate date) =>
            (seasons == 0 || (seasons & (VillageSeasons)(1 << (int)date.Season)) != 0) &&
            VillageCalendar.MatchesFortnight(date, fortnights) &&
            (VillageCalendar.ResolveFortnightDays(fortnightDays, legacyWeekdays) & VillageCalendar.FortnightDay(date)) != 0;

        internal bool TryGetScheduledDay(VillageState state, PartTimeJobDefinition job, out int day)
        {
            day = state.Day;
            if (!useJobHours)
                return calendarEvent == null
                    ? VillageCalendar.TryGetRecurringDay(state.Day, state.Minute, startMinute, endMinute, out day)
                    : VillageCalendar.TryGetScheduleDay(state.Day, state.Minute, startMinute, endMinute, out day);
            if (job == null || string.IsNullOrWhiteSpace(job.Id))
                return false;
            var rule = state.Rules.FindJob(job.Id);
            if (rule != null && !rule.IsAvailable(state))
                return false;
            int start = rule?.Start ?? job.StartMinute;
            int end = rule?.End ?? job.EndMinute;
            if (start == end)
                return false;
            if (start == 0 && end == 1440)
                return true;
            int lead = Mathf.Clamp(leadMinutes, 0, 1440 - VillageCalendar.ScheduleDuration(start, end) - 1);
            int preparation = (start - lead + 1440) % 1440;
            if (!VillageCalendar.TryGetScheduleStart(state.Day, state.Minute, preparation, end, out _, out double preparedAt))
                return false;
            day = VillageCalendar.DayAt(preparedAt + lead);
            return true;
        }
    }
}
