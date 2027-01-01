using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class InventoryWindowView : VillageWindowView
    {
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
        [SerializeField] private TMP_Text funds;
        [SerializeField] private RectTransform bag;
        [SerializeField]
        private EquipmentSlotPointer[] equipment;
        [SerializeField]
        private RectTransform[] equipmentIcons;
        private UiItemView[] equippedItems;
        private UiItemView fitting;
        private RectTransform focus, destination, capacityBar;
        private TMP_Text capacity;
        private int proposed = -1;
        private InventoryEntry previous;

        public RectTransform ItemLayer => itemLayer;
        public RectTransform ItemViewport => itemViewport;
        public Vector2 CellSize => gridLayout.cellSize + gridLayout.spacing;
        internal float BagWidth => bag.rect.width;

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
            JournalIllustration.Place(bag, JournalScene.Supplies, 17, 270, 204, 68);
            VillageUiElements.Place(funds.rectTransform, 240, 264, 294, 25);
            capacity = VillageUiElements.Label("Available slots", bag, funds, 240, 294, 294, 24, 16,
                TrailArt.Ink, TextAlignmentOptions.Right);
            var track = VillageUiElements.Panel("Bag capacity", bag, 240, 326, 294, 9, new Color32(206, 187, 146, 255), false);
            capacityBar = VillageUiElements.Panel("Occupied slots", track.transform, 0, 0, 0, 9, TrailArt.Ink, false).rectTransform;
            equippedItems = new UiItemView[equipment.Length];
            foreach (var slot in equipment)
                slot.Bind(hud, Hud.Library.InventoryCell.GetComponent<Image>().sprite);
            focus = TrailArt.Border(transform, TrailArt.Gold, 2);
            focus.name = "Slot focus";
            focus.gameObject.SetActive(false);
            destination = TrailArt.Border(transform, new Color32(91, 252, 197, 255), 3);
            destination.name = "Equip here";
            destination.gameObject.SetActive(false);
            fitting = Instantiate(Hud.Library.Item, transform);
            fitting.ShowIconOnly();
            fitting.SetIconOpacity(.72f);
            fitting.gameObject.SetActive(false);
            itemLayer.GetComponent<InventoryGridPointer>().Hud = hud;
        }

        public override void Refresh()
        {
            var inventory = Game.State.Inventory;
            funds.text = (Locale.English ? "Funds  " : "소지금  ") + $"{Game.State.Money:N0} Gold";
            int cells = inventory.Columns * inventory.Rows;
            int used = 0;
            foreach (var item in inventory.Entries)
                used += item.Spec.Width * item.Spec.Height;
            capacity.text = (Locale.English ? "Free slots   " : "남은 칸   ") + $"{cells - used} / {cells}";
            capacityBar.sizeDelta = new Vector2(294f * used / cells, 9);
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
                equipment[i].ShowOccupied(occupied ? Game.Settings.FindItem(id) : null);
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
                visual.Display(Game.Settings.FindItem(id), id, 1, Game.State.EquippedCondition(slot), Hud.FemaleCut);
                visual.SetIconOpacity(i == proposed ? .22f : 1f);
                visual.gameObject.SetActive(true);
            }

            Hud.RenderInventoryItems(this);
        }

        private void LateUpdate()
        {
            if (equippedItems == null) return;
            Preview(Hud.HeldEntry);
            var target = FocusTarget();
            if (target == null)
            {
                if (focus.gameObject.activeSelf) focus.gameObject.SetActive(false);
            }
            else Follow(focus, target);
        }

        private RectTransform FocusTarget()
        {
            if (!WorkerbornInput.TryGetPointerPosition(out var point)) return null;
            var hit = Game.Targeting?.UiAt(point);
            if (hit == null || !hit.transform.IsChildOf(transform)) return null;
            var slot = hit.GetComponentInParent<EquipmentSlotPointer>();
            if (slot != null)
                return proposed < 0 || slot != equipment[proposed] ? (RectTransform)slot.transform : null;
            var item = hit.GetComponentInParent<UiItemView>();
            if (item != null) return item.Rect;
            if (RectTransformUtility.RectangleContainsScreenPoint(itemViewport, point) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(itemLayer, point, null, out var local) &&
                itemLayer.rect.Contains(local))
            {
                int column = Mathf.FloorToInt((local.x - itemLayer.rect.xMin) / CellSize.x);
                int row = Mathf.FloorToInt((itemLayer.rect.yMax - local.y) / CellSize.y);
                int index = row * gridLayout.constraintCount + column;
                if (index < cellLayer.childCount) return (RectTransform)cellLayer.GetChild(index);
            }
            return null;
        }

        private void Preview(InventoryEntry entry)
        {
            if (previous == entry) return;
            previous = entry;
            if (proposed >= 0 && equippedItems[proposed] != null) equippedItems[proposed].SetIconOpacity(1);
            destination.gameObject.SetActive(false);
            fitting.gameObject.SetActive(false);
            proposed = -1;
            if (entry == null || entry.Spec.EquipmentSlot == EquipmentSlot.None) return;
            proposed = System.Array.FindIndex(equipment, e => e.Slot == entry.Spec.EquipmentSlot);
            if (proposed < 0) return;
            if (equippedItems[proposed] != null) equippedItems[proposed].SetIconOpacity(.22f);
            fitting.Display(Game.Settings.FindItem(entry.ItemId), entry.ItemId, 1, entry.Condition, Hud.FemaleCut);
            Follow(fitting.Rect, equipmentIcons[proposed]);
            Follow(destination, (RectTransform)equipment[proposed].transform);
        }

        // Both outlines live outside the regenerated grid and never receive raycasts.
        private void Follow(RectTransform overlay, RectTransform target)
        {
            overlay.gameObject.SetActive(true);
            overlay.anchorMin = overlay.anchorMax = overlay.pivot = Vector2.one * .5f;
            overlay.position = target.TransformPoint(target.rect.center);
            overlay.sizeDelta = target.rect.size;
            if (overlay.GetSiblingIndex() != transform.childCount - 1) overlay.SetAsLastSibling();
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
