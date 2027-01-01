using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class VillageClockView : MonoBehaviour
    {
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text dateText;
        [SerializeField] private TMP_Text weatherText;
        private VillagePrototype game;
        private string shownWeather;
        private float shownTemperature = float.NaN;
        private int shownDay, shownMinute = -1;
        private bool shown24Hour, shownFahrenheit;
        private bool showingTimeless;
        private CalendarGlyph moon, clockFace, weatherIcon, temperatureGauge;

        internal static string TimeLabel(int minute) => VillageCalendar.FormatTime(minute, SettingsWindowView.Use24HourClock);
        internal static string DateLabel(SeasonalCalendarRules calendar, int day)
        {
            var date = calendar.DateAt(day);
            return date.Title;
        }

        internal void Bind(VillagePrototype owner)
        {
            game = owner;
            if (moon == null)
            {
                var root = (RectTransform)transform;
                bool wide = root.rect.width >= 200f;
                if (wide)
                {
                    VillageUiElements.Place(timeText.rectTransform, 4f, 2f, 113f, 33f);
                    VillageUiElements.Place(dateText.rectTransform, 121f, 2f, 97f, 33f);
                    VillageUiElements.Place(weatherText.rectTransform, 4f, 37f, 93f, 24f);
                }
                timeText.raycastTarget = dateText.raycastTarget = weatherText.raycastTarget = true;
                moon = AddGlyph(dateText, CalendarGlyph.Kind.Moon, 24f);
                clockFace = AddGlyph(timeText, CalendarGlyph.Kind.Clock, wide ? 32f : timeText.rectTransform.rect.height,
                    keepTitleSizing: !wide);
                weatherIcon = AddGlyph(weatherText, CalendarGlyph.Kind.Weather, 22f);
                var gauge = VillageUiElements.Rect("Temperature", root, wide ? 106f : weatherText.rectTransform.anchoredPosition.x,
                    wide ? 44f : 102f, wide ? 108f : weatherText.rectTransform.rect.width, 17f);
                temperatureGauge = VillageUiElements.AddGraphic<CalendarGlyph>(gauge);
                temperatureGauge.Configure(CalendarGlyph.Kind.Temperature);
                gauge.gameObject.AddComponent<UiHoverHint>();
            }
            LateUpdate();
        }

        private static CalendarGlyph AddGlyph(TMP_Text label, CalendarGlyph.Kind kind, float size, bool keepTitleSizing = false)
        {
            var rect = VillageUiElements.Rect(kind.ToString(), label.rectTransform, 0f, 0f, size, size);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, .5f);
            rect.pivot = new Vector2(0f, .5f);
            rect.anchoredPosition = Vector2.zero;
            var icon = VillageUiElements.AddGraphic<CalendarGlyph>(rect);
            icon.Configure(kind);
            rect.gameObject.AddComponent<UiHoverHint>();
            label.margin = new Vector4(size + 4f, label.margin.y, label.margin.z, label.margin.w);
            if (!keepTitleSizing)
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 9f;
                label.fontSizeMax = Mathf.Max(13f, label.fontSize);
            }
            return icon;
        }

        private void OnEnable() => LateUpdate();

        private void LateUpdate()
        {
            if (game == null)
                return;
            if (game.InRebirthZone)
            {
                if (!showingTimeless)
                {
                    showingTimeless = true;
                    timeText.text = "00:00";
                    dateText.text = "알 수 없음";
                    weatherText.text = "";
                    TrailArt.Hint(timeText, null);
                    TrailArt.Hint(dateText, null);
                    TrailArt.Hint(weatherText, null);
                    moon.gameObject.SetActive(false);
                    clockFace.gameObject.SetActive(false);
                    weatherIcon.gameObject.SetActive(false);
                    temperatureGauge.gameObject.SetActive(false);
                }
                return;
            }
            if (showingTimeless)
            {
                showingTimeless = false;
                shownDay = 0;
                shownMinute = -1;
                moon.gameObject.SetActive(true);
                clockFace.gameObject.SetActive(true);
                weatherIcon.gameObject.SetActive(true);
                temperatureGauge.gameObject.SetActive(true);
            }
            var state = game.State;
            int minute = Mathf.FloorToInt(state.Minute / 10f) * 10;
            bool use24Hour = SettingsWindowView.Use24HourClock;
            clockFace.Clock(state.Minute);
            float temperature = game.TemperatureAt(game.Worker.StandingPosition);
            string weather = game.WeatherName;
            if (shownWeather != weather || shownTemperature != temperature || shownMinute != minute || shownDay != state.Day || shown24Hour != use24Hour ||
                shownFahrenheit != TitleSettingsView.UseFahrenheit)
            {
                shownTemperature = temperature;
                shownMinute = minute;
                shown24Hour = use24Hour;
                shownFahrenheit = TitleSettingsView.UseFahrenheit;
                timeText.text = TimeLabel(minute);
                weatherText.text = TitleSettingsView.Temperature(temperature);
                shownWeather = weather;
                weatherIcon.Weather(weather, minute < 360 || minute >= 1080);
                string conditions = $"{weather} · {TitleSettingsView.Temperature(temperature)}";
                TrailArt.Hint(weatherIcon, conditions);
                TrailArt.Hint(weatherText, conditions);
                var needs = state.Rules.Needs;
                temperatureGauge.Temperature(temperature, needs.comfortLow, needs.comfortHigh);
                temperatureGauge.GetComponent<UiHoverHint>().Text = $"추움 ↔ 더움 · {TitleSettingsView.Temperature(temperature)}";
                string time = $"{timeText.text} · 하루는 {TimeLabel(VillageCalendar.DayStartMinute)}에 시작한다.";
                TrailArt.Hint(clockFace, time);
                TrailArt.Hint(timeText, time);
            }
            if (shownDay != state.Day)
            {
                shownDay = state.Day;
                var date = state.Date;
                dateText.text = $"{date.SeasonName} {date.DayOfSeason}일";
                moon.Moon(date);
                string day = $"{date.Title} · {date.FortnightName}" + (date.IsFestival ? "\n" + date.FestivalName : "");
                TrailArt.Hint(moon, day);
                TrailArt.Hint(dateText, day);
            }
        }
    }
}
