using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal static class TrailArt
    {
        private static readonly Dictionary<string, Sprite> art = new();
        private static readonly Dictionary<Material, Material> outlines = new();
        internal const string AbilityHint = "어빌리티 포인트 · 스킬 승급에 사용합니다.";
        internal static readonly Color Gold = new Color32(234, 195, 115, 255);
        internal static readonly Color Ink = new Color32(17, 39, 43, 255);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            art.Clear();
            foreach (var mat in outlines.Values)
                if (mat != null) Object.Destroy(mat);
            outlines.Clear();
        }

        internal static Sprite Get(string key)
        {
            if (art.Count == 0)
                foreach (var pack in new[] { "TrailIcons", "TrailEmblems", "TrailDetails" })
                    foreach (var sprite in Resources.LoadAll<Sprite>(pack))
                        art[sprite.name] = sprite;
            return art.TryGetValue(key, out var result) ? result : null;
        }

        internal static Image Icon(Transform parent, string id, float x, float y, float size)
        {
            var image = Panel(id + " icon", parent, x, y, size, size, Color.white, false);
            image.preserveAspect = true;
            image.sprite = Get(id);
            return image;
        }

        // TMP's outline setters require an initialized font material instance.
        // Journal pages are composed while inactive, before TMP.Awake.
        internal static void Outline(TMP_Text text)
        {
            var source = text.fontSharedMaterial ?? text.font?.material;
            if (source == null || !source.HasProperty("_OutlineWidth")) return;
            if (!outlines.TryGetValue(source, out var mat) || mat == null)
            {
                mat = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetColor("_OutlineColor", Color.black);
                mat.SetFloat("_OutlineWidth", .28f);
                mat.EnableKeyword("OUTLINE_ON");
                outlines[source] = mat;
            }
            text.fontSharedMaterial = mat;
        }

        internal static void Stretch(RectTransform rect, float inset = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * inset;
            rect.offsetMax = -Vector2.one * inset;
        }

        internal static RectTransform Border(Transform parent, Color color, float width = 2, float inset = 0)
        {
            var rim = Rect("Rim", parent, 0, 0, 0, 0);
            Stretch(rim, inset);
            for (int i = 0; i < 4; i++)
            {
                var edge = Panel("Edge", rim, 0, 0, 0, 0, color, false).rectTransform;
                bool vertical = i >= 2;
                float side = i % 2;
                edge.anchorMin = vertical ? new Vector2(side, 0) : new Vector2(0, side);
                edge.anchorMax = vertical ? new Vector2(side, 1) : new Vector2(1, side);
                edge.pivot = vertical ? new Vector2(side, 0) : new Vector2(0, side);
                edge.sizeDelta = (vertical ? Vector2.right : Vector2.up) * width;
            }
            return rim;
        }

        internal static void Frame(Transform parent)
        {
            Border(parent, Ink, 4, -3);
            Border(parent, Gold, 1, -2);
            Border(parent, new Color(0, .05f, .09f, .38f), 2, 1);
        }

        internal static void Hint(Component target, string text, string action = null)
        {
            var hint = target.GetComponent<UiHoverHint>() ?? target.gameObject.AddComponent<UiHoverHint>();
            hint.Text = text;
            hint.Action = action;
        }

        internal static void Close(Button button, VillageUiLibrary library, bool square = false)
        {
            if (button.image == null) return;
            button.image.sprite = square ? library.activeTab : library.roundButton;
            button.image.type = square ? Image.Type.Sliced : Image.Type.Simple;
            button.image.color = square ? new Color32(207, 96, 95, 255) : new Color32(194, 66, 47, 255);
            var rect = (RectTransform)button.transform;
            var centre = rect.anchoredPosition + Vector2.Scale(Vector2.one * .5f - rect.pivot, rect.rect.size);
            float size = Mathf.Clamp(rect.rect.height, 23, square ? 40 : 34);
            rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = centre;
            rect.sizeDelta = Vector2.one * size;
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null)
            {
                text.enabled = false;
                text.raycastTarget = false;
            }
            var glyph = Panel("Close glyph", rect, 0, 0, size * .52f, size * .52f, Color.white, false);
            glyph.sprite = library.closeGlyph;
            glyph.preserveAspect = true;
            glyph.rectTransform.anchorMin = glyph.rectTransform.anchorMax = glyph.rectTransform.pivot = Vector2.one * .5f;
            glyph.rectTransform.anchoredPosition = Vector2.up * 1.5f;
            Hint(button, "닫기", "Cancel");
        }
    }
}
