using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // Reuse the skill balloon artwork, without the skill's cancel or tracking behaviour.
    internal sealed class CookingBubble
    {
        internal readonly RectTransform Root;
        private readonly CanvasGroup group;
        private readonly Button button;
        private readonly HoldButton hold;
        private readonly Image icon, ring, tag;
        private readonly TMP_Text caption, symbol, detail;
        private readonly VesselGauge gauge;
        private readonly RectTransform book, bin;
        private bool enabled;
        private int releasedFrame = -1;

        internal CookingBubble(VillageHud hud, Transform parent, TMP_Text font)
        {
            Root = Rect("Choice", parent, 0, 0, 110, 134);
            Root.pivot = new Vector2(.5f, .5f);
            group = Root.gameObject.AddComponent<CanvasGroup>();
            var hit = AddGraphic<Image>(Root);
            hit.color = Color.clear;
            var disc = Panel("Disc", Root, 19, 0, 72, 72, Color.white, false);
            disc.sprite = hud.Library.SkillBalloon.GetComponent<Image>().sprite;
            ring = Panel("Rim", Root, 19, 0, 72, 72, Color.white, false);
            ring.sprite = hud.Library.SkillBalloon.Progress.sprite;
            icon = Panel("Item", Root, 33, 14, 44, 44, Color.white, false);
            icon.preserveAspect = true;
            symbol = Text("Symbol", 1, 70, 37, Color.white);
            book = Rect("Book", Root, 35, 21, 40, 30);
            for (int side = 0; side < 2; ++side)
            {
                var leaf = Panel("Page", book, 21 * side, 1, 19, 27, new Color32(255, 236, 191, 255), false);
                for (int line = 0; line < 3; ++line)
                    Panel("Line", leaf.transform, 4, 6 + line * 6, line == 2 ? 7 : 11, 2, new Color32(121, 86, 52, 255), false);
            }
            bin = Rect("Trash", Root, 39, 17, 32, 38);
            var red = new Color32(255, 152, 125, 255);
            Panel("Handle", bin, 10, 0, 12, 4, red, false);
            Panel("Lid", bin, 0, 5, 32, 4, red, false);
            Panel("Can", bin, 4, 11, 24, 25, red, false);
            for (int i = 0; i < 3; i++)
                Panel("Groove", bin, 9 + 6 * i, 15, 2, 16, new Color32(94, 57, 52, 255), false);
            tag = Panel("Caption", Root, 1, 74, 108, 32, Color.white, false);
            Bubble(tag, hud.Library);
            tag.color = new Color32(23, 39, 48, 236);
            caption = Text("Name", 75, 29, 16, Color.white);
            detail = Text("Detail", 99, 21, 13, new Color32(255, 225, 157, 255));
            gauge = new VesselGauge(Root, 12, 120, 86, 9);
            button = Root.gameObject.AddComponent<Button>();
            button.targetGraphic = disc;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = new Color32(31, 53, 64, 249);
            colors.highlightedColor = new Color32(56, 99, 113, 255);
            colors.pressedColor = new Color32(154, 103, 51, 255);
            colors.disabledColor = new Color32(49, 56, 61, 255);
            colors.fadeDuration = .08f;
            button.colors = colors;
            hold = Root.gameObject.AddComponent<HoldButton>();

            TMP_Text Text(string name, int y, int height, int size, Color color)
            {
                var t = Label(name, Root, font, 5, y, 100, height, size, color, TextAlignmentOptions.Center);
                t.enableAutoSizing = true;
                t.fontSizeMin = 11;
                t.fontSizeMax = size;
                t.overflowMode = TextOverflowModes.Ellipsis;
                return t;
            }
        }

        internal void Bind(string name, string label, string glyph, Sprite sprite, Action click, string reason,
            string note, string material, int ml, int capacity, Action<Component> begin, Action<Component> release, VesselContents held)
        {
            Root.name = name;
            Root.gameObject.SetActive(true);
            caption.text = label;
            detail.text = note ?? "";
            detail.enabled = !string.IsNullOrEmpty(note);
            tag.rectTransform.sizeDelta = new Vector2(108, capacity > 0 ? 60 : detail.enabled ? 50 : 32);
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            symbol.text = sprite == null && glyph != "book" && glyph != "trash" ? glyph : "";
            book.gameObject.SetActive(glyph == "book");
            bin.gameObject.SetActive(glyph == "trash");
            if (held.Mixed) gauge.ShowParts(held.Portions().Select(p => (p.id, p.ml)), capacity);
            else if (capacity > 0) gauge.Show(material, ml, capacity);
            else gauge.Hide();
            enabled = string.IsNullOrEmpty(reason);
            ring.color = enabled ? new Color32(234, 199, 107, 255) : new Color32(170, 175, 177, 255);
            button.onClick.RemoveAllListeners();
            UiActionView.SetAvailability(button, reason);
            // A synchronous final sip can rebind this same bubble to Back
            // during PointerUp, before Unity sends PointerClick.
            if (click != null) button.onClick.AddListener(() =>
            {
                if (releasedFrame != Time.frameCount && button.IsInteractable()) click();
            });
            hold.Bind(begin, release == null ? null : owner =>
            {
                releasedFrame = Time.frameCount;
                release(owner);
            });
        }

        internal void Reveal(float progress)
        {
            float t = Mathf.SmoothStep(0, 1, progress);
            group.alpha = t * (enabled ? 1 : .64f);
            group.blocksRaycasts = t > .8f;
            Root.localScale = Vector3.one * Mathf.Lerp(.68f, 1, t);
        }
    }
}
