using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Calendar Event", fileName = "CalendarEvent")]
    public sealed class VillageCalendarEvent : ScriptableObject
    {
        [SerializeField] private string title;
        [SerializeField] private bool repeatsBySeason;
        [SerializeField] private bool repeatsEachFortnight;
        [SerializeField] private VillageFortnights fortnights = VillageFortnights.All;
        [SerializeField, Min(1)] private int firstFortnightDay = 1;
        [SerializeField] private VillageSeason season;
        [SerializeField, Min(1)] private int firstSeasonDay = 1;
        public string Title => string.IsNullOrWhiteSpace(title) ? name : title;
        [SerializeField, Min(1)] private int firstDay = 1;
        [SerializeField, Min(1)] private int durationDays = 1;
        [SerializeField, Min(0), Tooltip("0 runs the event once. Otherwise it recurs after this many world days.")]
        private int repeatEveryDays;

        internal bool OccursOn(int day) => VillageCalendar.IsEventDay(day, firstDay, durationDays, repeatEveryDays);

        internal bool OccursOn(int day, SeasonalCalendarRules calendar)
        {
            if (day < 1)
                return false;
            var date = calendar.DateAt(day);
            if (repeatsEachFortnight)
                return VillageCalendar.MatchesFortnight(date, fortnights) && date.DayOfFortnight >= firstFortnightDay &&
                    (long)date.DayOfFortnight < (long)firstFortnightDay + durationDays;
            if (!repeatsBySeason)
                return OccursOn(day);
            return date.Season == season && date.DayOfSeason >= firstSeasonDay &&
                (long)date.DayOfSeason < (long)firstSeasonDay + durationDays;
        }
    }
}
