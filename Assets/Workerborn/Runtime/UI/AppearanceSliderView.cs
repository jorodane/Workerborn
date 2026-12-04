using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // The slider, a typed integer and held arrows always address one
    // bounded value. Programmatic refresh never invokes the editing callback.
    public sealed class AppearanceSliderView : MonoBehaviour
    {
        [SerializeField] private Slider slider;
        [SerializeField] private TMP_InputField number;
        [SerializeField] private Button decrease;
        [SerializeField] private Button increase;
        [SerializeField] private Button reset;
        private int minimum, maximum, value, defaultValue;
        private bool refreshing, available;
        private Action<int> changed;

        internal bool Bind(int low, int high, Action<int> apply, int resetValue = 0)
        {
            slider ??= GetComponentInChildren<Slider>(true);
            number ??= GetComponentInChildren<TMP_InputField>(true);
            if (slider == null || number == null || decrease == null || increase == null || reset == null)
                return false;
            slider.onValueChanged ??= new Slider.SliderEvent();
            slider.fillRect ??= slider.transform.Find("Track/Fill") as RectTransform;
            slider.handleRect ??= slider.transform.Find("Handle area/Handle") as RectTransform;
            if (slider.handleRect != null)
                slider.targetGraphic ??= slider.handleRect.GetComponent<Graphic>();
            if (slider.fillRect == null || slider.handleRect == null || slider.targetGraphic == null)
                return false;
            number.textViewport ??= number.GetComponent<RectTransform>();
            number.targetGraphic ??= number.GetComponent<Graphic>();
            number.textComponent ??= number.GetComponentInChildren<TMP_Text>(true);
            if (number.textComponent == null || number.targetGraphic == null)
                return false;
            number.contentType = TMP_InputField.ContentType.IntegerNumber;
            number.characterLimit = 4;
            number.onEndEdit ??= new TMP_InputField.SubmitEvent();
            minimum = low; maximum = high;
            defaultValue = Mathf.Clamp(resetValue, minimum, maximum);
            slider.minValue = low;
            slider.maxValue = high;
            slider.wholeNumbers = true;
            changed = apply;
            slider.onValueChanged.AddListener(next => Publish(Mathf.RoundToInt(next)));
            number.onEndEdit.AddListener(text =>
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int next))
                    Publish(next);
                Refresh(value, available);
            });
            bool BindArrow(Button arrow, int direction)
            {
                arrow.targetGraphic ??= arrow.GetComponent<Graphic>();
                var step = arrow.GetComponent<AppearanceStepButton>();
                if (step == null || arrow.targetGraphic == null)
                    return false;
                step.Bind(() => Publish(value + direction));
                return true;
            }
            reset.targetGraphic ??= reset.GetComponent<Graphic>();
            reset.onClick ??= new Button.ButtonClickedEvent();
            reset.onClick.AddListener(() => Publish(defaultValue));
            return reset.targetGraphic != null && BindArrow(decrease, -1) && BindArrow(increase, 1);
        }

        internal void Refresh(int next, bool enabled)
        {
            refreshing = true;
            value = Mathf.Clamp(next, minimum, maximum);
            available = enabled;
            slider.interactable = number.interactable = available;
            decrease.interactable = available && value > minimum;
            increase.interactable = available && value < maximum;
            reset.interactable = available && value != defaultValue;
            slider.value = value;
            number.SetTextWithoutNotify(value.ToString(CultureInfo.InvariantCulture));
            refreshing = false;
        }

        private void Publish(int next)
        {
            if (refreshing || !available)
                return;
            next = Mathf.Clamp(next, minimum, maximum);
            if (next != value)
            {
                Refresh(next, available);
                changed?.Invoke(next);
            }
        }
    }
}
