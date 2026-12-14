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
        private int vision = -1;
        private bool english;
        private VillageState shownState;
        private int shownVersion = -1;
        private int shownInventoryVersion = -1;

        internal RectTransform Rect => (RectTransform)transform;

        internal void Refresh(string name, VillageState state)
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
            english = Locale.English;
            shownState = state;
            shownVersion = state.Version;
            shownInventoryVersion = state.Inventory.Version;
            level.SetText("Lv.{0:0}", state.Level);
            int goal = state.NextLevelExperience;
            long progress = state.Level >= VillageState.LevelLimit ? goal : state.Experience;
            experienceFill.fillAmount = (float)progress / goal;
            experience.SetText("{0:0}%", progress * 100 / goal);
            gold.text = $"{state.Gold:N0} Gold";
            ap.text = $"AP {state.AP:N0}";
            attributes.text = english
                ? $"STR {state.Strength}   DEX {state.Dexterity}   INT {state.Knowledge}\nGrit {state.Grit}   Digestion {state.Digestion}"
                : $"힘 {state.Strength}   솜씨 {state.Dexterity}   지능 {state.Knowledge}\n" +
                $"근성 {state.Grit}   소화 {state.Digestion}";
        }
    }
}
