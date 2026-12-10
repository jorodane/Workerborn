using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed class VillageJobSchedule
    {
        private const string ReminderKey = "Workerborn.JobReminder.";

        internal sealed class Entry
        {
            internal readonly string Id, Title;
            internal readonly int Start, End;
            internal readonly VillageInteractable Workplace;
            internal bool Reminder;
            internal int LastRemindedDay;

            internal Entry(string id, string title, int start, int end, VillageInteractable workplace)
            {
                Id = id;
                Title = title;
                Start = start;
                End = end;
                Workplace = workplace;
                Reminder = PlayerPrefs.GetInt(ReminderKey + id) == 1;
            }
        }

        private readonly VillagePrototype game;
        private readonly List<Entry> jobs = new List<Entry>();
        private Entry pinned;
        internal IReadOnlyList<Entry> Jobs => jobs;
        internal int Revision { get; private set; }
        internal VillageInteractable PinnedProvider => pinned != null && IsOpenNow(pinned) ? pinned.Workplace : null;

        internal VillageJobSchedule(VillagePrototype owner)
        {
            game = owner;
            RefreshProviders();
        }

        internal void RefreshProviders()
        {
            var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var npc in game.Interactables)
            {
                if (npc == null || !npc.isActiveAndEnabled)
                    continue;
                var job = game.JobFor(npc);
                if (job == null)
                    continue;
                if (!entries.TryGetValue(job.Id, out var existing) ||
                    (existing.Workplace.Role == VillageRole.NoticeBoard && npc.Role != VillageRole.NoticeBoard))
                {
                    var previous = jobs.Find(entry => entry.Id == job.Id && entry.Workplace == npc);
                    entries[job.Id] = previous ?? new Entry(job.Id, job.Title, job.Start, job.End, npc);
                }
            }
            string pinnedId = pinned?.Id;
            jobs.Clear();
            jobs.AddRange(entries.Values);
            jobs.Sort((a, b) => a.Start != b.Start ? VillageCalendar.ScheduleStart(1, a.Start, a.End).CompareTo(VillageCalendar.ScheduleStart(1, b.Start, b.End)) : string.CompareOrdinal(a.Id, b.Id));
            pinned = pinnedId != null && entries.TryGetValue(pinnedId, out var replacement) ? replacement : null;
            Revision++;
        }

        internal bool IsPinned(Entry job) => job != null && pinned == job;

        internal void TogglePin(Entry job)
        {
            if (job?.Workplace == null)
                return;
            pinned = pinned == job ? null : job;
            if (pinned != null)
                game.Hud.ClearQuestTracking();
            Revision++;
        }

        internal void ClearPin()
        {
            if (pinned == null)
                return;
            pinned = null;
            Revision++;
        }

        internal void ToggleReminder(Entry job)
        {
            if (job == null)
                return;
            job.Reminder = !job.Reminder;
            PlayerPrefs.SetInt(ReminderKey + job.Id, job.Reminder ? 1 : 0);
            PlayerPrefs.Save();
            Revision++;
        }

        internal void Update()
        {
            if (pinned != null && pinned.Workplace == null)
                ClearPin();

            var state = game.State;
            if (state.AwaitingIncarnation || game.IsWorldTransitioning)
                return;
            List<string> opened = null;
            foreach (var job in jobs)
            {
                if (!job.Reminder || !IsOpenNow(job) || !VillageCalendar.TryGetScheduleDay(state.Day, state.Minute, job.Start, job.End, out int jobDay) || job.LastRemindedDay == jobDay)
                    continue;
                job.LastRemindedDay = jobDay;
                (opened ??= new List<string>()).Add(job.Title);
            }
            if (opened != null)
                game.Hud.ShowToast($"{string.Join(", ", opened)} 아르바이트가 시작됐어요.");
        }

        internal bool IsOpenNow(Entry job)
        {
            var state = game.State;
            var record = state.JobRecord(job.Id);
            return job.Workplace != null && game.JobFor(job.Workplace)?.IsOpen(state) == true &&
                VillageCalendar.TryGetScheduleDay(state.Day, state.Minute, job.Start, job.End, out int jobDay) &&
                (record?.day != jobDay || record.status is not (JobStatus.Completed or JobStatus.Failed));
        }
    }
}
