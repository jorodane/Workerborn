using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // Layout owns the transform, so pointer feedback never fights the entrance animation.
    internal sealed class DialogueChoiceFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        private Button button;
        private CanvasGroup entrance;
        private bool hover, down;
        private float emphasis;
        private void Awake()
        {
            button = GetComponent<Button>();
            entrance = gameObject.AddComponent<CanvasGroup>();
        }
        private void OnDisable() { hover = down = false; emphasis = 0; }
        public void OnPointerEnter(PointerEventData _) => hover = true;
        public void OnPointerExit(PointerEventData _) => hover = down = false;
        public void OnPointerDown(PointerEventData e) => down = e.button == PointerEventData.InputButton.Left;
        public void OnPointerUp(PointerEventData _) => down = false;

        internal void Animate(RectTransform rect, float progress)
        {
            if (!isActiveAndEnabled) return;
            entrance.alpha = Mathf.Clamp01(progress * 3f);
            entrance.blocksRaycasts = progress >= .25f;
            float target = !button.IsInteractable() ? 0 : down ? -1 : hover ? 1 : 0;
            emphasis = Mathf.MoveTowards(emphasis, target, 14 * Time.unscaledDeltaTime);
            rect.anchoredPosition += Vector2.up * (2.5f * emphasis);
            rect.localScale *= 1 + (emphasis < 0 ? .05f : .02f) * emphasis;
        }
    }
}
