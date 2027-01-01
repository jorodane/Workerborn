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
    public enum FestivalPhase { None, Preparation, Celebration, Cleanup }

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
            int quarter = (DayOfYear - 1) / SeasonalCalendarRules.BrightDays;
            Season = SeasonalCalendarRules.SeasonAtQuarter(quarter);
            DayOfSeason = (DayOfYear - 1) % SeasonalCalendarRules.BrightDays + 1;
        }

        public VillageHalfYear HalfYear => Month == 1 ? VillageHalfYear.Winter : VillageHalfYear.Summer;
        public VillageFortnight Fortnight => DayOfMonth <= SeasonalCalendarRules.BrightDays ? VillageFortnight.Bright : VillageFortnight.Dark;
        public int DayOfFortnight => Fortnight == VillageFortnight.Bright ? DayOfMonth : DayOfMonth - SeasonalCalendarRules.BrightDays;
        public int FortnightLength => Fortnight == VillageFortnight.Bright ? SeasonalCalendarRules.BrightDays : SeasonalCalendarRules.DaysInMonth(Month) - SeasonalCalendarRules.BrightDays;
        // Journal pages follow the displayed calendar, including dates before
        // the first playable day of a world that started mid-season.
        internal int FortnightIndex => (Year - 1) * SeasonalCalendarRules.MonthsPerYear * 2 +
            (DayOfYear - 1) / SeasonalCalendarRules.BrightDays;

        internal static VillageDate InFortnight(int index, int day)
        {
            int month = Math.Max(0, index) / 2;
            int offset = index > 0 && index % 2 == 1 ? SeasonalCalendarRules.BrightDays : 0;
            return new VillageDate(month / SeasonalCalendarRules.MonthsPerYear + 1,
                month % SeasonalCalendarRules.MonthsPerYear + 1, offset + Math.Clamp(day, 1, SeasonalCalendarRules.BrightDays));
        }

        public bool IsFestival => Festival != FestivalPhase.None;
        public FestivalPhase Festival => DayOfSeason <= 3 ? (FestivalPhase)DayOfSeason : FestivalPhase.None;
        public string FestivalName => Festival switch
        {
            FestivalPhase.Preparation => $"{SeasonName} 축제 준비",
            FestivalPhase.Celebration => $"{SeasonName} 축제",
            FestivalPhase.Cleanup => $"{SeasonName} 축제 정리",
            _ => null
        };
        public string SeasonName => Season switch
        {
            VillageSeason.Samhain => "사윈",
            VillageSeason.Imbolc => "이몰륵",
            VillageSeason.Beltane => "발타너",
            _ => "루너서"
        };
        public string HalfYearName => HalfYear == VillageHalfYear.Winter ? "겨울" : "여름";
        public string FortnightName => Fortnight == VillageFortnight.Bright ? "밝은 보름" : "어두운 보름";
        public string Title => $"{Year}년 {SeasonName} {DayOfSeason}일";
    }

    // A game calendar inspired by the Coligny lunar months and the four
    // Gaelic festivals, compressed to four equal 15-day seasons for play.
    [Serializable]
    public sealed class SeasonalCalendarRules
    {
        public const int BrightDays = 15;
        public const int MonthsPerYear = 2;
        public const int MonthLength = BrightDays * 2;
        public const int YearLength = MonthLength * MonthsPerYear;
        public int DaysPerYear => YearLength;

        public VillageSeason startingSeason = VillageSeason.Samhain;
        public int startingDayOfSeason = 1;
        public float imbolcTemperature = 11, beltaneTemperature = 25, lughnasadhTemperature = 13, samhainTemperature = -4;
        public float dailyTemperatureSwing = 5f;
        public int festivalDemandLeadDays = 3;
        public float festivalDemandMultiplier = 2f;

        public bool IsFestivalDemandDay(int day)
        {
            int local = DateAt(day).DayOfSeason;
            return local <= 3 || local > BrightDays - Math.Clamp(festivalDemandLeadDays, 0, BrightDays - 3);
        }

        public int StockTarget(int day, int normal)
        {
            if (normal <= 0 || !IsFestivalDemandDay(day))
                return Math.Max(0, normal);
            return (int)Math.Min(int.MaxValue, Math.Ceiling(normal * (double)Math.Clamp(festivalDemandMultiplier, 1f, 10f)));
        }

        public static int DaysInMonth(int month) => MonthLength;

        internal static int MonthOffset(int month) => (Math.Clamp(month, 1, MonthsPerYear + 1) - 1) * MonthLength;

        internal static int QuarterOf(VillageSeason season) => (Math.Clamp((int)season, 0, 3) + 1) % 4;
        internal static VillageSeason SeasonAtQuarter(int quarter) => (VillageSeason)((Math.Clamp(quarter, 0, 3) + 3) % 4);
        public static int DaysInSeason(VillageSeason season) => BrightDays;

        private int Offset => QuarterOf(startingSeason) * BrightDays +
            Math.Clamp(startingDayOfSeason - 1, 0, BrightDays - 1);

        public VillageDate DateAt(int worldDay)
        {
            long absolute = Math.Max(0L, (long)worldDay - 1) + Offset;
            int day = (int)(absolute % DaysPerYear);
            return new VillageDate((int)(absolute / DaysPerYear + 1), day / MonthLength + 1, day % MonthLength + 1);
        }

        public int MonthStart(int year, int month)
        {
            long day = ((long)Math.Max(1, year) - 1) * DaysPerYear + MonthOffset(Math.Clamp(month, 1, MonthsPerYear)) - Offset + 1;
            return (int)Math.Clamp(day, int.MinValue, int.MaxValue);
        }

        public int SeasonStart(int year, VillageSeason season) => MonthStart(year, 1) + QuarterOf(season) * BrightDays;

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
