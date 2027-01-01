using TMPro;
using UnityEngine;

namespace Workerborn
{
    public sealed class SettingsWindowView : VillageWindowView
    {
        internal const string VolumeKey = "Workerborn.Settings.MasterVolume";
        internal const string FullscreenKey = "Workerborn.Settings.Fullscreen";
        internal const string Clock24HourKey = "Workerborn.Settings.Clock24Hour";
        internal static bool Use24HourClock => PlayerPrefs.GetInt(Clock24HourKey, 0) != 0;
        [SerializeField] private TitleSettingsView preferences;
        [SerializeField] private RectTransform holder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RestoreSettings()
        {
            if (Application.isBatchMode || VillageSession.BootDedicated)
                return;
            VideoPreferences.Restore();
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var panel = Instantiate(preferences, holder);
            JournalIllustration.Place(Rect, JournalScene.Tools, 421, 14, 248, 74);
            panel.Section = VillageUiElements.Label("Current category", Rect,
                hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true), 18, 52, 378, 31,
                17, UiActionView.Ink(false), TextAlignmentOptions.Left);
        }
    }
}
