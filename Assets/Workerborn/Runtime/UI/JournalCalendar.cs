using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // The world can start partway through a fortnight. Use calendar positions
    // for browsing and translate only real dates to world days for saved events.
    internal sealed class JournalCalendar
    {
        private sealed class Cell
        {
            internal Image Background, Story, Event;
            internal TMP_Text Number;
            internal CalendarGlyph Festival;
            internal UiHoverHint Hint;
            internal RectTransform Selection;
        }

        private const int Length = SeasonalCalendarRules.BrightDays;
        private readonly VillagePrototype game;
        private readonly Action changed;
        private readonly RectTransform root;
        private readonly Cell[] cells = new Cell[Length];
        private readonly TMP_Text heading, dateLabel;
        private readonly Button previous;
        private int cycle, index;
        private int focusedToday;
        internal int SelectedDay { get; private set; }
        internal string Schedule { get; private set; }
        internal string DateTitle { get; private set; }
        internal bool Visible => root.gameObject.activeSelf;

        internal JournalCalendar(VillagePrototype game, TMP_Text style, Transform parent, Action changed)
        {
            this.game = game;
            this.changed = changed;
            root = Rect("Fortnight", parent, 12, 60, 448, 286);
            previous = Make("Previous cycle", "‹", 0, 0, 44, () => Move(-1));
            Make("Next cycle", "›", 404, 0, 44, () => Move(1));
            heading = Label("Fortnight heading", root, style, 46, 0, 356, 36, 22, TrailArt.Ink, TextAlignmentOptions.Center);
            for (int i = 0; i < Length; ++i)
            {
                int slot = i;
                var back = Panel("Date " + (i + 1), root, i % 5 * 90, 46 + i / 5 * 64, 86, 60, Color.white);
                var button = back.gameObject.AddComponent<Button>();
                button.targetGraphic = back;
                VillageWindowView.DisableButtonSelection(button);
                button.onClick.AddListener(() => { index = slot; changed(); });
                var glyph = AddGraphic<CalendarGlyph>(Rect("Festival icon", back.transform, 54, 6, 24, 24));
                glyph.Configure(CalendarGlyph.Kind.Festival);
                glyph.raycastTarget = false;
                cells[i] = new Cell
                {
                    Background = back,
                    Number = Label("Day", back.transform, style, 9, 3, 40, 32, 21, Color.white, TextAlignmentOptions.Left),
                    Festival = glyph,
                    Story = TrailArt.Icon(back.transform, "Journal", 54, 32, 23),
                    Event = TrailArt.Icon(back.transform, "Star", 9, 36, 16),
                    Hint = back.gameObject.AddComponent<UiHoverHint>(),
                    Selection = TrailArt.Border(back.transform, TrailArt.Gold, 2)
                };
            }
            dateLabel = Label("Selected date", root, style, 0, 242, 330, 34, 18, TrailArt.Ink, TextAlignmentOptions.Left);
            Make("Today", "오늘", 358, 241, 88, () => { Today(); changed(); });
            Today();

            Button Make(string name, string text, float x, float y, float width, Action click)
            {
                var view = VillageUiElements.Button(game.Hud, root, name, x, y, width, 36);
                view.Bind(text, click);
                return view.GetComponent<Button>();
            }
        }

        internal void SetVisible(bool visible) => root.gameObject.SetActive(visible);

        internal void Today()
        {
            var date = game.State.Date;
            cycle = date.FortnightIndex;
            index = date.DayOfSeason - 1;
            focusedToday = game.State.Day;
        }

        private void Move(int delta)
        {
            cycle = Math.Max(0, cycle + delta);
            index = 0;
            changed();
        }

        internal void Refresh(HashSet<int> recorded)
        {
            var state = game.State;
            if (SelectedDay == focusedToday && focusedToday != state.Day) Today();
            focusedToday = state.Day;
            var calendar = state.Rules.Calendar;
            var selected = VillageDate.InFortnight(cycle, index + 1);
            int start = calendar.SeasonStart(selected.Year, selected.Season);
            SelectedDay = start + index;
            previous.interactable = cycle > 0;
            heading.text = selected.FortnightName + " · " + selected.SeasonName;
            DateTitle = selected.Title;
            dateLabel.text = DateTitle + (SelectedDay == state.Day ? "  ·  오늘" : "");
            for (int i = 0; i < cells.Length; i++)
            {
                int day = start + i;
                var date = VillageDate.InFortnight(cycle, i + 1);
                var cell = cells[i];
                bool today = day == state.Day;
                cell.Number.text = (i + 1).ToString();
                cell.Number.color = today ? TrailArt.Gold : Color.white;
                cell.Background.color = today ? new Color32(39, 107, 99, 255) : new Color32(35, 59, 65, 255);
                cell.Selection.gameObject.SetActive(i == index);
                cell.Festival.gameObject.SetActive(date.IsFestival);
                if (date.IsFestival) cell.Festival.Festival(date.Festival);
                cell.Story.enabled = recorded.Contains(day);
                var lines = new StringBuilder();
                if (date.IsFestival) lines.AppendLine(date.FestivalName);
                bool special = false;
                foreach (var entry in game.Settings.CalendarEvents)
                {
                    if (entry == null || !entry.OccursOn(day, calendar) || entry.Title == date.FestivalName) continue;
                    special = true;
                    lines.AppendLine(entry.Title);
                }
                if (day > 0 && calendar.IsFestivalDemandDay(day))
                {
                    special = true;
                    lines.AppendLine("축제 준비 물품 수요 증가");
                }
                cell.Event.enabled = special;
                if (i == index) Schedule = lines.ToString().TrimEnd();
                if (cell.Story.enabled) lines.AppendLine("세계 일지 기록");
                cell.Hint.Text = (date.Title + "\n" + lines).TrimEnd();
            }
        }
    }
}
