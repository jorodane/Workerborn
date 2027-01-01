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
        private bool levelNotice;
        private int lastLevel, pendingFrom, pendingTo;
        private Image ribbon;
        private VillageState levelOwner;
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
            levelOwner = village.State;
            lastLevel = levelOwner?.Level ?? 0;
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
            if (game?.State is { } state)
            {
                if (levelOwner == state && state.Level > lastLevel)
                {
                    if (pendingTo == 0) pendingFrom = lastLevel;
                    pendingTo = state.Level;
                }
                levelOwner = state;
                lastLevel = state.Level;
            }
            if (!Announcing)
            {
                if (pending.Count > 0) PresentNext();
                else if (pendingTo != 0)
                {
                    ShowUpdate(QuestChange.None, $"Lv.{pendingFrom}  →  Lv.{pendingTo}", "");
                    pendingTo = 0;
                }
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
            bool Timed(WorkOrder order) => order?.Steps.Length > 0 && state.Station(order).Step.Timed;
            if (state.Town?.batches is { Length: > 0 } && (Timed(state.NextWork) || Timed(state.Town.Favour)))
                nextExpiry = now + .5f;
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
                    if (!levelNotice && displayedPage == quest.Page && updateBanner != null) updateBanner.gameObject.SetActive(false);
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
                int index = pending.FindIndex(entry => entry.page == quest.Page && entry.change != QuestChange.Completed &&
                    (change == QuestChange.Advanced || entry.change == QuestChange.Advanced));
                if (index >= 0)
                {
                    // Keep the acceptance cue when its first objective is updated before display.
                    if (pending[index].change == QuestChange.Accepted && change == QuestChange.Advanced)
                        notice.change = QuestChange.Accepted;
                    pending[index] = notice;
                }
                else if (Announcing && displayedPage == quest.Page && currentChange == QuestChange.Advanced && change == QuestChange.Advanced)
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
            ribbon = Panel("Ceremony ribbon", rect, 0, 160, 636, 62, TrailArt.Ink, false);
            ribbon.rectTransform.pivot = new Vector2(.5f, 1);
            ribbon.rectTransform.anchoredPosition = new Vector2(318, -160);
            ribbon.sprite = library.replyPlate;
            ribbon.type = Image.Type.Sliced;
            seal = Panel("Quest emblem", rect, 32, 9, 36, 36, Color.white, false);
            seal.preserveAspect = true;
            seal.rectTransform.pivot = new Vector2(.5f, .5f);
            seal.rectTransform.anchoredPosition = new Vector2(50, -27);
            phaseLabel = Label("Quest phase", rect, style, 4, 46, 92, 23, 15, Color.white, TextAlignmentOptions.Center);
            updateHeading = Label("Quest update heading", rect, style, 104, 7, 420, 28, 18, Color.white, TextAlignmentOptions.Center);
            TrailArt.Outline(phaseLabel);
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
            levelNotice = change == QuestChange.None;
            bool accepted = change == QuestChange.Accepted;
            bool complete = change == QuestChange.Completed;
            bool major = change != QuestChange.Advanced;
            var accent = complete ? new Color32(255, 214, 105, 255) : levelNotice ? new Color32(255, 239, 152, 255) :
                accepted ? new Color32(125, 246, 214, 255) : new Color32(161, 212, 255, 255);
            background.rectTransform.sizeDelta = major ? new Vector2(636, 230) : new Vector2(480, 65);
            background.color = major ? Color.clear : new Color32(26, 44, 66, 237);
            ribbon.enabled = major;
            ribbon.color = complete ? new Color32(68, 44, 25, 239) : levelNotice ? new Color32(44, 38, 80, 239) : new Color32(12, 50, 52, 239);
            seal.sprite = TrailArt.Get(complete ? "Completed" : levelNotice ? "Level" : accepted ? "Accepted" : "Quest");
            seal.rectTransform.sizeDelta = Vector2.one * (major ? 112 : 31);
            seal.rectTransform.anchoredPosition = major ? new Vector2(318, -56) : new Vector2(37, -22);
            phaseLabel.text = complete ? "퀘스트 완료" : levelNotice ? "레벨 업" : accepted ? "퀘스트 수락" : "목표 갱신";
            phaseLabel.color = rule.color = accent;
            phaseLabel.fontSize = major ? 32 : 13;
            Place(phaseLabel.rectTransform, 0, major ? 112 : 38, major ? 636 : 76, major ? 45 : 21);
            updateHeading.color = major ? Color.white : accent;
            updateHeading.text = heading;
            updateHeading.fontSizeMax = levelNotice ? 32 : major ? 26 : 16;
            updateHeading.fontSize = updateHeading.fontSizeMax;
            Place(updateHeading.rectTransform, major ? 18 : 77, major ? 164 : 3, major ? 600 : 395, major ? 52 : 26);
            Place(nextObjective.rectTransform, 77, 28, 395, 30);
            nextObjective.fontSizeMax = 18;
            nextObjective.text = next;
            nextObjective.gameObject.SetActive(!major);
            rule.rectTransform.pivot = new Vector2(.5f, 0);
            rule.rectTransform.anchoredPosition = major ? new Vector2(318, -222) : new Vector2(240, -64);
            updateBanner.transform.SetAsLastSibling();
            updateBanner.gameObject.SetActive(true);
            bannerStart = Time.unscaledTime;
            bannerUntil = bannerStart + (complete ? CompletionSeconds : accepted || levelNotice ? 3.2f : 2.2f);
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
            Rect canvas = game.Hud.CanvasRect.rect;
            float scale = Mathf.Min(1, (canvas.width - 24) / rect.rect.width, (canvas.height * .47f - 65) / rect.rect.height);
            bool complete = currentChange == QuestChange.Completed;
            bool accepted = currentChange == QuestChange.Accepted;
            float drift = levelNotice ? 36 * (1 - enter) : complete ? -14 * (1 - enter) : 0;
            rect.anchoredPosition = new Vector2(currentChange == QuestChange.Advanced ? -32 * (1 - enter) : 0,
                -Mathf.Clamp(canvas.height * .1f, 68, 110) - drift + 8 * (1 - exit));
            rect.localScale = Vector3.one * Mathf.Max(.25f, scale) * (complete ? .82f + .18f * enter + .12f * pulse : 1f);
            seal.rectTransform.localEulerAngles = Vector3.forward * (levelNotice ? -45 : accepted ? -12 : complete ? 35 : -65) * (1 - enter);
            seal.rectTransform.localScale = Vector3.one * (1 + (complete ? .4f : levelNotice ? .28f : .12f) * pulse);
            ribbon.rectTransform.localScale = new Vector3(accepted ? enter : 1, 1, 1);
            updateHeading.alpha = accepted ? enter : 1;
            rule.rectTransform.sizeDelta = new Vector2((ribbon.enabled ? 596 : 446) * enter, 2);
        }
    }
}
