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
        private static readonly string[] Weekdays = { "월요일", "화요일", "수요일", "목요일", "금요일", "토요일", "일요일" };
        private VillagePrototype game;
        private int shownDay, shownMinute = -1;
        private bool showingTimeless;

        internal static string TimeLabel(int minute) => $"{minute / 60:00}:{minute % 60:00}";
        internal static string DateLabel(int day) => $"{day}일 · {Weekdays[VillageCalendar.WeekdayIndex(day)]}";

        internal void Bind(VillagePrototype owner)
        {
            game = owner;
            LateUpdate();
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
                }
                return;
            }
            if (showingTimeless)
            {
                showingTimeless = false;
                shownDay = 0;
                shownMinute = -1;
            }
            var state = game.State;
            int minute = Mathf.FloorToInt(state.Minute / 10f) * 10;
            if (shownMinute != minute || shownDay != state.Day)
            {
                shownMinute = minute;
                timeText.text = TimeLabel(minute);
                weatherText.text = $"{game.WeatherName} · {state.OutdoorTemperature:0.#}°C";
            }
            if (shownDay != state.Day)
            {
                shownDay = state.Day;
                dateText.text = $"{state.Date.Title}\n{Weekdays[state.Date.Weekday]} · 달력";
            }
        }
    }
}
