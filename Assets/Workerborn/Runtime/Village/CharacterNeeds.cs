using System;
using System.Collections.Generic;

namespace Workerborn
{
    public enum NeedSource { Food, Rest, ThermalComfort, Meal, ItemReserve }

    [Serializable]
    public sealed class CharacterNeedRule
    {
        public string id, title;
        public NeedSource source;
        public VillageSeasons seasons = VillageSeasons.All;
        public int firstSeasonDay = 1, lastSeasonDay;
        public VillageFortnights fortnights = VillageFortnights.All;
        public int firstFortnightDay = 1, lastFortnightDay;
        public int repeatEveryDays;
        public int startMinute, endMinute = 1440;
        public string itemId;
        public int targetStock = 1;
        // Operating inputs may be a communal need rather than each
        // resident keeping a private copy in their bag.
        public bool sharedReserve;
        public float complainBelow = .32f;
        public string remark;

        internal bool IsActive(SeasonalCalendarRules calendar, int day, float minute, out double periodStart)
        {
            periodStart = -1d;
            if (!VillageCalendar.TryGetScheduleStart(day, minute, startMinute, endMinute, out int startDay, out double startedAt))
                return false;
            var date = calendar.DateAt(startDay);
            int first = Math.Max(1, firstSeasonDay);
            if ((seasons & (VillageSeasons)(1 << (int)date.Season)) == 0 || date.DayOfSeason < first ||
                lastSeasonDay > 0 && date.DayOfSeason > lastSeasonDay ||
                !VillageCalendar.MatchesFortnight(date, fortnights) || date.DayOfFortnight < Math.Max(1, firstFortnightDay) ||
                lastFortnightDay > 0 && date.DayOfFortnight > lastFortnightDay ||
                repeatEveryDays > 0 && (date.DayOfSeason - first) % repeatEveryDays != 0)
                return false;
            periodStart = startedAt;
            return true;
        }
    }

    [Serializable]
    public sealed class CharacterNeedsRules
    {
        public float comfortLow = 15f, comfortHigh = 25f;
        public float indoorMinimum = 16f, indoorMaximum = 27f, fireWarmth = 18f;
        public float clothesWarmth = 2.5f, outerwearWarmth = 5f;
        public float thermalChangePerHour = .28f;
        public CharacterNeedRule[] needs =
        {
            new CharacterNeedRule { id = "food", title = "식사", source = NeedSource.Food, complainBelow = .32f, remark = "먹을 게 조금 더 있었으면 좋겠어." },
            new CharacterNeedRule { id = "rest", title = "휴식", source = NeedSource.Rest, complainBelow = .20f, remark = "잠깐 쉴 수 있으면 좋겠는데." },
            new CharacterNeedRule { id = "warmth", title = "온기", source = NeedSource.ThermalComfort,
                seasons = VillageSeasons.Imbolc | VillageSeasons.Lughnasadh | VillageSeasons.Samhain, remark = "몸을 녹일 만한 곳이 있었으면 좋겠어." },
            new CharacterNeedRule { id = "cooling", title = "시원함", source = NeedSource.ThermalComfort,
                seasons = VillageSeasons.Beltane, remark = "조금 시원한 곳에서 쉬고 싶어." },
            new CharacterNeedRule { id = "breakfast", title = "아침 식사", source = NeedSource.Meal,
                startMinute = 480, endMinute = 600, remark = "아직 아침을 먹지 못했어." },
            new CharacterNeedRule { id = "lunch", title = "점심 식사", source = NeedSource.Meal,
                startMinute = 720, endMinute = 840, remark = "슬슬 점심을 먹어야겠어." },
            new CharacterNeedRule { id = "dinner", title = "저녁 식사", source = NeedSource.Meal,
                startMinute = 1080, endMinute = 1200, remark = "저녁거리가 남아 있었으면 좋겠어." },
            new CharacterNeedRule { id = "winter-preparation", title = "월동 준비", source = NeedSource.ItemReserve,
                seasons = VillageSeasons.Samhain, firstSeasonDay = 1, lastSeasonDay = SeasonalCalendarRules.BrightDays, itemId = "firewood",
                targetStock = 3, sharedReserve = true, complainBelow = .2f, remark = "추운 날을 대비할 장작을 마련해 두고 싶어." }
        };
    }

    public readonly struct CharacterNeed
    {
        public readonly CharacterNeedRule Rule;
        public readonly float Satisfaction;
        internal readonly double PeriodStartedAt;
        internal CharacterNeed(CharacterNeedRule rule, float satisfaction, double periodStartedAt = 0d)
        {
            Rule = rule;
            Satisfaction = Math.Clamp(satisfaction, 0f, 1f);
            PeriodStartedAt = periodStartedAt;
        }
    }

    public sealed partial class VillageState
    {
        private readonly Dictionary<string, int> sharedReserveCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private float thermalComfort = 1f;
        private double thermalAt = -1d;
        public float ThermalComfort => thermalComfort;
        public VillageDate Date => Rules.Calendar.DateAt(Day);
        public float OutdoorTemperature => Rules.Calendar.Temperature(Day, Minute);
        internal bool FoodInShortSupply => nourishment <= .33d &&
            !HasEdibleReserve();

        private bool HasEdibleReserve()
        {
            foreach (var entry in Inventory.Entries)
                if (entry.Spec.IsFood && entry.Quantity > 0)
                    return true;
            return false;
        }

        internal void UpdateThermalComfort(float temperature, bool indoors, bool fire)
        {
            double now = WorldMinute;
            double hours = thermalAt < 0d ? 0d : Math.Clamp((now - thermalAt) / 60d, 0d, 24d);
            thermalAt = now;
            if (AwaitingIncarnation || hours <= 0d)
                return;
            float target = ExpectedThermalComfort(temperature, indoors, fire);
            float change = (float)hours * Math.Max(0f, Rules.Needs.thermalChangePerHour);
            thermalComfort += Math.Clamp(target - thermalComfort, -change, change);
        }

        internal void ClearSharedReserves() => sharedReserveCounts.Clear();
        internal void SetSharedReserve(string item, int count) => sharedReserveCounts[item] = Math.Max(0, count);

        internal int PersonalReserveTarget(string item)
        {
            int result = 0;
            foreach (var rule in Rules.Needs.needs ?? Array.Empty<CharacterNeedRule>())
                if (rule != null && rule.source == NeedSource.ItemReserve && !rule.sharedReserve && rule.itemId == item &&
                    rule.IsActive(Rules.Calendar, Day, Minute, out _))
                    result = Math.Max(result, Rules.Calendar.StockTarget(Day, rule.targetStock));
            return result;
        }

        internal float ExpectedThermalComfort(float temperature, bool indoors, bool fire)
        {
            var rules = Rules.Needs;
            float effective = indoors ? Math.Clamp(temperature, rules.indoorMinimum, Math.Max(rules.indoorMinimum, rules.indoorMaximum)) : temperature;
            if (fire)
                effective += rules.fireWarmth;
            // Clothes insulate against cold, while bare skin does not provide
            // the same protection. Never mutate equipment or rendering.
            float insulation = 0f;
            foreach (var slot in new[] { EquipmentSlot.Body, EquipmentSlot.Legs, EquipmentSlot.Feet, EquipmentSlot.Head })
                if (equipment.ContainsKey(slot))
                    insulation += rules.clothesWarmth;
            if (equipment.ContainsKey(EquipmentSlot.Outerwear))
                insulation += rules.outerwearWarmth;
            float low = Math.Min(rules.comfortLow, rules.comfortHigh);
            float high = Math.Max(rules.comfortLow, rules.comfortHigh);
            if (effective < low)
                effective = Math.Min(low, effective + insulation);
            else if (effective > high)
                effective += insulation * .2f;
            float discomfort = Math.Max(low - effective, Math.Max(0f, effective - high));
            return Math.Clamp(1f - discomfort / 20f, 0f, 1f);
        }

        public void ReadNeeds(List<CharacterNeed> results)
        {
            results.Clear();
            if (AwaitingIncarnation)
                return;
            foreach (var rule in Rules.Needs.needs ?? Array.Empty<CharacterNeedRule>())
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.id) || !rule.IsActive(Rules.Calendar, Day, Minute, out double start))
                    continue;
                if (rule.source == NeedSource.ItemReserve && rule.sharedReserve &&
                    !sharedReserveCounts.ContainsKey(rule.itemId ?? ""))
                    continue; // No accepting facility exists yet.
                float value = rule.source switch
                {
                    NeedSource.Food => (float)(nourishment / FedNourishment),
                    NeedSource.Rest => (float)(Stamina / Math.Max(1, StaminaLimit)),
                    NeedSource.ThermalComfort => thermalComfort,
                    NeedSource.Meal => lastMealAt >= start ? 1f : (float)Math.Clamp(1d - (WorldMinute - start) / 60d, 0d, .8d),
                    NeedSource.ItemReserve when ItemCatalog.Contains(rule.itemId) =>
                        (rule.sharedReserve ? sharedReserveCounts[rule.itemId] : Inventory.AvailableCount(rule.itemId)) /
                        (float)Math.Max(1, Rules.Calendar.StockTarget(Day, rule.targetStock)),
                    _ => 1f
                };
                results.Add(new CharacterNeed(rule, value, start));
            }
        }

        internal float? NeedSatisfaction(string id)
        {
            var needs = new List<CharacterNeed>();
            ReadNeeds(needs);
            foreach (var need in needs)
                if (need.Rule.id == id)
                    return need.Satisfaction;
            return null;
        }

        private void RestoreNeedState(CharacterSave save)
        {
            thermalComfort = save.schema >= StoryJourneySaveSchema && float.IsFinite(save.thermalComfort)
                ? Math.Clamp(save.thermalComfort, 0f, 1f) : 1f;
            thermalAt = save.schema >= StoryJourneySaveSchema && double.IsFinite(save.thermalAt)
                ? Math.Clamp(save.thermalAt, -1d, WorldMinute) : WorldMinute;
        }

        private void ResetNeedState()
        {
            thermalComfort = 1f;
            thermalAt = WorldMinute;
        }
    }
}
