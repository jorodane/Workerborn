using System;
using UnityEngine;

namespace Workerborn
{
    public enum NpcActivity { Idle, Walking, Working, Harvesting, Resting, Event, Eating, Shopping, Talking }

    public enum NpcProductionMode { None, HarvestInput, HuntInput, OperateFacility }

    [Serializable]
    public sealed class NpcScheduleEntry
    {
        [SerializeField] private NpcActivity activity;
        [SerializeField, Tooltip("Facility type to find in the current village layout. Leave empty to stay in place.")]
        private VillageFacilityType facility;
        [SerializeField] private VillageWeekdays weekdays = VillageWeekdays.All;
        [SerializeField] private VillageSeasons seasons = VillageSeasons.All;
        [SerializeField, Range(0, 1439)] private int startMinute = 480;
        [SerializeField, Range(0, 1440)] private int endMinute = 1080;
        [SerializeField, Tooltip("Event entries take priority over the weekly routine outside the job shift.")]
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
        [SerializeField] private bool shareFood;
        [SerializeField, Min(0)] private int personalFoodReserve = 2;

        internal NpcProductionMode Production => productionMode;
        internal string SupplyItem => supplyItem != null ? supplyItem.Id : null;
        internal VillageFacilityType DeliveryFacility => deliveryFacility;
        internal int OutputStockTarget => Mathf.Max(1, outputStockTarget);
        internal bool ShareFood => shareFood;
        internal int PersonalFoodReserve => Mathf.Max(0, personalFoodReserve);

        internal NpcActivity Activity => activity;
        internal VillageFacilityType Facility => facility;
        internal int GoldPerWorkDay => goldPerWorkDay;

        internal static NpcScheduleEntry Resolve(NpcScheduleEntry[] entries, VillageState state, PartTimeJobDefinition job)
        {
            NpcScheduleEntry weekly = null, special = null;
            foreach (var entry in entries)
            {
                if (entry == null)
                    continue;
                if (entry.useJobHours)
                {
                    if (!entry.MatchesSeason(state.Rules.Calendar.DateAt(state.Day).Season))
                        continue;
                    if (entry.MatchesJob(state, job))
                        return entry;
                    continue;
                }
                if (!VillageCalendar.TryGetScheduleDay(state.Day, state.Minute, entry.startMinute, entry.endMinute, out int day) ||
                    (entry.weekdays & VillageCalendar.Weekday(day)) == 0 || !entry.MatchesSeason(state.Rules.Calendar.DateAt(day).Season))
                    continue;
                if (entry.calendarEvent == null)
                    weekly ??= entry;
                else if (entry.calendarEvent.OccursOn(day, state.Rules.Calendar))
                    special ??= entry;
            }
            return special ?? weekly;
        }

        private bool MatchesSeason(VillageSeason season) =>
            seasons == 0 || (seasons & (VillageSeasons)(1 << (int)season)) != 0;

        private bool MatchesJob(VillageState state, PartTimeJobDefinition job)
        {
            if (job == null || string.IsNullOrWhiteSpace(job.Id))
                return false;
            var rule = state.Rules.FindJob(job.Id);
            if (rule != null && !rule.IsAvailable(state))
                return false;
            int start = rule?.Start ?? job.StartMinute;
            int end = rule?.End ?? job.EndMinute;
            return start < end && state.Minute >= Math.Max(0, start - Math.Max(0, leadMinutes)) && state.Minute < end;
        }
    }
}
