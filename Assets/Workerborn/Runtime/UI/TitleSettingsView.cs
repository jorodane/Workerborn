using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

namespace Workerborn
{
    // The title and the in-world journal instantiate the same preferences panel.
    [DefaultExecutionOrder(-400)]
    public sealed class TitleSettingsView : MonoBehaviour
    {
        [SerializeField] private Button[] categories;
        [SerializeField] private Sprite activeChoice;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private PreferenceRowView template;
        [SerializeField] private TMP_Text hint;
        [SerializeField] private Button scrollUp;
        [SerializeField] private Button scrollDown;
        [SerializeField] private InputActionAsset actions;

        internal const string Prefix = "Workerborn.Settings.";
        private const string Speech = Prefix + "SpeechDuration";
        private const string Sensitivity = Prefix + "CameraSensitivity";
        private const string Vertical = Prefix + "InvertY";
        private const string Horizontal = Prefix + "InvertX";
        private const string Motion = Prefix + "ReducedMotion";
        private const string Chat = Prefix + "LargeChat";
        private const string Fahrenheit = Prefix + "Fahrenheit";
        private static readonly string[] Titles = { "게임플레이", "오디오", "비디오", "조작", "접근성", "국가 및 지역" };
        private readonly List<PreferenceRowView> rows = new List<PreferenceRowView>();
        private InputActionAsset editable;
        private InputAction listening;
        private int binding, tab, count;
        private IDisposable buttonSubscription;
        private KeyControl captured;
        private string notice;
        private GameObject focused;
        private readonly Dictionary<int, TMP_Text> samples = new();
        private TMP_Text section;
        internal TMP_Text Section
        {
            set { section = value; UpdateSection(); }
        }

        private void UpdateSection()
        {
            if (section != null)
                section.text = Locale.Text(Titles[tab]) + "   ·   " +
                    (Locale.English ? $"{count} settings" : $"{count}개 항목");
        }
        private Vector2Int[] resolutions;
        internal static bool ReducedMotion => Enabled(Motion);
        internal static bool LargeChat => Enabled(Chat);
        internal static float SpeechDuration => Level(Speech, 100, 100, 200) / 100f;
        internal static float CameraSpeed => Level(Sensitivity, 100, 25, 200) / 100f;
        internal static bool InvertX => Enabled(Horizontal);
        internal static bool InvertY => Enabled(Vertical);
        internal static bool UseFahrenheit => Enabled(Fahrenheit);
        internal static string Temperature(float celsius) => UseFahrenheit
            ? $"{celsius * 1.8f + 32f:0.#}°F" : $"{celsius:0.#}°C";

        private static bool Enabled(string key) => PlayerPrefs.GetInt(key) != 0;
        private static int Level(string key, int fallback, int min, int max) =>
            Mathf.Clamp(PlayerPrefs.GetInt(key, fallback), min, max);

        private void Awake()
        {
            editable = Instantiate(actions);
            for (int i = 0; i < categories.Length; i++)
            {
                int index = i;
                categories[i].onClick.AddListener(() => Select(index));
            }
            scrollUp.onClick.AddListener(() => Page(1));
            scrollDown.onClick.AddListener(() => Page(-1));
            scroll.onValueChanged.AddListener(_ => RefreshScroll());
        }

        private void OnEnable()
        {
            GameplayBindings.Restore(editable);
            resolutions = VideoPreferences.Resolutions();
            Select(section == null ? 0 : tab);
        }

        private void OnDisable()
        {
            StopListening();
            PlayerPrefs.Save();
        }

        private void OnDestroy()
        {
            if (editable != null)
                Destroy(editable);
        }

        private void Select(int index)
        {
            StopListening();
            tab = index;
            notice = null;
            Refresh();
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
            RefreshScroll();
        }

        private void Page(int direction)
        {
            float overflow = scroll.content.rect.height - scroll.viewport.rect.height;
            if (overflow > 0f)
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + direction * 350f / overflow);
        }

        private void RefreshScroll()
        {
            bool overflow = scroll.content.rect.height > scroll.viewport.rect.height + 1f;
            scrollUp.gameObject.SetActive(overflow);
            scrollDown.gameObject.SetActive(overflow);
            scrollUp.interactable = scroll.verticalNormalizedPosition < .999f;
            scrollDown.interactable = scroll.verticalNormalizedPosition > .001f;
        }

        private void Update()
        {
            if (listening == null || captured == null)
                return;
            if (captured.keyCode != Key.Escape)
                Assign(listening, binding, "<Keyboard>/" + captured.name);
            StopListening();
            Refresh();
        }

        // Listen across keyboards. Apply changes in Update, outside the input event.
        private void Capture(InputControl control)
        {
            if (control is KeyControl key && captured == null)
                captured = key;
        }

        private void LateUpdate()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (focused == selected)
                return;
            focused = selected;
            if (selected == null || !selected.transform.IsChildOf(scroll.content))
                return;
            var item = selected.GetComponentInParent<PreferenceRowView>();
            if (item == null)
                return;
            TitleListView.Reveal(scroll, item.transform);
        }

        private void StopListening()
        {
            if (listening != null)
                GameplayBindings.Listen(false);
            buttonSubscription?.Dispose();
            buttonSubscription = null;
            captured = null;
            listening = null;
        }

        private void Assign(InputAction action, int index, string path)
        {
            if (GameplayBindings.Assign(action, index, path, out string conflict))
                GameplayBindings.Save(action.actionMap);
            else
                notice = string.Format(Locale.Text("이미 사용 중인 키다 · {0}"), conflict);
        }

        private void Refresh()
        {
            for (int i = 0; i < categories.Length; i++)
            {
                var caption = categories[i].GetComponentInChildren<TMP_Text>();
                caption.text = Locale.Text(Titles[i]);
                UiActionView.ShowChoice(categories[i], caption, activeChoice, i == tab);
            }
            count = 0;
            switch (tab)
            {
                case 0:
                    Percent("말풍선 표시 시간", Speech, 100, 100, 200, 25);
                    Toggle("시간 표시", SettingsWindowView.Clock24HourKey, "12시간제", "24시간제");
                    Toggle("온도 단위", Fahrenheit, "섭씨 °C", "화씨 °F");
                    break;
                case 1:
                    int volume = Mathf.RoundToInt(AudioListener.volume * 100f);
                    Step("전체 음량", volume + "%", d =>
                    {
                        AudioListener.volume = Mathf.Clamp(volume + d * 5, 0, 100) / 100f;
                        PlayerPrefs.SetFloat(SettingsWindowView.VolumeKey, AudioListener.volume);
                    }, volume > 0, volume < 100);
                    Percent("배경음악", GameAudio.Music, 60, apply: GameAudio.Apply);
                    Percent("효과음 (SFX)", GameAudio.Effects, 80, apply: GameAudio.PreviewEffect);
                    Percent("인터페이스", GameAudio.Interface, 70, apply: GameAudio.Apply);
                    Toggle("자막 표시", GameAudio.Subtitles, apply: GameAudio.PreviewCaption);
                    Toggle("폐쇄 자막", GameAudio.ClosedCaptions, apply: GameAudio.PreviewCaption);
                    Percent("자막 크기", GameAudio.CaptionSize, 100, 75, 175, 25, GameAudio.PreviewCaption);
                    break;
                case 2:
                    VideoPreferences.Draw(this, resolutions);
                    break;
                case 3:
                    Percent("카메라 회전 감도", Sensitivity, 100, 25, 200, 25);
                    Toggle("좌우 회전 반전", Horizontal);
                    Toggle("상하 회전 반전", Vertical);
                    foreach (var (action, index) in GameplayBindings.Keys(editable.FindActionMap("Gameplay", true)))
                    {
                        if (action.name == "Cancel")
                            continue;
                        string current = listening == action && index == binding ? "입력 대기" : GameplayBindings.Display(action, index);
                        Pair(GameplayBindings.Label(action, index), current, "기본값", listening == action && binding == index ? 0 : -1, button =>
                        {
                            if (button == 1)
                            {
                                Assign(action, index, action.bindings[index].path);
                                return;
                            }
                            listening = action;
                            binding = index;
                            buttonSubscription = InputSystem.onAnyButtonPress.Call(Capture);
                            GameplayBindings.Listen(true);
                            EventSystem.current?.SetSelectedGameObject(null);
                        });
                    }
                    break;
                case 4:
                    Toggle("UI 읽어주기", UiNarrator.Preference, apply: UiNarrator.Preview);
                    Choice("색약 보정", VideoPreferences.Filter, 0, new[] { "끄기", "적색약", "녹색약", "청색약" },
                        VideoPreferences.ApplyFilter);
                    Toggle("시점 전환 줄이기", Motion);
                    Toggle("큰 채팅 글자", Chat, apply: VillageChatView.RefreshSize);
                    break;
                case 5:
                    Choice("국가 및 지역", Locale.CountryKey, 0, Locale.Countries, Locale.UseCountry);
                    Pair("표시 언어", "한국어", "English", Locale.English ? 1 : 0, Locale.SetLanguage);
                    break;
            }
            for (int i = count; i < rows.Count; i++)
                rows[i].gameObject.SetActive(false);
            string help = tab switch
            {
                3 => listening != null ? "새 키 입력 · Esc로 취소" : "바꿀 키를 선택한 뒤 새 키 누르기.",
                4 when Enabled(UiNarrator.Preference) && !UiNarrator.Available => "이 기기에서는 음성 읽기를 사용할 수 없습니다.",
                5 => "국가를 선택하면 기본 언어도 바뀝니다.",
                _ => "변경한 설정은 바로 적용됩니다."
            };
            hint.text = notice ?? Locale.Text(help);
            UpdateSection();
            RefreshSample();
        }

        // Short settings lists have room for a live sample. Keep it out of the
        // scroll content so switching to controls never changes its scroll range.
        private void RefreshSample()
        {
            foreach (var entry in samples)
                entry.Value.transform.parent.gameObject.SetActive(entry.Key == tab);
            if (tab != 0 && tab != 4 && tab != 5) return;

            if (!samples.TryGetValue(tab, out var sample))
            {
                var scene = tab switch
                {
                    0 => JournalScene.Gameplay,
                    4 => JournalScene.Accessibility,
                    _ => JournalScene.Language
                };
                float top = count * 58 + 12;
                float height = 400 - top;
                var frame = JournalIllustration.Place(scroll.viewport, scene, 3, top, 473, height - 3);
                VillageUiElements.Panel("Caption", frame, 5, height - 52, 463, 44, new Color32(7, 27, 34, 215), false);
                sample = VillageUiElements.Label("Settings example", frame, hint, 12, height - 52, 449, 44,
                    18, UiActionView.Ink(false), TextAlignmentOptions.Center);
                samples.Add(tab, sample);
            }
            sample.fontSize = tab == 4 && LargeChat ? 22.5f : 18;
            sample.text = tab switch
            {
                0 => (Locale.English ? "Preview" : "표시 예시") + "    " +
                    VillageClockView.TimeLabel(21 * 60 + 30) + "    ·    " + Temperature(12),
                4 => Locale.English ? "Chat preview    See you at the campfire!" : "채팅 예시    모닥불 앞에서 만나요!",
                _ => Locale.English ? "Welcome to the village!" : "마을에 오신 것을 환영합니다!"
            };
        }

        private PreferenceRowView Next()
        {
            if (rows.Count == count)
                rows.Add(Instantiate(template, scroll.content));
            var row = rows[count++];
            row.gameObject.SetActive(true);
            return row;
        }

        private void Change(Action<int> action, int direction)
        {
            StopListening();
            notice = null;
            action(direction);
            Refresh();
        }

        internal void Step(string name, string value, Action<int> action, bool lower = true, bool higher = true) =>
            Next().Step(name, value, d => Change(action, d), lower, higher);

        internal void Pair(string name, string left, string right, int selected, Action<int> action) =>
            Next().Pair(name, left, right, selected, activeChoice, d => Change(action, d));

        internal void Choice(string name, string key, int fallback, string[] values, Action apply)
        {
            int current = Level(key, fallback, 0, values.Length - 1);
            Step(name, Locale.Text(values[current]), d =>
            {
                PlayerPrefs.SetInt(key, (current + d + values.Length) % values.Length);
                apply();
            }, values.Length > 1, values.Length > 1);
        }

        private void Percent(string name, string key, int fallback, int min = 0, int max = 100, int step = 5, Action apply = null)
        {
            int current = Level(key, fallback, min, max);
            Step(name, $"{current}%", d =>
            {
                PlayerPrefs.SetInt(key, Mathf.Clamp(current + d * step, min, max));
                apply?.Invoke();
            }, current > min, current < max);
        }

        internal void Toggle(string name, string key, string off = "Off", string on = "On",
            bool fallback = false, Action apply = null)
        {
            int selected = PlayerPrefs.GetInt(key, fallback ? 1 : 0);
            Pair(name, off, on, selected, d =>
            {
                PlayerPrefs.SetInt(key, d);
                apply?.Invoke();
            });
        }
    }
}
