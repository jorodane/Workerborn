using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal sealed class WorldProgressView
    {
        private static readonly Color Ink = new(.10f, .18f, .23f);
        private static readonly Color Slate = new(.25f, .33f, .36f);
        private static readonly Color Teal = new(.06f, .39f, .34f);
        private static readonly Color Paper = new(.99f, .94f, .81f);
        private static readonly Color Selected = new(.67f, .86f, .79f);
        private readonly VillagePrototype game;
        private readonly TMP_Text style, empty, status, title, condition, unlocks, rewardHint;
        private readonly RectTransform events, rewards;
        private readonly Transform info, dayInfo;
        private readonly TMP_Text dateTitle, dayText, calendarMode;
        private readonly JournalCalendar calendar;
        private readonly HashSet<int> recordedDays = new();
        private int shownDay = -1;
        private bool rebuild = true;
        private readonly List<(WorldMilestone milestone, Image background, TMP_Text state)> rows = new();
        private readonly List<(Image icon, TMP_Text label, TMP_Text method, TMP_Text state)> rewardRows = new();
        private WorldMilestone selected;

        internal WorldProgressView(VillagePrototype game, TMP_Text style, Transform parent)
        {
            this.game = game;
            this.style = style;
            var list = Panel("Milestones", parent, 0, 0, 472, 574, new Color(.9f, .85f, .73f)).transform;
            Text(list, "Overview", 18, 13, 290, 32, 22).text = "세계 일지";
            var toggle = VillageUiElements.Button(game.Hud, list, "Change journal view", 325, 10, 135, 36);
            toggle.Bind("목록 보기", ToggleMode);
            calendarMode = toggle.GetComponentInChildren<TMP_Text>(true);
            calendar = new JournalCalendar(game, style, list, ChangeDate);
            events = ScrollArea(list, "Events", 12, 346, 448, 216);
            empty = Text(events, "No events", 16, 22, 410, 56, 17);
            empty.text = "아직 기록된 이야기가 없다.";
            dayInfo = Panel("Day overview", parent, 486, 0, 682, 574, Paper).transform;
            TrailArt.Icon(dayInfo, "Journal", 24, 23, 50);
            dateTitle = Text(dayInfo, "Journal date", 90, 23, 564, 50, 26);
            Panel("Divider", dayInfo, 26, 94, 630, 2, new Color(0, 0, 0, .12f), false);
            JournalIllustration.Place(dayInfo, JournalScene.Moon, 26, 343, 630, 204);
            var schedule = ScrollArea(dayInfo, "Daily events", 26, 112, 630, 213);
            dayText = Text(schedule, "Day schedule", 0, 0, 630, 213, 20);
            dayText.alignment = TextAlignmentOptions.TopLeft;
            info = Panel("Milestone details", parent, 486, 0, 682, 574, Paper).transform;
            JournalIllustration.Place(info, JournalScene.Milestone, 428, 20, 228, 78);
            status = Text(info, "Category and state", 26, 18, 388, 28, 17);
            title = Text(info, "Milestone title", 26, 49, 388, 61, 26);
            title.enableAutoSizing = true;
            title.fontSizeMin = 17;
            title.fontSizeMax = 26;
            Panel("Divider", info, 26, 119, 630, 2, new Color(0, 0, 0, .12f), false);
            Text(info, "Condition heading", 26, 135, 628, 26, 17).text = "그날의 기록";
            condition = Text(info, "Condition", 26, 163, 628, 68, 19);
            Text(info, "Unlock heading", 26, 240, 628, 26, 17).text = "변화";
            unlocks = Text(info, "Unlocks", 26, 268, 628, 64, 19);
            var box = Panel("World rewards", info, 18, 346, 646, 210, new Color(.91f, .87f, .74f)).transform;
            Text(box, "Reward heading", 20, 13, 96, 30, 20).text = "보상";
            rewardHint = Text(box, "Reward timing", 112, 12, 514, 34, 15, right: true);
            rewards = ScrollArea(box, "Rewards", 16, 56, 614, 140);
            Refresh();
        }

        private TMP_Text Text(Transform parent, string name, float x, float y, float w, float h, float size, bool right = false)
            => Label(name, parent, style, x, y, w, h, size, Ink,
                right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left, wrap: true);

        private static RectTransform ScrollArea(Transform parent, string name, float x, float y, float width, float height)
        {
            var area = Panel(name, parent, x, y, width, height, Color.clear);
            area.gameObject.AddComponent<RectMask2D>();
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = area.rectTransform;
            scroll.content = Rect(name + " content", area.transform, 0, 0, width, height);
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return scroll.content;
        }

        private void ToggleMode()
        {
            calendar.SetVisible(!calendar.Visible);
            calendarMode.text = calendar.Visible ? "목록 보기" : "달력 보기";
            var viewport = (RectTransform)events.parent;
            Place(viewport, 12, calendar.Visible ? 346 : 60, 448, calendar.Visible ? 216 : 502);
            ChangeDate();
        }

        private void ChangeDate()
        {
            selected = null;
            events.GetComponentInParent<ScrollRect>(true).StopMovement();
            rewards.GetComponentInParent<ScrollRect>(true).StopMovement();
            events.anchoredPosition = rewards.anchoredPosition = Vector2.zero;
            rebuild = true;
            Refresh();
        }

        private void Rebuild(WorldMilestone[] recorded)
        {
            foreach (Transform child in events)
                if (child != empty.transform)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            rows.Clear();
            if (!recorded.Contains(selected))
                selected = null;
            float y = 0f;
            if (calendar.Visible && recorded.Length > 0 && !string.IsNullOrEmpty(calendar.Schedule))
            {
                var schedule = Text(events, "Calendar events", 6, 0, 432, 40, 16);
                schedule.text = calendar.Schedule;
                schedule.color = Teal;
                float h = schedule.GetPreferredValues(schedule.text, 432, 1000).y + 10;
                schedule.rectTransform.sizeDelta = new Vector2(432, h);
                y += h;
            }
            empty.rectTransform.anchoredPosition = new Vector2(6, -y);
            empty.text = calendar.Visible ? "책 아이콘이 있는 날을 선택하면 그날의 기록을 볼 수 있습니다." : "아직 기록된 이야기가 없습니다.";
            foreach (var category in recorded.GroupBy(m => m.category))
            {
                Text(events, "Category", 6, y, 432, 32, 16).text = category.Key;
                y += 35;
                foreach (var milestone in category)
                {
                    var row = Panel(milestone.id, events, 0, y, 448, 56, Paper);
                    var button = row.gameObject.AddComponent<Button>();
                    button.targetGraphic = row;
                    button.onClick.AddListener(() =>
                    {
                        selected = milestone;
                        rewards.anchoredPosition = Vector2.zero;
                        Refresh();
                    });
                    Text(row.transform, "Event", 13, 3, 344, 50, 17).text = milestone.title;
                    var state = Text(row.transform, "State", 360, 3, 74, 50, 15, right: true);
                    rows.Add((milestone, row, state));
                    selected ??= milestone;
                    y += 62;
                }
                y += 8;
            }
            events.sizeDelta = new Vector2(448, Mathf.Max(((RectTransform)events.parent).rect.height, y + (selected == null ? 56 : 0)));
        }

        internal void Refresh()
        {
            var player = game.State;
            var recorded = player.Rules.WorldProgress.Where(m => m.Recorded(player)).ToArray();
            var days = new HashSet<int>(recorded.Select(m => player.RecordedDay(m.id)).Where(d => d > 0));
            if (rebuild || shownDay != player.Day || !days.SetEquals(recordedDays))
            {
                recordedDays.Clear();
                recordedDays.UnionWith(days);
                shownDay = player.Day;
                calendar.Refresh(recordedDays);
                rebuild = true;
            }
            // Older saves may have reached a milestone without recording a date.
            // Retain it in the list without assigning it to a fictional day.
            if (calendar.Visible)
                recorded = recorded.Where(m => calendar.SelectedDay > 0 && player.RecordedDay(m.id) == calendar.SelectedDay).ToArray();
            if (rebuild || rows.Count != recorded.Length || rows.Any(r => !recorded.Contains(r.milestone)))
            {
                Rebuild(recorded);
                rebuild = false;
            }
            empty.gameObject.SetActive(selected == null && calendar.Visible && recordedDays.Count != 0);
            info.gameObject.SetActive(selected != null);
            dayInfo.gameObject.SetActive(selected == null);
            if (selected == null)
            {
                dateTitle.text = calendar.Visible ? calendar.DateTitle : "세계 일지";
                string schedule = !calendar.Visible ? "아직 기록된 이야기가 없습니다." :
                    !string.IsNullOrEmpty(calendar.Schedule) ? calendar.Schedule :
                    calendar.SelectedDay < 1 ? "이 세계의 첫 기록 이전입니다." :
                    calendar.SelectedDay > player.Day ? "알려진 일정이 없습니다." : "이날의 기록과 일정이 없습니다.";
                if (dayText.text != schedule)
                {
                    dayText.text = schedule;
                    var scroll = dayText.GetComponentInParent<ScrollRect>(true);
                    scroll.StopMovement();
                    scroll.content.anchoredPosition = Vector2.zero;
                    float height = Mathf.Max(213, dayText.GetPreferredValues(schedule, 630, 10000).y + 6);
                    scroll.content.sizeDelta = dayText.rectTransform.sizeDelta = new Vector2(630, height);
                }
                return;
            }
            foreach (var row in rows)
            {
                row.background.color = row.milestone == selected ? Selected : Paper;
                row.state.text = "달성";
                row.state.color = Teal;
            }
            int day = player.RecordedDay(selected.id);
            status.text = selected.category + "   ·   " + (day > 0 ? player.Rules.Calendar.DateAt(day).Title : "날짜 미상");
            status.color = Teal;
            title.text = selected.title;
            condition.text = selected.condition;
            unlocks.text = selected.unlocks;
            int count = selected.entrySkills?.Length ?? 0;
            rewardHint.text = count > 0 ? "달성 후 이 세계에 접속할 때 자동 습득" : "별도 보상 없음";
            for (int i = 0; i < count; ++i)
            {
                if (i == rewardRows.Count)
                {
                    var row = Panel("Entry skill", rewards, 0, 68 * i, 614, 62, Paper, false).transform;
                    var icon = Panel("Skill icon", row, 12, 7, 48, 48, Color.white, false);
                    icon.preserveAspect = true;
                    rewardRows.Add((icon, Text(row, "Reward", 74, 4, 305, 29, 20),
                        Text(row, "Method", 74, 33, 340, 24, 14),
                        Text(row, "Acquisition", 410, 4, 184, 54, 16, right: true)));
                }
                var reward = selected.entrySkills[i];
                var cell = rewardRows[i];
                cell.method.text = reward.learnFrom;
                cell.icon.sprite = game.Settings.FindSkill(reward.skill)?.Icon;
                cell.icon.enabled = cell.icon.sprite != null;
                cell.label.text = $"{player.Rules.Skill(reward.skill).Name}  {reward.rank}랭크";
                bool learned = player.IsSkillLearned(reward.skill);
                cell.state.color = learned ? Teal : Slate;
                cell.state.text = learned ? $"습득함  ·  현재 {player.RankOf(reward.skill)}랭크" :
                    "다음 접속 시 습득";
            }
            for (int i = 0; i < rewardRows.Count; i++)
                rewardRows[i].icon.transform.parent.gameObject.SetActive(i < count);
            rewards.sizeDelta = new Vector2(614, Mathf.Max(140, count * 68));
        }
    }
}
