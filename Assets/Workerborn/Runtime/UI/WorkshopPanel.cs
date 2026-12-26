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
        private readonly List<(Ink Kind, Graphic View)> pool = new();
        private Handwork task;
        private RectTransform stage;
        private VillageHud hud;
        private VillageState state;
        private VillageSettings content;
        private Vector2 lastCanvas;
        private TMP_Text template;
        private int? pointer;
        private int lastCell = -1;
        private CanvasGroup fade;
        private WorkshopScene bench;
        private string marketCommand, lastMessage, receipt;
        private float receiptUntil;
        private int visitor = -1;

        private void OnDestroy() => bench?.Dispose();
        internal bool Dismiss { get; private set; }

        internal void Bind(VillageHud owner, Handwork attempt, VillageState village, VillageSettings settings)
        {
            hud = owner;
            state = village;
            content = settings;
            task = attempt;
            template = owner.Library.ActionButton.GetComponentInChildren<TMP_Text>(true);
            stage = VillageUiElements.Rect("Workspace", transform, 0, 0, 1280, 720);
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * .5f;
            stage.anchoredPosition = Vector2.zero;
            fade = stage.gameObject.AddComponent<CanvasGroup>();
            fade.alpha = 0;
            if (task.AtBench) bench = new WorkshopScene(stage, settings);
            lastMessage = state.LastMessage;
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
            else if (task.Order.Game == Craft.Trade)
            {
                marketCommand = state.MarketCommand(task.Order.Site);
                int nextVisitor = state.Town.market.Visitor(MarketState.Index(task.Order.Site), state.WorldMinute);
                if (visitor != nextVisitor) receipt = null;
                visitor = nextVisitor;
                if (lastMessage != state.LastMessage)
                {
                    lastMessage = receipt = state.LastMessage;
                    receiptUntil = Time.unscaledTime + 6f;
                }
                layout.DrawMarket(task.Order.Site, state, hover, receiptUntil > Time.unscaledTime ? receipt : null, hud.Owner.LegendPlayerId);
            }
            else layout.Draw(task, state.Town, hover, task.Order.Id == Milestone.RestoreMeal && state.CannotEatAtTable);
            int i = 0;
            foreach (var mark in layout.Art)
            {
                if (i >= pool.Count || pool[i].Kind != mark.Kind)
                {
                    if (i < pool.Count)
                    {
                        pool[i].View.gameObject.SetActive(false);
                        Destroy(pool[i].View.gameObject);
                        pool.RemoveAt(i);
                    }
                    Graphic graphic;
                    if (mark.Kind == Ink.Text)
                    {
                        var label = Label("Label", stage, template, 0, 0, 0, 0, mark.Size, Color.white, wrap: true);
                        label.enableAutoSizing = true;
                        label.fontSizeMin = Mathf.Min(13, mark.Size);
                        label.overflowMode = TextOverflowModes.Ellipsis;
                        graphic = label;
                    }
                    else
                    {
                        var image = Panel(mark.Kind.ToString(), stage, 0, 0, 0, 0, Color.white, false);
                        if (mark.Kind == Ink.Card) Bubble(image, hud.Library);
                        if (mark.Kind == Ink.Rim) image.sprite = hud.Library.SkillBalloon.Progress.sprite;
                        if (mark.Kind == Ink.Disc) image.sprite = hud.Library.SkillBalloon.GetComponent<Image>().sprite;
                        if (mark.Kind == Ink.Picture) image.preserveAspect = true;
                        graphic = image;
                    }
                    graphic.transform.SetSiblingIndex(i + (bench == null ? 0 : 1));
                    pool.Insert(i, (mark.Kind, graphic));
                }
                var view = pool[i++].View;
                if (!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                Place(view.rectTransform, mark.X, mark.Y, mark.W, mark.H);
                uint c = mark.Color;
                view.color = new Color32((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
                if (view is TMP_Text text)
                {
                    if (text.fontSizeMax != mark.Size) text.fontSizeMax = mark.Size;
                    text.alignment = mark.Align == 0 ? TextAlignmentOptions.Center :
                        mark.Align < 0 ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
                    if (text.text != mark.Content) text.text = mark.Content;
                }
                else if (mark.Kind == Ink.Picture)
                    ((Image)view).sprite = content.FindItem(mark.Content)?.Icon ?? WorkshopIcons.Get(mark.Content);
            }
            for (; i < pool.Count; i++) pool[i].View.gameObject.SetActive(false);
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
            else if (task.Order.Game == Craft.Trade)
            {
                if (lastCell == HandworkLayout.Pickup)
                {
                    hud.ServeMarket(state.ServiceCommand("pickup", MarketState.Index(task.Order.Site)), 0);
                    Dismiss = true;
                }
                else if (lastCell >= 0 && lastCell <= (int)MarketAction.OfferB &&
                    state.MarketBlock(MarketState.Index(task.Order.Site), (MarketAction)lastCell) == null)
                {
                    lastMessage = null;
                    hud.ServeMarket(marketCommand, lastCell);
                }
            }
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
