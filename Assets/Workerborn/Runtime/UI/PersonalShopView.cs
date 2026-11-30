using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class PersonalShopView : MonoBehaviour
    {
        [SerializeField] private RectTransform viewport;
        [SerializeField] private RectTransform items;
        [SerializeField] private GridLayoutGroup cells;
        private VillagePrototype game;
        private VillageHud hud;
        private GridInventory shownStock;
        private int shownVersion;
        private Vector2 CellSize => cells.cellSize + cells.spacing;

        internal void Bind(VillagePrototype village, VillageHud owner)
        {
            game = village;
            hud = owner;
            viewport.GetComponent<InventoryGridPointer>().Hud = owner;
            int count = VillageState.PersonalShopColumns * VillageState.PersonalShopRows;
            for (int i = 0; i < count; i++)
                Instantiate(owner.Library.InventoryCell, cells.transform);
        }

        internal void Refresh()
        {
            var stock = game.State.PersonalShop;
            if (shownStock == stock && shownVersion == stock.Version)
                return;
            shownStock = stock;
            shownVersion = stock.Version;
            InventoryWindowView.Clear(items);
            Vector2 step = CellSize;
            foreach (var entry in stock.Entries)
            {
                var item = Instantiate(hud.Library.Item, items);
                item.Rect.anchoredPosition = new Vector2(entry.X * step.x, -entry.Y * step.y);
                item.Rect.sizeDelta = new Vector2(entry.Spec.Width * step.x - 2f, entry.Spec.Height * step.y - 2f);
                item.Display(game.Settings.FindItem(entry.ItemId), entry.ItemId, entry.Quantity, entry.Condition);
                int listingId = entry.Id;
                item.Shop(hud, () => hud.ClickPersonalShopItem(listingId, WorkerbornInput.Point), personalListing: true);
            }
        }

        internal bool TryCellAt(Vector2 screen, out Vector2Int cell)
        {
            cell = default;
            if (!isActiveAndEnabled || !RectTransformUtility.RectangleContainsScreenPoint(viewport, screen) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(items, screen, null, out var local))
                return false;
            Vector2 step = CellSize;
            cell = new Vector2Int(Mathf.FloorToInt((local.x - items.rect.xMin) / step.x),
                Mathf.FloorToInt((items.rect.yMax - local.y) / step.y));
            return cell.x >= 0 && cell.x < VillageState.PersonalShopColumns && cell.y >= 0 && cell.y < VillageState.PersonalShopRows;
        }
    }
}
