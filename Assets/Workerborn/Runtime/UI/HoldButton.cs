using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // Keep the press paired with its pointer, even if released outside the row.
    internal sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        internal Action<Component> Begin;
        private Action<Component> release;
        private int? activePointer;

        internal void Bind(Action<Component> begin, Action<Component> end)
        {
            Begin = begin;
            release = end;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || activePointer.HasValue || !GetComponent<Button>().IsInteractable()) return;
            activePointer = data.pointerId;
            Begin?.Invoke(this);
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || data.pointerId != activePointer) return;
            activePointer = null;
            release?.Invoke(this);
        }

        internal void ResetPointer() => activePointer = null;
        private void OnDisable() => ResetPointer();
    }
}
