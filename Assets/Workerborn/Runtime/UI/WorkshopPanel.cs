using UnityEngine;
using UnityEngine.EventSystems;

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
        private bool keyHeld, suspended;
        private Vector2 keyboardOrigin;
        internal bool Suspended => suspended;
        private CanvasGroup fade;
        private WorkshopScene bench;

        private void OnDestroy() => bench?.Dispose();
        internal bool Dismiss { get; private set; }

        internal void Bind(VillageHud owner, Handwork attempt, VillageState village, VillageSettings settings)
        {
            hud = owner;
            state = village;
            task = attempt;
            stage = VillageUiElements.Rect("Workspace", transform, 0, 0, 1280, 720);
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * .5f;
            stage.anchoredPosition = Vector2.zero;
            surface = new MarkSurface(stage, hud, settings);
            fade = stage.gameObject.AddComponent<CanvasGroup>();
            fade.alpha = 0;
            if (task.AtBench) bench = new WorkshopScene(stage, settings);
            Draw(state, 0);
        }

        internal void Draw(VillageState current, float alpha, string blocked = null)
        {
            state = current;
            fade.alpha = alpha;
            bench?.Draw(task);
            var size = hud.CanvasRect.rect.size;
            if (lastCanvas != size)
            {
                lastCanvas = size;
                stage.localScale = Vector3.one * Mathf.Min(size.x / 1280, size.y / 720);
            }
            bool notebook = task.Order.Game == Craft.Notebook;
            bool pointed = WorkerbornInput.TryGetPointerPosition(out var p);
            if (!keyHeld && pointed && (p - keyboardOrigin).sqrMagnitude > 16) focus = -1;
            int hover = focus >= 0 ? focus : pointed ? Index(p) : -1;
            if (notebook)
                layout.DrawNotebook(state, hover, hud.Owner.LegendPlayerId, hud.Owner.CanManageServer || !hud.Owner.IsOnline);
            else layout.Draw(task, state.Town, hover, blocked);
            if (blocked != null) LetGo();
            if (WorkerbornInput.Current != null && blocked == null && !task.Settling && !task.Complete)
            {
                if (!layout.Available(focus)) focus = -1;
                if (keyHeld && !WorkerbornInput.Held("UI/WorkAction")) LetGo();
                if (!suspended && alpha >= .97f && !keyHeld && pointer == null &&
                    !GameplayBindings.Capturing && !VillageHud.IsTextInputFocused)
                {
                    if (WorkerbornInput.Pressed("UI/WorkNext"))
                    {
                        keyboardOrigin = p;
                        focus = layout.Cycle(focus, WorkerbornInput.Held("UI/WorkBackwards") ? -1 : 1);
                    }
                    else if (focus >= 0 && WorkerbornInput.Pressed("UI/WorkAction"))
                    {
                        keyHeld = true;
                        Activate(focus);
                    }
                }
                layout.KeyboardGuide(focus, notebook);
            }
            else if (keyHeld) LetGo();
            surface.Draw(layout.Art, bench == null ? 0 : 1);
        }

        private int Index(Vector2 point) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, point, null, out var local)
                ? layout.At(local.x + 640, 360 - local.y) : -1;

        public void OnPointerDown(PointerEventData e)
        {
            if (suspended || keyHeld || fade.alpha < .97f || pointer != null || e.button != PointerEventData.InputButton.Left) return;
            focus = -1;
            pointer = e.pointerId;
            lastCell = Index(e.position);
            Activate(lastCell);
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
                task.Slide(shuttle.x + 640);
                return;
            }
            if (e.pointerId != pointer || task.Order.Game is not (Craft.Scrub or Craft.Weave or Craft.Sow or Craft.Stitch or Craft.Hone)) return;
            if (task.Stitching && RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, e.position, null, out var local))
                task.MoveThread(local.x + 640, 360 - local.y);
            int cell = Index(e.position);
            int count = task.Order.Game is Craft.Sow or Craft.Stitch ? task.Order.Goal : 2;
            if (cell < 0 || cell >= count || cell == lastCell) return;
            lastCell = cell;
            task.Press(cell);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (pointer != e.pointerId || e.button != PointerEventData.InputButton.Left) return;
            // A quick throw can reach the other end between the last drag event and up.
            if (task.CarryingShuttle) OnDrag(e);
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
            task?.Release();
        }
    }
}
