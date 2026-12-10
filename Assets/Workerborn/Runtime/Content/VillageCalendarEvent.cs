using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Calendar Event", fileName = "CalendarEvent")]
    public sealed class VillageCalendarEvent : ScriptableObject
    {
        [SerializeField] private string title;
        [SerializeField] private bool repeatsBySeason;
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
            if (!repeatsBySeason)
                return OccursOn(day);
            var date = calendar.DateAt(day);
            return date.Season == season && date.DayOfSeason >= firstSeasonDay &&
                (long)date.DayOfSeason < (long)firstSeasonDay + durationDays;
        }
    }
}
