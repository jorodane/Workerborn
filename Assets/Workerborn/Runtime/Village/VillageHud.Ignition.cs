using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private GameObject firePanel;
        private TMP_Text fireTitle, fireHint;
        private Image chargeBar, holdBar;
        private EmberGlyph ember;
        private UiActionView ignitionPrompt;
        private static readonly Color Amber = new(1f, .72f, .26f);
        private static readonly Color Smoke = new(.09f, .13f, .16f, .96f);

        internal void UpdateFireGuide(bool pending, Vector3? aim, bool valid)
        {
            bool outside = game.CurrentInterior == null && !game.InRebirthZone && !game.IsWorldTransitioning;
            bool show = outside && game.State.NeedsCampFire && game.State.RankOf(SkillId.Ignition) > 0 && !IsDialogueOpen;
            trackingGuide?.DisplayFireSites(game, show && !pending, aim, valid);
            bool prompt = show && !game.IgnitionInput && !game.AwaitingWorldCommand && !game.IsAppearanceEditing &&
                !IsHoldingItem && !IsChatTyping && !WorldActionsLocked;
            if (prompt && ignitionPrompt == null)
            {
                ignitionPrompt = VillageUiElements.Button(this, CanvasRect, "Light a fire", 0, 0, 176, 44);
                var rect = (RectTransform)ignitionPrompt.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
                rect.pivot = new Vector2(.5f, 0);
                rect.anchoredPosition = new Vector2(0, 88);
                ignitionPrompt.Bind("점화 사용", () => game.UseSkill(SkillId.Ignition));
            }
            if (ignitionPrompt != null && ignitionPrompt.gameObject.activeSelf != prompt)
                ignitionPrompt.gameObject.SetActive(prompt);
        }

        private RectTransform FirePanel(string title, float height, bool modal)
        {
            CloseIgnition();
            var root = VillageUiElements.Rect("Ignition", CanvasRect, 0, 0, 0, 0);
            firePanel = root.gameObject;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            if (modal)
                AddGraphic<Image>(root).color = new Color(0, 0, 0, .17f);
            var panel = Panel("Fire instructions", root, 0, 0, 440, height, Smoke);
            var rect = panel.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, modal ? .5f : 0);
            rect.anchoredPosition = new Vector2(0, modal ? 0 : 78);
            Panel("Accent", rect, 0, 0, 440, 3, Amber, false);
            fireTitle = Label("Action", rect, toastText, 18, 9, 404, 30, 21, Amber, TextAlignmentOptions.Center);
            fireTitle.text = title;
            return rect;
        }

        internal void ChooseEmber(Action<IgnitionRecipe> select, Action cancel)
        {
            var state = game.State;
            var choices = state.Rules.IgnitionRecipes.Where(r => r != null && r.Valid &&
                r.rank <= state.RankOf(SkillId.Ignition)).OrderBy(r => r.rank).ToArray();
            var panel = FirePanel("점화  ·  불씨 선택", 144 + 54 * choices.Length, true);
            Label("Cost", panel, toastText, 12, 42, 416, 24, 15, Color.white, TextAlignmentOptions.Center).text =
                "부채질을 시작하면 성공 여부와 관계없이 재료가 소모돼요.";
            for (int i = 0; i < choices.Length; i++)
            {
                var choice = choices[i];
                int owned = state.Inventory.AvailableCount(choice.material);
                string text = $"{choice.title}     {ItemCatalog.Get(choice.material).Name}  {owned} / {choice.quantity}";
                VillageUiElements.Button(this, panel, choice.id, 24, 77 + 54 * i, 392, 44)
                    .Bind(text, () => select(choice), owned >= choice.quantity);
            }
            VillageUiElements.Button(this, panel, "Cancel", 140, 84 + 54 * choices.Length, 160, 39).Bind("취소", cancel);
        }

        internal void AimEmber(IgnitionRecipe recipe)
        {
            var panel = FirePanel(recipe.title + "  ·  위치 선택", 82, false);
            fireHint = Label("Placement", panel, toastText, 8, 42, 424, 28, 16, Color.white, TextAlignmentOptions.Center);
        }

        internal void FireHint(string text)
        {
            if (fireHint != null && fireHint.text != text)
                fireHint.text = text;
        }

        internal void BeginFanning(IgnitionRecipe recipe)
        {
            var panel = FirePanel("손부채질", 162, false);
            // Fanning accepts clicks anywhere without also pressing the underlying HUD.
            AddGraphic<Image>((RectTransform)firePanel.transform).color = Color.clear;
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
