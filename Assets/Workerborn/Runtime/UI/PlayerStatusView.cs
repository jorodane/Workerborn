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
            ap.text = $"{state.AP:N0} AP";
        }

        internal RectTransform BuildMenuRail()
        {
            attributes.gameObject.SetActive(false);
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 194);
            void Replace(string name, string id)
            {
                var icon = Rect.Find(name).GetComponent<Image>();
                icon.sprite = TrailArt.Get(id);
                icon.preserveAspect = true;
                icon.raycastTarget = true;
                TrailArt.Hint(icon, id switch { "Heart" => "생명력", "Energy" => "스태미나", "Bread" => "포만도", _ => "소지금" });
            }
            Replace("Health icon", "Heart");
            Replace("Stamina icon", "Energy");
            Replace("Fullness icon", "Bread");
            Replace("Gold icon", "Coin");
            var star = Rect.Find("Experience icon").GetComponent<Image>();
            star.raycastTarget = true;
            TrailArt.Hint(star, "레벨");
            gold.enableAutoSizing = true;
            gold.fontSizeMin = 10;
            gold.fontSizeMax = 15;
            gold.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 109);
            var crystal = TrailArt.Icon(Rect, "Ability", 145, 164, 22);
            crystal.raycastTarget = true;
            TrailArt.Hint(crystal, "어빌리티 포인트");
            ap.alignment = TextAlignmentOptions.Left;
            ap.enableAutoSizing = true;
            ap.fontSizeMin = 11;
            ap.fontSizeMax = 15;
            VillageUiElements.Place(ap.rectTransform, 170, 163, 78, 24);
            return VillageUiElements.Rect("Menu rail", Rect, Rect.rect.width + 5, 0, 35, 194);
        }
    }
}
