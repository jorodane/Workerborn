using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class PlayerStatusView : MonoBehaviour
    {
        [SerializeField] private TMP_Text characterName;
        [SerializeField] private TMP_Text level;
        [SerializeField] private Image experienceFill;
        [SerializeField] private TMP_Text experience;
        [SerializeField] private HealthBarView healthBar;
        [SerializeField] private TMP_Text health;
        [SerializeField] private Image staminaFill;
        [SerializeField] private TMP_Text stamina;
        [SerializeField] private Image fullnessFill;
        [SerializeField] private Image overeatingFill;
        [SerializeField] private TMP_Text fullness;
        [SerializeField] private TMP_Text gold;
        [SerializeField] private TMP_Text ap;
        [SerializeField] private TMP_Text attributes;
        private Color normalStamina;
        private UiHoverHint experienceHint, healthHint, staminaHint, fullnessHint;

        private int vision = -1;
        private bool english;
        private VillageState shownState;
        private int shownLevel;
        private CanvasGroup levelRibbon;
        private Image star;
        private TMP_Text levelChange;
        private float levelUpAt;
        private int shownVersion = -1;
        private int shownInventoryVersion = -1;

        internal RectTransform Rect => (RectTransform)transform;

        private static UiHoverHint Hint(TMP_Text row)
        {
            row.raycastTarget = true;
            return row.gameObject.AddComponent<UiHoverHint>();
        }

        internal void Refresh(string name, VillageState state, VillageUiLibrary library = null)
        {
            if (library != null && shownState == state && state.Level > shownLevel)
                ShowLevelUp(library, shownLevel, state.Level);
            shownLevel = state.Level;
            if (levelRibbon != null && levelRibbon.gameObject.activeSelf) AnimateLevelUp();
            characterName.text = name;
            healthBar.SetValue(state.Health, state.HealthLimit);
            health.SetText("{0:0} / {1:0}", state.Health, state.HealthLimit);
            if (vision != VideoPreferences.VisionMode)
            {
                if (vision == -1)
                    normalStamina = staminaFill.color;
                vision = VideoPreferences.VisionMode;
                staminaFill.color = vision == 0 ? normalStamina : VideoPreferences.StaminaColor;
            }
            staminaFill.fillAmount = state.StaminaFill;
            stamina.SetText("{0:0} / {1:0}", state.Energy, state.StaminaLimit);
            fullnessFill.fillAmount = state.NormalFullnessFill;
            overeatingFill.fillAmount = state.Overeating;
            fullness.SetText("{0:0} / {1:0}", state.Fullness, state.FullnessLimit);

            if (english == Locale.English && shownState == state && shownVersion == state.Version && shownInventoryVersion == state.Inventory.Version)
                return;
            if (experienceHint == null)
            {
                experienceHint = Hint(experience);
                healthHint = Hint(health);
                staminaHint = Hint(stamina);
                fullnessHint = Hint(fullness);
            }
            if (shownState == null || english != Locale.English)
            {
                healthHint.Text = Locale.English ? "Health" : "생명력";
                staminaHint.Text = Locale.English ? "Stamina" : "스태미나";
                fullnessHint.Text = Locale.English ? "Fullness" : "포만도";
            }
            english = Locale.English;
            shownState = state;
            shownVersion = state.Version;
            shownInventoryVersion = state.Inventory.Version;
            level.SetText("Lv.{0:0}", state.Level);
            int goal = state.NextLevelExperience;
            long progress = state.Level >= VillageState.LevelLimit ? goal : state.Experience;
            experienceHint.Text = state.Level >= VillageState.LevelLimit
                ? (english ? "Maximum level" : "최고 레벨")
                : (english ? $"XP   {progress:N0} / {goal:N0}\n{goal - progress:N0} to next level"
                           : $"경험치   {progress:N0} / {goal:N0}\n다음 레벨까지 {goal - progress:N0}");
            experienceFill.fillAmount = (float)progress / goal;
            experience.SetText("{0:0}%", progress * 100 / goal);
            gold.text = $"{state.Money} Gold";
            ap.text = $"AP {state.AP:N0}";
            attributes.text = english
                ? $"STR {state.Strength}   DEX {state.Dexterity}   INT {state.Knowledge}\nGrit {state.Grit}   Digestion {state.Digestion}"
                : $"힘 {state.Strength}   솜씨 {state.Dexterity}   지능 {state.Knowledge}\n" +
                $"근성 {state.Grit}   소화 {state.Digestion}";
        }

        // This replaces the XP row briefly, so earning a level and finishing a
        // quest together never overwrites or delays either announcement.
        private void ShowLevelUp(VillageUiLibrary library, int before, int after)
        {
            if (levelRibbon == null)
            {
                var panel = VillageUiElements.Panel("Level up", Rect, 7, 0, Rect.rect.width - 14, 35, new Color32(76, 46, 25, 255), false);
                panel.sprite = library.replyPlate;
                panel.type = Image.Type.Sliced;
                levelRibbon = panel.gameObject.AddComponent<CanvasGroup>();
                levelRibbon.blocksRaycasts = levelRibbon.interactable = false;
                star = VillageUiElements.Panel("Level star", panel.transform, 0, 0, 30, 30, Color.white, false);
                star.sprite = library.levelStar;
                star.preserveAspect = true;
                star.rectTransform.pivot = new Vector2(.5f, .5f);
                star.rectTransform.anchoredPosition = new Vector2(22, -16);
                levelChange = VillageUiElements.Label("Level change", panel.transform, level, 40, 0, 190, 32, 17,
                    new Color32(255, 224, 131, 255), TextAlignmentOptions.Center);
            }
            levelChange.text = $"{(Locale.English ? "Level up" : "레벨 업")}   Lv.{before} → {after}";
            levelRibbon.gameObject.SetActive(true);
            levelUpAt = Time.unscaledTime;
        }

        private void AnimateLevelUp()
        {
            float age = Time.unscaledTime - levelUpAt;
            if (age >= 2.6f) { levelRibbon.gameObject.SetActive(false); return; }
            float t = Mathf.Clamp01(age / .46f);
            float rise = Mathf.SmoothStep(0f, 1f, age / .24f);
            float fade = Mathf.SmoothStep(0f, 1f, (2.6f - age) / .3f);
            levelRibbon.alpha = rise * fade;
            var ribbon = (RectTransform)levelRibbon.transform;
            var row = level.rectTransform;
            float top = row.anchoredPosition.y + (ribbon.rect.height - row.rect.height) * .5f;
            ribbon.anchoredPosition = new Vector2(7, top - 12 * (1 - rise) + 8 * (1 - fade));
            star.rectTransform.localEulerAngles = Vector3.forward * (t - 1f) * 144f;
            star.rectTransform.localScale = Vector3.one * (rise + .32f * Mathf.Sin(t * Mathf.PI));
        }
    }
}
