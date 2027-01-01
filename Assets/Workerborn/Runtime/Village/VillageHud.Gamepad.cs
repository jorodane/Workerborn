using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed partial class VillageHud
    {
        // A virtual mouse keeps item placement, multi-cell dragging, tooltips and
        // context menus on the very same path as physical pointer input.
        private Mouse menuMouse;
        private RectTransform padCursor;
        private Vector2 padPoint;
        private float repeatAt;
        internal bool PadActive { get; private set; }

        private void OnEnable() => InputSystem.onAfterUpdate += UpdateMenuPointer;

        private void ReleaseMenuPointer()
        {
            if (menuMouse != null && menuMouse.added) InputSystem.RemoveDevice(menuMouse);
            menuMouse = null;
            if (padCursor != null) padCursor.gameObject.SetActive(false);
        }

        private bool MenuTabInput()
        {
            if (!Application.isFocused || GameplayBindings.Capturing || IsChatTyping || IsTextInputFocused ||
                windowFocus.Count == 0 || windowFocus[^1] is not JournalWindowView menu || !menu.IsOpen ||
                game.DialogueBlocksInput || game.WorldToolInput || WorldActionsLocked) return false;
            int main = WorkerbornInput.Pressed("UI/PreviousTab") ? -1 : WorkerbornInput.Pressed("UI/NextTab") ? 1 : 0;
            int sub = WorkerbornInput.Pressed("UI/PreviousSection") ? -1 : WorkerbornInput.Pressed("UI/NextSection") ? 1 : 0;
            if (main == 0 && sub == 0) return false;
            PadActive = false;
            if (!IsHoldingItem && skillShortcutGhost == null) menu.Cycle(main != 0 ? main : sub, main == 0);
            return true;
        }

        private bool MenuPadInput()
        {
            var pad = Gamepad.current;
            if (pad == null || !Application.isFocused || GameplayBindings.Capturing || IsChatTyping || IsTextInputFocused) return false;
            if (pad.buttonEast.wasPressedThisFrame && windowFocus.Count > 0)
            {
                CloseFocusedWindow();
                return true;
            }
            if (game.DialogueBlocksInput || game.WorldToolInput || WorldActionsLocked) return false;
            if (pad.startButton.wasPressedThisFrame || pad.selectButton.wasPressedThisFrame)
            {
                PadActive = true;
                ToggleWindow(pad.selectButton.wasPressedThisFrame ? "inventory" : "system");
                return true;
            }
            if (windowFocus.Count == 0 || windowFocus[^1] is not JournalWindowView menu || IsHoldingItem) return false;
            if (pad.leftShoulder.wasPressedThisFrame) menu.Cycle(-1, false);
            else if (pad.rightShoulder.wasPressedThisFrame) menu.Cycle(1, false);
            else if (pad.leftTrigger.wasPressedThisFrame) menu.Cycle(-1, true);
            else if (pad.rightTrigger.wasPressedThisFrame) menu.Cycle(1, true);
            else if (InventoryOpen && pad.buttonNorth.wasPressedThisFrame &&
                game.Targeting.UiAt(padPoint)?.GetComponentInParent<InventoryItemDrag>() is { } item)
            {
                SelectInventoryItem(item.EntryId);
                UseSelectedInventoryItem();
            }
            else return false;
            return true;
        }

        private void UpdateMenuPointer()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            var pad = Gamepad.current;
            if (pad == null || game == null || game.Targeting == null || WorkerbornInput.Current == null ||
                GameplayBindings.Capturing || game.IsWorldTransitioning || AppearanceUiConcealed || CharacterCreationFlow.BlocksGameplay)
            {
                PadActive = false;
                ReleaseMenuPointer();
                return;
            }
            foreach (var device in InputSystem.devices)
                if (device is Keyboard keyboard && keyboard.anyKey.wasPressedThisFrame ||
                    device is Mouse mouse && mouse != menuMouse && (mouse.delta.ReadValue().sqrMagnitude > 0 ||
                    mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.scroll.ReadValue() != Vector2.zero))
                    PadActive = false;

            var stick = pad.leftStick.ReadValue();
            var right = pad.rightStick.ReadValue();
            var step = pad.dpad.ReadValue();
            if (pad.wasUpdatedThisFrame && (stick != Vector2.zero || step != Vector2.zero || right != Vector2.zero ||
                pad.buttonSouth.isPressed || pad.buttonNorth.isPressed || pad.buttonWest.isPressed ||
                pad.leftShoulder.isPressed || pad.rightShoulder.isPressed || pad.leftTrigger.isPressed || pad.rightTrigger.isPressed))
                PadActive = true;
            if (!PadActive || !views.TryGetValue("journal", out var view) || !view.IsOpen || !Application.isFocused)
            {
                if (menuMouse != null) ReleaseMenuPointer();
                return;
            }
            if (menuMouse == null)
            {
                menuMouse = InputSystem.AddDevice<Mouse>("Journal pointer");
                padPoint = view.Rect.TransformPoint(view.Rect.rect.center);
                if (InventoryOpen && ((JournalWindowView)view).Inventory is { } bag)
                    padPoint = bag.ItemLayer.TransformPoint(new Vector2(bag.CellSize.x, -bag.CellSize.y) * .5f);
                if (padCursor == null)
                {
                    padCursor = VillageUiElements.Rect("Controller pointer", transform, 0, 0, 14, 14);
                    padCursor.pivot = Vector2.one * .5f;
                    TrailArt.Border(padCursor, TrailArt.Ink, 4);
                    TrailArt.Border(padCursor, TrailArt.Gold, 2, 1);
                }
                padCursor.gameObject.SetActive(true);
            }

            var previous = padPoint;
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
            padPoint += stick * (Screen.height * .95f * dt);
            if (step == Vector2.zero) repeatAt = 0;
            else if (Time.unscaledTime >= repeatAt)
            {
                padPoint = NextMenuPoint(view, step);
                repeatAt = Time.unscaledTime + (repeatAt == 0 ? .34f : .14f);
            }
            padPoint.x = Mathf.Clamp(padPoint.x, 1, Screen.width - 1);
            padPoint.y = Mathf.Clamp(padPoint.y, 1, Screen.height - 1);
            var target = game.Targeting.UiAt(padPoint);
            if (InventoryOpen && right.x != 0 && !IsShopOpen)
                view.GetComponentInChildren<EquipmentMirror>()?.Rotate(-right.x * 150 * dt);
            bool overUi = target != null;
            var state = new MouseState
            {
                position = padPoint, delta = padPoint - previous,
                scroll = overUi ? Vector2.up * (right.y * 800 * dt) : Vector2.zero
            };
            state = state.WithButton(MouseButton.Left, pad.buttonSouth.isPressed && (overUi || menuMouse.leftButton.isPressed))
                .WithButton(MouseButton.Right, pad.buttonWest.isPressed && overUi);
            InputState.Change(menuMouse, state);
            padCursor.position = padPoint;
            if (padCursor.GetSiblingIndex() != transform.childCount - 1) padCursor.SetAsLastSibling();
        }

        private Vector2 NextMenuPoint(VillageWindowView view, Vector2 direction)
        {
            var root = windowFocus.Count > 0 ? windowFocus[^1] : view;
            Vector2 next = padPoint;
            float best = float.PositiveInfinity;
            if (root is JournalWindowView { Selected: JournalWindowView.Tab.Inventory, Inventory: { } inventory })
            {
                RectTransform grid = inventory.ItemLayer;
                Rect bounds = grid.rect;
                for (float x = inventory.CellSize.x / 2; x < bounds.width; x += inventory.CellSize.x)
                    for (float y = inventory.CellSize.y / 2; y < bounds.height; y += inventory.CellSize.y)
                    {
                        Vector2 point = grid.TransformPoint(new Vector2(x, -y));
                        if (RectTransformUtility.RectangleContainsScreenPoint(inventory.ItemViewport, point)) Consider(point);
                    }
            }
            foreach (var button in root.GetComponentsInChildren<Selectable>())
                if (button.IsInteractable()) Consider(Center(button.transform));
            foreach (var slot in root.GetComponentsInChildren<EquipmentSlotPointer>()) Consider(Center(slot.transform));
            return next;

            static Vector2 Center(Transform node) => node.TransformPoint(((RectTransform)node).rect.center);
            void Consider(Vector2 point)
            {
                var delta = point - padPoint;
                float along = Vector2.Dot(delta, direction);
                if (along <= 3) return;
                float across = Mathf.Abs(direction.x * delta.y - direction.y * delta.x);
                float score = along + across * 3;
                if (score >= best || game.Targeting.UiAt(point)?.transform.IsChildOf(root.transform) != true) return;
                best = score;
                next = point;
            }
        }
    }
}
