using UnityEngine.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        private static readonly string[] ShortcutActions =
        {
            "Gameplay/Shortcut1", "Gameplay/Shortcut2", "Gameplay/Shortcut3", "Gameplay/Shortcut4", "Gameplay/Shortcut5",
            "Gameplay/Shortcut6", "Gameplay/Shortcut7", "Gameplay/Shortcut8", "Gameplay/Shortcut9", "Gameplay/Shortcut0"
        };
        internal static string ShortcutKey(int index)
        {
            var action = WorkerbornInput.Current?.Actions?.FindAction(ShortcutActions[index], false);
            if (action != null)
                for (int i = 0; i < action.bindings.Count; i++)
                    if (action.bindings[i].effectivePath?.StartsWith("<Keyboard>/", System.StringComparison.OrdinalIgnoreCase) == true)
                        return GameplayBindings.Display(action, i);

            return ((index + 1) % VillageState.ItemShortcutCount).ToString();
        }

        private int shownBindings = -1;
        private int shownShortcutOffset = -1;
        private ItemShortcutBarView shiftShortcuts;
        private RectTransform skillShortcutGhost;
        private SkillId draggedSkill;
        private Vector2 shortcutHome;
        private float shortcutScale = 1f;
        private bool dockHasSchedule;
        private bool ShowSchedule => mapSchedule != null && mapSchedule.HasUpcomingRows;
        private bool shiftLatched;
        private TMP_Text bankLabel;
        private Color bankLabelColor;
        private const float DockMargin = 14f;
        private const float RowGap = 6f;
        private const float TradeGap = 10f;
        private const float BottomMargin = 10f;

        private bool ShiftBankActive => shiftLatched ^ WorkerbornInput.Held("Gameplay/ShortcutBank");
        private int ShortcutOffset => ShiftBankActive ? VillageState.ItemShortcutCount : 0;
        private bool ShowBothShortcutRows => InventoryOpen || IsHoldingItem || skillShortcutGhost != null;
        private float ShortcutRowHeight => itemShortcuts.Rect.rect.height * shortcutScale;
        private float InventoryDockTop => shortcutHome.y - 2f * (ShortcutRowHeight + RowGap);
        internal static bool IsTextInputFocused => EventSystem.current?.currentSelectedGameObject != null &&
            EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() is { isFocused: true };

        private bool ShortcutsAvailable => itemShortcuts != null && itemShortcuts.isActiveAndEnabled &&
            !game.State.AwaitingIncarnation && !game.IsWorldTransitioning && !game.AwaitingWorldCommand &&
            !HasQuantityPrompt && !IsChatTyping;

        private void UpdateItemShortcutPresentation()
        {
            if (itemShortcuts != null)
                itemShortcuts.gameObject.SetActive(!game.State.AwaitingIncarnation);
            shortcutControls.gameObject.SetActive(!game.State.AwaitingIncarnation);
            RefreshItemShortcutBar();
        }

        private void BindShortcuts()
        {
            if (itemShortcuts == null)
                return;
            itemShortcuts.Bind(this);
            var primary = itemShortcuts.Rect;
            shiftShortcuts = Instantiate(itemShortcuts, primary.parent);
            shiftShortcuts.name = "Shift shortcuts";
            shiftShortcuts.Rect.anchoredPosition = primary.anchoredPosition - Vector2.up * (primary.rect.height + RowGap);
            shiftShortcuts.Bind(this);
            shiftShortcuts.gameObject.SetActive(false);
            bankLabel = shiftButton.GetComponentInChildren<TMP_Text>(true);
            bankLabelColor = bankLabel.color;
            var rail = characterStatus.BuildMenuRail();
            int row = 0;
            foreach (var hint in navigationButtonHints)
            {
                var button = hint.button;
                if (button == null) continue;
                var binding = button.name switch
                {
                    "Character button" => ("Character", "Diary"),
                    "Skills button" => ("Skills", "Skills"),
                    "Quest button" => ("Quests", "Quest"),
                    _ => ("Map", "Map")
                };
                AddMenuButton(button, hint.label, binding.Item1, binding.Item2);
                if (button == skillsButton) AddMenuButton(inventoryButton, "소지품", "Inventory", "Bag");
            }
            void AddMenuButton(Button button, string label, string action, string sprite)
            {
                var rect = (RectTransform)button.transform;
                rect.SetParent(rail, false);
                VillageUiElements.Place(rect, 0, row++ * 40, 34, 34);
                var icon = (RectTransform)rect.GetChild(0);
                icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.one * .5f;
                icon.anchoredPosition = Vector2.zero;
                icon.sizeDelta = Vector2.one * 25;
                var image = icon.GetComponent<UnityEngine.UI.Image>();
                image.sprite = TrailArt.Get(sprite);
                image.preserveAspect = true;
                image.raycastTarget = false;
                TrailArt.Hint(button, label, action);
            }
            var heading = questProgress.transform.Find("Header/Quest progress title");
            if (heading != null) heading.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
            shortcutControls.sizeDelta = new Vector2(30, 44);
            VillageUiElements.Place((RectTransform)shiftButton.transform, 0, 7, 29, 30);
            VillageUiElements.Place(bankLabel.rectTransform, 0, 0, 29, 30);
            bankLabel.fontSize = 19;
            TrailArt.Hint(shiftButton, "보조 단축키", "ShortcutBank");
            inventoryButton.onClick.AddListener(() =>
            {
                if (!HasQuantityPrompt && !game.AwaitingWorldCommand)
                    ToggleWindow("inventory");
            });
            shiftButton.onClick.AddListener(() => shiftLatched = !shiftLatched);
        }

        private Rect BoundsOnCanvas(RectTransform content, float above = 0f, float below = 0f)
        {
            Vector2 min = CanvasRect.InverseTransformPoint(content.TransformPoint(content.rect.min - Vector2.up * below));
            Vector2 max = CanvasRect.InverseTransformPoint(content.TransformPoint(content.rect.max + Vector2.up * above));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void LayoutTopDock()
        {
            if (itemShortcuts == null)
                return;

            Rect canvas = CanvasRect.rect;
            Rect status = BoundsOnCanvas(characterStatus.Rect);
            Rect time = BoundsOnCanvas((RectTransform)clock.transform);
            float controlsWidth = shortcutControls.rect.width + RowGap;
            float barWidth = itemShortcuts.Rect.rect.width;
            float width = barWidth + controlsWidth;
            float left = status.xMax + 39 + RowGap;
            dockHasSchedule = ShowSchedule;
            float right = (dockHasSchedule ? Mathf.Min(time.xMin, BoundsOnCanvas((RectTransform)mapSchedule.transform).xMin) : time.xMin) - RowGap;
            float space = right - left;
            float top = -DockMargin;
            if (space < width * .6f)
            {
                left = canvas.xMin + DockMargin;
                right = canvas.xMax - DockMargin;
                space = right - left;
                float bottom = minimap != null ? BoundsOnCanvas((RectTransform)minimap.transform).yMin : time.yMin;
                top = Mathf.Min(status.yMin, bottom) - canvas.yMax - RowGap;
            }
            shortcutScale = Mathf.Clamp(space / width, .1f, 1f);
            float halfBarWidth = barWidth * shortcutScale * .5f;
            float center = Mathf.Clamp(canvas.center.x + controlsWidth * shortcutScale * .5f,
                left + halfBarWidth + controlsWidth * shortcutScale, right - halfBarWidth);
            shortcutHome = new Vector2(center - canvas.center.x, top);
            itemShortcuts.Rect.localScale = shiftShortcuts.Rect.localScale = Vector3.one * shortcutScale;
            shortcutControls.localScale = Vector3.one * shortcutScale;
            UpdateTopShortcutPosition();
        }

        internal void PlaceShopUnderInventory(ShopWindowView shop)
        {
            if (!InventoryOpen || views["inventory"] is not InventoryWindowView inventory)
                return;
            inventory.GetComponentInParent<JournalWindowView>()?.SetTradeLayout(true);
            Rect bounds = BoundsOnCanvas(inventory.Rect);
            float scale = inventory.Rect.lossyScale.x / CanvasRect.lossyScale.x;
            shop.Rect.localScale = Vector3.one * scale;
            var center = new Vector2(bounds.xMin + inventory.BagWidth * scale * .5f,
                bounds.yMin - (TradeGap + shop.Rect.rect.height * .5f) * scale);
            shop.Rect.anchoredPosition = center - CanvasRect.rect.center;
        }

        private void UpdateTopShortcutPosition()
        {
            if (itemShortcuts == null || shiftShortcuts == null)
                return;

            var bar = itemShortcuts.Rect;
            bar.anchoredPosition = shortcutHome;
            shiftShortcuts.Rect.anchoredPosition = shortcutHome - Vector2.up * (ShortcutRowHeight + RowGap);
            shortcutControls.anchoredPosition = shortcutHome - Vector2.right * ((bar.rect.width * .5f + RowGap) * shortcutScale);
            inventoryButton.image.overrideSprite = InventoryOpen ? library.activeTab : null;
            bool shifted = ShiftBankActive;
            shiftButton.image.overrideSprite = shifted ? library.activeTab : null;
            bankLabel.color = shifted ? new Color32(37, 41, 34, 255) : bankLabelColor;
            var inventory = InventoryOpen ? (InventoryWindowView)views["inventory"] : null;
            if (areaAnnouncement != null)
            {
                float visibleRows = shiftShortcuts.gameObject.activeSelf ? ShortcutRowHeight * 2f + RowGap : ShortcutRowHeight;
                var announcement = (RectTransform)areaAnnouncement.transform;
                Rect canvas = CanvasRect.rect;
                float y = shortcutHome.y - visibleRows - DockMargin;
                if (questProgress != null && questProgress.AnnouncementRect is { } notice)
                    y = Mathf.Min(y, BoundsOnCanvas(notice).yMin - canvas.yMax - DockMargin);
                if (inventory != null)
                {
                    Rect bag = BoundsOnCanvas(inventory.Rect);
                    float halfWidth = announcement.rect.width * .5f;
                    if (bag.xMax > canvas.center.x - halfWidth && bag.xMin < canvas.center.x + halfWidth)
                        y = Mathf.Min(y, bag.yMin - canvas.yMax - DockMargin);
                }
                float minimum = -canvas.height + announcement.rect.height + BottomMargin;
                announcement.anchoredPosition = Vector2.up * Mathf.Max(minimum, y);
            }
        }

        private void RefreshItemShortcutBar()
        {
            bool both = itemShortcuts != null && itemShortcuts.gameObject.activeSelf && ShowBothShortcutRows;
            shownShortcutOffset = ShortcutOffset;
            shownBindings = GameplayBindings.Revision;
            itemShortcuts?.Refresh(game.State, game.Settings, shownShortcutOffset);
            if (shiftShortcuts != null)
            {
                if (both)
                    shiftShortcuts.Refresh(game.State, game.Settings, VillageState.ItemShortcutCount - shownShortcutOffset);
                if (shiftShortcuts.gameObject.activeSelf != both)
                    shiftShortcuts.gameObject.SetActive(both);
            }
        }

        private void UpdateShortcutRows()
        {
            bool both = itemShortcuts != null && itemShortcuts.gameObject.activeSelf && ShowBothShortcutRows;
            if (shownBindings != GameplayBindings.Revision || shownShortcutOffset != ShortcutOffset ||
                shiftShortcuts != null && shiftShortcuts.gameObject.activeSelf != both)
                RefreshItemShortcutBar();
        }

        private void ReadItemShortcuts()
        {
            if (!ShortcutsAvailable || IsShopOpen || IsHoldingItem || skillShortcutGhost != null || IsTextInputFocused)
                return;

            for (int index = 0; index < ShortcutActions.Length; index++)
                if (WorkerbornInput.Pressed(ShortcutActions[index]))
                    UseShortcut(index + ShortcutOffset);
        }

        internal void ClickItemShortcut(int binding, PointerEventData.InputButton button)
        {
            if (!ShortcutsAvailable || skillShortcutGhost != null)
                return;
            if (button == PointerEventData.InputButton.Right)
            {
                if (suppressRightContext)
                {
                    suppressRightContext = false;
                    return;
                }
                if (!IsHoldingItem && (game.State.ItemShortcutAt(binding) != null || game.State.SkillShortcutAt(binding).HasValue))
                {
                    HideItemTooltip();
                    game.Perform(() => game.State.TryClearItemShortcut(binding));
                }
            }
            else if (button == PointerEventData.InputButton.Left)
            {
                if (IsHoldingItem)
                    AssignHeldItemShortcut(binding);
                else if (!IsShopOpen)
                    UseShortcut(binding);
            }
        }

        private void AssignHeldItemShortcut(int binding)
        {
            if (ShortcutsAvailable && IsHoldingItem &&
                game.Perform(() => game.State.TryAssignItemShortcut(binding, draggedEntry)))
                CancelItemDrag();
        }

        private void UseShortcut(int index)
        {
            if (!game.Worker.CanPerformWorldActions)
                return;
            if (game.State.SkillShortcutAt(index) is SkillId skill)
            {
                if (game.SkillObstacle(skill) == null) game.UseSkill(skill);
                return;
            }
            string id = game.State.ItemShortcutAt(index);
            if (id == null)
                return;
            var spec = ItemCatalog.Get(id);
            if (game.State.IsEquipped(spec))
            {
                UnequipItem(spec.EquipmentSlot);
                return;
            }
            var entry = game.State.FindShortcutEntry(index);
            if (entry != null)
                UseInventoryItem(entry);
            else
                ShowToast($"소지품에 {spec.Name} 아이템이 없다.");
        }

        internal void ShowShortcutTooltip(int index, Vector2 screen)
        {
            if (IsHoldingItem || skillShortcutGhost != null)
                return;
            var state = game.State;
            if (state.SkillShortcutAt(index) is SkillId skill)
            {
                ShowSkillTooltip(skill, screen);
                return;
            }
            string id = state.ItemShortcutAt(index);
            if (id == null)
                return;
            var spec = ItemCatalog.Get(id);
            var condition = state.IsEquipped(spec) ? state.EquippedCondition(spec.EquipmentSlot) :
                state.FindShortcutEntry(index)?.Condition ?? default;
            ShowItemTooltip(id, screen, condition: condition);
        }

        internal void ShowSkillTooltip(SkillId skill, Vector2 screen)
        {
            if (IsHoldingItem || skillShortcutGhost != null || !game.State.IsSkillLearned(skill)) return;
            var state = game.State;
            var view = OpenWindow("tooltip") as ItemTooltipView;
            if (view != null)
            {
                var detail = SkillProgression.RankLabel(state.RankOf(skill));
                if (game.SkillObstacle(skill) is { } reason) detail += "\n" + reason;
                view.Show(state.Rules.Skill(skill).Name, detail, game.Settings.FindSkill(skill)?.Icon);
                ShowAt(view, screen + new Vector2(16, -12));
            }
        }

        internal bool BeginSkillShortcutDrag(SkillId skill, Vector2 screen)
        {
            if (!ShortcutsAvailable || IsHoldingItem || skillShortcutGhost != null || !game.State.IsSkillLearned(skill))
                return false;
            HideItemTooltip();
            var icon = Instantiate(library.Item, transform);
            icon.ShowIconOnly();
            icon.DisplayIcon(game.Settings.FindSkill(skill)?.Icon, game.State.Rules.Skill(skill).Name);
            draggedSkill = skill;
            skillShortcutGhost = icon.Rect;
            skillShortcutGhost.anchorMin = skillShortcutGhost.anchorMax = new Vector2(.5f, .5f);
            skillShortcutGhost.pivot = new Vector2(.5f, .5f);
            skillShortcutGhost.sizeDelta = new Vector2(42f, 42f);
            MoveSkillShortcutDrag(screen);
            UpdateShortcutRows();
            // Keep both drop targets reachable even on a short canvas.
            itemShortcuts.transform.SetAsLastSibling();
            shiftShortcuts.transform.SetAsLastSibling();
            skillShortcutGhost.SetAsLastSibling();
            return true;
        }

        internal void MoveSkillShortcutDrag(Vector2 screen)
        {
            if (skillShortcutGhost != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, null, out var local))
                skillShortcutGhost.anchoredPosition = local - CanvasRect.rect.center;
        }

        internal void EndSkillShortcutDrag(SkillId skill, Vector2 screen)
        {
            if (skillShortcutGhost == null)
                return;
            var slot = game.Targeting?.UiAt(screen)?.GetComponentInParent<ItemShortcutSlotView>();
            CancelSkillShortcutDrag();
            if (ShortcutsAvailable && slot != null)
                game.Perform(() => game.State.TryAssignSkillShortcut(slot.Binding, skill));
        }

        internal void CancelSkillShortcutDrag()
        {
            if (skillShortcutGhost != null)
                Destroy(skillShortcutGhost.gameObject);
            skillShortcutGhost = null;
        }

    }
}
