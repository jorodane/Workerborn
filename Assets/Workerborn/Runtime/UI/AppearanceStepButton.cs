using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // One immediate pointer step, then an accelerating held repeat.
    // The Button's release click is consumed, while keyboard/programmatic
    // activation still performs a single step.
    [RequireComponent(typeof(Button))]
    public sealed class AppearanceStepButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private Button button;
        private Action step;
        private bool held, consumedPress;
        private int suppressClickFrame = -1;
        private float heldSince, nextStep;

        internal void Bind(Action action)
        {
            button = GetComponent<Button>();
            step = action;
            if (button.onClick == null)
                button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() =>
            {
                if (Time.frameCount != suppressClickFrame)
                    step?.Invoke();
            });
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || button == null || !button.interactable)
                return;
            held = true;
            consumedPress = true;
            heldSince = Time.unscaledTime;
            nextStep = heldSince + .32f;
            step?.Invoke();
        }

        private void Update()
        {
            if (!held)
                return;
            if (button == null || !button.interactable)
            {
                held = false;
                return;
            }
            if (Time.unscaledTime < nextStep)
                return;
            step?.Invoke();
            float elapsed = Time.unscaledTime - heldSince;
            nextStep = Time.unscaledTime + Mathf.Lerp(.085f, .035f, Mathf.Clamp01((elapsed - .32f) / 1.1f));
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left)
                return;
            if (consumedPress)
                suppressClickFrame = Time.frameCount;
            held = consumedPress = false;
        }

        public void OnPointerExit(PointerEventData data) => held = false;
        private void OnDisable() => held = consumedPress = false;
        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                held = consumedPress = false;
        }
    }
}
