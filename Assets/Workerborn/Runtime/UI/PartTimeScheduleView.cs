using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class PartTimeScheduleView : MonoBehaviour
    {
        [SerializeField] private RectTransform rows;
        [SerializeField] private PartTimeScheduleRowView rowPrefab;
        [SerializeField] private VillageMapView map;
        [SerializeField, Min(0), Tooltip("Upcoming rows on the HUD. Zero shows all jobs for the selected day.")]
        private int upcomingRows;
        [SerializeField] private GameObject compactHeading;
        [SerializeField] private Image compactPanel;
        internal bool HasUpcomingRows => compact.Count > 0 || sliding;
        [SerializeField] private Button previousDay;
        [SerializeField] private Button nextDay;
        [SerializeField] private TMP_Text dateLabel;
        [SerializeField] private TMP_Text emptyLabel;
        private const int DaysAhead = SeasonalCalendarRules.BrightDays;
        private const float SlideSeconds = .18f;
        private const float RowGap = 4f;
        private readonly List<PartTimeScheduleRowView> views = new List<PartTimeScheduleRowView>();
        private readonly List<VillageJobSchedule.Entry> upcoming = new List<VillageJobSchedule.Entry>();
        private List<SlidingRow> compact = new List<SlidingRow>();
        private List<SlidingRow> nextCompact = new List<SlidingRow>();
        private readonly List<SlidingRow> departing = new List<SlidingRow>();
        private LayoutElement rowViewport;
        private PrefabPool<PartTimeScheduleRowView> compactPool;
        private float slideAt;
        private bool sliding, hasShown;
        private VillagePrototype game;
        private VillageJobSchedule schedule;
        private int dayOffset;
        private (int Day, int Minute, int StateVersion, int Offset, int Revision, bool Clock24Hour) shown;

        private sealed class SlidingRow
        {
            internal VillageJobSchedule.Entry Job;
            internal PartTimeScheduleRowView View;
            internal float From, To;
            internal double StartsAt;
        }

        private float RowHeight => rowPrefab.Rect.rect.height;
        private float Stride => RowHeight + RowGap;

        internal void Bind(VillagePrototype owner)
        {
            if (game != null)
                return;
            game = owner;
            schedule = owner.Hud.Jobs;
            if (upcomingRows > 0)
            {
                rowViewport = rows.GetComponent<LayoutElement>();
                compactPool = new PrefabPool<PartTimeScheduleRowView>(rowPrefab, rows, row =>
                {
                    row.Bind(map, schedule);
                    row.SetCompact();
                });
            }
            if (previousDay != null)
                previousDay.onClick.AddListener(() => TurnPage(-1));
            if (nextDay != null)
                nextDay.onClick.AddListener(() => TurnPage(1));
            LateUpdate();
        }

        private void OnEnable()
        {
            dayOffset = 0;
            LateUpdate();
        }

        private void TurnPage(int step)
        {
            dayOffset = Mathf.Clamp(dayOffset + step, 0, DaysAhead);
            var scroll = rows.GetComponentInParent<ScrollRect>();
            if (scroll != null)
                scroll.verticalNormalizedPosition = 1f;
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (game == null)
                return;
            if (sliding)
                AnimateCompact();
            var state = game.State;
            var current = (state.Day, Mathf.FloorToInt(state.Minute), state.Version, dayOffset, schedule.Revision, SettingsWindowView.Use24HourClock);
            if (hasShown && shown == current)
                return;
            double previousClock = hasShown ? VillageCalendar.Clock(shown.Day, shown.Minute) : -1d;
            bool animate = hasShown && state.WorldMinute >= previousClock &&
                (shown.Day == state.Day || state.Day == shown.Day + 1 && VillageCalendar.DayOffset(state.Minute) < 60d);
            shown = current;
            hasShown = true;

            if (upcomingRows > 0)
            {
                RefreshCompact(animate, previousClock);
                return;
            }

            bool today = dayOffset == 0;
            if (dateLabel != null)
                dateLabel.text = VillageClockView.DateLabel(state.Rules.Calendar, state.Day + dayOffset);
            if (previousDay != null)
                previousDay.interactable = !today;
            if (nextDay != null)
                nextDay.interactable = dayOffset < DaysAhead;

            for (int i = 0; i < schedule.Jobs.Count; i++)
                ShowRow(i, schedule.Jobs[i], today);
            ShowEmpty(schedule.Jobs.Count == 0);
        }

        private void RefreshCompact(bool animate, double previousClock)
        {
            upcoming.Clear();
            double now = VillageCalendar.Clock(shown.Day, shown.Minute);
            foreach (var job in schedule.Jobs)
            {
                // An evening-spanning job stays on the HUD until its actual
                // closing time, even when the calendar date has advanced.
                if (!VillageCalendar.TryGetScheduleDay(shown.Day, shown.Minute, job.Start, job.End, out _) &&
                    now >= VillageCalendar.ScheduleEnd(shown.Day, job.Start, job.End))
                    continue;
                upcoming.Add(job);
            }
            upcoming.Sort((a, b) =>
            {
                int order = OccurrenceStart(a).CompareTo(OccurrenceStart(b));
                return order != 0 ? order : string.CompareOrdinal(a.Id, b.Id);
            });
            if (upcoming.Count > upcomingRows)
                upcoming.RemoveRange(upcomingRows, upcoming.Count - upcomingRows);
            bool changed = upcoming.Count != compact.Count;
            for (int i = 0; !changed && i < upcoming.Count; i++)
                changed = upcoming[i] != compact[i].Job || OccurrenceStart(upcoming[i]) != compact[i].StartsAt ||
                    animate && JustStarted(upcoming[i], previousClock);
            if (changed)
                ReflowCompact(animate, previousClock);
            else if (!sliding)
                FitCompact();
            foreach (var card in compact)
                ShowCard(card.View, card.Job, today: true);
        }

        private double OccurrenceStart(VillageJobSchedule.Entry job) =>
            VillageCalendar.TryGetScheduleStart(shown.Day, shown.Minute, job.Start, job.End, out _, out double start) ?
                start : VillageCalendar.ScheduleStart(shown.Day, job.Start, job.End);

        private bool JustStarted(VillageJobSchedule.Entry job, double earlier) =>
            VillageCalendar.TryGetScheduleStart(shown.Day, shown.Minute, job.Start, job.End, out _, out double start) && earlier < start;

        private void ReflowCompact(bool animate, double earlier)
        {
            ReleaseDeparting();
            rows.gameObject.SetActive(true);
            for (int i = 0; i < upcoming.Count; i++)
            {
                var job = upcoming[i];
                double startsAt = OccurrenceStart(job);
                int previous = animate && JustStarted(job, earlier) ? -1 : compact.FindIndex(card => card.Job == job && card.StartsAt == startsAt);
                float targetY = -i * Stride;
                SlidingRow next;
                if (previous >= 0)
                {
                    next = compact[previous];
                    compact.RemoveAt(previous);
                    next.From = next.View.Rect.anchoredPosition.y;
                }
                else
                {
                    var view = compactPool.Rent();
                    var rect = view.Rect;
                    rect.anchorMin = new Vector2(0f, 1f);
                    rect.anchorMax = Vector2.one;
                    rect.pivot = new Vector2(.5f, 1f);
                    rect.sizeDelta = new Vector2(0f, RowHeight);
                    next = new SlidingRow { Job = job, View = view, From = targetY - Stride, StartsAt = startsAt };
                    view.SetFlow(1f, false);
                    view.gameObject.SetActive(true);
                    view.PlayArrival();
                }
                next.To = targetY;
                next.View.Rect.anchoredPosition = Vector2.up * (animate ? next.From : targetY);
                nextCompact.Add(next);
            }
            foreach (var card in compact)
            {
                card.From = card.View.Rect.anchoredPosition.y;
                card.To = card.From + Stride;
                card.View.SetFlow(1f, true);
                departing.Add(card);
            }
            compact.Clear();
            (compact, nextCompact) = (nextCompact, compact);
            if (animate)
            {
                rowViewport.preferredHeight = Mathf.Max(rowViewport.preferredHeight, CompactHeight);
                slideAt = Time.unscaledTime;
                sliding = true;
                UpdateCompactPanel();
            }
            else
            {
                sliding = false;
                ReleaseDeparting();
                FitCompact();
            }
        }

        private float CompactHeight => compact.Count == 0 ? 0f : compact.Count * Stride - RowGap;

        private void AnimateCompact()
        {
            float progress = Mathf.Clamp01((Time.unscaledTime - slideAt) / SlideSeconds);
            foreach (var card in compact)
                card.View.Rect.anchoredPosition = Vector2.up * Mathf.Lerp(card.From, card.To, progress);
            foreach (var card in departing)
            {
                card.View.Rect.anchoredPosition = Vector2.up * Mathf.Lerp(card.From, card.To, progress);
                card.View.SetFlow(1f - progress, true);
            }
            if (progress < 1f)
                return;
            sliding = false;
            ReleaseDeparting();
            FitCompact();
        }

        private void ReleaseDeparting()
        {
            foreach (var card in departing)
                compactPool.Return(card.View);
            departing.Clear();
        }

        private void FitCompact()
        {
            rowViewport.preferredHeight = CompactHeight;
            rows.gameObject.SetActive(compact.Count != 0);
            UpdateCompactPanel();
        }

        // Keep polling for new jobs even when the HUD has nothing to show.
        // The full timetable still explains an empty day.
        private void UpdateCompactPanel()
        {
            if (emptyLabel != null) emptyLabel.gameObject.SetActive(false);
            if (compactHeading != null) compactHeading.SetActive(HasUpcomingRows);
            if (compactPanel != null) compactPanel.enabled = HasUpcomingRows;
        }

        private void ShowEmpty(bool empty)
        {
            if (emptyLabel == null)
                return;
            emptyLabel.text = schedule.Jobs.Count == 0
                ? (Locale.English ? "No jobs scheduled" : "등록된 일정 없음")
                : (Locale.English ? "No more jobs today" : "오늘 일정 종료");
            emptyLabel.gameObject.SetActive(empty);
        }

        private void ShowRow(int index, VillageJobSchedule.Entry job, bool today)
        {
            if (index == views.Count)
            {
                var row = Instantiate(rowPrefab, rows);
                row.Bind(map, schedule);
                views.Add(row);
            }
            ShowCard(views[index], job, today);
        }

        private void ShowCard(PartTimeScheduleRowView view, VillageJobSchedule.Entry job, bool today)
        {
            string hours = $"{VillageClockView.TimeLabel(job.Start)}–{VillageClockView.TimeLabel(job.End)}";
            view.Show(job, hours, Status(job, today), today && schedule.IsOpenNow(job));
            view.gameObject.SetActive(true);
        }

        private string Status(VillageJobSchedule.Entry job, bool today)
        {
            var state = game.State;
            var contract = state.JobRecord(job.Id);
            bool open = VillageCalendar.TryGetScheduleDay(shown.Day, shown.Minute, job.Start, job.End, out int jobDay);
            if (today && contract?.day == jobDay && contract.status == JobStatus.Completed)
                return "완료";
            if (today && !open && state.WorldMinute >= VillageCalendar.ScheduleEnd(shown.Day, job.Start, job.End))
                return "마감";
            if (game.JobFor(job.Workplace)?.IsAvailable(state) != true)
                return "일터 준비 후";
            if (!today || !open)
                return "예정";
            if (contract?.day != jobDay)
                return "접수 중";
            return contract.status == JobStatus.Active ? "진행 중" : "마감";
        }
    }
}
