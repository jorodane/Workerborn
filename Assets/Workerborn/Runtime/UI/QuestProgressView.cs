using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed class QuestProgressView : MonoBehaviour
    {
        [SerializeField] private QuestProgressCellView[] cells;
        private readonly List<QuestProgress> progress = new List<QuestProgress>();
        private readonly List<QuestProgress> previous = new();
        private CanvasGroup updateBanner;
        private TMP_Text updateHeading, nextObjective, phaseLabel;
        private Image seal, rule, background;
        private QuestChange currentChange;
        private float bannerStart;
        private float bannerUntil;
        private bool Announcing => updateBanner != null && updateBanner.gameObject.activeSelf;
        internal RectTransform AnnouncementRect => Announcing ? (RectTransform)updateBanner.transform : null;
        private bool initialized;
        private VillageQuestPage displayedPage;
        private readonly List<(VillageQuestPage page, QuestChange change, string heading, string next)> pending = new();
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
            bannerUntil = 0f;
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
                if (Time.unscaledTime >= bannerUntil) updateBanner.gameObject.SetActive(false);
                else AnimateNotice();
            }
            if (pending.Count > 0 && !Announcing)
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
                var change = quest.ChangeFrom(old);
                if (change == QuestChange.None)
                {
                    if (lastTask != VillagePrototype.WalkTask.MovingPassenger || lastTask == walkTask || quest.Page != focusedTask) continue;
                    change = QuestChange.Advanced;
                }
                string collected = quest.NextAfterGathering(old);
                var notice = (page: quest.Page, change, heading: collected == null ? quest.Title : $"{quest.Title}에 필요한 아이템을 모두 모았다.",
                    next: collected ?? quest.NextInstruction());
                int index = pending.FindIndex(entry => entry.page == quest.Page);
                if (index >= 0)
                {
                    // Keep the acceptance cue when its first objective is updated before display.
                    if (pending[index].change == QuestChange.Accepted && change == QuestChange.Advanced)
                        notice.change = QuestChange.Accepted;
                    pending[index] = notice;
                }
                else if (Announcing && displayedPage == quest.Page && currentChange != QuestChange.Completed)
                    ShowUpdate(notice.change, notice.heading, notice.next);
                else pending.Add(notice);
            }
            if (pending.Count > 0 && !Announcing) PresentNext();
        }

        private void PresentNext()
        {
            var notice = pending[0];
            pending.RemoveAt(0);
            displayedPage = notice.page;
            ShowUpdate(notice.change, notice.heading, notice.next);
        }

        private void BuildBanner()
        {
            var library = game.Hud.Library;
            background = Panel("Quest update", game.Hud.transform, 0, 0, 540, 82, Color.white, false);
            background.sprite = library.replyPlate;
            background.type = Image.Type.Sliced;
            var rect = background.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 1f);
            updateBanner = background.gameObject.AddComponent<CanvasGroup>();
            updateBanner.blocksRaycasts = updateBanner.interactable = false;
            var style = library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            seal = Panel("Quest emblem", rect, 32, 9, 36, 36, Color.white, false);
            seal.preserveAspect = true;
            seal.rectTransform.pivot = new Vector2(.5f, .5f);
            seal.rectTransform.anchoredPosition = new Vector2(50, -27);
            phaseLabel = Label("Quest phase", rect, style, 4, 46, 92, 23, 15, Color.white, TextAlignmentOptions.Center);
            updateHeading = Label("Quest update heading", rect, style, 104, 7, 420, 28, 18, Color.white, TextAlignmentOptions.Center);
            nextObjective = Label("Next objective", rect, style, 104, 34, 420, 34, 21, Color.white, TextAlignmentOptions.Center);
            rule = Panel("Quest accent", rect, 16, 71, 508, 2, Color.white, false);
            foreach (var label in new[] { updateHeading, nextObjective })
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 12f;
                label.richText = false;
            }
        }

        private void ShowUpdate(QuestChange change, string heading, string next)
        {
            if (updateBanner == null) BuildBanner();
            currentChange = change;
            bool accepted = change == QuestChange.Accepted;
            bool complete = change == QuestChange.Completed;
            var accent = complete ? new Color32(255, 215, 115, 255) :
                accepted ? new Color32(120, 241, 211, 255) : new Color32(161, 212, 255, 255);
            background.color = complete ? new Color32(63, 44, 30, 244) :
                accepted ? new Color32(18, 57, 57, 243) : new Color32(26, 44, 66, 237);
            seal.sprite = complete ? game.Hud.Library.levelStar : WorkshopIcons.Get(accepted ? "journal" : "compass");
            phaseLabel.text = complete ? "퀘스트 완료" : accepted ? "퀘스트 수락" : "목표 갱신";
            phaseLabel.color = rule.color = accent;
            updateHeading.color = complete ? Color.white : accent;
            updateHeading.text = heading;
            updateHeading.fontSizeMax = complete ? 26 : 18;
            nextObjective.fontSizeMax = 21;
            nextObjective.text = next;
            nextObjective.gameObject.SetActive(!complete);
            updateHeading.rectTransform.sizeDelta = new Vector2(420, complete ? 60 : 28);
            updateBanner.transform.SetAsLastSibling();
            updateBanner.gameObject.SetActive(true);
            bannerStart = Time.unscaledTime;
            bannerUntil = bannerStart + (complete ? CompletionSeconds : accepted ? 3.6f : 2.8f);
            AnimateNotice();
        }

        private void AnimateNotice()
        {
            float now = Time.unscaledTime;
            float t = Mathf.Clamp01((now - bannerStart) / (currentChange == QuestChange.Advanced ? .21f : .38f));
            float enter = Mathf.SmoothStep(0f, 1f, t);
            float exit = Mathf.SmoothStep(0f, 1f, (bannerUntil - now) / .36f);
            float pulse = Mathf.Sin(Mathf.PI * t);
            updateBanner.alpha = Mathf.Clamp01(t * 3f) * exit;
            var rect = background.rectTransform;
            float scale = Mathf.Min(1, (game.Hud.CanvasRect.rect.width - 24f) / rect.rect.width);
            bool complete = currentChange == QuestChange.Completed;
            bool accepted = currentChange == QuestChange.Accepted;
            // An invitation unfolds downwards, a new direction slides into
            // place and a completion lands with a single gold seal.
            rect.anchoredPosition = new Vector2(accepted || complete ? 0 : -32 * (1 - enter),
                -110 + (accepted ? 20 * (1 - enter) : 0) + 8 * (1 - exit));
            rect.localScale = Vector3.one * scale * (complete ? .89f + .11f * enter + .12f * pulse : 1f);
            seal.rectTransform.localEulerAngles = Vector3.forward * (accepted ? -22 : complete ? 35 : -65) * (1 - enter);
            seal.rectTransform.localScale = Vector3.one * (1 + (complete ? .4f : .12f) * pulse);
            rule.rectTransform.sizeDelta = new Vector2(508 * enter, 2);
        }
    }
}
