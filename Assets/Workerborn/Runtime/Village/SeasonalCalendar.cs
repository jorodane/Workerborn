using System;

namespace Workerborn
{
    // Preserve the serialized values of the former spring/summer/autumn/winter
    // masks. The chronological year begins with Samhain, not enum ordinal 0.
    public enum VillageSeason { Imbolc = 0, Beltane = 1, Lughnasadh = 2, Samhain = 3 }
    [Flags]
    public enum VillageSeasons
    {
        Imbolc = 1, Beltane = 2, Lughnasadh = 4, Samhain = 8,
        WinterHalf = Samhain | Imbolc, SummerHalf = Beltane | Lughnasadh,
        All = WinterHalf | SummerHalf
    }
    public enum VillageHalfYear { Winter, Summer }
    public enum VillageFortnight { Bright, Dark }

    [Flags]
    public enum VillageFortnights { Bright = 1, Dark = 2, All = Bright | Dark }

    public readonly struct VillageDate
    {
        public readonly int Year, Month, DayOfMonth, DayOfYear, DayOfSeason;
        public readonly VillageSeason Season;

        internal VillageDate(int year, int month, int dayOfMonth)
        {
            Year = year; Month = month; DayOfMonth = dayOfMonth;
            DayOfYear = SeasonalCalendarRules.MonthOffset(month) + dayOfMonth;
            int quarter = (month - 1) / 3;
            Season = SeasonalCalendarRules.SeasonAtQuarter(quarter);
            DayOfSeason = DayOfYear - SeasonalCalendarRules.MonthOffset(quarter * 3 + 1);
        }

        public VillageHalfYear HalfYear => Month <= 6 ? VillageHalfYear.Winter : VillageHalfYear.Summer;
        public VillageFortnight Fortnight => DayOfMonth <= SeasonalCalendarRules.BrightDays ? VillageFortnight.Bright : VillageFortnight.Dark;
        public int DayOfFortnight => Fortnight == VillageFortnight.Bright ? DayOfMonth : DayOfMonth - SeasonalCalendarRules.BrightDays;
        public int FortnightLength => Fortnight == VillageFortnight.Bright ? SeasonalCalendarRules.BrightDays : SeasonalCalendarRules.DaysInMonth(Month) - SeasonalCalendarRules.BrightDays;
        public bool IsFestival => (Month - 1) % 3 == 0 && Fortnight == VillageFortnight.Bright;
        public string SeasonName => Season switch
        {
            VillageSeason.Samhain => "사윈",
            VillageSeason.Imbolc => "이몰륵",
            VillageSeason.Beltane => "발타너",
            _ => "루너서"
        };
        public string HalfYearName => HalfYear == VillageHalfYear.Winter ? "겨울" : "여름";
        public string FortnightName => Fortnight == VillageFortnight.Bright ? "밝은 보름" : "어두운 보름";
        public string Title => $"{Year}년 {Month}월 {FortnightName} {DayOfFortnight}일";
    }

    // A game calendar inspired by the Coligny lunar months and the four
    // Gaelic festivals. This is a fixed 354-day ordinary year; there is
    // deliberately no intercalary-month/solar correction.
    [Serializable]
    public sealed class SeasonalCalendarRules
    {
        public const int BrightDays = 15;
        public const int MonthsPerYear = 12;
        public const int YearLength = 354;
        public int DaysPerYear => YearLength;
        private const int MonthPairDays = 59;

        public VillageSeason startingSeason = VillageSeason.Samhain;
        public int startingDayOfSeason = 1;
        public float imbolcTemperature = 11, beltaneTemperature = 25, lughnasadhTemperature = 13, samhainTemperature = -4;
        public float dailyTemperatureSwing = 5f;

        public static int DaysInMonth(int month) => (Math.Clamp(month, 1, MonthsPerYear) & 1) != 0 ? 30 : 29;

        internal static int MonthOffset(int month)
        {
            int zero = Math.Clamp(month, 1, MonthsPerYear + 1) - 1;
            return zero / 2 * MonthPairDays + (zero % 2 == 1 ? 30 : 0);
        }

        internal static int QuarterOf(VillageSeason season) => (Math.Clamp((int)season, 0, 3) + 1) % 4;
        internal static VillageSeason SeasonAtQuarter(int quarter) => (VillageSeason)((Math.Clamp(quarter, 0, 3) + 3) % 4);
        public static int DaysInSeason(VillageSeason season)
        {
            int first = QuarterOf(season) * 3 + 1;
            return MonthOffset(first + 3) - MonthOffset(first);
        }

        private int Offset => MonthOffset(QuarterOf(startingSeason) * 3 + 1) +
            Math.Clamp(startingDayOfSeason - 1, 0, DaysInSeason(startingSeason) - 1);

        public VillageDate DateAt(int worldDay)
        {
            long absolute = Math.Max(0L, (long)worldDay - 1) + Offset;
            int day = (int)(absolute % DaysPerYear);
            int pair = day / MonthPairDays;
            int inPair = day % MonthPairDays;
            int month = pair * 2 + (inPair < 30 ? 1 : 2);
            int monthDay = (inPair < 30 ? inPair : inPair - 30) + 1;
            return new VillageDate((int)(absolute / DaysPerYear + 1), month, monthDay);
        }

        public int MonthStart(int year, int month)
        {
            long day = ((long)Math.Max(1, year) - 1) * DaysPerYear + MonthOffset(Math.Clamp(month, 1, MonthsPerYear)) - Offset + 1;
            return (int)Math.Clamp(day, int.MinValue, int.MaxValue);
        }

        public int SeasonStart(int year, VillageSeason season) => MonthStart(year, QuarterOf(season) * 3 + 1);

        public float MeanTemperature(VillageSeason season) => season switch
        {
            VillageSeason.Imbolc => imbolcTemperature,
            VillageSeason.Beltane => beltaneTemperature,
            VillageSeason.Lughnasadh => lughnasadhTemperature,
            _ => samhainTemperature
        };

        public float Temperature(int day, float minute)
        {
            int variation = (int)((unchecked((uint)day * 2654435761u) >> 24) % 5) - 2;
            double phase = (minute - 14 * 60) / 1440d * Math.PI * 2d;
            return MeanTemperature(DateAt(day).Season) + variation + Math.Clamp(dailyTemperatureSwing, 0f, 20f) * (float)Math.Cos(phase);
        }
    }
}
