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
        private Vector2 normalHeading;
        private Color normalHeadingColor;
        private Material normalHeadingMaterial;
        private float normalViewportHeight;
        private ConversationWindowView source;
        private int selection = -1;
        private int firstPrice, secondPrice, priceDay;
        private bool Picking => source != null;
        private bool readOnly;
        private GridInventory shownPersonalStock;
        private int shownStockVersion;
        private Sprite lockedIcon;
        private int columns;
        private int rows;
        private readonly List<(UiItemView Item, InventoryEntry Placement)> tiles = new List<(UiItemView, InventoryEntry)>();
        private readonly List<RectTransform> cells = new List<RectTransform>();
        private Vector2 laidOutSize;
        private GridInventory LiveStock => Picking ? interaction.CounterStock(selection) :
            interaction.Counter >= 0 ? interaction.CounterStock() : interaction.IsObserved ? interaction.ObservedShopStock :
            interaction.Partner != null && !interaction.Partner.IsReplica
                ? interaction.Partner.CharacterState.PersonalShopCatalog : null;
        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            normalHeading = speaker.rectTransform.anchoredPosition;
            normalHeadingColor = speaker.color;
            normalHeadingMaterial = speaker.fontSharedMaterial;
            normalViewportHeight = viewport.rect.height;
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

        internal void Open(ConversationInteraction current, bool readOnly = false,
            ConversationWindowView source = null, int counter = -1)
        {
            bool rebuild = interaction != current || this.readOnly != readOnly || this.source != source ||
                selection != counter || source != null;
            interaction = current;
            this.readOnly = readOnly;
            this.source = source;
            selection = counter;
            if (rebuild)
            {
                if (!readOnly)
                {
                    speaker.rectTransform.anchoredPosition = Picking ? Vector2.down * 22 : normalHeading;
                    speaker.fontSharedMaterial = Picking ? speech.fontSharedMaterial : normalHeadingMaterial;
                    speaker.color = Picking ? new Color32(32, 62, 72, 255) : normalHeadingColor;
                    Rect.localScale = Vector3.one;
                    speech.text = "";
                    if (!Picking)
                    {
                        viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, normalViewportHeight);
                        Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 306f);
                    }
                }
                // In selection mode Refresh first captures the quote, then builds once.
                if (Picking) shownPersonalStock = null;
                else BuildStock();
            }
            frame.SetActive(!readOnly);
            speaker.gameObject.SetActive(!readOnly);
            speech.gameObject.SetActive(!readOnly && !Picking);
            leave.gameObject.SetActive(!readOnly && !Picking);
            SetBodyInputEnabled(!readOnly);
            sellTarget.Hud = readOnly || Picking || !interaction.CanSellToPartner ? null : Hud;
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
            if (interaction == null || !interaction.IsActive)
                return;
            var live = LiveStock;
            sharing.gameObject.SetActive(!readOnly && !Picking && interaction.Partner != null && !interaction.StoryLocked);
            sharingIcon.sprite = interaction.Shared ? unlockedIcon : lockedIcon;
            if (Picking)
            {
                if (Game.State.Town?.market is not MarketState market || interaction.Target == null) return;
                speaker.text = $"{market.Title(selection)}   ·   {interaction.Target.DisplayName}에게 권할 물건";
                int a = market.Price(2 * selection), b = market.Price(2 * selection + 1);
                if (priceDay != Game.State.Day || a != firstPrice || b != secondPrice)
                {
                    firstPrice = a;
                    secondPrice = b;
                    priceDay = Game.State.Day;
                    shownPersonalStock = null;
                }
            }
            else speaker.text = interaction.SpeakerName;
            if (!readOnly && !Picking && speech.text != interaction.Line)
            {
                speech.text = interaction.Line;
                float textHeight = Mathf.Max(22f, speech.GetPreferredValues(speech.text, Rect.rect.width - 36f, Mathf.Infinity).y);
                speech.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight);
                Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 284f + textHeight);
            }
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
            var items = shownPersonalStock ?? (Picking || interaction.IsObserved ? null : interaction.MerchantStock());
            if (items != null)
                foreach (var listing in items.Entries)
                    AddTile(listing, Game.Settings.FindItem(listing.ItemId));
            rows = Mathf.Max(readOnly || Picking ? 1 : 4, rows);
            if (Picking)
            {
                // Keep the real grid and item footprints. Omit unused trailing rows only.
                float height = Mathf.Min(normalViewportHeight, rows * 45f);
                viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 68f);
            }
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
            item.DisplayGrid(definition, entry.ItemId, entry.Quantity, entry.Condition, Hud.FemaleCut);
            tiles.Add((item, entry));
            rows = Mathf.Max(rows, entry.Y + entry.Spec.Height);
            if (readOnly)
                item.Passive();
            else if (Picking)
            {
                int index = System.Array.IndexOf(MarketState.Items, entry.ItemId);
                int who = ((MarketKeeper)interaction.Target).Neighbour;
                var recipient = source;
                var quote = Game.State.RecommendCommand(who, index);
                item.Shop(Hud, () => recipient.Offer(who, index, quote));
            }
            else
                item.Shop(Hud, () => Hud.ClickShopItem(entry.ItemId, WorkerbornInput.Point, entry.Id));
        }

        private void LateUpdate()
        {
            if (!readOnly)
                LayoutWindow();
            LayoutStock();
        }

        private void LayoutWindow()
        {
            if (!Picking && interaction?.HasShop == true && !IsClosing)
                Hud.PlaceShopUnderInventory(this);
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
