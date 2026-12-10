using System.Collections.Generic;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class VillageCalendarTests
    {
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
        public void ClockIsContinuousAtMidnightAndSunsetAndOnlySunsetChangesDate()
        {
            Assert.That(VillageCalendar.Clock(1, 1439) + 1d, Is.EqualTo(VillageCalendar.Clock(1, 0)));
            Assert.That(VillageCalendar.Clock(1, 1079) + 1d, Is.EqualTo(VillageCalendar.Clock(2, 1080)));
            VillageCalendar.FromClock(VillageCalendar.Clock(1, 1439) + 1d, out int day, out float minute);
            Assert.That(day, Is.EqualTo(1));
            Assert.That(minute, Is.Zero);
            VillageCalendar.FromClock(VillageCalendar.Clock(1, 1079) + 1d, out day, out minute);
            Assert.That(day, Is.EqualTo(2));
            Assert.That(minute, Is.EqualTo(1080));
        }

        [Test]
        public void OvernightScheduleUsesTheDateItStartedOn()
        {
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 420, 1200, 480, out int entered), Is.True);
            Assert.That(entered, Is.EqualTo(6));
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 480, 1200, 480, out _), Is.False);
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 1110, 1020, 1140, out entered), Is.True);
            Assert.That(entered, Is.EqualTo(5));
            Assert.That(VillageCalendar.TryGetScheduleDay(6, 1140, 1020, 1140, out _), Is.False);
            Assert.That(VillageCalendar.TryGetScheduleStart(6, 1110, 0, 1440, out entered, out double started), Is.True);
            Assert.That(entered, Is.EqualTo(6));
            Assert.That(started, Is.EqualTo(VillageCalendar.DayStart(6)));
        }

        [Test]
        public void StayingAwakeAcrossSunsetAndMidnightDoesNotCollapseOrRecoverHealth()
        {
            var rules = new VillageRules { InitialMinute = 1079, MinutesPerSecond = 1f };
            rules.Nutrition.nourishmentLossPerHour = 0f;
            var state = new VillageState(rules);
            Assert.That(state.TakeHit(20), Is.EqualTo(20));
            Assert.That(state.SpendWorkStamina(15d), Is.True);
            double stamina = state.Stamina;
            Assert.That(state.WillAdvanceDay(1f, false), Is.True);
            Assert.That(state.AdvanceTime(1f), Is.False);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Minute, Is.EqualTo(1080f));
            Assert.That(state.AdvanceTime(360f), Is.False);
            Assert.That(state.Day, Is.EqualTo(2));
            Assert.That(state.Minute, Is.Zero);
            Assert.That(state.Health, Is.EqualTo(state.HealthLimit - 20));
            Assert.That(state.Stamina, Is.EqualTo(stamina));
            Assert.That(state.LastRestWasCollapse, Is.False);
            Assert.That(state.LifeMinutes, Is.EqualTo(361d));
            Assert.That(state.AdvanceTime(1080f), Is.False);
            Assert.That(state.Day, Is.EqualTo(3));
            Assert.That(state.Minute, Is.EqualTo(1080f));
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
        public void JobsAndMealsKeepTheirActualStartingDateAcrossSunsetAndReload()
        {
            var rules = PrototypeTestContent.Rules();
            rules.InitialMinute = 1050;
            rules.MinutesPerSecond = 1f;
            rules.JobStart = rules.Nutrition.dinnerMinute = 1020;
            rules.JobEnd = 1140;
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

        [Test]
        public void LegacySaveMovesItsClockOriginOnceWithoutChangingElapsedTimeOrResources()
        {
            var rules = new VillageRules { InitialMinute = 1080, MinutesPerSecond = 1f };
            var save = new VillageState(rules).Export();
            save.schema = VillageState.StoryJourneySaveSchema;
            save.clockVersion = 0;
            save.day = 4;
            save.minute = 1200f;
            double legacyClock = (save.day - 1) * 1440d + save.minute;
            save.lifeStartedAt = 480;
            save.lifeDay = 4;
            save.nutritionAt = legacyClock;
            save.lastMealAt = legacyClock - 40;
            save.thermalAt = legacyClock - 60;
            save.woodland = new WoodlandSave
            {
                trees = new[] { new TimberTreeSave { id = "tree", productDay = 4, usedSlots = 3, felledDay = 4 } }
            };
            save.facilityStocks = new[] { new FacilityStockSave { id = "fire", consumedThrough = legacyClock - 15 } };
            var resident = new VillageState(rules).Export();
            resident.schema = VillageState.StoryJourneySaveSchema;
            resident.clockVersion = 0;
            resident.day = 4;
            resident.minute = 1200f;
            resident.lifeStartedAt = 600;
            resident.nutritionAt = legacyClock;
            resident.npcLastPaidDay = 4;
            save.characters = new[] { resident };

            var restored = VillageState.Restore(save, rules);
            Assert.That(restored.Day, Is.EqualTo(5));
            Assert.That(restored.Minute, Is.EqualTo(1200f));
            Assert.That(restored.LifeMinutes, Is.EqualTo(legacyClock - 480));
            Assert.That(save.nutritionAt, Is.EqualTo(restored.WorldMinute));
            Assert.That(save.lastMealAt, Is.EqualTo(restored.WorldMinute - 40));
            Assert.That(save.thermalAt, Is.EqualTo(restored.WorldMinute - 60));
            Assert.That(save.woodland.trees[0].productDay, Is.EqualTo(5));
            Assert.That(save.woodland.trees[0].felledDay, Is.EqualTo(5));
            Assert.That(save.woodland.trees[0].usedSlots, Is.EqualTo(3));
            Assert.That(save.facilityStocks[0].consumedThrough, Is.EqualTo(restored.WorldMinute - 15));
            Assert.That(resident.day, Is.EqualTo(5));
            Assert.That(resident.npcLastPaidDay, Is.EqualTo(4));
            Assert.That(VillageState.Restore(resident, rules).LifeMinutes, Is.EqualTo(legacyClock - 600));
            Assert.That(VillageState.Restore(save, rules).WorldMinute, Is.EqualTo(restored.WorldMinute));
            Assert.That(VillageState.Restore(restored.Export(), rules).LifeMinutes, Is.EqualTo(restored.LifeMinutes));
            Assert.That(save.clockVersion, Is.EqualTo(VillageCalendar.ClockVersion));
        }

        [Test]
        public void CampaignMigrationPreservesEraDeadlineAndLegendAge()
        {
            var rules = new VillageRules();
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0f, 0f);
            var saved = campaign.Export();
            saved.world.clockVersion = 0;
            saved.world.day = 8;
            saved.world.minute = 1200f;
            double oldClock = (saved.world.day - 1) * 1440d + saved.world.minute;
            saved.deadline = oldClock + 720d;
            saved.world.legend.founders = new[] { new LegendFounder { player = "founder", name = "worker", era = 1, life = 1, recordedAt = oldClock - 1440d } };
            var restored = new VillageCampaign(rules, new Dictionary<string, string>(), 0f, 0f, saved);
            Assert.That(restored.World.day, Is.EqualTo(9));
            Assert.That(restored.World.minute, Is.EqualTo(1200f));
            Assert.That(restored.Export().deadline - restored.World.Clock, Is.EqualTo(720d));
            Assert.That(restored.World.Clock - restored.World.legend.founders[0].recordedAt, Is.EqualTo(1440d));
            Assert.That(new VillageCampaign(rules, new Dictionary<string, string>(), 0f, 0f, restored.Export()).World.Clock, Is.EqualTo(restored.World.Clock));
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
