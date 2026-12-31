using System.Collections.Generic;
using TMPro;
using UnityEngine.UI;
using UnityEngine;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    public sealed class ItemTooltipView : VillageWindowView
    {
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text description;
        private TMP_Text grade;
        private Image frame, portrait, shade, divider;
        private RectTransform body;
        private float width, y;
        private int used;
        private readonly List<(TMP_Text label, TMP_Text amount, Image fill)> lines = new();

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            body = (RectTransform)title.transform.parent;
            width = body.rect.width - 6;
            Place(body, 12, 43, width, body.rect.height);
            var top = (RectTransform)transform.Find("Title bar");
            var header = top.GetComponentInChildren<TMP_Text>(true);
            Place(header.rectTransform, 11, 4, width - 64, 28);
            header.color = new Color32(255, 247, 230, 255);
            header.fontSize = 17;
            header.alignment = TextAlignmentOptions.MidlineLeft;
            var skin = hud.GetComponentInChildren<PlayerStatusView>(true).GetComponent<Image>();
            var surface = GetComponent<Image>();
            surface.sprite = skin.sprite;
            surface.type = Image.Type.Sliced;
            top.GetComponent<Image>().color = Color.clear;
            var lining = transform.Find("Frame").GetComponent<Image>();
            lining.enabled = false;
            shade = Panel("Rarity tint", transform, 0, 0, 0, 0, Color.clear, false);
            shade.rectTransform.SetSiblingIndex(1);
            TrailArt.Stretch(shade.rectTransform, 5);
            frame = Panel("Icon frame", body, 0, 1, 48, 48, Color.white, false);
            portrait = Panel("Icon", frame.transform, 5, 5, 38, 38, Color.white, false);
            grade = Label("Rarity", body, title, width - 50, 0, 50, 49, 13, Color.white, TextAlignmentOptions.Right);
            grade.enableAutoSizing = true;
            grade.fontSizeMax = 13;
            grade.fontSizeMin = 10;
            title.enableAutoSizing = true;
            title.fontSizeMin = 12;
            title.fontSizeMax = 18;
            title.textWrappingMode = TextWrappingModes.Normal;
            title.alignment = TextAlignmentOptions.MidlineLeft;
            TrailArt.Outline(title);
            divider = Panel("Description rule", body, 0, 0, width, 1, TrailArt.Gold, false);
            description.fontSize = 14;
            description.textWrappingMode = TextWrappingModes.Normal;
            description.alignment = TextAlignmentOptions.TopLeft;
        }

        public void Show(ItemSpec item, int quantity = 0, string trade = null, EquipmentCondition condition = default)
        {
            var definition = Game.Settings.FindItem(item.Id);
            if (item.MaxDurability > 0) condition = condition.ForItem(item);
            ItemArt.Show(portrait, definition, condition, Hud.FemaleCut);
            Begin(item.Name, definition);
            string info = item.Description;
            var kitchen = Game?.State?.Rules.Kitchen;
            var contents = condition.contents;
            if (item.MaxDurability > 0)
            {
                Stat("내구도", $"{condition.durability:N0} / {item.MaxDurability:N0}",
                    (float)condition.durability / item.MaxDurability, new Color32(42, 132, 107, 255));
                Stat("오염도", $"{condition.contamination} / 100", condition.contamination / 100f, new Color32(163, 96, 56, 255));
            }
            if (item.IsFood && contents.Empty)
            {
                var serving = Game.State.Serving(item);
                Stat("포만감", $"+{serving.Fullness:N0}");
                if (serving.Nourishment > 0) Stat("영양", $"+{serving.Nourishment:0.##}");
            }
            if (item.HealthRestore > 0) Stat("생명력 회복", $"+{item.HealthRestore:N0}");
            if (item.IngredientMl > 0) Stat("조리량", $"{item.IngredientMl} mL / 개");
            if (item.CapacityMl > 0)
            {
                string material = contents.Empty ? "비어 있음" : kitchen?.Name(contents) ?? contents.id;
                Stat(material, $"{contents.ml:N0} / {item.CapacityMl:N0} mL  ({VesselGauge.Percent(contents.ml, item.CapacityMl)})",
                    (float)contents.ml / item.CapacityMl, VesselGauge.Tint(contents.id));
                if (contents.Mixed)
                    foreach (var part in contents.parts)
                        Stat(kitchen?.Name(part.Contents) ?? part.id, $"{part.ml:N0} mL  ({VesselGauge.Percent(part.ml, contents.ml)})");
            }
            if (Game?.State?.Edible(contents) == true)
            {
                var serving = Game.State.Serving(contents);
                Stat("포만감", $"+{System.Math.Ceiling(serving.Fullness)}");
                if (serving.Nourishment > 0) Stat("영양", $"+{serving.Nourishment:0.##}");
                if (contents.ingredients is { Length: > 0 })
                    info += $"\n재료  " + string.Join(", ", System.Array.ConvertAll(contents.ingredients, kitchen.Name));
            }
            if (quantity > 0) Stat($"수량 {quantity:N0}", $"개당 {item.Price:N0} Gold");
            foreach (var region in item.DyeRegions)
            {
                string finish = "기본색";
                if (condition.DyeFor(region.id) is ItemDyeChoice choice &&
                    ItemDyeCatalog.TryResolve(region.material, choice.method, choice.color, out var method, out var color))
                    finish = method.Label + " · " + color.Label;
                info += $"\n{region.label} ({ItemDyeCatalog.MaterialName(region.material)})  {finish}";
            }
            if (!string.IsNullOrEmpty(trade)) info += "\n\n" + trade;
            Finish(info);
        }

        internal void Show(string name, string info, Sprite artwork = null)
        {
            portrait.GetComponent<ItemArt>()?.Clear();
            portrait.sprite = artwork;
            portrait.enabled = true;
            portrait.preserveAspect = true;
            Begin(name, null);
            Finish(info);
        }

        private void Begin(string caption, ItemDefinition definition)
        {
            bool icon = portrait.sprite != null;
            frame.gameObject.SetActive(icon);
            ItemArt.Frame(frame, definition);
            var rarity = definition?.Rarity ?? ItemRarity.Common;
            grade.text = definition == null ? "" : ItemArt.Grade(rarity);
            title.color = grade.color = ItemArt.Tint(rarity);
            var color = title.color;
            color.a = rarity == ItemRarity.Common ? 0 : .085f;
            shade.color = color;
            float left = icon ? 56 : 0;
            Place(title.rectTransform, left, 0, width - left - (definition == null ? 0 : 52), 49);
            title.text = caption;
            used = 0;
            y = 55;
        }

        private void Stat(string caption, string text, float fraction = 0, Color color = default)
        {
            if (used == lines.Count)
            {
                var key = Label("Stat", body, description, 0, y, 82, 23, 14, Color.white, TextAlignmentOptions.Left);
                var track = Panel("Gauge", key.transform, 84, 0, width - 84, 23, TrailArt.Ink, false);
                var bar = Panel("Fill", track.transform, 1, 1, 0, 21, color, false);
                var value = Label("Value", track.transform, description, 2, 0, width - 88, 23, 14, Color.white, TextAlignmentOptions.Center);
                foreach (var label in new[] { key, value })
                {
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 10;
                    label.fontSizeMax = 14;
                }
                TrailArt.Outline(value);
                lines.Add((key, value, bar));
            }
            var line = lines[used++];
            line.label.gameObject.SetActive(true);
            line.label.text = caption;
            line.amount.text = text;
            line.fill.color = color;
            line.fill.rectTransform.sizeDelta = new Vector2((width - 86) * Mathf.Clamp01(fraction), 21);
            y += 27;
        }

        private void Finish(string info)
        {
            for (int i = used; i < lines.Count; i++) lines[i].label.gameObject.SetActive(false);
            divider.rectTransform.anchoredPosition = new Vector2(0, -y - 3);
            y += 12;
            description.text = info;
            float height = Mathf.Max(19, description.GetPreferredValues(info, width, Mathf.Infinity).y);
            Place(description.rectTransform, 0, y, width, height);
            body.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + height);
            SetExpandedHeight(43 + y + height + 16);
        }
    }
}
