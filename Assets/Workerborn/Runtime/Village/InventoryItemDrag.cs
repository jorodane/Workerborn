using UnityEngine;
using UnityEngine.EventSystems;

namespace Workerborn
{
    public sealed class InventoryItemDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler
    {
        public VillageHud Hud { get; set; }
        public int EntryId { get; set; }
        private int? measuring;
        private bool consumedPress;

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || measuring.HasValue) return;
            consumedPress = Hud != null && Hud.IsHoldingItem && Hud.TryMeasureInto(this);
            if (consumedPress) measuring = data.pointerId;
        }
        public void OnPointerUp(PointerEventData data)
        {
            if (measuring != data.pointerId) return;
            data.eligibleForClick = false;
            measuring = null;
            Hud.ReleaseMeasure(this);
        }
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Right) Hud.OpenItemContext(EntryId, data.position);
            // Some input modules decide to click before dispatching pointer-up.
            else if (data.button == PointerEventData.InputButton.Left && !consumedPress)
                Hud.ClickInventoryItem(EntryId, data.position);
        }
        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && !Hud.IsHoldingItem)
                Hud.BeginItemDrag(EntryId, data.position, releaseOnMouseUp: true);
        }
        public void OnDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && Hud.IsHoldingItem)
                Hud.MoveItemDrag(data.position);
        }
    }
}
