using System;
using System.Collections.Generic;

namespace Workerborn
{
    internal interface IQuestMapSource
    {
        VillageQuestPage? QuestPage { get; }
    }

    internal readonly struct QuestMapCue
    {
        internal readonly bool Emphasized, Tracked, ThroughDoor;

        internal QuestMapCue(bool emphasized, bool tracked, bool throughDoor)
        {
            Emphasized = emphasized;
            Tracked = tracked;
            ThroughDoor = throughDoor;
        }
    }

    public sealed partial class VillageHud
    {
        private static readonly VillageQuestPage[] questPages = (VillageQuestPage[])Enum.GetValues(typeof(VillageQuestPage));
        private readonly Dictionary<WorldInteractable, QuestMapCue> questMapCues = new Dictionary<WorldInteractable, QuestMapCue>();
        private readonly Dictionary<WorldInteractable, QuestWorldLabel> questWorldLabels = new Dictionary<WorldInteractable, QuestWorldLabel>();
        private readonly Stack<QuestWorldLabel> availableQuestLabels = new Stack<QuestWorldLabel>();
        private VillageQuestPage? trackedQuest;
        private WorldInteractable hoveredQuestTarget;
        internal event Action QuestTrackingChanged;
        internal WorldInteractable TrackedTarget { get; private set; }
        internal WorldInteractable TrackedJobTarget => trackedQuest.HasValue ? null : TrackedTarget;
        internal WorldInteractable DisplayedTrackingTarget => hoveredQuestTarget != null ? hoveredQuestTarget : TrackedTarget;
        internal IReadOnlyDictionary<WorldInteractable, QuestMapCue> QuestMapCues => questMapCues;
        internal QuestWorldLabel QuestLabelFor(WorldInteractable target) =>
            target != null && questWorldLabels.TryGetValue(target, out var label) ? label : null;

        internal void BindQuestProgressToggle(UiActionView button, VillageQuestPage page)
        {
            bool visible = game.State.ShowsQuestProgress(page);
            bool active = game.QuestStatus(page) == QuestProgressStatus.Active;
            var rect = (UnityEngine.RectTransform)button.transform;
            bool compact = rect.rect.width < 200;
            var box = rect.Find("Visibility checkbox");
            if (box == null)
            {
                box = VillageUiElements.Panel("Visibility checkbox", rect, 7, (rect.rect.height - 18) / 2, 18, 18,
                    TrailArt.Ink, false).transform;
                TrailArt.Border(box, TrailArt.Gold, 1);
                TrailArt.Icon(box, "Check", 1, 1, 16);
                var caption = button.GetComponentInChildren<TMPro.TMP_Text>(true);
                TrailArt.Stretch(caption.rectTransform);
                caption.rectTransform.offsetMin = new UnityEngine.Vector2(31, 0);
                caption.rectTransform.offsetMax = new UnityEngine.Vector2(-4, 0);
                caption.alignment = TMPro.TextAlignmentOptions.Left;
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 10;
                caption.fontSizeMax = compact ? 13 : 15;
                if (!compact)
                {
                    caption.color = TrailArt.Ink;
                    var back = button.GetComponent<UnityEngine.UI.Button>().image;
                    back.sprite = null;
                    back.color = new UnityEngine.Color(1, 1, 1, .24f);
                }
            }
            box.Find("Check icon").gameObject.SetActive(visible);
            const string description = "미니맵 아래에 이 퀘스트 표시";
            button.Bind(Locale.Text(compact ? "미니맵 아래 표시" : description), () =>
            {
                if (game.QuestStatus(page) != QuestProgressStatus.Active)
                    return;
                game.State.SetQuestProgressVisible(page, !game.State.ShowsQuestProgress(page));
                game.SaveGame(false);
                RefreshWindows();
            }, active, page);
            if (compact) TrailArt.Hint(button, description);
        }

        internal bool IsTrackingQuest(VillageQuestPage page) => trackedQuest.HasValue &&
            QuestProgress.DisplayPage(trackedQuest.Value) == QuestProgress.DisplayPage(page);

        internal bool CanTrackQuest(VillageQuestPage page) => game.CanTrackQuest(page);

        internal void ToggleQuestTracking(VillageQuestPage page)
        {
            if (IsTrackingQuest(page))
                ClearQuestTracking();
            else if (game.CanTrackQuest(page))
            {
                Jobs.ClearPin();
                trackedQuest = page;
                RefreshQuestTracking();
            }
        }

        internal void ClearQuestTracking()
        {
            if (!trackedQuest.HasValue)
                return;
            trackedQuest = null;
            RefreshQuestTracking();
        }

        private void RefreshQuestTracking()
        {
            if (views.TryGetValue("questdetail", out var view) && view is QuestDetailWindowView detail)
                detail.RefreshTracking();
            QuestTrackingChanged?.Invoke();
        }

        private void UpdateTracking()
        {
            TrackedTarget = null;
            hoveredQuestTarget = null;
            questMapCues.Clear();
            foreach (var label in questWorldLabels.Values)
            {
                label.Clear();
                availableQuestLabels.Push(label);
            }
            questWorldLabels.Clear();
            if (!game.IsWorldTransitioning && !game.InRebirthZone && game.PresentedWalk?.HideHud != true)
            {
                WorldInteractable target = trackedQuest.HasValue ? game.QuestTrackingTarget(trackedQuest.Value) : Jobs.PinnedProvider;
                TrackedTarget = MapCueTarget(target);
                UpdateQuestMapCues();
                foreach (var npc in game.Interactables)
                {
                    if (game.VisibleJobCue(npc) is { } job)
                        LabelFor(npc).SetJob(job.Title);
                    foreach (var quest in game.RelatedQuests(npc))
                    {
                        AddQuestLabel(npc, quest.Key, quest.Title, quest.Mark);
                        var route = MapCueTarget(npc, requireOpen: false);
                        if (route != npc)
                            AddQuestLabel(route, quest.Key, quest.Title);
                    }
                }
                if (hoveredQuestTarget == null && ChatHoverTarget() is { } speaker && speaker != null)
                {
                    hoveredQuestTarget = speaker;
                    questMapCues.TryGetValue(speaker, out var cue);
                    questMapCues[speaker] = new QuestMapCue(true, cue.Tracked, false);
                }
            }
            bool aiming = game.Worker.AimingTimberThrow && !game.ControlsBlocked && skillShortcutGhost == null &&
                game.Targeting != null && game.IsTimberGround(TimberLocation.Planar(game.Worker.StandingPosition));
            trackingGuide?.Display(game, aiming || CookingOpen ? null : DisplayedTrackingTarget);
            trackingGuide?.DisplayThrow(game, aiming, game.Targeting != null ? game.Targeting.ThrowAim : TimberThrowAim.None);
        }

        private void UpdateQuestMapCues()
        {
            var targeting = game.Targeting;
            var hoveredWorld = targeting?.CurrentTarget;
            var ui = targeting?.HoveredUi;
            var hoveredMarker = ui != null ? ui.GetComponentInParent<QuestMapMarkerView>()?.Target : null;
            VillageQuestPage? hoveredPage = ui != null ? ui.GetComponentInParent<IQuestMapSource>()?.QuestPage : null;
            string hoveredItem = ui != null ? ui.GetComponentInParent<UiItemView>()?.DisplayedItemId :
                (hoveredWorld as GroundPickup)?.ItemId;
            if (!hoveredPage.HasValue && hoveredItem != null && game.State.TryGetDocumentPage(hoveredItem, out var document))
                hoveredPage = document;
            if (hoveredPage.HasValue)
                hoveredPage = QuestProgress.DisplayPage(hoveredPage.Value);

            foreach (var page in questPages)
            {
                if (QuestProgress.DisplayPage(page) != page || game.QuestStatus(page) != QuestProgressStatus.Active)
                    continue;
                if (page == VillageQuestPage.CampWork && game.State.NeedsSupperIngredients)
                    foreach (var crop in game.SupperCrops())
                        questMapCues[crop] = new QuestMapCue(true, false, false);
                var destination = game.QuestMapDestination(page, out var trackingTarget);
                var marker = MapCueTarget(destination, requireOpen: false);
                if (marker == null)
                    continue;
                questMapCues.TryGetValue(marker, out var existing);
                // Only quest UI / documents / quest pins cause temporary tracking.
                // Hovering an NPC or an entrance itself is ordinary world interaction.
                bool emphasized = hoveredPage == page || hoveredMarker == marker ||
                    page == VillageQuestPage.CampWork && (game.State.Opening == WalkOpening.Rejoin || game.State.CanMakeWish || game.State.NeedsSupperIngredients);
                if (emphasized && hoveredQuestTarget == null)
                    hoveredQuestTarget = MapCueTarget(trackingTarget);
                bool tracked = IsTrackingQuest(page) && TrackedTarget == marker;
                questMapCues[marker] = new QuestMapCue(existing.Emphasized || emphasized, existing.Tracked || tracked,
                    existing.ThroughDoor || marker != destination);
                // Active jobs retain their map pins and tracking controls, but do not
                // count as ordinary quests on a character or entrance.
                if (page != VillageQuestPage.FarmJob)
                    AddQuestLabel(marker, QuestProgress.KeyFor(page, game.State.CurrentJobRule?.Id),
                        QuestProgress.TitleFor(game.State, page, game.LegendPlayerId));
            }
        }

        private void AddQuestLabel(WorldInteractable target, string key, string title, QuestNpcMark mark = QuestNpcMark.None)
        {
            if (target == null || string.IsNullOrWhiteSpace(title) || target is not (VillageInteractable or VillageBuildingDoor))
                return;
            if (target is not VillageInteractable npc || !npc.TryGetComponent<CharacterActor>(out _))
                mark = QuestNpcMark.None;
            LabelFor(target).Add(key, title, mark);
        }

        private QuestWorldLabel LabelFor(WorldInteractable target)
        {
            if (!questWorldLabels.TryGetValue(target, out var label))
            {
                label = availableQuestLabels.Count > 0 ? availableQuestLabels.Pop() : new QuestWorldLabel();
                questWorldLabels.Add(target, label);
            }
            return label;
        }

        private WorldInteractable MapCueTarget(WorldInteractable target, bool requireOpen = true)
        {
            if (target == null || !target.isActiveAndEnabled || !target.CanInteract ||
                !WorkerbornInput.IsFinite(target.transform.position))
                return null;
            if (game.SharesMap(target.transform.position))
                return target;
            var door = game.DoorToward(game.Worker.StandingPosition, target.transform.position, requireOpen);
            return door != null && door.CanInteract ? door : null;
        }
    }
}
