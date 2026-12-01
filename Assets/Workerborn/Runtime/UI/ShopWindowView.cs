using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class ShopWindowView : VillageWindowView
    {
        [SerializeField]
        private RectTransform stock;
        [SerializeField]
        private RectTransform viewport;
        [SerializeField]
        private ScrollRect scroll;
        [SerializeField]
        private TMP_Text description;
        [SerializeField]
        private TMP_Text funds;
        [SerializeField]
        private ShopSellTarget sellTarget;
        private ConversationInteraction interaction;
        private bool readOnly;
        private GridInventory shownPersonalStock;
        private int shownStockVersion;
        private int shownGold;
        private int columns;
        private int rows;
        private readonly List<(UiItemView Item, InventoryEntry Placement)> tiles = new List<(UiItemView, InventoryEntry)>();
        private Vector2 laidOutSize;
        private const int MerchantColumns = 8;
        private GridInventory PersonalStock => interaction.Window == ConversationWindow.PersonalShop && interaction.Partner != null
            ? interaction.Partner.CharacterState.PersonalShop : null;
        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            sellTarget.Hud = hud;
        }

        internal void Open(ConversationInteraction current, bool readOnly = false)
        {
            description.text = string.Empty;
            if (interaction != current || this.readOnly != readOnly)
            {
                interaction = current;
                this.readOnly = readOnly;
                shownGold = -1;
                BuildStock();
            }
            Refresh();
            LayoutStock();
            scroll.verticalNormalizedPosition = 1f;
        }

        internal void Embed(RectTransform socket)
        {
            Rect.SetParent(socket, false);
            Rect.anchorMin = Vector2.zero;
            Rect.anchorMax = Vector2.one;
            Rect.offsetMin = Rect.offsetMax = Vector2.zero;
        }

        public override void Refresh()
        {
            if (interaction == null || interaction.Initiator == null)
                return;
            int gold = interaction.Initiator.CharacterState.Gold;
            if (shownGold != gold)
            {
                shownGold = gold;
                funds.text = $"소지금  {gold:N0} Gold";
            }
            var personal = PersonalStock;
            if (personal != null && (shownPersonalStock != personal || shownStockVersion != personal.Version))
                BuildStock();
        }

        private void BuildStock()
        {
            laidOutSize = Vector2.one * -1f;
            rows = 0;
            tiles.Clear();
            InventoryWindowView.Clear(stock);
            shownPersonalStock = PersonalStock;
            columns = shownPersonalStock?.Columns ?? MerchantColumns;
            if (shownPersonalStock != null)
            {
                shownStockVersion = shownPersonalStock.Version;
                foreach (var listing in shownPersonalStock.Entries)
                    AddTile(listing, Game.Settings.FindItem(listing.ItemId));
                return;
            }
            var items = interaction.Target?.Definition?.ShopItems;
            if (items == null)
                return;
            var layout = new GridInventory(columns, 8);
            foreach (var definition in items)
            {
                if (definition == null || layout.Count(definition.Id) > 0 || !layout.TryAdd(definition.Id, 1))
                    continue;
                AddTile(layout.Entries[layout.Entries.Count - 1], definition);
            }
        }

        private void AddTile(InventoryEntry entry, ItemDefinition definition)
        {
            var item = Instantiate(Hud.Library.Item, stock);
            item.Display(definition, entry.ItemId, entry.Quantity, entry.Condition);
            tiles.Add((item, entry));
            rows = Mathf.Max(rows, entry.Y + entry.Spec.Height);
            if (readOnly)
                item.Passive();
            else
                item.Shop(Hud, () =>
                {
                    description.text = entry.Spec.Name + "  ·  " + entry.Spec.Price + " Gold";
                    Hud.ClickShopItem(entry.ItemId, WorkerbornInput.Point);
                });
        }

        private void LateUpdate() => LayoutStock();

        private void LayoutStock()
        {
            Vector2 bounds = viewport.rect.size;
            if (columns == 0 || laidOutSize == bounds)
                return;
            laidOutSize = bounds;
            float size = Mathf.Floor((bounds.x - 4f) / columns);
            if (readOnly && rows > 0)
                size = Mathf.Min(size, Mathf.Floor((bounds.y - 4f) / rows));
            size = Mathf.Clamp(size, 3f, 43f);
            foreach (var (view, entry) in tiles)
            {
                view.Rect.sizeDelta = new Vector2(entry.Spec.Width * size - 2f, entry.Spec.Height * size - 2f);
                view.Rect.anchoredPosition = new Vector2(entry.X * size, -entry.Y * size);
            }
            stock.sizeDelta = new Vector2(columns * size, rows * size);
        }
    }
}
