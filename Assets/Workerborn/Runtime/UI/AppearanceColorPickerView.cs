using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class AppearanceColorPickerView : MonoBehaviour
    {
        [Serializable] private sealed class Channel
        {
            public AppearanceControl part;
            public Button button;
            public Image swatch;
        }
        [Serializable] private sealed class Preset
        {
            public Button button;
            public Image swatch;
        }

        [SerializeField] private Channel[] channels;
        [SerializeField] private Preset[] presets;
        [SerializeField] private AppearanceHueWheel wheel;
        [SerializeField] private AppearanceSliderView brightness;
        [SerializeField] private Image currentColor;
        [SerializeField] private TMP_Text colorValue;
        [SerializeField] private Button defaultColor;
        [SerializeField] private TMP_Text channelTitle;

        private static readonly Color selected = new Color(.44f, .77f, .79f, 1f);
        private static readonly Color paper = new Color(1f, .98f, .92f, 1f);
        private static readonly int[] hair = { 0x241F20, 0x49312B, 0x734936, 0xAD774A, 0xDBC387, 0xEEE4CB,
            0x9C3942, 0xD97952, 0x9A6EBA, 0x4779AD, 0x6BA58F, 0xB9A5AA };
        private static readonly int[] eyes = { 0x3D2820, 0x795031, 0xB68C41, 0xD2CBAC, 0x6E9B58, 0x3E9F99,
            0x517BB3, 0x95C9DD, 0x8655AE, 0xB04F64, 0xC76C47, 0x999DA3 };
        private static readonly int[] skin = { 0xFFF0DE, 0xF4D9C1, 0xF0C6AF, 0xDDA98B, 0xCA9673, 0xB98159,
            0xAA7150, 0x915D45, 0x794C37, 0x613D31, 0x503025, 0x39251F };
        private static readonly int[] legacyHair = { 0x45252F, 0x553B31, 0x5373A4, 0xCBB574, 0x598D66,
            0xD8D7C5, 0xC46F3B, 0xC887A7, 0x775D9F, 0x9A3942 };
        private static readonly int[] legacyEye = { 0x7589A4, 0xB69049, 0xD8D7C9, 0x9A70A6, 0x65B7AF, 0xBC5962 };
        private static readonly int[] legacySkin = { 0xEBC8C1, 0xEBC8C1, 0xF5DFDB, 0xAF8C7E };

        private AppearanceControl active = AppearanceControl.HairColor;
        private Action<AppearanceControl, int> apply;
        private CharacterLook look;
        private float hue, saturation, value;
        private bool supported, publishing;

        internal bool Bind(Action<AppearanceControl, int> change)
        {
            apply = change;
            if (channels == null || channels.Length != 5 || presets == null || presets.Length != 12 ||
                wheel == null || brightness == null || currentColor == null || colorValue == null || channelTitle == null)
                return false;
            bool BindButton(Button button, Action action)
            {
                if (button == null)
                    return false;
                button.onClick ??= new Button.ButtonClickedEvent();
                button.targetGraphic ??= button.GetComponent<Graphic>();
                button.onClick.AddListener(() => action());
                return button.targetGraphic != null;
            }
            foreach (var entry in channels)
            {
                var channel = entry;
                if (channel.swatch == null || !BindButton(channel.button, () =>
                {
                    if (!supported)
                        return;
                    active = channel.part;
                    ReadColor();
                    ShowControls();
                }))
                    return false;
            }
            for (int i = 0; i < presets.Length; i++)
            {
                int index = i;
                if (presets[i].swatch == null || !BindButton(presets[i].button, () =>
                {
                    if (supported)
                        apply(active, Palette[index] + 1);
                }))
                    return false;
            }
            return BindButton(defaultColor, () => { if (supported) apply(active, 0); }) &&
                wheel.Bind((h, s) => { hue = h; saturation = s; Publish(); }) &&
                brightness.Bind(0, 100, n => { value = n / 100f; Publish(); }, 100);
        }

        private int[] Palette => active == AppearanceControl.SkinColor ? skin : active == AppearanceControl.EyeColor ? eyes : hair;

        private static int DisplayTint(CharacterLook look, AppearanceControl channel)
        {
            int custom = channel == AppearanceControl.HairAccentColor ? look.EffectiveHairAccentTint : look.TintOf(channel);
            if (custom != 0)
                return custom;
            return channel switch
            {
                AppearanceControl.HairColor or AppearanceControl.HairAccentColor => legacyHair[look.hairColor] + 1,
                AppearanceControl.EyeColor => legacyEye[look.eyeColor] + 1,
                AppearanceControl.SkinColor => legacySkin[look.skinColor] + 1,
                _ => 0x4A2939 + 1
            };
        }

        internal void Refresh(CharacterLook next, bool enabled)
        {
            look = next;
            supported = enabled;
            if (!publishing)
                ReadColor();
            ShowControls();
        }

        private void ReadColor()
        {
            Color.RGBToHSV(P09TintMaterials.TintColor(DisplayTint(look, active)), out hue, out saturation, out value);
        }

        private void Publish()
        {
            if (!supported)
                return;
            publishing = true;
            apply(active, P09TintMaterials.Pack(Color.HSVToRGB(hue, saturation, value)));
            publishing = false;
        }

        private void ShowControls()
        {
            channelTitle.text = CharacterLook.LabelOf(active);
            foreach (var channel in channels)
            {
                channel.swatch.color = P09TintMaterials.TintColor(DisplayTint(look, channel.part));
                channel.button.interactable = supported;
                channel.button.targetGraphic.color = active == channel.part ? selected : paper;
            }
            int[] palette = Palette;
            int tint = look.TintOf(active);
            for (int i = 0; i < presets.Length; i++)
            {
                presets[i].swatch.color = P09TintMaterials.TintColor(palette[i] + 1);
                presets[i].button.interactable = supported;
                presets[i].button.targetGraphic.color = tint == palette[i] + 1 ? selected : paper;
            }

            int current = DisplayTint(look, active);
            currentColor.color = P09TintMaterials.TintColor(current);
            colorValue.text = tint != 0
                ? "#" + (tint - 1).ToString("X6", CultureInfo.InvariantCulture)
                : active == AppearanceControl.HairAccentColor && look.hairTint != 0
                    ? "머리 1과 동일"
                    : (active == AppearanceControl.BrowColor || look.ValueOf(active) == 0
                        ? "기본 색상" : CharacterLook.DisplayValue(active, look.ValueOf(active)));
            defaultColor.interactable = supported;
            wheel.Show(hue, saturation, supported);
            brightness.Refresh(Mathf.RoundToInt(value * 100f), supported);
        }
    }
}
