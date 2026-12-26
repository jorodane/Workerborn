using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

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
        private int lastCell = -1;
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

        internal void Draw(VillageState current, float alpha)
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
            var hover = WorkerbornInput.TryGetPointerPosition(out var p) ? Index(p) : -1;
            if (task.Order.Game == Craft.Notebook)
                layout.DrawNotebook(state, hover, hud.Owner.LegendPlayerId, hud.Owner.CanManageServer || !hud.Owner.IsOnline);
            else layout.Draw(task, state.Town, hover, state.WorkBlock(task.Order));
            surface.Draw(layout.Art, bench == null ? 0 : 1);
        }

        private int Index(Vector2 point) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, point, null, out var local)
                ? layout.At(local.x + 640, 360 - local.y) : -1;

        public void OnPointerDown(PointerEventData e)
        {
            if (fade.alpha < .97f || pointer != null || e.button != PointerEventData.InputButton.Left) return;
            pointer = e.pointerId;
            lastCell = Index(e.position);
            if (lastCell == HandworkLayout.Close) Dismiss = true;
            else if (task.Order.Game == Craft.Notebook)
            {
                if (lastCell >= HandworkLayout.Role && lastCell < HandworkLayout.Role + 3)
                    hud.ServeMarket(state.ServiceCommand("role", lastCell - HandworkLayout.Role), 0);
                if (lastCell >= HandworkLayout.Collect && lastCell < HandworkLayout.Collect + 3)
                    hud.ServeMarket(state.ServiceCommand("collect", lastCell - HandworkLayout.Collect), 0);
            }
            else if (lastCell == HandworkLayout.Finish) task.Confirm();
            else task.Press(lastCell);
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
            if (cell < 0 || cell >= 10 || cell == lastCell) return;
            lastCell = cell;
            task.Press(cell);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (pointer == e.pointerId) LetGo();
        }

        private void OnApplicationFocus(bool active)
        {
            if (!active) LetGo();
        }

        private void LetGo()
        {
            pointer = null;
            task?.Release();
        }
    }
}
