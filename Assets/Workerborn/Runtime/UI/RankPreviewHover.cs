using System;
using UnityEngine;

namespace Workerborn
{
    internal sealed class RankPreviewHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        internal Action Enter, Exit;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData data) => Enter?.Invoke();
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData data) => Exit?.Invoke();
    }
}
