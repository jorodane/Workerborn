using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class SettingsWindowView : VillageWindowView
    {
        internal const string VolumeKey = "Workerborn.Settings.MasterVolume";
        internal const string FullscreenKey = "Workerborn.Settings.Fullscreen";
        internal const string Clock24HourKey = "Workerborn.Settings.Clock24Hour";
        internal static bool Use24HourClock => PlayerPrefs.GetInt(Clock24HourKey, 0) != 0;
        [SerializeField] private Slider volume;
        [SerializeField] private TMP_Text volumeValue;
        [SerializeField] private Button screenMode;
        [SerializeField] private TMP_Text screenModeValue;
        [SerializeField] private Button apply;
        private bool fullscreen, use24HourClock;
        private UiActionView clockFormat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RestoreSettings()
        {
            if (Application.isBatchMode || VillageSession.BootDedicated)
                return;
            TitleSettingsView.RestoreVideo();
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, AudioListener.volume));
            if (PlayerPrefs.HasKey(FullscreenKey))
                Screen.fullScreen = PlayerPrefs.GetInt(FullscreenKey) != 0;
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            volume.onValueChanged.AddListener(_ => Refresh());
            screenMode.onClick.AddListener(() =>
            {
                fullscreen = !fullscreen;
                Refresh();
            });
            var parent = screenMode.transform.parent;
            VillageUiElements.Label("Clock format label", parent, volumeValue, 5f, 120f, 180f, 30f,
                volumeValue.fontSize, volumeValue.color, TextAlignmentOptions.MidlineLeft).text = "시간 표시";
            clockFormat = VillageUiElements.Button(hud, parent, "Clock format", 194f, 120f, 132f, 30f);
            var formatLabel = clockFormat.GetComponentInChildren<TMP_Text>(true);
            formatLabel.enableAutoSizing = true;
            formatLabel.textWrappingMode = TextWrappingModes.NoWrap;
            formatLabel.fontSizeMin = 10f;
            formatLabel.fontSizeMax = Mathf.Max(15f, formatLabel.fontSize);
            var applyRect = (RectTransform)apply.transform;
            applyRect.anchoredPosition += Vector2.down * 42f;
            SetExpandedHeight(Rect.rect.height + 42f);
            apply.onClick.AddListener(Apply);
            ReadSettings();
        }

        private void OnEnable()
        {
            if (Game != null)
                ReadSettings();
        }

        private void ReadSettings()
        {
            fullscreen = PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) != 0;
            use24HourClock = Use24HourClock;
            volume.value = AudioListener.volume;
            Refresh();
        }

        public override void Refresh()
        {
            volumeValue.text = $"{Mathf.RoundToInt(volume.value * 100f)}%";
            screenModeValue.text = fullscreen ? "전체 화면" : "창 모드";
            clockFormat?.Bind(use24HourClock ? "24시간제" : "12시간제 (AM/PM)", () =>
            {
                use24HourClock = !use24HourClock;
                Refresh();
            });
        }

        private void Apply()
        {
            AudioListener.volume = volume.value;
            Screen.fullScreen = fullscreen;
            PlayerPrefs.SetFloat(VolumeKey, volume.value);
            PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(Clock24HourKey, use24HourClock ? 1 : 0);
            PlayerPrefs.Save();
            Hud.RefreshWindows();
            Hud.ShowToast("환경설정을 적용했어요.");
        }
    }
}
