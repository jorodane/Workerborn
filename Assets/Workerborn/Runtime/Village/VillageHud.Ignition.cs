using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private StatusEffectRow effects;

        private void DisplayStatusEffects(VillageState state)
        {
            if (characterStatus == null) return;
            if (effects == null)
            {
                if (!state.Warm && state.BurningSeconds <= 0 && state.RestedSeconds <= 0 && !game.Worker.FeetSinking) return;
                var row = VillageUiElements.Rect("Status effects", characterStatus.Rect, 0, characterStatus.Rect.rect.height + 6, 204, 64);
                effects = new StatusEffectRow(game, row, toastText);
            }
            bool visible = effects.Refresh(state);
            if (itemActivity != null)
            {
                var feed = (RectTransform)itemActivity.transform;
                float top = characterStatus.Rect.offsetMax.y - characterStatus.Rect.rect.height - 12;
                if (visible) top -= 68;
                feed.offsetMax = new Vector2(feed.offsetMax.x, top);
            }
        }

        private GameObject firePanel;
        private TMP_Text fireTitle, fireHint, chargeText, holdText;
        private Image chargeBar, holdBar;
        private EmberGlyph ember;
        private static readonly Color Amber = new(1f, .72f, .26f);
        private Keycap fanKey, abandonKey;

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
            var panel = Panel("Fire instructions", root, 0, 0, 440, height, Color.white);
            WorkPanel(panel, Library);
            var rect = panel.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, 78);
            fireTitle = Label("Action", rect, toastText, 18, 9, 404, 30, 21, Amber, TextAlignmentOptions.Center);
            fireTitle.text = title;
            return rect;
        }

        private GameObject choicesView;

        internal void BeginChoice(SkillId skill, SkillChoice[] choices, Action cancel)
        {
            if (choices.Length == 0)
            {
                cancel();
                return;
            }
            choicesView = SkillChoiceView.Show(this, CanvasRect, toastText, choices);
            ShowActionBubble(choicesView, game.Settings.FindSkill(skill)?.Icon, cancel);
        }

        internal void CommitChoice()
        {
            if (choicesView != null) choicesView.SetActive(false);
        }

        internal void EndChoice()
        {
            if (choicesView == null) return;
            HideActionBubble(choicesView);
            choicesView.SetActive(false);
            Destroy(choicesView);
            choicesView = null;
        }

        internal void LeavePlacement()
        {
            if (choicesView != null) choicesView.SetActive(true);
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
            var panel = FirePanel("손부채질", 235);
            // Fanning accepts clicks anywhere without also pressing the underlying HUD.
            AddGraphic<Image>((RectTransform)firePanel.transform).color = Color.clear;
            skillBubble.SetAsLastSibling();
            float mark = 24f + 392f * recipe.threshold;
            var track = new Color(.26f, .3f, .33f);
            ember = AddGraphic<EmberGlyph>(VillageUiElements.Rect("Ember", panel, 22, 40, 27, 27));
            ember.raycastTarget = false;
            Label("Goal", panel, toastText, 56, 41, 250, 26, 16, Color.white, TextAlignmentOptions.Left).text =
                $"불씨   {recipe.threshold * 100:0}% 이상";
            chargeText = Label("Charge reading", panel, toastText, 306, 41, 110, 26, 17, Amber, TextAlignmentOptions.Right);
            Panel("Charge track", panel, 24, 74, 392, 16, track, false);
            chargeBar = Panel("Charge", panel, 24, 74, 0, 16, Amber, false);
            Panel("Ember threshold", panel, mark - 1.5f, 69, 3, 26, Color.white, false);
            Label("Sustain goal", panel, toastText, 24, 101, 210, 26, 16, Color.white, TextAlignmentOptions.Left).text = "연속 유지";
            holdText = Label("Hold reading", panel, toastText, 237, 101, 179, 26, 16, Color.white, TextAlignmentOptions.Right);
            Panel("Hold track", panel, 24, 133, 392, 8, track, false);
            holdBar = Panel("Sustained", panel, 24, 133, 0, 8, Amber, false);
            fireHint = Label("Fanning", panel, toastText, 20, 147, 400, 29, 16, Color.white, TextAlignmentOptions.Center);
            Panel("Divider", panel, 24, 179, 392, 1, TrailArt.Gold, false);
            fanKey = new Keycap(panel, toastText, 24, 190, 67, 29, 15);
            abandonKey = new Keycap(panel, toastText, 319, 190, 48, 29, 15);
            Label("Fan", panel, toastText, 99, 190, 212, 28, 16, Color.white, TextAlignmentOptions.MidlineLeft).text = "연타 또는 마우스 클릭";
            Label("Abandon", panel, toastText, 376, 190, 46, 28, 16, Color.white, TextAlignmentOptions.MidlineLeft).text = "포기";
        }

        internal void DisplayFanning(IgnitionTrial trial, bool pressing = false)
        {
            chargeBar.rectTransform.sizeDelta = new Vector2(392 * (float)trial.Charge, 16);
            holdBar.rectTransform.sizeDelta = new Vector2(392 * (float)(trial.Held / trial.Recipe.sustain), 8);
            chargeBar.color = trial.Glowing ? Amber : new Color(.38f, .7f, .72f);
            chargeText.text = $"{trial.ChargePercent}%";
            holdText.text = $"{trial.HeldTenths:0.0} / {trial.Recipe.sustain:0.#}초";
            ember.color = trial.Glowing ? new Color(1f, .35f, .04f) : new Color(.48f, .54f, .59f, .55f);
            float remaining = Mathf.Ceil((float)trial.Remaining * 10) / 10;
            fireTitle.text = (trial.Extended ? "추가 시간" : "손부채질") + $"    {remaining:0.0}초";
            fanKey.Show(PadActive ? "A" : "Space");
            fanKey.Press(pressing);
            abandonKey.Show(PadActive ? "B" : "Esc");
            FireHint(trial.Glowing ? "불씨가 흰 선 아래로 내려가지 않게 하자." :
                trial.LostHold ? "불씨가 약해졌다. 다시 바람을 넣자." : "여러 번 부채질해 불씨를 키우자.");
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
            fanKey = abandonKey = null;
        }
    }
}
