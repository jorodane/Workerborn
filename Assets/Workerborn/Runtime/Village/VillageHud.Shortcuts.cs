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
        private RectTransform bankIcon;
        private Button journalButton, systemButton;
        private readonly System.Collections.Generic.List<(Keycap cap, string action, string pad)> railBadges = new();
        private int badgeRevision = -1;
        private bool padBadges;
        internal float MenuTop => -shortcutHome.y + 2f * (ShortcutRowHeight + RowGap);
        private const float DockMargin = 14f;
        private const float RowGap = 6f;
        private const float TradeGap = 10f;
        private const float BottomMargin = 10f;

        private bool ShiftBankActive => shiftLatched ^ WorkerbornInput.Held("Gameplay/ShortcutBank");
        private int ShortcutOffset => ShiftBankActive ? VillageState.ItemShortcutCount : 0;
        private bool ShowBothShortcutRows => InventoryOpen || IsHoldingItem || skillShortcutGhost != null;
        private float ShortcutRowHeight => itemShortcuts.Rect.rect.height * shortcutScale;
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
            shiftButton.GetComponentInChildren<TMP_Text>(true).gameObject.SetActive(false);
            bankIcon = TrailArt.Icon(shiftButton.transform, "BankLock", 4, 3, 22).rectTransform;
            var rail = characterStatus.BuildMenuRail();
            int row = 0;
            foreach (var hint in navigationButtonHints)
            {
                var button = hint.button;
                if (button == null) continue;
                var binding = button.name switch
                {
                    "Character button" => ("Character", "Worker"),
                    "Skills button" => ("Skills", "Skills"),
                    "Quest button" => ("Journal", "Journal"),
                    _ => ("System", "Gear")
                };
                if (binding.Item1 == "Journal")
                {
                    journalButton = button;
                    button.name = "Journal button";
                }
                if (binding.Item1 == "System")
                {
                    systemButton = button;
                    button.name = "System button";
                }
                AddMenuButton(button, hint.label, binding.Item1, binding.Item2);
                if (button == skillsButton) AddMenuButton(inventoryButton, "소지품", "Inventory", "Bag");
            }
            BuildJournalFlyout();
            RefreshRailBadges();

            void AddMenuButton(Button button, string label, string action, string sprite)
            {
                var rect = (RectTransform)button.transform;
                rect.SetParent(rail, false);
                VillageUiElements.Place(rect, 0, row++ * 40, 34, 34);
                var icon = (RectTransform)rect.GetChild(0);
                icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.one * .5f;
                icon.anchoredPosition = new Vector2(-2, -2);
                icon.sizeDelta = Vector2.one * 24;
                var image = icon.GetComponent<Image>();
                image.sprite = TrailArt.Get(sprite);
                image.preserveAspect = true;
                image.raycastTarget = false;
                TrailArt.Hint(button, label, action);
                string pad = action switch { "Inventory" => "View", "System" => "Menu", _ => null };
                railBadges.Add((new Keycap(rect, toastText, 40, -4, 17, 17, 12), action, pad));
            }
            var heading = questProgress.transform.Find("Header/Quest progress title");
            if (heading != null) heading.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
            shortcutControls.sizeDelta = new Vector2(30, 44);
            VillageUiElements.Place((RectTransform)shiftButton.transform, 0, 0, 30, 30);
            TrailArt.Hint(shiftButton, "보조 단축키 고정");
            inventoryButton.onClick.AddListener(() =>
            {
                if (!HasQuantityPrompt && !game.AwaitingWorldCommand)
                    ToggleWindow("inventory");
            });
            shiftButton.onClick.AddListener(() =>
            {
                shiftLatched = !shiftLatched;
                TrailArt.Hint(shiftButton, shiftLatched ? "보조 단축키 고정 해제" : "보조 단축키 고정");
                UpdateShortcutRows();
            });
        }

        private void RefreshRailBadges()
        {
            if (WorkerbornInput.Current == null || badgeRevision == GameplayBindings.Revision && padBadges == PadActive) return;
            badgeRevision = GameplayBindings.Revision;
            padBadges = PadActive;
            foreach (var badge in railBadges)
                badge.cap.Show(PadActive ? badge.pad : GameplayBindings.PrimaryKey(badge.action), true);
        }

        private void BuildJournalFlyout()
        {
            var flyout = journalButton.gameObject.AddComponent<JournalFlyout>();
            var area = VillageUiElements.Panel("Journal pages", journalButton.transform, 34, 0, 238, 156, Color.clear);
            flyout.Panel = area.gameObject;
            area.gameObject.AddComponent<UiHoverHint>();
            var panel = VillageUiElements.Panel("Sections", area.transform, 8, 0, 230, 156, TrailArt.Ink);
            TrailArt.Border(panel.transform, TrailArt.Gold, 1);
            Section(0, "quests", "퀘스트 · 지도", "Map", "Quests");
            Section(1, "progress", "세계 일지 · 달력", "Diary");
            Section(2, "recipes", "조리법", "Cooking");
            Section(3, "neighbours", "마을 수첩", "Quest");
            Locale.BindLabels(panel.gameObject);
            journalButton.onClick.AddListener(flyout.Close);
            flyout.Close();

            void Section(int index, string id, string title, string icon, string action = null)
            {
                var entry = VillageUiElements.Button(this, panel.transform, title, 5, 5 + 37 * index, 220, 35);
                entry.Bind(title, () => { flyout.Close(); OpenWindow(id); });
                TrailArt.Hint(entry, title, action);
                var label = entry.GetComponentInChildren<TMP_Text>(true);
                VillageUiElements.Place(label.rectTransform, 37, 0, 141, 34);
                label.alignment = TextAlignmentOptions.Left;
                label.enableAutoSizing = true;
                label.fontSizeMax = 16;
                label.fontSizeMin = 12;
                TrailArt.Icon(entry.transform, icon, 6, 5, 24);
                if (action != null) railBadges.Add((new Keycap(entry.transform, toastText, 212, 6, 22, 22, 13), action, null));
            }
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
            float left = status.xMax + 46 + RowGap;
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
            // The lock reflects the latched preference. Holding Shift only
            // changes the displayed bank for as long as the key is held.
            shiftButton.image.overrideSprite = shiftLatched ? library.activeTab : null;
            bankIcon.anchoredPosition = new Vector2(4, shiftLatched ? -5 : -3);
            RefreshRailBadges();
            var page = JournalOpen ? (JournalWindowView)views["journal"] : null;
            journalButton.image.overrideSprite = page != null && page.ShowingJournal ? library.activeTab : null;
            systemButton.image.overrideSprite = page != null && page.Selected == JournalWindowView.Tab.System ? library.activeTab : null;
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
