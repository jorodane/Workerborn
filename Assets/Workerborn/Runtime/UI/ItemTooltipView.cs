using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace Workerborn
{
    public sealed class ItemTooltipView : VillageWindowView
    {
        [SerializeField]
        private TMP_Text title;
        [SerializeField]
        private TMP_Text description;
        private float defaultHeight;
        private float defaultTextHeight;
        private float frameHeight;
        private VesselGauge gauge;
        private Image portrait;
        private Vector2 titleStart, titleSize;

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            titleStart = title.rectTransform.anchoredPosition;
            titleSize = title.rectTransform.sizeDelta;
            portrait = VillageUiElements.Panel("Icon", title.transform.parent, 0, 0, 30, 30, Color.white, false);
            portrait.preserveAspect = true;
            portrait.enabled = false;
            defaultHeight = Rect.rect.height;
            defaultTextHeight = description.rectTransform.rect.height;
            frameHeight = defaultHeight - defaultTextHeight;
        }

        public void Show(ItemSpec item, int quantity = 0, string trade = null, EquipmentCondition condition = default)
        {
            string info = item.Description;
            var kitchen = Game?.State?.Rules.Kitchen;
            var contents = condition.contents;
            if (item.IngredientMl > 0) info += $"\n조리량  {item.IngredientMl} mL / 개";
            if (item.CapacityMl > 0)
            {
                string material = contents.Empty ? "비어 있음" : kitchen?.Name(contents) ?? contents.id;
                info += $"\n{material}   {contents.ml:N0} / {item.CapacityMl:N0} mL  ({VesselGauge.Percent(contents.ml, item.CapacityMl)})";
                if (contents.Mixed)
                    foreach (var part in contents.parts)
                        info += $"\n{kitchen?.Name(part.Contents) ?? part.id}   {part.ml:N0} mL  ({VesselGauge.Percent(part.ml, contents.ml)})";
            }
            if (Game?.State?.Edible(contents) == true)
            {
                info += $"\n포만감 +{System.Math.Ceiling(Game.State.Serving(contents).Fullness)}";
                if (contents.ingredients is { Length: > 0 })
                    info += "\n재료  " + string.Join(", ", System.Array.ConvertAll(contents.ingredients, kitchen.Name));
            }
            if (item.HealthRestore > 0)
                info += $"\n생명력 회복량  {item.HealthRestore:N0}";
            if (item.MaxDurability > 0)
            {
                condition = condition.ForItem(item);
                info += $"\n내구도  {condition.durability:N0}/{item.MaxDurability:N0}   ·   오염도  {condition.contamination}%";
            }
            foreach (var region in item.DyeRegions)
            {
                string finish = "기본색";
                if (condition.DyeFor(region.id) is ItemDyeChoice choice &&
                    ItemDyeCatalog.TryResolve(region.material, choice.method, choice.color, out var method, out var color))
                    finish = method.Label + " · " + color.Label;
                info += $"\n{region.label} ({ItemDyeCatalog.MaterialName(region.material)})  {finish}";
            }
            if (quantity > 0)
                info += $"\n\n수량 {quantity:N0}   ·   개당 {item.Price:N0} Gold";
            if (!string.IsNullOrEmpty(trade))
                info += "\n\n" + trade;
            Show(item.Name, info, Game.Settings.FindItem(item.Id)?.IconFor(Hud.FemaleCut));
            if (item.CapacityMl > 0)
            {
                var area = description.rectTransform;
                gauge ??= new VesselGauge(area, 0, 0, area.rect.width, 14);
                gauge.Below(area);
                gauge.Show(contents.id, contents.ml, item.CapacityMl);
                SetExpandedHeight(frameHeight + area.rect.height + 22);
            }
        }

        internal void Show(string name, string info, Sprite artwork = null)
        {
            portrait.sprite = artwork;
            portrait.enabled = artwork != null;
            var inset = artwork == null ? Vector2.zero : Vector2.right * 38;
            title.rectTransform.anchoredPosition = titleStart + inset;
            title.rectTransform.sizeDelta = titleSize - inset;
            title.enableAutoSizing = true;
            title.fontSizeMin = 12;
            title.fontSizeMax = 19;
            gauge?.Hide();
            title.text = name;
            description.text = info;
            float height = description.GetPreferredValues(description.text, description.rectTransform.rect.width, Mathf.Infinity).y;
            description.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(defaultTextHeight, height));
            SetExpandedHeight(Mathf.Max(defaultHeight, height + frameHeight));
        }
    }
}
