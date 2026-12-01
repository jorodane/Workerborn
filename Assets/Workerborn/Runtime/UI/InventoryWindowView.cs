using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class InventoryWindowView : VillageWindowView
    {
        private enum Tab { Equipment, PersonalShop, Merchant }

        [SerializeField]
        private RectTransform scrollContent;
        [SerializeField]
        private RectTransform itemLayer;
        [SerializeField]
        private RectTransform cellLayer;
        [SerializeField]
        private RectTransform itemViewport;
        [SerializeField]
        private Image placementPreview;
        [SerializeField]
        private GridLayoutGroup gridLayout;
        [SerializeField] private RectTransform mainBubble;
        [SerializeField] private WindowTransition tabBubble;
        [SerializeField] private RectTransform[] tabPanels;
        [SerializeField] private Button[] tabButtons;
        [SerializeField] private Color selectedTabColor = new Color(.84f, .88f, .95f);
        [SerializeField] private RectTransform shopSocket;
        [SerializeField] private PersonalShopView personalShop;
        [SerializeField]
        private EquipmentSlotPointer[] equipment;
        [SerializeField]
        private RectTransform[] equipmentIcons;
        private Color idleTabColor;
        private UiItemView[] equippedItems;
        private Tab? selectedTab;
        private Tab? tabBeforeTrade;
        private Vector2 resizeFrom, resizeTo, moveFrom;
        private Vector2 tabBelow, equipmentTopLeft;
        private float resizeStartedAt;
        private float tabTop;
        private bool resizing;
        private bool trading;
        private const float TabResizeSeconds = .24f;
        private const float EquipmentGap = 10f;
        public RectTransform ItemLayer => itemLayer;
        public RectTransform ItemViewport => itemViewport;
        public Vector2 CellSize => gridLayout.cellSize + gridLayout.spacing;
        internal RectTransform MainBubble => mainBubble;
        private RectTransform TabRect => (RectTransform)tabBubble.transform;
        internal RectTransform VisibleTab => tabBubble.isActiveAndEnabled ? TabRect : null;
        internal RectTransform ShopSocket => shopSocket;
        internal PersonalShopView PersonalShop => personalShop;
        internal float MaximumHeight { get; private set; }
        private float EquipmentWidth => tabPanels[(int)Tab.Equipment].rect.width + EquipmentGap;
        internal float MaximumWidth => mainBubble.rect.width + EquipmentWidth;

        public void ShowPlacement(int x, int y, int width, int height)
        {
            if (placementPreview == null)
                return;
            placementPreview.gameObject.SetActive(width > 0 && height > 0);
            if (width < 1 || height < 1)
                return;
            Vector2 step = CellSize;
            placementPreview.rectTransform.anchoredPosition = new Vector2(x * step.x, -y * step.y);
            placementPreview.rectTransform.sizeDelta = new Vector2(width * step.x, height * step.y);
        }

        public override void Bind(VillagePrototype game, VillageHud hud)
        {
            base.Bind(game, hud);
            var body = (RectTransform)TabRect.parent;
            tabBelow = TabRect.anchoredPosition;
            tabTop = -tabBelow.y - body.anchoredPosition.y;
            equipmentTopLeft = new Vector2(mainBubble.rect.width + EquipmentGap - body.anchoredPosition.x, -body.anchoredPosition.y);
            MaximumHeight = mainBubble.rect.height;
            idleTabColor = tabButtons[0].targetGraphic.color;
            personalShop.Bind(game, hud);
            for (int i = 0; i < tabButtons.Length; i++)
            {
                var tab = (Tab)i;
                MaximumHeight = Mathf.Max(MaximumHeight, HeightForTab(tab));
                tabButtons[i].onClick.AddListener(() =>
                {
                    if (!Hud.HasQuantityPrompt)
                        SelectTab(selectedTab == tab ? null : tab);
                });
            }
            equippedItems = new UiItemView[equipment.Length];
            foreach (var slot in equipment)
                slot.Bind(hud);
            itemLayer.GetComponent<InventoryGridPointer>().Hud = hud;
        }

        private float HeightForTab(Tab tab) =>
            Mathf.Max(mainBubble.rect.height, (tab == Tab.Equipment ? 0f : tabTop) + tabPanels[(int)tab].rect.height);

        private Vector2 TabPosition(Tab tab) =>
            tab == Tab.Equipment ? equipmentTopLeft + Vector2.right * (TabRect.rect.width * .5f) : tabBelow;

        internal void KeepEquipmentOnScreen()
        {
            if (selectedTab != Tab.Equipment || VisibleTab == null)
                return;
            Rect bag = WindowDragHandle.BoundsInParent(Rect);
            float overflow = bag.xMax + EquipmentWidth * Rect.localScale.x - Hud.CanvasRect.rect.xMax;
            if (overflow > 0f)
                Rect.anchoredPosition -= Vector2.right * overflow;
        }

        private void SelectTab(Tab? tab)
        {
            if (selectedTab == tab)
                return;
            selectedTab = tab;
            for (int i = 0; i < tabButtons.Length; i++)
                tabButtons[i].targetGraphic.color = tab == (Tab)i ? selectedTabColor : idleTabColor;

            if (tab == null)
            {
                if (!tabBubble.PlayClosing())
                    tabBubble.gameObject.SetActive(false);
                SetExpandedHeight(mainBubble.rect.height);
                return;
            }

            int selected = (int)tab.Value;
            for (int i = 0; i < tabPanels.Length; i++)
                tabPanels[i].gameObject.SetActive(i == selected);
            Vector2 size = tabPanels[selected].rect.size;
            SetExpandedHeight(HeightForTab(tab.Value));
            KeepEquipmentOnScreen();
            if (tabBubble.gameObject.activeSelf && !tabBubble.IsClosing)
            {
                resizeFrom = TabRect.sizeDelta;
                resizeTo = size;
                moveFrom = TabRect.anchoredPosition;
                resizeStartedAt = Time.unscaledTime;
                resizing = true;
                return;
            }

            resizing = false;
            TabRect.sizeDelta = size;
            TabRect.anchoredPosition = TabPosition(tab.Value);
            tabBubble.gameObject.SetActive(true);
            tabBubble.PlayOpening();
        }

        private void LateUpdate()
        {
            if (selectedTab is not Tab tab || tabBubble.IsPlaying)
                return;
            if (resizing)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - resizeStartedAt) / TabResizeSeconds);
                float remaining = 1f - t;
                float eased = 1f - remaining * remaining * remaining;
                TabRect.sizeDelta = Vector2.Lerp(resizeFrom, resizeTo, eased);
                TabRect.anchoredPosition = Vector2.Lerp(moveFrom, TabPosition(tab), eased);
                resizing = t < 1f;
            }
            else
                TabRect.anchoredPosition = TabPosition(tab);
        }

        private void OnEnable()
        {
            resizing = false;
            if (selectedTab is Tab tab)
            {
                TabRect.sizeDelta = tabPanels[(int)tab].rect.size;
                TabRect.anchoredPosition = TabPosition(tab);
            }
            else
                tabBubble.gameObject.SetActive(false);
        }

        internal void SetTrading(bool active)
        {
            if (trading == active)
                return;
            trading = active;
            tabButtons[(int)Tab.Merchant].gameObject.SetActive(active);
            if (active)
            {
                tabBeforeTrade = selectedTab;
                SelectTab(Tab.Merchant);
            }
            else if (selectedTab == Tab.Merchant)
                SelectTab(tabBeforeTrade);
        }

        public override void Refresh()
        {
            personalShop.Refresh();
            var inventory = Game.State.Inventory;
            int cells = inventory.Columns * inventory.Rows;
            while (cellLayer.childCount < cells)
                Instantiate(Hud.Library.InventoryCell, cellLayer);
            for (int i = cellLayer.childCount - 1; i >= cells; i--)
            {
                cellLayer.GetChild(i).gameObject.SetActive(false);
                Destroy(cellLayer.GetChild(i).gameObject);
            }

            gridLayout.constraintCount = inventory.Columns;
            var size = new Vector2(inventory.Columns * CellSize.x, inventory.Rows * CellSize.y);
            scrollContent.sizeDelta = size;
            itemLayer.sizeDelta = size;
            cellLayer.sizeDelta = size;
            for (int i = 0; i < equipment.Length; i++)
            {
                var visual = equippedItems[i];
                var slot = equipment[i].Slot;
                bool occupied = Game.State.Equipment.TryGetValue(slot, out var id);
                equipment[i].ShowOccupied(occupied);
                if (!occupied)
                {
                    if (visual != null)
                        visual.gameObject.SetActive(false);
                    continue;
                }

                if (visual == null)
                {
                    visual = Instantiate(Hud.Library.Item, equipmentIcons[i]);
                    visual.ShowIconOnly();
                    visual.Rect.anchorMin = Vector2.zero;
                    visual.Rect.anchorMax = Vector2.one;
                    visual.Rect.offsetMin = Vector2.zero;
                    visual.Rect.offsetMax = Vector2.zero;
                    equippedItems[i] = visual;
                }
                visual.Display(Game.Settings.FindItem(id), id, 1);
                visual.gameObject.SetActive(true);
            }

            Hud.RenderInventoryItems(this);
        }

        public static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                parent.GetChild(i).gameObject.SetActive(false);
                Destroy(parent.GetChild(i).gameObject);
            }
        }
    }
}
