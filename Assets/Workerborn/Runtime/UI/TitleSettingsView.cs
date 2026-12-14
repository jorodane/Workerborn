using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class TitleSettingsView : MonoBehaviour
    {
        [SerializeField] private Button[] categories;
        [SerializeField] private GameObject[] rows;
        [SerializeField] private TMP_Text[] names;
        [SerializeField] private TMP_Text[] values;
        [SerializeField] private Button[] decrease;
        [SerializeField] private Button[] increase;

        private const string Prefix = "Workerborn.Settings.";
        private const string Speech = Prefix + "SpeechDuration";
        private const string VerticalSync = Prefix + "VSync";
        private const string Sensitivity = Prefix + "CameraSensitivity";
        private const string Invert = Prefix + "InvertY";
        private const string Motion = Prefix + "ReducedMotion";
        private const string Chat = Prefix + "LargeChat";
        private const string Fahrenheit = Prefix + "Fahrenheit";

        internal static bool ReducedMotion => Enabled(Motion);
        internal static bool LargeChat => Enabled(Chat);
        internal static float SpeechDuration => Level(Speech, 100, 100, 200) / 100f;
        internal static float CameraSpeed => Level(Sensitivity, 100, 25, 200) / 100f;
        internal static bool InvertY => Enabled(Invert);
        internal static string Temperature(float celsius) => Enabled(Fahrenheit)
            ? $"{celsius * 1.8f + 32f:0.#}°F" : $"{celsius:0.#}°C";

        private int tab;
        private readonly Action<int>[] change = new Action<int>[2];

        internal static void RestoreVideo()
        {
            if (PlayerPrefs.HasKey(VerticalSync))
                QualitySettings.vSyncCount = Enabled(VerticalSync) ? 1 : 0;
        }

        private static bool Enabled(string key) => PlayerPrefs.GetInt(key) != 0;
        private static int Level(string key, int fallback, int min, int max) =>
            Mathf.Clamp(PlayerPrefs.GetInt(key, fallback), min, max);

        private void Awake()
        {
            for (int i = 0; i < categories.Length; i++)
            {
                int index = i;
                categories[i].onClick.AddListener(() => Select(index));
            }
            for (int i = 0; i < rows.Length; i++)
            {
                int index = i;
                decrease[i].onClick.AddListener(() => Adjust(index, -1));
                increase[i].onClick.AddListener(() => Adjust(index, 1));
            }
        }

        private void OnEnable() => Select(0);
        private void OnDisable() => PlayerPrefs.Save();

        private void Adjust(int index, int direction)
        {
            change[index](direction);
            Select(tab);
        }

        private void Select(int index)
        {
            tab = index;
            for (int i = 0; i < categories.Length; i++)
                categories[i].image.color = i == index ? new Color(.23f, .41f, .37f) : new Color(.16f, .25f, .25f, .72f);
            rows[1].SetActive(false);
            switch (tab)
            {
                case 0:
                    Percent(0, "말풍선 표시 시간", Speech, 100, 100, 200, 25);
                    break;
                case 1:
                    int volume = Mathf.RoundToInt(AudioListener.volume * 100f);
                    Row(0, "전체 음량", $"{volume}%", direction =>
                    {
                        AudioListener.volume = Mathf.Clamp(volume + 5 * direction, 0, 100) / 100f;
                        PlayerPrefs.SetFloat(SettingsWindowView.VolumeKey, AudioListener.volume);
                    }, volume > 0, volume < 100);
                    break;
                case 2:
                    Toggle(0, "화면 모드", SettingsWindowView.FullscreenKey, "창 모드", "전체 화면",
                        Screen.fullScreen, value => Screen.fullScreen = value);
                    Toggle(1, "수직 동기화", VerticalSync, fallback: QualitySettings.vSyncCount > 0,
                        apply: value => QualitySettings.vSyncCount = value ? 1 : 0);
                    break;
                case 3:
                    Percent(0, "카메라 회전 감도", Sensitivity, 100, 25, 200, 25);
                    Toggle(1, "상하 회전 반전", Invert);
                    break;
                case 4:
                    Toggle(0, "타이틀 시점 전환", Motion, "부드럽게", "즉시");
                    Toggle(1, "채팅 글자 크기", Chat, "보통", "크게");
                    break;
                case 5:
                    Toggle(0, "시간 표시", SettingsWindowView.Clock24HourKey, "12시간제", "24시간제");
                    Toggle(1, "온도 단위", Fahrenheit, "섭씨 °C", "화씨 °F");
                    break;
            }
        }

        private void Percent(int index, string name, string key, int fallback, int min, int max, int step)
        {
            int current = Level(key, fallback, min, max);
            Row(index, name, $"{current}%", d => PlayerPrefs.SetInt(key, Mathf.Clamp(current + d * step, min, max)),
                current > min, current < max);
        }

        private void Toggle(int index, string name, string key, string off = "끄기", string on = "켜기",
            bool fallback = false, Action<bool> apply = null)
        {
            bool active = PlayerPrefs.GetInt(key, fallback ? 1 : 0) != 0;
            Row(index, name, active ? on : off, _ =>
            {
                PlayerPrefs.SetInt(key, active ? 0 : 1);
                apply?.Invoke(!active);
            });
        }

        private void Row(int index, string name, string value, Action<int> adjust, bool canLower = true, bool canRaise = true)
        {
            rows[index].SetActive(true);
            names[index].text = name;
            values[index].text = value;
            change[index] = adjust;
            decrease[index].interactable = canLower;
            increase[index].interactable = canRaise;
        }
    }
}
