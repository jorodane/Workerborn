using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private RectTransform effectRow;
        private (Image slot, Image timer, UiHoverHint hint) warmth, rested, burning;

        private (Image, Image, UiHoverHint) Effect(string name, Color color, Sprite sprite)
        {
            var disc = Panel(name, effectRow, 0, 0, 44, 44, color);
            disc.sprite = library.SkillBalloon.GetComponent<Image>().sprite;
            if (sprite != null)
            {
                var icon = Panel("Icon", disc.transform, 5, 5, 34, 34, Color.white, false);
                icon.sprite = sprite;
                icon.preserveAspect = true;
            }
            else
            {
                var sun = AddGraphic<CalendarGlyph>(VillageUiElements.Rect("Sun", disc.transform, 8, 8, 28, 28));
                sun.Configure(CalendarGlyph.Kind.Weather);
                sun.raycastTarget = false;
            }
            var timer = Panel("Time remaining", disc.transform, 0, 0, 44, 44, Color.Lerp(color, Color.white, .58f), false);
            timer.sprite = library.SkillBalloon.Progress.sprite;
            timer.type = Image.Type.Filled;
            timer.fillMethod = Image.FillMethod.Radial360;
            timer.fillOrigin = (int)Image.Origin360.Top;
            timer.fillClockwise = true;
            var hint = disc.gameObject.AddComponent<UiHoverHint>();
            hint.Text = name;
            return (disc, timer, hint);
        }

        private void DisplayFireEffects(VillageState state)
        {
            if (characterStatus == null) return;
            if (effectRow == null)
            {
                if (!state.Warm && state.BurningSeconds <= 0 && state.RestedSeconds <= 0) return;
                effectRow = VillageUiElements.Rect("Status effects", characterStatus.Rect, 0, characterStatus.Rect.rect.height + 6, 160, 44);
                warmth = Effect("따뜻함", new Color32(141, 87, 30, 245), WorkshopIcons.Get("Warm"));
                rested = Effect("휴식함", new Color32(32, 111, 96, 245), game.Settings.FindSkill(SkillId.RestMaster)?.Icon);
                burning = Effect("불이 붙음", new Color32(166, 47, 37, 245), WorkshopIcons.Get("Burning"));
            }
            int index = 0;
            Show(warmth, state.Warm ? 1 : 0, 0);
            Show(rested, state.RestedSeconds, 30);
            Show(burning, state.BurningSeconds, 4);
            effectRow.gameObject.SetActive(index > 0);
            if (itemActivity != null)
            {
                // The feed stretches to the bottom. Keep its bottom inset and
                // let it compute the number of cards from the remaining height.
                var feed = (RectTransform)itemActivity.transform;
                float top = characterStatus.Rect.offsetMax.y - characterStatus.Rect.rect.height - 12;
                if (index > 0) top -= effectRow.rect.height + 6;
                feed.offsetMax = new Vector2(feed.offsetMax.x, top);
            }

            void Show((Image slot, Image timer, UiHoverHint hint) effect, float remaining, int duration)
            {
                effect.slot.gameObject.SetActive(remaining > 0);
                if (remaining <= 0) return;
                effect.slot.rectTransform.anchoredPosition = new Vector2(51 * index++, 0);
                effect.timer.fillAmount = duration == 0 ? 1 : Mathf.Clamp01(remaining / duration);
                if (duration > 0) effect.hint.Text = $"{effect.slot.name}  ·  {Mathf.CeilToInt(remaining)}초";
            }
        }

        private GameObject firePanel;
        private TMP_Text fireTitle, fireHint, chargeText, holdText;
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
            var panel = FirePanel("손부채질", 206);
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
            fireHint = Label("Fanning", panel, toastText, 8, 154, 424, 34, 16, Color.white, TextAlignmentOptions.Center);
        }

        internal void DisplayFanning(IgnitionTrial trial)
        {
            chargeBar.rectTransform.sizeDelta = new Vector2(392 * (float)trial.Charge, 16);
            holdBar.rectTransform.sizeDelta = new Vector2(392 * (float)(trial.Held / trial.Recipe.sustain), 8);
            chargeBar.color = trial.Glowing ? Amber : new Color(.38f, .7f, .72f);
            chargeText.text = $"{trial.ChargePercent}%";
            holdText.text = $"{trial.HeldTenths:0.0} / {trial.Recipe.sustain:0.#}초";
            ember.color = trial.Glowing ? new Color(1f, .35f, .04f) : new Color(.48f, .54f, .59f, .55f);
            float remaining = Mathf.Ceil((float)trial.Remaining * 10) / 10;
            fireTitle.text = (trial.Extended ? "추가 시간" : "손부채질") + $"    {remaining:0.0}초";
            FireHint(trial.Glowing ? "계속 클릭해 흰 선 위로 유지하자.  ·  Esc 포기" :
                trial.LostHold ? "유지가 끊겼다. 다시 클릭해 올리자.  ·  Esc 포기" : "여러 번 클릭해 바람을 넣자.  ·  Esc 포기");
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
