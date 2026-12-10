using System;

namespace Workerborn
{
    public enum VillageSeason { Spring, Summer, Autumn, Winter }
    [Flags]
    public enum VillageSeasons
    {
        Spring = 1, Summer = 2, Autumn = 4, Winter = 8, All = Spring | Summer | Autumn | Winter
    }

    public readonly struct VillageDate
    {
        public readonly int Year, DayOfSeason, Weekday;
        public readonly VillageSeason Season;
        public VillageDate(int year, VillageSeason season, int dayOfSeason, int weekday)
        {
            Year = year; Season = season; DayOfSeason = dayOfSeason; Weekday = weekday;
        }
        public string SeasonName => Season switch
        {
            VillageSeason.Spring => "봄", VillageSeason.Summer => "여름",
            VillageSeason.Autumn => "가을", _ => "겨울"
        };
        public string Title => $"{Year}년 {SeasonName} {DayOfSeason}일";
    }

    [Serializable]
    public sealed class SeasonalCalendarRules
    {
        public int daysPerSeason = 28;
        public VillageSeason startingSeason = VillageSeason.Spring;
        public int startingDayOfSeason = 1;
        public float springTemperature = 11, summerTemperature = 25, autumnTemperature = 13, winterTemperature = -4;
        public float dailyTemperatureSwing = 5f;

        public int DaysPerSeason => Math.Clamp(daysPerSeason, 7, 90);
        public int DaysPerYear => DaysPerSeason * 4;
        private int Offset => Math.Clamp((int)startingSeason, 0, 3) * DaysPerSeason +
            Math.Clamp(startingDayOfSeason - 1, 0, DaysPerSeason - 1);

        public VillageDate DateAt(int worldDay)
        {
            long absolute = Math.Max(0L, (long)worldDay - 1) + Offset;
            int day = (int)(absolute % DaysPerYear);
            return new VillageDate((int)(absolute / DaysPerYear + 1), (VillageSeason)(day / DaysPerSeason),
                day % DaysPerSeason + 1, VillageCalendar.WeekdayIndex(worldDay));
        }

        // A calendar can show past/future seasons without advancing simulation.
        public int SeasonStart(int year, VillageSeason season)
        {
            long day = ((long)Math.Max(1, year) - 1) * DaysPerYear + Math.Clamp((int)season, 0, 3) * DaysPerSeason - Offset + 1;
            return (int)Math.Clamp(day, int.MinValue, int.MaxValue);
        }

        public float MeanTemperature(VillageSeason season) => season switch
        {
            VillageSeason.Spring => springTemperature, VillageSeason.Summer => summerTemperature,
            VillageSeason.Autumn => autumnTemperature, _ => winterTemperature
        };

        public float Temperature(int day, float minute)
        {
            // Identical inputs give identical forecasts on the host and every client.
            int variation = (int)((unchecked((uint)day * 2654435761u) >> 24) % 5) - 2;
            double phase = (minute - 14 * 60) / 1440d * Math.PI * 2d;
            return MeanTemperature(DateAt(day).Season) + variation + Math.Clamp(dailyTemperatureSwing, 0f, 20f) * (float)Math.Cos(phase);
        }
    }
}
