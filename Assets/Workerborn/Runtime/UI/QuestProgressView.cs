using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class QuestProgressView : MonoBehaviour
    {
        [SerializeField] private QuestProgressCellView[] cells;
        private readonly List<QuestProgress> progress = new List<QuestProgress>();
        private readonly List<QuestProgress> previous = new();
        private CanvasGroup updateBanner;
        private TMP_Text updateHeading, nextObjective;
        private float bannerUntil;
        private readonly List<QuestProgress> visible = new List<QuestProgress>();
        private readonly HashSet<VillageQuestPage> activeQuests = new HashSet<VillageQuestPage>();
        private readonly Dictionary<VillageQuestPage, float> completedUntil = new Dictionary<VillageQuestPage, float>();
        private const float CompletionSeconds = 4f;
        private VillagePrototype game;
        private float nextExpiry = float.PositiveInfinity;
        private int legendPlaces;
        private VillageQuestPage? focusedTask;
        private VillagePrototype.WalkTask walkTask;

        internal void Bind(VillagePrototype village)
        {
            game = village;
            progress.Clear();
            activeQuests.Clear();
            completedUntil.Clear();
            foreach (var cell in cells)
                cell.Bind(village.Hud);
            Refresh();
        }

        private void LateUpdate()
        {
            if (updateBanner != null && updateBanner.gameObject.activeSelf)
            {
                float remaining = bannerUntil - Time.unscaledTime;
                updateBanner.alpha = Mathf.SmoothStep(0f, 1f, remaining / .45f);
                if (remaining <= 0f) updateBanner.gameObject.SetActive(false);
            }
            if (game != null && (game.WalkTaskPage != focusedTask || game.CurrentWalkTask != walkTask ||
                Time.unscaledTime >= nextExpiry || legendPlaces != game.State.LegendPlacesAvailable))
                Refresh();
        }

        internal void Refresh()
        {
            if (game == null)
                return;
            var state = game.State;
            var lastTask = walkTask;
            walkTask = game.CurrentWalkTask;
            focusedTask = game.WalkTaskPage;
            legendPlaces = state.LegendPlacesAvailable;
            previous.Clear();
            previous.AddRange(progress);
            game.ReadQuestProgress(progress);

            visible.Clear();
            float now = Time.unscaledTime;
            nextExpiry = float.PositiveInfinity;
            foreach (var quest in progress)
            {
                if (quest.Status == QuestProgressStatus.Active)
                {
                    completedUntil.Remove(quest.Page);
                    activeQuests.Add(quest.Page);
                }
                else if (activeQuests.Remove(quest.Page))
                    completedUntil[quest.Page] = now + CompletionSeconds;

                if (focusedTask.HasValue ? quest.Page != focusedTask : !state.ShowsQuestProgress(quest.Page))
                    continue;
                if (quest.Status == QuestProgressStatus.Active)
                    visible.Add(quest);
                else if (completedUntil.TryGetValue(quest.Page, out float until) && until > now)
                {
                    nextExpiry = Mathf.Min(nextExpiry, until);
                    visible.Add(quest);
                }
            }

            // Failed or otherwise withdrawn quests must not be treated as completed later.
            activeQuests.RemoveWhere(page => game.QuestStatus(page) != QuestProgressStatus.Active);
            visible.Sort(CompareImportance);
            ShowQuestUpdate(lastTask);
            for (int i = 0; i < cells.Length; i++)
            {
                if (i < visible.Count)
                    cells[i].Show(visible[i]);
                else
                    cells[i].gameObject.SetActive(false);
            }
        }

        private static int CompareImportance(QuestProgress left, QuestProgress right)
        {
            int importance = right.Importance.CompareTo(left.Importance);
            return importance != 0 ? importance : left.Page.CompareTo(right.Page);
        }

        private void ShowQuestUpdate(VillagePrototype.WalkTask lastTask)
        {
            // The opening objective belongs in the tracker. Announce later changes
            // only once, and only after the passenger animation completes.
            if (focusedTask.HasValue && visible.Count > 0 && visible[0].Objectives.Length > 0)
            {
                var quest = visible[0];
                string objective = quest.Objectives[0].Text;
                if (walkTask == VillagePrototype.WalkTask.MovingPassenger ||
                    walkTask == VillagePrototype.WalkTask.Follow && lastTask == VillagePrototype.WalkTask.None)
                {
                    if (updateBanner != null) updateBanner.gameObject.SetActive(false);
                    return;
                }
                if (lastTask == walkTask)
                    foreach (var old in previous)
                        if (old.Page == quest.Page && old.Objectives.Length > 0 && old.Objectives[0].Text == objective)
                            return;
                ShowUpdate(quest.Title, objective);
                return;
            }
            if (lastTask != VillagePrototype.WalkTask.None && updateBanner != null)
                updateBanner.gameObject.SetActive(false);

            foreach (var quest in visible)
                foreach (var old in previous)
                    if (quest.NextAfterGathering(old) is { } next)
                    {
                        ShowUpdate($"{quest.Title}에 필요한 아이템을 모두 모았다.", next);
                        return;
                    }
        }

        private void ShowUpdate(string heading, string next)
        {
            if (updateBanner == null)
            {
                var panel = VillageUiElements.Panel("Quest update", game.Hud.transform, 0, 110, 580, 74,
                    new Color(.055f, .09f, .12f, .86f), false);
                panel.rectTransform.anchorMin = panel.rectTransform.anchorMax = panel.rectTransform.pivot = new Vector2(.5f, 1f);
                updateBanner = panel.gameObject.AddComponent<CanvasGroup>();
                updateBanner.blocksRaycasts = false;
                var style = game.Hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
                updateHeading = VillageUiElements.Label("Quest update heading", panel.transform, style, 12, 6, 556, 28,
                    18, new Color(1f, .84f, .53f), TextAlignmentOptions.Center);
                nextObjective = VillageUiElements.Label("Next objective", panel.transform, style, 12, 34, 556, 32,
                    21, Color.white, TextAlignmentOptions.Center);
                foreach (var label in new[] { updateHeading, nextObjective })
                {
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 12;
                    label.fontSizeMax = label.fontSize;
                    label.richText = false;
                }
            }
            updateHeading.text = heading;
            nextObjective.text = next;
            updateBanner.alpha = 1;
            updateBanner.gameObject.SetActive(true);
            bannerUntil = Time.unscaledTime + CompletionSeconds;
        }
    }
}
