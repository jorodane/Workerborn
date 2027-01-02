using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Workerborn
{
    internal sealed class WorkshopPanel : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        private readonly HandworkLayout layout = new();
        private MarkSurface surface;
        private Handwork task;
        private RectTransform stage;
        private VillageHud hud;
        private VillageState state;
        private Vector2 lastCanvas;
        private int? pointer;
        private int lastCell = -1, focus = -1;
        private bool keyHeld, usingPad, suspended;
        private int heldAction = -1;
        private string cancelKey;
        private Vector2 keyboardOrigin;
        internal bool Suspended => suspended;
        private CanvasGroup fade;
        private WorkshopScene bench;


        internal bool Dismiss { get; private set; }

        internal void Bind(VillageHud owner, Handwork attempt, VillageState village, VillageSettings settings)
        {
            hud = owner;
            state = village;
            task = attempt;
            cancelKey = GameplayBindings.PrimaryKey("Cancel");
            if (string.IsNullOrEmpty(cancelKey)) cancelKey = "Esc";
            stage = VillageUiElements.Rect("Workspace", transform, 0, 0, 1280, 720);
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * .5f;
            stage.anchoredPosition = Vector2.zero;
            surface = new MarkSurface(stage, hud, settings);
            fade = stage.gameObject.AddComponent<CanvasGroup>();
            fade.alpha = 0;
            if (task.AtBench)
            {
                bench = hud.Owner.Workbench(task.Order.Site);
                layout.InWorld = bench != null;
                if (bench != null) bench.gameObject.SetActive(true);
            }
            Draw(state, 0);
        }

        internal void Draw(VillageState current, float alpha, string blocked = null)
        {
            state = current;
            fade.alpha = alpha;
            if (bench != null) bench.Draw(task);
            var size = hud.CanvasRect.rect.size;
            if (lastCanvas != size)
            {
                lastCanvas = size;
                stage.localScale = Vector3.one * Mathf.Min(size.x / 1280, size.y / 720);
            }
            bool notebook = task.Order.Game == Craft.Notebook;
            bool pointed = WorkerbornInput.TryGetPointerPosition(out var p);
            bool enabledInput = !suspended && !GameplayBindings.Capturing && !VillageHud.IsTextInputFocused &&
                WorkerbornInput.Current != null && alpha >= .97f;
            var pad = Gamepad.current;
            bool space = WorkerbornInput.Held("UI/WorkAction");
            bool south = pad?.buttonSouth.isPressed == true;
            if ((keyHeld || pointer.HasValue) && (blocked != null || task.Settling || task.Complete ||
                !enabledInput || keyHeld && !(usingPad ? south : space))) LetGo();
            if (!keyHeld && pointed && (p - keyboardOrigin).sqrMagnitude > 16) focus = -1;

            bool backwards = WorkerbornInput.Held("UI/WorkBackwards");
            bool tab = WorkerbornInput.Held("UI/WorkNext");
            bool prior = pad != null && (pad.leftShoulder.isPressed || pad.dpad.left.isPressed);
            bool next = pad != null && (pad.rightShoulder.isPressed || pad.dpad.right.isPressed);
            layout.Controls(hud.PadActive, pointer.HasValue ? lastCell : heldAction,
                prior || tab && backwards, next || tab && !backwards, hud.PadActive ? south : space, cancelKey);
            int hover = focus >= 0 ? focus : pointed ? Index(p) : -1;
            if (notebook)
                layout.DrawNotebook(state, hover, hud.Owner.LegendPlayerId, hud.Owner.CanManageServer || !hud.Owner.IsOnline);
            else
            {
                hud.Owner.ProjectWork(layout,task);
                layout.Draw(task, state.Town, hover, blocked);
            }

            if (blocked == null && !task.Settling && !task.Complete)
            {
                focus = layout.ContinueFocus(focus);
                if (enabledInput && !keyHeld && pointer == null)
                {
                    int step = WorkerbornInput.Pressed("UI/WorkNext") ? (backwards ? -1 : 1) :
                        pad != null && (pad.leftShoulder.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame) ? -1 :
                        pad != null && (pad.rightShoulder.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame) ? 1 : 0;
                    if (step != 0)
                    {
                        keyboardOrigin = p;
                        focus = layout.Cycle(focus, step);
                    }
                    else if (WorkerbornInput.Pressed("UI/WorkAction") || pad?.buttonSouth.wasPressedThisFrame == true)
                    {
                        keyboardOrigin = p;
                        if (focus < 0 && !notebook) focus = layout.SingleAction;
                        if (focus >= 0)
                        {
                            keyHeld = true;
                            usingPad = pad?.buttonSouth.wasPressedThisFrame == true;
                            heldAction = focus;
                            Activate(focus);
                        }
                    }
                }
                layout.KeyboardGuide(focus, notebook);
            }
            surface.Draw(layout.Art);
        }

        private int Index(Vector2 point) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, point, null, out var local)
                ? layout.At(local.x + 640, 360 - local.y) : -1;

        public void OnPointerDown(PointerEventData e)
        {
            if (suspended || keyHeld || fade.alpha < .97f || pointer != null || e.button != PointerEventData.InputButton.Left ||
                GameplayBindings.Capturing || VillageHud.IsTextInputFocused) return;
            focus = -1;
            pointer = e.pointerId;
            lastCell = Index(e.position);
            if (task.Weaving && lastCell is Handwork.ReedIn or Handwork.ReedOut &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, e.position, null, out var local))
                task.GripReed(HandworkLayout.BenchY(360 - local.y));
            else Activate(lastCell);
        }

        private void Activate(int id)
        {
            if (id == HandworkLayout.Close) Dismiss = true;
            else if (task.Order.Game == Craft.Notebook)
            {
                if (id >= HandworkLayout.Role && id < HandworkLayout.Role + 3)
                    hud.ServeMarket(state.ServiceCommand("role", id - HandworkLayout.Role), 0);
                if (id >= HandworkLayout.Collect && id < HandworkLayout.Collect + 3)
                    hud.ServeMarket(state.ServiceCommand("collect", id - HandworkLayout.Collect), 0);
            }
            else if (id == HandworkLayout.Finish) task.Confirm();
            else task.Press(id);
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId == pointer && task.Weaving &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, e.position, null, out var shuttle))
            {
                if (task.HoldingReed) task.MoveReed(HandworkLayout.BenchY(360 - shuttle.y));
                else task.Slide(HandworkLayout.BenchX(shuttle.x + 640));
                return;
            }
            if (e.pointerId != pointer || task.Order.Game is not (Craft.Scrub or Craft.Weave or Craft.Sow or Craft.Stitch or Craft.Hone)) return;
            if (task.Stitching)
            {
                if (lastCell >= 0 && RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, e.position, null, out var local))
                    task.MoveThread(HandworkLayout.BenchX(local.x + 640), HandworkLayout.BenchY(360 - local.y));
                return;
            }
            int cell = Index(e.position);
            int count = task.Order.Game == Craft.Sow ? task.Order.Goal : 2;
            if (cell < 0 || cell >= count || cell == lastCell) return;
            lastCell = cell;
            task.Press(cell);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (pointer != e.pointerId || e.button != PointerEventData.InputButton.Left) return;
            // A quick throw can reach the other end between the last drag event and up.
            if (task.HoldingReed || task.CarryingShuttle || task.Step == TextileStep.Pull || task.Tracing) OnDrag(e);
            task.DropReed();
            LetGo();
        }

        private void OnApplicationFocus(bool active)
        {
            suspended = !active;
            if (!active) LetGo();
        }

        private void LetGo()
        {
            pointer = null;
            keyHeld = false;
            heldAction = -1;
            task?.Release();
        }
    }
}
