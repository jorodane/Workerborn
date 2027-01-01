using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // A single cursor for the opening menus, whether pointed at or navigated.
    public sealed class TitleAction : Button
    {
        private TMP_Text label;
        private TitleArtwork mark;

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (IsInteractable() && !eventData.dragging)
                Select();
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            // Moving the keyboard cursor must also clear the old mouse highlight.
            base.OnDeselect(eventData);
            if (IsInteractable()) DoStateTransition(SelectionState.Normal, true);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            if (label == null) label = GetComponentInChildren<TMP_Text>(true);
            if (mark == null) mark = GetComponentInChildren<TitleArtwork>(true);
            bool lit = state != SelectionState.Normal && state != SelectionState.Disabled;
            if (label != null) label.color = UiActionView.Ink(lit);
            if (mark != null) mark.color = lit ? UiActionView.Ink(true) : new Color32(255, 203, 115, 255);
        }
    }
}
