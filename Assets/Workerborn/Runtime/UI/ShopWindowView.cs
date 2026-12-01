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
        [SerializeField] private GameObject frame;
        [SerializeField] private TMP_Text speaker;
        [SerializeField] private TMP_Text speech;
        [SerializeField] private Button leave;
        [SerializeField] private Button sharing;
        [SerializeField] private Image sharingIcon;
        [SerializeField] private Sprite unlockedIcon;
        [SerializeField]
        private ShopSellTarget sellTarget;
        private ConversationInteraction interaction;
        private bool readOnly;
        private GridInventory shownPersonalStock;
        private int shownStockVersion;
        private Sprite lockedIcon;
        private int columns;
        private int rows;
        private readonly List<(UiItemView Item, InventoryEntry Placement)> tiles = new List<(UiItemView, InventoryEntry)>();
        private readonly List<RectTransform> cells = new List<RectTransform>();
        private Vector2 laidOutSize;
        private GridInventory LiveStock => interaction.IsObserved ? interaction.ObservedShopStock :
            interaction.Window == ConversationWindow.PersonalShop && interaction.Partner != null
                ? interaction.Partner.CharacterState.PersonalShopCatalog : null;
        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            leave.onClick.AddListener(hud.TryLeaveDialogue);
            DisableButtonSelection(leave);
            lockedIcon = sharingIcon.sprite;
            sharing.onClick.AddListener(() =>
            {
                Hud.ToggleDialogueSharing();
                Refresh();
            });
            DisableButtonSelection(sharing);
        }

        internal void Open(ConversationInteraction current, bool readOnly = false)
        {
            if (interaction != current || this.readOnly != readOnly)
            {
                interaction = current;
                this.readOnly = readOnly;
                BuildStock();
            }
            frame.SetActive(!readOnly);
            speaker.gameObject.SetActive(!readOnly);
            speech.gameObject.SetActive(!readOnly);
            leave.gameObject.SetActive(!readOnly);
            SetBodyInputEnabled(!readOnly);
            sellTarget.Hud = readOnly ? null : Hud;
            Refresh();
            if (!readOnly)
                LayoutWindow();
            LayoutStock();
            scroll.verticalNormalizedPosition = 1f;
        }

        internal void Embed(RectTransform socket)
        {
            Rect.SetParent(socket, false);
            Rect.anchorMin = Vector2.zero;
            Rect.anchorMax = Vector2.one;
            Rect.offsetMin = Rect.offsetMax = Vector2.zero;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
        }

        public override void Refresh()
        {
            if (interaction == null)
                return;
            sharing.gameObject.SetActive(!readOnly && interaction.Partner != null && !interaction.StoryLocked);
            sharingIcon.sprite = interaction.Shared ? unlockedIcon : lockedIcon;
            speaker.text = interaction.SpeakerName;
            if (!readOnly && speech.text != interaction.Line)
            {
                speech.text = interaction.Line;
                float textHeight = Mathf.Max(22f, speech.GetPreferredValues(speech.text, Rect.rect.width - 36f, Mathf.Infinity).y);
                speech.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight);
                Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 284f + textHeight);
            }
            var live = LiveStock;
            if (shownPersonalStock != live || live != null && shownStockVersion != live.Version)
                BuildStock();
        }

        internal string SharingHint(Vector2 pointer) => IsOpen && sharing.isActiveAndEnabled &&
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)sharing.transform, pointer) &&
            Game.Targeting?.UiAt(pointer) == sharing.gameObject ? (interaction.Shared ? "대화 공유 끄기" : "대화 공유") : null;

        private void BuildStock()
        {
            laidOutSize = Vector2.one * -1f;
            rows = 0;
            tiles.Clear();
            cells.Clear();
            InventoryWindowView.Clear(stock);
            shownPersonalStock = LiveStock;
            columns = shownPersonalStock?.Columns ?? ConversationSnapshot.MerchantColumns;
            shownStockVersion = shownPersonalStock?.Version ?? -1;
            var items = shownPersonalStock ?? (interaction.IsObserved ? null : interaction.MerchantStock());
            if (items != null)
                foreach (var listing in items.Entries)
                    AddTile(listing, Game.Settings.FindItem(listing.ItemId));
            rows = Mathf.Max(readOnly ? 1 : 4, rows);
            for (int i = 0; i < rows * columns; i++)
            {
                var cell = (RectTransform)Instantiate(Hud.Library.InventoryCell, stock).transform;
                cell.SetSiblingIndex(i);
                cell.GetComponent<Graphic>().raycastTarget = false;
                cells.Add(cell);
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
                item.Shop(Hud, () => Hud.ClickShopItem(entry.ItemId, WorkerbornInput.Point));
        }

        private void LateUpdate()
        {
            if (!readOnly)
                LayoutWindow();
            LayoutStock();
        }

        private void LayoutWindow()
        {
            if (interaction?.Target == null)
                return;
            var target = interaction.Target;
            var canvas = Hud.CanvasRect.rect;
            var space = Hud.TradeSpace(Rect.rect.width * .66f + 24f);
            bool tracked = PickupNames.TryProject(Game, Hud.CanvasRect, target.transform.position, target.NamePosition, out var point, out _);
            if (!IsClosing)
            {
                float fit = Mathf.Min((space.width - 24f) / Rect.rect.width, (space.height - 30f) / Rect.rect.height);
                Rect.localScale = Vector3.one * Mathf.Clamp(fit, .1f, 1f);
                var half = Rect.rect.size * (Rect.localScale.x * .5f);
                Vector2 center = tracked ? point + Vector2.up * (half.y + 16f) : space.center;
                center.x = Mathf.Clamp(center.x, space.xMin + half.x + 10f, space.xMax - half.x - 10f);
                center.y = Mathf.Clamp(center.y, space.yMin + half.y + 14f, space.yMax - half.y - 14f);
                Rect.anchoredPosition = center - canvas.center;
            }
            SetOpeningOrigin(tracked ? (point - Rect.anchoredPosition - canvas.center) / Rect.localScale.x : (Vector2?)null);
        }

        private void LayoutStock()
        {
            Vector2 bounds = viewport.rect.size;
            if (columns == 0 || laidOutSize == bounds)
                return;
            laidOutSize = bounds;
            float size = Mathf.Floor(bounds.x / columns);
            if (readOnly && rows > 0)
                size = Mathf.Min(size, Mathf.Floor(bounds.y / rows));
            size = Mathf.Clamp(size, 3f, 45f);
            for (int i = 0; i < cells.Count; i++)
            {
                cells[i].sizeDelta = Vector2.one * (size - 2f);
                cells[i].anchoredPosition = new Vector2(i % columns * size, -(i / columns) * size);
            }
            foreach (var (view, entry) in tiles)
            {
                view.Rect.sizeDelta = new Vector2(entry.Spec.Width * size - 2f, entry.Spec.Height * size - 2f);
                view.Rect.anchoredPosition = new Vector2(entry.X * size, -entry.Y * size);
            }
            stock.sizeDelta = new Vector2(columns * size, rows * size);
        }
    }
}
