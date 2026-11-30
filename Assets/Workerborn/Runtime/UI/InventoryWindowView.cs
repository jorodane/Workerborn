using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class InventoryWindowView : VillageWindowView
    {
        private enum Tab { Equipment, Shop }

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
        [SerializeField] private WindowTransition[] tabPanels;
        [SerializeField] private Button[] tabButtons;
        [SerializeField] private Color selectedTabColor = new Color(.84f, .88f, .95f);
        [SerializeField] private RectTransform shopSocket;
        [SerializeField] private TMP_Text shopHint;
        [SerializeField]
        private EquipmentSlotPointer[] equipment;
        [SerializeField]
        private RectTransform[] equipmentIcons;
        [SerializeField] private Button[] equipmentSetTabs;
        [SerializeField] private Color activeEquipmentSetColor = new Color(.34f, .59f, .73f);
        private Color idleEquipmentSetColor;
        private Color idleTabColor;
        private UiItemView[] equippedItems;
        private float[] tabHeights;
        private Tab? selectedTab;
        private Tab? tabBeforeTrade;
        private WindowTransition visiblePanel;
        private float mainHeight;
        private bool trading;
        protected override float MinimizedHeight => 42f;
        public RectTransform ItemLayer => itemLayer;
        public RectTransform ItemViewport => itemViewport;
        public Vector2 CellSize => gridLayout.cellSize + gridLayout.spacing;
        internal RectTransform MainBubble => mainBubble;
        internal RectTransform VisibleTab => visiblePanel != null && visiblePanel.isActiveAndEnabled
            ? (RectTransform)visiblePanel.transform : null;
        internal RectTransform ShopSocket => shopSocket;
        internal float MaximumHeight { get; private set; }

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
            GetComponent<WindowTransition>().MotionChanged += hud.UpdateTopShortcutPosition;
            mainHeight = mainBubble.rect.height;
            MaximumHeight = mainHeight;
            idleTabColor = tabButtons[0].targetGraphic.color;
            tabHeights = new float[tabPanels.Length];
            for (int i = 0; i < tabButtons.Length; i++)
            {
                var tab = (Tab)i;
                var panel = tabPanels[i];
                panel.MotionChanged += hud.UpdateTopShortcutPosition;
                tabHeights[i] = PanelHeight(panel);
                MaximumHeight = Mathf.Max(MaximumHeight, tabHeights[i]);
                tabButtons[i].onClick.AddListener(() =>
                {
                    if (!Hud.HasQuantityPrompt)
                        SelectTab(selectedTab == tab ? null : tab);
                });
            }
            equippedItems = new UiItemView[equipment.Length];
            foreach (var slot in equipment)
                slot.Bind(hud);
            idleEquipmentSetColor = equipmentSetTabs[0].targetGraphic.color;
            for (int i = 0; i < equipmentSetTabs.Length; i++)
            {
                int set = i;
                equipmentSetTabs[i].onClick.AddListener(() => hud.SelectEquipmentSet(set));
            }
            itemLayer.GetComponent<InventoryGridPointer>().Hud = hud;
        }

        private static float PanelHeight(WindowTransition transition)
        {
            var panel = (RectTransform)transition.transform;
            return panel.rect.height - panel.anchoredPosition.y - ((RectTransform)panel.parent).anchoredPosition.y;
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
                if (visiblePanel != null && !visiblePanel.PlayClosing())
                    visiblePanel.gameObject.SetActive(false);
                SetExpandedHeight(mainHeight);
                return;
            }

            var panel = tabPanels[(int)tab.Value];
            if (visiblePanel != null && visiblePanel != panel)
                visiblePanel.gameObject.SetActive(false);
            visiblePanel = panel;
            SetExpandedHeight(tabHeights[(int)tab.Value]);
            panel.gameObject.SetActive(true);
            panel.PlayOpening();
        }

        private void OnEnable() => HideClosedTab();

        private void HideClosedTab()
        {
            if (selectedTab == null && visiblePanel != null)
                visiblePanel.gameObject.SetActive(false);
        }

        protected override void SetBodyExpanded(bool expanded)
        {
            if (!expanded)
                HideClosedTab();
            base.SetBodyExpanded(expanded);
            mainBubble.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, expanded ? mainHeight : Rect.rect.height);
        }

        internal void SetTrading(bool active)
        {
            if (trading == active)
                return;
            trading = active;
            shopHint.gameObject.SetActive(!active);
            if (active)
            {
                tabBeforeTrade = selectedTab;
                SetBodyExpanded(true);
                SelectTab(Tab.Shop);
            }
            else if (selectedTab == Tab.Shop)
                SelectTab(tabBeforeTrade);
        }

        public override void Refresh()
        {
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
            for (int i = 0; i < equipmentSetTabs.Length; i++)
                equipmentSetTabs[i].targetGraphic.color = i == Game.State.EquipmentSet ? activeEquipmentSetColor : idleEquipmentSetColor;
            for (int i = 0; i < equipment.Length; i++)
            {
                var visual = equippedItems[i];
                var slot = equipment[i].Slot;
                bool occupied = Game.State.Equipment.TryGetValue(slot, out var id);
                bool blocked = Game.State.IsEquipmentBlocked(slot);
                equipment[i].ShowOccupied(occupied);
                if (!occupied && !blocked)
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
                if (blocked)
                    visual.DisplayIcon(null, "<b><size=16>X</size></b>");
                else
                    visual.Display(Game.Settings.FindItem(id), id, 1);
                visual.SetIconOpacity(Game.State.IsEquipmentFallback(slot) ? .55f : 1f);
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
