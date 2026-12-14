using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class PreferenceRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private TMP_Text value;
        [SerializeField] private Button decrease;
        [SerializeField] private Button increase;
        [SerializeField] private Button first;
        [SerializeField] private Button second;
        [SerializeField] private TMP_Text firstText;
        [SerializeField] private TMP_Text secondText;
        private Action<int> change;
        internal string Description { get; private set; }

        private void Awake()
        {
            decrease.onClick.AddListener(() => change(-1));
            increase.onClick.AddListener(() => change(1));
            first.onClick.AddListener(() => change(0));
            second.onClick.AddListener(() => change(1));
        }

        internal static void Highlight(Button button, bool selected)
        {
            button.image.color = selected ? new Color(.27f, .49f, .39f) : new Color(.14f, .22f, .23f, .91f);
            var text = button.GetComponentInChildren<TMP_Text>(true);
            text.color = selected ? new Color(1f, .87f, .56f) : new Color(.85f, .89f, .85f);
            text.fontStyle = selected ? FontStyles.Underline : FontStyles.Normal;
        }

        private void Bind(string title, bool pair, Action<int> apply)
        {
            label.text = Locale.Text(title);
            change = apply;
            first.gameObject.SetActive(pair);
            second.gameObject.SetActive(pair);
            value.gameObject.SetActive(!pair);
            decrease.gameObject.SetActive(!pair);
            increase.gameObject.SetActive(!pair);
        }

        internal void Step(string title, string current, Action<int> adjust, bool lower = true, bool higher = true)
        {
            Bind(title, false, adjust);
            value.text = current;
            Description = label.text + ", " + current;
            decrease.interactable = lower;
            increase.interactable = higher;
        }

        internal void Pair(string title, string left, string right, int chosen, Action<int> apply)
        {
            Bind(title, true, apply);
            firstText.text = Locale.Text(left);
            secondText.text = Locale.Text(right);
            Highlight(first, chosen == 0);
            Highlight(second, chosen == 1);
            Description = label.text + ", " + (chosen == 1 ? secondText.text : firstText.text);
        }
    }
}
