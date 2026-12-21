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
        private readonly List<(UiActionView button, Func<string> reason)> conditions = new();
        private WorldTargetReference target;
        private Ray pointerRay;
        private NpcActivity shownActivity;
        private int shownDay;
        private bool shownJobHours;
        private bool emoteMenu;
        private bool inventoryMenu;
        private Func<bool> menuValid;
        internal bool MenuValid => menuValid?.Invoke() ?? true;
        internal WorldInteractable Target => target.Target;
        private bool IsActionMenu => IsOpen && !emoteMenu && !target.IsAssigned;
        internal bool IsItemMenu => IsActionMenu && inventoryMenu;
        internal bool IsEmoteMenu => IsOpen && emoteMenu;

        internal bool Show(WorldInteractable subject, Ray pointerRay)
        {
            target = new WorldTargetReference(subject);
            emoteMenu = false;
            menuValid = null;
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

        internal bool Show(string title, IReadOnlyList<WorldContextAction> options, Func<bool> valid, bool inventory)
        {
            target = default;
            emoteMenu = false;
            inventoryMenu = inventory;
            menuValid = valid;
            return ShowChoices(title, options);
        }

        internal void ShowEmotes(IReadOnlyList<WorldContextAction> options)
        {
            target = default;
            emoteMenu = true;
            menuValid = null;
            ShowChoices("이모션", options);
        }

        private bool ShowChoices(string title, IReadOnlyList<WorldContextAction> options)
        {
            var shownTarget = target;
            var valid = menuValid;
            targetName.text = title;
            conditions.Clear();
            InventoryWindowView.Clear(actions);
            if (options.Count == 0)
                return false;
            foreach (var choice in options)
            {
                var selected = choice;
                var button = Instantiate(Hud.Library.ActionButton, actions);
                bool Allowed() => (valid?.Invoke() ?? true) && (!shownTarget.IsAssigned || shownTarget.Target != null);
                if (selected.Press != null)
                {
                    // The row owns pointer-up, including releases outside the menu.
                    button.BindHold(selected.Label, owner =>
                    {
                        if (Allowed()) selected.Press(owner);
                    }, selected.Release);
                    continue;
                }
                button.Bind(selected.Label, () =>
                {
                    bool allowed = Allowed();
                    if (allowed && selected.BlockedReason?.Invoke() is { Length: > 0 } reason)
                    {
                        button.SetAvailability(reason);
                        return;
                    }
                    Hud.CloseWorldContext();
                    if (allowed)
                        selected.Select?.Invoke();
                });
                if (selected.BlockedReason != null)
                {
                    conditions.Add((button, selected.BlockedReason));
                    button.SetAvailability(selected.BlockedReason());
                }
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
            if (IsActionMenu)
            {
                if (!MenuValid)
                {
                    Hud.CloseWorldContext();
                    return;
                }
            }
            else if (!IsEmoteMenu && (target.Target == null || Game.ControlsBlocked))
            {
                Hud.CloseWorldContext();
                return;
            }
            foreach (var condition in conditions)
                condition.button.SetAvailability(condition.reason());
            if (target.Target is VillageInteractable npc &&
                (npc.CurrentActivity != shownActivity || Game.State.Day != shownDay || (Game.JobFor(npc)?.IsOpen(Game.State) == true) != shownJobHours))
                Show(npc, pointerRay);
        }
    }
}
