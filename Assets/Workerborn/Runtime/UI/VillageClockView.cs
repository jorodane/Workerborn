using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed class VillageClockView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text dateText;
        [SerializeField] private TMP_Text weatherText;
        private VillagePrototype game;
        private int shownDay, shownMinute = -1;
        private bool showingTimeless;
        private CalendarGlyph moon, clockFace, weatherIcon;

        internal static string TimeLabel(int minute) => $"{minute / 60:00}:{minute % 60:00}";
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
                moon = AddGlyph(dateText, CalendarGlyph.Kind.Moon);
                clockFace = AddGlyph(timeText, CalendarGlyph.Kind.Clock);
                weatherIcon = AddGlyph(weatherText, CalendarGlyph.Kind.Weather);
            }
            LateUpdate();
        }

        private static CalendarGlyph AddGlyph(TMP_Text label, CalendarGlyph.Kind kind)
        {
            var rect = VillageUiElements.Rect(kind.ToString(), label.rectTransform, 0f, 0f, 24f, 24f);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, .5f);
            rect.pivot = new Vector2(0f, .5f);
            rect.anchoredPosition = Vector2.zero;
            var icon = VillageUiElements.AddGraphic<CalendarGlyph>(rect);
            icon.Configure(kind);
            rect.gameObject.AddComponent<UiHoverHint>();
            label.margin = new Vector4(28f, label.margin.y, label.margin.z, label.margin.w);
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = Mathf.Max(13f, label.fontSize);
            return icon;
        }

        private void OnEnable() => LateUpdate();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (game != null && !game.InRebirthZone && eventData.button == PointerEventData.InputButton.Left)
                game.Hud.ToggleWindow("calendar");
        }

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
                    moon.gameObject.SetActive(false);
                    clockFace.gameObject.SetActive(false);
                    weatherIcon.gameObject.SetActive(false);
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
            }
            var state = game.State;
            int minute = Mathf.FloorToInt(state.Minute / 10f) * 10;
            if (shownMinute != minute || shownDay != state.Day)
            {
                shownMinute = minute;
                timeText.text = TimeLabel(minute);
                weatherText.text = $"{state.OutdoorTemperature:0.#}°C";
                weatherIcon.Weather(game.WeatherName);
                weatherIcon.GetComponent<UiHoverHint>().Text = $"{game.WeatherName} · {state.OutdoorTemperature:0.#}°C";
                clockFace.Clock((float)(VillageCalendar.DayOffset(state.Minute) / VillageCalendar.MinutesPerDay));
                clockFace.GetComponent<UiHoverHint>().Text = $"{timeText.text} · 하루는 저녁 18시에 시작해요.";
            }
            if (shownDay != state.Day)
            {
                shownDay = state.Day;
                var date = state.Date;
                dateText.text = $"{date.SeasonName} {date.DayOfSeason}일";
                moon.Moon(date);
                moon.GetComponent<UiHoverHint>().Text = $"{date.Title} · {date.FortnightName}" +
                    (date.IsFestival ? "\n" + date.FestivalName : "");
            }
        }
    }
}
