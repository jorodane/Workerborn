using System;

namespace Workerborn
{
    [Flags]
    public enum VillageFortnightDays
    {
        Day01 = 1, Day02 = 2, Day03 = 4, Day04 = 8, Day05 = 16,
        Day06 = 32, Day07 = 64, Day08 = 128, Day09 = 256, Day10 = 512,
        Day11 = 1024, Day12 = 2048, Day13 = 4096, Day14 = 8192, Day15 = 16384,
        Workdays = (1 << 10) - 1,
        RestDays = ((1 << 15) - 1) & ~Workdays,
        All = (1 << 15) - 1
    }

    internal static class VillageCalendar
    {
        internal const int MinutesPerDay = 1440;
        internal const int DayStartMinute = 21 * 60;
        internal const int ClockVersion = 2;
        // JSON can round the civil minute (float) and elapsed time (double)
        // in opposite directions when both represent the same instant.
        internal const double SaveClockTolerance = .001d;
        internal const int CivilEpochShift = MinutesPerDay - DayStartMinute;

        // Minute is always displayed civil time. Day and all absolute elapsed
        // time use the evening boundary, avoiding a second date rollover at 00:00.
        internal static double DayOffset(double minute) =>
            minute >= DayStartMinute ? minute - DayStartMinute : minute + CivilEpochShift;

        internal static double Clock(int day, double minute) => (day - 1) * (double)MinutesPerDay + DayOffset(minute);
        internal static double DayStart(int day) => (day - 1) * (double)MinutesPerDay;
        internal static int DayAt(double clock) => Math.Max(1, (int)Math.Floor(clock / MinutesPerDay) + 1);

        internal static void FromClock(double clock, out int day, out float minute)
        {
            if (!double.IsFinite(clock) || clock < 0d || clock >= int.MaxValue * (double)MinutesPerDay)
                throw new ArgumentOutOfRangeException(nameof(clock));
            day = DayAt(clock);
            double offset = clock - DayStart(day);
            minute = (float)((offset + DayStartMinute) % MinutesPerDay);
            // Float rounding immediately before a boundary cannot go backward.
            if (minute >= MinutesPerDay)
                minute = 0f;
            else if (offset > MinutesPerDay - 1d && minute >= DayStartMinute)
            {
                day++;
                minute = DayStartMinute;
            }
        }

        internal static string FormatTime(int minute, bool use24Hours)
        {
            // 1440 is a legal authored closing time, shown as midnight.
            int civil = ((minute % MinutesPerDay) + MinutesPerDay) % MinutesPerDay;
            int hour = civil / 60;
            int minutes = civil % 60;
            return use24Hours ? $"{hour:00}:{minutes:00}" :
                $"{(hour < 12 ? "AM" : "PM")} {(hour % 12 == 0 ? 12 : hour % 12):00}:{minutes:00}";
        }

        internal static double NextOccurrence(double clock, int day, int minute)
        {
            double next = Clock(day, Math.Clamp(minute, 0, MinutesPerDay - 1));
            return next > clock ? next : next + MinutesPerDay;
        }

        internal static VillageFortnightDays FortnightDay(VillageDate date) =>
            (VillageFortnightDays)(1 << (date.DayOfFortnight - 1));
        internal static bool MatchesFortnight(VillageDate date, VillageFortnights phases) =>
            phases == 0 || (phases & (VillageFortnights)(1 << (int)date.Fortnight)) != 0;

        internal static VillageFortnightDays ResolveFortnightDays(VillageFortnightDays days, int legacyWeekdays)
        {
            if (days != 0)
                return days;
            // Import old authored masks once into a comparable part of the
            // fortnight. No weekly cycle remains at runtime.
            if (legacyWeekdays == 0 || legacyWeekdays == 127)
                return VillageFortnightDays.All;
            if (legacyWeekdays == 31)
                return VillageFortnightDays.Workdays;
            if (legacyWeekdays == 96)
                return VillageFortnightDays.RestDays;
            int mask = 0;
            for (int i = 0; i < SeasonalCalendarRules.BrightDays; i++)
                if ((legacyWeekdays & (1 << (i * 7 / SeasonalCalendarRules.BrightDays))) != 0)
                    mask |= 1 << i;
            return (VillageFortnightDays)mask;
        }

        internal static double ScheduleStart(int day, int start, int end) =>
            start == 0 && end == MinutesPerDay ? DayStart(day) : Clock(day, start);
        internal static int ScheduleDuration(int start, int end) =>
            end > start ? end - start : end + MinutesPerDay - start;
        internal static double ScheduleEnd(int day, int start, int end) =>
            ScheduleStart(day, start, end) + ScheduleDuration(start, end);

        // Authored shifts still use familiar 24-hour clock times, including
        // shifts spanning midnight or the evening boundary. Their date is the date of the
        // start of the shift, not the date in which they happen to finish.
        internal static bool TryGetScheduleStart(int day, float minute, int start, int end, out int scheduleDay, out double startedAt)
        {
            scheduleDay = day;
            startedAt = -1d;
            if (day < 1 || !(minute >= 0f && minute < MinutesPerDay) || start < 0 || start >= MinutesPerDay ||
                end < 0 || end > MinutesPerDay || start == end)
                return false;
            if (start == 0 && end == MinutesPerDay)
            {
                startedAt = DayStart(day);
                return true;
            }
            int duration = ScheduleDuration(start, end);
            double elapsed = (minute - start + MinutesPerDay) % MinutesPerDay;
            if (elapsed >= duration)
                return false;
            startedAt = Clock(day, minute) - elapsed;
            if (startedAt < 0d)
                return false;
            scheduleDay = DayAt(startedAt);
            return true;
        }

        internal static bool TryGetScheduleDay(int day, float minute, int start, int end, out int scheduleDay) =>
            TryGetScheduleStart(day, minute, start, end, out scheduleDay, out _);

        // A resident may join a world during an already ongoing ordinary
        // recurring routine. On its very first night there is no stored
        // previous date, but that must not erase sleep/rest until morning.
        // Scheduled jobs and dated events retain their actual start-day rules.
        internal static bool TryGetRecurringDay(int day, float minute, int start, int end, out int scheduleDay)
        {
            if (TryGetScheduleDay(day, minute, start, end, out scheduleDay))
                return true;
            if (day != 1 || !(minute >= 0f && minute < MinutesPerDay) ||
                start < 0 || start >= MinutesPerDay || end < 0 || end > MinutesPerDay || start == end)
                return false;
            double elapsed = (minute - start + MinutesPerDay) % MinutesPerDay;
            return elapsed < ScheduleDuration(start, end) && Clock(day, minute) - elapsed < 0d;
        }

        internal static bool IsEventDay(int day, int firstDay, int duration, int repeatEveryDays)
        {
            long elapsed = (long)day - firstDay;
            return firstDay > 0 && elapsed >= 0 && (repeatEveryDays > 0 ? elapsed % repeatEveryDays : elapsed) < duration;
        }
    }
}
