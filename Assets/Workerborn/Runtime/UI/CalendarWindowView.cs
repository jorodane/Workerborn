using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class CalendarWindowView : VillageWindowView
    {
        [SerializeField] private TMP_Text heading;
        [SerializeField] private TMP_Text status;
        [SerializeField] private RectTransform choices;
        [SerializeField] private ScrollRect scroll;
        private TMP_Text grid, needsText;
        private readonly List<CharacterNeed> needs = new List<CharacterNeed>();
        private int year;
        private VillageSeason season;
        private float nextRefresh;
        private static readonly string[] Weekdays = { "월", "화", "수", "목", "금", "토", "일" };

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var navigation = new GameObject("Season navigation", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            navigation.transform.SetParent(choices, false);
            var layout = navigation.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 7f;
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            navigation.GetComponent<LayoutElement>().preferredHeight = 34f;
            AddButton("이전 계절", () => Move(-1));
            AddButton("오늘", Today);
            AddButton("다음 계절", () => Move(1));
            grid = Text("Calendar dates", 22f, TextAlignmentOptions.Center);
            needsText = Text("Current needs", 17f, TextAlignmentOptions.TopLeft);
            Today();

            void AddButton(string name, System.Action action)
            {
                var button = Instantiate(Hud.Library.ActionButton, navigation.transform);
                button.Bind(name, action);
                DisableButtonSelection(button.GetComponent<Button>());
            }
        }

        private TMP_Text Text(string name, float size, TextAlignmentOptions alignment)
        {
            var text = Instantiate(status, choices);
            text.name = name;
            text.gameObject.SetActive(true);
            text.fontSize = size;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.enableWordWrapping = false;
            text.gameObject.AddComponent<LayoutElement>();
            return text;
        }

        private void Today()
        {
            var date = Game.State.Date;
            year = date.Year; season = date.Season;
            Refresh();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void Move(int delta)
        {
            int index = Mathf.Max(0, (year - 1) * 4 + (int)season + delta);
            year = index / 4 + 1;
            season = (VillageSeason)(index % 4);
            Refresh();
        }

        private void Update()
        {
            if (IsOpen && Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + .5f;
                Refresh();
            }
        }

        public override void Refresh()
        {
            if (Game == null || year < 1 || grid == null)
                return;
            var s = Game.State;
            var calendar = s.Rules.Calendar;
            var shown = new VillageDate(year, season, 1, 0);
            var today = s.Date;
            heading.text = $"{year}년 {shown.SeasonName}";
            status.text = $"오늘 {today.Title} · {s.OutdoorTemperature:0.#}°C  /  계절 평균 {calendar.MeanTemperature(season):0.#}°C";
            int start = calendar.SeasonStart(year, season);
            int firstWeekday = (int)(((long)start - 1) % 7 + 7) % 7;
            var text = new StringBuilder("<mspace=1.15em><color=#A3D6EE>");
            var events = new HashSet<string>();
            foreach (var weekday in Weekdays)
                text.Append(weekday).Append(" ");
            text.Append("</color>\n");
            int cells = (firstWeekday + calendar.DaysPerSeason + 6) / 7 * 7;
            for (int cell = 0; cell < cells; cell++)
            {
                int day = cell - firstWeekday + 1;
                if (day < 1 || day > calendar.DaysPerSeason)
                    text.Append("  ");
                else
                {
                    bool marked = false;
                    foreach (var entry in Game.Settings.CalendarEvents)
                        if (entry != null && start + day - 1 > 0 && entry.OccursOn(start + day - 1, calendar))
                        {
                            marked = true;
                            events.Add(entry.Title);
                        }
                    if (today.Year == year && today.Season == season && today.DayOfSeason == day)
                        text.Append($"<color=#F2C96B><b>{day:00}</b></color>");
                    else
                        text.Append(marked ? $"<color=#85CAED>{day:00}</color>" : day.ToString("00"));
                }
                if (cell % 7 == 6 && cell + 1 < cells)
                    text.Append('\n');
            }
            text.Append("</mspace>");
            grid.text = text.ToString();
            grid.GetComponent<LayoutElement>().preferredHeight = 32f + (cells / 7 + 1) * 30f;
            s.ReadNeeds(needs);
            text.Clear().AppendLine("현재 욕구");
            foreach (var need in needs)
            {
                string line = $"{need.Rule.title}  {need.Satisfaction:P0}";
                text.AppendLine(need.Satisfaction < need.Rule.complainBelow ? $"<color=#F1AB89>{line}</color>" : line);
            }
            if (events.Count > 0)
            {
                text.AppendLine().AppendLine("이 계절의 일정");
                foreach (string calendarEvent in events)
                    text.AppendLine("<color=#85CAED>" + calendarEvent + "</color>");
            }
            needsText.text = text.ToString().TrimEnd();
            needsText.GetComponent<LayoutElement>().preferredHeight = 27f + needs.Count * 23f + (events.Count > 0 ? 46f + events.Count * 23f : 0f);
        }
    }
}
