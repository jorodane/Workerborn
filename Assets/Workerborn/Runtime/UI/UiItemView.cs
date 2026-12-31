using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed class UiItemView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField]
        private Image icon;
        [SerializeField]
        private TMP_Text count;
        [SerializeField]
        private TMP_Text fallback;
        [SerializeField]
        private Image background;
        [SerializeField]
        private Button button;
        [SerializeField]
        private InventoryItemDrag pointer;
        [SerializeField]
        private GameObject saleOverlay;
        private VillageHud tooltipHud;
        private string tooltipItem;
        private int tooltipQuantity;
        private EquipmentCondition tooltipCondition;
        private QuantityAction? tradeTooltip;
        private bool personalListing;
        private readonly List<Image> dyeSwatches = new List<Image>();
        public RectTransform Rect => (RectTransform)transform;
        internal string DisplayedItemId => tooltipItem;

        public void Display(ItemDefinition definition, string itemId, int quantity, EquipmentCondition condition = default,
            bool femaleCut = false, bool grid = false)
        {
            tooltipItem = itemId;
            tooltipQuantity = quantity;
            tooltipCondition = condition;
            ItemArt.Frame(background, definition);
            ItemArt.Show(icon, definition, condition, femaleCut, grid);
            fallback.text = icon.sprite != null ? "" : ItemCatalog.Get(itemId).Name;
            count.text = !condition.contents.Empty ? $"{condition.contents.ml}mL" : quantity > 1 ? quantity.ToString("N0") : "";
            ShowDyeSwatches(condition.dyes is { Length: > 0 } && ItemCatalog.Contains(itemId) ? ItemCatalog.Get(itemId) : null, condition);
        }

        public void DisplayGrid(ItemDefinition definition, string itemId, int quantity, EquipmentCondition condition,
            bool femaleCut = false)
        {
            Display(definition, itemId, quantity, condition, femaleCut, grid: true);
            var label = count.rectTransform;
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.right;
            label.pivot = Vector2.right;
            label.anchoredPosition = new Vector2(-3, 1);
            label.sizeDelta = new Vector2(-5, 18);
            count.enableAutoSizing = true;
            count.fontSizeMax = 14;
            count.fontSizeMin = 9;
            count.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private void ShowDyeSwatches(ItemSpec item, EquipmentCondition condition)
        {
            int shown = 0;
            if (item != null && condition.dyes != null)
                foreach (var region in item.DyeRegions)
                {
                    if (condition.DyeFor(region.id) is not ItemDyeChoice choice ||
                        !ItemDyeCatalog.TryResolve(region.material, choice.method, choice.color, out _, out var color))
                        continue;
                    // A tiny pigment strip distinguishes individual dyed
                    // items without misleadingly tinting the entire icon.
                    if (shown >= 4)
                        break;
                    if (shown == dyeSwatches.Count)
                    {
                        var node = new GameObject("Dye swatch", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                        var rect = (RectTransform)node.transform;
                        rect.SetParent(transform, false);
                        rect.anchorMin = rect.anchorMax = Vector2.zero;
                        rect.pivot = Vector2.zero;
                        rect.sizeDelta = new Vector2(6, 6);
                        rect.anchoredPosition = new Vector2(2 + 7 * shown, 2);
                        var swatch = node.GetComponent<Image>();
                        swatch.raycastTarget = false;
                        dyeSwatches.Add(swatch);
                    }
                    var image = dyeSwatches[shown++];
                    image.color = new Color32((byte)(color.RGB >> 16), (byte)(color.RGB >> 8), (byte)color.RGB, 255);
                    image.gameObject.SetActive(true);
                }
            for (int i = shown; i < dyeSwatches.Count; i++)
                dyeSwatches[i].gameObject.SetActive(false);
        }

        internal void DisplayIcon(Sprite sprite, string name)
        {
            tooltipItem = null;
            ShowDyeSwatches(null, default);
            icon.GetComponent<ItemArt>()?.Clear();
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            fallback.text = icon.sprite != null ? "" : name;
            count.text = "";
        }

        internal void SetIconOpacity(float alpha)
        {
            var tint = icon.color;
            tint.a = alpha;
            icon.color = tint;
            icon.GetComponent<ItemArt>()?.SetOpacity(tint);
            fallback.alpha = alpha;
        }

        public void Inventory(VillageHud hud, InventoryEntry entry)
        {
            tooltipHud = hud;
            tradeTooltip = QuantityAction.Sell;
            personalListing = entry.IsListed;
            saleOverlay.SetActive(personalListing);
            pointer.enabled = true;
            pointer.Hud = hud;
            pointer.EntryId = entry.Id;
            button.onClick.RemoveAllListeners();
            background.raycastTarget = true;
        }

        public void Shop(VillageHud hud, Action action)
        {
            tooltipHud = hud;
            tradeTooltip = QuantityAction.Buy;
            personalListing = false;
            pointer.enabled = false;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => action());
            background.raycastTarget = true;
            button.interactable = true;
        }

        public void Passive(VillageHud inspect = null)
        {
            tooltipHud = inspect;
            tradeTooltip = null;
            personalListing = false;
            pointer.enabled = false;
            button.onClick.RemoveAllListeners();
            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
            button.interactable = false;
            background.raycastTarget = inspect != null;
        }

        internal void SetTradeTooltip(QuantityAction? action) => tradeTooltip = action;

        internal void ShowIconOnly(bool showQuantity = false)
        {
            Passive();
            background.enabled = false;
            count.enabled = showQuantity;
        }

        public void OnPointerEnter(PointerEventData data) =>
            tooltipHud?.ShowItemTooltip(tooltipItem, data.position, tradeTooltip == QuantityAction.Sell ? tooltipQuantity : 0,
                shopListing: tradeTooltip == QuantityAction.Buy, condition: tooltipCondition, personalListing: personalListing);
        public void OnPointerExit(PointerEventData data) => tooltipHud?.HideItemTooltip();
        private void OnDisable() => tooltipHud?.HideItemTooltip();
    }
}
