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
        private int month;
        private float nextRefresh;

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var navigation = new GameObject("Month navigation", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            navigation.transform.SetParent(choices, false);
            var layout = navigation.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 7f;
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            navigation.GetComponent<LayoutElement>().preferredHeight = 34f;
            AddButton("이전 달", () => Move(-1));
            AddButton("오늘", Today);
            AddButton("다음 달", () => Move(1));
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
            text.enableAutoSizing = false;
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
            year = date.Year; month = date.Month;
            Refresh();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void Move(int delta)
        {
            int index = Mathf.Max(0, (year - 1) * SeasonalCalendarRules.MonthsPerYear + month - 1 + delta);
            year = index / SeasonalCalendarRules.MonthsPerYear + 1;
            month = index % SeasonalCalendarRules.MonthsPerYear + 1;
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
            var shown = new VillageDate(year, month, 1);
            var today = s.Date;
            heading.text = $"{year}년 {month}월 · {shown.SeasonName} ({shown.HalfYearName} 반년)";
            status.text = $"오늘: {today.Title} · {s.OutdoorTemperature:0.#}°C";
            int start = calendar.MonthStart(year, month);
            int length = SeasonalCalendarRules.DaysInMonth(month);
            var text = new StringBuilder();
            var events = new List<string>();
            AppendFortnight(1, SeasonalCalendarRules.BrightDays, "밝은 보름");
            text.AppendLine().AppendLine();
            AppendFortnight(SeasonalCalendarRules.BrightDays + 1, length, "어두운 보름");
            grid.text = text.ToString();
            grid.GetComponent<LayoutElement>().preferredHeight = grid.GetPreferredValues(grid.text).y + 6f;

            void AppendFortnight(int first, int last, string label)
            {
                bool festival = first == 1 && shown.IsFestival;
                text.Append("<color=#A3D6EE><b>").Append(label).Append("</b></color>");
                if (festival)
                    text.Append("  <size=85%><color=#F2C96B>").Append(shown.SeasonName).Append(" 축제</color></size>");
                text.Append("\n<mspace=1em>");
                for (int day = first; day <= last; day++)
                {
                    bool marked = festival;
                    foreach (var entry in Game.Settings.CalendarEvents)
                        if (entry != null && start + day - 1 > 0 && entry.OccursOn(start + day - 1, calendar))
                        {
                            marked = true;
                            if (!events.Contains(entry.Title))
                                events.Add(entry.Title);
                        }
                    int local = day - first + 1;
                    if (today.Year == year && today.Month == month && today.DayOfMonth == day)
                        text.Append($"<color=#F2C96B><b>{local:00}</b></color>");
                    else
                        text.Append(marked ? $"<color=#85CAED>{local:00}</color>" : local.ToString("00"));
                    if (day != last)
                        text.Append(local % 5 == 0 ? "\n" : "  ");
                }
                text.Append("</mspace>");
            }

            s.ReadNeeds(needs);
            text.Clear().AppendLine($"이 달의 평균 기온  {calendar.MeanTemperature(shown.Season):0.#}°C").AppendLine().AppendLine("현재 욕구");
            foreach (var need in needs)
            {
                string line = $"{need.Rule.title}  {need.Satisfaction:P0}";
                text.AppendLine(need.Satisfaction < need.Rule.complainBelow ? $"<color=#F1AB89>{line}</color>" : line);
            }
            if (events.Count > 0)
            {
                text.AppendLine().AppendLine("이 달의 일정");
                foreach (string calendarEvent in events)
                    text.AppendLine("<color=#85CAED>" + calendarEvent + "</color>");
            }
            needsText.text = text.ToString().TrimEnd();
            needsText.GetComponent<LayoutElement>().preferredHeight = needsText.GetPreferredValues(needsText.text).y + 6f;
        }
    }
}
