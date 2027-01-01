using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    internal sealed class VesselGauge
    {
        private readonly Image track, fill;
        private readonly List<Image> segments = new();
        private readonly float width;
        internal VesselGauge(Transform parent, float x, float y, float width, float height)
        {
            this.width = width;
            track = Panel("Capacity", parent, x, y, width, height, new Color32(54, 73, 80, 255), false);
            fill = Panel("Contents", track.transform, 2, 2, width - 4, height - 4, Color.white, false);
            for (int i = 1; i < 10; i++)
                Panel("Graduation", track.transform, width * i / 10, 0, i == 5 ? 2 : 1, height * (i == 5 ? .78f : .44f),
                    new Color(1, 1, 1, .6f), false);
        }

        internal static Color Tint(string id) => id switch
        {
            "tin" => new Color32(186, 205, 218, 255),
            "molten" => new Color32(255, 147, 49, 255),
            VesselContents.Snow => new Color32(226, 246, 255, 255),
            VesselContents.Water => new Color32(84, 195, 213, 255),
            VesselContents.Mixture => new Color32(139, 208, 172, 255),
            ItemIds.Mushroom => new Color32(248, 168, 89, 255),
            "indigo" => new Color32(65, 96, 179, 255),
            "madder" => new Color32(181, 62, 49, 255),
            "mushroom_stock" => new Color32(168, 203, 116, 255),
            "mushroom_soup" => new Color32(255, 210, 120, 255),
            ItemIds.Salt => new Color32(231, 242, 246, 255),
            _ => Color.HSVToRGB(Hue(id), .49f, .96f)
        };

        private static float Hue(string id)
        {
            int hue = 0;
            if (id != null) foreach (char c in id) hue = (hue * 31 + c) % 360;
            return hue / 360f;
        }

        internal void ShowParts(IEnumerable<(string id, int ml)> portions, int capacity)
        {
            track.gameObject.SetActive(true);
            fill.gameObject.SetActive(false);
            int n = 0;
            float x = 2;
            foreach (var part in portions)
            {
                if (part.ml <= 0 || capacity <= 0) continue;
                if (n == segments.Count)
                {
                    var image = Panel("Material", track.transform, 0, 2, 0, fill.rectTransform.sizeDelta.y, Color.white, false);
                    image.transform.SetAsFirstSibling();
                    segments.Add(image);
                }
                var strip = segments[n++];
                float length = (width - 4) * part.ml / capacity;
                strip.gameObject.SetActive(true);
                strip.color = Tint(part.id);
                strip.rectTransform.anchoredPosition = new Vector2(x, -2);
                strip.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, length);
                x += length;
            }
            for (; n < segments.Count; ++n) segments[n].gameObject.SetActive(false);
        }

        // A small remainder should never look like an empty or full vessel.
        internal static string Percent(int ml, int capacity)
        {
            if (ml <= 0) return "0%";
            if (ml >= capacity) return "100%";
            float percentage = ml * 100f / capacity;
            if (percentage < .1f) return "<0.1%";
            if (percentage > 99.9f) return ">99.9%";
            return $"{percentage:0.#}%";
        }

        internal void Hide() => track.gameObject.SetActive(false);
        internal void Below(RectTransform area) => track.rectTransform.anchoredPosition = new Vector2(0, -area.rect.height - 4);
        internal void Show(string id, int ml, int capacity, bool right = false)
        {
            track.gameObject.SetActive(true);
            fill.gameObject.SetActive(true);
            foreach (var segment in segments) segment.gameObject.SetActive(false);
            float size = (width - 4) * Mathf.Clamp01((float)ml / capacity);
            var rect = fill.rectTransform;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size);
            rect.anchoredPosition = new Vector2(right ? width - 2 - size : 2, -2);
            fill.color = Tint(id);
        }
    }

    // The pointer traverses the approach strip first. During a pour only
    // the material actually left in the tool occupies the right of the scale.
    internal sealed class TransferView
    {
        private const int Width = 530, Start = 112, Span = 392;
        private readonly RectTransform root, marker, tool, stream;
        private readonly Image icon, flow;
        private readonly VesselGauge gauge;
        private readonly TMP_Text heading, progress, verb;
        private string material, targetName;
        private int targetInitial, targetCapacity;
        private readonly TMP_Text targetReading;
        private readonly VesselGauge targetGauge;

        internal void Counterpart(string name, int initial, int capacity)
        {
            targetName = name;
            targetInitial = initial;
            targetCapacity = capacity;
            targetReading.enabled = capacity > 0;
            root.sizeDelta = new Vector2(Width, capacity > 0 ? 197 : 146);
            if (capacity == 0) targetGauge.Hide();
        }

        internal TransferView(VillageHud hud)
        {
            root = Rect("Measure", hud.transform, 0, 0, Width, 146);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
            root.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            var bg = AddGraphic<Image>(root);
            WorkPanel(bg, hud.Library);
            bg.raycastTarget = false;
            var font = hud.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            Color ink = new Color32(255, 246, 222, 255);
            targetReading = Label("Other vessel", root, font, 24, 131, Width - 48, 25, 17, ink, TextAlignmentOptions.Center);
            targetGauge = new VesselGauge(root, 24, 160, Width - 48, 14);
            heading = Label("Material", root, font, 22, 13, 286, 28, 19, TrailArt.Gold, TextAlignmentOptions.MidlineLeft);
            progress = Label("Reading", root, font, 303, 13, 204, 28, 18, ink, TextAlignmentOptions.MidlineRight);
            progress.enableAutoSizing = true;
            progress.fontSizeMin = 14;
            progress.fontSizeMax = 18;
            Panel("Preparation", root, 24, 78, Start - 28, 20, new Color32(66, 93, 96, 255), false);
            gauge = new VesselGauge(root, Start, 78, Span, 20);
            marker = Panel("Contact", root, 24, 72, 4, 32, TrailArt.Gold, false).rectTransform;
            flow = Panel("Flow", root, 0, 0, 4, 12, Color.white, false);
            stream = flow.rectTransform;
            icon = Panel("Utensil", root, 0, 0, 38, 38, Color.white, false);
            icon.preserveAspect = true;
            tool = icon.rectTransform;
            tool.pivot = new Vector2(.5f, .5f);
            Label("Preparation label", root, font, 21, 104, 86, 24, 15, ink, TextAlignmentOptions.Center).text = "준비";
            verb = Label("Activity", root, font, Start, 104, Span, 24, 16, ink, TextAlignmentOptions.Center);
        }

        internal void Show(Vector2 size, string title, string id, Sprite sprite)
        {
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            float width = size.x - 20;
            root.localScale = Vector3.one * Mathf.Min(1, width / Width, size.y / 220);
            root.anchoredPosition = new Vector2(0, -size.y * .24f);
            heading.text = title;
            material = id;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            flow.color = VesselGauge.Tint(material);
        }

        internal void Draw(TransferMeasure measure, double elapsed, bool stopped = false, string hold = null)
        {
            int moved = measure.Amount(elapsed);
            int ml = measure.Remaining(moved);
            if (targetCapacity > 0)
            {
                int other = targetInitial + (measure.Pour ? moved : -moved);
                targetGauge.Show(material, other, targetCapacity);
                targetReading.text = $"{targetName}   {other:N0} / {targetCapacity:N0} mL   ·   {VesselGauge.Percent(other, targetCapacity)}";
            }
            float approach = Mathf.Clamp01((float)(elapsed / TransferMeasure.Preparation));
            float fraction = (float)ml / measure.Capacity;
            float contact = Start + Span * (measure.Pour ? 1 - fraction : fraction);
            float t = Mathf.SmoothStep(0, 1, approach);
            float x = approach < 1 ? Mathf.Lerp(24, Start - 4, approach) : contact;
            marker.anchoredPosition = new Vector2(x - 2, -72);
            flow.enabled = !stopped && approach >= 1 && moved < measure.Limit;
            stream.anchoredPosition = new Vector2(contact - 2, -64);
            tool.anchoredPosition = new Vector2(Mathf.Lerp(45, contact, t), -43 - 12 * t);
            tool.localRotation = Quaternion.Euler(0, 0, (measure.Pour ? 102 : -35) * t);
            gauge.Show(material, ml, measure.Capacity, measure.Pour);
            progress.text = $"{ml:N0} / {measure.Capacity:N0} mL  ·  {VesselGauge.Percent(ml, measure.Capacity)}";
            string action = measure.Pour ? "붓기" : "퍼내기";
            verb.text = hold != null ? $"{action}  ·  {hold} 길게 누르기" : stopped ? $"{action}   {moved:N0} mL" : approach < 1 ? $"{action}  ·  누른 채로 기다리자" :
                $"{action}   {moved:N0} mL   ·   " + (moved == measure.Limit ? "한도에 닿았다" : "손을 놓으면 멈춘다");
        }

        internal void Hide()
        {
            if (root != null) root.gameObject.SetActive(false);
        }
    }
}
