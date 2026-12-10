using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class WorldContextView : VillageWindowView
    {
        [SerializeField] private TMP_Text targetName;
        [SerializeField] private RectTransform actions;
        [SerializeField, Min(0)] private float headerHeight = 28f;
        private readonly List<WorldContextAction> choices = new List<WorldContextAction>();
        private WorldTargetReference target;
        private Ray pointerRay;
        private NpcActivity shownActivity;
        private int shownDay;
        private bool shownJobHours;
        private bool emoteMenu;
        private Func<bool> itemMenuValid;
        internal bool ItemMenuValid => itemMenuValid?.Invoke() ?? true;
        internal WorldInteractable Target => target.Target;
        internal bool IsItemMenu => IsOpen && !emoteMenu && !target.IsAssigned;
        internal bool IsEmoteMenu => IsOpen && emoteMenu;

        internal bool Show(WorldInteractable subject, Ray pointerRay)
        {
            target = new WorldTargetReference(subject);
            emoteMenu = false;
            itemMenuValid = null;
            this.pointerRay = pointerRay;
            if (subject is VillageInteractable npc)
            {
                shownActivity = npc.CurrentActivity;
                shownDay = Game.State.Day;
                shownJobHours = Game.JobFor(npc)?.IsOpen(Game.State) == true;
            }
            choices.Clear();
            subject.AddContextActions(Game, choices, pointerRay);
            return ShowChoices(subject.DisplayName, choices);
        }

        internal bool Show(string itemName, IReadOnlyList<WorldContextAction> itemActions, Func<bool> valid = null)
        {
            target = default;
            emoteMenu = false;
            itemMenuValid = valid;
            return ShowChoices(itemName, itemActions);
        }

        internal void ShowEmotes(IReadOnlyList<WorldContextAction> options)
        {
            target = default;
            emoteMenu = true;
            itemMenuValid = null;
            ShowChoices("이모션", options);
        }

        private bool ShowChoices(string title, IReadOnlyList<WorldContextAction> options)
        {
            var shownTarget = target;
            var valid = itemMenuValid;
            targetName.text = title;
            InventoryWindowView.Clear(actions);
            if (options.Count == 0)
                return false;
            foreach (var choice in options)
            {
                var selected = choice;
                var button = Instantiate(Hud.Library.ActionButton, actions);
                button.Bind(selected.Label, () =>
                {
                    bool allowed = (valid?.Invoke() ?? true) && (!shownTarget.IsAssigned || shownTarget.Target != null);
                    Hud.CloseWorldContext();
                    if (allowed)
                        selected.Select?.Invoke();
                });
                if (selected.Swatch.HasValue)
                    button.ShowSwatch(selected.Swatch.Value);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(actions);
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, headerHeight + LayoutUtility.GetPreferredHeight(actions));
            return true;
        }

        private void LateUpdate()
        {
            if (Game.IsWorldTransitioning || IsEmoteMenu && !Hud.CanUseEmoteMenu)
            {
                Hud.CloseWorldContext();
                return;
            }
            if (IsItemMenu)
            {
                if (!ItemMenuValid)
                    Hud.CloseWorldContext();
                return;
            }
            if (IsEmoteMenu)
                return;
            var subject = target.Target;
            if (subject == null || Game.ControlsBlocked)
                Hud.CloseWorldContext();
            else if (subject is VillageInteractable npc &&
                (npc.CurrentActivity != shownActivity || Game.State.Day != shownDay || (Game.JobFor(npc)?.IsOpen(Game.State) == true) != shownJobHours))
                Show(npc, pointerRay);
        }
    }
}
