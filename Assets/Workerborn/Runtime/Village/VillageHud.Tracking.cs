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
        private VillageQuestPage? trackedQuest;
        private WorldInteractable hoveredQuestTarget;
        internal event Action QuestTrackingChanged;
        internal WorldInteractable TrackedTarget { get; private set; }
        internal WorldInteractable TrackedJobTarget => trackedQuest.HasValue ? null : TrackedTarget;
        internal WorldInteractable DisplayedTrackingTarget => hoveredQuestTarget != null ? hoveredQuestTarget : TrackedTarget;
        internal IReadOnlyDictionary<WorldInteractable, QuestMapCue> QuestMapCues => questMapCues;

        internal void BindQuestProgressToggle(UiActionView button, VillageQuestPage page)
        {
            bool visible = game.State.ShowsQuestProgress(page);
            bool active = game.QuestStatus(page) == QuestProgressStatus.Active;
            button.Bind(visible ? "진행 숨기기" : "진행 표시", () =>
            {
                if (game.QuestStatus(page) != QuestProgressStatus.Active)
                    return;
                game.State.SetQuestProgressVisible(page, !game.State.ShowsQuestProgress(page));
                game.SaveGame(false);
                RefreshWindows();
            }, active, page);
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
            if (!game.IsWorldTransitioning && !game.InRebirthZone)
            {
                WorldInteractable target = trackedQuest.HasValue ? game.QuestTrackingTarget(trackedQuest.Value) : Jobs.PinnedProvider;
                TrackedTarget = MapCueTarget(target);
                UpdateQuestMapCues();
            }
            bool aiming = game.Worker.AimingTimberThrow && !game.ControlsBlocked && skillShortcutGhost == null &&
                game.Targeting != null && game.IsTimberGround(TimberLocation.Planar(game.Worker.StandingPosition));
            trackingGuide?.Display(game, aiming ? null : DisplayedTrackingTarget);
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
                var destination = game.QuestMapDestination(page, out var trackingTarget);
                var marker = MapCueTarget(destination, requireOpen: false);
                if (marker == null)
                    continue;
                questMapCues.TryGetValue(marker, out var existing);
                bool emphasized = hoveredPage == page || hoveredWorld == destination || hoveredWorld == marker || hoveredMarker == marker;
                if (emphasized && hoveredQuestTarget == null)
                    hoveredQuestTarget = MapCueTarget(trackingTarget);
                bool tracked = IsTrackingQuest(page) && TrackedTarget == marker;
                questMapCues[marker] = new QuestMapCue(existing.Emphasized || emphasized, existing.Tracked || tracked,
                    existing.ThroughDoor || marker != destination);
            }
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
