using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private RectTransform inventoryGrid;
        private RectTransform dragGhost;
        private int selectedEntry;
        private int draggedEntry;
        private int shownHeldQuantity;
        private VesselContents shownContents;
        private bool releaseHeldOnMouseUp;
        private float CellX => views.TryGetValue("inventory", out var view) ? ((InventoryWindowView)view).CellSize.x : 32f;
        private float CellY => views.TryGetValue("inventory", out var view) ? ((InventoryWindowView)view).CellSize.y : 32f;

        public void RefreshWindows()
        {
            if (AppearanceUiConcealed)
                return;
            if (views.TryGetValue("worldcontext", out var context) && context is WorldContextView { IsItemMenu: true, MenuValid: false })
                CloseItemContext();
            foreach (var view in views.Values)
                if (view != null && view.IsOpen && view is not InventoryWindowView)
                    view.Refresh();
            questProgress?.Refresh();
            if (choicesView != null) choicesView.GetComponent<SkillChoiceView>().RefreshCosts();
            RefreshItemShortcutBar();
        }

        private void RefreshInventoryItems()
        {
            if (views.TryGetValue("inventory", out var view) && view is InventoryWindowView inventory && view.IsOpen)
                RenderInventoryItems(inventory);
        }

        public void RenderInventoryItems(InventoryWindowView view)
        {
            // Rebuilding a pressed item's GameObject loses its pointer-up event.
            if (Measuring && pressOwner is InventoryItemDrag)
            {
                refreshAfterMeasure = true;
                return;
            }
            inventoryGrid = view.ItemLayer;
            if (draggedEntry != 0 && game.State.Inventory.Find(draggedEntry) == null)
            {
                draggedEntry = 0;
                ClearHeldVisual();
            }

            InventoryWindowView.Clear(inventoryGrid);
            foreach (var entry in game.State.Inventory.Entries)
            {
                if (entry.Id == draggedEntry)
                    continue;
                var item = Instantiate(library.Item, inventoryGrid);
                item.Rect.sizeDelta = new Vector2(entry.Spec.Width * CellX - 2, entry.Spec.Height * CellY - 2);
                item.Rect.anchoredPosition = new Vector2(entry.X * CellX, -entry.Y * CellY);
                item.DisplayGrid(game.Settings.FindItem(entry.ItemId), entry.ItemId, entry.Quantity, entry.Condition, FemaleCut);
                item.Inventory(this, entry);
            }
        }

        public void ClickInventoryItem(int id, Vector2 screen)
        {
            if (HasQuantityPrompt)
                return;
            HideItemTooltip();
            CloseItemContext();
            bool control = WorkerbornInput.Held("Gameplay/Target");
            if (IsHoldingItem)
            {
                EndItemDrag(screen);
                return;
            }
            selectedEntry = id;
            if (WorkerbornInput.Held("Gameplay/Names"))
            {
                ToggleSelectedItemSale();
                return;
            }
            if (WorkerbornInput.Held("Gameplay/ShortcutBank"))
            {
                SplitSelectedInventoryItem();
                return;
            }
            if (IsShopOpen && control)
            {
                OpenSaleQuantity(id, screen, quick: true);
                return;
            }

            var item = game.State.Inventory.Find(id);
            if (item != null && game.State.TryGetDocumentPage(item.ItemId, out var page))
            {
                OpenQuestDetail(page);
                return;
            }
            if (control)
            {
                UseSelectedInventoryItem();
                return;
            }

            BeginItemDrag(id, screen);
        }

        public void SelectInventoryItem(int id) => selectedEntry = id;
        public void UseSelectedInventoryItem()
        {
            if (HasQuantityPrompt)
                return;
            UseInventoryItem(game.State.Inventory.Find(selectedEntry));
        }

        private string UseItemObstacle(InventoryEntry item)
        {
            if (item == null || item.IsListed) return "사용할 수 있는 물건이 없다.";
            if (game.State.TryGetDocumentPage(item.ItemId, out _)) return null;
            if (item.Spec.EquipmentSlot != EquipmentSlot.None)
                return WorldActionsLocked && !IsShopOpen ? "먼저 하던 일을 마쳐야 한다." : null;
            if (WorldActionsLocked || !game.Worker.CanPerformWorldActions)
                return "먼저 하던 일을 마쳐야 한다.";
            if (game.State.CanConsume(item))
                return game.State.CanEatFood(item, out string message) ? null : message;
            if (item.Spec.TaughtSkill is SkillId skill && game.State.IsSkillLearned(skill)) return "이미 배운 스킬이다.";
            return item.Spec.HealthRestore > 0 && game.State.Health >= game.State.HealthLimit ? "생명력이 이미 가득하다." : null;
        }

        private void UseInventoryItem(InventoryEntry item)
        {
            if (item == null || item.IsListed)
                return;
            if (game.State.TryGetDocumentPage(item.ItemId, out var page))
                OpenQuestDetail(page);
            else if ((!WorldActionsLocked || IsShopOpen) && item.Spec.EquipmentSlot != EquipmentSlot.None)
                game.Perform(() => game.State.TryEquip(item.Id));
            else if (!WorldActionsLocked && game.Worker.CanPerformWorldActions && game.State.CanConsume(item))
                game.Worker.CommandEat(item.Id);
            else if (!WorldActionsLocked && game.Worker.CanPerformWorldActions && item.Spec.HealthRestore > 0)
                game.Perform(() => game.State.TryDrinkPotion(item.Id));
            else if (!WorldActionsLocked && game.Worker.CanPerformWorldActions && item.Spec.TaughtSkill.HasValue)
                game.Perform(() => game.State.TryReadSkillBook(item.Id));
            CloseItemContext();
        }

        internal InventoryEntry HeldEntry => IsHoldingItem ? game.State.CarriedItem(draggedEntry) : null;

        private static bool FitsSlot(EquipmentSlot item, EquipmentSlot target) =>
            item != EquipmentSlot.None && (item == target ||
                item is EquipmentSlot.MainHand or EquipmentSlot.OffHand &&
                target is EquipmentSlot.MainHand or EquipmentSlot.OffHand);

        public void ClickEquipment(EquipmentSlot slot, Vector2 screen)
        {
            if (HasQuantityPrompt || WorldActionsLocked && !IsShopOpen)
                return;
            if (IsHoldingItem)
            {
                var item = game.State.CarriedItem(draggedEntry);
                if (item == null || !FitsSlot(item.Spec.EquipmentSlot, slot))
                {
                    ShowToast("해당 위치에 장착할 수 없다.");
                    return;
                }

                if (game.Perform(() => game.State.TryEquip(item.Id)))
                    CancelItemDrag();
            }
            else if (game.State.Equipment.TryGetValue(slot, out string id))
            {
                if (!UnequipItem(slot) || WorkerbornInput.Held("Gameplay/Target"))
                    return;
                InventoryEntry newest = null;
                foreach (var item in game.State.Inventory.Entries)
                    if (item.ItemId == id && (newest == null || item.Id > newest.Id))
                        newest = item;
                if (newest != null)
                    BeginItemDrag(newest.Id, screen);
            }
        }

        private bool UnequipItem(EquipmentSlot slot)
        {
            if (HasQuantityPrompt || IsHoldingItem)
                return false;
            bool changed = game.Perform(() => game.State.TryUnequip(slot));
            if (changed)
                HideItemTooltip();
            return changed;
        }

        public void OpenItemContext(int id, Vector2 screen)
        {
            if (HasQuantityPrompt)
                return;
            if (suppressRightContext)
            {
                suppressRightContext = false;
                return;
            }

            bool holding = IsHoldingItem;
            selectedEntry = holding ? draggedEntry : id;
            HideItemTooltip();
            var item = game.State.CarriedItem(selectedEntry);
            if (item == null)
                return;
            var actions = new List<WorldContextAction>();
            if (!holding && !item.IsListed)
            {
                bool document = game.State.TryGetDocumentPage(item.ItemId, out _);
                var spec = item.Spec;
                string use = document ? "펼치기" : spec.TaughtSkill.HasValue ? "읽기" :
                    spec.EquipmentSlot != EquipmentSlot.None ? "장착" : game.State.CanConsume(item) ? (game.State.Drinkable(item.Condition.contents) ? "마시기" : "먹기") : spec.HealthRestore > 0 ? "사용" : null;
                if (use != null)
                    actions.Add(new WorldContextAction(use, UseSelectedInventoryItem,
                        blockedReason: () => UseItemObstacle(game.State.CarriedItem(item.Id))));
                if (!WorldActionsLocked && spec.CapacityMl > 0)
                    actions.Add(new WorldContextAction(item.Condition.contents.Empty ? "퍼내기" : "붓기",
                        () => BeginItemDrag(item.Id, WorkerbornInput.Point)));
                if (document || item.Quantity > 1)
                    actions.Add(new WorldContextAction(document ? "옮기기" : "아이템 나누기", SplitSelectedInventoryItem));
                AddDyeAction(actions, new DyeSelection(item.Id, EquipmentSlot.None, spec.Id, item.Condition), screen);
            }
            if (game.State.CanListPersonalShopItem(item.ItemId))
                actions.Add(new WorldContextAction(item.IsListed ? "판매 등록 취소" : "판매 등록", ToggleSelectedItemSale));
            if (actions.Count == 0)
                actions.Add(new WorldContextAction("닫기", null));
            int menuEntry = selectedEntry;
            string menuItem = item.ItemId;
            ShowItemMenu(item.Spec.Name, actions, screen, () => game.State.CarriedItem(menuEntry)?.ItemId == menuItem);
        }

        private bool CanShowHeldItemContext(Vector2 screen)
        {
            var item = game.State.CarriedItem(draggedEntry);
            if (item == null || !game.State.CanListPersonalShopItem(item.ItemId) || inventoryGrid == null)
                return false;
            var hit = game.Targeting?.UiAt(screen);
            return hit != null && hit.transform.IsChildOf(inventoryGrid);
        }

        internal void RightClickInventoryGrid(Vector2 screen)
        {
            if (IsHoldingItem && CanShowHeldItemContext(screen))
                OpenItemContext(draggedEntry, screen);
            else
                CancelItemDrag();
        }

        private void ToggleSelectedItemSale()
        {
            if (HasQuantityPrompt || game.AwaitingWorldCommand || game.IsWorldTransitioning)
                return;
            CloseItemContext();
            if (game.Perform(() => game.State.FindPersonalShopListing(selectedEntry) != null
                ? game.State.TryCancelPersonalShopListing(selectedEntry) : game.State.TryListPersonalShopItem(selectedEntry)) && IsHoldingItem)
                CancelItemDrag();
        }

        private void CloseItemContext()
        {
            if (views.TryGetValue("worldcontext", out var view) && view is WorldContextView { IsItemMenu: true })
                CloseWorldContext();
        }

        public void ShowItemTooltip(string id, Vector2 screen, int quantity = 0, bool shopListing = false,
            EquipmentCondition condition = default, bool personalListing = false)
        {
            if (IsHoldingItem || string.IsNullOrEmpty(id) || views.TryGetValue("worldcontext", out var menu) && menu.IsOpen)
                return;
            var view = OpenWindow("tooltip") as ItemTooltipView;
            var spec = ItemCatalog.Get(id);
            string trade = null;
            if (shopListing)
                trade = Recommending ? $"판매가  개당 {ShopPrice(id):N0} Gold" : $"구매가  개당 {ShopPrice(id):N0} Gold";
            else if ((IsShopOpen || personalListing) && quantity > 0)
                trade = game.State.CanSell(id)
                    ? $"판매가  개당 {spec.Price:N0} Gold\n묶음 판매가  {(long)spec.Price * quantity:N0} Gold"
                    : "판매할 수 없는 물건";
            view?.Show(spec, trade: trade, condition: condition);
            if (view != null)
                ShowAt(view, screen + new Vector2(16, -12));
        }

        internal void ShowEquipmentTooltip(EquipmentSlot slot, Vector2 screen)
        {
            if (game.State.Equipment.TryGetValue(slot, out string item))
                ShowItemTooltip(item, screen, quantity: 1, condition: game.State.EquippedCondition(slot));
        }

        internal void InspectGroundItem(string id, int quantity, EquipmentCondition condition = default)
        {
            HideItemTooltip();
            (OpenWindow("itemdetail") as ItemTooltipView)?.Show(ItemCatalog.Get(id), quantity, condition: condition);
        }

        public void HideItemTooltip()
        {
            if (views.TryGetValue("tooltip", out var view))
                view.gameObject.SetActive(false);
        }

        public void SplitSelectedInventoryItem()
        {
            var item = game.State.Inventory.Find(selectedEntry);
            if (item != null && game.State.TryGetDocumentPage(item.ItemId, out _))
            {
                CloseItemContext();
                BeginItemDrag(item.Id, WorkerbornInput.Point);
                return;
            }
            CloseItemContext();
            if (item == null || item.IsListed || item.Quantity < 2)
                return;
            if (game.State.MaximumCursorSplitQuantity(item.Id) == 0)
            {
                ShowToast("손에 든 아이템을 먼저 놓자.");
                return;
            }
            OpenQuantity(item.ItemId, QuantityAction.Split, item.Id);
        }

        public void BeginItemDrag(int id, Vector2 screen, bool releaseOnMouseUp = false)
        {
            if (TradeQuantityOpen)
                return;
            if (game.State.CursorItem != null)
                return;
            CancelItemDrag();
            var item = game.State.Inventory.Find(id);
            if (item == null || item.IsListed || inventoryGrid == null)
                return;
            CloseQuantity();
            releaseHeldOnMouseUp = releaseOnMouseUp;
            draggedEntry = id;
            selectedEntry = id;
            ShowHeldItem(screen);
            RefreshInventoryItems();
            MoveItemDrag(screen);
        }

        internal void ShowHeldItem(Vector2 screen)
        {
            ClearHeldVisual();
            var item = game.State.CarriedItem(draggedEntry);
            if (item == null)
            {
                draggedEntry = 0;
                dragGhost = null;
                return;
            }

            var visual = Instantiate(library.Item, transform);
            dragGhost = visual.Rect;
            dragGhost.anchorMin = dragGhost.anchorMax = new Vector2(.5f, .5f);
            dragGhost.pivot = new Vector2(0, 1);
            dragGhost.sizeDelta = new Vector2(item.Spec.Width * CellX - 2, item.Spec.Height * CellY - 2);
            visual.DisplayGrid(game.Settings.FindItem(item.ItemId), item.ItemId, item.Quantity, item.Condition, FemaleCut);
            shownHeldQuantity = item.Quantity;
            shownContents = item.Condition.contents;
            visual.ShowIconOnly(showQuantity: true);
            MoveItemDrag(screen);
        }

        public void MoveItemDrag(Vector2 screen)
        {
            if (dragGhost == null)
                return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, null, out Vector2 local);
            dragGhost.anchoredPosition = local - CanvasRect.rect.center;
            if (views.TryGetValue("inventory", out var window) && window is InventoryWindowView view)
            {
                var entry = game.State.CarriedItem(draggedEntry);
                var inventory = game.State.Inventory;
                if (entry != null && TryInventoryCell(screen, view, out var cell) &&
                    (draggedEntry == 0 ? inventory.CanPlaceCursorItem(entry, cell.x, cell.y) : inventory.CanPlaceHeld(draggedEntry, cell.x, cell.y)))
                    view.ShowPlacement(cell.x, cell.y, entry.Spec.Width, entry.Spec.Height);
                else
                    view.ShowPlacement(0, 0, 0, 0);
            }
        }

        public void EndItemDrag(Vector2 screen)
        {
            if (game.AwaitingWorldCommand || HasQuantityPrompt || !IsHoldingItem ||
                !views.TryGetValue("inventory", out var window) || window is not InventoryWindowView view || !InventoryOpen)
                return;
            if (!TryInventoryCell(screen, view, out var cell))
                return;
            game.Worker.CancelPendingItemTransfer();
            int next = 0;
            bool success = draggedEntry == 0 ? game.State.TryPlaceCursorItem(cell.x, cell.y) :
                game.State.Inventory.TryPlaceHeld(draggedEntry, cell.x, cell.y, out next);
            if (!success)
                return;
            draggedEntry = next;
            ShowHeldItem(screen);
            RefreshInventoryItems();
            MoveItemDrag(screen);
            game.SaveGame(false);
        }

        private bool TryInventoryCell(Vector2 screen, InventoryWindowView view, out Vector2Int cell)
        {
            cell = default;
            if (!InventoryOpen || view.ItemViewport == null || !view.ItemViewport.gameObject.activeInHierarchy
                || !RectTransformUtility.RectangleContainsScreenPoint(view.ItemViewport, screen)
                || !RectTransformUtility.RectangleContainsScreenPoint(inventoryGrid, screen))
                return false;
            GameObject hit = game.Targeting?.UiAt(screen);
            if (hit != null && hit.GetComponentInParent<InventoryWindowView>() != view)
                return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(inventoryGrid, screen, null, out var local))
                return false;
            var gridBounds = inventoryGrid.rect;
            cell = new Vector2Int(Mathf.FloorToInt((local.x - gridBounds.xMin) / CellX),
                Mathf.FloorToInt((gridBounds.yMax - local.y) / CellY));
            return true;
        }

        // The held stack can be handed to an actor, supplied to a facility, or put on the ground.
        public void DropHeldOnGround(Vector2 screen, bool droppedByDrag = false)
        {
            if (HasQuantityPrompt || !IsHoldingItem || releaseHeldOnMouseUp || game.Targeting == null ||
                game.AwaitingWorldCommand || (!game.Worker.CanPerformWorldActions && !IsShopOpen) ||
                !WorkerbornInput.IsInView(game.WorldCamera, screen))
                return;

            game.Worker.CancelPendingItemTransfer();
            var target = game.Targeting.HeldItemTarget(screen);
            if (target != null)
            {
                if (target is CampWorkSpot { MaterialPile: true })
                {
                    var held = game.State.CarriedItem(draggedEntry);
                    if (held == null || !game.State.AcceptsSiteDrop(held.ItemId, game.State.WorkPoint(game.State.EraGoal.Site)))
                    {
                        ShowToast("여기에 놓을 자재가 아니다.");
                        return;
                    }
                    if (game.Worker.CommandDrop(draggedEntry, target.transform.position) && (draggedEntry != 0 || game.State.CursorItem == null))
                        CancelItemDrag();
                    return;
                }
                if (target is CampfireView hearth && !droppedByDrag && TryMeasurePot(hearth)) return;
                if (target is CampfireView or VillageFacilityStock)
                    game.Worker.CommandDepositItem(draggedEntry, target, _ => RefreshHeldStack());
                else if (target.TryGetComponent<HarvestWorker>(out var recipient))
                    game.Worker.CommandGiveItem(draggedEntry, recipient, _ => RefreshHeldStack());
                // A full/incompatible receiver is never treated as a click on the ground behind it.
                return;
            }

            if (!game.Targeting.TryDropPoint(screen, out var ground))
            {
                ShowToast("아이템을 놓을 바닥이나 받을 대상을 고르자.");
                return;
            }
            if (!droppedByDrag && TryMeasureGround(ground)) return;
            if (game.Worker.CommandDrop(draggedEntry, ground) && (draggedEntry != 0 || game.State.CursorItem == null))
                CancelItemDrag();
        }

        private string HeldTransferHint(WorldInteractable target)
        {
            var held = game.State.CarriedItem(draggedEntry);
            if (held == null) return null;
            var hoveredSlot = game.Targeting.HoveredUi?.GetComponentInParent<EquipmentSlotPointer>();
            if (hoveredSlot != null && FitsSlot(held.Spec.EquipmentSlot, hoveredSlot.Slot))
            {
                string hand = held.Spec.EquipmentSlot switch
                {
                    EquipmentSlot.MainHand => "오른손에 ",
                    EquipmentSlot.OffHand => "왼손에 ",
                    _ => ""
                };
                return hand + (game.State.Equipment.ContainsKey(held.Spec.EquipmentSlot) ? "교체 장착" : "장착");
            }
            if (target is CampWorkSpot { MaterialPile: true })
                return game.State.AcceptsSiteDrop(held.ItemId, game.State.WorkPoint(game.State.EraGoal.Site)) ?
                    "공사 자재 내려놓기" : "여기에 놓을 자재가 아니다.";
            if (target == null)
            {
                if (held.Spec.CapacityMl <= 0 || releaseHeldOnMouseUp || draggedEntry <= 0) return null;
                if (game.Targeting.HoveredUi?.GetComponentInParent<InventoryItemDrag>() is { } cell &&
                    game.State.Inventory.Find(cell.EntryId) is { IsListed: false } destination && destination.Spec.CapacityMl > 0)
                    return held.Condition.contents.Empty ? "길게 눌러 퍼내기" : "길게 눌러 붓기";
                bool pour = !held.Condition.contents.Empty;
                if (game.CurrentInterior != null || !game.Targeting.TryDropPoint(WorkerbornInput.Point, out var ground) ||
                    !game.State.CanTransferAt(new FirePoint(ground.x, ground.z), pour)) return null;
                return pour ? "길게 눌러 바닥에 붓기  ·  드래그로 물건 놓기" : "길게 눌러 눈 퍼담기  ·  드래그로 물건 놓기";
            }
            if (target is CampfireView fire)
            {
                if (held.Spec.CapacityMl > 0 && game.State.KitchenAt(fire.Point)?.Mounted == true)
                    return held.Condition.contents.Empty ? "길게 눌러 솥에서 퍼내기" : "길게 눌러 솥에 붓기";
                return held.ItemId == fire.Fuel ? "연료 넣기 (1개)" : $"{ItemCatalog.Get(fire.Fuel).Name} 필요";
            }
            if (target is VillageFacilityStock stock)
            {
                int capacity = stock.Capacity(held.ItemId);
                int amount = Mathf.Min(held.Quantity, stock.Remaining(held.ItemId));
                if (capacity == 0)
                    return "추가할 수 없는 물품";
                if (amount == 0)
                    return $"{ItemCatalog.Get(held.ItemId).Name}: 보관 한도 도달";
                return $"추가하기 ({amount:N0}개)";
            }
            if (target.TryGetComponent<HarvestWorker>(out var receiver))
                return $"건네기 ({held.Quantity:N0}개)";
            return null;
        }

        private void RefreshHeldStack()
        {
            if (!IsHoldingItem)
            {
                if (dragGhost != null)
                    ClearHeldVisual();
                return;
            }
            var current = game.State.CarriedItem(draggedEntry);
            if (current == null || dragGhost == null || current.Quantity != shownHeldQuantity || !shownContents.Equals(current.Condition.contents))
                ShowHeldItem(WorkerbornInput.Point);
        }

        private void ReleaseDraggedItem()
        {
            if (!releaseHeldOnMouseUp || !WorkerbornInput.Released("Gameplay/Interact"))
                return;
            releaseHeldOnMouseUp = false;
            if (!IsHoldingItem || game.Targeting == null || !WorkerbornInput.TryGetPointerPosition(out var screen))
                return;
            GameObject hit = game.Targeting.UiAt(screen);
            if (hit == null || hit.GetComponentInParent<WorldNameplateView>() != null)
                DropHeldOnGround(screen, droppedByDrag: true);
            else if (hit.GetComponentInParent<ShopSellTarget>() != null)
                SellHeldItem(screen);
            else if (hit.GetComponentInParent<EquipmentSlotPointer>() is EquipmentSlotPointer equipment)
                ClickEquipment(equipment.Slot, screen);
            else if (hit.GetComponentInParent<ItemShortcutSlotView>() is ItemShortcutSlotView shortcut)
                AssignHeldItemShortcut(shortcut.Binding);
            else
                EndItemDrag(screen);
        }

        public void CancelItemDrag()
        {
            CancelMeasure();
            game?.Worker?.CancelPendingItemTransfer();
            bool wasHolding = IsHoldingItem;
            if (game?.State.CursorItem != null)
            {
                if (game.AwaitingWorldCommand || !game.State.TryStowCursorItem())
                {
                    ShowToast("들고 있는 물건을 넣을 공간이 부족하다.");
                    return;
                }
                game.SaveGame(false);
            }

            ClearHeldVisual();
            draggedEntry = 0;
            releaseHeldOnMouseUp = false;
            HideItemTooltip();
            CloseItemContext();
            if (wasHolding && InventoryOpen)
                RefreshInventoryItems();
        }

        private void ClearHeldVisual()
        {
            shownHeldQuantity = 0;
            if (dragGhost != null)
            {
                dragGhost.gameObject.SetActive(false);
                Destroy(dragGhost.gameObject);
            }
            dragGhost = null;
            if (views.TryGetValue("inventory", out var window) && window is InventoryWindowView view)
                view.ShowPlacement(0, 0, 0, 0);
        }
    }
}
