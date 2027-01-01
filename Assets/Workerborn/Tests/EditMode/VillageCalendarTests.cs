using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class VillageCalendarTests
    {
        [Test]
        public void IndependentEventsCanEndOutOfOrderAndReleaseTheirOwnTimeHoldOnce()
        {
            var clock = new WorldClockPauses();
            var first = clock.Pause();
            using (clock.Pause())
            {
                first.Dispose();
                first.Dispose();
                Assert.That(clock.IsPaused, Is.True);
                Assert.That(new WorldClockPauses().IsPaused, Is.False);
            }
            Assert.That(clock.IsPaused, Is.False);
        }

        [Test]
        public void LocalWorldEventsPreventTimeSkipsUntilEveryConditionClears()
        {
            var rules = PrototypeTestContent.Rules();
            rules.InitialMinute = 420;
            var state = new VillageState(rules);
            var clock = new WorldClockPauses();
            state.BindLocalClock(clock);
            bool active = true;
            using var worldEvent = clock.PauseWhile(() => active);
            double start = state.WorldMinute;
            Assert.That(state.TryWaitForWork(), Is.False);
            Assert.That(state.TrySleep(false), Is.False);
            using (clock.Pause())
            {
                active = false;
                state.AdvanceTime(600);
                Assert.That(state.WorldMinute, Is.EqualTo(start));
            }
            Assert.That(state.TryWaitForWork(), Is.True);
            Assert.That(state.Minute, Is.EqualTo(rules.JobStart));
        }

        [Test]
        public void QuestStageWithoutAWalkPausesOnlyForConnectedParticipantsAndSurvivesReload()
        {
            var rules = PrototypeTestContent.Rules();
            rules.GuidedIncarnation = false;
            rules.ClockPauseConditions.Add(state => state.IntroAccepted && !state.IntroClaimed && !state.CanClaimIntroQuest);
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("one", "One", out var profile), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            var player = VillageState.Restore(profile.character, rules);
            double start = player.WorldMinute;
            player.AcceptIntroQuest();
            Assert.That(player.WillAdvanceDay(86400f, false), Is.False);
            player.AdvanceTime(86400f);
            Assert.That(player.WorldMinute, Is.EqualTo(start));
            Assert.That(campaign.Checkpoint("one", player.Export()), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            campaign = new VillageCampaign(rules, sites, 0, 0, campaign.Export());
            Assert.That(campaign.Connect("two", "Two", out _), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            Assert.That(campaign.Connect("one", "One", out profile), Is.True);
            campaign.Tick(15f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start));
            var ready = VillageState.Restore(profile.character, rules).Export();
            ready.career = rules.IntroRequiredJobs;
            Assert.That(campaign.Checkpoint("one", ready), Is.True);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            campaign.Tick(1f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start + rules.MinutesPerSecond).Within(.001));
        }

        [Test]
        public void WorldEventCanFreezeAnEmptyWorldAndRealTimePickupReservationsStillExpire()
        {
            var rules = new VillageRules();
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0, 0);
            bool active = false;
            using var registration = campaign.ClockPauses.PauseWhile(() => active);
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            active = true;
            double start = campaign.World.Clock;
            campaign.Tick(60f);
            Assert.That(campaign.World.Clock, Is.EqualTo(start));
            Assert.That(campaign.Connect("one", "One", out var owner), Is.True);
            Assert.That(campaign.Connect("two", "Two", out _), Is.True);
            const long now = 100_000;
            var draft = new GroundDropSave { itemId = ItemIds.Potato, quantity = 1 };
            Assert.That(campaign.TryPublishGatheredDrops("one", owner.character, new[] { draft }, now, out var drops), Is.True);
            long expires = now + GroundDropSave.ReservationMilliseconds;
            Assert.That(campaign.TryCollectGroundDrop("two", drops[0].id, expires - 1, out _, out _), Is.False);
            Assert.That(campaign.TryCollectGroundDrop("two", drops[0].id, expires, out _, out _), Is.True);
            Assert.That(campaign.World.Clock, Is.EqualTo(start));
            active = false;
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
            active = true;
            Assert.That(campaign.ClockPauses.IsPaused, Is.True);
            registration.Dispose();
            Assert.That(campaign.ClockPauses.IsPaused, Is.False);
        }

        [Test]
        public void OngoingRecurringRestStillExistsDuringTheWorldsFirstNight()
        {
            // The night began before the new world's first 21:00 boundary.
            Assert.That(VillageCalendar.TryGetScheduleDay(1, 60f, 1170, 330, out _), Is.False);
            Assert.That(VillageCalendar.TryGetRecurringDay(1, 60f, 1170, 330, out int first), Is.True);
            Assert.That(first, Is.EqualTo(1));
            Assert.That(VillageCalendar.TryGetRecurringDay(1, 1260f, 1170, 330, out _), Is.True);
            Assert.That(VillageCalendar.TryGetRecurringDay(1, 340f, 1170, 330, out _), Is.False);
            Assert.That(VillageCalendar.TryGetRecurringDay(2, 60f, 1170, 330, out int previous), Is.True);
            Assert.That(previous, Is.EqualTo(1));
        }

        [Test]
        public void AllMonthsHaveTwoFortnightsAndTheYearHas60Days()
        {
            var calendar = new SeasonalCalendarRules();
            int day = 1;
            for (int month = 1; month <= 2; month++)
            {
                int length = 30;
                Assert.That(SeasonalCalendarRules.DaysInMonth(month), Is.EqualTo(length));
                Assert.That(calendar.MonthStart(1, month), Is.EqualTo(day));
                for (int local = 1; local <= length; local++, day++)
                {
                    var date = calendar.DateAt(day);
                    Assert.That(date.Year, Is.EqualTo(1));
                    Assert.That(date.Month, Is.EqualTo(month));
                    Assert.That(date.DayOfMonth, Is.EqualTo(local));
                    Assert.That(date.DayOfYear, Is.EqualTo(day));
                    Assert.That(date.DayOfFortnight, Is.EqualTo(local <= 15 ? local : local - 15));
                    Assert.That(date.Fortnight, Is.EqualTo(local <= 15 ? VillageFortnight.Bright : VillageFortnight.Dark));
                    Assert.That(date.FortnightLength, Is.EqualTo(local <= 15 ? 15 : length - 15));
                    Assert.That(date.HalfYear, Is.EqualTo(day <= 30 ? VillageHalfYear.Winter : VillageHalfYear.Summer));
                }
            }
            Assert.That(day, Is.EqualTo(61));
            Assert.That(calendar.DaysPerYear, Is.EqualTo(60));
            Assert.That(calendar.DateAt(day).Title, Is.EqualTo("2년 사윈 1일"));
        }

        [TestCase(VillageSeason.Samhain, 1)]
        [TestCase(VillageSeason.Imbolc, 16)]
        [TestCase(VillageSeason.Beltane, 31)]
        [TestCase(VillageSeason.Lughnasadh, 46)]
        public void FestivalsStartEachQuarterAndLastThreeDays(VillageSeason season, int start)
        {
            var calendar = new SeasonalCalendarRules();
            Assert.That(calendar.SeasonStart(1, season), Is.EqualTo(start));
            Assert.That(calendar.SeasonStart(2, season), Is.EqualTo(start + 60));
            for (int i = 0; i < SeasonalCalendarRules.DaysInSeason(season); i++)
            {
                var date = calendar.DateAt(start + i);
                Assert.That(date.Season, Is.EqualTo(season));
                Assert.That(date.DayOfSeason, Is.EqualTo(i + 1));
                Assert.That(date.IsFestival, Is.EqualTo(i < 3));
                Assert.That(date.Festival, Is.EqualTo(i < 3 ? (FestivalPhase)(i + 1) : FestivalPhase.None));
                Assert.That(calendar.StockTarget(start + i, 5), Is.EqualTo(i < 3 || i >= 12 ? 10 : 5));
            }
        }

        [Test]
        public void AuthoredStartingSeasonAndDaySetAStableCalendarOffset()
        {
            var calendar = new SeasonalCalendarRules { startingSeason = VillageSeason.Imbolc, startingDayOfSeason = 2 };
            var date = calendar.DateAt(1);
            Assert.That(date.Month, Is.EqualTo(1));
            Assert.That(date.DayOfMonth, Is.EqualTo(17));
            Assert.That(date.DayOfFortnight, Is.EqualTo(2));
            Assert.That(calendar.MonthStart(1, 1), Is.EqualTo(-15));
            Assert.That(calendar.DateAt(calendar.MonthStart(2, 1)).Title, Is.EqualTo("2년 사윈 1일"));
        }

        [TestCase(VillageSeason.Samhain, 8)]
        [TestCase(VillageSeason.Imbolc, 1)]
        [TestCase(VillageSeason.Beltane, 10)]
        [TestCase(VillageSeason.Lughnasadh, 15)]
        public void JournalFortnightsRoundTripWorldDaysAcrossYearBoundaries(VillageSeason start, int firstDay)
        {
            var calendar = new SeasonalCalendarRules { startingSeason = start, startingDayOfSeason = firstDay };
            var today = calendar.DateAt(1);
            Assert.That(calendar.SeasonStart(today.Year, today.Season), Is.EqualTo(2 - firstDay));
            Assert.That(VillageDate.InFortnight(-1, 1).Title, Is.EqualTo("1년 사윈 1일"));
            for (int day = 1; day <= calendar.DaysPerYear * 2; ++day)
            {
                var date = calendar.DateAt(day);
                var selected = VillageDate.InFortnight(date.FortnightIndex, date.DayOfFortnight);
                Assert.That(selected.Title, Is.EqualTo(date.Title));
                Assert.That(calendar.SeasonStart(selected.Year, selected.Season) + selected.DayOfFortnight - 1, Is.EqualTo(day));
                var next = VillageDate.InFortnight(date.FortnightIndex + 1, date.DayOfFortnight);
                Assert.That(next.Title, Is.EqualTo(calendar.DateAt(day + SeasonalCalendarRules.BrightDays).Title));
            }
        }

        [Test]
        public void FortnightWorkAndRestMasksRestartInBothHalvesOfEveryMonth()
        {
            var calendar = new SeasonalCalendarRules();
            for (int day = 1; day <= calendar.DaysPerYear; day++)
            {
                var date = calendar.DateAt(day);
                var mask = VillageCalendar.FortnightDay(date);
                Assert.That((mask & VillageFortnightDays.Workdays) != 0, Is.EqualTo(date.DayOfFortnight <= 10));
                Assert.That((mask & VillageFortnightDays.RestDays) != 0, Is.EqualTo(date.DayOfFortnight > 10));
                Assert.That(VillageCalendar.MatchesFortnight(date, VillageFortnights.Bright), Is.EqualTo(date.Fortnight == VillageFortnight.Bright));
            }
            Assert.That(VillageCalendar.ResolveFortnightDays(0, 127), Is.EqualTo(VillageFortnightDays.All));
            Assert.That(VillageCalendar.ResolveFortnightDays(0, 31), Is.EqualTo(VillageFortnightDays.Workdays));
            Assert.That(VillageCalendar.ResolveFortnightDays(0, 96), Is.EqualTo(VillageFortnightDays.RestDays));
        }

        [Test]
        public void ClockIsContinuousAtMidnightAndNinePmChangesDate()
        {
            Assert.That(VillageCalendar.Clock(1, 1439) + 1d, Is.EqualTo(VillageCalendar.Clock(1, 0)));
            Assert.That(VillageCalendar.Clock(1, 1259) + 1d, Is.EqualTo(VillageCalendar.Clock(2, 1260)));
            VillageCalendar.FromClock(VillageCalendar.Clock(1, 1439) + 1d, out int day, out float minute);
            Assert.That(day, Is.EqualTo(1));
            Assert.That(minute, Is.Zero);
            VillageCalendar.FromClock(VillageCalendar.Clock(1, 1259) + 1d, out day, out minute);
            Assert.That(day, Is.EqualTo(2));
            Assert.That(minute, Is.EqualTo(1260));
        }

        [Test]
        public void OvernightScheduleUsesTheDateItStartedOn()
        {
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 420, 1320, 480, out int entered), Is.True);
            Assert.That(entered, Is.EqualTo(6));
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 420, 1200, 480, out entered), Is.True);
            Assert.That(entered, Is.EqualTo(5));
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 480, 1200, 480, out _), Is.False);
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 1290, 1200, 1320, out entered), Is.True);
            Assert.That(entered, Is.EqualTo(5));
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 1320, 1200, 1320, out _), Is.False);
            Assert.That(VillageCalendar.TryGetScheduleStart(6, 1110, 0, 1440, out entered, out double started), Is.True);
            Assert.That(entered, Is.EqualTo(6));
            Assert.That(started, Is.EqualTo(VillageCalendar.DayStart(6)));
        }

        [Test]
        public void StayingAwakeAcrossNinePmAndMidnightDoesNotCollapseOrRecoverHealth()
        {
            var rules = new VillageRules { InitialMinute = 1259, MinutesPerSecond = 1f };
            rules.Nutrition.nourishmentLossPerHour = 0f;
            var state = new VillageState(rules);
            Assert.That(state.TakeHit(20), Is.EqualTo(20));
            state.SpendWorkStamina(15d);
            Assert.That(state.Stamina, Is.EqualTo(85d));
            double stamina = state.Stamina;
            Assert.That(state.WillAdvanceDay(1f, false), Is.True);
            Assert.That(state.AdvanceTime(1f), Is.False);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Minute, Is.EqualTo(1260f));
            Assert.That(state.AdvanceTime(180f), Is.False);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Minute, Is.Zero);
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 20));
            Assert.That(state.Stamina, Is.EqualTo(stamina));
            Assert.That(state.LastRestWasCollapse, Is.False);
            Assert.That(state.LifeMinutes, Is.EqualTo(181d));
            Assert.That(state.AdvanceTime(1260f), Is.False);
            Assert.That(state.Day, Is.EqualTo(3));
            Assert.That(state.Minute, Is.EqualTo(1260f));
        }

        [Test]
        public void OvernightSleepWakesTheCharacterOnTheSameDateAndTrueInjuryStillCausesCollapse()
        {
            var rules = new VillageRules { InitialMinute = 1320, MinutesPerSecond = 1f };
            var state = new VillageState(rules);
            Assert.That(state.TrySleep(false), Is.True);
            Assert.That(state.Day, Is.EqualTo(1));
            Assert.That(state.Minute, Is.EqualTo(360f));
            Assert.That(state.LifeMinutes, Is.EqualTo(480d));
            Assert.That(state.LastRestWasCollapse, Is.False);
            state.AdvanceTime(960f);
            Assert.That(state.Day, Is.EqualTo(2));
            state.TakeHit(state.Health);
            Assert.That(state.AdvanceTime(0f), Is.True);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Minute, Is.EqualTo(360f));
            Assert.That(state.LastRestWasCollapse, Is.True);
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit));
        }

        [Test]
        public void JobsAndMealsKeepTheirActualStartingDateAcrossNinePmAndReload()
        {
            var rules = PrototypeTestContent.Rules();
            rules.InitialMinute = 1230;
            rules.MinutesPerSecond = 1f;
            rules.JobStart = rules.Nutrition.dinnerMinute = 1200;
            rules.JobEnd = 1320;
            var state = new VillageState(rules);
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.NpcMealDue, Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Bread, 1), Is.True);
            Assert.That(state.TryEatBread(), Is.True);
            Assert.That(state.AdvanceTime(31f), Is.False);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Job, Is.EqualTo(JobStatus.Active));
            Assert.That(state.LastJobDay, Is.EqualTo(1));
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.Job, Is.EqualTo(JobStatus.Active));
            Assert.That(state.NpcMealDue, Is.False);
            Assert.That(state.Inventory.TryAdd(ItemIds.Potato, state.JobRequirement), Is.True);
            Assert.That(state.TryDeliverJob(), Is.True);
            Assert.That(state.TryAcceptJob(), Is.False);
            Assert.That(state.AdvanceTime(1379f), Is.False);
            Assert.That(state.TryAcceptJob(), Is.True);
            Assert.That(state.AdvanceTime(120f), Is.False);
            Assert.That(state.Job, Is.EqualTo(JobStatus.Failed));
        }

        [TestCase(1200f)]
        [TestCase(1320f)]
        public void CurrentCampaignPreservesTheDateDeadlineAndLegendAge(float civilMinute)
        {
            var rules = new VillageRules();
            var sites = new Dictionary<string, string>();
            var saved = new VillageCampaign(rules, sites, 0f, 0f).Export();
            saved.world.day = 8;
            saved.world.minute = civilMinute;
            double clock = saved.world.Clock;
            saved.deadline = clock + 720d;
            saved.world.legend.founders = new[] { new LegendFounder { player = "founder", name = "worker", era = 1, life = 1, recordedAt = clock - 1440d } };
            var restored = new VillageCampaign(rules, sites, 0f, 0f, saved);
            Assert.That(restored.World.day, Is.EqualTo(8));
            Assert.That(restored.World.minute, Is.EqualTo(civilMinute));
            Assert.That(restored.Export().deadline - restored.World.Clock, Is.EqualTo(720d));
            Assert.That(restored.World.Clock - restored.World.legend.founders[0].recordedAt, Is.EqualTo(1440d));
        }

        [TestCase(0, "AM 12:00", "00:00")]
        [TestCase(460, "AM 07:40", "07:40")]
        [TestCase(720, "PM 12:00", "12:00")]
        [TestCase(1000, "PM 04:40", "16:40")]
        [TestCase(1260, "PM 09:00", "21:00")]
        [TestCase(1440, "AM 12:00", "00:00")]
        public void BothClockFormatsRepresentTheSameCivilTime(int minute, string twelve, string twentyFour)
        {
            Assert.That(VillageCalendar.FormatTime(minute, use24Hours: false), Is.EqualTo(twelve));
            Assert.That(VillageCalendar.FormatTime(minute, use24Hours: true), Is.EqualTo(twentyFour));
        }

        [Test]
        public void EventsUseTheirDatesAndCanRepeat()
        {
            Assert.That(VillageCalendar.IsEventDay(3, 4, 2, 15), Is.False);
            Assert.That(VillageCalendar.IsEventDay(4, 4, 2, 15), Is.True);
            Assert.That(VillageCalendar.IsEventDay(5, 4, 2, 15), Is.True);
            Assert.That(VillageCalendar.IsEventDay(6, 4, 2, 15), Is.False);
            Assert.That(VillageCalendar.IsEventDay(19, 4, 2, 15), Is.True);
            Assert.That(VillageCalendar.IsEventDay(19, 4, 2, 0), Is.False);
        }
    }
}
