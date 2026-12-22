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
        private bool Announcing => updateBanner != null && updateBanner.gameObject.activeSelf;
        internal RectTransform AnnouncementRect => Announcing ? (RectTransform)updateBanner.transform : null;
        private bool initialized;
        private VillageQuestPage displayedPage;
        private readonly List<(VillageQuestPage page, string heading, string next)> pending = new();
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
            initialized = false;
            pending.Clear();
            if (updateBanner != null) updateBanner.gameObject.SetActive(false);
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
            if (pending.Count > 0 && Time.unscaledTime >= bannerUntil)
                PresentNext();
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
            if (initialized) AnnounceChanges(lastTask);
            initialized = true;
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

        private void AnnounceChanges(VillagePrototype.WalkTask lastTask)
        {
            // Tracking filters and the current dialogue change which cells are
            // visible. Neither changes the underlying quest history.
            foreach (var quest in progress)
            {
                if (quest.Page == focusedTask && walkTask == VillagePrototype.WalkTask.MovingPassenger)
                {
                    if (displayedPage == quest.Page && updateBanner != null) updateBanner.gameObject.SetActive(false);
                    pending.RemoveAll(entry => entry.page == quest.Page);
                    continue;
                }
                var old = previous.Find(entry => entry.Page == quest.Page);
                if (!quest.HasUpdateFrom(old) &&
                    !(lastTask == VillagePrototype.WalkTask.MovingPassenger && lastTask != walkTask && quest.Page == focusedTask)) continue;
                string collected = quest.NextAfterGathering(old);
                var notice = (page: quest.Page, heading: collected == null ? quest.Title : $"{quest.Title}에 필요한 아이템을 모두 모았다.",
                    next: collected ?? quest.NextInstruction());
                int index = pending.FindIndex(entry => entry.page == quest.Page);
                if (index >= 0) pending[index] = notice;
                else if (Announcing && displayedPage == quest.Page)
                    ShowUpdate(notice.heading, notice.next);
                else pending.Add(notice);
            }
            if (pending.Count > 0 && !Announcing) PresentNext();
        }

        private void PresentNext()
        {
            var notice = pending[0];
            pending.RemoveAt(0);
            displayedPage = notice.page;
            ShowUpdate(notice.heading, notice.next);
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
            updateBanner.transform.SetAsLastSibling();
            updateHeading.text = heading;
            nextObjective.text = next;
            updateBanner.alpha = 1;
            updateBanner.gameObject.SetActive(true);
            bannerUntil = Time.unscaledTime + CompletionSeconds;
        }
    }
}
