using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // The hit area stays fixed while the key face and its legend travel together.
    internal sealed class Keycap
    {
        private readonly Image face;
        private readonly TMP_Text legend;
        private readonly float height, top;
        private bool pressed;
        internal RectTransform Rect => face.rectTransform;

        internal Keycap(Transform parent, TMP_Text style, float x, float y, float width, float height, float size)
        {
            this.height = height;
            top = y;
            face = Panel("Key", parent, x, y, width, height, Color.white, false);
            face.sprite = TrailArt.Get("Keycap");
            face.type = Image.Type.Sliced;
            legend = Label("Binding", Rect, style, 0, 0, width, height, size, Color.white, TextAlignmentOptions.Center);
            TrailArt.Stretch(legend.rectTransform);
            legend.rectTransform.offsetMin = new Vector2(2, 2);
            legend.rectTransform.offsetMax = new Vector2(-2, 0);
            legend.enableAutoSizing = true;
            legend.fontSizeMax = size;
            legend.fontSizeMin = size * .65f;
        }

        internal void Show(string text, bool rightAligned = false)
        {
            bool visible = !string.IsNullOrEmpty(text);
            face.gameObject.SetActive(visible);
            if (!visible) return;
            legend.text = text;
            if (rightAligned)
            {
                Rect.pivot = Vector2.one;
                Rect.sizeDelta = new Vector2(Mathf.Max(height, Mathf.Min(56, text.Length * 8 + 7)), height);
            }
        }

        internal void Press(bool down)
        {
            if (pressed == down) return;
            pressed = down;
            float offset = down ? Mathf.Min(3, height * .12f) : 0;
            Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height - offset);
            face.color = down ? new Color32(255, 216, 137, 255) : Color.white;
            legend.rectTransform.offsetMin = new Vector2(2, down ? 0 : 2);
            // Keycaps with a top pivot retain the same bottom edge.
            Rect.anchoredPosition = new Vector2(Rect.anchoredPosition.x, -top - offset);
            legend.color = down ? TrailArt.Gold : Color.white;
        }

        internal static bool DirectionHeld(InputAction movement, string direction)
        {
            if (movement == null || !movement.enabled) return false;
            foreach (var control in movement.controls)
            {
                if (control is not ButtonControl { isPressed: true } || control.device is not Keyboard) continue;
                int index = movement.GetBindingIndexForControl(control);
                if (index >= 0 && movement.bindings[index].name == direction) return true;
            }
            return false;
        }
    }
}
