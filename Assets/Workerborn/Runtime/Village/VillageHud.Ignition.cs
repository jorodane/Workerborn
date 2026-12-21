using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private TMP_Text effectsLabel;
        private void DisplayFireEffects(VillageState state)
        {
            if (effectsLabel == null)
            {
                if (!state.Warm && state.BurningSeconds <= 0 && state.RestedSeconds <= 0) return;
                effectsLabel = Label("Status effects", CanvasRect, toastText, 18, 266, 330, 64, 17, Color.white,
                    TextAlignmentOptions.Left, wrap: true);
                effectsLabel.raycastTarget = false;
            }
            string warm = state.Warm ? "<color=#FFDD89>따뜻함</color>  " : "";
            string rest = state.RestedSeconds > 0 ? $"<color=#95E9C9>휴식함 {Mathf.CeilToInt(state.RestedSeconds)}초</color>  " : "";
            string burning = state.BurningSeconds > 0 ? $"<color=#FF8066>불이 붙음 {Mathf.CeilToInt(state.BurningSeconds)}초</color>" : "";
            effectsLabel.text = warm + rest + burning;
        }

        private GameObject firePanel;
        private TMP_Text fireTitle, fireHint;
        private Image chargeBar, holdBar;
        private EmberGlyph ember;
        private static readonly Color Amber = new(1f, .72f, .26f);
        private static readonly Color Smoke = new(.09f, .13f, .16f, .96f);

        internal void UpdateFireGuide(bool pending, Vector3? aim, bool valid)
        {
            bool outside = game.CurrentInterior == null && !game.InRebirthZone && !game.IsWorldTransitioning;
            bool teaching = IsDialogueOpen && views.TryGetValue("conversation", out var panel) &&
                panel is ConversationWindowView { ShowingFireLocation: true };
            bool show = outside && game.State.NeedsCampFire && (teaching || game.State.IsSkillLearned(SkillId.Ignition));
            trackingGuide?.DisplayFireSites(game, show && !pending, aim, valid);
        }

        private RectTransform FirePanel(string title, float height)
        {
            CloseIgnition();
            var root = VillageUiElements.Rect("Ignition", CanvasRect, 0, 0, 0, 0);
            firePanel = root.gameObject;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            var panel = Panel("Fire instructions", root, 0, 0, 440, height, Smoke);
            var rect = panel.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, 78);
            Panel("Accent", rect, 0, 0, 440, 3, Amber, false);
            fireTitle = Label("Action", rect, toastText, 18, 9, 404, 30, 21, Amber, TextAlignmentOptions.Center);
            fireTitle.text = title;
            return rect;
        }

        private SkillId? casting;
        private Action cancelCast, cancelPlacement;
        private GameObject choicesView;

        internal void BeginChoice(SkillId skill, SkillChoice[] choices, Action cancel)
        {
            if (choices.Length == 0)
            {
                cancel();
                return;
            }
            casting = skill;
            cancelCast = cancel;
            choicesView = SkillChoiceView.Show(this, CanvasRect, toastText, choices);
        }

        internal void CommitChoice()
        {
            cancelPlacement = null;
            if (choicesView != null) choicesView.SetActive(false);
        }

        internal void EndChoice()
        {
            casting = null;
            cancelCast = cancelPlacement = null;
            if (choicesView == null) return;
            choicesView.SetActive(false);
            Destroy(choicesView);
            choicesView = null;
        }

        internal void EnterPlacement(Action back)
        {
            cancelPlacement = back;
            choicesView.SetActive(false);
        }

        internal void LeavePlacement()
        {
            cancelPlacement = null;
            if (choicesView != null) choicesView.SetActive(true);
        }

        private bool CancelSkill(bool back)
        {
            if (back && cancelPlacement != null)
                cancelPlacement();
            else if (cancelCast != null)
                cancelCast();
            else
                return game.Worker.TryCancelActiveSkill();
            return true;
        }

        internal void AimEmber(IgnitionRecipe recipe)
        {
            var panel = FirePanel(recipe.title + "  ·  위치 선택", 82);
            fireHint = Label("Placement", panel, toastText, 8, 42, 424, 28, 16, Color.white, TextAlignmentOptions.Center);
        }

        internal void FireHint(string text)
        {
            if (fireHint != null && fireHint.text != text)
                fireHint.text = text;
        }

        internal void BeginFanning(IgnitionRecipe recipe)
        {
            var panel = FirePanel("손부채질", 162);
            // Fanning accepts clicks anywhere without also pressing the underlying HUD.
            AddGraphic<Image>((RectTransform)firePanel.transform).color = Color.clear;
            skillBubble.SetAsLastSibling();
            float mark = 24f + 392f * recipe.threshold;
            Panel("Charge track", panel, 24, 79, 392, 18, new Color(.26f, .3f, .33f), false);
            chargeBar = Panel("Charge", panel, 24, 79, 0, 18, Amber, false);
            Panel("Ember threshold", panel, mark - 1.5f, 73, 3, 30, Color.white, false);
            ember = AddGraphic<EmberGlyph>(VillageUiElements.Rect("Ember", panel, mark - 16, 39, 32, 32));
            ember.raycastTarget = false;
            Label("Goal", panel, toastText, 24, 42, 260, 26, 16, Color.white, TextAlignmentOptions.Left).text =
                $"{recipe.threshold * 100:0}% 이상  ·  {recipe.sustain:0.#}초 연속 유지";
            Panel("Hold track", panel, 24, 108, 392, 5, new Color(.26f, .3f, .33f), false);
            holdBar = Panel("Sustained", panel, 24, 108, 0, 5, Amber, false);
            fireHint = Label("Fanning", panel, toastText, 8, 120, 424, 30, 16, Color.white, TextAlignmentOptions.Center);
        }

        internal bool OverSkillBubble(Vector2 pointer) => skillBubble.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(skillBalloon.Icon.rectTransform, pointer);

        internal void DisplayFanning(IgnitionTrial trial)
        {
            chargeBar.rectTransform.sizeDelta = new Vector2(392 * (float)trial.Charge, 18);
            holdBar.rectTransform.sizeDelta = new Vector2(392 * (float)(trial.Held / trial.Recipe.sustain), 5);
            chargeBar.color = trial.Glowing ? Amber : new Color(.38f, .7f, .72f);
            ember.color = trial.Glowing ? new Color(1f, .35f, .04f) : new Color(.48f, .54f, .59f, .55f);
            float remaining = Mathf.Ceil((float)trial.Remaining * 10) / 10;
            fireTitle.text = (trial.Extended ? "추가 시간" : "손부채질") + $"    {remaining:0.0}초";
            FireHint(trial.Glowing ? "불씨가 살아났어요! 계속 클릭하세요." : "클릭해서 바람을 넣으세요.  ·  Esc 포기");
        }

        internal void CloseIgnition()
        {
            if (firePanel != null)
            {
                firePanel.SetActive(false);
                Destroy(firePanel);
            }
            firePanel = null;
            fireHint = null;
        }
    }
}
